using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns.Blocks;

/// <summary>A block that has been swapped for the one that was laid when the town was made. A save keeps these.</summary>
/// <param name="Cell">Where.</param>
/// <param name="Block">The name of the block that lies there now.</param>
/// <param name="Turning">Which way it lies.</param>
public readonly record struct BlockSwap(Cell Cell, string Block, Turning Turning = default);

/// <summary>A house where it stands, for the game to build.</summary>
/// <param name="Number">Its number in the town (<see cref="Building.Number"/>). The next house on the same plot has the same.</param>
/// <param name="Plot">The plot it stands on.</param>
/// <param name="House">The house.</param>
/// <param name="Foot">The middle of its foot.</param>
/// <param name="Yaw">Which way its front looks, in radians.</param>
public sealed record StandingHouse(int Number, PlotAt Plot, HousePlan House, Vector3 Foot, float Yaw)
{
    /// <summary>Where a point of the house is, which is given to the right as one looks out of its front, up, and out.</summary>
    public Vector3 At(Vector3 own) => Local.At(Foot, Yaw, own);
}

/// <summary>Where a street climbs from one block to the next. The steps lie in the lower one, or it is a ramp: that is the game's to build.</summary>
/// <param name="Foot">The middle of the lowest step.</param>
/// <param name="Yaw">Which way it goes up, in radians.</param>
/// <param name="Width">How wide the street is, in metres.</param>
/// <param name="Run">How far it goes to get up, measured flat.</param>
/// <param name="Rise">How much it climbs.</param>
public readonly record struct StreetSteps(Vector3 Foot, float Yaw, float Width, float Run, float Rise);

/// <summary>
/// A town that was made up from blocks (<see cref="TownMaker"/>). It answers what a town is asked (<see cref="ITownSource"/>), and tells the game which house to build where, and the land where to lie level.
/// It never changes: with other blocks swapped in it is another one (<see cref="With"/>).
/// </summary>
public sealed class BlockTown
{
    /// <summary>What a wall between two blocks is called whose heights differ.</summary>
    private const string Ledge = "ledge";

    /// <summary>How thick that wall is, and by how much two blocks may differ without one, because one simply steps over that.</summary>
    internal const float LedgeThick = .3f, Step = .35f;

    private readonly TownWish wish;
    private readonly TownDraws draws;
    private readonly BlockTown first;
    private readonly Dictionary<Cell, TurnedBlock> blocks = [];
    private readonly Dictionary<Cell, CellGround> ground;
    private readonly Dictionary<(Cell, string), StandingHouse> houses = [];
    private readonly Dictionary<int, StandingHouse> byNumber;
    private readonly Dictionary<(Cell, string), int> numbers = [];
    private readonly Vector3 east, south;
    private readonly Vector2 middle;
    private readonly (Cell Least, Cell Most) walled;
    private readonly List<StreetSteps> steps = [];

    internal BlockTown(TownWish wish, TownShape shape, TownDraws draws, IReadOnlyList<TurnedBlock> laid, IReadOnlyList<TownRule> givenUp) : this(wish, shape, draws, laid, givenUp, null, []) { }

    private BlockTown(TownWish wish, TownShape shape, TownDraws draws, IReadOnlyList<TurnedBlock> laid, IReadOnlyList<TownRule> givenUp, BlockTown? first, IReadOnlyList<BlockSwap> swaps)
    {
        (this.wish, Shape, this.draws, GivenUp, this.first, Swaps) = (wish, shape, draws, givenUp, first ?? this, swaps);
        ground = wish.Cells.ToDictionary(one => one.Cell);
        for (int i = 0; i < laid.Count; i++) blocks.Add(wish.Cells[i].Cell, laid[i]);
        (east, south) = (new(MathF.Cos(wish.Yaw), 0, MathF.Sin(wish.Yaw)), new(-MathF.Sin(wish.Yaw), 0, MathF.Cos(wish.Yaw)));
        middle = (new Vector2(shape.Least.Column, shape.Least.Row) + new Vector2(shape.Most.Column + 1, shape.Most.Row + 1)) * (wish.Blocks.Side / 2);
        Cell[] inside = [.. wish.Cells.Where(one => !one.Outside).Select(one => one.Cell)];
        walled = inside.Length == 0 ? (shape.Least, shape.Most) : (new(inside.Min(cell => cell.Column), inside.Min(cell => cell.Row)), new(inside.Max(cell => cell.Column), inside.Max(cell => cell.Row)));

        if (first is null) Settle();
        else Resettle(first);
        byNumber = houses.Values.ToDictionary(house => house.Number);
        Houses = [.. houses.Values.OrderBy(house => house.Number)];
        Plan = Draw();
        OpenAir = [.. InTheOpen()];
        IEnumerable<Building> standing = Houses.Select(house => new Building(house.Number, wish.HouseName?.Invoke(house.Plot, house.House) ?? house.House.Name, house.House.Kind, house.House.Rooms));
        Buildings = OpenAir.Count == 0 ? [.. standing] : [new Building(Building.OpenAir, wish.Name, "", HousePlan.RoomsOf(OpenAir.Select(spot => spot.For))), .. standing];
    }

