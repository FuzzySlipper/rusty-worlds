using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace RustyWorlds.Land;

/// <summary>One piece of a large map's land, fine enough to walk on.</summary>
/// <param name="X">With <paramref name="Z"/>, which piece it is. The one at 0, 0 has the map's middle in its own.</param>
/// <param name="MiddleX">With <paramref name="MiddleZ"/>, its middle on the map, in metres.</param>
/// <param name="Land">Its land about that middle, without lakes and rivers.</param>
/// <param name="Rivers">The rivers that come near it, in metres on the map and with the network's numbers.</param>
public sealed record LandPiece(int X, int Z, double MiddleX, double MiddleZ, LandMap Land, Rivers Rivers);

/// <summary>
/// The land of a large map as one walks on it, made piece by piece where somebody asks. Each piece is made by itself, with hills and
/// valleys that lead down to the rivers of the <see cref="RiverNetwork"/>. Neighbours blend into each other, and a piece made again is the
/// same, so nobody can tell where one ends or which was there first. Several threads may ask at once.
/// </summary>
public sealed class LandPieces : ILand
{
    // How far beyond a piece a river may run whose banks still reach into it.
    private const double BanksReach = 128;

    private readonly RiverNetwork network;
    private readonly LandMap map;
    private readonly FineLandSettings settings;
    private readonly Func<double, double, NearRiver?, bool>? gorge;
    private readonly Func<double, double, bool>? stays;
    private readonly Action<LandPiece, TimeSpan>? made;
    private int keep;
    // Whoever reads or changes these holds the lock. Nobody holds it while a piece is made.
    private readonly Lock asking = new();
    private readonly Dictionary<(int X, int Z), Place> places = [];
    // The same pieces, the one asked for last first.
    private readonly List<(int X, int Z)> recent = [];

    /// <summary>A piece that is kept, or will be when somebody has made it.</summary>
    private sealed class Place(Func<LandPiece> make)
    {
        public Lazy<LandPiece> Piece { get; } = new(make);
        /// <summary>Makes it ahead, if anybody wanted that.</summary>
        public Task? Ahead { get; set; }
    }

    /// <param name="keep">
    /// How many pieces are kept, the ones asked for last. With the settings as they are, one takes about 20 MB, and a walker at a corner needs four.
    /// </param>
    /// <param name="gorge">
    /// Whether a river runs between walls at a place and opens no valley. It gets x, z and the river whose banks reach there, or null where
    /// only the middle of a brook is near.
    /// </param>
    /// <param name="stays">Whether the land at x, z keeps its height even where a valley's side would lower it.</param>
    /// <param name="made">Is told of each piece that was made and how long that took, by the thread that made it.</param>
    public LandPieces(RiverNetwork network, int keep = 16, Func<double, double, NearRiver?, bool>? gorge = null, Func<double, double, bool>? stays = null,
        Action<LandPiece, TimeSpan>? made = null)
    {
        (this.network, map, settings) = (network, network.Map, network.Settings);
        (Keep, this.gorge, this.stays, this.made) = (keep, gorge, stays, made);
    }

