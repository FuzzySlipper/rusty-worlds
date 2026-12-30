using System.Numerics;
using System.Text.Json;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Holding;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using ActorHands = RustyWorlds.Actors.Hands;

namespace Crossroads.Holding;

/// <summary>Brief visual tracer streak for a fast shot so even a quick impact across the room reads clearly.</summary>
internal readonly record struct ShotTracer(Vector3 From, Vector3 To, double Since, bool Cold);

/// <summary>What a save keeps of the hands scene: Worlds states beside the game's own ammo and paused reload.</summary>
internal sealed record HoldingSave(
    LedgerState<HoldingKept, string> Ledger,
    DoingState PlayerDoing,
    DoingState TargetDoing,
    GuardState? PlayerGuard,
    StrikesState Strikes,
    HeldHandsState Hands,
    bool RifleLoaded,
    int ReserveRounds,
    float ReloadElapsed,
    bool ReloadPaused,
    bool ReloadSpent,
    int TotalSpends,
    int TotalHits,
    float LastContactAt,
    int Swaps,
    bool GuardHeld,
    double Now,
    bool DummyActive = false);

/// <summary>Health kept in the ledger for each actor in the hands scene.</summary>
internal sealed record HoldingKept(double? Health = null);

/// <summary>
/// Small public-API reference game for <see cref="HeldHands"/> (#13170 / #13198): two weapon props (1H blade, rifle carried in
/// the right hand with a support hand and a two-stage reload), a true 2H staff, an empty hand, an off-hand lantern, a right-hand
/// guard, and left-hand bolt and ready-ward spells, all stepping on one real <see cref="Strikes"/> and <see cref="Doing"/> timeline.
/// Two training posts sit in the room: a near post for melee blows (and optional slow sparring) and a 5 m far post for rifle
/// shots and bolts.
/// </summary>
internal sealed class HoldingGame : IActorMaker<HoldingKept, string>, IRosterRules, IHarmRules, IStrikeRules
{
    internal const string PlaceName = "hands-room";
    internal const string Blade = "blade", Rifle = "rifle", Staff = "staff", Lantern = "lantern";
    internal const string BladeSwing = "blade-swing", RifleShot = "rifle-shot", StaffSwing = "staff-swing", Punch = "punch", Bolt = "bolt", Ward = "ward", DummySwing = "dummy-swing";

    internal const float ReloadSpendAt = 0.40f;
    internal const float ReloadDuration = 0.90f;
    internal const float ReloadRegrip = 0.14f;
    internal const double FlashDuration = 0.70;
    internal const double TracerDuration = 0.12;
    internal const double PostJoltDuration = 0.30;
    internal const double NoticeDuration = 3.0;
    internal const double MuzzleFlashDuration = 0.11;
    internal const double MuzzleSmokeDuration = 0.52;
    private const float DummyPeriod = 2.40f;

    internal static readonly Vector3 PlayerStart = new(0, 0, 2.5f);
    /// <summary>Near post for blade, staff and punch (1.77 m front-left, inside melee arc without blocking center shots).</summary>
    internal static readonly Vector3 TargetStart = new(-0.85f, 0, 0.95f);
    /// <summary>Far post 5.0 m straight ahead for rifle shots and left-hand bolts.</summary>
    internal static readonly Vector3 FarTargetStart = new(0, 0, -2.5f);

    private static readonly StatId MaxHealth = StatId.Parse("max-health");
    private static readonly TrackId HealthTrack = TrackId.Parse("health");
    private static readonly BodySize Person = new(.3f, 1.75f);
    private static readonly string?[] CycleOrder = [Blade, Rifle, Staff, null];

