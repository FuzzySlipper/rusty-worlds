using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;

namespace RustyWorlds.Developing;

/// <summary>Switches a game's overlays from its console, a tool or a script. A game registers it with its other commands.</summary>
public sealed class OverlaysDebugModule(Overlays overlays) : IDebugCommandModule
{
    [DebugCommand("overlays.list", Description = "Name every overlay there is here, what it shows, and whether it is on.")]
    public DebugCommandResult List() => DebugCommandResult.Success(overlays.Here.Count == 0 ? "There are no overlays here."
        : string.Join('\n', overlays.Here.Select(one => $"{one.Name} ({(overlays.On.Contains(one.Name) ? "on" : "off")}): {one.Shows}")));

    [DebugCommand("overlays.data", Description = "The same as data for a tool.")]
    public DebugCommandResult Data() => DebugCommandResult.Success(new JsonArray([.. overlays.Here.Select(one => new JsonObject { ["name"] = one.Name, ["shows"] = one.Shows, ["on"] = overlays.On.Contains(one.Name) })]).ToJsonString());

    [DebugCommand("overlays.on", Description = "Draw an overlay over the game, by its name in overlays.list, or 'all'. It stays on from scene to scene.")]
    public DebugCommandResult On(string name) => Switch(name, true);

    [DebugCommand("overlays.off", Description = "Stop drawing an overlay, by its name, or 'all'.")]
    public DebugCommandResult Off(string name) => Switch(name, false);

    private DebugCommandResult Switch(string name, bool on)
    {
        if (name == Overlays.All)
        {
            if (!on) overlays.AllOff();
            else foreach (IOverlay one in overlays.Here) overlays.Switch(one.Name, true);
        }
        else if (!overlays.Switch(name, on))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"There is no overlay '{name}' here. There {(overlays.Here.Count == 0 ? "are none" : $"is {string.Join(", ", overlays.Here.Select(one => one.Name))}")}.");
        return DebugCommandResult.Success(overlays.On.Count == 0 ? "No overlay is on." : $"On: {string.Join(", ", overlays.On)}.");
    }
}
