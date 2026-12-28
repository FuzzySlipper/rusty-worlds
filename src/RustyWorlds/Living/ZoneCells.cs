using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Living;

/// <summary>
/// The zones that people go round, as one part of a grid: a metre through one costs as much as so many round it. It counts for everybody who walks by that grid. So where
/// some know of a zone and others don't, the game keeps a second grid of the same ground without this part, and gives each walker theirs (<see cref="WalkRequest.Grids"/>).
/// <para>A zone that goes with somebody isn't in it, or the grid would change with every step they take. People keep out of that one by <see cref="Zones.MayStep"/>.</para>
/// </summary>
/// <param name="zones">The zones.</param>
/// <param name="roster">Who knows how places lie in the scene.</param>
/// <param name="cost">
/// What a metre through one is worth, in metres of way round it. With much more than the longest way round there is, nobody goes through who could go round.
/// </param>
/// <param name="which">Which of them count on this grid, or null for all that are shunned.</param>
public sealed class ZoneCells(Zones zones, Roster roster, uint cost = 50, Func<Zone, bool>? which = null) : IGridCells
{
    public ulong Revision => zones.Laid;

    public void AddTo(GridCells cells)
    {
        foreach (Zone zone in zones.All)
            if (zone.Kind.Shunned && zone.With is null && which?.Invoke(zone) != false) Add(cells, zone, roster.InScene(zone.Place, zone.At));
    }

    /// <summary>Cell by cell: a box about a round one would close the corners as well, and a game's own fire may burn at a few spots of its shape only.</summary>
    private void Add(GridCells cells, Zone zone, Vector3 at)
    {
        ZoneShape shape = zone.Kind.Shape;
        Vector3 reach = new(shape.Reach, 0, shape.Reach);
        (long X, long Z) first = cells.ColumnAt(at - reach), last = cells.ColumnAt(at + reach);
        // Whoever goes from the middle of one cell to the middle of the next would cut through the edge of it otherwise.
        float half = Vector3.Distance(cells.Middle(0, 0), cells.Middle(1, 0)) / 2;
        for (long z = Math.Max(first.Z - 1, cells.First.Z); z <= last.Z + 1 && z < cells.End.Z; z++)
            for (long x = Math.Max(first.X - 1, cells.First.X); x <= last.X + 1 && x < cells.End.X; x++)
            {
                Vector3 middle = cells.Middle(x, z);
                if (!shape.Covers(middle - at, zone.Yaw, half)) continue;
                foreach (GridSupport support in cells.Column(x, z))
                    if (support.StandingY >= at.Y - ZoneKind.Under && support.StandingY < at.Y + shape.Height && IsIn(zone, middle with { Y = support.StandingY }, half))
                        cells.Cost(support.Cell, cost);
            }
    }

    /// <summary>Whether a zone is anywhere in a cell: in its middle, or at its edge, where people come through on their way to the next.</summary>
    private bool IsIn(Zone zone, Vector3 middle, float half)
    {
        bool within = false;
        // The middle first: in most cells that is all there is to ask.
        for (int i = 0; i < 9; i++)
        {
            int spot = (i + 4) % 9;
            Vector3 feet = roster.InPlace(zone.Place, middle + new Vector3((spot % 3 - 1) * half, 0, (spot / 3 - 1) * half));
            if (!zone.Holds(feet)) continue;
            if (zones.IsAt(zone, feet)) return true;
            within = true;
        }
        // Its edge just touches the cell between the spots that were asked about.
        return !within;
    }
}
