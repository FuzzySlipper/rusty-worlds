using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Walking;

/// <summary>What a stand-in is wanted for.</summary>
public enum FootingFor
{
    /// <summary>A walker standing where no grid holds it.</summary>
    Start,
    /// <summary>A goal no grid holds, such as someone on a table.</summary>
    Goal,
}

/// <summary>Ground wanted for a walker or its goal.</summary>
/// <param name="Grid">The grid to look on.</param>
/// <param name="Walker">Who it is for.</param>
/// <param name="Near">The point no grid holds.</param>
/// <param name="Goal">Where the walker is going; the same point when that is what no grid holds.</param>
/// <param name="For">Which of the two it stands in for.</param>
public readonly record struct FootingAsk(ulong Grid, Walker Walker, Vector3 Near, Vector3 Goal, FootingFor For);

/// <summary>Finds ground to stand on for a walker, or a goal, that a grid doesn't hold.</summary>
public interface IFooting
{
    /// <summary>A point the walker can stand on near the one asked about, or none.</summary>
    Vector3? StandIn(in FootingAsk ask);

    /// <summary>
    /// Whether the walker is set on its stand-in at once; otherwise it walks there. It is asked only when the walker fits
    /// there, and no wall or shut door stands between the two.
    /// </summary>
    bool SetDown(in Walker walker, Vector3 floor, Vector3 footing, ulong step);

    void Forget(ulong walker);
}

/// <summary>How a walker gets out of a cell that has closed around it, such as one that flooded.</summary>
public interface IWayOut
{
    /// <summary>
    /// The point it makes for, straight and through whatever cells are closed, until it stands where routes start again.
    /// It stops at a wall or a shut door on the way.
    /// </summary>
    Vector3 Toward(in Walker walker, Vector3 floor, Vector3 goal, ulong grid);
}

/// <summary>Straight for its goal, as a creature wades across to whoever it is after.</summary>
public sealed class StraightOut : IWayOut
{
    public Vector3 Toward(in Walker walker, Vector3 floor, Vector3 goal, ulong grid) => goal;
}

/// <summary>
/// To the nearest ground nothing blocks, on the grid it stands on and with no wall or shut door on the way; it stays
/// where it is when there is none near.
/// </summary>
public sealed class NearestOut(WalkGround ground, IReadOnlyList<WalkGrid> grids, StandInSearch search) : IWayOut
{
    public Vector3 Toward(in Walker walker, Vector3 floor, Vector3 goal, ulong grid)
    {
        for (int i = 0; i < grids.Count; i++)
        {
            if (grids[i].Id != grid) continue;
            return grids[i].StandIn(floor, search, (ground, walker.Body, floor), static (from, place) => !from.ground.Walled(from.Body, from.floor, place)) ?? floor;
        }
        return floor;
    }
}

/// <summary>Where a stand-in is looked for about a point.</summary>
/// <param name="Rings">How many cells each way.</param>
/// <param name="Level">How far above or below the point it may be, in metres, so no other storey is taken for this one.</param>
/// <param name="Within">The furthest it may be, in metres.</param>
public readonly record struct StandInSearch(int Rings, float Level, float Within = float.PositiveInfinity);

