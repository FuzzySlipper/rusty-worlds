using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// The reasons that Worlds gives for a blow or a shot that didn't land. A game gives its own beside them, such as "guarded", "dodged", "by chance"
/// or "let off". Each is always the same words, so that they can be counted.
/// </summary>
public static class WhyMissed
{
    /// <summary>They were further off than it reaches.</summary>
    public const string TooFar = "too far";

    /// <summary>They stood too far to one side of where it went, or it flew past them.</summary>
    public const string Beside = "beside";

    /// <summary>It would have met them where they stood when it began, and they have gone from there.</summary>
    public const string SteppedAway = "stepped away";

    /// <summary>A wall, a door or somebody else was in the way.</summary>
    public const string Between = "between";

    /// <summary>It goes past this one without touching them, as past a friend.</summary>
    public const string Spared = "spared";

    /// <summary>They are here, but somewhere out of sight, where nobody meets them.</summary>
    public const string OutOfSight = "out of sight";

    /// <summary>They were dead or gone before it fell.</summary>
    public const string Gone = "gone";

    /// <summary>Whoever struck went down or fell asleep before it fell.</summary>
    public const string BrokenOff = "broken off";

    /// <summary>It hasn't begun, because others go first (<see cref="Pressure"/>). It is said once, however often they ask.</summary>
    public const string NotTheirTurn = "not their turn";

    /// <summary>It came to where the ground isn't ready, or no longer. It is no miss: nobody knows what it would have met there.</summary>
    public const string NoGround = "no ground";

    /// <summary>It was cast at a spot, and there is no ground there within reach.</summary>
    public const string NoSpot = "no ground there";

    /// <summary>It was ready to leave the hand, and they couldn't pay for it any more.</summary>
    public const string NotPaid = "not paid for";

    /// <summary>There was nobody near.</summary>
    public const string Nobody = "nobody near";

    /// <summary>The game's rules said so, and gave no reason.</summary>
    public const string ByTheRules = "by the rules";
}

/// <summary>Whom a blow has struck, and how much health it cost them.</summary>
public readonly record struct Hit(string Name, double Harm);

/// <summary>
/// One blow or shot that is over: where it went, whom it was meant for, and what became of it, with the figures by which that was decided. Every
/// point is in the coordinates of its <see cref="Place"/>.
/// </summary>
public sealed record LoggedStrike
{
    /// <summary>They have moved if it was further than this, in metres.</summary>
    internal const float AStep = .15f;

    internal const string Something = "something solid";

    /// <summary>Its number since the log was switched on, and the moment it was over, by <see cref="StrikeLog.Now"/>.</summary>
    public long Number { get; internal init; }
    public double When { get; internal init; }

    /// <summary>Who struck, with what, and whether it was a shot.</summary>
    public required string By { get; init; }
    public required string With { get; init; }
    public bool IsShot { get; init; }

    /// <summary>
    /// Whom it was meant for. When it was meant for nobody in particular, it is whoever it came nearest to, and null if nobody was near.
    /// </summary>
    public string? Whom { get; init; }
    public bool WasMeant { get; init; } = true;

    /// <summary>Whom or what it struck. Of something that can be broken there is no harm.</summary>
    public IReadOnlyList<Hit> Struck { get; init; } = [];
    public bool Landed => Struck.Count > 0;

    /// <summary>What a shot went through before it ended, in that order (<see cref="IStrikeRules.Through"/>). What it broke there isn't among <see cref="Struck"/>.</summary>
    public IReadOnlyList<string> Through { get; init; } = [];

    /// <summary>Why it didn't land on <see cref="Whom"/>, by one of the names in <see cref="WhyMissed"/> or one of the game's. Empty when it did.</summary>
    public string Why { get; init; } = "";

    /// <summary>What the game has to add to that, as the end of a sentence: "because you had just been hit".</summary>
    public string? Also { get; init; }

    /// <summary>By how much it missed them, in metres or in degrees beyond what it takes in.</summary>
    public float? Metres { get; init; }
    public float? Degrees { get; init; }

    /// <summary>How far they stood from the middle of where a swing went, in degrees.</summary>
    public float? Off { get; init; }

    /// <summary>On which side of where it went they were, "left" or "right", or that it went "over" or "under" them.</summary>
    public string? Side { get; init; }

    /// <summary>What was in the way, and where it stopped the blow.</summary>
    public string? Between { get; init; }
    public Vector3? StoppedAt { get; init; }

    /// <summary>The place that the points are in, or "" in a game without places.</summary>
    public string Place { get; init; } = "";

    /// <summary>Where it began, and where a shot ended or how far a blow went.</summary>
    public required Vector3 From { get; init; }
    public required Vector3 To { get; init; }

