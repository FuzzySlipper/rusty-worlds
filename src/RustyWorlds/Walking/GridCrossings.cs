using System.Numerics;

namespace RustyWorlds.Walking;

/// <summary>
/// Where a walker one grid holds crosses to another that holds its goal: a point both hold, that the first routes the
/// walker to and the other routes on to the goal. It is sought across a band either side of the straight way (so around
/// what stands on it), nearest the goal and nearest the way first. What was found, or that none was, is kept for each
/// walker while the grids stay as they were published: a crossing is checked again once the goal has gone
/// <see cref="Drift"/>, and one none was found for is sought again only once the goal has gone that far or the walker
/// <see cref="Spacing"/>.
/// </summary>
internal sealed class GridCrossings(WalkGround ground)
{
    /// <summary>How far apart the points tried are, along the way and across it, in metres.</summary>
    private const float Spacing = 2f;

    /// <summary>How far the goal may go from where a crossing was last checked before it is checked again, in metres.</summary>
    private const float Drift = 2f;

    /// <summary>How far either side of the straight way a crossing is looked for, in metres.</summary>
    private const float Reach = 16f;

    /// <summary>How far above the way's height the floor under a point is first looked for, then the farther probe, in metres.</summary>
    private const float NearProbe = 4f, FarProbe = 32f;

    private readonly Dictionary<ulong, Kept> kept = [];

    private readonly record struct Kept(Vector3 Goal, Vector3 Start, Vector3? Point, ulong Grid, ulong Other, ulong Published);

    internal Vector3? Find(ulong walker, Vector3 start, Vector3 goal, ulong startGrid, IReadOnlyList<ulong> grids, uint visited, ulong step)
    {
        ulong published = ground.Published(grids, step);
        if (kept.TryGetValue(walker, out Kept last) && last.Grid == startGrid && last.Published == published)
        {
            bool still = Vector3.Distance(last.Goal, goal) <= Drift;
            if (last.Point is not Vector3 point)
            {
                if (still && Vector3.Distance(last.Start, start) <= Spacing) return null;
            }
            else if (still) return point;
            else if (ground.Routes(last.Other, point, goal, visited))
            {
                kept[walker] = last with { Goal = goal, Start = start };
                return point;
            }
        }
        kept[walker] = new(goal, start, null, startGrid, startGrid, published);
        Vector3 way = (goal - start) with { Y = 0 };
        float length = way.Length();
        if (length < Spacing) return null;
        Vector3 along = way / length, across = new(-along.Z, 0, along.X);
        for (float distance = length - Spacing; distance > Spacing; distance -= Spacing)
        {
            Vector3 onWay = start + (goal - start) * (distance / length);
            for (float offset = 0; offset <= Reach; offset += Spacing)
                for (int side = 1; side >= (offset == 0 ? 1 : -1); side -= 2)
                {
                    Vector3 beside = onWay + across * (offset * side);
                    if ((ground.FloorUnder(beside, NearProbe, FarProbe) ?? ground.FloorUnder(beside, FarProbe, FarProbe)) is not float floor) continue;
                    Vector3 point = beside with { Y = floor };
                    if (!ground.Holds(startGrid, point)) continue;
                    for (int i = 0; i < grids.Count; i++)
                    {
                        ulong other = grids[i];
                        if (other == startGrid || !ground.Holds(other, point)) continue;
                        if (!ground.Routes(other, point, goal, visited) || !ground.Routes(startGrid, start, point, visited)) continue;
                        kept[walker] = new(goal, start, point, startGrid, other, published);
                        return point;
                    }
                }
        }
        return null;
    }

    internal void Forget(ulong walker) => kept.Remove(walker);
    internal void Clear() => kept.Clear();
}
