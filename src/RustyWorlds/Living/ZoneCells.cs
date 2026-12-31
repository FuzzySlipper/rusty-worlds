using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Living;

/// <summary>
/// The zones that people go round, as one part of a grid: a metre through one costs as much as so many round it. It counts for everybody who walks by that grid but for those
/// who leave the zone out: whoever hasn't seen it, or isn't hurt by it. Who that is <see cref="Zones.LeavesOut"/> says, and a game gives it to its walkers as <see cref="WalkRules.LeavesOut"/>.
/// <para>A zone that goes with somebody isn't in it, or the grid would change with every step they take. People keep out of that one by <see cref="Zones.MayStep"/>.</para>
/// </summary>
/// <param name="zones">The zones.</param>
/// <param name="roster">Who knows how places lie in the scene.</param>
/// <param name="cost">
/// What a metre through one is worth, in metres of way round it, unless its kind says (<see cref="ZoneKind.Costs"/>). With much more than the longest way round there is, nobody goes through who could go round.
/// </param>
/// <param name="which">Which of them count on this grid, or null for all that are shunned.</param>
public sealed class ZoneCells(Zones zones, Roster roster, uint cost = 50, Func<Zone, bool>? which = null) : IGridCells
{
    /// <summary>The Engine takes feet this far under a box or over it for in it, in metres, and a little more is left for rounding.</summary>
    private const float Off = .06f;

    public ulong Revision => zones.Laid;

    // The cells of the zone that is being laid, and the boxes they have been put into so far.
    private readonly HashSet<PlanarNavCell> within = [];
    private readonly List<Row> rows = [];

    /// <summary>Cells side by side, from one column to another, and the heights that feet stand at in them.</summary>
    private record struct Row(long From, long To, long First, long Last, float Low, float High);

    public void AddTo(GridCells cells)
    {
        foreach (Zone zone in zones.All)
            if (zone.Kind.Shunned && zone.With is null && which?.Invoke(zone) != false) Add(cells, zone, roster.InScene(zone.Place, zone.At));
    }

    /// <summary>
    /// Cell by cell, and then in boxes that have just these cells, for somebody can only leave out a box. One box about a round zone would close the corners as well, and a game's own
    /// fire may burn at a few spots of its shape only.
    /// </summary>
    private void Add(GridCells cells, Zone zone, Vector3 at)
    {
        ZoneShape shape = zone.Kind.Shape;
        Vector3 reach = new(shape.Reach, 0, shape.Reach);
        (long X, long Z) first = cells.ColumnAt(at - reach), last = cells.ColumnAt(at + reach);
        // Whoever goes from the middle of one cell to the middle of the next would cut through the edge of it otherwise.
        float half = Vector3.Distance(cells.Middle(0, 0), cells.Middle(1, 0)) / 2;
        within.Clear();
        rows.Clear();
        for (long z = Math.Max(first.Z - 1, cells.First.Z); z <= last.Z + 1 && z < cells.End.Z; z++)
        {
            int begun = rows.Count;
            for (long x = Math.Max(first.X - 1, cells.First.X); x <= last.X + 1 && x < cells.End.X; x++)
            {
                Vector3 middle = cells.Middle(x, z);
                if (!shape.Covers(middle - at, zone.Yaw, half)) continue;
                foreach (GridSupport support in cells.Column(x, z))
                    if (support.StandingY >= at.Y - ZoneKind.Under && support.StandingY < at.Y + shape.Height && IsIn(zone, middle with { Y = support.StandingY }, half)) within.Add(support.Cell);
                foreach (GridSupport support in cells.Column(x, z))
                    if (within.Contains(support.Cell)) Widen(cells, begun, new(x, x, z, z, support.StandingY, support.StandingY));
            }
            Deepen(cells, begun);
        }
        for (int i = 0; i < rows.Count; i++)
            cells.Cost(zone.FirstBox + (ulong)i, cells.Middle(rows[i].From, rows[i].First) with { Y = rows[i].Low }, cells.Middle(rows[i].To, rows[i].Last) with { Y = rows[i].High }, zone.Kind.Costs ?? cost);
        zone.Boxes = Math.Max(zone.Boxes, rows.Count);
    }

    /// <summary>Puts a cell to the row that ends beside it, or begins another with it.</summary>
    private void Widen(GridCells cells, int begun, Row cell)
    {
        for (int i = begun; i < rows.Count; i++)
            if (rows[i].To == cell.From - 1 && Whole(cells, rows[i], cell) is Row wider)
            {
                rows[i] = wider;
                return;
            }
        rows.Add(cell);
    }

    /// <summary>Puts each of the rows just made to one as wide before it, so that a zone along the grid is one box.</summary>
    private void Deepen(GridCells cells, int begun)
    {
        for (int i = rows.Count - 1; i >= begun; i--)
            for (int before = 0; before < begun; before++)
                if (rows[before].Last == rows[i].First - 1 && (rows[before].From, rows[before].To) == (rows[i].From, rows[i].To) && Whole(cells, rows[before], rows[i]) is Row deeper)
                {
                    rows[before] = deeper;
                    rows.RemoveAt(i);
                    break;
                }
    }

    /// <summary>The two as one box, or null when it would take in a floor over or under them that isn't in the zone.</summary>
    private Row? Whole(GridCells cells, in Row one, in Row other)
    {
        Row both = new(Math.Min(one.From, other.From), Math.Max(one.To, other.To), Math.Min(one.First, other.First), Math.Max(one.Last, other.Last), MathF.Min(one.Low, other.Low), MathF.Max(one.High, other.High));
        return Holds(one) && Holds(other) ? both : null;

        // What has been looked at for these heights before needn't be again.
        bool Holds(in Row part)
        {
            if (part.Low == both.Low && part.High == both.High) return true;
            for (long z = part.First; z <= part.Last; z++)
                for (long x = part.From; x <= part.To; x++)
                    foreach (GridSupport support in cells.Column(x, z))
                        if (support.StandingY > both.Low - Off && support.StandingY < both.High + Off && !within.Contains(support.Cell)) return false;
            return true;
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
