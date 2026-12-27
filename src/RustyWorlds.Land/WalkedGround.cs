using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace RustyWorlds.Land;

/// <summary>Land that <see cref="WalkedGround"/> can be laid on: <see cref="LandMap"/>, <see cref="LandPieces"/>, or a game's own that changes something in one of them first.</summary>
public interface ILand
{
    HeightSettings Heights { get; }
    WaterSettings Water { get; }
    /// <summary>The land at a point as it would be if no river had cut into it.</summary>
    Ground WithoutRivers(double x, double z);
    /// <summary>The river whose channel, banks or quiet ground a point is in, if any.</summary>
    NearRiver? RiverAt(double x, double z);
    /// <summary>The land at a point with that river cut into it.</summary>
    Ground Cut(Ground land, NearRiver river);
}

/// <summary>What there is on the ground at a point if it is under water.</summary>
public enum WaterKind { None, River, Lake, Sea }

/// <summary>The numbers for ground one walks on, where a game's differ.</summary>
public sealed record WalkedSettings
{
    /// <summary>The bumps that the large map leaves out. They are laid over each other.</summary>
    public IReadOnlyList<ReliefLayer> Layers { get; init; } = [];
    /// <summary>They begin at the sea and are there in full so many metres above it.</summary>
    public double ShoreFade { get; init; } = 5;
    /// <summary>The slope of the ground is measured between points so many metres apart, whatever patch is asked for.</summary>
    public double SlopeOver { get; init; } = 2;
    /// <summary>The same for the slope of the large map's land, which a layer may go by.</summary>
    public double LandSlopeOver { get; init; } = 8;
}

/// <summary>The ground at one point.</summary>
public record struct WalkedSpot
{
    /// <summary>In metres, under water too. Under a bridge it is the river's bed.</summary>
    public double Height { get; init; }
    /// <summary>What the large map has there, with its warmth, damp, rock and river, and with its own height.</summary>
    public Ground Land { get; init; }
    /// <summary>How much the ground rises for each metre east and south.</summary>
    public double SlopeX { get; internal set; }
    public double SlopeZ { get; internal set; }
    /// <summary>Rise over run, uphill.</summary>
    public double Slope => Math.Sqrt(SlopeX * SlopeX + SlopeZ * SlopeZ);

    /// <summary>What water the ground is under, if any, and how high that stands. Without any it is negative infinity.</summary>
    public WaterKind Water { get; init; }
    public double WaterSurface { get; init; }

    /// <summary>The level place whose ground this is, or whose skirt, and how strongly: 1 on the place itself.</summary>
    public LevelPlace? Place { get; init; }
    public double PlaceShare { get; init; }
    /// <summary>The road the same way, 1 for its whole width. It is there on a crossing and in a place too, though the ground isn't shaped by it.</summary>
    public LevelRoad? Road { get; init; }
    public double RoadShare { get; init; }
    /// <summary>The crossing that the road has here, between its two banks.</summary>
    public RoadCrossing? Crossing { get; init; }
}

/// <summary>
/// Points in rows, for a chunk of ground. The first is in the north-west, and each row runs east.
/// </summary>
/// <param name="Step">Metres from one point to the next.</param>
public readonly record struct GroundPatch(double West, double North, double Step, int Columns, int Rows)
{
    public int Count => Columns * Rows;
    public double X(int column) => West + column * Step;
    public double Z(int row) => North + row * Step;
}

/// <summary>
/// The ground as one stands on it, worked out for any point from the large map: its hills and rivers, small bumps on them, level places, and
/// roads with their cuttings and banks. A point and a patch go through the same sums, so what is drawn, what is solid and what somebody asks about
/// never differ.
/// <para>Several threads may ask at once, also while a place or a road is added or taken away. Each question is answered either as it was before
/// or as it is after.</para>
/// </summary>
public sealed class WalkedGround
{
    // Squares of so many metres that say which places and roads come into them.
    private const double Square = 32;
    // Beside water, ground that stands less than this above it isn't shaped in full. So a beach stays one.
    private const double Beach = 0.5;

