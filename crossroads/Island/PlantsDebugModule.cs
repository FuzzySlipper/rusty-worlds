using Crossroads.Scenes;
using Rusty.Engine.Debugging;

namespace Crossroads.Island;

/// <summary>Takes the drawn plants of an island away and brings them back, and counts them, for measuring what they cost. The trunks stay solid.</summary>
internal sealed class PlantsDebugModule(Func<Stage> stage) : IDebugCommandModule
{
    [DebugCommand("plants.show", Description = "Draw the island's trees, shrubs and grass, or leave them out. The trunks stay solid.")]
    public DebugCommandResult Show(bool shown)
    {
        if (Woods is not IslandWoods woods) return NoneHere;
        woods.Show(shown);
        return Read();
    }

    [DebugCommand("plants.read", Description = "How many plants and clumps of grass there are to draw, and whether all of them are there yet.")]
    public DebugCommandResult Read() => Woods is not IslandWoods woods ? NoneHere
        : DebugCommandResult.Success($"plants={woods.Count.Plants} clumps={woods.Count.Clumps} complete={woods.IsDrawn} trunks={((IslandScene)stage().Scene).Trunks?.Count ?? 0}");

    private IslandWoods? Woods => (stage().Scene as IslandScene)?.Woods;
    private static DebugCommandResult NoneHere => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "No plants are drawn here. They grow on the island.");
}
