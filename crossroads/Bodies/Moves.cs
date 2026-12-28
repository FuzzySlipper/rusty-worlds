using System.Text.Json;
using System.Text.Json.Serialization;

namespace Crossroads.Bodily;

/// <summary>What somebody does, as the game says it. Which motion plays it stands in moves.json, and nowhere in the code.</summary>
internal enum Move { Stand, Walk, Sit, Lie }

/// <summary>The motion that plays a move.</summary>
/// <param name="Clip">Its name in the file of motions.</param>
/// <param name="Goes">Whether it goes somewhere. Then it plays as fast as somebody really gets on, so that the feet don't slide, and otherwise by the clock.</param>
/// <param name="Laid">For one that is made upright and played on one's back: how far the middle of the body is above what it lies on, in metres.</param>
/// <param name="Seat">For sitting: how high the seat is for which it was made, in metres. Feet are on the floor at a seat of that height.</param>
internal sealed record Motion(string Clip, bool Goes = false, float? Laid = null, float Seat = 0);

/// <summary>A body, and the file with its motions, which are made for its own bones.</summary>
internal sealed record BodyFiles(string Model, string Motions);

/// <summary>The table: the bodies by their names, and which motion plays each move.</summary>
internal sealed record MoveTable(Dictionary<string, BodyFiles> Bodies, Dictionary<string, Motion> Moves)
{
    /// <summary>What stands in the program's own moves.json. A move without a motion is an error at once, and not when somebody first makes it.</summary>
    internal static MoveTable Read()
    {
        using Stream file = typeof(MoveTable).Assembly.GetManifestResourceStream("moves.json")!;
        MoveTable read = JsonSerializer.Deserialize(file, WrittenMoves.Default.MoveTable)!;
        MoveTable table = read with { Moves = new(read.Moves, StringComparer.OrdinalIgnoreCase) };
        foreach (Move move in Enum.GetValues<Move>())
            if (!table.Moves.ContainsKey($"{move}")) throw new InvalidDataException($"moves.json has no motion for \"{move}\".");
        return table;
    }

    internal Motion this[Move move] => Moves[$"{move}"];
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(MoveTable))]
internal sealed partial class WrittenMoves : JsonSerializerContext;