    private readonly ILand land;
    private readonly WalkedSettings settings;
    private readonly (ReliefLayer Layer, ulong Seed)[] layers;
    private readonly bool readsSlope;
    private readonly double sea, beach;
    private readonly Lock changing = new();
    private volatile Works works;

    /// <param name="seed">What the bumps come from.</param>
    /// <param name="places">Those that are there from the start. Many at once cost less than one after the other.</param>
    public WalkedGround(ILand land, ulong seed, WalkedSettings settings, IEnumerable<LevelPlace>? places = null)
    {
        (this.land, this.settings, sea) = (land, settings, land.Heights.WaterLevel);
        layers = [.. settings.Layers.Select((layer, i) => (layer, seed ^ (layer.Salt ?? unchecked((ulong)(i + 1) * LandNoise.Spread))))];
        readsSlope = settings.Layers.Any(layer => layer.ReadsSlope);
        beach = Math.Clamp(land.Water.BankHeight, 0.01, Beach);
        works = new([.. places ?? []], []);
    }

    /// <summary>In the order in which they were added. Where two lie on each other, the later one holds. Two that only touch each keep their own height up to the edge between them.</summary>
    public IReadOnlyList<LevelPlace> Places => works.Places;
    public IReadOnlyList<LevelRoad> Roads => works.Roads;

    /// <summary>The ground at a point.</summary>
    public WalkedSpot At(double x, double z) => WithSlope(works, x, z);

    /// <summary>The ground at a point, and its slope only if that is asked for. Without, it costs a tenth, and both parts of the slope are <see cref="double.NaN"/>.</summary>
    public WalkedSpot At(double x, double z, bool slope)
    {
        if (slope) return At(x, z);
        Reader reader = default;
        return Look(works, ref reader, x, z) with { SlopeX = double.NaN, SlopeZ = double.NaN };
    }

    /// <summary>The ground at a point as it would be without any place or road. A place's height is worked out from this, since it mustn't go by its own.</summary>
    public WalkedSpot Natural(double x, double z) => WithSlope(Works.None, x, z);

    /// <summary>Only how high the ground is, which costs a tenth of <see cref="At(double, double)"/>.</summary>
    public double HeightAt(double x, double z)
    {
        Reader reader = default;
        return Look(works, ref reader, x, z).Height;
    }

    /// <inheritdoc cref="Natural"/>
    public double NaturalHeight(double x, double z)
    {
        Reader reader = default;
        return Look(Works.None, ref reader, x, z).Height;
    }

    /// <summary>How high the natural ground is on average on a place, whatever height it has now.</summary>
    public double NaturalHeight(LevelPlace place)
    {
        const int Across = 16;
        LandRectangle all = (place with { Skirt = 0 }).Reach(0);
        LevelPlace.Shape shape = new(place);
        double sum = 0;
        int count = 0;
        for (int j = 0; j < Across; j++)
            for (int i = 0; i < Across; i++)
            {
                double x = all.West + (all.East - all.West) * (i + 0.5) / Across, z = all.North + (all.South - all.North) * (j + 0.5) / Across;
                if (shape.Outside(x, z) > 0) continue;
                sum += NaturalHeight(x, z);
                count++;
            }
        return count > 0 ? sum / count : NaturalHeight(place.X, place.Z);
    }

    /// <summary>Every point of a patch, row by row. Each is the same as from <see cref="At(double, double)"/>.</summary>
    public void Fill(in GroundPatch patch, Span<WalkedSpot> spots) => Fill(patch, spots, slopes: true);

