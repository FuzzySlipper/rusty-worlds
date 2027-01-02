using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace Crossroads.Yard;

/// <summary>One truthful callout spoken aloud in the yard or on the road.</summary>
internal readonly record struct YardCalloutRecord(double At, ulong SpeakerId, string SpeakerName, CalloutKind Kind, string Line);

/// <summary>An arrow currently in flight or stuck after impact.</summary>
internal sealed class YardArrow
{
    internal ulong Id;
    internal ulong ShooterId;
    internal Vector3 Position;
    internal Vector3 Velocity;
    internal Spared Spared;
    internal bool Flying = true;
    internal bool HitPlayer;
    internal float Age;

    internal YardArrowSave Save() => new(Id, ShooterId, Position, Velocity, Spared, Flying, HitPlayer, Age);

    internal static YardArrow Restore(YardArrowSave s) => new()
    {
        Id = s.Id,
        ShooterId = s.ShooterId,
        Position = s.Position,
        Velocity = s.Velocity,
        Spared = s.Spared,
        Flying = s.Flying,
        HitPlayer = s.HitPlayer,
        Age = s.Age,
    };
}

internal sealed record YardArrowSave(ulong Id, ulong ShooterId, Vector3 Position, Vector3 Velocity, Spared Spared, bool Flying, bool HitPlayer, float Age);

/// <summary>Plain saveable snapshot of the entire yard/road fight.</summary>
internal sealed record YardFightSave(
    YardScenario Scenario,
    bool GateOpen,
    bool PreferInFront,
    bool Tactical,
    double Clock,
    ulong StepCount,
    Vector3 PlayerFeet,
    Vector3 PlayerForward,
    float PlayerHealth,
    bool PlayerGuarding,
    float PlayerSwingTimer,
    bool PlayerSwingHard,
    bool PlayerSwingHitDone,
    float PlayerPressureLeft,
    float CompanionPressureLeft,
    int ShotsFired,
    int FirstArrowsMissed,
    int TurnHandoffs,
    int PlayerHitsTaken,
    int PlayerHitsDealt,
    int CompanionHitsTaken,
    int CompanionHitsDealt,
    ulong NextArrowId,
    GroupState EnemyGroup,
    GroupState? CompanionEnemyGroup,
    IReadOnlyList<Yielded> Yields,
    IReadOnlyList<YardFighterSave> Fighters,
    IReadOnlyList<YardArrowSave> Arrows,
    IReadOnlyList<YardCalloutRecord> Callouts);

/// <summary>
/// Real-Engine group combat simulation for Minds 4:
/// <list type="bullet">
/// <item><see cref="YardScenario.Raiders"/>: four raiders (leader, archer, two melee) in a farmyard with barn, cart, well, and gate.</item>
/// <item><see cref="YardScenario.Wolves"/>: three wolves on a dark night road with a companion fighting beside the player.</item>
/// </list>
/// Uses public RustyWorlds v0.1.143-dev APIs directly: <see cref="CombatGroup"/>, <see cref="GroupTurns"/>,
/// <see cref="MeleeCircle"/> (with <see cref="MeleeCircleTuning.PreferInFront"/>), <see cref="Pressure"/> (independent per target),
/// <see cref="Chooser{T}"/>, <see cref="Courage"/>, and <see cref="Yields"/>.
/// </summary>
internal sealed class YardFight
{
    internal const float PlayerMaxHealth = 100f;
    private const float PlayerRadius = .35f, PlayerSwingDuration = .42f, PlayerSwingHitAt = .16f, PlayerReach = 2.25f;
    private const float HearingRange = 26f, FriendHeartRange = 10.5f;

    private readonly WalkGround ground;
    private readonly WalkGrid grid;
    private readonly YardGateCells? gateCells;
    private readonly List<YardFighter> fighters = [];
    private readonly List<YardArrow> arrows = [];
    private readonly List<YardCalloutRecord> calloutLog = [];
    private readonly List<Coming> playerComing = [];
    private readonly List<Coming> companionComing = [];
    private readonly GroupMember[] groupScratch = new GroupMember[16];
    private readonly ulong[] orderScratch = new ulong[16];
    private readonly Dictionary<ulong, YardFighter> byId = [];

    private MeleeCircle circle;
    private GroupTurns turns;
    private ulong nextArrowId = 1;

    internal YardFight(
        WalkGround ground,
        WalkGrid grid,
        YardGateCells? gateCells,
        YardScenario scenario = YardScenario.Raiders,
        bool gateOpen = false,
        bool preferInFront = true,
        bool tactical = false,
        YardFightSave? saved = null)
    {
        this.ground = ground;
        this.grid = grid;
        this.gateCells = gateCells;

        Scenario = saved?.Scenario ?? scenario;
        GateOpen = saved?.GateOpen ?? gateOpen;
        PreferInFront = saved?.PreferInFront ?? preferInFront;
        Tactical = saved?.Tactical ?? tactical;

        if (this.gateCells is not null)
        {
            this.gateCells.Shut = Scenario == YardScenario.Raiders && !GateOpen;
            grid.Update();
        }

        PlayerPressure = new Pressure(YardDefinitions.CreatePressureValues());
        CompanionPressure = new Pressure(YardDefinitions.CreatePressureValues());
        Yields = new Yields();

        GroupRules rules = Scenario == YardScenario.Raiders
            ? YardDefinitions.RaiderGroupRules(Tactical)
            : YardDefinitions.WolfPackRules;
        ulong? leaderId = Scenario == YardScenario.Raiders ? 101UL : null;
        EnemyGroup = new CombatGroup(YardDefinitions.PlayerNumericId, rules, leader: leaderId);
        CompanionEnemyGroup = Scenario == YardScenario.Wolves
            ? new CombatGroup(YardDefinitions.CompanionNumericId, YardDefinitions.WolfPackRules)
            : null;

        circle = new MeleeCircle(YardDefinitions.CircleTuning(PreferInFront), IsSlotReachable);
        turns = new GroupTurns(circle);
        turns.Add(EnemyGroup);
        if (CompanionEnemyGroup is not null) turns.Add(CompanionEnemyGroup);

        PlayerFeet = Scenario == YardScenario.Raiders ? YardMap.PlayerStart : YardMap.RoadPlayerStart;
        PlayerForward = -Vector3.UnitZ;
        PlayerHealth = PlayerMaxHealth;

        SpawnInitialFighters();

        if (saved is not null) Restore(saved);
    }

    internal YardScenario Scenario { get; }
    internal bool GateOpen { get; private set; }
    internal bool PreferInFront { get; private set; }
    internal bool Tactical { get; private set; }
    internal double Clock { get; private set; }
    internal ulong StepCount { get; private set; }

    internal Vector3 PlayerFeet { get; private set; }
    internal Vector3 PlayerForward { get; private set; }
    internal float PlayerHealth { get; private set; }
    internal bool PlayerGuarding { get; private set; }
    internal float PlayerGuardTimer { get; private set; }
    internal bool PlayerGuardActive => PlayerGuarding || PlayerGuardTimer > 0f;
    internal bool PlayerSwinging => PlayerSwingTimer > 0f;
    internal float PlayerSwingTimer { get; private set; }
    internal bool PlayerSwingHard { get; private set; }
    private bool playerSwingHitDone;

    internal CombatGroup EnemyGroup { get; }
    internal CombatGroup? CompanionEnemyGroup { get; }
    internal MeleeCircle Circle => circle;
    internal GroupTurns Turns => turns;
    internal Pressure PlayerPressure { get; }
    internal Pressure CompanionPressure { get; }
    internal Yields Yields { get; }

    internal IReadOnlyList<YardFighter> Fighters => fighters;
    internal IReadOnlyList<YardArrow> Arrows => arrows;
    internal IReadOnlyList<YardCalloutRecord> Callouts => calloutLog;

