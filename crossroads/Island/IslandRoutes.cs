using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Land;
using RustyWorlds.Playing;

namespace Crossroads.Island;

/// <summary>
/// The way across a whole island. The grid about the player reaches only so far, and wouldn't know which way round a lake is the
/// shorter. The Engine finds the way over a grid of the land's own points, which <see cref="IslandWays"/> has worked out the costs of,
/// and here it is made straight and followed.
/// </summary>
/// <remarks>
/// The Engine's grid has a cost for each cell and none for a step from one to the next. So a step between two of the land's points is a
/// cell as well, and every second cell across and down is a point.
/// </remarks>
internal sealed class IslandRoutes : IFarWay, IDisposable
{
    /// <summary>How far ahead the next point is, and how far off a way one can be and still be on it, in metres.</summary>
    private const float Ahead = 22, OnIt = 30;

    /// <summary>The Engine counts costs in whole numbers, so they are in decimetres.</summary>
    private const float Costs = 10;
    private const ulong Grid = 1;

    private readonly IEngineContext engine;
    private readonly IslandLand land;
    private readonly SpatialSession session;
    private readonly uint cells;
    private (Vector2[] Points, Vector2 Goal)? way;

    internal IslandRoutes(IEngineContext engine, IslandLand land)
    {
        (this.engine, this.land) = (engine, land);
        LandGrid grid = land.Grid;
        List<PlanarNavCell> walkable = [];
        List<NavigationTraversalCell> costs = [];
        for (int i = 0; i < grid.Count; i++)
        {
            if (!land.Ways.OnMain(i)) continue;
            walkable.Add(Cell(i));
            // The steps across and down. The other two are those of the points beside it.
            for (int way = 0; way < 2; way++)
            {
                float cost = land.Ways.Step(i, way);
                if (float.IsPositiveInfinity(cost)) continue;
                PlanarNavCell step = Cell(i, IslandWays.Around[way].X, IslandWays.Around[way].Z);
                walkable.Add(step);
                costs.Add(new(step, true, (ulong)MathF.Max(1, cost * Costs)));
            }
        }
        cells = (uint)walkable.Count;
        // A grid that is handed in has a session to itself.
        session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
        engine.Spatial.ReplaceNavigation(new(session, new PlanarNavConfig(Grid, grid.Spacing / 2, 16, 0), walkable.ToArray()));
        engine.Spatial.ReplaceNavigationTraversal(new(session, costs.ToArray(), Grid));
    }

    private PlanarNavCell Cell(int point, int x = 0, int z = 0) => new(point % land.Grid.Side * 2 + x, 0, point / land.Grid.Side * 2 + z);

    public Vector3? Toward(Vector3 feet, Vector3 goal)
    {
        Vector2 at = new(feet.X, feet.Z), to = new(goal.X, goal.Z);
        if (way is not { } known || Vector2.Distance(known.Goal, to) > 1 || Beside(known.Points, at).Off > OnIt)
            way = Find(at, to) is Vector2[] found ? (found, to) : null;
        if (way?.Points is not Vector2[] points) return null;
        (_, int leg, float along) = Beside(points, at);
        float left = Ahead;
        for (; leg + 1 < points.Length; leg++, along = 0)
        {
            float rest = Vector2.Distance(points[leg], points[leg + 1]) - along;
            if (rest >= left) return On(Vector2.Lerp(points[leg], points[leg + 1], (along + left) / (rest + along)));
            left -= rest;
        }
        return On(points[^1]);
    }

    /// <summary>The cheapest way between two spots, or null when none leads there over dry land and through shallow water.</summary>
    internal Vector2[]? Find(Vector2 from, Vector2 to)
    {
        Vector2[]? across = Across(from, to);
        return land.Ways.AlongTrail(from, to) is var (points, cost) && float.IsFinite(cost) && (across is null || cost < land.Ways.Cost(across)) ? points : across;
    }

    private Vector2[]? Across(Vector2 from, Vector2 to)
    {
        (int first, int last) = (land.Ways.Near(from), land.Ways.Near(to));
        if (first < 0 || last < 0) return null;
        NavigationWeightedPathResult found = engine.Spatial.RequestWeightedNavigationPath(new(session, Cell(first), Cell(last), cells, Grid));
        if (found.Outcome != NavigationPathOutcome.Reached) return null;
        LandGrid grid = land.Grid;
        List<Vector2> points = [from];
        foreach (PlanarNavCell cell in found.Path.Span)
        {
            if (cell.X % 2 != 0 || cell.Z % 2 != 0) continue;
            int point = (int)(cell.Z / 2 * grid.Side + cell.X / 2);
            points.Add(new((float)grid.X(point), (float)grid.Z(point)));
        }
        points.Add(to);
        return land.Ways.Straightened(points);
    }

    private Vector3 On(Vector2 at) => new(at.X, (float)land.Walks(at.X, at.Y).Height, at.Y);

    /// <summary>Where on a way a point is: how far off it, on which stretch, and how far along that.</summary>
    private static (float Off, int Leg, float Along) Beside(Vector2[] points, Vector2 at)
    {
        (float Off, int Leg, float Along) best = (float.PositiveInfinity, 0, 0);
        for (int leg = 0; leg + 1 < points.Length; leg++)
        {
            Vector2 stretch = points[leg + 1] - points[leg];
            float length = stretch.Length(), along = length < .01f ? 0 : Math.Clamp(Vector2.Dot(at - points[leg], stretch) / length, 0, length);
            float off = Vector2.Distance(at, length < .01f ? points[leg] : points[leg] + stretch * (along / length));
            if (off < best.Off) best = (off, leg, along);
        }
        return best;
    }

    public void Dispose() => session.Dispose();
}