    /// <summary>Every point of a patch, and the slopes only if they are asked for. In a patch whose points are metres apart they take most of the time. Without, both parts of each are <see cref="double.NaN"/>.</summary>
    public void Fill(in GroundPatch patch, Span<WalkedSpot> spots, bool slopes)
    {
        Room(patch, spots.Length);
        Works now = works;
        Reader reader = Reader.ForPatch(readsSlope);
        for (int j = 0, at = 0; j < patch.Rows; j++)
            for (int i = 0; i < patch.Columns; i++, at++) spots[at] = Look(now, ref reader, patch.X(i), patch.Z(j));
        if (slopes) Slopes(now, ref reader, patch, spots);
        else
            foreach (ref WalkedSpot spot in spots[..patch.Count]) (spot.SlopeX, spot.SlopeZ) = (double.NaN, double.NaN);
        reader.Return();
    }

    /// <summary>Only the heights of a patch, for ground that has to be solid and nothing else.</summary>
    public void Fill(in GroundPatch patch, Span<double> heights)
    {
        Room(patch, heights.Length);
        Works now = works;
        Reader reader = Reader.ForPatch(readsSlope);
        for (int j = 0, at = 0; j < patch.Rows; j++)
            for (int i = 0; i < patch.Columns; i++, at++) heights[at] = Look(now, ref reader, patch.X(i), patch.Z(j)).Height;
        reader.Return();
    }

    private static void Room(in GroundPatch patch, int room)
    {
        if (patch.Columns < 1 || patch.Rows < 1 || !(patch.Step > 0)) throw new ArgumentException($"{patch} has no points.", nameof(patch));
        if (room < patch.Count) throw new ArgumentException($"There is room for {room} points, and the patch has {patch.Count}.");
    }

    /// <summary>
    /// Works out how high a road runs over the ground as it is now: no steeper than its rules say, meeting each place and each road it comes to at
    /// their height, and otherwise as close to the land as it can. It changes nothing: that is what <see cref="Add(LevelRoad)"/> is for.
    /// </summary>
    /// <param name="line">In metres, from one end to the other, as <see cref="TrailPaths.Along"/> and <see cref="LevelPlace.Join"/> give it.</param>
    public LevelRoad Plan(string name, IReadOnlyList<(double X, double Z)> line, RoadRules rules)
    {
        Works now = works;
        Reader reader = Reader.ForPatch(readsSlope);
        LevelRoad road = RoadPlan.Make(name, line, rules, (x, z) =>
        {
            Standing here = Stand(ref reader, x, z);
            Near? near = reader.Near(now, x, z);
            // It is level as wide as the road before it leaves a place, so that its corners don't stand out.
            if (near is not null)
            {
                if (Holding(near, x, z, out LevelPlace? place)) return RoadPlan.OnLine.Known(place.Height, onPlace: true);
                if (!here.Bed)
                {
                    double nearest = rules.HalfWidth;
                    foreach (ref readonly LevelPlace.Shape shape in near.Places.AsSpan())
                        if (shape.Outside(x, z) is double outside && outside <= nearest) (nearest, place) = (outside, shape.Place);
                    if (place is not null) return RoadPlan.OnLine.Known(place.Height, onPlace: false);
                    OnRoads(near, x, z, out RoadHere other);
                    if (other.Lies >= 1) return RoadPlan.OnLine.Known(other.Height, onPlace: false);
                }
            }
            (double surface, WaterKind kind) = Covering(here.Land, here.Height);
            return new(here.Height, Math.Max(here.Level, here.Beside), surface, kind, here.Bed, here.Dry >= 1, null, false);
        });
        reader.Return();
        return road;
    }

    /// <summary>Puts a place on the ground. What it returns is the land that isn't as it was, slopes included.</summary>
    public LandRectangle Add(LevelPlace place) => Change(now => new([.. now.Places, place], now.Roads), place.Reach(SlopeReach));

    /// <summary>Levels the ground for a road. What it returns is the land that isn't as it was, slopes included.</summary>
    public LandRectangle Add(LevelRoad road) => Change(now => new(now.Places, [.. now.Roads, road]), road.Reach(SlopeReach));

