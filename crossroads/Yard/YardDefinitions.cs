using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Yard;

/// <summary>Which Minds 4 / Minds 5 trial scenario is running in the yard scene.</summary>
internal enum YardScenario
{
    /// <summary>Four raiders (leader, archer, two melee) in a farmyard with barn, cart, well, and gate.</summary>
    Raiders,

    /// <summary>Three wolves on a dark road at night with a companion fighting beside the player.</summary>
    Wolves,

    /// <summary>Minds 5: the same four raiders against four of the village watch, watched from the north hill overlook or counted far away.</summary>
    Watch,
}

/// <summary>Archetype of a fighter in the yard or road.</summary>
internal enum YardFighterKind
{
    RaiderLeader,
    RaiderMelee,
    RaiderArcher,
    Companion,
    Wolf,
    WatchLeader,
    WatchMelee,
}

/// <summary>What a fighter is doing at the bout level.</summary>
internal enum YardBout
{
    Fights,
    Runs,
    Escaped,
    Yields,
    FetchesHelp,
    Free,
}

/// <summary>Data-driven combat and morale tuning for one fighter kind.</summary>
internal sealed record YardFighterSpec(
    YardFighterKind Kind,
    string Cast,
    MemberCan Can,
    float MaxHealth,
    float WalkSpeed,
    float RunSpeed,
    float Reach,
    float BodyRadius,
    float BodyHeight,
    float AttackWarning,
    float AttackStrike,
    float AttackRecovery,
    float AttackCooldown,
    float AttackDamage,
    float BaseHeart,
    float WoundHeartLoss,
    bool CanYield,
    bool IsRanged,
    float PreferredRange,
    float ShotSpeed,
    int StartingArrows = 0,
    bool GuardsHome = false);

/// <summary>Shared archetypes, group rules, and pressure defaults for Minds 4 (and ready for Minds 5).</summary>
internal static class YardDefinitions
{
    internal const ulong PlayerNumericId = 1;
    internal const ulong CompanionNumericId = 200;

    internal static readonly ActorId PlayerActorId = new(PlayerNumericId);
    internal static readonly ActorId CompanionActorId = new(CompanionNumericId);

    internal static readonly YardFighterSpec RaiderLeader = new(
        Kind: YardFighterKind.RaiderLeader,
        Cast: "robber",
        Can: MemberCan.Melee | MemberCan.Flank | MemberCan.Cover,
        MaxHealth: 60f,
        WalkSpeed: 2.5f,
        RunSpeed: 4.1f,
        Reach: 1.95f,
        BodyRadius: .35f,
        BodyHeight: 1.86f,
        AttackWarning: .52f,
        AttackStrike: .18f,
        AttackRecovery: .55f,
        AttackCooldown: .65f,
        AttackDamage: 14f,
        BaseHeart: 62f,
        WoundHeartLoss: 35f,
        CanYield: true,
        IsRanged: false,
        PreferredRange: 1.75f,
        ShotSpeed: 0f);

    internal static readonly YardFighterSpec RaiderMelee = new(
        Kind: YardFighterKind.RaiderMelee,
        Cast: "raider",
        Can: MemberCan.Melee | MemberCan.Flank | MemberCan.Cover | MemberCan.FetchHelp,
        MaxHealth: 45f,
        WalkSpeed: 2.65f,
        RunSpeed: 4.2f,
        Reach: 1.85f,
        BodyRadius: .35f,
        BodyHeight: 1.72f,
        AttackWarning: .50f,
        AttackStrike: .18f,
        AttackRecovery: .52f,
        AttackCooldown: .60f,
        AttackDamage: 11f,
        BaseHeart: 68f,
        WoundHeartLoss: 45f,
        CanYield: true,
        IsRanged: false,
        PreferredRange: 1.70f,
        ShotSpeed: 0f);