    public string Name => wish.Name;

    /// <summary>What was settled before the first block lay: the cells, and the side from which one arrives.</summary>
    public TownShape Shape { get; }

    /// <summary>The rules that the game would rather have kept (<see cref="TownWish.Rather"/>), and that had to be given up.</summary>
    public IReadOnlyList<TownRule> GivenUp { get; }

    /// <summary>What has been swapped since the town was made. With the same swaps it is the same town again.</summary>
    public IReadOnlyList<BlockSwap> Swaps { get; }

    /// <summary>The block that lies in a cell now.</summary>
    public TurnedBlock this[Cell cell] => blocks[cell];

    /// <summary>The houses, by their number.</summary>
    public IReadOnlyList<StandingHouse> Houses { get; }

    /// <summary>What a town is asked (<see cref="ITownSource.Buildings"/>, <see cref="ITownSource.Plan"/>).</summary>
    public IReadOnlyList<Building> Buildings { get; }
    public TownPlan Plan { get; }

    /// <summary>Where streets climb from one block to the next.</summary>
    public IReadOnlyList<StreetSteps> Steps => steps;

    private IReadOnlyList<TownSpot> OpenAir { get; }

    /// <summary>The house of this number, or null where the plot is empty.</summary>
    public StandingHouse? House(int number) => byNumber.GetValueOrDefault(number);

    /// <summary>The spots in a building or in the open air (<see cref="ITownSource.Spots"/>).</summary>
    public IReadOnlyList<TownSpot> Spots(int building) => building == Building.OpenAir ? OpenAir
        : House(building) is not StandingHouse house ? []
        : [.. house.House.Spots.Select(spot => Laid(spot, spot.Name, house.At, house.Yaw))];

    /// <summary>The middle of a cell, at the height at which its block lies. With <see cref="Yaw"/> and the length of a block's side that is the square that the land has to lay level.</summary>
    public Vector3 MiddleOf(Cell cell) => At(cell, new(wish.Blocks.Side / 2));

    /// <summary>Where something stands that the game draws with a block, such as a well, and which way it looks. It is given as the block was drawn: east, up and south from its north-west corner.</summary>
    public (Vector3 At, float Yaw) Stands(Cell cell, Vector3 drawn, float yaw = 0)
    {
        Turning turning = blocks[cell].Turning;
        return (At(cell, turning.Of(Local.Flat(drawn), wish.Blocks.Side), drawn.Y), turning.Of(yaw) + wish.Yaw);
    }

    /// <summary>Which way the town's north looks, in radians.</summary>
    public float Yaw => wish.Yaw;

    /// <summary>The cell that a point lies in, seen from above, or null for one beside the blocks.</summary>
    public Cell? CellAt(Vector3 at) => Find(at)?.Cell;

    /// <summary>What the ground is laid with at a point, in the letter of the block there, or null beside the blocks and where a block doesn't say.</summary>
    public char? GroundAt(Vector3 at) => Find(at) is var (cell, own) ? blocks[cell].GroundAt(own) : null;