    /// <summary>Takes a place away again. The roads that were planned to it stay as they are.</summary>
    /// <returns>The land that isn't as it was, or null if the place wasn't there.</returns>
    public LandRectangle? Remove(LevelPlace place)
    {
        lock (changing)
        {
            int at = Array.IndexOf(works.Places, place);
            return at < 0 ? null : Change(now => new([.. now.Places[..at], .. now.Places[(at + 1)..]], now.Roads), place.Reach(SlopeReach));
        }
    }

    /// <inheritdoc cref="Remove(LevelPlace)"/>
    public LandRectangle? Remove(LevelRoad road)
    {
        lock (changing)
        {
            int at = Array.IndexOf(works.Roads, road);
            return at < 0 ? null : Change(now => new(now.Places, [.. now.Roads[..at], .. now.Roads[(at + 1)..]]), road.Reach(SlopeReach));
        }
    }

    private double SlopeReach => 2 * settings.SlopeOver;

    private LandRectangle Change(Func<Works, Works> to, LandRectangle where)
    {
        lock (changing) works = to(works);
        return where;
    }

    /// <summary>The ground at a point before any place or road, and the water about it.</summary>
    /// <param name="Level">The surface of the water whose bed or shore this is. In a river's bed it is that of a full one, however little runs in it.</param>
    /// <param name="Dry">How far a road or a skirt may shape the ground there: not at all under water, and in full on dry land.</param>
    /// <param name="Beside">The surface of a river that runs beside it, or negative infinity.</param>
    /// <param name="Holds">How much the ground may not be dug below that.</param>
    /// <param name="Bed">Whether it is under water, or in a river's channel, which may be dry.</param>
    private readonly record struct Standing(Ground Land, double Height, double Level, double Dry, double Beside, double Holds, bool Bed);

    private Standing Stand(ref Reader reader, double x, double z)
    {
        (Ground bare, NearRiver? river) = reader.LandAt(land, x, z);
        Ground at = bare;
        double relief = settings.Layers.Count == 0 ? 0 : LandNoise.Ease(sea, sea + settings.ShoreFade, bare.Elevation);
        double level = Math.Max(sea, bare.LakeSurface), beside = double.NegativeInfinity, holds = 0;
        if (river is NearRiver near)
        {
            at = land.Cut(bare, near);
            double quiet = near.InChannel ? 0 : LandNoise.Ease(near.HalfWidth + near.Bank, land.Water.Quiet(near.HalfWidth), near.Distance);
            relief *= quiet;
            // A dry bed is a river's bed too.
            if (near.InChannel) level = Math.Max(level, near.Surface);
            if (!near.InChannel) (beside, holds) = (near.WaterSurface, 1 - quiet);
        }
        double height = at.Elevation;
        if (relief > 0)
        {
            (double slopeX, double slopeZ) = readsSlope ? reader.LandSlope(land, settings.LandSlopeOver, x, z) : (0, 0);
            LayerPoint point = new(x, z, bare, slopeX, slopeZ);
            double bumps = 0;
            foreach ((ReliefLayer layer, ulong seed) in layers) bumps += layer.At(seed, point);
            height = Math.Max(height + relief * bumps, land.Heights.Lowest);
        }
        return new(at, height, level, LandNoise.Ease(0, beach, height - level), beside, holds, river is { InChannel: true } || Covering(at, height).Kind != WaterKind.None);
    }

