using System.Numerics;

namespace RustyWorlds.Walking;

/// <summary>
/// Where a walker one grid holds crosses to another that holds its goal: a point both hold, that the first routes the
/// walker to and the other routes on to the goal. It is sought across a band either side of the straight way (so around
/// what stands on it), nearest the goal and nearest the way first. A goal may also lie only a step or two off, on ground the
/// walker's own grid lacks: then it is sought close about the walker, by the shortest way first. What was found, or that none
/// was, is kept for each walker while the grids stay as they were published: a crossing is checked again once the goal has gone
/// <see cref="Drift"/>, and one none was found for is sought again only once the goal has gone that far or the walker
/// <see cref="Spacing"/>, or <see cref="Close"/> with the goal near.
/// </summary>
internal sealed class GridCrossings(WalkGround ground)
{
    /// <summary>How far apart the points tried are, along the way and across it, in metres.</summary>
    private const float Spacing = 2f;

    /// <summary>How far the goal may go from where a crossing was last checked before it is checked again, in metres.</summary>
    private const float Drift = 2f;

    /// <summary>How far either side of the straight way a crossing is looked for, in metres.</summary>
    private const float Reach = 16f;

    /// <summary>How near a goal is sought close about the walker, how far apart the points tried there are, in metres, and how many to each side.</summary>
    private const float Near = 2f * Spacing, Close = .5f;
    private const int CloseBy = 5;

    /// <summary>
    /// The most points close by that are asked for a way: where those that both grids hold lead nowhere, the others hardly
    /// ever do, and each costs a search of all the ground that hangs together.
    /// </summary>
    private const int MostAsked = 6;

    /// <summary>How far above and below the walker's floor the floor under a point close by is looked for, in metres.</summary>
    private const float CloseAbove = 1f, CloseBelow = 2f;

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
                if (still && Vector3.Distance(last.Start, start) <= (Vector3.Distance(start, goal) > Near ? Spacing : Close)) return null;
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
        if ((length > Near ? OnWay(start, goal, way, length, startGrid, grids, visited) : CloseAbout(start, goal, startGrid, grids, visited)) is not { } found) return null;
        kept[walker] = new(goal, start, found.Point, startGrid, found.Other, published);
        return found.Point;
    }

    /// <summary>A crossing across a band either side of the straight way.</summary>
    private (Vector3 Point, ulong Other)? OnWay(Vector3 start, Vector3 goal, Vector3 way, float length, ulong startGrid, IReadOnlyList<ulong> grids, uint visited)
    {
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
                    for (int i = 0; i < grids.Count; i++)
                        if (Both(startGrid, grids[i], point) && Joins(start, point, goal, startGrid, grids[i], visited)) return (point, grids[i]);
                }
        }
        return null;
    }

    /// <summary>A crossing close about the walker.</summary>
    private (Vector3 Point, ulong Other)? CloseAbout(Vector3 start, Vector3 goal, ulong startGrid, IReadOnlyList<ulong> grids, uint visited)
    {
        const int across = 2 * CloseBy + 1;
        Span<float> ways = stackalloc float[across * across];
        for (int i = 0; i < ways.Length; i++) ways[i] = Bodies.Planar(At(i) - start) + Bodies.Planar(goal - At(i));
        int asked = 0;
        for (int tried = 0; tried < ways.Length; tried++)
        {
            int next = 0;
            for (int i = 1; i < ways.Length; i++)
                if (ways[i] < ways[next]) next = i;
            ways[next] = float.PositiveInfinity;
            Vector3 beside = At(next);
            if (ground.FloorUnder(beside, CloseAbove, CloseBelow) is not float floor) continue;
            Vector3 point = beside with { Y = floor };
            for (int i = 0; i < grids.Count; i++)
            {
                if (!Both(startGrid, grids[i], point)) continue;
                if (Joins(start, point, goal, startGrid, grids[i], visited)) return (point, grids[i]);
                if (++asked == MostAsked) return null;
            }
        }
        return null;

        Vector3 At(int i) => start + new Vector3(i % across - CloseBy, 0f, i / across - CloseBy) * Close;
    }

    private bool Both(ulong startGrid, ulong other, Vector3 point) => other != startGrid && ground.Holds(startGrid, point) && ground.Holds(other, point);

    /// <summary>Whether a point a walker's grid and another hold is a crossing: the one leads it there, and the other on to its goal.</summary>
    private bool Joins(Vector3 start, Vector3 point, Vector3 goal, ulong startGrid, ulong other, uint visited) =>
        ground.Routes(other, point, goal, visited) && ground.Routes(startGrid, start, point, visited);

    internal void Forget(ulong walker) => kept.Remove(walker);
    internal void Clear() => kept.Clear();
}