    /// <summary>
    /// Why a block can't be swapped in, or null when it can. It has to have the same sides, streets, ground and plots as the one that was laid when the town was made. What stands on the plots may differ, and what they are for.
    /// </summary>
    public string? Refuses(BlockSwap swap)
    {
        if (!first.blocks.TryGetValue(swap.Cell, out TurnedBlock? was)) return $"There is no cell {swap.Cell} in '{Name}'.";
        if (wish.Blocks.Find(swap.Block, swap.Turning) is not TurnedBlock next) return $"There is no block '{swap.Block}' that may lie {swap.Turning}.";
        if (next == was) return null;
        foreach (BlockSide side in Enum.GetValues<BlockSide>())
            if (next[side] != was[side]) return $"'{next}' has other sides than '{was}'.";
        if (next.Plots.Count != was.Plots.Count || next.Plots.Any(plot => !was.Plots.Any(other => IsSame(plot, other)))) return $"'{next}' has other plots than '{was}'.";
        if (next.Streets.Count != was.Streets.Count || next.Streets.Any(street => !was.Streets.Any(other => IsSame(street, other)))) return $"'{next}' has other streets than '{was}'.";
        // Each of the two may be drawn in squares of its own size. Between the lines of both the letter can't change.
        float[] middles = [.. Between(next.Block.Ground.Count, was.Block.Ground.Count)];
        foreach (float x in middles)
            foreach (float z in middles)
                if (next.GroundAt(new(x, z)) != was.GroundAt(new(x, z))) return $"'{next}' has other ground than '{was}'.";
        return null;

        // The lines lie at whole numbers if the side is as long as both counts multiplied. A block turned or mirrored has them in the same places.
        IEnumerable<float> Between(int one, int other)
        {
            (one, other) = (Math.Max(1, one), Math.Max(1, other));
            int[] lines = [.. Enumerable.Range(0, one + 1).Select(i => i * other).Union(Enumerable.Range(0, other + 1).Select(i => i * one)).Order()];
            return lines.Zip(lines.Skip(1), (from, to) => (from + to) / 2f / (one * other) * wish.Blocks.Side);
        }

        static bool IsSame(object one, object other) => (one, other) switch
        {
            (Plot a, Plot b) => a.Name == b.Name && Vector2.Distance(a.At, b.At) < BlockSet.Close && Vector2.Distance(a.Size, b.Size) < BlockSet.Close
                && MathF.Abs(MathF.IEEERemainder(a.Yaw - b.Yaw, MathF.Tau)) < BlockSet.Close,
            (BlockStreet a, BlockStreet b) => a.Name == b.Name && a.Width == b.Width && a.Line.Count == b.Line.Count && a.Line.Zip(b.Line).All(two => Vector2.Distance(two.First, two.Second) < BlockSet.Close),
            _ => false,
        };
    }

    /// <summary>
    /// The same town with these blocks swapped in, for those that lay there when it was made. For a cell that is named twice the last one counts, and the block that was laid first undoes a swap. One that can't be
    /// swapped is left out, such as one from a save that is older than the blocks (<see cref="Refuses"/>). A house stays where the new plot is for the same as the old one, and any other is chosen anew.
    /// </summary>
    public BlockTown With(IEnumerable<BlockSwap> swaps)
    {
        ArgumentNullException.ThrowIfNull(swaps);
        Dictionary<Cell, BlockSwap> last = [];
        foreach (BlockSwap swap in swaps)
            if (Refuses(swap) is not null) continue;
            else if (first.blocks[swap.Cell] == wish.Blocks[swap.Block, swap.Turning]) last.Remove(swap.Cell);
            else last[swap.Cell] = swap;
        if (last.Count == 0) return first;
        TurnedBlock[] laid = [.. wish.Cells.Select(one => last.TryGetValue(one.Cell, out BlockSwap swap) ? wish.Blocks[swap.Block, swap.Turning] : first.blocks[one.Cell])];
        return new(wish, Shape, draws, laid, GivenUp, first, [.. last.Values.OrderBy(swap => swap.Cell.Column).ThenBy(swap => swap.Cell.Row)]);
    }

    /// <summary>What to say to the town (<see cref="Town.Say"/>) once this one stands in the place of another version of itself.</summary>
    public MadeAnew Since(BlockTown before)
    {
        ArgumentNullException.ThrowIfNull(before);
        if (before.first != first) throw new ArgumentException($"'{before.Name}' isn't an earlier version of this town.", nameof(before));
        return new([.. first.numbers.Values.Where(number => House(number)?.House != before.House(number)?.House).Order()]);
    }

    /// <summary>Chooses a house for each plot.</summary>
    private void Settle()
    {
        foreach (CellGround one in wish.Cells)
            foreach (Plot plot in blocks[one.Cell].Plots)
            {
                numbers.Add((one.Cell, plot.Name), numbers.Count + 1);
                Choose(one.Cell, plot, null);
            }
    }

