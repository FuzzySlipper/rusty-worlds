using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Roads;

namespace RustyWorlds.Playing;

/// <summary>Where the player's input goes right now, from the player's own point of view.</summary>
public enum InputFocusMode
{
    /// <summary>Ordinary first-person world play.</summary>
    World,

    /// <summary>An in-game screen is open (pack, chest, journal, map, command ring, or conversation).</summary>
    Screen,

    /// <summary>The world is held by a modal prompt, pause, or question waiting for an answer.</summary>
    Modal,

    /// <summary>Ground or another scene is loading; world actions wait until it finishes.</summary>
    Loading,
}

/// <summary>Current screen and input focus, as the player knows it.</summary>
/// <param name="Mode">Whether input goes to the world, an open screen, a modal hold, or a loading screen.</param>
/// <param name="Screen">Name of the open screen, modal hold, or loading notice, or null in ordinary world play.</param>
/// <param name="AcceptsWorldActions">Whether ordinary world actions can be begun right now.</param>
public sealed record FocusState(InputFocusMode Mode, string? Screen = null, bool AcceptsWorldActions = true)
{
    public static FocusState World { get; } = new(InputFocusMode.World, null, true);
    public static FocusState OnScreen(string screen, bool acceptsWorldActions = false) => new(InputFocusMode.Screen, screen, acceptsWorldActions);
    public static FocusState Modal(string heldBy) => new(InputFocusMode.Modal, heldBy, false);
    public static FocusState Loading(string? reason = null) => new(InputFocusMode.Loading, reason, false);
}

/// <summary>What currently occupies the player or holds the world still.</summary>
/// <param name="BusyWith">What the player is still busy doing (such as a blow), or null.</param>
/// <param name="HeldBy">What holds the world still (such as a question or pause), or null.</param>
/// <param name="UnderWay">Everything currently under way on the player's clock.</param>
public sealed record ActiveHolds(string? BusyWith, string? HeldBy, IReadOnlyList<string> UnderWay)
{
    public bool Any => BusyWith is not null || HeldBy is not null || UnderWay.Count > 0;
}

/// <summary>
/// One action the player can consider right now, with its stable player-known target and (when unavailable) its concise refusal
/// reason. Built strictly from what the player sees or knows; never leaks hidden ground truth.
/// </summary>
/// <param name="Command">The exact command line to send.</param>
/// <param name="Verb">The action name.</param>
/// <param name="Says">Short description or player-relative bearing.</param>
public sealed record AvailableAction(string Command, string Verb, string Says)
{
    /// <summary>Stable player-known target name (such as "bag", "inn-door", "wolf-1"), or null when targetless.</summary>
    public string? Target { get; init; }

    /// <summary>Choice word when the action picks from declared choices, or null.</summary>
    public string? Choice { get; init; }

    /// <summary>Whether the action would be accepted right now.</summary>
    public bool Available { get; init; }

    /// <summary>Why it would be refused right now, by kind, or null when available.</summary>
    public RefusalKind? RefusalKind { get; init; }

    /// <summary>Concise player-facing refusal reason, or null when available.</summary>
    public string? Refused { get; init; }

    /// <summary>Whether somebody would mind this action (ownership or social-norm cue visible to the player, never witness presence).</summary>
    public bool Minded { get; init; }
}

