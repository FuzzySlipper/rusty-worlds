using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Living;

/// <summary>
/// The zones that people go round, as one part of a grid: a metre through one costs as much as so many round it. It counts for everybody who walks by that grid but for those
/// who leave the zone out: whoever hasn't seen it, or isn't hurt by it. Who that is <see cref="Zones.LeavesOut"/> says, and a game gives it to its walkers as <see cref="WalkRules.LeavesOut"/>.
/// <para>What it has worked out for a zone it keeps, for each grid by itself, until the game says that this zone has changed (<see cref="Zones.Changed"/>), or it has moved, or
/// the ground under it is another. So a game with many fires says it of those that have spread, and the others cost next to nothing (<see cref="KeepsFor"/>).</para>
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

    /// <summary>What each grid has of the zones. A grid that is gone takes it along.</summary>
    private readonly ConditionalWeakTable<GridCells, Dictionary<Zone, Lying>> kept = [];
    private readonly List<(Zone Zone, Lying Lying)> laid = [];
    private readonly List<Zone> over = [];
    private long round;

    /// <summary>
    /// For how many layings what has been worked out for a zone is kept at the most, though the game has said nothing of it. A laying is each time that anything has changed, and a few zones
    /// have their turn at each. A fire's heat creeps on between two times that a game says so, and a grid would go on with the edge that it had then. Null, for a game that says it of
    /// every change, keeps it for good.
    /// </summary>
    public int? KeepsFor { get; init => field = value is not < 1 ? value : throw new ArgumentOutOfRangeException(nameof(value)); } = 8;

    // The cells of the zone that is being laid, and the boxes they have been put into so far. Then the ground it lies on, and what the game has said of the spots between its cells.
    private readonly HashSet<PlanarNavCell> within = [];
    private readonly List<Row> rows = [];
    private readonly List<Footing> ground = [];
    private readonly Dictionary<Vector3, bool> asked = [];

    /// <summary>A cell that a zone could be in, and how high feet stand there.</summary>
    private readonly record struct Footing(PlanarNavCell Cell, float Height);

    /// <summary>A zone as it lies on one grid, and all that this was worked out from.</summary>
    private sealed class Lying
    {
        internal ulong Changes { get; set; }
        internal Vector3 At { get; set; }
        internal float Yaw { get; set; }

        /// <summary>The cells under it, and by which count of the grid's they were last looked at.</summary>
        internal Footing[]? Ground { get; set; }
        internal ulong Looked { get; set; }
        internal Row[] Rows { get; set; } = [];

        /// <summary>When it was last there, and when it was last worked out, by the count of layings.</summary>
        internal long Round { get; set; }
        internal long Worked { get; set; }
    }

    /// <summary>Cells side by side, from one column to another, and the heights that feet stand at in them.</summary>
    private record struct Row(long From, long To, long First, long Last, float Low, float High);

    public void AddTo(GridCells cells)
    {
        Dictionary<Zone, Lying> all = kept.GetOrCreateValue(cells);
        round++;
        laid.Clear();
        foreach (Zone zone in zones.All)
        {
            if (!zone.Kind.Shunned || zone.With is not null || which?.Invoke(zone) == false) continue;
            if (!all.TryGetValue(zone, out Lying? lying)) all.Add(zone, lying = new());
            lying.Round = round;
            laid.Add((zone, lying));
            Lie(cells, zone, lying, anew: false);
        }
        if (KeepsFor is int most)
            for (int i = 0; i * most < laid.Count && Longest() is (Zone zone, Lying lying); i++) Lie(cells, zone, lying, anew: true);
        foreach ((Zone zone, Lying lying) in laid)
        {
            for (int i = 0; i < lying.Rows.Length; i++)
            {
                Row row = lying.Rows[i];
                cells.Cost(zone.FirstBox + (ulong)i, cells.Middle(row.From, row.First) with { Y = row.Low }, cells.Middle(row.To, row.Last) with { Y = row.High }, zone.Kind.Costs ?? cost);
            }
            zone.Boxes = Math.Max(zone.Boxes, lying.Rows.Length);
        }
        if (all.Count == laid.Count) return;
        over.Clear();
        foreach ((Zone zone, Lying lying) in all) if (lying.Round != round) over.Add(zone);
        foreach (Zone zone in over) all.Remove(zone);
    }

    /// <summary>The zone that wasn't worked out for longest, or null when all have been this time.</summary>
    private (Zone Zone, Lying Lying)? Longest()
    {
        (Zone Zone, Lying Lying)? longest = null;
        foreach ((Zone Zone, Lying Lying) one in laid) if (one.Lying.Worked < (longest?.Lying.Worked ?? round)) longest = one;
        return longest;
    }

    /// <summary>Works out where a zone lies, unless nothing has changed that it depends on, or all the same.</summary>
    private void Lie(GridCells cells, Zone zone, Lying lying, bool anew)
    {
        Vector3 at = roster.InScene(zone.Place, zone.At);
        bool same = lying.Ground is not null && (lying.Changes, lying.At, lying.Yaw) == (zone.Changes, at, zone.Yaw);
        if (same && !anew && lying.Looked == cells.Ground) return;
        // Whoever goes from the middle of one cell to the middle of the next would cut through the edge of it otherwise.
        float half = Vector3.Distance(cells.Middle(0, 0), cells.Middle(1, 0)) / 2;
        Under(cells, zone, at, half);
        lying.Looked = cells.Ground;
        if (same && !anew && CollectionsMarshal.AsSpan(ground).SequenceEqual(lying.Ground)) return;
        (lying.Changes, lying.At, lying.Yaw, lying.Ground) = (zone.Changes, at, zone.Yaw, [.. ground]);
        Work(cells, zone, at, half);
        lying.Rows = [.. rows];
        lying.Worked = round;
    }

    /// <summary>All the cells of the columns that a zone's shape is over, row by row.</summary>
    private void Under(GridCells cells, Zone zone, Vector3 at, float half)
    {
        ZoneShape shape = zone.Kind.Shape;
        Vector3 reach = new(shape.Reach, 0, shape.Reach);
        (long X, long Z) first = cells.ColumnAt(at - reach), last = cells.ColumnAt(at + reach);
        ground.Clear();
        for (long z = Math.Max(first.Z - 1, cells.First.Z); z <= last.Z + 1 && z < cells.End.Z; z++)
            for (long x = Math.Max(first.X - 1, cells.First.X); x <= last.X + 1 && x < cells.End.X; x++)
                if (shape.Covers(cells.Middle(x, z) - at, zone.Yaw, half))
                    foreach (GridSupport support in cells.Column(x, z)) ground.Add(new(support.Cell, support.StandingY));
    }

    /// <summary>
    /// Cell by cell, and then in boxes that have just these cells, for somebody can only leave out a box. One box about a round zone would close the corners as well, and a game's own
    /// fire may burn at a few spots of its shape only.
    /// </summary>
    private void Work(GridCells cells, Zone zone, Vector3 at, float half)
    {
        within.Clear();
        rows.Clear();
        asked.Clear();
        ReadOnlySpan<Footing> all = CollectionsMarshal.AsSpan(ground);
        for (int next = 0; next < all.Length;)
        {
            int begun = rows.Count;
            long z = all[next].Cell.Z;
            while (next < all.Length && all[next].Cell.Z == z)
            {
                long x = all[next].Cell.X;
                int from = next;
                Vector3 middle = cells.Middle(x, z);
                for (; next < all.Length && (all[next].Cell.X, all[next].Cell.Z) == (x, z); next++)
                    if (all[next].Height is float height && height >= at.Y - ZoneKind.Under && height < at.Y + zone.Kind.Shape.Height && IsIn(zone, middle with { Y = height }, half)) within.Add(all[next].Cell);
                // Each knows all the floors over and under it by now.
                foreach (Footing one in all[from..next])
                    if (within.Contains(one.Cell)) Widen(cells, begun, new(x, x, z, z, one.Height, one.Height));
            }
            Deepen(cells, begun);
        }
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

    /// <summary>
    /// Whether a zone is anywhere in a cell: in its middle, or at its edge, where people come through on their way to the next. The spots on an edge are the next cell's too, so the
    /// game is asked about each of them once, as long as it comes out the same from both.
    /// </summary>
    private bool IsIn(Zone zone, Vector3 middle, float half)
    {
        bool within = false;
        // The middle first: in most cells that is all there is to ask.
        for (int i = 0; i < 9; i++)
        {
            int spot = (i + 4) % 9, aside = spot % 3 - 1, ahead = spot / 3 - 1;
            Vector3 feet = roster.InPlace(zone.Place, middle + new Vector3(aside * half, 0, ahead * half));
            if (!zone.Holds(feet)) continue;
            if (i == 0 ? zones.IsAt(zone, feet) : IsAt(zone, feet)) return true;
            within = true;
        }
        // Its edge just touches the cell between the spots that were asked about.
        return !within;
    }

    /// <summary>
    /// What the game says of a spot, from before if it was asked about this very one. An edge can come out a hair to one side as seen from the next cell, and a game's own fire may end between the two.
    /// </summary>
    private bool IsAt(Zone zone, Vector3 feet)
    {
        if (!asked.TryGetValue(feet, out bool burns)) asked.Add(feet, burns = zones.IsAt(zone, feet));
        return burns;
    }
}