    internal int ShotsFired { get; private set; }
    internal int FirstArrowsMissed { get; private set; }
    internal int TurnHandoffs { get; private set; }
    internal int PlayerHitsTaken { get; private set; }
    internal int PlayerHitsDealt { get; private set; }
    internal int CompanionHitsTaken { get; private set; }
    internal int CompanionHitsDealt { get; private set; }

    /// <summary>Optional hook notified of human-readable happenings (callouts, hits, breaks, yields).</summary>
    internal Action<string, string?, string?, bool>? OnHappening { get; set; }

    internal YardFighter? Companion => byId.GetValueOrDefault(YardDefinitions.CompanionNumericId);

    internal YardFighter? Find(string name)
    {
        for (int i = 0; i < fighters.Count; i++)
            if (string.Equals(fighters[i].Name, name, StringComparison.OrdinalIgnoreCase)) return fighters[i];
        return null;
    }

    internal YardFighter? Find(ulong id) => byId.GetValueOrDefault(id);

    internal GroupPart PartOf(YardFighter f)
    {
        if (f.IsCompanion) return GroupPart.None;
        if (f.FocusTargetId == YardDefinitions.CompanionNumericId && CompanionEnemyGroup is not null)
            return CompanionEnemyGroup.PartOf(f.NumericId);
        return EnemyGroup.PartOf(f.NumericId);
    }

    internal void SetGateOpen(bool open)
    {
        if (GateOpen == open) return;
        GateOpen = open;
        if (Scenario == YardScenario.Raiders && gateCells is not null)
        {
            gateCells.Shut = !GateOpen;
            grid.Update();
            Emit(open ? "gate-opened" : "gate-shut", null, "player", false);
        }
    }

    internal void SetPreferInFront(bool prefer)
    {
        if (PreferInFront == prefer) return;
        PreferInFront = prefer;
        circle = new MeleeCircle(YardDefinitions.CircleTuning(prefer), IsSlotReachable);
        turns = new GroupTurns(circle);
        turns.Add(EnemyGroup);
        if (CompanionEnemyGroup is not null) turns.Add(CompanionEnemyGroup);
        for (int i = 0; i < fighters.Count; i++)
            fighters[i].LastPlace = new MeleeTurn(MeleeTurnKind.OnItsWay, fighters[i].Feet);
    }

    internal void SetTactical(bool tactical)
    {
        if (Tactical == tactical) return;
        Tactical = tactical;
        if (Scenario == YardScenario.Raiders)
            EnemyGroup.Rules = YardDefinitions.RaiderGroupRules(tactical);
    }

    internal void YouGuard(bool up, bool tap = false)
    {
        if (tap)
        {
            PlayerGuarding = false;
            PlayerGuardTimer = .25f;
        }
        else
        {
            PlayerGuarding = up;
            if (!up) PlayerGuardTimer = 0f;
        }
    }

    internal bool YouStrike(Vector3 looking, bool hard = false)
    {
        if (PlayerSwingTimer > 0f) return false;
        Vector3 horiz = looking with { Y = 0f };
        if (horiz.LengthSquared() > 1e-6f) PlayerForward = Vector3.Normalize(horiz);
        PlayerSwingTimer = PlayerSwingDuration;
        PlayerSwingHard = hard;
        playerSwingHitDone = false;
        Emit("player-swing", null, "player", false);
        return true;
    }

    /// <summary>Applies damage directly to a named fighter (used by player strikes and deterministic tests).</summary>
    internal bool DamageFighter(string name, float damage, ulong? by = null)
    {
        YardFighter? target = Find(name);
        if (target is null || !target.Alive) return false;
        ApplyDamage(target, damage, by ?? YardDefinitions.PlayerNumericId);
        return true;
    }

    internal void Step(float seconds, Vector3 playerFeet, Vector3 playerLooking)
    {
        if (seconds <= 0f) return;
        Clock += seconds;
        StepCount++;
        PlayerFeet = playerFeet;
        Vector3 horiz = playerLooking with { Y = 0f };
        if (horiz.LengthSquared() > 1e-6f) PlayerForward = Vector3.Normalize(horiz);

        // 1. Advance player strike, guard tap & pressure timers.
        if (PlayerGuardTimer > 0f) PlayerGuardTimer = MathF.Max(0f, PlayerGuardTimer - seconds);
        StepPlayerSwing(seconds);
        PlayerPressure.Step(seconds);
        CompanionPressure.Step(seconds);

        // 2. Notice what the player looks at (so fighters in front of player are known to Pressure).
        UpdatePlayerAwareness();

        // 3. Local sensing & spotting (strictly no omniscience: LoS + facing cone).
        bool newlySpotted = SensePlayer();

        // 4. Advance courage timers & evaluate each fighter's heart from strictly local observations.
        StepMorale(seconds);

        // 5. Sync & step CombatGroup(s) for aware, non-broken enemies; handle truthful callouts.
        ulong prevPresser = FindCurrentPresser(EnemyGroup);
        bool prevPresserRecovering = prevPresser != 0 && byId.TryGetValue(prevPresser, out YardFighter? pp) && pp.Recovering;
        SyncAndStepGroup(EnemyGroup, YardDefinitions.PlayerNumericId, PlayerFeet, PlayerForward, seconds);
        if (newlySpotted) EmitSpottedCallouts();
        bool heardNewAllies = ProcessCallouts(EnemyGroup);
        if (heardNewAllies)
        {
            // Immediately assign coordinated parts to allies who just learned from the truthful shout.
            SyncAndStepGroup(EnemyGroup, YardDefinitions.PlayerNumericId, PlayerFeet, PlayerForward, 0f);
            ProcessCallouts(EnemyGroup);
        }
        ulong nowPresser = FindCurrentPresser(EnemyGroup);
        if (prevPresser != 0 && nowPresser != 0 && nowPresser != prevPresser && prevPresserRecovering)
            TurnHandoffs++;

        if (CompanionEnemyGroup is not null && Companion is { Alive: true } comp)
        {
            Vector3 compForward = Facing.Forward(comp.Yaw);
            SyncAndStepGroup(CompanionEnemyGroup, YardDefinitions.CompanionNumericId, comp.Feet, compForward, seconds);
            ProcessCallouts(CompanionEnemyGroup);
        }

        // 6. Companion chooses target & fights beside player (ignores yielded foes!).
        if (Companion is { Alive: true } ally) StepCompanion(ally, seconds);

        // 7. Claim melee-circle places through GroupTurns & resolve choices/actions/movement for each enemy.
        StepEnemies(seconds);

        // 8. Step flying arrows.
        StepArrows(seconds);
    }

    private void SpawnInitialFighters()
    {
        fighters.Clear();
        byId.Clear();

        if (Scenario == YardScenario.Raiders)
        {
            foreach (var spawn in YardMap.RaiderSpawns)
            {
                YardFighter f = new(spawn.Id, spawn.Name, "raiders", spawn.Spec, spawn.Feet, spawn.Yaw, spawn.IsLeader, isCompanion: false, YardDefinitions.RaiderCourage);
                f.PlayerThreat = PlayerPressure.Adds();
                fighters.Add(f);
                byId[f.NumericId] = f;
            }
        }
        else
        {
            foreach (var spawn in YardMap.RoadSpawns)
            {
                string side = spawn.IsCompanion ? "party" : "wolves";
                CourageValues cv = spawn.IsCompanion ? YardDefinitions.RaiderCourage : YardDefinitions.WolfCourage;
                YardFighter f = new(spawn.Id, spawn.Name, side, spawn.Spec, spawn.Feet, spawn.Yaw, isLeader: false, spawn.IsCompanion, cv);
                if (!spawn.IsCompanion)
                {
                    f.PlayerThreat = PlayerPressure.Adds();
                    f.CompanionThreat = CompanionPressure.Adds();
                }
                else
                {
                    f.KnowsPlayer = true;
                    f.LastKnownPlayerFeet = PlayerFeet;
                }
                fighters.Add(f);
                byId[f.NumericId] = f;
            }
        }
    }