    /// <summary>For a swing, how far to either side it goes, in radians.</summary>
    public float HalfArc { get; init; }

    /// <summary>The outline of where it counted, for a game whose blows are of another shape than a swing or a line.</summary>
    public IReadOnlyList<Vector3>? Outline { get; init; }

    /// <summary>Where <see cref="Whom"/> stood when it was decided, and when the blow began, and how much room they take.</summary>
    public Vector3? Stood { get; init; }
    public Vector3? StoodFirst { get; init; }
    public BodySize Body { get; init; }

    /// <summary>How far they had gone since it began, in metres.</summary>
    public float Moved => Stood is Vector3 now && StoodFirst is Vector3 first ? Vector3.Distance(now, first) : 0;

    /// <summary>Who struck, with what and at whom.</summary>
    public string Who => string.Create(CultureInfo.InvariantCulture, $"{By}, {With}{(WasMeant && Whom is not null ? $" at {Whom}" : "")}");

    /// <summary>What became of it, in a few words.</summary>
    public string Says => Through.Count == 0 ? Came : $"{Came}, after it went through {string.Join(" and ", Through.Distinct())}";

    private string Came
    {
        get
        {
            string hit = Landed ? $"hit {string.Join(" and ", Struck.Select(one => one.Harm > 0 ? string.Create(CultureInfo.InvariantCulture, $"{one.Name}, {one.Harm:0.#} health") : one.Name))}" : "";
            if (Why.Length == 0) return hit;
            // Whoever it was meant for comes after those it struck instead.
            return Landed ? $"{hit}, and not {Whom}: {Reason()}" : WasMeant || Whom is null ? Reason() : $"nearest was {Whom}, {Reason()}";
        }
    }

    public override string ToString() => $"{Who}: {Says}";

    private string Reason()
    {
        string moved = Moved > AStep ? string.Create(CultureInfo.InvariantCulture, $", {Moved:0.0} m from where they stood when it began") : "";
        string why = Why switch
        {
            WhyMissed.TooFar => $"{Much()} out of reach{moved}",
            WhyMissed.Beside => $"{Much()} {Way()}{moved}",
            WhyMissed.SteppedAway => $"stepped away, {Much()} {(Side is null ? "out of reach" : Way())}{moved}",
            WhyMissed.Between => Whom is null ? $"stopped by {Between ?? Something}" : $"{Between ?? Something} in between",
            WhyMissed.Spared => "spared: it goes past them",
            WhyMissed.Gone => "dead or gone by then",
            WhyMissed.NoGround => "it flew to where the ground isn't loaded, so nobody knows what it would have met",
            _ => Why,
        };
        return Also is null ? why : $"{why}, {Also}";

        string Much() => string.Create(CultureInfo.InvariantCulture, $"{(Degrees is float turned ? $"{turned:0}°" : Metres is float far ? far < .995f ? $"{MathF.Max(1, far * 100):0} cm" : $"{far:0.0} m" : "a little")}");
        string Way() => Side switch
        {
            null => "beside",
            "over" or "under" => $"{Side} them",
            _ => string.Create(CultureInfo.InvariantCulture, $"too far to the {Side}{(Off is float off ? $", at {off:0}°" : "")}"),
        };
    }

    /// <summary>All of it for a tool.</summary>
    internal JsonObject Data() => new()
    {
        ["number"] = Number, ["when"] = Math.Round(When, 3), ["by"] = By, ["with"] = With, ["isShot"] = IsShot, ["whom"] = Whom, ["wasMeant"] = WasMeant, ["landed"] = Landed,
        ["struck"] = new JsonArray([.. Struck.Select(one => new JsonObject { ["name"] = one.Name, ["harm"] = Math.Round(one.Harm, 3) })]),
        ["through"] = Through.Count > 0 ? new JsonArray([.. Through.Select(static one => JsonValue.Create(one))]) : null,
        ["why"] = Why.Length > 0 ? Why : null, ["also"] = Also, ["metres"] = Round(Metres), ["degrees"] = Round(Degrees), ["off"] = Round(Off), ["side"] = Side, ["between"] = Between, ["stoppedAt"] = Point(StoppedAt),
        ["place"] = Place, ["from"] = Point(From), ["to"] = Point(To), ["halfArc"] = Round(HalfArc * 180 / MathF.PI), ["stood"] = Point(Stood), ["stoodFirst"] = Point(StoodFirst), ["says"] = Says,
    };

    private static JsonNode? Round(float? value) => value is float one && float.IsFinite(one) ? Math.Round(one, 3) : null;
    private static JsonArray? Point(Vector3? at) => at is Vector3 one ? [Round(one.X), Round(one.Y), Round(one.Z)] : null;
}