    /// <summary>How many pieces are kept. A tool that walks the whole map can keep more than a game does.</summary>
    public int Keep
    {
        get { lock (asking) return keep; }
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            lock (asking)
            {
                keep = value;
                LetGo();
            }
        }
    }

    public HeightSettings Heights => map.Heights;
    public WaterSettings Water => map.Water;

    /// <inheritdoc cref="LandMap.Cut"/>
    public Ground Cut(Ground land, NearRiver river) => map.Cut(land, river);

    /// <summary>The land at a point. If its piece isn't there yet, it is made first, which takes a moment: see <see cref="Prepare"/>.</summary>
    public Ground At(double x, double z)
    {
        Ground land = WithoutRivers(x, z);
        return RiverAt(x, z) is NearRiver river ? map.Cut(land, river) : land;
    }

    /// <summary>
    /// The river whose channel, banks or quiet ground a point is in, if any. Near a lake or the sea its water has come down to theirs
    /// (<see cref="WaterSettings.LevelsOut"/>).
    /// </summary>
    public NearRiver? RiverAt(double x, double z)
    {
        (int px, int pz) = Owner(x, z);
        return Piece(px, pz).Rivers.Nearest(x, z) is not NearRiver river ? null
            : map.Water.LevelsOut > 0 ? map.Levelled(river, Blended(river.MiddleX, river.MiddleZ, x, z)) : river;
    }

    /// <summary>The land at a point as it would be if no river had cut its channel. Its valley is there.</summary>
    public Ground WithoutRivers(double x, double z) => Blended(x, z, x, z);

    // The land at a point, from the pieces that have a share in another one near it. So a river's middle asks for no piece that its bank doesn't.
    private Ground Blended(double x, double z, double nearX, double nearZ)
    {
        Span<(int, int, double)> parts = stackalloc (int, int, double)[4];
        double height = 0, temperature = 0, moisture = 0, rock = 0, uneven = 0;
        foreach ((int px, int pz, double w) in parts[..Parts(nearX, nearZ, parts)])
        {
            LandPiece piece = Piece(px, pz);
            Ground land = piece.Land.Smooth(x - piece.MiddleX, z - piece.MiddleZ);
            height += w * land.Elevation;
            temperature += w * land.Temperature;
            moisture += w * land.Moisture;
            rock += w * land.Rock;
            uneven += w * land.Uneven;
        }
        return new(height, temperature, moisture, rock, uneven, LakeSurface: map.LakeAt(x, z)?.Level ?? double.NegativeInfinity);
    }

    /// <summary>
    /// Asks about many points close together. It keeps the pieces they are in, so that it has to wait for other threads only when it comes to another
    /// piece, and answers the same to the last digit. It is for one thread, and for no longer than a patch takes.
    /// </summary>
    internal struct Near
    {
        // A point has land of four pieces at most.
        private const int Most = 4;
        private Pieces pieces;
        private int next;

        internal Ground WithoutRivers(LandPieces land, double x, double z) => Blended(land, x, z, x, z, middle: false);

        internal NearRiver? RiverAt(LandPieces land, double x, double z)
        {
            (int px, int pz) = land.Owner(x, z);
            ref Kept kept = ref Of(land, px, pz);
            return kept.Piece!.Rivers.Nearest(x, z, ref kept.Square) is not NearRiver river ? null
                : land.map.Water.LevelsOut > 0 ? land.map.Levelled(river, Blended(land, river.MiddleX, river.MiddleZ, x, z, middle: true)) : river;
        }

        private Ground Blended(LandPieces land, double x, double z, double nearX, double nearZ, bool middle)
        {
            Span<(int, int, double)> parts = stackalloc (int, int, double)[Most];
            double height = 0, temperature = 0, moisture = 0, rock = 0, uneven = 0;
            foreach ((int px, int pz, double w) in parts[..land.Parts(nearX, nearZ, parts)])
            {
                ref Kept kept = ref Of(land, px, pz);
                Ground at = kept.Piece!.Land.Smooth(x - kept.Piece.MiddleX, z - kept.Piece.MiddleZ, ref middle ? ref kept.Middle : ref kept.Here);
                height += w * at.Elevation;
                temperature += w * at.Temperature;
                moisture += w * at.Moisture;
                rock += w * at.Rock;
                uneven += w * at.Uneven;
            }
            return new(height, temperature, moisture, rock, uneven, LakeSurface: land.map.LakeAt(x, z)?.Level ?? double.NegativeInfinity);
        }

        [UnscopedRef]
        private ref Kept Of(LandPieces land, int x, int z)
        {
            for (int i = 0; i < Most; i++)
                if (pieces[i].Piece is LandPiece piece && piece.X == x && piece.Z == z) return ref pieces[i];
            ref Kept kept = ref pieces[next];
            next = (next + 1) % Most;
            kept = new() { Piece = land.Piece(x, z) };
            return ref kept;
        }

        private struct Kept
        {
            internal LandPiece? Piece;
            internal LandMap.Cell Here, Middle;
            internal Rivers.Square Square;
        }

        [InlineArray(Most)] private struct Pieces { private Kept first; }
    }

    /// <summary>A game's own field, with one value for each node of a piece's grid, at a point: as smooth as the land itself.</summary>
    public double Between(Func<LandPiece, double[]> field, double x, double z)
    {
        Span<(int, int, double)> parts = stackalloc (int, int, double)[4];
        double sum = 0;
        foreach ((int px, int pz, double w) in parts[..Parts(x, z, parts)])
        {
            LandPiece piece = Piece(px, pz);
            sum += w * piece.Land.Between(field(piece), x - piece.MiddleX, z - piece.MiddleZ);
        }
        return sum;
    }

    /// <summary>The piece that a point belongs to.</summary>
    public (int X, int Z) Owner(double x, double z)
    {
        if (!double.IsFinite(x) || !double.IsFinite(z)) throw new ArgumentOutOfRangeException(nameof(x), $"{x}, {z} is no place.");
        return ((int)Math.Floor(x / settings.PieceSize + 0.5), (int)Math.Floor(z / settings.PieceSize + 0.5));
    }

    /// <summary>All pieces that have a share in a rectangle.</summary>
    public IEnumerable<(int X, int Z)> Covering(double west, double north, double east, double south)
    {
        (int X, int Z) first = Owner(west - settings.PieceBlend, north - settings.PieceBlend), last = Owner(east + settings.PieceBlend, south + settings.PieceBlend);
        for (int z = first.Z; z <= last.Z; z++)
            for (int x = first.X; x <= last.X; x++) yield return (x, z);
    }

    /// <summary>Whether a rectangle can be asked about without waiting.</summary>
    public bool Ready(double west, double north, double east, double south) => Covering(west, north, east, south).All(piece => IsMade(piece.X, piece.Z));

    public bool IsMade(int x, int z)
    {
        lock (asking) return places.TryGetValue((x, z), out Place? place) && place.Piece.IsValueCreated;
    }

    /// <summary>
    /// Makes the pieces for a rectangle on other threads, for example where a walker will be in a minute. It costs next to nothing if they
    /// are there or on their way. Of a rectangle with more pieces than are kept, only so many are made.
    /// </summary>
    /// <returns>Ends when all are there. Asking for many others meanwhile can push some of them out again.</returns>
    public Task Prepare(double west, double north, double east, double south)
    {
        List<Task> ahead = [];
        lock (asking)
        {
            (int X, int Z)[] wanted = [.. Covering(west, north, east, south)];
            // All are asked for before any other goes, so that none of them has to go for another of them.
            foreach ((int X, int Z) piece in wanted) Ask(piece);
            LetGo();
            foreach ((int X, int Z) piece in wanted)
                if (places.TryGetValue(piece, out Place? place) && !place.Piece.IsValueCreated) ahead.Add(place.Ahead ??= Task.Run(() => MakeIfKept(piece, place)));
        }
        return Task.WhenAll(ahead);
    }

    /// <summary>One piece, made by this thread if it isn't there and nobody is making it.</summary>
    public LandPiece Piece(int x, int z)
    {
        Place place;
        lock (asking)
        {
            place = Ask((x, z));
            LetGo();
        }
        return place.Piece.Value;
    }

    /// <summary>Puts a piece first among those that are kept.</summary>
    private Place Ask((int X, int Z) piece)
    {
        if (!places.TryGetValue(piece, out Place? place)) place = Add(piece);
        int at = recent.IndexOf(piece);
        if (at > 0) recent.RemoveAt(at);
        if (at != 0) recent.Insert(0, piece);
        return place;
    }

    // Apart from Ask, which every question goes through: what this one makes costs memory.
    private Place Add((int X, int Z) piece) => places[piece] = new(() => Make(piece.X, piece.Z));

    /// <summary>Lets go of the pieces beyond as many as are kept, the ones that nobody has asked for longest.</summary>
    private void LetGo()
    {
        for (int last = recent.Count - 1; last >= keep; last--)
        {
            places.Remove(recent[last]);
            recent.RemoveAt(last);
        }
    }

    private void MakeIfKept((int X, int Z) piece, Place place)
    {
        lock (asking)
            if (!places.TryGetValue(piece, out Place? now) || now != place) return;
        _ = place.Piece.Value;
    }

    /// <summary>The pieces a point has land of, and how much of each.</summary>
    private int Parts(double x, double z, Span<(int X, int Z, double Share)> parts)
    {
        (int px, int pz) = Owner(x, z);
        (int besideX, double shareX) = Beside(x - px * settings.PieceSize);
        (int besideZ, double shareZ) = Beside(z - pz * settings.PieceSize);
        int count = 0;
        parts[count++] = (px, pz, shareX * shareZ);
        if (besideX != 0) parts[count++] = (px + besideX, pz, (1 - shareX) * shareZ);
        if (besideZ != 0) parts[count++] = (px, pz + besideZ, shareX * (1 - shareZ));
        if (besideX != 0 && besideZ != 0) parts[count++] = (px + besideX, pz + besideZ, (1 - shareX) * (1 - shareZ));
        return count;
    }

    /// <summary>On which side the neighbour is that a place so far from a piece's middle blends with, 0 for none, and the piece's own share.</summary>
    private (int Side, double Share) Beside(double offset)
    {
        double inside = settings.PieceSize / 2 - Math.Abs(offset);
        return inside >= settings.PieceBlend ? (0, 1) : (Math.Sign(offset), LandNoise.Smooth(Math.Clamp((inside + settings.PieceBlend) / (2 * settings.PieceBlend), 0, 1)));
    }

    private LandPiece Make(int px, int pz)
    {
        long began = Stopwatch.GetTimestamp();
        LandGrid grid = settings.PieceGrid;
        (double middleX, double middleZ) = (px * settings.PieceSize, pz * settings.PieceSize);
        (double lowest, double highest) = (map.Heights.Lowest, map.Heights.Ceiling - 1);
        double reach = grid.Radius + BanksReach;
        Rivers rivers = network.Within(middleX - reach, middleZ - reach, middleX + reach, middleZ + reach);

        Relief relief = new(grid);
        double[] height = relief.Height, land = new double[grid.Count], cut = new double[grid.Count], rain = new double[grid.Count];
        float[] temperature = new float[grid.Count], moisture = new float[grid.Count];
        bool[] outlet = relief.Outlet, kept = new bool[grid.Count];
        // Where rivers open a valley, their surface; and beside them, the surface that no ground may lie below.
        double[] opening = new double[grid.Count], guard = new double[grid.Count];
        bool opens = settings.Valleys.Share > 0;
        Parallel.For(0, grid.Count, i =>
        {
            (double x, double z) = (middleX + grid.X(i), middleZ + grid.Z(i));
            (height[i], cut[i], Ground at) = FineLand.At(map, x, z, settings.Octaves, settings);
            land[i] = at.Elevation;
            relief.Sea[i] = at.Elevation < map.Heights.WaterLevel;
            opening[i] = double.NaN;
            guard[i] = double.NegativeInfinity;
            // A lake's bed is the map's, and water leaves the land there as in the sea.
            if (at.Elevation < map.LakeAt(x, z)?.Level) Hold(i, at.Elevation);
            // Water runs down to the rivers' surface. Nearest doesn't see a brook as far off as it has to hold the land, and Closest does.
            NearRiver? river = rivers.Nearest(x, z) is { } near && near.Distance < Math.Max(near.HalfWidth, settings.RiverHold) ? near : null;
            if ((river?.Surface ?? rivers.Closest(x, z, settings.RiverHold)?.Surface) is double surface)
            {
                Hold(i, Math.Max(lowest, surface));
                if (opens && gorge?.Invoke(x, z, river) != true) opening[i] = height[i];
            }
            // A brook on the side of a great river's valley keeps its lower bank.
            else if (opens && rivers.Closest(x, z, settings.BankGuard) is { } beside) guard[i] = beside.Surface;
            kept[i] = opens && stays?.Invoke(x, z) == true;
            outlet[i] |= relief.Sea[i] || grid.IsEdge(i);
            relief.Hardness[i] = Math.Clamp(map.Fields.Grid.Between(map.Fields.Hardness, x, z), 0, 1);
            rain[i] = FineLand.Rain(at, settings);
            temperature[i] = (float)Math.Clamp(at.Temperature, 0, 1);
            moisture[i] = (float)Math.Clamp(at.Moisture, 0, 1);
        });
        if (opens)
        {
            double[] open = Valleys.Open(grid, opening, [.. cut.Select(rough => Valleys.Side(rough, settings.Valleys))]);
            for (int i = 0; i < grid.Count; i++)
            {
                double most = Math.Max(open[i], guard[i]);
                if (outlet[i] || kept[i]) continue;
                height[i] = Math.Min(height[i], most);
                land[i] = Math.Min(land[i], most);
            }
        }

        Erosion.Evolve(relief, _ => rain, settings.PieceSteps, settings.PieceSteps, settings.PieceErosion);
        for (int i = 0; i < grid.Count; i++)
        {
            if (outlet[i]) continue;
            height[i] = Math.Max(FineLand.Within(height[i], land[i], cut[i]), guard[i]);
            (double floor, double share) = network.Filled(middleX + grid.X(i), middleZ + grid.Z(i));
            if (floor > height[i]) height[i] += share * (floor - height[i]);
            height[i] = Math.Clamp(height[i], lowest, highest);
        }
        Erosion.Slide(grid, height, outlet, settings.Steepest, settings.SlidePasses);
        for (int i = 0; i < grid.Count; i++)
            if (!outlet[i]) height[i] = Math.Max(height[i], guard[i]);
        Flow.Fill(grid, height, outlet);
        for (int i = 0; i < grid.Count; i++) height[i] = (float)Math.Clamp(height[i], lowest, highest);
        float[] elevation = Lakes.Rounded(height);
        Flow flow = Flow.Route(grid, height, outlet, rain);

        LandFields fields = new(grid, elevation, temperature, moisture, Lakes.Rounded(relief.Hardness), Lakes.Rounded(flow.Discharge), new bool[grid.Count]);
        LandPiece piece = new(px, pz, middleX, middleZ, new(fields, map.Seed, map.Heights, map.Water, map.GroundNumbers, lakes: []), rivers);
        made?.Invoke(piece, Stopwatch.GetElapsedTime(began));
        return piece;

        void Hold(int i, double at)
        {
            height[i] = at;
            outlet[i] = true;
        }
    }
}
