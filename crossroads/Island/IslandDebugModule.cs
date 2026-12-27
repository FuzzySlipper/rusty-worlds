using Crossroads.Scenes;
using Rusty.Engine.Debugging;

namespace Crossroads.Island;

/// <summary>Takes an island's trail away and brings it back, so that one can look at the same ground with it and without.</summary>
internal sealed class IslandDebugModule(Func<Stage> stage) : IDebugCommandModule
{
    [DebugCommand("island.trail", Description = "Make the island anew with its trail, bridge and shelter, or without them. Everybody stays where they are.")]
    public DebugCommandResult Trail(bool there) => stage().Scene is not IslandScene island ? DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "There is no trail here. It is on the island.")
        : island.HaveTrail(there) ? DebugCommandResult.Success($"trail={there}") : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "You are still on your way to an island.");
}