    private void Resettle(BlockTown first)
    {
        foreach (((Cell, string) plot, int number) in first.numbers) numbers.Add(plot, number);
        foreach (((Cell, string) plot, StandingHouse house) in first.houses) houses.Add(plot, house);
        foreach (BlockSwap swap in Swaps)
        {
            (TurnedBlock was, TurnedBlock now) = (first.blocks[swap.Cell], blocks[swap.Cell]);
            foreach (Plot plot in was.Plots) houses.Remove((swap.Cell, plot.Name));
            foreach (Plot plot in now.Plots)
                if (!was.Plots.First(other => other.Name == plot.Name).Words.Order(StringComparer.Ordinal).SequenceEqual(plot.Words.Order(StringComparer.Ordinal))) Choose(swap.Cell, plot, now);
                else if (first.houses.TryGetValue((swap.Cell, plot.Name), out StandingHouse? stands)) houses.Add((swap.Cell, plot.Name), stands with { Plot = new(Shape, swap.Cell, now, plot) });
        }
    }

    private void Choose(Cell cell, Plot plot, TurnedBlock? swapped)
    {
        PlotAt at = new(Shape, cell, blocks[cell], plot);
        if (wish.Houses?.Invoke(at) is not { Count: > 0 } suited) return;
        foreach (HousePlan house in suited)
            if (house.Size.X > plot.Size.X + BlockSet.Close || house.Size.Y > plot.Size.Y + BlockSet.Close)
                throw new InvalidOperationException($"The house '{house.Name}' is larger than the plot '{plot.Name}' of the block '{at.Block.Block.Name}'.");
        // A block that is mirrored or turned doesn't mirror its houses. So a door beside the middle can come to look at the house next door.
        HousePlan[] opening = [.. suited.Where(house => house.Doors.All(door => IsFree(at, door)))];
        if (opening.Length == 0) throw new InvalidOperationException($"Every house for the plot '{plot.Name}' of the block '{at.Block}' has a door that opens onto another plot or out of the block.");
        Vector3 foot = At(cell, plot.At);
        HousePlan[] apart = [.. opening.Where(house => !houses.Any(other => other.Value.House.Name == house.Name && Distance(other.Value.Foot, foot) < wish.Apart))];
        HousePlan[] choices = apart.Length > 0 ? apart : opening;
        HousePlan chosen = choices[(int)(draws.Of(cell, plot, swapped) % (ulong)choices.Length)];
        houses.Add((cell, plot.Name), new(numbers[(cell, plot.Name)], at, chosen, foot, plot.Yaw + wish.Yaw));
    }

    private bool IsFree(PlotAt at, HouseDoor door)
    {
        Vector3 step = Local.At(new(at.Plot.At.X, 0, at.Plot.At.Y), at.Plot.Yaw, door.Step);
        Vector2 flat = Local.Flat(step);
        float side = wish.Blocks.Side;
        return flat.X >= 0 && flat.Y >= 0 && flat.X <= side && flat.Y <= side && !at.Block.Plots.Any(plot => plot != at.Plot && plot.Holds(flat, .3f));
    }

    private static float Distance(Vector3 one, Vector3 other) => Vector2.Distance(Local.Flat(one), Local.Flat(other));

    /// <summary>Where a point of a cell is, given east and south from its north-west corner.</summary>
    private Vector3 At(Cell cell, Vector2 own, float up = 0)
    {
        Vector2 off = new Vector2(cell.Column, cell.Row) * wish.Blocks.Side + Shift(cell) + own - middle;
        return wish.Middle + east * off.X + south * off.Y + Vector3.UnitY * (ground[cell].Height + up);
    }

    /// <summary>What lies past the wall makes room for the strip.</summary>
    private Vector2 Shift(Cell cell)
    {
        if (wish.Wall is not WallPlan wall || !ground[cell].Outside) return default;
        return new(cell.Column < walled.Least.Column ? -wall.Strip : cell.Column > walled.Most.Column ? wall.Strip : 0, cell.Row < walled.Least.Row ? -wall.Strip : cell.Row > walled.Most.Row ? wall.Strip : 0);
    }