    /// <summary>The ground at a point, all but its slope.</summary>
    private WalkedSpot Look(Works now, ref Reader reader, double x, double z)
    {
        Standing natural = Stand(ref reader, x, z);
        double height = natural.Height, placeShare = 0;
        LevelPlace? place = null;
        RoadHere road = default;
        if (reader.Near(now, x, z) is Near near)
        {
            bool on = Holding(near, x, z, out place);
            double sum = 0, weights = 0, rest = 1;
            if (on) placeShare = 1;
            else
                foreach (ref readonly LevelPlace.Shape shape in near.Places.AsSpan())
                {
                    double outside = shape.Outside(x, z), skirt = shape.Place.Skirt;
                    if (outside >= skirt) continue;
                    double share = 1 - LandNoise.Ease(0, skirt, outside);
                    if (share > placeShare) (place, placeShare) = (shape.Place, share);
                    // The nearer a place, the more its height counts beside others', and at its edge no other does.
                    share *= natural.Dry;
                    double weight = share / Math.Max(1 - share, 1e-12);
                    (sum, weights, rest) = (sum + weight * shape.Place.Height, weights + weight, rest * (1 - share));
                }
            if (on) height = place!.Height;
            else if (weights > 0) height += (sum / weights - height) * (1 - rest);

            OnRoads(near, x, z, out road);
            if (!on)
            {
                if (road.Lies > 0) height += (road.Height - height) * road.Lies * natural.Dry;
                // Whatever is dug beside a river stays above its water.
                double dam = Math.Min(natural.Height, natural.Beside);
                if (height < dam) height += (dam - height) * natural.Holds;
            }
        }

        (double surface, WaterKind kind) = Covering(natural.Land, height);
        return new()
        {
            Height = height, Land = natural.Land, Water = kind, WaterSurface = surface,
            Place = place, PlaceShare = placeShare, Road = road.Road, RoadShare = road.Share, Crossing = road.Crossing,
        };
    }

    /// <summary>The water that covers the ground at such a height, which is the highest there is, or negative infinity and none.</summary>
    private (double Surface, WaterKind Kind) Covering(in Ground land, double height)
    {
        (double level, WaterKind kind) = (sea, WaterKind.Sea);
        if (land.LakeSurface > level) (level, kind) = (land.LakeSurface, WaterKind.Lake);
        if (land.RiverSurface > level) (level, kind) = (land.RiverSurface, WaterKind.River);
        return level > height ? (level, kind) : (double.NegativeInfinity, WaterKind.None);
    }

    /// <summary>
    /// The place that a point is on. Of two that lie on each other it is the one added later. Where two only touch, their edge belongs to the higher
    /// one, so that it doesn't depend on which was added first.
    /// </summary>
    private static bool Holding(Near near, double x, double z, [NotNullWhen(true)] out LevelPlace? place)
    {
        // Two places turned the same way that touch are apart, or into each other, by the last digits.
        const double edge = 1e-6;
        (LevelPlace? inside, LevelPlace? touched) = (null, null);
        foreach (ref readonly LevelPlace.Shape shape in near.Places.AsSpan())
        {
            double outside = shape.Outside(x, z);
            if (outside > edge) continue;
            if (outside < -edge) inside = shape.Place;
            else if (touched is null || (shape.Place.Height, shape.Place.X, shape.Place.Z).CompareTo((touched.Height, touched.X, touched.Z)) > 0) touched = shape.Place;
        }
        place = inside ?? touched;
        return place is not null;
    }

    /// <summary>The roads at a point.</summary>
    private struct RoadHere
    {
        internal LevelRoad? Road;
        internal RoadCrossing? Crossing;
        /// <summary>How much the point belongs to a road, and how much the ground there is shaped by one, which it isn't at a crossing.</summary>
        internal double Share, Lies;
        internal double Height;
    }

