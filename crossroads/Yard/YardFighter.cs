using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Yard;

/// <summary>The snapshot of what a yard fighter sees when weighing their <see cref="Chooser{T}"/> list.</summary>
internal readonly record struct YardMoment(
    GroupPart Part,
    Heart Heart,
    bool HasTarget,
    bool CanSeeTarget,
    bool InReach,
    bool HasClearShotLine,
    bool HasMeleeTurn,
    bool TargetGuarding,
    bool IsRanged,
    bool IsWavering,
    bool IsBroken,
    bool GateOpen,
    bool Cornered,
    bool CanYield,
    bool HasCoverPoint,
    float Distance,
    bool HasArrows = true);

/// <summary>Plain saveable snapshot of one fighter in the yard or road.</summary>
internal sealed record YardFighterSave(
    ulong Id,
    string Name,
    YardFighterKind Kind,
    string Side,
    bool IsLeader,
    bool IsCompanion,
    Vector3 Feet,
    float Yaw,
    float Health,
    float Walked,
    bool KnowsPlayer,
    bool AnnouncedSpotted,
    Vector3 LastKnownPlayerFeet,
    double LastNoticedAt,
    ulong FocusTargetId,
    DoingIs ActionState,
    float ActionTimer,
    float Cooldown,
    float AimTimer,
    float LateWaiting,
    bool ShotHitSettled,
    Spared ShotSpared,
    bool HoldsActiveTurn,
    Vector3 AttackDir,
    YardBout Bout,
    float BoutFor,
    bool KnowsLeaderFell,
    ulong[] KnownLosses,
    bool HasWeaponDropped,
    Vector3 DroppedWeaponFeet,
    ChoosingState Chooser,
    CourageState Courage,
    ThreatState? PlayerThreat,
    ThreatState? CompanionThreat,
    MeleeTurnKind LastPlaceKind,
    Vector3 LastPlacePoint,
    bool LastPlaceStanding,
    ulong LastPlaceTargetId,
    int ArrowsLeft,
    uint CombatDiceState,
    ulong LastAttackerId,
    double NextFarAt,
    double? FledAt,
    Vector3 FledFrom,
    Vector3 FledDir,
    float FledDistance,
    bool BoundAtWell,
    bool FetchedHelp);

/// <summary>
/// One fighter (raider, wolf, or companion) in the yard or road simulation.
/// Owns their own knowledge (never omniscient), <see cref="Chooser{T}"/>, <see cref="Courage"/>, and melee/ranged action state.
/// </summary>
internal sealed class YardFighter
{
    internal const string
        ActStrike = "strike",
        ActShoot = "shoot",
        ActCloseIn = "close-in",
        ActHoldReady = "hold-ready",
        ActFlank = "flank",
        ActCover = "cover",
        ActReposition = "reposition",
        ActFetchHelp = "fetch-help",
        ActFlee = "flee",
        ActYield = "yield",
        ActWait = "wait";