    internal static readonly YardFighterSpec RaiderArcher = new(
        Kind: YardFighterKind.RaiderArcher,
        Cast: "enemy-archer",
        Can: MemberCan.Shoot,
        MaxHealth: 35f,
        WalkSpeed: 2.45f,
        RunSpeed: 4.3f,
        Reach: 14f,
        BodyRadius: .35f,
        BodyHeight: 1.80f,
        AttackWarning: .75f,
        AttackStrike: .12f,
        AttackRecovery: .65f,
        AttackCooldown: 1.45f,
        AttackDamage: 12f,
        BaseHeart: 38f,
        WoundHeartLoss: 30f,
        CanYield: true,
        IsRanged: true,
        PreferredRange: 9.0f,
        ShotSpeed: 22f,
        StartingArrows: 12);

    internal static readonly YardFighterSpec WatchLeader = new(
        Kind: YardFighterKind.WatchLeader,
        Cast: "guard",
        Can: MemberCan.Melee | MemberCan.Flank | MemberCan.Cover,
        MaxHealth: 62f,
        WalkSpeed: 2.60f,
        RunSpeed: 4.1f,
        Reach: 1.95f,
        BodyRadius: .35f,
        BodyHeight: 1.86f,
        AttackWarning: .48f,
        AttackStrike: .18f,
        AttackRecovery: .50f,
        AttackCooldown: .58f,
        AttackDamage: 13.5f,
        BaseHeart: 40f,
        WoundHeartLoss: 36f,
        CanYield: true,
        IsRanged: false,
        PreferredRange: 1.75f,
        ShotSpeed: 0f,
        GuardsHome: true);

    internal static readonly YardFighterSpec WatchMelee = new(
        Kind: YardFighterKind.WatchMelee,
        Cast: "guard",
        Can: MemberCan.Melee | MemberCan.Flank | MemberCan.Cover | MemberCan.FetchHelp,
        MaxHealth: 48f,
        WalkSpeed: 2.65f,
        RunSpeed: 4.15f,
        Reach: 1.85f,
        BodyRadius: .35f,
        BodyHeight: 1.78f,
        AttackWarning: .50f,
        AttackStrike: .18f,
        AttackRecovery: .50f,
        AttackCooldown: .60f,
        AttackDamage: 11.5f,
        BaseHeart: 34f,
        WoundHeartLoss: 40f,
        CanYield: true,
        IsRanged: false,
        PreferredRange: 1.70f,
        ShotSpeed: 0f,
        GuardsHome: true);

    internal static readonly YardFighterSpec Companion = new(
        Kind: YardFighterKind.Companion,
        Cast: "guard",
        Can: MemberCan.Melee,
        MaxHealth: 80f,
        WalkSpeed: 3.15f,
        RunSpeed: 4.6f,
        Reach: 2.0f,
        BodyRadius: .35f,
        BodyHeight: 1.86f,
        AttackWarning: .42f,
        AttackStrike: .16f,
        AttackRecovery: .44f,
        AttackCooldown: .45f,
        AttackDamage: 18f,
        BaseHeart: 75f,
        WoundHeartLoss: 30f,
        CanYield: false,
        IsRanged: false,
        PreferredRange: 1.75f,
        ShotSpeed: 0f);

    internal static readonly YardFighterSpec Wolf = new(
        Kind: YardFighterKind.Wolf,
        Cast: "wolf",
        Can: MemberCan.Melee | MemberCan.Flank,
        MaxHealth: 32f,
        WalkSpeed: 3.6f,
        RunSpeed: 5.8f,
        Reach: 1.65f,
        BodyRadius: .35f,
        BodyHeight: .82f,
        AttackWarning: .38f,
        AttackStrike: .16f,
        AttackRecovery: .48f,
        AttackCooldown: .65f,
        AttackDamage: 10f,
        BaseHeart: 6f,
        WoundHeartLoss: 28f,
        CanYield: false,
        IsRanged: false,
        PreferredRange: 1.50f,
        ShotSpeed: 0f);

