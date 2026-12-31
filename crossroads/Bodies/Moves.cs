using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace Crossroads.Bodily;

/// <summary>What somebody does, as the game says it. Which motion plays it stands in moves.json, and nowhere in the code.</summary>
internal enum Move
{
    Stand, Walk, Sit, Lie, Raise,

    // What only somebody who fights does. In a blow the motion has three parts of the same length, for the arm that goes back, the strike and the recovery. So it has in a spell.
    Ready, Guards, Sidestep, Above, Slam, FromRight, Thrust, Punch, HookRight, HookLeft, Aim, Bolt, Fireball, HoldsSpell, Beam, Ward, Flinch, Stagger, StaggerLeft, StaggerRight, Fall,

    // What somebody does who has lost heart. Kneeling has three parts of the same length too: he goes down, he kneels, and he gets up.
    Shies, Run, RunsLooking, Kneel,

    // What people do in a village while they stand, or with the upper half of them while they sit.
    Idle, Listen, Nod, Talk, Wave,

    // How they walk whose feet stay on the ground, and how they run. Whoever fights, or goes along with a fight, has the others.
    Stroll, Hurry,

    // How they get onto a seat and off it again. The seat says how far they are.
    SitsDown, StandsUp,

    // What they do at a place of work. A blow is one, over and over.
    Hammers, Wipes, Inspects, Watches, Chops, Saws, Lifts,

    // How one gives somebody something with the right hand, and takes it. It goes over in the middle of both.
    Gives, Takes,

    // How they run who run away. It has the stride of the other run, so the one goes over into the other.
    Flees,

    // How they get into bed and out of it, on the left and on the right of whoever lies there. The bed says how far they are.
    LiesDownLeft, LiesDownRight, RisesLeft, RisesRight,

    // How one gets up from the ground with a hand from somebody, and how that one pulls. Both begin at the same moment.
    GetsUp, PullsUp,

    // How one works a pump with both hands, one stroke over and over, and how one throws water from a bucket. The pump and the throw say how far they are.
    Pumps, ThrowsWater,

    // The blows of the ring for whoever strikes elsewhere, whatever body they have. Their feet stay where they are, and the blow says how far it is.
    StrikesAbove, StrikesRight, Stabs, Punches,
}

/// <summary>A seat, and how far whoever has it has got with sitting down on it or getting up.</summary>
/// <param name="At">The middle of its top.</param>
/// <param name="Yaw">Which way one looks who sits there, in radians.</param>
internal readonly record struct Seated(Vector3 At, float Yaw, Settled Is);

/// <summary>A bed, and how far whoever has it has got with getting in or out.</summary>
/// <param name="At">The middle of its top.</param>
/// <param name="Yaw">Which way the feet point of whoever lies there, in radians.</param>
internal readonly record struct Bedded(Vector3 At, float Yaw, Settled Is)
{
    /// <summary>Whether it is no bed but the ground. Then they lie where the motion has them, and get up onto the spot where the game has their feet.</summary>
    internal bool IsGround { get; init; }
}

/// <summary>Two of whom one pulls the other up from the ground by the hand.</summary>
internal static class Raising
{
    /// <summary>How far apart they stand, how long it takes until the one is up, and until the other is upright again as well, in metres and seconds.</summary>
    internal const float Apart = .78f, Up = 3.467f, Over = 4.667f;

    /// <summary>How far to the side the one who pulls stands, in metres. Both use the right hand, and so neither has their head before that of the other.</summary>
    private const float Aside = .18f;

    /// <summary>Where the one who pulls stands, and turned to the other.</summary>
    /// <param name="feet">Where the other will stand,</param>
    /// <param name="yaw">and which way they will look then. While they lie there their feet point that way.</param>
    internal static (Vector3 Feet, float Yaw) Pulls(Vector3 feet, float yaw) =>
        (feet + Facing.Forward(yaw) * Apart + Facing.Forward(yaw + MathF.PI / 2) * Aside, yaw + MathF.PI);