/// <summary>
/// Stand-ins from grids Worlds derived: the nearest ground nothing blocks, that the game doesn't refuse. A walker close
/// to its stand-in is set on it, but not often; otherwise it walks there. Its stand-in is on its own side of every wall
/// and shut door: one lodged inside something solid has none, and is the game's to free. A goal's is too wherever there
/// is such ground, so nobody goes round behind the wall someone has their back to. Of those places the nearest is taken
/// that the walker itself fits, which may be wider or taller than the body its grid is made for. Where it fits none, it
/// walks to the nearest, and isn't set there.
/// <para>
/// A stand-in is where routes stand in a cell: in its middle, or aside of that by a wall or a shut door. For someone in a
/// corner on cells of 0.8 m it can be 1.2 m from them, which a strike must reach.
/// </para>
/// </summary>
/// <param name="ground">What tells of the walls and shut doors between.</param>
/// <param name="grids">The grids it can look on, by id.</param>
/// <param name="search">Where it looks.</param>
/// <param name="within">How near a stand-in a walker is set on, in metres; nothing never sets one.</param>
/// <param name="againAfter">How many steps after one was set down it may be again.</param>
/// <param name="accepts">
/// Whether the game takes a place, nearest first: one its goal can be reached from (<see cref="WalkGrid.Joined"/>), one
/// joined to the street both ways, open floor rather than a pocket (<see cref="WalkGrid.Open"/>), or not taken by
/// someone else. None, any will do.
/// </param>
/// <param name="orNearest">Whether the nearest place serves when the game takes none of them.</param>
public sealed class Footing(WalkGround ground, IReadOnlyList<WalkGrid> grids, StandInSearch search, float within, ulong againAfter,
    Func<WalkGrid, FootingAsk, Vector3, bool>? accepts = null, bool orNearest = false) : IFooting
{
    /// <summary>How far a goal may shift before its stand-in is looked for again, in metres.</summary>
    private const float Shift = .25f;

    private readonly Dictionary<ulong, ulong> setDownAt = [];
    // The stand-in last found for each walker's goal, so a goal that stays on its table isn't searched about every step.
    private readonly Dictionary<ulong, Kept> goals = [];

    private readonly record struct Kept(ulong Grid, ulong Revision, Vector3 Near, Vector3? Found);

    /// <summary>
    /// One search: what is asked, and what a place must pass. It takes either the places the walker fits or the others, so
    /// that the game is asked about each of them once.
    /// </summary>
    private readonly record struct Look(WalkGround Ground, WalkGrid Grid, FootingAsk Ask, Func<WalkGrid, FootingAsk, Vector3, bool>? Accepts, bool SameSide, bool Fits)
    {
        internal bool Takes(Vector3 place) => (!SameSide || !Ground.Walled(Ask.Walker.Body, Ask.Near, place))
            && HasRoom(place) == Fits && (Accepts is null || Accepts(Grid, Ask, place));

        /// <summary>Whether the walker fits there, or as far beside it as a shut door moves it.</summary>
        private bool HasRoom(Vector3 place)
        {
            Vector3 clear = Ground.ClearOfDoors(Ask.Walker.Body, place);
            return Ground.HasRoom(Ask.Walker.Body, clear) && (clear == place || !Ground.Walled(Ask.Walker.Body, Ask.Near, clear));
        }
    }

    public Vector3? StandIn(in FootingAsk ask)
    {
        for (int i = 0; i < grids.Count; i++)
        {
            WalkGrid grid = grids[i];
            if (grid.Id != ask.Grid) continue;
            if (ask.For == FootingFor.Start) return Search(grid, ask);
            if (goals.TryGetValue(ask.Walker.Id, out Kept kept) && kept.Grid == ask.Grid && kept.Revision == grid.Revision
                && Vector3.DistanceSquared(kept.Near, ask.Near) <= Shift * Shift) return kept.Found;
            Vector3? found = Search(grid, ask);
            goals[ask.Walker.Id] = new(ask.Grid, grid.Revision, ask.Near, found);
            return found;
        }
        return null;
    }

    private Vector3? Search(WalkGrid grid, in FootingAsk ask) => Nearest(grid, ask, accepts) ?? (accepts is not null && orNearest ? Nearest(grid, ask, null) : null);

    /// <summary>
    /// The nearest place on the same side of every wall and shut door that the walker fits, or, where it fits none, the
    /// nearest there is; for a goal with none, as one inside something solid, any side.
    /// </summary>
    private Vector3? Nearest(WalkGrid grid, in FootingAsk ask, Func<WalkGrid, FootingAsk, Vector3, bool>? taken) =>
        Nearest(grid, ask, taken, sameSide: true, fits: true) ?? Nearest(grid, ask, taken, sameSide: true, fits: false)
            ?? (ask.For == FootingFor.Goal ? Nearest(grid, ask, taken, sameSide: false, fits: true) ?? Nearest(grid, ask, taken, sameSide: false, fits: false) : null);

    private Vector3? Nearest(WalkGrid grid, in FootingAsk ask, Func<WalkGrid, FootingAsk, Vector3, bool>? taken, bool sameSide, bool fits) =>
        grid.StandIn(ask.Near, search, new Look(ground, grid, ask, taken, sameSide, fits), static (look, place) => look.Takes(place));

    public bool SetDown(in Walker walker, Vector3 floor, Vector3 footing, ulong step)
    {
        if (Vector3.DistanceSquared(floor, footing) > within * within) return false;
        if (setDownAt.TryGetValue(walker.Id, out ulong last) && step - last < againAfter) return false;
        setDownAt[walker.Id] = step;
        return true;
    }

    public void Forget(ulong walker)
    {
        setDownAt.Remove(walker);
        goals.Remove(walker);
    }
}
