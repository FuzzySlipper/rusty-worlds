using System.Numerics;

namespace RustyWorlds.Actors;

/// <summary>What part one fighter plays in a combat group (docs/minds.md, "Together").</summary>
public enum GroupPart
{
    /// <summary>No coordinated part yet, broken, or acting on their own.</summary>
    None,

    /// <summary>Has the active melee press: closes in with a slot and asks for the turn first.</summary>
    Presses,

    /// <summary>Stands just out of reach on the ready ring, poised to step in when the presser finishes.</summary>
    Next,

    /// <summary>Goes round to come in from the foe's side rather than piling behind the presser.</summary>
    Flanks,

    /// <summary>Shoots or casts from range, looking for a clear line.</summary>
    Shoots,

    /// <summary>Stands between the foe and a <see cref="Shoots"/> ally to screen them.</summary>
    Covers,

    /// <summary>Leaves to bring reinforcements. At most one per group, and only when not winning.</summary>
    FetchesHelp,
}

/// <summary>Which coordinated parts a fighter's kind and loadout allow them to take.</summary>
[Flags]
public enum MemberCan
{
    None = 0,
    Melee = 1 << 0,
    Shoot = 1 << 1,
    Flank = 1 << 2,
    Cover = 1 << 3,
    FetchHelp = 1 << 4,
}

/// <summary>Truthful combat callouts emitted only when a group member genuinely holds that plan or witnessed that fact.</summary>
public enum CalloutKind
{
    /// <summary>The speaker spotted the foe and shares where they saw them.</summary>
    Spotted,

    /// <summary>The speaker is genuinely taking a <see cref="GroupPart.Flanks"/> plan.</summary>
    Flanks,

    /// <summary>The speaker is genuinely taking a <see cref="GroupPart.Covers"/> plan.</summary>
    Covers,

    /// <summary>The speaker is genuinely taking a <see cref="GroupPart.FetchesHelp"/> plan.</summary>
    FetchesHelp,

    /// <summary>The speaker witnessed that the group's leader fell.</summary>
    LeaderFell,
}

/// <summary>
/// A truthful callout raised by a group member so the game can speak it aloud and feed it to noticing.
/// Never emitted unless the speaker actually has that plan or fact.
/// </summary>
public readonly record struct GroupCallout(ulong Speaker, CalloutKind Kind, ulong Target, Vector3? AboutPlace = null, ulong? AboutActor = null);

/// <summary>
/// One fighter's current facts as passed into a <see cref="CombatGroup"/> by the game.
/// The group owns no omniscience: only fighters on one side who are after the same foe and know of each other are passed in.
/// </summary>
/// <param name="Id">The fighter's identifier (matching <see cref="ActorId.Value"/> and <see cref="Walking.MeleeBody.Id"/>).</param>
/// <param name="Feet">Where the fighter stands on the floor.</param>
/// <param name="Can">Which group parts this fighter's kind and equipment support.</param>
/// <param name="InReach">Whether their melee strike currently reaches the foe.</param>
/// <param name="InView">Whether the foe can currently see or knows of them, so unseen attackers do not jump ahead unannounced.</param>
/// <param name="Striking">Whether they currently have a melee strike under way.</param>
/// <param name="Recovering">Whether their strike is coming to rest, signalling a smooth handoff to <see cref="GroupPart.Next"/>.</param>
/// <param name="Wavering">Whether their courage is wavering, so steady allies press first.</param>
/// <param name="Broken">Whether their courage is broken (running or yielding); broken fighters hold <see cref="GroupPart.None"/>.</param>
/// <param name="HasClearLine">Whether a ranged fighter currently has a clear line of fire.</param>
/// <param name="HealthShare">Current health fraction from 0 to 1, used by the default winning heuristic when the game does not supply one.</param>
public readonly record struct GroupMember(
    ulong Id,
    Vector3 Feet,
    MemberCan Can,
    bool InReach = false,
    bool InView = true,
    bool Striking = false,
    bool Recovering = false,
    bool Wavering = false,
    bool Broken = false,
    bool HasClearLine = true,
    float HealthShare = 1f)
{
    /// <summary>Optional <see cref="Actors.Threat"/> on the foe's <see cref="Pressure"/> for coordinated turn checks.</summary>
    public Threat? Threat { get; init; }
}

