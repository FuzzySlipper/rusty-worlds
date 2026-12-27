using Crossroads.Scenes;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Towns;

/// <summary>A town's boxes in a scene. A house that burns, a gate that shuts and a gap in the wall change only their own.</summary>
/// <param name="world">The scene's boxes.</param>
/// <param name="town">How it is laid out.</param>
/// <param name="cameUp">Told whenever something solid has come up, whatever it was. Somebody may stand there.</param>
internal sealed class BuiltTown(BoxWorld world, LaidTown town, Action cameUp) : IGridCells, IDisposable
{
    private readonly Dictionary<string, IDisposable> built = [];
    // Gates that are shut. They close the way on the grid at once, and need not wait until it has been derived again.
    private readonly List<Box> leaves = [];

    public ulong Revision { get; private set; }

    /// <summary>Builds all of it, as it is now.</summary>
    internal void Build(TownPlan now, Func<int, bool> isRuin)
    {
        Put("outside", town.Outside);
        foreach (LaidHouse house in town.Houses) House(house.Number, isRuin(house.Number));
        foreach (WayIn way in town.WaysIn) Put($"frame of {way.Name}", LaidTown.Frame(way));
        Walls(now);
        Gates(now);
    }

    internal void House(int number, bool isRuin) => Put($"house {number}", town.Boxes(town.House(number), isRuin));

    /// <summary>The walls, with a hole for every way in that there is now.</summary>
    internal void Walls(TownPlan now)
    {
        foreach (TownWall wall in now.Walls) Put($"wall {wall.Name}", LaidTown.Boxes(wall, now.WaysIn));
    }

    internal void Gates(TownPlan now)
    {
        leaves.Clear();
        leaves.AddRange(now.WaysIn.Where(way => !way.Open).Select(LaidTown.Leaf));
        Put("gates", leaves);
        Revision++;
    }

    public void AddTo(GridCells cells)
    {
        foreach (Box leaf in leaves) cells.Solid(leaf.Centre - leaf.Size / 2, leaf.Centre + leaf.Size / 2, -leaf.Turned);
    }

    private void Put(string what, IEnumerable<Box> boxes)
    {
        if (built.Remove(what, out IDisposable? was)) was.Dispose();
        Box[] all = [.. boxes];
        if (all.Length == 0) return;
        built.Add(what, world.Add(all));
        cameUp();
    }

    public void Dispose()
    {
        foreach (IDisposable one in built.Values) one.Dispose();
        built.Clear();
    }
}