    private static readonly Attack BladeAttack = new(BladeSwing, 2.6f, .25f, .35f) { Hands = ActorHands.Right, Lasts = .05f, Push = .25f };
    private static readonly Attack RifleAttack = new(RifleShot, 30f, .10f, .42f) { Hands = ActorHands.Both, Speed = 42f, Starts = .55f };
    private static readonly Attack StaffAttack = new(StaffSwing, 2.8f, .30f, .42f) { Hands = ActorHands.Both, Lasts = .06f, Push = .40f, Heavy = true };
    private static readonly Attack PunchAttack = new(Punch, 2.2f, .16f, .24f) { Hands = ActorHands.Right, Lasts = .04f };
    private static readonly Attack BoltAttack = new(Bolt, 30f, .25f, .30f)
    {
        Hands = ActorHands.Left, Speed = 12f, Starts = .40f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, FlinchBreaks = false, Slows = false },
    };
    private static readonly Attack WardAttack = new(Ward, 0f, .18f, .20f)
    {
        Hands = ActorHands.Left, As = Reaching.Spell,
        Cast = new(CastTo.Oneself) { Harms = false, FlinchBreaks = false, Slows = false, Holds = float.PositiveInfinity, HandsFree = false },
    };
    private static readonly Attack DummyAttack = new(DummySwing, 2.6f, .75f, .70f) { Hands = ActorHands.Right, Lasts = .08f };

    private static readonly Dictionary<string, Attack> AllAttacks = new()
    {
        [BladeSwing] = BladeAttack,
        [RifleShot] = RifleAttack,
        [StaffSwing] = StaffAttack,
        [Punch] = PunchAttack,
        [Bolt] = BoltAttack,
        [Ward] = WardAttack,
        [DummySwing] = DummyAttack,
    };

    private readonly Ledger<HoldingKept, string> ledger;
    private readonly Guard playerGuard = new();
    private readonly GuardValues guardValues = new();
    private readonly List<(string Deed, float At)> contacts = [];
    private readonly List<Flash> flashes = [];
    private readonly List<ShotTracer> tracers = [];
    private readonly Dictionary<ulong, Vector3> shotVisualOrigins = [];
    private readonly Queue<string> events = new();
    private Vector3 aim = -Vector3.UnitZ;
    private Vector3? eyes, gazeEyes;
    private bool guardHeld;
    private float stepStart, stepSeconds, dummyWait;

    internal HoldingGame(ISpatialService spatial, SpatialSession session, HoldingSave? saved = null)
    {
        Barriers = new Barriers(spatial, session);
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<HoldingKept, string>(this);
        if (saved is not null) ledger.Restore(saved.Ledger);
        Roster = new Roster(store, ledger, this);
        Harm = new Harm(ledger, Roster, this);
        Strikes = new Strikes(ledger, Roster, Harm, Barriers, this) { Log = new(NameOf) };
        Hands = new HeldHands(SpecOf);

        Player = ledger.Know(ActorOrigin.Named("player"));
        Target = ledger.Know(ActorOrigin.Named("post"));
        FarTarget = ledger.Know(ActorOrigin.Named("far-post"));

        if (saved is null)
        {
            Roster.Send(Player, Whereabouts.At(new Spot(PlaceName, PlayerStart, 0)));
            Roster.Send(Target, Whereabouts.At(new Spot(PlaceName, TargetStart, MathF.PI)));
            Roster.Send(FarTarget, Whereabouts.At(new Spot(PlaceName, FarTargetStart, MathF.PI)));
            Roster.Step(0);
            PlayerDoing.Guard = playerGuard;
            PlayerDoing.GuardTakes = ActorHands.Right;
            Hands.Equip(ActorHands.Right, Blade);
        }
        else
        {
            Roster.Belong(PlaceName, []);
            Roster.Step(0);
            if (Roster.TryGet(Player, out Actor? p))
            {
                Doing d = p.Get<Doing>();
                d.Guard = playerGuard;
                d.GuardTakes = ActorHands.Right;
                if (saved.PlayerGuard is GuardState gs) playerGuard.State = gs;
                d.State = saved.PlayerDoing;
            }
            if (Roster.TryGet(Target, out Actor? t))
                t.Get<Doing>().State = saved.TargetDoing;
            if (Roster.PresenceOf(FarTarget) == Presence.Away)
            {
                Roster.Send(FarTarget, Whereabouts.At(new Spot(PlaceName, FarTargetStart, MathF.PI)));
                Roster.Step(0);
            }
            Strikes.Restore(saved.Strikes, name => AllAttacks.GetValueOrDefault(name));
            Hands.Restore(saved.Hands);
            RifleLoaded = saved.RifleLoaded;
            ReserveRounds = saved.ReserveRounds;
            ReloadElapsed = saved.ReloadElapsed;
            ReloadPaused = saved.ReloadPaused;
            ReloadSpent = saved.ReloadSpent;
            TotalSpends = saved.TotalSpends;
            TotalHits = saved.TotalHits;
            LastContactAt = saved.LastContactAt;
            Swaps = saved.Swaps;
            guardHeld = saved.GuardHeld;
            DummyActive = saved.DummyActive;
            Now = saved.Now;
        }
    }

    internal static HeldItemSpec SpecOf(string? item) => item switch
    {
        null => new() { Occupies = ActorHands.None, SwitchWhen = SwitchWhen.AfterRecovery, LowerSeconds = .11f, RaiseSeconds = .13f, RegripSeconds = .08f },
        Blade => new() { Occupies = ActorHands.Right, SwitchWhen = SwitchWhen.AfterRecovery, LowerSeconds = .15f, RaiseSeconds = .19f, RegripSeconds = .10f },
        Rifle => new() { Occupies = ActorHands.Right, UsesSupport = true, SwitchWhen = SwitchWhen.AfterRecovery, LowerSeconds = .24f, RaiseSeconds = .30f, RegripSeconds = ReloadRegrip },
        Staff => new() { Occupies = ActorHands.Both, SwitchWhen = SwitchWhen.AfterRecovery, LowerSeconds = .26f, RaiseSeconds = .32f, RegripSeconds = .14f },
        Lantern => new() { Occupies = ActorHands.Left, SwitchWhen = SwitchWhen.AfterRecovery, LowerSeconds = .12f, RaiseSeconds = .16f, RegripSeconds = .08f },
        _ => new(),
    };

    internal Barriers Barriers { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Strikes Strikes { get; }
    internal HeldHands Hands { get; }
    internal ActorId Player { get; }
    internal ActorId Target { get; }
    internal ActorId FarTarget { get; }
    internal Doing PlayerDoing => Roster.TryGet(Player, out Actor? a) ? a.Get<Doing>() : throw new InvalidOperationException();
    internal Doing TargetDoing => Roster.TryGet(Target, out Actor? a) ? a.Get<Doing>() : throw new InvalidOperationException();
    internal Guard PlayerGuard => playerGuard;
    internal bool GuardHeld => guardHeld;

    internal bool RifleLoaded { get; private set; } = true;
    internal int ReserveRounds { get; private set; } = 6;
    internal float ReloadElapsed { get; private set; }
    internal bool ReloadPaused { get; private set; }
    internal bool ReloadSpent { get; private set; }
    internal float ReloadProgress => Math.Clamp(ReloadElapsed / ReloadDuration, 0f, 1f);
    internal int TotalSpends { get; private set; }
    internal int TotalHits { get; private set; }
    internal float LastContactAt { get; private set; } = -1f;
    internal IReadOnlyList<(string Deed, float At)> Contacts => contacts;
    internal int Swaps { get; private set; }
    internal double Now { get; private set; }
    internal bool HideView { get; set; }
    internal bool DummyActive { get; set; }

    /// <summary>Most recent hit/action line shown to the player for a few seconds.</summary>
    internal string? StatusLine { get; private set; }
    internal double StatusAt { get; private set; } = -100;
    internal string? LastHitBy { get; private set; }
    internal string? LastHitTarget { get; private set; }
    internal double NearPostHitAt { get; private set; } = -100;
    internal bool NearPostHitCold { get; private set; }
    internal Vector3 NearPostHitWay { get; private set; } = -Vector3.UnitZ;
    internal double FarPostHitAt { get; private set; } = -100;
    internal bool FarPostHitCold { get; private set; }
    internal Vector3 FarPostHitWay { get; private set; } = -Vector3.UnitZ;
    internal double MuzzleFlashAt { get; private set; } = -100;
    internal double DryClickAt { get; private set; } = -100;
    internal double GuardCaughtAt { get; private set; } = -100;
    internal double WardAbsorbedAt { get; private set; } = -100;
    internal int Sounded { get; private set; }
    internal IReadOnlyList<Flash> Flashes => flashes;
    internal IReadOnlyList<ShotTracer> Tracers => tracers;
    internal IEnumerable<string> Events => events;

    internal string NameOf(ActorId who) => ledger.OriginOf(who).Name;
    internal double TargetHealth => Roster.TryGet(Target, out Actor? a) ? a.Get<StatsComponent>().GetTrack(HealthTrack).Current : 0;

    internal void Look(Vector3 forward)
    {
        if (forward.LengthSquared() > 1e-6f) aim = Vector3.Normalize(forward);
    }

    internal void Look(in Gaze gaze)
    {
        gazeEyes = gaze.Eyes;
        Look(gaze.Forward);
    }

    internal void SeenFrom(Vector3? eyePosition) => eyes = eyePosition;

    /// <summary>Visual world-space muzzle or left-palm origin for <paramref name="shot"/> so shots leave the weapon/hand and join the true path within 2 m.</summary>
    internal Vector3 VisualOriginOf(in RustyWorlds.Actors.Shot shot) =>
        shotVisualOrigins.TryGetValue(shot.Attack.Deed, out Vector3 origin) ? origin : shot.At - shot.Way * shot.Gone;

    private Vector3 CurrentVisualOrigin(bool isBolt)
    {
        Vector3 eyePos = eyes ?? gazeEyes ?? (Roster.StandingOf(Player).Feet + Vector3.UnitY * 1.62f);
        Vector3 forward = aim.LengthSquared() > 1e-6f ? Vector3.Normalize(aim) : -Vector3.UnitZ;
        Vector3 rawRight = Vector3.Cross(forward, Vector3.UnitY);
        Vector3 right = rawRight.LengthSquared() > 1e-6f ? Vector3.Normalize(rawRight) : Vector3.UnitX;
        Vector3 up = Vector3.Cross(right, forward);
        return isBolt
            ? eyePos + right * -0.17f + up * -0.09f + forward * 0.62f
            : eyePos + right * 0.21f + up * -0.17f + forward * 0.92f;
    }

    /// <summary>Side-effect-free check for whether the right hand can pull the trigger or swing right now (a ready empty rifle may still dry-fire click).</summary>
    internal Refusal? CanAttemptStrike()
    {
        string? item = Hands.ReadyOf(ActorHands.Right);
        if (Hands.Sample(ActorHands.Right, PlayerDoing).Phase != HeldPhase.Ready)
            return new(RefusalKind.NotReady, "Your right hand is still changing.");
        ActorHands needs = item is Rifle or Staff ? ActorHands.Both : ActorHands.Right;
        if (!Hands.CanAct(ActorHands.Right, PlayerDoing, needs))
            return new(RefusalKind.NotReady, "Your hands are not free yet.");
        return null;
    }

    internal Refusal? CanStrike()
    {
        if (CanAttemptStrike() is Refusal no) return no;
        if (Hands.ReadyOf(ActorHands.Right) == Rifle && !RifleLoaded)
            return new(RefusalKind.AgainstTheRules, "empty, F loads it");
        return null;
    }

    internal Refusal? BeginStrike()
    {
        if (CanAttemptStrike() is Refusal no) return no;
        string? item = Hands.ReadyOf(ActorHands.Right);
        if (item == Rifle && !RifleLoaded)
        {
            DryClickAt = Now;
            TellStatus("Rifle empty, F loads it.");
            Sound("click");
            return new(RefusalKind.AgainstTheRules, "empty, F loads it");
        }
        if (Hands.IsWorking) PauseReload();
        string deed = item switch
        {
            Blade => BladeSwing,
            Rifle => RifleShot,
            Staff => StaffSwing,
            _ => Punch,
        };
        if (!Strikes.Begin(Player, deed, aim: aim))
            return new(RefusalKind.NotReady, "You cannot strike right now.");
        if (item == Rifle) RifleLoaded = false;
        else Sound("swing");
        return null;
    }

    internal Refusal? CanBolt()
    {
        if (!Hands.CanAct(ActorHands.Left, PlayerDoing, ActorHands.Left))
            return new(RefusalKind.NotReady, "Your left hand is not free.");
        return null;
    }

    internal Refusal? BeginBolt()
    {
        if (CanBolt() is Refusal no) return no;
        if (!Strikes.Begin(Player, Bolt, aim: aim))
            return new(RefusalKind.NotReady, "Your left hand is busy.");
        Sound("bolt-cast");
        return null;
    }

    internal Refusal? CanWard()
    {
        HandState left = PlayerDoing.Of(ActorHands.Left);
        if (left.Ready is not null || left.Is is DoingIs.Warning or DoingIs.Committed) return null;
        if (!Hands.CanAct(ActorHands.Left, PlayerDoing, ActorHands.Left))
            return new(RefusalKind.NotReady, "Your left hand is not free.");
        return null;
    }

    internal Refusal? ToggleWard()
    {
        HandState left = PlayerDoing.Of(ActorHands.Left);
        if (left.Ready is not null || left.Is is DoingIs.Warning or DoingIs.Committed)
        {
            Strikes.PutsAway(Player, ActorHands.Left);
            TellStatus("Ward lowered.");
            return null;
        }
        if (CanWard() is Refusal no) return no;
        if (!Strikes.Begin(Player, Ward, aim: aim, holds: true))
            return new(RefusalKind.NotReady, "Your left hand is busy.");
        Sound("ward");
        TellStatus("Left-hand ward up.");
        return null;
    }

    internal void SetGuard(bool up)
    {
        guardHeld = up;
        if (up) playerGuard.Press();
        else playerGuard.Release();
    }

    internal void ToggleGuard() => SetGuard(!guardHeld);

    internal void ToggleDummy()
    {
        DummyActive = !DummyActive;
        dummyWait = 0.8f;
        TellStatus(DummyActive ? "Near post now swings slowly (hold right-click to guard, V for ward)." : "Near post is still again.");
    }

    internal Refusal? SelectRight(string? item)
    {
        if (item is not (null or Blade or Rifle or Staff))
            return new(RefusalKind.AgainstTheRules, $"Unknown item '{item}'.");
        if (Hands.Select(ActorHands.Right, item))
            PauseReload();
        return null;
    }

    internal void CycleRight()
    {
        string? cur = Hands.RequestedOf(ActorHands.Right);
        int idx = Array.IndexOf(CycleOrder, cur);
        string? next = CycleOrder[(idx + 1) % CycleOrder.Length];
        SelectRight(next);
    }

    internal void ToggleLantern()
    {
        string? cur = Hands.RequestedOf(ActorHands.Left);
        if (Hands.Select(ActorHands.Left, cur == Lantern ? null : Lantern))
            PauseReload();
    }

    internal void ToggleStow()
    {
        if (Hands.Sample(ActorHands.Right, PlayerDoing).IsStowed)
            Hands.Draw(ActorHands.Right);
        else if (Hands.Stow(ActorHands.Right))
            PauseReload();
    }

    internal Refusal? CanPrime()
    {
        if (Hands.RequestedOf(ActorHands.Right) != Rifle)
            return new(RefusalKind.AgainstTheRules, "Only the rifle can be primed.");
        if (Hands.IsWorking) return null;
        if (RifleLoaded)
            return new(RefusalKind.AgainstTheRules, "The rifle is already loaded.");
        if (!ReloadSpent && ReserveRounds <= 0)
            return new(RefusalKind.AgainstTheRules, "No reserve rounds left.");
        return null;
    }

    internal Refusal? TogglePrime()
    {
        if (CanPrime() is Refusal no) return no;
        if (Hands.IsWorking)
        {
            PauseReload();
            TellStatus($"Rifle prime paused ({ReloadProgress * 100:0}%).");
            return null;
        }
        bool resuming = ReloadElapsed > 0f;
        ReloadPaused = false;
        Hands.BeginWork(ActorHands.Right, needsHands: ActorHands.Both, regripSeconds: resuming ? ReloadRegrip : 0f);
        return null;
    }

    private void PauseReload()
    {
        Hands.EndWork(ActorHands.Right);
        if (ReloadElapsed > 0f && !RifleLoaded) ReloadPaused = true;
    }

    internal void Step(float seconds, Vector3 playerFeet)
    {
        if (seconds <= 0f) return;
        Roster.Walk(Player, playerFeet, Facing.Yaw(aim));

        // 1. Step HeldHands BEFORE Strikes.Step so active action phases bound lowering & work identically in short and long steps.
        HeldStep heldStep = Hands.Step(seconds, PlayerDoing);
        if (heldStep.Right.Swapped)
        {
            Swaps++;
            StatusLine = null;
        }
        if (heldStep.Left.Swapped) Swaps++;
        if (heldStep.Right.Interrupted && ReloadElapsed > 0f && !RifleLoaded) ReloadPaused = true;

        // 2. Advance two-stage rifle reload strictly by WorkAvailable (exact single spend at ReloadSpendAt).
        if (heldStep.Right.WorkAvailable > 0f && !RifleLoaded && Hands.ShownOf(ActorHands.Right) == Rifle)
        {
            float before = ReloadElapsed;
            ReloadElapsed = MathF.Min(ReloadDuration, ReloadElapsed + heldStep.Right.WorkAvailable);
            if (!ReloadSpent && before < ReloadSpendAt && ReloadElapsed >= ReloadSpendAt)
            {
                if (ReserveRounds > 0)
                {
                    ReserveRounds--;
                    TotalSpends++;
                    ReloadSpent = true;
                    Sound("reload-spend");
                }
                else
                {
                    PauseReload();
                }
            }
            if (ReloadElapsed >= ReloadDuration && ReloadSpent)
            {
                RifleLoaded = true;
                ReloadElapsed = 0f;
                ReloadPaused = false;
                ReloadSpent = false;
                Hands.EndWork(ActorHands.Right);
                Sound("reload-done");
                TellStatus("Rifle loaded.");
            }
        }

        // 3. Optional sparring dummy: slow telegraphed swing from the near post so guard and ward can be tested live.
        if (DummyActive && TargetDoing.IsFree(ActorHands.Right))
        {
            dummyWait -= seconds;
            if (dummyWait <= 0f)
            {
                Vector3 toPlayer = Roster.StandingOf(Player).Middle - Roster.StandingOf(Target).Middle;
                if (toPlayer.LengthSquared() > 1e-4f)
                {
                    Strikes.Begin(Target, DummySwing, aim: Vector3.Normalize(toPlayer));
                    dummyWait = DummyPeriod;
                }
            }
        }

        // 4. Step guard, then real Strikes (tracking step bounds so contact/release timestamps use the real combat timeline).
        stepStart = (float)Now;
        stepSeconds = seconds;
        GuardHands guardHands = PlayerDoing.IsFree(ActorHands.Right) ? GuardHands.Free : GuardHands.Taken;
        PlayerDoing.Guards(seconds, new GuardNow { Values = guardValues, Breath = 100, Hands = guardHands });
        Strikes.Step(seconds);
        Now += seconds;
        stepSeconds = 0f;

        // Expire old visual flashes and tracers.
        flashes.RemoveAll(f => Now - f.Since >= FlashDuration);
        tracers.RemoveAll(t => Now - t.Since >= TracerDuration);
    }

    internal HoldingSave Save() => new(
        ledger.Read(),
        PlayerDoing.State,
        TargetDoing.State,
        playerGuard.State,
        Strikes.Save(),
        Hands.State,
        RifleLoaded,
        ReserveRounds,
        ReloadElapsed,
        ReloadPaused,
        ReloadSpent,
        TotalSpends,
        TotalHits,
        LastContactAt,
        Swaps,
        guardHeld,
        Now,
        DummyActive);

    // IActorMaker / IRosterRules / IHarmRules / IStrikeRules
    public void Make(ActorId who, Actor actor, ActorOrigin origin, HoldingKept? kept, string? notes)
    {
        actor.Add(new Body(Person));
        actor.Add(new Side(origin.Name == "player" ? "player" : "target"));
        actor.Add(new Doing());
        StatsComponent stats = new();
        Stat max = new(1000);
        stats.AddStat(MaxHealth, max);
        Track hp = new(max);
        if (kept?.Health is double h) hp.SetCurrent(h);
        stats.AddTrack(HealthTrack, hp);
        actor.Add(stats);
    }

    public HoldingKept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track hp = actor.Get<StatsComponent>().GetTrack(HealthTrack);
        return hp.Current < hp.MaximumValue ? new(hp.Current) : null;
    }

    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Vector3 SceneOffset(string place) => Vector3.Zero;
    public bool Together(string place, string other) => place == other;
    public Spot Innermost(in Spot at) => at;
    public bool Within(string place, string around) => place == around;
    public Spot? Directed(ActorId who, string director, double moment) => null;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    public TrackId Health => HealthTrack;
    public bool Protects(ActorId who, ActorOrigin origin) => true;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Down;
    public void FateChanged(in FateChange change, Actor actor) { }

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return AllAttacks.TryGetValue(deed, out Attack? attack) ? attack : null;
    }

    public bool Spares(ActorId by, ActorId met) => by == met || (by != Player && met != Player);

    public Vector3? OriginOf(ActorId who, Attack attack, in Standing own) => who == Player ? gazeEyes : null;

    public bool LetsGo(ActorId who, Actor actor, Attack attack)
    {
        if (who == Player)
        {
            float releaseAt = RealMomentOf(attack);
            contacts.Add((attack.Name, releaseAt));
            LastContactAt = releaseAt;
            if (attack.Speed > 0f)
                shotVisualOrigins[attack.Deed] = CurrentVisualOrigin(attack.Name == Bolt);
            if (attack.Name == RifleShot)
            {
                MuzzleFlashAt = Now;
                Sound("rifle");
            }
        }
        return true;
    }

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        if (met == Player)
        {
            if (playerGuard.Does is GuardIs.Up or GuardIs.Rising)
            {
                GuardCaughtAt = Now;
                flashes.Add(new(Roster.StandingOf(Player).Middle + aim * 0.55f, 0.45f, Now, Cold: false));
                Sound("guard-stop");
                TellStatus("Your guard stopped the dummy's blow.");
                return null;
            }
            if (PlayerDoing.Of(ActorHands.Left).Ready is not null)
            {
                WardAbsorbedAt = Now;
                flashes.Add(new(Roster.StandingOf(Player).Middle + aim * 0.6f, 0.65f, Now, Cold: true));
                Sound("ward-stop");
                TellStatus("Your ward absorbed the dummy's blow.");
                return null;
            }
            Sound("hit");
            TellStatus("Dummy struck you — hold right-click to guard or press V for ward.");
            return new(1, attack.Name, who);
        }

        TotalHits++;
        if (attack.Speed <= 0f)
        {
            float contactAt = RealMomentOf(attack);
            contacts.Add((attack.Name, contactAt));
            LastContactAt = contactAt;
        }
        string label = LabelOf(attack.Name);
        LastHitBy = label;
        LastHitTarget = NameOf(met);
        bool cold = attack.Name == Bolt;
        Standing hit = Roster.StandingOf(met);
        Vector3 way = Vector3.Normalize(hit.Middle - Roster.StandingOf(who).Middle);
        if (met == FarTarget)
        {
            FarPostHitAt = Now;
            FarPostHitCold = cold;
            FarPostHitWay = way;
        }
        else
        {
            NearPostHitAt = Now;
            NearPostHitCold = cold;
            NearPostHitWay = way;
        }
        if (attack.Speed <= 0f)
        {
            flashes.Add(new(hit.Middle - way * 0.25f + Vector3.UnitY * 0.15f, 0.55f, Now, Cold: false));
            Sound("hit");
        }
        string postName = met == FarTarget ? "Far post" : "Near post";
        TellStatus($"{postName} struck by {label} ({TotalHits} total).");
        return new(12, attack.Name, who);
    }

    public void Ended(in ShotEnd end)
    {
        bool cold = end.Shot.Attack.Name == Bolt;
        Vector3 start = shotVisualOrigins.Remove(end.Shot.Attack.Deed, out Vector3 visual)
            ? visual
            : end.Shot.At - end.Shot.Way * end.Shot.Gone;
        tracers.Add(new(start, end.Shot.At, Now, cold));
        flashes.Add(new(end.Shot.At, cold ? 0.95f : 0.65f, Now, Cold: cold));
        if (end.On == EndedOn.Somebody)
            Sound(cold ? "bolt-hit" : "rifle-hit");
        else if (cold)
            Sound("bolt-miss");
    }

    internal static string LabelOf(string deed) => deed switch
    {
        BladeSwing => "blade",
        RifleShot => "rifle shot",
        StaffSwing => "staff",
        Punch => "punch",
        Bolt => "bolt",
        _ => deed,
    };

    private void TellStatus(string message) => (StatusLine, StatusAt) = (message, Now);

    private void Sound(string name)
    {
        Sounded++;
        events.Enqueue(name);
        while (events.Count > 12) events.Dequeue();
    }

    private float RealMomentOf(Attack attack)
    {
        float overshoot = MathF.Max(0f, PlayerDoing.Of(attack.Hands).Into - attack.WindUp);
        return MathF.Max(stepStart, stepStart + stepSeconds - overshoot);
    }
}