    private static readonly Choice<YardMoment>[] Choices =
    [
        new(ActYield, static (in YardMoment m) =>
            !m.IsBroken ? Worth.Cannot("still steady or wavering")
            : !m.CanYield ? Worth.Cannot("this kind never yields")
            : !m.Cornered ? Worth.Cannot("can still run")
            : Worth.Of(120f, "broken and cornered")),

        new(ActFlee, static (in YardMoment m) =>
            !m.IsBroken ? Worth.Cannot("still steady or wavering")
            : m.Cornered && m.CanYield ? Worth.Cannot("cornered with no escape")
            : Worth.Of(100f, "broken heart")),

        new(ActFetchHelp, static (in YardMoment m) =>
            m.IsBroken ? Worth.Cannot("broken")
            : m.Part != GroupPart.FetchesHelp ? Worth.Cannot("not assigned to fetch help")
            : Worth.Of(95f, "running for reinforcements")),

        new(ActShoot, static (in YardMoment m) =>
            m.IsBroken ? Worth.Cannot("broken")
            : !m.IsRanged ? Worth.Cannot("no bow")
            : !m.HasArrows ? Worth.Cannot("out of arrows")
            : !m.HasTarget ? Worth.Cannot("no target")
            : !m.HasClearShotLine ? Worth.Cannot("line blocked by wall or ally")
            : m.Distance > 16f ? Worth.Cannot("out of bow range")
            : Worth.Of(75f, "clear line of fire").And(m.Part == GroupPart.Shoots ? 20f : 0f, "assigned to shoot").And(m.IsWavering ? -20f : 0f, "wavering")),

        new(ActStrike, static (in YardMoment m) =>
            m.IsBroken ? Worth.Cannot("broken")
            : m.IsRanged && m.HasArrows ? Worth.Cannot("uses a bow")
            : !m.HasTarget ? Worth.Cannot("no target")
            : !m.InReach ? Worth.Cannot("out of reach")
            : !m.HasMeleeTurn ? Worth.Cannot("waiting for place and turn")
            : Worth.Of(70f, "in reach with the turn")
                .And(m.Part == GroupPart.Presses ? 25f : m.Part == GroupPart.Flanks ? 15f : 0f, "group part")
                .And(m.TargetGuarding ? -10f : 10f, m.TargetGuarding ? "target guards" : "opening")
                .And(m.IsWavering ? -15f : 0f, "wavering")),

        new(ActFlank, static (in YardMoment m) =>
            m.IsBroken ? Worth.Cannot("broken")
            : !m.HasTarget ? Worth.Cannot("no target")
            : m.Part != GroupPart.Flanks ? Worth.Cannot("not flanking")
            : Worth.Of(60f, "going round the side").And(m.IsWavering ? -10f : 0f, "wavering")),

        new(ActCover, static (in YardMoment m) =>
            m.IsBroken ? Worth.Cannot("broken")
            : !m.HasTarget ? Worth.Cannot("no target")
            : m.Part != GroupPart.Covers || !m.HasCoverPoint ? Worth.Cannot("not covering a shooter")
            : Worth.Of(58f, "screening the archer")),

        new(ActHoldReady, static (in YardMoment m) =>
            m.IsBroken ? Worth.Cannot("broken")
            : !m.HasTarget || (m.IsRanged && m.HasArrows) ? Worth.Cannot("not waiting in melee")
            : m.Part != GroupPart.Next ? Worth.Cannot("not next in line")
            : Worth.Of(52f, "ready ring, blade up").And(m.IsWavering ? 12f : 0f, "cautious")),

        new(ActCloseIn, static (in YardMoment m) =>
            m.IsBroken ? Worth.Cannot("broken")
            : !m.HasTarget || (m.IsRanged && m.HasArrows) ? Worth.Cannot("not closing for melee")
            : Worth.Of(45f, "closing in").And(m.Part == GroupPart.Presses ? 20f : 0f, "pressing").And(m.IsWavering ? -12f : 0f, "wavering")),

        new(ActReposition, static (in YardMoment m) =>
            m.IsBroken ? Worth.Cannot("broken")
            : !m.HasTarget || !m.IsRanged || !m.HasArrows ? Worth.Cannot("not seeking line of fire")
            : Worth.Of(48f, "seeking clear line")),

        new(ActWait, static (in YardMoment m) =>
            Worth.Of(10f, "holding position")),
    ];

    internal readonly ulong NumericId;
    internal readonly ActorId ActorId;
    internal readonly string Name;
    internal readonly string Side;
    internal readonly YardFighterSpec Spec;
    internal readonly bool IsLeader;
    internal readonly bool IsCompanion;
    internal readonly Chooser<YardMoment> Chooser;
    internal readonly Dice CombatDice;
    internal readonly Courage Heart;
    internal readonly HashSet<ulong> KnownLosses = [];

    internal Vector3 Feet;
    internal float Yaw;
    internal float Health;
    internal float Walked;
    internal int ArrowsLeft;

    // Strictly local knowledge — never omniscient.
    internal bool KnowsPlayer;
    internal bool AnnouncedSpotted;
    internal Vector3 LastKnownPlayerFeet;
    internal double LastNoticedAt;
    internal ulong FocusTargetId;
    internal ulong LastAttackerId;