/// <summary>
/// One remembered sighting, track, or secondhand report known to the player, carrying its age and source rather than live truth.
/// </summary>
/// <param name="Matter">What the report is about (such as "wagon").</param>
/// <param name="What">What the report says of it.</param>
/// <param name="Kind">How it stands: "live", "lastSeen", "trail", or "report".</param>
/// <param name="EventAt">When the reported event happened, in game clock seconds.</param>
/// <param name="LearnedAt">When the player learned of it, in game clock seconds.</param>
/// <param name="AgeSeconds">How old the reported event is as of this observation, in seconds.</param>
/// <param name="Source">Where the player got it (such as "dispatch", "scout", or "player").</param>
/// <param name="How">How it was learned: "saw", "heard", "read", "told", or "reasoned".</param>
/// <param name="Sure">Confidence level ("certain", "fairly", "hardly", etc.).</param>
public sealed record Reported(
    string Matter,
    string What,
    string Kind,
    double EventAt,
    double LearnedAt,
    double AgeSeconds,
    string Source,
    string How,
    string Sure)
{
    /// <summary>Who originated the account when it came secondhand, or null.</summary>
    public string? BeganBy { get; init; }

    /// <summary>Bearing from the player to the frozen reported spot (never live target coordinates), or null.</summary>
    public Bearing? At { get; init; }

    /// <summary>Uncertainty radius around the reported spot, in metres, or null when exact.</summary>
    public float? Within { get; init; }

    /// <summary>Time uncertainty around <see cref="EventAt"/>, in seconds, or null when exact.</summary>
    public double? GiveOrTake { get; init; }

    /// <summary>Builds a player-blind report from a <see cref="SightingRecord"/> belonging to the player.</summary>
    public static Reported From(
        SightingRecord record,
        double now,
        Vector3? playerFeet = null,
        float playerYaw = 0,
        Func<string, Vector3?>? beginningOf = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new Reported(
            record.Matter,
            record.What,
            Camel(record.Kind.ToString()),
            Math.Round(record.EventAt, 2),
            Math.Round(record.LearnedAt, 2),
            Math.Round(Math.Max(0, now - record.EventAt), 1),
            record.From ?? record.Began,
            Camel(record.How.ToString()),
            Camel(record.Sure.ToString()))
        {
            BeganBy = record.Began,
            At = BearingFor(record.Where, playerFeet, playerYaw, beginningOf),
            Within = record.Within > 0 ? MathF.Round(record.Within, 1) : null,
            GiveOrTake = record.GiveOrTake > 0 ? Math.Round(record.GiveOrTake, 1) : null,
        };
    }

    /// <summary>Builds a player-blind report from a <see cref="Noticing.Knowledge"/> entry belonging to the player.</summary>
    public static Reported From(
        Learned learned,
        double now,
        string? what = null,
        Vector3? playerFeet = null,
        float playerYaw = 0,
        Func<string, Vector3?>? beginningOf = null)
    {
        ArgumentNullException.ThrowIfNull(learned);
        Account account = learned.Account;
        string kind = learned.How switch
        {
            Noticing.How.Read or Noticing.How.Told => "report",
            Noticing.How.Reasoned => "trail",
            _ => "lastSeen",
        };
        return new Reported(
            account.Matter,
            what ?? account.What,
            kind,
            Math.Round(account.At, 2),
            Math.Round(learned.Since, 2),
            Math.Round(Math.Max(0, now - account.At), 1),
            learned.From ?? account.Began,
            Camel(learned.How.ToString()),
            Camel(account.Sure.ToString()))
        {
            BeganBy = account.Began,
            At = BearingFor(account.Where, playerFeet, playerYaw, beginningOf),
            Within = account.Within > 0 ? MathF.Round(account.Within, 1) : null,
            GiveOrTake = account.GiveOrTake > 0 ? Math.Round(account.GiveOrTake, 1) : null,
        };
    }

    private static Bearing? BearingFor(Spot? where, Vector3? playerFeet, float playerYaw, Func<string, Vector3?>? beginningOf)
    {
        if (where is not Spot spot || playerFeet is not Vector3 feet) return null;
        Vector3 offset = Vector3.Zero;
        if (beginningOf is not null)
        {
            if (beginningOf(spot.Place) is not Vector3 begins) return null;
            offset = begins;
        }
        return Bearing.Of((offset + spot.Feet) - feet, playerYaw);
    }

    private static string Camel(string word) => word.Length == 0 ? word : char.ToLowerInvariant(word[0]) + word[1..];
}

/// <summary>Coarse player position relative to where the current scene began, in metres.</summary>
/// <param name="East">Metres east (+X) of the scene start.</param>
/// <param name="North">Metres north (-Z) of the scene start.</param>
/// <param name="Up">Metres above (+Y) the scene start.</param>
public sealed record RelativeOffset(double East, double North, double Up);

/// <summary>One unexplored boundary of <see cref="SeenGround"/> visible from open explored squares, with zero hidden world peeking.</summary>
/// <param name="Wind">Compass direction toward the unexplored edge (e.g. "north", "east").</param>
/// <param name="Far">Horizontal distance in metres from the player to the nearest frontier square in that wind.</param>
/// <param name="Says">Compact human-readable hint (e.g. "11 m north").</param>
public sealed record FrontierHint(string Wind, double Far, string Says);

