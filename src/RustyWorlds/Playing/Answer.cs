using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>
/// What a player who types is told after each command: what came of it, and how things are now. It is plain data, and
/// <see cref="AnswerWords"/> puts it into words, so that both always say the same.
/// </summary>
/// <param name="Asked">The line that was typed.</param>
/// <param name="Now">How things are now. It holds everything the player needs to go on, so that older answers can be forgotten.</param>
public sealed record Answer(string Asked, Now Now)
{
    /// <summary>Why it wasn't done, or null when it was.</summary>
    public Refusal? Refused { get; init; }

    /// <summary>What came of it, in a sentence or two, when there is more to say than what happened.</summary>
    public string? Came { get; init; }

    /// <summary>How long it took, in seconds of play.</summary>
    public double Took { get; init; }

    /// <summary>What they can type next, as whole lines, when they asked what can be done with something, or null.</summary>
    public IReadOnlyList<Offer>? Offers { get; init; }

    /// <summary>What is new since the command was given, in the order in which it came about, and whether that cut it short.</summary>
    public IReadOnlyList<Alert> New { get; init; } = [];
    public bool CutShort { get; init; }

    /// <summary>What the player noticed since the last answer, in order, each thing once.</summary>
    public IReadOnlyList<Told> Happened { get; init; } = [];

    /// <summary>More about one thing, for "look keeper".</summary>
    public Shown? About { get; init; }

    /// <summary>The ground seen so far, for "map".</summary>
    public Map? Map { get; init; }

    /// <summary>What there is to point to on a map, the nearest first, for "map" and "compass" in a game with maps.</summary>
    public IReadOnlyList<Pointed>? Points { get; init; }

    /// <summary>Everything that can be typed, for "help".</summary>
    public IReadOnlyList<Command>? Commands { get; init; }

    /// <summary>For "expect": whether it is so.</summary>
    public bool? Holds { get; init; }

    /// <summary>A short mark of the whole world as it is now, if they were asked for. Two games that went alike have the same.</summary>
    public string? Print { get; init; }

    /// <summary>Whether a scene began afresh with it, so that nothing before it matters any more, or null.</summary>
    public bool? Afresh { get; init; }

    /// <summary>For a line of a script that tells of something no script can repeat: that someone played by hand, or gave a developer's command.</summary>
    public bool? ByHand { get; init; }
}

/// <summary>What a command that goes on for a while stops for, when it is new.</summary>
public enum AlertKind
{
    /// <summary>Someone hostile comes into view, or someone in view turns hostile.</summary>
    Hostile,

    /// <summary>Someone begins an attack on the player.</summary>
    Attack,

    /// <summary>The player is hurt.</summary>
    Hurt,

    /// <summary>Someone comes within reach of the player.</summary>
    WithinReach,

    /// <summary>The game holds the world still: it has asked something, or a screen is open.</summary>
    Held,

    /// <summary>It has gone on for as long as a command may.</summary>
    LongEnough,
}

/// <summary>Something new that is worth stopping for. What was so already when the command was given is never new.</summary>
/// <param name="Kind">Of what kind it is.</param>
/// <param name="Who">Who it is about, if anyone.</param>
/// <param name="Said">The whole of it, in a sentence.</param>
public sealed record Alert(AlertKind Kind, string? Who, string Said);

/// <summary>Something that happened, as the player noticed it.</summary>
/// <param name="Number">Counts what the player has noticed, from 1, and never comes again.</param>
/// <param name="At">When, by the game's clock, in seconds.</param>
/// <param name="What">Of what kind it is, in a word.</param>
/// <param name="Said">The whole of it in words.</param>
public sealed record Told(long Number, double At, string What, string Said)
{
    /// <summary>How long after the command was given, in seconds of play.</summary>
    public double After { get; init; }

    /// <summary>To whom, by whom, with what, for what reason, and how much of how much, as far as it has any of these.</summary>
    public string? Who { get; init; }
    public string? By { get; init; }
    public string? With { get; init; }
    public string? Why { get; init; }
    public double? Much { get; init; }
    public double? Of { get; init; }

    /// <summary>For something only heard: which way and how far off.</summary>
    public Bearing? Heard { get; init; }
}

/// <summary>Something on the player's map.</summary>
/// <param name="Name">What one types for it: "chapel", "mark-2".</param>
/// <param name="Kind">Of what kind it is, in the game's word.</param>
public sealed record Pointed(string Name, string Kind)
{
    /// <summary>What it is called there, when that is something else: what is written on a mark.</summary>
    public string? Called { get; init; }