    private static void OnRoads(Near near, double x, double z, out RoadHere here)
    {
        here = default;
        double sum = 0, weights = 0, nearest = double.PositiveInfinity;
        foreach (ref readonly Leg leg in near.Legs.AsSpan())
        {
            double along = Math.Clamp((x - leg.X) * leg.OverX + (z - leg.Z) * leg.OverZ, 0, 1);
            double offX = x - leg.X - leg.AcrossX * along, offZ = z - leg.Z - leg.AcrossZ * along, squared = offX * offX + offZ * offZ;
            if (squared >= leg.Reach * leg.Reach) continue;
            double distance = Math.Sqrt(squared), share = distance <= leg.HalfWidth ? 1 : 1 - LandNoise.Ease(leg.HalfWidth, leg.Reach, distance);
            if (share > here.Share || (share == here.Share && distance < nearest))
            {
                nearest = distance;
                (here.Road, here.Crossing, here.Share) = (leg.Road, leg.Crossing, share);
            }
            if (leg.Crossing is not null) continue;
            here.Lies = Math.Max(here.Lies, share);
            // All legs near count, the nearest by far the most. So the ground has no step where a bend or another road brings the next leg nearer.
            double close = 1 - distance / leg.Reach, weight = close * close / (squared + 0.01);
            weight *= weight;
            (sum, weights) = (sum + weight * (leg.Height + leg.Climb * along), weights + weight);
        }
        if (weights > 0) here.Height = sum / weights;
    }