/// <summary>
/// Player-blind local spatial summary built purely from <see cref="SeenGround"/> and scene-start offset:
/// a bounded explored-only ASCII window around the player, unexplored frontier bearings, and coarse relative position.
/// </summary>
public sealed record NavigationSlice(
    RelativeOffset Offset,
    Map? Map,
    IReadOnlyList<FrontierHint> Frontiers);

/// <summary>Compact player-blind summary of carried pack items, worn gear, and journal entries so agents stay anchored across compactions.</summary>
public sealed record PlayerInventorySummary(
    string? Pack = null,
    string? Worn = null,
    string? Journal = null);

/// <summary>
/// Channel 1 — one concise, machine-readable, strictly player-blind snapshot of how the world stands for an agent.
/// Observing spends zero game time and never drops unread events.
/// </summary>
public sealed record Observation(
    long Sequence,
    string Scene,
    double Played,
    string Faces,
    FocusState Focus,
    IReadOnlyList<Fact> You,
    IReadOnlyList<Shown> Sees,
    IReadOnlyList<Shown> Knows,
    IReadOnlyList<Reported> Reports,
    IReadOnlyList<AvailableAction> Actions,
    IReadOnlyList<Told> Changes,
    IReadOnlyList<Alert> Alerts,
    ActiveHolds Holds,
    Refusal? LastRefusal,
    long LastEventNumber)
{
    /// <summary>Optional player-blind local map window, unexplored frontier hints, and coarse offset from scene start.</summary>
    public NavigationSlice? Navigation { get; init; }

    /// <summary>Optional compact 1-2 line summary of pack, worn gear, and journal entries.</summary>
    public PlayerInventorySummary? Summary { get; init; }

    /// <summary>Number of additional candidate actions omitted by <see cref="AgentSessionOptions.MaxActions"/>, or null when none were omitted.</summary>
    public int? OmittedActions { get; init; }

    /// <summary>Serializes this observation to single-line JSON using Worlds' browser-safe serializer.</summary>
    public string ToJson() => AnswerWords.Json(this);

    /// <summary>Deserializes an observation JSON payload produced by <see cref="ToJson"/>.</summary>
    public static Observation FromJson(string json) =>
        JsonSerializer.Deserialize<Observation>(json, AnswerWords.Plain)
        ?? throw new JsonException("Observation JSON deserialized to null.");
}

/// <summary>Lifecycle state of a submitted command request, for safe uncertain-delivery checks.</summary>
public enum RequestOutcome
{
    /// <summary>No request with this identifier has been received by the session.</summary>
    Unknown,

    /// <summary>Queued but not yet begun.</summary>
    Pending,

    /// <summary>Accepted by the game and still running.</summary>
    InProgress,

    /// <summary>Finished normally.</summary>
    Completed,

    /// <summary>Refused immediately with no game time spent.</summary>
    Refused,

    /// <summary>Ended early because something new happened or time ran out.</summary>
    CutShort,
}

/// <summary>
/// Safe zero-time status answer for "what became of request X?". Lets an agent with uncertain delivery verify whether a command
/// ran, is still running, or was refused without blindly retrying it.
/// </summary>
public sealed record RequestStatus(string RequestId, RequestOutcome Outcome)
{
    public string? Command { get; init; }
    public double? StartedAt { get; init; }
    public double? FinishedAt { get; init; }
    public double Took { get; init; }
    public string? Came { get; init; }
    public Refusal? Refused { get; init; }
    public bool CutShort { get; init; }
    public IReadOnlyList<Told> Happened { get; init; } = [];
    public IReadOnlyList<Alert> Alerts { get; init; } = [];
    public long? ObservationSequence { get; init; }

    public string ToJson() => AnswerWords.Json(this);
}

/// <summary>Result of submitting one command through <see cref="AgentSession"/>.</summary>
/// <param name="Request">Recorded status for the request's identifier.</param>
/// <param name="Answer">The underlying <see cref="Playing.Answer"/>.</param>
/// <param name="Observation">Non-destructive post-action observation snapshot (unread events stay available until acknowledged).</param>
/// <param name="Duplicate">True when the request identifier had already been processed and the recorded result was returned without re-executing.</param>
public sealed record ActionResult(RequestStatus Request, Answer Answer, Observation Observation, bool Duplicate = false);