    // Combat action state.
    internal DoingIs ActionState = DoingIs.Free;
    internal float ActionTimer;
    internal float Cooldown;
    internal float AimTimer;
    internal float LateWaiting;
    internal bool ShotHitSettled;
    internal Spared ShotSpared;
    internal bool HoldsActiveTurn;
    internal Vector3 AttackDir = -Vector3.UnitZ;
    internal double NextFarAt;

    // Morale, flight & aftermath state (preserved identically across Near <-> Far and save/load).
    internal YardBout Bout = YardBout.Fights;
    internal float BoutFor;
    internal bool KnowsLeaderFell;
    internal bool HasWeaponDropped;
    internal Vector3 DroppedWeaponFeet;
    internal double? FledAt;
    internal Vector3 FledFrom;
    internal Vector3 FledDir = Vector3.UnitZ;
    internal float FledDistance;
    internal bool BoundAtWell;
    internal bool FetchedHelp;

    // Latest melee-circle placement and per-target pressure threats.
    internal MeleeTurn LastPlace;
    internal ulong LastPlaceTargetId;
    internal Threat? PlayerThreat;
    internal Threat? CompanionThreat;

    internal YardFighter(ulong id, string name, string side, YardFighterSpec spec, Vector3 feet, float yaw, bool isLeader, bool isCompanion, CourageValues courageValues, ulong fightSeed = 0)
    {
        NumericId = id;
        ActorId = new ActorId(id);
        Name = name;
        Side = side;
        Spec = spec;
        IsLeader = isLeader;
        IsCompanion = isCompanion;
        Feet = feet;
        Yaw = yaw;
        Health = spec.MaxHealth;
        ArrowsLeft = spec.StartingArrows;
        FocusTargetId = YardDefinitions.PlayerNumericId;
        uint chooserSeed = fightSeed == 0 ? (uint)(id * 31 + 7) : MixSeed(fightSeed, id, 1);
        uint combatSeed = MixSeed(fightSeed == 0 ? 1UL : fightSeed, id, 2);
        Chooser = new Chooser<YardMoment>(Choices, new ChooserValues { Nearly = .85f, Clearly = 1.2f, Every = .33f, Answers = .25f }, new Dice(chooserSeed));
        CombatDice = new Dice(combatSeed);
        Heart = new Courage(courageValues);
        LastPlace = new MeleeTurn(MeleeTurnKind.OnItsWay, feet);
    }

    internal static uint MixSeed(ulong fightSeed, ulong actorId, ulong salt)
    {
        ulong x = unchecked(fightSeed * 0x9E3779B97F4A7C15UL ^ actorId * 0xBF58476D1CE4E5B9UL ^ salt * 0x94D049BB133111EBUL);
        x ^= x >> 30;
        x = unchecked(x * 0xBF58476D1CE4E5B9UL);
        x ^= x >> 27;
        x = unchecked(x * 0x94D049BB133111EBUL);
        x ^= x >> 31;
        return (uint)(x == 0 ? 1UL : x);
    }

    internal bool Alive => Health > 0f;
    internal bool ActiveInCombat => Alive && Bout is YardBout.Fights or YardBout.FetchesHelp;
    internal bool Broken => !Alive || Bout is YardBout.Runs or YardBout.Escaped or YardBout.Yields || Heart.Is == RustyWorlds.Actors.Heart.Broken;
    internal bool Wavering => Alive && Bout == YardBout.Fights && Heart.Is == RustyWorlds.Actors.Heart.Wavering;
    internal bool Striking => Alive && ActionState is DoingIs.Warning or DoingIs.Strike;
    internal bool Recovering => Alive && ActionState == DoingIs.Recovery;
    internal bool EffectiveRanged => Spec.IsRanged && ArrowsLeft > 0;
    internal float EffectiveMeleeReach => Spec.IsRanged ? 1.75f : Spec.Reach;
    internal float HealthShare => Math.Clamp(Health / Spec.MaxHealth, 0f, 1f);
    internal Vector3 Eye => Feet + Vector3.UnitY * (Spec.BodyHeight * .82f);
    internal Vector3 Middle => Feet + Vector3.UnitY * (Spec.BodyHeight * .52f);
    internal string CurrentChoice => Chooser.Chosen?.Name ?? ActWait;

