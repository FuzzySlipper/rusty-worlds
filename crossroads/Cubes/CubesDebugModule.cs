using Rusty.Engine.Debugging;

namespace Crossroads.Cubes;

/// <summary>Chooses how things are drawn from a tool, as the developer menu does in the window.</summary>
internal sealed class CubesDebugModule(DrawnAs chosen) : IDebugCommandModule
{
    private static readonly Way[] All = Enum.GetValues<Way>();

    internal static string WordOf(Way way) => way.ToString().ToLowerInvariant();

    [DebugCommand("cubes.draw", Description = "Draw the simple things of a scene that has models for them as boxes, or as small cubes: meshes, voxels or objects.")]
    public DebugCommandResult Draw(string way)
    {
        int at = Array.FindIndex(All, one => WordOf(one) == way);
        if (at < 0) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"There is no such way: {string.Join(", ", All.Select(WordOf))}.");
        chosen.Now = All[at];
        return DebugCommandResult.Success($"Things are drawn as {way}.");
    }

    [DebugCommand("cubes.shadows", Description = "Have the sun throw shadows in a scene that has models of small cubes, or not.")]
    public DebugCommandResult Shadows(bool on)
    {
        chosen.Shadows = on;
        return DebugCommandResult.Success(on ? "The sun throws shadows." : "The sun throws no shadows.");
    }
}