    private WalkedSpot WithSlope(Works now, double x, double z)
    {
        Reader reader = default;
        WalkedSpot spot = Look(now, ref reader, x, z);
        double over = settings.SlopeOver;
        (long fromX, long fromZ) = (SlopeGrid.First(x, over), SlopeGrid.First(z, over));
        Span<double> heights = stackalloc double[9];
        for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++) heights[j * 3 + i] = Look(now, ref reader, (fromX + i) * over, (fromZ + j) * over).Height;
        (double slopeX, double slopeZ) = SlopeGrid.At(heights, 3, over, x, z);
        return spot with { SlopeX = slopeX, SlopeZ = slopeZ };
    }

    /// <summary>
    /// The slope of each point of a patch. It goes by points at whole multiples of a distance, which are the same for every patch, and a fine one has few of them.
    /// </summary>
    private void Slopes(Works now, ref Reader reader, in GroundPatch patch, Span<WalkedSpot> spots)
    {
        double over = settings.SlopeOver;
        (long fromX, long fromZ) = (SlopeGrid.First(patch.West, over), SlopeGrid.First(patch.North, over));
        long columns = SlopeGrid.First(patch.X(patch.Columns - 1), over) + 3 - fromX, rows = SlopeGrid.First(patch.Z(patch.Rows - 1), over) + 3 - fromZ;
        if (columns * rows > 9L * patch.Count)
        {
            // The points of a coarse patch lie so far apart that each has its own.
            Span<double> own = stackalloc double[9];
            for (int j = 0, at = 0; j < patch.Rows; j++)
                for (int i = 0; i < patch.Columns; i++, at++)
                {
                    (double x, double z) = (patch.X(i), patch.Z(j));
                    (long nearX, long nearZ) = (SlopeGrid.First(x, over), SlopeGrid.First(z, over));
                    for (int b = 0; b < 3; b++)
                        for (int a = 0; a < 3; a++) own[b * 3 + a] = Look(now, ref reader, (nearX + a) * over, (nearZ + b) * over).Height;
                    (double slopeX, double slopeZ) = SlopeGrid.At(own, 3, over, x, z);
                    (spots[at].SlopeX, spots[at].SlopeZ) = (slopeX, slopeZ);
                }
            return;
        }

        int width = (int)columns, count = width * (int)rows;
        double[] rented = ArrayPool<double>.Shared.Rent(count);
        for (int b = 0; b < rows; b++)
            for (int a = 0; a < width; a++)
            {
                (double x, double z) = ((fromX + a) * over, (fromZ + b) * over);
                // Many of a coarser patch's own points are at such places, and those are known.
                (double i, double j) = (Math.Round((x - patch.West) / patch.Step), Math.Round((z - patch.North) / patch.Step));
                rented[b * width + a] = i >= 0 && j >= 0 && i < patch.Columns && j < patch.Rows && patch.X((int)i) == x && patch.Z((int)j) == z
                    ? spots[(int)j * patch.Columns + (int)i].Height : Look(now, ref reader, x, z).Height;
            }
        for (int j = 0, at = 0; j < patch.Rows; j++)
        {
            double z = patch.Z(j);
            int row = (int)(SlopeGrid.First(z, over) - fromZ) * width;
            for (int i = 0; i < patch.Columns; i++, at++)
            {
                double x = patch.X(i);
                (double slopeX, double slopeZ) = SlopeGrid.At(rented.AsSpan(row + (int)(SlopeGrid.First(x, over) - fromX)), width, over, x, z);
                (spots[at].SlopeX, spots[at].SlopeZ) = (slopeX, slopeZ);
            }
        }
        ArrayPool<double>.Shared.Return(rented);
    }

    /// <summary>
    /// A slope from nine heights about a point that lie on a grid of their own: that of the smooth surface through their middle, a quadratic B-spline. It
    /// has no steps, and is the same for whoever asks about the point.
    /// </summary>
    private static class SlopeGrid
    {
        /// <summary>The first of the three points of the grid that count for a place, along x or z.</summary>
        internal static long First(double at, double over) => (long)Math.Floor(at / over + 0.5) - 1;

        internal static (double X, double Z) At(ReadOnlySpan<double> heights, int width, double over, double x, double z)
        {
            double atX = x / over, atZ = z / over, tx = atX - Math.Floor(atX + 0.5), tz = atZ - Math.Floor(atZ + 0.5);
            ReadOnlySpan<double> wx = [0.5 * (0.5 - tx) * (0.5 - tx), 0.75 - tx * tx, 0.5 * (0.5 + tx) * (0.5 + tx)], wz = [0.5 * (0.5 - tz) * (0.5 - tz), 0.75 - tz * tz, 0.5 * (0.5 + tz) * (0.5 + tz)];
            ReadOnlySpan<double> dx = [tx - 0.5, -2 * tx, tx + 0.5], dz = [tz - 0.5, -2 * tz, tz + 0.5];
            double slopeX = 0, slopeZ = 0;
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    double height = heights[j * width + i];
                    slopeX += height * dx[i] * wz[j];
                    slopeZ += height * wx[i] * dz[j];
                }
            return (slopeX / over, slopeZ / over);
        }
    }

    /// <summary>What was found for the last point and often holds for the next. It only saves time: every answer is the same without.</summary>
    private struct Reader
    {
        private int squareX, squareZ;
        private Works? of;
        private Near? near;
        // Only for many points. For one it takes longer to keep anything.
        private Keeps? keeps;

        internal static Reader ForPatch(bool readsSlope)
        {
            Reader reader = default;
            (reader.keeps, spare) = (spare ?? new(), null);
            if (readsSlope) Array.Fill(reader.keeps.Heights, (long.MinValue, 0, 0));
            return reader;
        }

        internal readonly void Return()
        {
            // A piece of land that is kept here couldn't be let go.
            keeps!.Pieces = default;
            keeps.Map = default;
            spare = keeps;
        }

        // Each thread has one put by, so that a patch needs no new memory.
        [ThreadStatic] private static Keeps? spare;

        private sealed class Keeps
        {
            internal LandMap.Near Map;
            internal LandPieces.Near Pieces;
            internal readonly (long X, long Z, double Height)[] Heights = new (long, long, double)[64];
        }

        internal readonly (Ground Bare, NearRiver? River) LandAt(ILand land, double x, double z)
        {
            if (keeps is not null && land is LandMap all) return (keeps.Map.WithoutRivers(all, x, z), keeps.Map.RiverAt(all, x, z));
            if (keeps is not null && land is LandPieces some) return (keeps.Pieces.WithoutRivers(some, x, z), keeps.Pieces.RiverAt(some, x, z));
            return (land.WithoutRivers(x, z), land.RiverAt(x, z));
        }

        internal Near? Near(Works now, double x, double z)
        {
            if (now.Squares.Count == 0) return null;
            (int sx, int sz) = (SquareOf(x), SquareOf(z));
            if (of == now && sx == squareX && sz == squareZ) return near;
            (of, squareX, squareZ) = (now, sx, sz);
            return near = now.Squares.GetValueOrDefault((sx, sz));
        }

        internal readonly (double X, double Z) LandSlope(ILand land, double over, double x, double z)
        {
            (long fromX, long fromZ) = (SlopeGrid.First(x, over), SlopeGrid.First(z, over));
            Span<double> nine = stackalloc double[9];
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    (long atX, long atZ) = (fromX + i, fromZ + j);
                    if (keeps is null) { nine[j * 3 + i] = land.WithoutRivers(atX * over, atZ * over).Elevation; continue; }
                    ref (long X, long Z, double Height) kept = ref keeps.Heights[(atX & 7) + (atZ & 7) * 8];
                    if (kept.X != atX || kept.Z != atZ) kept = (atX, atZ, land.WithoutRivers(atX * over, atZ * over).Elevation);
                    nine[j * 3 + i] = kept.Height;
                }
            return SlopeGrid.At(nine, 3, over, x, z);
        }
    }

    /// <summary>A straight piece of a road.</summary>
    private readonly record struct Leg(double X, double Z, double AcrossX, double AcrossZ, double OverX, double OverZ, double Height, double Climb, double HalfWidth, double Reach,
        LevelRoad Road, RoadCrossing? Crossing);

    /// <summary>What comes into one square.</summary>
    private sealed record Near(LevelPlace.Shape[] Places, Leg[] Legs);

    /// <summary>All places and roads at one time. It is never changed, but another one put in its place.</summary>
    private sealed class Works
    {
        internal static readonly Works None = new([], []);

        internal Works(LevelPlace[] places, LevelRoad[] roads)
        {
            (Places, Roads) = (places, roads);
            Dictionary<(int, int), (List<LevelPlace.Shape> Places, List<Leg> Legs)> squares = [];
            foreach (LevelPlace place in places)
            {
                LevelPlace.Shape shape = new(place);
                LandRectangle all = place.Reach(0);
                foreach (var square in Over(all.West, all.North, all.East, all.South)) square.Places.Add(shape);
            }
            foreach (LevelRoad road in roads)
            {
                double reach = road.Rules.HalfWidth + road.Rules.Skirt;
                for (int i = 0, crossing = 0; i + 1 < road.Line.Count; i++)
                {
                    (RoadPoint a, RoadPoint b) = (road.Line[i], road.Line[i + 1]);
                    while (crossing < road.Crossings.Count && road.Crossings[crossing].To.Along <= a.Along) crossing++;
                    double dx = b.X - a.X, dz = b.Z - a.Z, squared = dx * dx + dz * dz;
                    if (squared <= 0) continue;
                    Leg leg = new(a.X, a.Z, dx, dz, dx / squared, dz / squared, a.Height, b.Height - a.Height, road.Rules.HalfWidth, reach, road,
                        crossing < road.Crossings.Count && road.Crossings[crossing].From.Along <= a.Along ? road.Crossings[crossing] : null);
                    foreach (var square in Over(Math.Min(a.X, b.X) - reach, Math.Min(a.Z, b.Z) - reach, Math.Max(a.X, b.X) + reach, Math.Max(a.Z, b.Z) + reach)) square.Legs.Add(leg);
                }
            }
            Squares = squares.ToDictionary(square => square.Key, square => new Near([.. square.Value.Places], [.. square.Value.Legs]));

            IEnumerable<(List<LevelPlace.Shape> Places, List<Leg> Legs)> Over(double west, double north, double east, double south)
            {
                for (int z = SquareOf(north); z <= SquareOf(south); z++)
                    for (int x = SquareOf(west); x <= SquareOf(east); x++)
                        yield return squares.TryGetValue((x, z), out var square) ? square : squares[(x, z)] = ([], []);
            }
        }

        internal LevelPlace[] Places { get; }
        internal LevelRoad[] Roads { get; }
        internal Dictionary<(int, int), Near> Squares { get; }
    }

    private static int SquareOf(double metres) => (int)Math.Floor(metres / Square);
}