    private void StepPlayerSwing(float seconds)
    {
        if (PlayerSwingTimer <= 0f) return;
        float elapsed = PlayerSwingDuration - PlayerSwingTimer + seconds;
        PlayerSwingTimer = MathF.Max(0f, PlayerSwingTimer - seconds);
        if (playerSwingHitDone || elapsed < PlayerSwingHitAt) return;
        playerSwingHitDone = true;

        // Find best living enemy in reach ahead of the player.
        // Yielded enemies are skipped unless the player aims directly at them (dot > 0.96, matching docs/minds.md).
        YardFighter? best = null;
        float bestDist = float.PositiveInfinity;
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (!f.Alive || f.IsCompanion || f.Bout == YardBout.Escaped) continue;
            Vector3 to = (f.Feet - PlayerFeet) with { Y = 0f };
            float dist = to.Length();
            if (dist > PlayerReach || dist < 1e-4f) continue;
            float dot = Vector3.Dot(to / dist, PlayerForward);
            bool yielded = Yields.Has(f.ActorId);
            if (yielded && dot < .96f) continue;
            if (!yielded && dot < .45f) continue;
            if (StopsSight(PlayerEye, f.Middle)) continue;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = f;
            }
        }
        if (best is not null)
        {
            float dmg = PlayerSwingHard ? 32f : 22f;
            PlayerHitsDealt++;
            ApplyDamage(best, dmg, YardDefinitions.PlayerNumericId);
        }
    }

    private Vector3 PlayerEye => PlayerFeet + Vector3.UnitY * 1.62f;

    private void UpdatePlayerAwareness()
    {
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (f.IsCompanion || !f.Alive || f.PlayerThreat is null) continue;
            if (!Pressure.Unseen(PlayerFeet, PlayerForward, f.Feet) && !StopsSight(PlayerEye, f.Middle))
                f.PlayerThreat.Noticed();
        }
    }

    private bool SensePlayer()
    {
        bool anyNew = false;
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (f.IsCompanion || !f.ActiveInCombat) continue;
            bool sees = CanSee(f, PlayerEye);
            if (sees)
            {
                if (!f.KnowsPlayer)
                {
                    f.KnowsPlayer = true;
                    anyNew = true;
                }
                f.LastKnownPlayerFeet = PlayerFeet;
                f.LastNoticedAt = Clock;
            }
        }
        return anyNew;
    }

    private void EmitSpottedCallouts()
    {
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (f.IsCompanion || !f.ActiveInCombat || !f.KnowsPlayer || f.AnnouncedSpotted) continue;
            if (!CanSee(f, PlayerEye)) continue;
            if (EnemyGroup.ReportSpotted(f.NumericId, PlayerFeet))
                f.AnnouncedSpotted = true;
        }
    }

    private bool ProcessCallouts(CombatGroup group)
    {
        bool alertedNew = false;
        ReadOnlySpan<GroupCallout> span = group.Callouts;
        for (int i = 0; i < span.Length; i++)
            alertedNew |= RecordSingleCallout(span[i]);
        return alertedNew;
    }

    private bool RecordSingleCallout(in GroupCallout c)
    {
        if (!byId.TryGetValue(c.Speaker, out YardFighter? speaker)) return false;
        string line = FormatCallout(speaker, c);
        calloutLog.Add(new YardCalloutRecord(Clock, c.Speaker, speaker.Name, c.Kind, line));
        Emit("callout", null, speaker.Name, false);

        // Truthful callouts are heard by the player (fair telegraphing) and by allies within hearing range.
        if (c.Kind is CalloutKind.Flanks or CalloutKind.Spotted)
            speaker.PlayerThreat?.Noticed();

        if (c.Kind == CalloutKind.Spotted && c.AboutPlace is Vector3 spottedAt)
        {
            bool alertedNew = false;
            for (int j = 0; j < fighters.Count; j++)
            {
                YardFighter ally = fighters[j];
                if (ally.NumericId == speaker.NumericId || ally.Side != speaker.Side || !ally.ActiveInCombat) continue;
                if (Vector3.Distance(ally.Feet, speaker.Feet) > HearingRange) continue;
                if (!ally.KnowsPlayer)
                {
                    ally.KnowsPlayer = true;
                    ally.AnnouncedSpotted = true; // Learned from ally's shout rather than spotting first.
                    ally.LastKnownPlayerFeet = spottedAt;
                    ally.LastNoticedAt = Clock;
                    alertedNew = true;
                }
            }
            return alertedNew;
        }
        return false;
    }

    private string FormatCallout(YardFighter speaker, in GroupCallout c) => (Scenario, c.Kind) switch
    {
        (YardScenario.Wolves, CalloutKind.Spotted) => $"{speaker.Name} howls on the road!",
        (YardScenario.Wolves, CalloutKind.Flanks) => $"{speaker.Name} slips into the grass at your side!",
        (_, CalloutKind.Spotted) => $"{speaker.Name}: \"There! At the gate!\"",
        (_, CalloutKind.Flanks) => $"{speaker.Name}: \"Round the side!\"",
        (_, CalloutKind.Covers) => $"{speaker.Name}: \"I've got the bow covered!\"",
        (_, CalloutKind.FetchesHelp) => $"{speaker.Name}: \"Going for help!\"",
        (_, CalloutKind.LeaderFell) => $"{speaker.Name}: \"The leader's down!\"",
        _ => $"{speaker.Name} calls out.",
    };

    private void StepMorale(float seconds)
    {
        // Check strictly line-of-sight witnessing of fallen or broken allies.
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter witness = fighters[i];
            if (witness.IsCompanion || !witness.Alive || witness.Bout == YardBout.Escaped) continue;

            for (int j = 0; j < fighters.Count; j++)
            {
                YardFighter other = fighters[j];
                if (other.NumericId == witness.NumericId || other.Side != witness.Side) continue;
                bool isLost = !other.Alive || other.Bout is YardBout.Runs or YardBout.Yields;
                if (!isLost || witness.KnownLosses.Contains(other.NumericId)) continue;

                // Strictly no omniscience: witness MUST have unobstructed line of sight to the fallen/broken ally!
                if (StopsSight(witness.Eye, other.Middle)) continue;

                witness.KnownLosses.Add(other.NumericId);
                Loss loss = !other.Alive ? Loss.Fell : Loss.Ran;
                witness.Heart.Sees(loss, .25f);
                if (other.IsLeader && !witness.KnowsLeaderFell)
                {
                    witness.KnowsLeaderFell = true;
                    witness.Heart.Sees(Loss.Leader, .25f);
                    if (EnemyGroup.Leader == other.NumericId && EnemyGroup.ReportLeaderFell(witness.NumericId))
                    {
                        ReadOnlySpan<GroupCallout> latest = EnemyGroup.Callouts;
                        if (latest.Length > 0) RecordSingleCallout(latest[^1]);
                    }
                }
            }

            witness.BoutFor += seconds;
            bool isSafe = witness.Bout == YardBout.Escaped;
            bool due = witness.Heart.Step(seconds, isSafe);
            if (due || (StepCount % 10 == 0))
            {
                Worth heartWorth = EvaluateHeart(witness);
                if (witness.Heart.Look(heartWorth))
                {
                    witness.Chooser.Happens();
                    if (witness.Heart.Is == Heart.Wavering) Emit("wavers", witness.Name, witness.Name, false);
                    else if (witness.Heart.Is == Heart.Broken) Emit("breaks", witness.Name, witness.Name, false);
                }
            }

            // Transition broken fighters to fleeing or yielding.
            if (witness.Heart.Is == Heart.Broken && witness.Bout is YardBout.Fights or YardBout.FetchesHelp)
            {
                turns.Release(witness.NumericId);
                witness.PlayerThreat?.LetsGo();
                witness.CompanionThreat?.LetsGo();
                witness.HoldsActiveTurn = false;
                witness.ActionState = DoingIs.Free;

                if (witness.Spec.CanYield && IsCornered(witness))
                {
                    witness.Bout = YardBout.Yields;
                    witness.BoutFor = 0f;
                    witness.HasWeaponDropped = true;
                    witness.DroppedWeaponFeet = witness.Feet + Facing.Forward(witness.Yaw) * .45f;
                    Yields.Add(witness.ActorId, YardDefinitions.PlayerActorId, Clock);
                    Emit("yields", witness.Name, witness.Name, false);
                }
                else
                {
                    witness.Bout = YardBout.Runs;
                    witness.BoutFor = 0f;
                    Emit("runs", witness.Name, witness.Name, false);
                }
            }
            else if (witness.Bout == YardBout.Runs && witness.Spec.CanYield && IsCornered(witness) && witness.BoutFor > .8f)
            {
                // A fleeing raider who finds the gate shut and is cornered throws down his sword and yields.
                witness.Bout = YardBout.Yields;
                witness.BoutFor = 0f;
                witness.HasWeaponDropped = true;
                witness.DroppedWeaponFeet = witness.Feet + Facing.Forward(witness.Yaw) * .45f;
                Yields.Add(witness.ActorId, YardDefinitions.PlayerActorId, Clock);
                Emit("yields", witness.Name, witness.Name, false);
            }
        }
    }

    private Worth EvaluateHeart(YardFighter f)
    {
        float woundPenalty = MathF.Round(f.Spec.WoundHeartLoss * (1f - f.HealthShare));
        if (f.Spec.Kind == YardFighterKind.Wolf)
        {
            // A wolf's heart depends directly on the living pack size it believes is still with it.
            int packStanding = 1;
            for (int i = 0; i < fighters.Count; i++)
            {
                YardFighter other = fighters[i];
                if (other.NumericId == f.NumericId || other.Side != f.Side) continue;
                if (!f.KnownLosses.Contains(other.NumericId) && other.Bout != YardBout.Escaped) packStanding++;
            }
            return Worth.Of(f.Spec.BaseHeart, "wolf grit")
                .And(16f * packStanding, "pack size")
                .And(-woundPenalty, "wounds")
                .And(-20f * f.Heart.Of(Loss.Fell), "fallen packmates")
                .And(-12f * f.Heart.Of(Loss.Ran), "fleeing packmates");
        }

        int friendsNear = 0;
        bool leaderNear = false;
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter other = fighters[i];
            if (other.NumericId == f.NumericId || other.Side != f.Side) continue;
            if (f.KnownLosses.Contains(other.NumericId) || other.Bout == YardBout.Escaped) continue;
            if (Vector3.Distance(f.Feet, other.Feet) <= FriendHeartRange)
            {
                friendsNear++;
                if (other.IsLeader && !f.KnowsLeaderFell) leaderNear = true;
            }
        }
        return Worth.Of(f.Spec.BaseHeart, "heart")
            .And(-woundPenalty, "wounds")
            .And(-10f * (f.Heart.Of(Loss.Fell) + f.Heart.Of(Loss.Ran)), "seen lost")
            .And(-25f * f.Heart.Of(Loss.Leader), "leader fell")
            .And(MathF.Min(20f, 5f * friendsNear), "friends near")
            .And(leaderNear ? 10f : 0f, "leader near");
    }

    private bool IsCornered(YardFighter f)
    {
        if (!f.Spec.CanYield) return false;
        if (Scenario != YardScenario.Raiders) return false;
        if (GateOpen) return false;
        // With the gate shut, a wounded broken raider within the yard has no escape route out.
        return f.HealthShare < .85f || Vector3.Distance(f.Feet, PlayerFeet) < 5.5f;
    }

    private void SyncAndStepGroup(CombatGroup group, ulong targetId, Vector3 targetFeet, Vector3 targetForward, float seconds)
    {
        int count = 0;
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (f.IsCompanion || !f.Alive || f.Bout == YardBout.Escaped) continue;
            if (!f.KnowsPlayer || f.FocusTargetId != targetId) continue;

            bool inView = targetId == YardDefinitions.PlayerNumericId
                ? !Pressure.Unseen(targetFeet, targetForward, f.Feet) && !StopsSight(PlayerEye, f.Middle)
                : true;
            bool clearLine = !f.Spec.IsRanged || HasClearShotLine(f, targetFeet);
            Threat? threat = targetId == YardDefinitions.PlayerNumericId ? f.PlayerThreat : f.CompanionThreat;
            groupScratch[count++] = new GroupMember(
                Id: f.NumericId,
                Feet: f.Feet,
                Can: f.Spec.Can,
                InReach: f.InReachOf(targetFeet),
                InView: inView,
                Striking: f.Striking,
                Recovering: f.Recovering,
                Wavering: f.Wavering,
                Broken: f.Broken,
                HasClearLine: clearLine,
                HealthShare: f.HealthShare)
            {
                Threat = threat,
            };
        }
        group.Step(seconds, targetFeet, groupScratch.AsSpan(0, count), foeForward: targetForward);
    }

    private void StepCompanion(YardFighter comp, float seconds)
    {
        comp.Cooldown = MathF.Max(0f, comp.Cooldown - seconds);
        comp.Chooser.Step(seconds);

        // Pick the living, non-yielded enemy closing on the player (never targets yielded foes!).
        // Companion keeps beside the player until a foe closes within 9 m, preferring flankers on his side.
        YardFighter? target = null;
        float bestDist = float.PositiveInfinity;
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (f.IsCompanion || !f.Alive || f.Bout is YardBout.Escaped or YardBout.Yields) continue;
            if (Yields.Has(f.ActorId)) continue;
            float distToPlayer = Vector3.Distance(f.Feet, PlayerFeet);
            if (distToPlayer > 9.0f && f.FocusTargetId != comp.NumericId) continue;
            // Prefer flankers / wolves on the companion's side so the front wolf holds the road while companion peels the flank!
            float flankBonus = PartOf(f) == GroupPart.Flanks ? -2.2f : 0f;
            float score = distToPlayer + Vector3.Distance(f.Feet, comp.Feet) * .45f + flankBonus;
            if (score < bestDist)
            {
                bestDist = score;
                target = f;
            }
        }

        if (comp.ActionState != DoingIs.Free)
        {
            StepMeleeAction(comp, target?.NumericId ?? 0, seconds);
            return;
        }

        if (target is null)
        {
            // Keep near the player on the right side, out of the player's direct line.
            Vector3 right = new(-PlayerForward.Z, 0f, PlayerForward.X);
            Vector3 guardSpot = PlayerFeet + right * 1.7f - PlayerForward * .8f;
            if (Vector3.Distance(comp.Feet, guardSpot) > .6f)
                MoveToward(comp, guardSpot, comp.Spec.WalkSpeed, seconds);
            else
                TurnToward(comp, PlayerFeet + PlayerForward * 6f, seconds);
            return;
        }

        // Engage the chosen wolf: draw its attention onto the companion's independent circle & pressure!
        if (target.ActiveInCombat && Vector3.Distance(comp.Feet, target.Feet) < 5.5f && target.FocusTargetId != comp.NumericId)
        {
            turns.Release(target.NumericId);
            target.PlayerThreat?.LetsGo();
            target.FocusTargetId = comp.NumericId;
        }

        TurnToward(comp, target.Feet, seconds);
        if (comp.InReachOf(target.Feet) && comp.Cooldown <= 0f)
        {
            comp.ActionState = DoingIs.Warning;
            comp.ActionTimer = 0f;
            comp.HoldsActiveTurn = true;
            comp.AttackDir = HorizontalDir(comp.Feet, target.Feet);
            Emit("companion-strike", target.Name, comp.Name, false);
        }
        else
        {
            // Approach target while staying slightly out of the player's forward sightline.
            Vector3 approach = target.Feet + HorizontalDir(target.Feet, comp.Feet) * (comp.Spec.PreferredRange * .85f);
            MoveToward(comp, approach, comp.Spec.RunSpeed * .85f, seconds);
        }
    }

    private void StepEnemies(float seconds)
    {
        BuildComingLists();

        // First update melee circle claims for all active melee enemies against their current focus target.
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (f.IsCompanion || !f.Alive || f.Bout == YardBout.Escaped) continue;
            f.Cooldown = MathF.Max(0f, f.Cooldown - seconds);
            f.Chooser.Step(seconds);

            if (f.Bout == YardBout.Yields)
            {
                TurnToward(f, PlayerFeet, seconds);
                continue;
            }
            if (f.Bout == YardBout.Runs)
            {
                StepFleeing(f, seconds);
                continue;
            }
            if (!f.KnowsPlayer) continue;

            (ulong targetId, Vector3 targetFeet, Vector3 targetForward, float targetRadius, Pressure targetPressure, Threat? threat) = ResolveTarget(f);
            GroupPart part = PartOf(f);

            if (!f.Spec.IsRanged && part != GroupPart.FetchesHelp)
            {
                MeleeClaim claim = new(
                    Attacker: f.ToMeleeBody(),
                    Target: new MeleeBody(targetId, targetFeet, targetRadius),
                    Reach: f.Spec.Reach,
                    InReach: f.InReachOf(targetFeet),
                    Step: StepCount,
                    Seconds: seconds)
                {
                    TargetForward = targetForward,
                };
                f.LastPlace = turns.Claim(in claim);
                f.LastPlaceTargetId = targetId;
            }
            else
            {
                turns.Release(f.NumericId);
                f.LastPlace = new MeleeTurn(MeleeTurnKind.OnItsWay, f.Feet);
                f.LastPlaceTargetId = targetId;
            }
        }

        // Now ask turn & execute actions in GroupTurns.TurnOrder so Presses asks first, then Next, then Flanks!
        int ordered = turns.TurnOrder(YardDefinitions.PlayerNumericId, orderScratch);
        for (int k = 0; k < ordered; k++)
            if (byId.TryGetValue(orderScratch[k], out YardFighter? f))
                StepActiveEnemy(f, seconds);

        if (CompanionEnemyGroup is not null)
        {
            int compOrdered = turns.TurnOrder(YardDefinitions.CompanionNumericId, orderScratch);
            for (int k = 0; k < compOrdered; k++)
                if (byId.TryGetValue(orderScratch[k], out YardFighter? f))
                    StepActiveEnemy(f, seconds);
        }

        // Step any remaining active enemies not in melee turn order (e.g., Shooters, FetchesHelp, or newly alerted).
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (f.IsCompanion || !f.ActiveInCombat || !f.KnowsPlayer) continue;
            GroupPart part = PartOf(f);
            if (part is GroupPart.Shoots or GroupPart.FetchesHelp or GroupPart.None)
                StepActiveEnemy(f, seconds);
        }
    }

    private void StepActiveEnemy(YardFighter f, float seconds)
    {
        (ulong targetId, Vector3 targetFeet, _, _, Pressure targetPressure, Threat? threat) = ResolveTarget(f);
        GroupPart part = PartOf(f);

        // If an action (swing, arrow draw, recovery) is already under way, advance it to completion.
        if (f.ActionState != DoingIs.Free)
        {
            if (f.Spec.IsRanged) StepRangedAction(f, targetFeet, targetPressure, threat, seconds);
            else StepMeleeAction(f, targetId, seconds);
            return;
        }

        bool inReach = f.InReachOf(targetFeet);
        bool clearShot = f.Spec.IsRanged && HasClearShotLine(f, targetFeet);
        bool hasCover = part == GroupPart.Covers && EnemyGroup.TryGetCoverPoint(f.NumericId, out _);

        bool canTakeTurn = false;
        if (!f.Spec.IsRanged && inReach && f.Cooldown <= 0f)
        {
            f.LateWaiting += seconds;
            ReadOnlySpan<Coming> coming = targetId == YardDefinitions.PlayerNumericId
                ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(playerComing)
                : System.Runtime.InteropServices.CollectionsMarshal.AsSpan(companionComing);
            canTakeTurn = turns.TryTakeTurn(
                f.NumericId,
                targetId,
                targetPressure,
                threat,
                f.Spec.AttackWarning + f.Spec.AttackStrike * .5f,
                f.LateWaiting,
                patience: 2.0f,
                coming);
        }
        else
        {
            f.LateWaiting = 0f;
            threat?.LetsGo();
        }

        YardMoment moment = new(
            Part: part,
            Heart: f.Heart.Is,
            HasTarget: true,
            CanSeeTarget: !StopsSight(f.Eye, targetFeet + Vector3.UnitY * 1.2f),
            InReach: inReach,
            HasClearShotLine: clearShot,
            HasMeleeTurn: canTakeTurn,
            TargetGuarding: targetId == YardDefinitions.PlayerNumericId && PlayerGuarding,
            IsRanged: f.Spec.IsRanged,
            IsWavering: f.Wavering,
            IsBroken: f.Broken,
            GateOpen: GateOpen,
            Cornered: IsCornered(f),
            CanYield: f.Spec.CanYield,
            HasCoverPoint: hasCover,
            Distance: Vector3.Distance(f.Feet, targetFeet));

        if (canTakeTurn) f.Chooser.Happens();
        if (f.Chooser.IsDue) f.Chooser.Look(in moment);

        string act = f.CurrentChoice;
        switch (act)
        {
            case YardFighter.ActStrike when canTakeTurn:
                f.ActionState = DoingIs.Warning;
                f.ActionTimer = 0f;
                f.LateWaiting = 0f;
                f.HoldsActiveTurn = true;
                f.AttackDir = HorizontalDir(f.Feet, targetFeet);
                if (targetId == YardDefinitions.PlayerNumericId)
                    playerComing.Add(new Coming(threat, f.Spec.AttackWarning + f.Spec.AttackStrike * .5f, IsShot: false));
                else
                    companionComing.Add(new Coming(threat, f.Spec.AttackWarning + f.Spec.AttackStrike * .5f, IsShot: false));
                Emit("draws-back", targetId == YardDefinitions.PlayerNumericId ? "player" : "companion", f.Name, false);
                break;

            case YardFighter.ActShoot when clearShot && f.Cooldown <= 0f:
                f.ActionState = DoingIs.Warning;
                f.ActionTimer = 0f;
                f.AimTimer = 0f;
                f.ShotHitSettled = false;
                f.HoldsActiveTurn = true;
                f.AttackDir = HorizontalDir(f.Feet, targetFeet);
                TurnToward(f, targetFeet, seconds * 4f);
                Emit("aims", "player", f.Name, false);
                break;

            case YardFighter.ActFetchHelp:
                f.Bout = YardBout.FetchesHelp;
                MoveToward(f, GateOpen ? YardMap.OutsideGate : YardMap.GateCenter, f.Spec.RunSpeed, seconds);
                break;

            case YardFighter.ActCover when EnemyGroup.TryGetCoverPoint(f.NumericId, out Vector3 coverPoint):
                MoveToward(f, coverPoint, f.Spec.WalkSpeed, seconds);
                TurnToward(f, targetFeet, seconds);
                break;

            case YardFighter.ActFlank:
                StepFlankerMove(f, targetFeet, seconds);
                break;

            case YardFighter.ActHoldReady:
                StepMeleeMove(f, targetFeet, seconds, cautious: true);
                break;

            case YardFighter.ActReposition:
                StepArcherReposition(f, targetFeet, seconds);
                break;

            default:
                StepMeleeMove(f, targetFeet, seconds, cautious: f.Wavering);
                break;
        }
    }

    private void StepMeleeMove(YardFighter f, Vector3 targetFeet, float seconds, bool cautious)
    {
        float speed = cautious ? f.Spec.WalkSpeed * .85f : f.Spec.WalkSpeed;
        Vector3 goal = f.LastPlace.Kind switch
        {
            MeleeTurnKind.Slot => f.LastPlace.Point,
            MeleeTurnKind.Wait => f.LastPlace.Standing ? f.Feet : f.LastPlace.Point,
            _ => targetFeet + HorizontalDir(targetFeet, f.Feet) * f.Spec.PreferredRange,
        };
        if (Vector3.Distance(f.Feet, goal) > .18f)
            MoveToward(f, goal, speed, seconds);
        TurnToward(f, targetFeet, seconds);
    }

    private void StepFlankerMove(YardFighter f, Vector3 targetFeet, float seconds)
    {
        // If already holding a close slot near the flank bearing, close into it; otherwise walk wide round the side (barn/trees).
        if (f.LastPlace.Kind == MeleeTurnKind.Slot && Vector3.Distance(f.Feet, targetFeet) < 4.5f)
        {
            MoveToward(f, f.LastPlace.Point, f.Spec.WalkSpeed * 1.15f, seconds);
            TurnToward(f, targetFeet, seconds);
            return;
        }

        Vector3 flankGoal = targetFeet;
        CombatGroup grp = f.FocusTargetId == YardDefinitions.CompanionNumericId && CompanionEnemyGroup is not null ? CompanionEnemyGroup : EnemyGroup;
        if (grp.TryGetFlankBearing(f.NumericId, targetFeet, PlayerForward, out float bearing))
        {
            float radius = Scenario == YardScenario.Wolves ? 3.8f : 4.2f;
            flankGoal = targetFeet + new Vector3(MathF.Cos(bearing), 0f, MathF.Sin(bearing)) * radius;
            // In the farmyard, if the flanker is north/behind the barn on the west flank, steer cleanly through the west lane around the barn!
            if (Scenario == YardScenario.Raiders && grp.FlankSideOf(f.NumericId) < 0 && f.Feet.Z < YardMap.BarnMax.Z && f.Feet.X < YardMap.BarnMax.X)
                flankGoal = new Vector3(-9.8f, 0f, MathF.Min(targetFeet.Z - .5f, YardMap.BarnMax.Z + 1.4f));
        }

        MoveToward(f, flankGoal, f.Spec.WalkSpeed * 1.15f, seconds);
        if (Vector3.Distance(f.Feet, flankGoal) < 1.2f)
            TurnToward(f, targetFeet, seconds);
    }

    private void StepArcherReposition(YardFighter f, Vector3 targetFeet, float seconds)
    {
        Vector3 away = HorizontalDir(targetFeet, f.Feet);
        float dist = Vector3.Distance(f.Feet, targetFeet);
        Vector3 side = new(-away.Z, 0f, away.X);
        Vector3 goal = dist < 6.0f
            ? f.Feet + away * 2.5f + side * 1.5f
            : f.Feet + side * 2.5f;
        MoveToward(f, goal, f.Spec.WalkSpeed, seconds);
        TurnToward(f, targetFeet, seconds);
    }

    private void StepMeleeAction(YardFighter f, ulong targetId, float seconds)
    {
        f.ActionTimer += seconds;
        switch (f.ActionState)
        {
            case DoingIs.Warning:
                if (f.ActionTimer >= f.Spec.AttackWarning)
                {
                    f.ActionState = DoingIs.Strike;
                    f.ActionTimer = 0f;
                    ResolveMeleeHit(f, targetId);
                }
                break;

            case DoingIs.Strike:
                if (f.ActionTimer >= f.Spec.AttackStrike)
                {
                    f.ActionState = DoingIs.Recovery;
                    f.ActionTimer = 0f;
                    f.HoldsActiveTurn = false;
                    // Signal smooth handoff so Next steps in while this presser recovers!
                    if (!f.IsCompanion)
                    {
                        if (targetId == YardDefinitions.PlayerNumericId) EnemyGroup.NotifyTurnChanged();
                        else CompanionEnemyGroup?.NotifyTurnChanged();
                    }
                }
                break;

            case DoingIs.Recovery:
                if (f.ActionTimer >= f.Spec.AttackRecovery)
                {
                    f.ActionState = DoingIs.Free;
                    f.ActionTimer = 0f;
                    f.Cooldown = f.Wavering ? f.Spec.AttackCooldown * 1.6f : f.Spec.AttackCooldown;
                    f.Chooser.Ends();
                }
                break;

            default:
                f.ActionState = DoingIs.Free;
                f.ActionTimer = 0f;
                f.HoldsActiveTurn = false;
                break;
        }
    }

    private void ResolveMeleeHit(YardFighter attacker, ulong targetId)
    {
        if (targetId == YardDefinitions.PlayerNumericId)
        {
            if (!attacker.InReachOf(PlayerFeet)) return;
            if (PlayerGuardActive && Vector3.Dot(PlayerForward, HorizontalDir(PlayerFeet, attacker.Feet)) > .2f)
            {
                Emit("player-guards", "player", attacker.Name, false);
                return;
            }
            PlayerHealth = MathF.Max(1f, PlayerHealth - attacker.Spec.AttackDamage);
            PlayerHitsTaken++;
            PlayerPressure.Hurt(attacker.Spec.AttackDamage / PlayerMaxHealth);
            Emit("hits-player", "player", attacker.Name, true);
        }
        else if (byId.TryGetValue(targetId, out YardFighter? target) && target.Alive)
        {
            if (!attacker.InReachOf(target.Feet)) return;
            if (attacker.IsCompanion) CompanionHitsDealt++;
            else if (target.IsCompanion)
            {
                CompanionHitsTaken++;
                CompanionPressure.Hurt(attacker.Spec.AttackDamage / target.Spec.MaxHealth);
            }
            ApplyDamage(target, attacker.Spec.AttackDamage, attacker.NumericId);
        }
    }

    private void StepRangedAction(YardFighter f, Vector3 targetFeet, Pressure targetPressure, Threat? threat, float seconds)
    {
        f.ActionTimer += seconds;
        switch (f.ActionState)
        {
            case DoingIs.Warning:
                f.AimTimer += seconds;
                TurnToward(f, targetFeet, seconds * 5f);
                if (f.AimTimer < f.Spec.AttackWarning) return;

                // Hold shot while a living ally stands in the line of fire!
                if (!HasClearShotLine(f, targetFeet))
                {
                    if (f.AimTimer > f.Spec.AttackWarning + 1.0f)
                    {
                        f.ActionState = DoingIs.Free;
                        f.HoldsActiveTurn = false;
                        f.Chooser.Ends();
                    }
                    return;
                }

                float dist = Vector3.Distance(f.Feet, targetFeet);
                float hitsIn = dist / MathF.Max(1f, f.Spec.ShotSpeed);
                ReadOnlySpan<Coming> coming = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(playerComing);
                ShotSettled settled = targetPressure.Settles(threat!, hitsIn, dist, f.AimTimer >= f.Spec.AttackWarning * 2f, coming);
                if (settled.AimsOn) return;

                Vector3 origin = f.Eye + Facing.Forward(f.Yaw) * .45f;
                Vector3 dirFlat = HorizontalDir(f.Feet, targetFeet);
                Vector3 aimPoint = settled.Why == Spared.No
                    ? targetFeet + Vector3.UnitY * 1.25f
                    : WideShot.PastTheEar(targetFeet, dirFlat, side: 1f, radius: PlayerRadius, ear: 1.55f);
                Vector3 velocity = Vector3.Normalize(aimPoint - origin) * f.Spec.ShotSpeed;

                arrows.Add(new YardArrow
                {
                    Id = nextArrowId++,
                    ShooterId = f.NumericId,
                    Position = origin,
                    Velocity = velocity,
                    Spared = settled.Why,
                    Flying = true,
                });
                ShotsFired++;
                if (!threat!.HasShot && settled.Why != Spared.No) FirstArrowsMissed++;
                threat.Shoots();
                f.ShotHitSettled = true;
                f.ShotSpared = settled.Why;
                f.ActionState = DoingIs.Recovery;
                f.ActionTimer = 0f;
                f.HoldsActiveTurn = false;
                Emit(settled.Why == Spared.First ? "arrow-wide" : "arrow-loosed", "player", f.Name, false);
                break;

            case DoingIs.Recovery:
                if (f.ActionTimer >= f.Spec.AttackRecovery)
                {
                    f.ActionState = DoingIs.Free;
                    f.ActionTimer = 0f;
                    f.Cooldown = f.Wavering ? f.Spec.AttackCooldown * 1.5f : f.Spec.AttackCooldown;
                    f.Chooser.Ends();
                }
                break;

            default:
                f.ActionState = DoingIs.Free;
                f.ActionTimer = 0f;
                f.HoldsActiveTurn = false;
                break;
        }
    }

    private void StepArrows(float seconds)
    {
        for (int i = arrows.Count - 1; i >= 0; i--)
        {
            YardArrow arrow = arrows[i];
            arrow.Age += seconds;
            if (!arrow.Flying)
            {
                if (arrow.Age > 12f) arrows.RemoveAt(i);
                continue;
            }
            Vector3 next = arrow.Position + arrow.Velocity * seconds;
            // Check player impact only when the arrow was meant to hit (or player walked straight into it).
            Vector3 playerChest = PlayerFeet + Vector3.UnitY * 1.25f;
            if (DistanceSegmentPoint(arrow.Position, next, playerChest) < PlayerRadius + .15f)
            {
                arrow.Position = next;
                arrow.Flying = false;
                arrow.HitPlayer = true;
                if (arrow.Spared == Spared.No)
                {
                    PlayerHealth = MathF.Max(1f, PlayerHealth - YardDefinitions.RaiderArcher.AttackDamage);
                    PlayerHitsTaken++;
                    PlayerPressure.Hurt(YardDefinitions.RaiderArcher.AttackDamage / PlayerMaxHealth);
                    Emit("arrow-hits", "player", byId.GetValueOrDefault(arrow.ShooterId)?.Name, true);
                }
                continue;
            }
            if (StopsSight(arrow.Position, next) || next.Y <= .05f || arrow.Age > 3f)
            {
                arrow.Position = next with { Y = MathF.Max(.1f, next.Y) };
                arrow.Flying = false;
            }
            else
            {
                arrow.Position = next;
            }
        }
    }

    private void StepFleeing(YardFighter f, float seconds)
    {
        if (Scenario == YardScenario.Wolves)
        {
            // Wolves flee to the edge of the wood on their side.
            float side = f.Feet.X >= 0f ? 1f : -1f;
            Vector3 woodEdge = new(side * 12.8f, 0f, Math.Clamp(f.Feet.Z - 2f, -15f, 12f));
            MoveToward(f, woodEdge, f.Spec.RunSpeed, seconds);
            if (MathF.Abs(f.Feet.X) >= 11.4f)
            {
                f.Bout = YardBout.Escaped;
                Emit("fled-to-wood", f.Name, f.Name, false);
            }
            return;
        }

        if (GateOpen)
        {
            MoveToward(f, YardMap.OutsideGate, f.Spec.RunSpeed, seconds);
            if (f.Feet.Z >= YardMap.HalfZ + 1.8f)
            {
                f.Bout = YardBout.Escaped;
                Emit("escaped-gate", f.Name, f.Name, false);
            }
        }
        else
        {
            // Try to run away from the player inside the yard until cornered.
            Vector3 away = HorizontalDir(PlayerFeet, f.Feet);
            Vector3 goal = f.Feet + away * 4.5f;
            goal = new Vector3(Math.Clamp(goal.X, -YardMap.HalfX + 1.2f, YardMap.HalfX - 1.2f), 0f, Math.Clamp(goal.Z, -YardMap.HalfZ + 1.2f, YardMap.HalfZ - 1.2f));
            MoveToward(f, goal, f.Spec.RunSpeed, seconds);
        }
    }

    private void ApplyDamage(YardFighter target, float damage, ulong by)
    {
        if (!target.Alive) return;
        target.Health = MathF.Max(0f, target.Health - damage);
        target.Chooser.Happens();

        // If a yielded fighter is deliberately struck again, they stop yielding and break/run.
        if (Yields.Has(target.ActorId))
        {
            Yields.Ends(target.ActorId);
            if (target.Alive) target.Bout = YardBout.Runs;
        }

        // If the companion hits a wolf, that wolf focuses on the companion (independent circle & pressure!).
        if (by == YardDefinitions.CompanionNumericId && target.Alive && !target.IsCompanion && target.FocusTargetId != YardDefinitions.CompanionNumericId)
        {
            turns.Release(target.NumericId);
            target.PlayerThreat?.LetsGo();
            target.FocusTargetId = YardDefinitions.CompanionNumericId;
        }

        if (!target.Alive)
        {
            target.ActionState = DoingIs.Down;
            target.HoldsActiveTurn = false;
            turns.Release(target.NumericId);
            target.PlayerThreat?.LetsGo();
            target.CompanionThreat?.LetsGo();
            Yields.Ends(target.ActorId);
            Emit("fell", target.Name, by == YardDefinitions.PlayerNumericId ? "player" : byId.GetValueOrDefault(by)?.Name, true);
        }
        else
        {
            Emit("hit", target.Name, by == YardDefinitions.PlayerNumericId ? "player" : byId.GetValueOrDefault(by)?.Name, true);
        }
    }

    private void BuildComingLists()
    {
        playerComing.Clear();
        companionComing.Clear();
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (f.IsCompanion || !f.Alive || !f.Striking) continue;
            float hitsIn = f.ActionState == DoingIs.Warning
                ? MathF.Max(.02f, f.Spec.AttackWarning - f.ActionTimer + f.Spec.AttackStrike * .5f)
                : .02f;
            if (f.FocusTargetId == YardDefinitions.PlayerNumericId)
                playerComing.Add(new Coming(f.PlayerThreat, hitsIn, f.Spec.IsRanged));
            else if (f.FocusTargetId == YardDefinitions.CompanionNumericId)
                companionComing.Add(new Coming(f.CompanionThreat, hitsIn, f.Spec.IsRanged));
        }
        for (int i = 0; i < arrows.Count; i++)
        {
            YardArrow a = arrows[i];
            if (!a.Flying || a.Spared != Spared.No) continue;
            float dist = Vector3.Distance(a.Position, PlayerFeet + Vector3.UnitY * 1.25f);
            float speed = MathF.Max(1f, a.Velocity.Length());
            Threat? shooterThreat = byId.GetValueOrDefault(a.ShooterId)?.PlayerThreat;
            playerComing.Add(new Coming(shooterThreat, dist / speed, IsShot: true));
        }
    }

    private (ulong Id, Vector3 Feet, Vector3 Forward, float Radius, Pressure Pressure, Threat? Threat) ResolveTarget(YardFighter f)
    {
        if (f.FocusTargetId == YardDefinitions.CompanionNumericId && Companion is { Alive: true } comp)
            return (comp.NumericId, comp.Feet, Facing.Forward(comp.Yaw), comp.Spec.BodyRadius, CompanionPressure, f.CompanionThreat);
        f.FocusTargetId = YardDefinitions.PlayerNumericId;
        return (YardDefinitions.PlayerNumericId, PlayerFeet, PlayerForward, PlayerRadius, PlayerPressure, f.PlayerThreat);
    }

    private void MoveToward(YardFighter f, Vector3 goal, float speed, float seconds)
    {
        Vector3 flatGoal = goal with { Y = 0f };
        Vector3 delta = flatGoal - f.Feet;
        float dist = delta.Length();
        if (dist < .05f) return;

        Vector3 stepTarget = flatGoal;
        float stride = MathF.Min(dist, speed * seconds);
        bool blockedDirect = StopsBody(f.Feet + Vector3.UnitY * .55f, flatGoal + Vector3.UnitY * .55f);
        if (blockedDirect && grid.Usable)
        {
            NavigationWaypointReadout nav = ground.Ask(grid.Id, f.Feet, flatGoal, MathF.Max(stride, 1.2f), visited: 2048);
            if (nav.Outcome == NavigationPathOutcome.Reached)
                stepTarget = nav.NextWaypoint with { Y = 0f };
            else if (nav.NearestPresent)
                stepTarget = nav.Nearest with { Y = 0f };
        }

        Vector3 dir = HorizontalDir(f.Feet, stepTarget);
        Vector3 candidate = f.Feet + dir * stride;

        // Soft separation from other living fighters and the player so bodies never stack on one spot.
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter other = fighters[i];
            if (other.NumericId == f.NumericId || !other.Alive || other.Bout == YardBout.Escaped) continue;
            PushApart(ref candidate, other.Feet, f.Spec.BodyRadius + other.Spec.BodyRadius + .12f);
        }
        PushApart(ref candidate, PlayerFeet, f.Spec.BodyRadius + PlayerRadius + .12f);

        if (YardMap.InBounds(Scenario, candidate, GateOpen) && !StopsBody(f.Feet + Vector3.UnitY * .55f, candidate + Vector3.UnitY * .55f))
        {
            f.Walked += Vector3.Distance(f.Feet, candidate);
            f.Feet = candidate;
            TurnToward(f, candidate + dir, seconds * 2f);
        }
    }

    private static void PushApart(ref Vector3 pos, Vector3 other, float minDist)
    {
        Vector3 d = (pos - other) with { Y = 0f };
        float lenSq = d.LengthSquared();
        if (lenSq >= minDist * minDist || lenSq < 1e-6f) return;
        float len = MathF.Sqrt(lenSq);
        pos += (d / len) * (minDist - len) * .5f;
    }

    private static void TurnToward(YardFighter f, Vector3 lookAt, float seconds)
    {
        Vector3 dir = (lookAt - f.Feet) with { Y = 0f };
        if (dir.LengthSquared() < 1e-6f) return;
        float targetYaw = Facing.Yaw(dir, f.Yaw);
        float diff = MathF.IEEERemainder(targetYaw - f.Yaw, MathF.Tau);
        float maxTurn = 7.5f * seconds;
        f.Yaw += Math.Clamp(diff, -maxTurn, maxTurn);
    }

    private bool CanSee(YardFighter observer, Vector3 targetPoint)
    {
        Vector3 to = (targetPoint - observer.Eye) with { Y = 0f };
        if (to.LengthSquared() < 1e-6f) return true;
        Vector3 forward = Facing.Forward(observer.Yaw);
        // Never sees behind their back (~105 deg half-FOV).
        if (Vector3.Dot(forward, Vector3.Normalize(to)) < -.26f) return false;
        return !StopsSight(observer.Eye, targetPoint);
    }

    private bool HasClearShotLine(YardFighter shooter, Vector3 targetFeet)
    {
        Vector3 from = shooter.Eye;
        Vector3 to = targetFeet + Vector3.UnitY * 1.25f;
        if (StopsSight(from, to)) return false;
        // Friendly fire check: never shoot through a living ally!
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter ally = fighters[i];
            if (ally.NumericId == shooter.NumericId || ally.Side != shooter.Side || !ally.Alive || ally.Bout == YardBout.Escaped) continue;
            if (DistanceSegmentPoint(from, to, ally.Middle) < ally.Spec.BodyRadius + .35f)
                return false;
        }
        return true;
    }

    private bool StopsSight(Vector3 from, Vector3 to) =>
        ground.Barriers.Stops(Reaching.Look, from, to)
        || (Scenario == YardScenario.Raiders && !GateOpen && YardMap.SegmentHitsShutGate(from, to));

    private bool StopsBody(Vector3 from, Vector3 to) =>
        ground.Barriers.Stops(Reaching.Body, from, to)
        || (Scenario == YardScenario.Raiders && !GateOpen && YardMap.SegmentHitsShutGate(from, to));

    private bool IsSlotReachable(MeleeBody target, Vector3 point, float bodyRadius)
    {
        if (!YardMap.InBounds(Scenario, point, GateOpen)) return false;
        if (grid.Usable && !ground.Admits(grid.Id, point)) return false;
        Vector3 targetMid = target.Feet + Vector3.UnitY * .7f;
        Vector3 slotMid = point + Vector3.UnitY * .7f;
        return !StopsBody(targetMid, slotMid);
    }

    private static ulong FindCurrentPresser(CombatGroup group)
    {
        Span<ulong> buf = stackalloc ulong[8];
        int n = group.AskOrder(buf);
        for (int i = 0; i < n; i++)
            if (group.PartOf(buf[i]) == GroupPart.Presses) return buf[i];
        return 0;
    }

    private static Vector3 HorizontalDir(Vector3 from, Vector3 to)
    {
        Vector3 d = (to - from) with { Y = 0f };
        float len = d.Length();
        return len > 1e-5f ? d / len : -Vector3.UnitZ;
    }

    private static float DistanceSegmentPoint(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-6f) return Vector3.Distance(a, p);
        float t = Math.Clamp(Vector3.Dot(p - a, ab) / lenSq, 0f, 1f);
        return Vector3.Distance(a + ab * t, p);
    }

    private void Emit(string what, string? who, string? by, bool hurts) =>
        OnHappening?.Invoke(what, who, by, hurts);

    internal YardFightSave Save() => new(
        Scenario,
        GateOpen,
        PreferInFront,
        Tactical,
        Clock,
        StepCount,
        PlayerFeet,
        PlayerForward,
        PlayerHealth,
        PlayerGuarding,
        PlayerSwingTimer,
        PlayerSwingHard,
        playerSwingHitDone,
        PlayerPressure.Left,
        CompanionPressure.Left,
        ShotsFired,
        FirstArrowsMissed,
        TurnHandoffs,
        PlayerHitsTaken,
        PlayerHitsDealt,
        CompanionHitsTaken,
        CompanionHitsDealt,
        nextArrowId,
        EnemyGroup.State,
        CompanionEnemyGroup?.State,
        [.. Yields.All],
        [.. fighters.Select(f => f.Save())],
        [.. arrows.Select(a => a.Save())],
        [.. calloutLog]);

    private void Restore(YardFightSave saved)
    {
        Clock = saved.Clock;
        StepCount = saved.StepCount;
        PlayerFeet = saved.PlayerFeet;
        PlayerForward = saved.PlayerForward;
        PlayerHealth = saved.PlayerHealth;
        PlayerGuarding = saved.PlayerGuarding;
        PlayerSwingTimer = saved.PlayerSwingTimer;
        PlayerSwingHard = saved.PlayerSwingHard;
        playerSwingHitDone = saved.PlayerSwingHitDone;
        PlayerPressure.Left = saved.PlayerPressureLeft;
        CompanionPressure.Left = saved.CompanionPressureLeft;
        ShotsFired = saved.ShotsFired;
        FirstArrowsMissed = saved.FirstArrowsMissed;
        TurnHandoffs = saved.TurnHandoffs;
        PlayerHitsTaken = saved.PlayerHitsTaken;
        PlayerHitsDealt = saved.PlayerHitsDealt;
        CompanionHitsTaken = saved.CompanionHitsTaken;
        CompanionHitsDealt = saved.CompanionHitsDealt;
        nextArrowId = saved.NextArrowId;

        EnemyGroup.State = saved.EnemyGroup;
        if (CompanionEnemyGroup is not null && saved.CompanionEnemyGroup is not null)
            CompanionEnemyGroup.State = saved.CompanionEnemyGroup;
        Yields.Restore(saved.Yields);

        foreach (YardFighterSave fs in saved.Fighters)
            if (byId.TryGetValue(fs.Id, out YardFighter? f)) f.Restore(fs);

        arrows.Clear();
        foreach (YardArrowSave a in saved.Arrows) arrows.Add(YardArrow.Restore(a));

        calloutLog.Clear();
        calloutLog.AddRange(saved.Callouts);
    }
}