    private (Cell Cell, Vector2 Own)? Find(Vector3 at)
    {
        Vector3 off = at - wish.Middle;
        Vector2 flat = new Vector2(Vector3.Dot(off, east), Vector3.Dot(off, south)) + middle;
        // Past the wall everything has moved outwards, so a point can only be there if its own cell says so.
        foreach (Vector2 shift in Shifts())
        {
            Vector2 back = (flat - shift) / wish.Blocks.Side;
            Cell cell = new((int)MathF.Floor(back.X), (int)MathF.Floor(back.Y));
            if (ground.ContainsKey(cell) && Shift(cell) == shift) return (cell, flat - shift - new Vector2(cell.Column, cell.Row) * wish.Blocks.Side);
        }
        return null;
    }

    private IEnumerable<Vector2> Shifts()
    {
        yield return default;
        if (wish.Wall is not WallPlan wall) yield break;
        for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                if (x != 0 || z != 0) yield return new(x * wall.Strip, z * wall.Strip);
    }

    private float YawOf(BlockSide side) => (int)side * (MathF.PI / 2) + wish.Yaw;

    /// <summary>The height of the cell beside one, if a street or a ledge can go there without the wall between.</summary>
    private float? Beside(Cell cell, BlockSide side) => ground.TryGetValue(cell.Beside(side), out CellGround next) && (wish.Wall is null || next.Outside == ground[cell].Outside) ? next.Height : null;

    private TownPlan Draw()
    {
        float length = wish.Blocks.Side;
        List<Street> streets = [];
        List<WayIn> ways = [];
        List<TownWall> walls = wish.Wall is WallPlan wall ? [.. WallLine.Round(wish.Cells.Where(one => !one.Outside), length, wall.Strip / 2)
            .Select((line, i) => new TownWall(i == 0 ? wall.Name : $"{wall.Name} {i + 1}", [.. line.Select(point => At(point.Of, point.At))], wall.Thick, wall.Height))] : [];
        foreach (CellGround one in wish.Cells)
        {
            (Cell cell, TurnedBlock block) = (one.Cell, blocks[one.Cell]);
            foreach (BlockStreet street in block.Streets) streets.Add(new(wish.StreetName?.Invoke(cell, street) ?? $"{street.Name} {cell}", Climbing(cell, street), street.Width));
            foreach (BlockSide side in Enum.GetValues<BlockSide>())
            {
                Vector2 edge = TurnedBlock.MiddleOf(side, length);
                Vector3 at = At(cell, edge), outwards = Walking.Facing.Forward(YawOf(side));
                float width = block.Widths[(int)side];
                bool leaves = block.IsStreet[(int)side], isRim = !ground.TryGetValue(cell.Beside(side), out CellGround next);
                string way = wish.WayName?.Invoke(cell, side) ?? $"{side.ToString().ToLowerInvariant()} {cell}";
                if (leaves && wish.Wall is WallPlan strip && !one.Outside && (isRim || next.Outside))
                {
                    ways.Add(new(way, new Spot(Name, at + outwards * (strip.Strip / 2), YawOf(side) + MathF.PI), strip.GateWidth, strip.GateHeight));
                    streets.Add(new($"through {way}", [at, at + outwards * strip.Strip], MathF.Min(width, strip.GateWidth)));
                }
                else if (leaves && isRim) ways.Add(new(way, new Spot(Name, at, YawOf(side) + MathF.PI), width));
                if (Beside(cell, side) is float beyond && one.Height - beyond > 0) Drop(cell, side, one.Height - beyond, leaves && blocks[cell.Beside(side)].IsStreet[((int)side + 2) % 4], walls);
            }
        }
        Site[] sites = [.. Houses.Select(house => new Site(house.Number, [.. house.House.Corners().Select(corner => Local.Flat(house.At(corner)))], house.Foot.Y, house.House.Height,
            [.. house.House.Doors.Select(door => new TownDoor(door.Name, new Spot(Name, house.At(door.Step), house.Yaw + door.Yaw)))]))];
        return new(sites, streets, ways) { Walls = walls };
    }

    private Vector3 At(CellGround cell, Vector2 local) => wish.Middle + east * (local.X - middle.X) + south * (local.Y - middle.Y) + Vector3.UnitY * cell.Height;