    /// <summary>Group rules for the four raiders (Adventurous = flanks; Tactical = flanks, covers, and fetches help).</summary>
    internal static GroupRules RaiderGroupRules(bool tactical) => new()
    {
        ReassignInterval = 1.0f,
        MaxPressing = 1,
        MaxNext = 1,
        MaxFlanking = 2,
        AllowFlank = true,
        AllowCover = tactical,
        AllowFetchHelp = tactical,
        NeedsLeaderForCoverAndHelp = true,
        LeaderFallPause = 1.5f,
        FlankAngle = MathF.PI * .5f,
        CoverFraction = .45f,
        CoverMinDistance = 2.2f,
        CalloutCooldown = 4.0f,
    };

    /// <summary>Group rules for the four village watch defending their farmyard: hold the gate, flank, and send one runner for help when pressed.</summary>
    internal static GroupRules WatchGroupRules() => new()
    {
        ReassignInterval = 1.0f,
        MaxPressing = 2,
        MaxNext = 1,
        MaxFlanking = 1,
        AllowFlank = true,
        AllowCover = false,
        AllowFetchHelp = true,
        NeedsLeaderForCoverAndHelp = true,
        LeaderFallPause = 1.5f,
        FlankAngle = MathF.PI * .45f,
        CalloutCooldown = 4.0f,
    };

    /// <summary>Group rules for raiders fighting the watch without turn throttling: two press, one flanks/covers, one shoots.</summary>
    internal static GroupRules WatchRaiderGroupRules(bool tactical) => new()
    {
        ReassignInterval = 1.0f,
        MaxPressing = 2,
        MaxNext = 1,
        MaxFlanking = 1,
        AllowFlank = true,
        AllowCover = tactical,
        AllowFetchHelp = false,
        NeedsLeaderForCoverAndHelp = true,
        LeaderFallPause = 1.5f,
        FlankAngle = MathF.PI * .5f,
        CoverFraction = .45f,
        CoverMinDistance = 2.2f,
        CalloutCooldown = 4.0f,
    };

    /// <summary>Group rules for a wolf pack: one holds/presses in front, two flank from the sides, never cover or fetch help.</summary>
    internal static readonly GroupRules WolfPackRules = new()
    {
        ReassignInterval = 1.0f,
        MaxPressing = 1,
        MaxNext = 0,
        MaxFlanking = 2,
        AllowFlank = true,
        AllowCover = false,
        AllowFetchHelp = false,
        NeedsLeaderForCoverAndHelp = false,
        LeaderFallPause = 0f,
        FlankAngle = MathF.PI * .55f,
        CalloutCooldown = 4.0f,
    };

    /// <summary>Shared pressure rules: one active melee blow at a time, unseen attackers wait, and every shooter's first shot misses.</summary>
    internal static PressureValues CreatePressureValues() => new()
    {
        Pause = .5f,
        AtOnce = 1,
        Knows = 4f,
        UnknownLast = true,
        FirstMisses = true,
        Near = 4.5f,
        Apart = .35f,
        Patience = 2f,
        FromBehind = 1.5f,
    };

    /// <summary>Melee circle tuning with switchable front-slot preference (#13006).</summary>
    internal static MeleeCircleTuning CircleTuning(bool preferInFront) =>
        new(Slots: 3, Gap: .35f, WaitMargin: .55f, Approach: 3.5f, KeepPace: .35f, PatienceSeconds: 2.5f)
        {
            PreferInFront = preferInFront,
        };

    internal static readonly CourageValues RaiderCourage = new()
    {
        Wavers = 40f,
        Breaks = 20f,
        Clearly = 4f,
        WaversFor = .8f,
        Rests = 6f,
        Returns = 1,
    };

    internal static readonly CourageValues WolfCourage = new()
    {
        Wavers = 40f,
        Breaks = 20f,
        Clearly = 4f,
        WaversFor = .8f,
        Rests = 8f,
        Returns = 1,
    };
}