    internal bool InReachOf(Vector3 targetFeet)
    {
        Vector3 d = (targetFeet - Feet) with { Y = 0f };
        float reach = EffectiveMeleeReach;
        return d.LengthSquared() <= (reach + .15f) * (reach + .15f);
    }

    internal MeleeBody ToMeleeBody() => new(NumericId, Feet, Spec.BodyRadius);

    internal YardFighterSave Save() => new(
        NumericId,
        Name,
        Spec.Kind,
        Side,
        IsLeader,
        IsCompanion,
        Feet,
        Yaw,
        Health,
        Walked,
        KnowsPlayer,
        AnnouncedSpotted,
        LastKnownPlayerFeet,
        LastNoticedAt,
        FocusTargetId,
        ActionState,
        ActionTimer,
        Cooldown,
        AimTimer,
        LateWaiting,
        ShotHitSettled,
        ShotSpared,
        HoldsActiveTurn,
        AttackDir,
        Bout,
        BoutFor,
        KnowsLeaderFell,
        [.. KnownLosses.Order()],
        HasWeaponDropped,
        DroppedWeaponFeet,
        Chooser.State,
        Heart.State,
        PlayerThreat?.State,
        CompanionThreat?.State,
        LastPlace.Kind,
        LastPlace.Point,
        LastPlace.Standing,
        LastPlaceTargetId,
        ArrowsLeft,
        CombatDice.State,
        LastAttackerId,
        NextFarAt,
        FledAt,
        FledFrom,
        FledDir,
        FledDistance,
        BoundAtWell,
        FetchedHelp);

    internal void Restore(YardFighterSave saved)
    {
        Feet = saved.Feet;
        Yaw = saved.Yaw;
        Health = saved.Health;
        Walked = saved.Walked;
        KnowsPlayer = saved.KnowsPlayer;
        AnnouncedSpotted = saved.AnnouncedSpotted;
        LastKnownPlayerFeet = saved.LastKnownPlayerFeet;
        LastNoticedAt = saved.LastNoticedAt;
        FocusTargetId = saved.FocusTargetId;
        ActionState = saved.ActionState;
        ActionTimer = saved.ActionTimer;
        Cooldown = saved.Cooldown;
        AimTimer = saved.AimTimer;
        LateWaiting = saved.LateWaiting;
        ShotHitSettled = saved.ShotHitSettled;
        ShotSpared = saved.ShotSpared;
        HoldsActiveTurn = saved.HoldsActiveTurn;
        AttackDir = saved.AttackDir;
        Bout = saved.Bout;
        BoutFor = saved.BoutFor;
        KnowsLeaderFell = saved.KnowsLeaderFell;
        KnownLosses.Clear();
        foreach (ulong lost in saved.KnownLosses) KnownLosses.Add(lost);
        HasWeaponDropped = saved.HasWeaponDropped;
        DroppedWeaponFeet = saved.DroppedWeaponFeet;
        Chooser.State = saved.Chooser;
        Heart.State = saved.Courage;
        if (PlayerThreat is not null && saved.PlayerThreat is ThreatState pt) PlayerThreat.State = pt;
        if (CompanionThreat is not null && saved.CompanionThreat is ThreatState ct) CompanionThreat.State = ct;
        LastPlace = new MeleeTurn(saved.LastPlaceKind, saved.LastPlacePoint, saved.LastPlaceStanding);
        LastPlaceTargetId = saved.LastPlaceTargetId;
        ArrowsLeft = saved.ArrowsLeft;
        CombatDice.State = saved.CombatDiceState;
        LastAttackerId = saved.LastAttackerId;
        NextFarAt = saved.NextFarAt;
        FledAt = saved.FledAt;
        FledFrom = saved.FledFrom;
        FledDir = saved.FledDir;
        FledDistance = saved.FledDistance;
        BoundAtWell = saved.BoundAtWell;
        FetchedHelp = saved.FetchedHelp;
    }
}