    /// <summary>A street of a block, which goes up where the next block lies higher.</summary>
    private IReadOnlyList<Vector3> Climbing(Cell cell, BlockStreet street)
    {
        Span<float> rises = stackalloc float[4];
        for (int side = 0; side < 4; side++)
            rises[side] = Beside(cell, (BlockSide)side) is float beyond && blocks[cell].IsStreet[side] && blocks[cell.Beside((BlockSide)side)].IsStreet[(side + 2) % 4] ? MathF.Max(0, beyond - ground[cell].Height) : 0;
        return [.. TurnedBlock.Climbing(street, rises, wish.Slope, wish.Blocks.Side).Select(point => At(cell, new(point.X, point.Z), point.Y))];
    }

    /// <summary>Where a block ends and a lower one begins. A wall holds the ground there, with an opening for the street.</summary>
    private void Drop(Cell cell, BlockSide side, float rise, bool hasStreet, List<TownWall> walls)
    {
        Vector3 outwards = Walking.Facing.Forward(YawOf(side)), along = new(-outwards.Z, 0, outwards.X);
        Vector3 foot = At(cell, TurnedBlock.MiddleOf(side, wish.Blocks.Side), -rise);
        float half = wish.Blocks.Side / 2, width = hasStreet ? MathF.Max(blocks[cell].Widths[(int)side], blocks[cell.Beside(side)].Widths[((int)side + 2) % 4]) : 0;
        if (hasStreet) steps.Add(new(foot + outwards * (rise * wish.Slope), YawOf(side) + MathF.PI, width, rise * wish.Slope, rise));
        if (rise <= Step) return;
        // At the edge of the town it goes on over the strip to the wall, for the ground drops there too.
        (float from, float to) = (-half - Beyond(3), half + Beyond(1));
        if (!hasStreet) Add("", from, to);
        else
        {
            Add(" a", from, -width / 2);
            Add(" b", width / 2, to);
        }

        float Beyond(int turn)
        {
            BlockSide end = (BlockSide)(((int)side + turn) % 4);
            return wish.Wall is WallPlan wall && !ground[cell].Outside && Beside(cell, end) is null && Beside(cell.Beside(side), end) is null ? (wall.Strip - wall.Thick) / 2 : 0;
        }

        void Add(string which, float from, float to)
        {
            if (to - from > BlockSet.Close) walls.Add(new($"{Ledge} {side.ToString().ToLowerInvariant()} {cell}{which}", [foot + along * from, foot + along * to], LedgeThick, rise));
        }
    }

    private IEnumerable<TownSpot> InTheOpen()
    {
        foreach (CellGround one in wish.Cells)
            foreach (LocalSpot spot in blocks[one.Cell].Spots)
                yield return Laid(spot, $"{spot.Name} {one.Cell}", at => At(one.Cell, new(at.X, at.Z), at.Y), wish.Yaw);
        if (wish.Wall is not WallPlan wall) yield break;
        foreach (WayIn way in Plan.WaysIn)
        {
            // Those of the houses past the wall have no gate.
            if (!Plan.Streets.Any(street => street.Name == $"through {way.Name}")) continue;
            foreach (LocalSpot spot in wall.Spots)
                yield return Laid(spot, $"{spot.Name} {way.Name}", at => Local.At(way.At.Feet, way.At.Yaw + MathF.PI, at), way.At.Yaw + MathF.PI);
        }
    }

    /// <summary>A spot where it is now that what it belongs to has been laid.</summary>
    private TownSpot Laid(LocalSpot spot, string name, Func<Vector3, Vector3> at, float yaw) => new(name, spot.For, new Spot(Name, at(spot.At), yaw + spot.Yaw), spot.Cover)
    {
        Rest = spot.Rest is Rest rest ? rest with { At = at(rest.At), Yaw = yaw + rest.Yaw } : null,
    };
}

/// <summary>From something's own coordinates to those round it.</summary>
internal static class Local
{
    /// <summary>A point that is given to the right as one looks this way, up, and ahead.</summary>
    internal static Vector3 At(Vector3 foot, float yaw, Vector3 own)
    {
        (float sin, float cos) = MathF.SinCos(yaw);
        return foot + new Vector3(cos, 0, sin) * own.X + Vector3.UnitY * own.Y + new Vector3(sin, 0, -cos) * own.Z;
    }

    internal static Vector2 Flat(Vector3 point) => new(point.X, point.Z);
}
