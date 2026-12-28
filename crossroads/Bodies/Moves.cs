using System.Text.Json;
using System.Text.Json.Serialization;

namespace Crossroads.Bodily;

/// <summary>What somebody does, as the game says it. Which motion plays it stands in moves.json, and nowhere in the code.</summary>
internal enum Move { Stand, Walk, Sit, Lie }

/// <summary>The motion that plays a move.</summary>
/// <param name="Clip">Its name in the file of motions.</param>
/// <param name="Pace">For one that goes somewhere: the speed at which its feet don't slide, in metres a second. Without one it goes by the clock.</param>
/// <param name="Laid">For one that is made upright and played on one's back: how far the middle of the body is above what it lies on, in metres.</param>
internal sealed record Motion(string Clip, float Pace = 0, float? Laid = null);

/// <summary>The table: the bodies by their names, the one file with all motions, and which of them plays each move.</summary>
internal sealed record MoveTable(string Motions, Dictionary<string, string> Bodies, Dictionary<string, Motion> Moves)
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