    /// <summary>When their hands meet and when they let go, and how long each hand is on its way to the other, in seconds.</summary>
    internal const float Meet = 1.4f, LetGo = 2.75f, Reach = .45f;
}

/// <summary>The motion that plays a move.</summary>
/// <param name="Clip">Its name in the file of motions.</param>
/// <param name="Goes">Whether it goes somewhere. Then it plays as fast as somebody really gets on, so that the feet don't slide, and otherwise by the clock.</param>
/// <param name="Laid">For one that is made upright and played on one's back: how far the middle of the body is above what it lies on, in metres.</param>
/// <param name="Seat">For sitting: how high the seat is for which it was made, in metres. Feet are on the floor at a seat of that height.</param>
/// <param name="GoesLeft">The same, for one that goes to their left. Backwards it goes to the right.</param>
/// <param name="Steps">Whether their legs walk under it when they get on.</param>
/// <param name="Once">Whether it is done once, from its beginning to its end, and not over and over.</param>
/// <param name="Fights">Whether it is in the file with the motions of a fight, which not every body has.</param>
internal sealed record Motion(string Clip, bool Goes = false, bool GoesLeft = false, float? Laid = null, float Seat = 0, bool Steps = false, bool Fights = false, bool Once = false);

/// <summary>
/// A body, a plainer one for when it is far away, and the files with its motions, which bodies with the same bones share. Those of a fight are in one of their
/// own, for whoever can fight, so that nobody else has to load them. What people do in a village comes from Studio's library, in a file of its own too.
/// </summary>
internal sealed record BodyFiles(string Model, string Far, string Motions, string Village, string? Fights = null);

/// <summary>The table: the bodies by their names, which motion plays each move, and who has which body.</summary>
internal sealed record MoveTable(Dictionary<string, BodyFiles> Bodies, Dictionary<string, Motion> Moves, Dictionary<string, string> People)
{
    /// <summary>What is written down beside each file of motions for a village, by the name of that file.</summary>
    [JsonIgnore]
    internal IReadOnlyDictionary<string, WrittenMarks> Marks { get; init; } = new Dictionary<string, WrittenMarks>();

    /// <summary>What stands in the program's own moves.json. A move without a motion is an error at once, and not when somebody first makes it.</summary>
    internal static MoveTable Read()
    {
        using Stream file = typeof(MoveTable).Assembly.GetManifestResourceStream("moves.json")!;
        MoveTable read = JsonSerializer.Deserialize(file, WrittenMoves.Default.MoveTable)!;
        MoveTable table = read with { Moves = new(read.Moves, StringComparer.OrdinalIgnoreCase), Marks = read.Bodies.Values.Select(body => body.Village).Distinct().ToDictionary(village => village, MarksOf) };
        foreach (Move move in Enum.GetValues<Move>())
            if (!table.Moves.ContainsKey($"{move}")) throw new InvalidDataException($"moves.json has no motion for \"{move}\".");
        foreach ((string who, string body) in table.People)
            if (!table.Bodies.ContainsKey(body)) throw new InvalidDataException($"moves.json gives {who} the body \"{body}\", which it doesn't have.");
        return table;
    }

    private static WrittenMarks MarksOf(string village)
    {
        string name = Path.ChangeExtension(Path.GetFileName(village), ".marks.json");
        using Stream file = typeof(MoveTable).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException($"There is no {name} for {village}. make-people.mjs --village writes both.");
        return JsonSerializer.Deserialize(file, WrittenMarksContext.Default.WrittenMarks)!;
    }

    internal Motion this[Move move] => Moves[$"{move}"];

    /// <summary>Which body somebody has: what stands there for their whole name, or for its first part, such as "Tam" of "Tam Birch" and "raider" of "raider-3". Whoever isn't there has none.</summary>
    internal string? BodyOf(string who) => People.TryGetValue(who, out string? body) || who.IndexOfAny([' ', '-']) is > 0 and int end && People.TryGetValue(who[..end], out body) ? body : null;
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(MoveTable))]
internal sealed partial class WrittenMoves : JsonSerializerContext;