/// <summary>How a <see cref="CombatGroup"/> assigns parts, pauses on leader loss, and positions flankers and coverers.</summary>
public sealed record GroupRules
{
    /// <summary>Routine reassignment interval when members, turns, and leader have not changed, in seconds. Default 1 s.</summary>
    public float ReassignInterval { get; init; } = 1f;

    /// <summary>How many fighters may hold <see cref="GroupPart.Presses"/> at once. Default 1.</summary>
    public int MaxPressing { get; init; } = 1;

    /// <summary>How many fighters may hold <see cref="GroupPart.Next"/> at once. Default 1.</summary>
    public int MaxNext { get; init; } = 1;

    /// <summary>How many fighters may hold <see cref="GroupPart.Flanks"/> at once. Default 2.</summary>
    public int MaxFlanking { get; init; } = 2;

    /// <summary>Whether members may take <see cref="GroupPart.Flanks"/>. Default true.</summary>
    public bool AllowFlank { get; init; } = true;

    /// <summary>Whether a member may take <see cref="GroupPart.Covers"/> when a <see cref="GroupPart.Shoots"/> ally is present. Default true.</summary>
    public bool AllowCover { get; init; } = true;

    /// <summary>Whether at most one member may take <see cref="GroupPart.FetchesHelp"/> when the group is not winning. Default true.</summary>
    public bool AllowFetchHelp { get; init; } = true;

    /// <summary>
    /// When true (default), <see cref="GroupPart.Covers"/> and <see cref="GroupPart.FetchesHelp"/> require a standing leader
    /// (or promoted deputy). When the leader falls with no deputy, the group continues without covering or fetching help.
    /// </summary>
    public bool NeedsLeaderForCoverAndHelp { get; init; } = true;

    /// <summary>How long new part assignments pause after the leader falls, in seconds. Default 1.5 s.</summary>
    public float LeaderFallPause { get; init; } = 1.5f;

    /// <summary>Angular offset from the presser's bearing (or foe forward) for <see cref="GroupPart.Flanks"/>, in radians. Default 90° (π/2).</summary>
    public float FlankAngle { get; init; } = MathF.PI * .5f;

    /// <summary>Fraction along the segment from foe to shooter where a <see cref="GroupPart.Covers"/> fighter stands. Default 0.45.</summary>
    public float CoverFraction { get; init; } = .45f;

    /// <summary>Minimum planar distance from the foe for a cover spot, in metres. Default 2.2 m.</summary>
    public float CoverMinDistance { get; init; } = 2.2f;

    /// <summary>Minimum seconds before the same speaker repeats the same callout kind. Default 4 s.</summary>
    public float CalloutCooldown { get; init; } = 4f;

    public GroupRules Validate()
    {
        if (!float.IsFinite(ReassignInterval) || ReassignInterval <= 0f) throw new ArgumentOutOfRangeException(nameof(ReassignInterval));
        ArgumentOutOfRangeException.ThrowIfNegative(MaxPressing);
        ArgumentOutOfRangeException.ThrowIfNegative(MaxNext);
        ArgumentOutOfRangeException.ThrowIfNegative(MaxFlanking);
        if (!float.IsFinite(LeaderFallPause) || LeaderFallPause < 0f) throw new ArgumentOutOfRangeException(nameof(LeaderFallPause));
        if (!float.IsFinite(FlankAngle) || FlankAngle <= 0f || FlankAngle >= MathF.PI) throw new ArgumentOutOfRangeException(nameof(FlankAngle));
        if (!float.IsFinite(CoverFraction) || CoverFraction <= 0f || CoverFraction >= 1f) throw new ArgumentOutOfRangeException(nameof(CoverFraction));
        if (!float.IsFinite(CoverMinDistance) || CoverMinDistance < 0f) throw new ArgumentOutOfRangeException(nameof(CoverMinDistance));
        if (!float.IsFinite(CalloutCooldown) || CalloutCooldown < 0f) throw new ArgumentOutOfRangeException(nameof(CalloutCooldown));
        return this;
    }
}

/// <summary>Saved assignment for one member of a <see cref="CombatGroup"/>.</summary>
public readonly record struct MemberPartState(ulong Id, GroupPart Part, sbyte FlankSide);

/// <summary>Plain saveable snapshot of a <see cref="CombatGroup"/> (docs/minds-in-code.md, "What a save needs").</summary>
public sealed record GroupState(
    ulong Target,
    ulong? Leader,
    ulong? Deputy,
    bool LeaderFell,
    double PauseRemaining,
    double NextReassignIn,
    int TurnEpoch,
    IReadOnlyList<MemberPartState> Members);