    /// <summary>Which way it lies, or null on a map that they aren't on.</summary>
    public Bearing? At { get; init; }
}

/// <summary>Which way something lies from the player, and how far.</summary>
/// <param name="Far">In metres across the floor, to the nearest of it.</param>
/// <param name="Way">As the player faces: "ahead to the left".</param>
/// <param name="Wind">By the compass: "north-east". North is -Z.</param>
/// <param name="Up">How much higher its foot is than the player's, in metres.</param>
public sealed record Bearing(double Far, string Way, string Wind, double Up)
{
    private static readonly string[] Ways = ["ahead", "ahead to the right", "to the right", "behind to the right", "behind", "behind to the left", "to the left", "ahead to the left"];

    /// <summary>The eight winds, clockwise from north.</summary>
    public static IReadOnlyList<string> Winds { get; } = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    /// <summary>What lies this way, for a player who faces so.</summary>
    /// <param name="way">From the player's feet to its foot.</param>
    /// <param name="yaw">Which way the player faces, in radians (<see cref="Facing"/>).</param>
    /// <param name="radius">How far it reaches about its middle.</param>
    public static Bearing Of(Vector3 way, float yaw, float radius = 0)
    {
        float wind = Facing.Yaw(way);
        return new(Math.Round(MathF.Max(0, new Vector2(way.X, way.Z).Length() - radius), 1), Ways[Eighth(wind - yaw)], Winds[Eighth(wind)], Math.Round(way.Y, 1));
    }

    /// <summary>One metre toward one of the winds.</summary>
    public static Vector3 Toward(string wind) => Facing.Forward(Array.IndexOf([.. Winds], wind) * MathF.PI / 4);

    public static string WindOf(float yaw) => Winds[Eighth(yaw)];
    private static int Eighth(float angle) => ((int)MathF.Round(angle / (MathF.PI / 4)) % 8 + 8) % 8;
}

/// <summary>How things are for the player: what they know of themselves, what they see and what they remember.</summary>
/// <param name="Scene">Where they are, by the game's name for it.</param>
/// <param name="Played">For how long this has been played, in seconds of play.</param>
/// <param name="Faces">Which way they look, by the compass.</param>
/// <param name="You">What they know of themselves, the hour and the weather.</param>
/// <param name="Sees">Everything in view, the nearest first.</param>
/// <param name="Knows">What they have seen before, or know from a map, and don't see now, the nearest first. What isn't there any more is left out once they have seen that.</param>
/// <param name="Can">What else they can do here now, by name, but for the plain controls.</param>
public sealed record Now(string Scene, double Played, string Faces, IReadOnlyList<Fact> You, IReadOnlyList<Shown> Sees, IReadOnlyList<Shown> Knows, IReadOnlyList<string> Can)
{
    /// <summary>What they are still at, which keeps them from anything else, or null.</summary>
    public string? Busy { get; init; }

    /// <summary>What holds the world still, or null.</summary>
    public string? HeldBy { get; init; }
}

/// <summary>One thing the player sees, or remembers.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="Kind">What it is.</param>
/// <param name="At">Where it is from here, or was when they last saw it.</param>
/// <param name="Facts">What shows of it.</param>
/// <param name="Can">What can be done to it from here, by name. They can go to everything they know of.</param>
public sealed record Shown(string Name, ThingKind Kind, Bearing At, IReadOnlyList<Fact> Facts, IReadOnlyList<string> Can)
{
    /// <summary>Whether they are up and would harm the player.</summary>
    public bool Hostile { get; init; }

    /// <summary>How many seconds of play ago they last saw it, or null when they see it now or know it from a map.</summary>
    public double? Ago { get; init; }

    /// <summary>Whether they don't see it, and know where it is from a map (<see cref="Thing.OnMap"/>).</summary>
    public bool OnMap { get; init; }
}

/// <summary>One thing that can be typed.</summary>
/// <param name="Form">How it is asked for: "strike [who or what]".</param>
/// <param name="Says">What it does.</param>
public sealed record Command(string Form, string Says)
{
    /// <summary>The player's keys that do it, as "keys" has them, or null when it has none.</summary>
    public IReadOnlyList<string>? Keys { get; init; }
}
