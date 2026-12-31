using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using RustyWorlds.Towns.Blocks;

namespace Crossroads.Towns;

/// <summary>
/// The ground of a walled village: which squares of it get a block, how high each lies, and where all of that is. One comes in from the south, where the trail is. Whatever village is made up here, its gate
/// stands in the same place, because the road was there first.
/// </summary>
/// <param name="Middle">The middle of its blocks. The heights of the squares are over this.</param>
/// <param name="Yaw">Which way its north looks, in radians.</param>
/// <param name="Cells">The squares.</param>
internal sealed record WalledGround(Vector3 Middle, float Yaw, IReadOnlyList<CellGround> Cells)
{
    internal const int Columns = 5, Rows = 4;

    /// <summary>How wide the strip is that the wall stands on, and how high one step of a stair is, in metres. The squares lie a whole number of steps above each other.</summary>
    internal const float Strip = 6, Step = .2f;

    /// <summary>How thick the wall is, which stands in the middle of the strip, and how far the floor goes on over that.</summary>
    internal const float Thick = 2, Within = (Strip + Thick) / 2 - .1f;

    /// <summary>How far it reaches from the middle to its front and to its sides, with its strip, and to its corners.</summary>
    internal const float Front = Rows * TownBlocks.Side / 2 + Strip, Aside = Columns * TownBlocks.Side / 2 + Strip;
    internal static readonly float Radius = new Vector2(Front, Aside).Length();

    /// <summary>The square behind the gate that the road comes to.</summary>
    internal static readonly Cell Gate = new(Columns / 2, Rows - 1);

    /// <summary>The squares there are. Two corners are left out, so that the wall has a bend or two.</summary>
    internal static readonly Cell[] Squares = [.. Enumerable.Range(0, Rows).SelectMany(row => Enumerable.Range(0, Columns).Select(column => new Cell(column, row))).Where(cell => cell != new Cell(0, 0) && cell != new Cell(Columns - 1, Rows - 1))];

    /// <summary>Where a point is that is given east and south from the middle.</summary>
    internal Vector3 At(Vector2 off, float height = 0) => Middle + new Vector3(MathF.Cos(Yaw) * off.X - MathF.Sin(Yaw) * off.Y, height, MathF.Sin(Yaw) * off.X + MathF.Cos(Yaw) * off.Y);

    /// <summary>The middle of a square, east and south from the middle of all.</summary>
    internal static Vector2 Off(Cell cell) => new((cell.Column + .5f - Columns / 2f) * TownBlocks.Side, (cell.Row + .5f - Rows / 2f) * TownBlocks.Side);

    /// <summary>Each square with as much of the strip beside it as lies within the wall and under it: the middle of that, how large it is, and how high it lies. Before the wall there is grass.</summary>
    internal IEnumerable<(Vector2 Off, Vector2 Size, float Height)> Terraces()
    {
        HashSet<Cell> all = [.. Cells.Select(one => one.Cell)];
        foreach (CellGround one in Cells)
        {
            (float north, float east, float south, float west) = (Beyond(BlockSide.North), Beyond(BlockSide.East), Beyond(BlockSide.South), Beyond(BlockSide.West));
            yield return (Off(one.Cell) + new Vector2(east - west, south - north) / 2, new(TownBlocks.Side + east + west, TownBlocks.Side + north + south), one.Height);

            float Beyond(BlockSide side) => all.Contains(one.Cell.Beside(side)) ? 0 : Within;
        }
    }

    /// <summary>How high one stands there, or null for a point beside the village.</summary>
    internal float? FloorAt(double x, double z)
    {
        Vector2 from = new((float)(x - Middle.X), (float)(z - Middle.Z)), off = new(MathF.Cos(Yaw) * from.X + MathF.Sin(Yaw) * from.Y, MathF.Cos(Yaw) * from.Y - MathF.Sin(Yaw) * from.X);
        if (MathF.Abs(off.X) > Aside || MathF.Abs(off.Y) > Front) return null;
        float? floor = null;
        foreach ((Vector2 middle, Vector2 size, float height) in terraces ??= [.. Terraces()])
            if (MathF.Abs(off.X - middle.X) <= size.X / 2 && MathF.Abs(off.Y - middle.Y) <= size.Y / 2) floor = MathF.Max(floor ?? float.NegativeInfinity, Middle.Y + height);
        return floor;
    }

    private (Vector2, Vector2, float)[]? terraces;
}

/// <summary>
/// A village that nobody has laid out by hand: Worlds puts it together from Crossroads' blocks (<see cref="TownBlocks"/>), on ground that rises, with a wall and two gates. Each number is another one. The people
/// who move into it are the same as in the old village, and they can't tell.
/// </summary>
internal static class WalledVillage
{
    private const float Turf = .1f;

    /// <summary>The street that the road goes on as may only lead out where the road is.</summary>
    private sealed class GateByTheRoad() : TownRule("the one gate where the road comes")
    {
        public override bool MayLie(TownShape town, Cell cell, TurnedBlock block) => block[BlockSide.South] != "street" || cell == WalledGround.Gate || town[cell.Beside(BlockSide.South)] is not null;
    }

    internal static string Called(int number) => number == 1 ? "the walled village" : $"the walled village {number}";

    /// <summary>What Crossroads wants of such a village.</summary>
    internal static TownWish Wish(WalledGround ground, int number) => new(Called(number), TownBlocks.Set, ground.Cells)
    {
        Rules =
        [
            new GateByTheRoad(), new WaysOut(2, 2), new HowMany("guard", 1, 1), new Where("the guard at the gate", "guard", (_, cell, _) => cell == WalledGround.Gate),
            new HowMany("market", 1, 1), new Where("the market not at the wall", "market", (town, cell, _) => Enum.GetValues<BlockSide>().All(side => town[cell.Beside(side)] is not null)),
            new HowMany("inn", 1, 1), new HowMany("smithy", 1, 1), new HowMany("trade", 2, 4), new HowMany("green", 1, 1), new HowMany("orchard", 0, 2), new HowMany("home", 16),
        ],
        Rather = [new(new HowMany("barn", 1, 1), new HowMany("barn", 0, 1))],
        Houses = at => plans[at.Plot.Words[0]].Where(plan => plan.Size.X <= at.Plot.Size.X && (plan.Size.X > 6 || at.Plot.Size.X < 6)).ToArray(),
        Wall = new("the wall", WalledGround.Strip, WalledGround.Thick, 4, 3, 3.6f) { Spots = [new("watch", Good.Work, new(3.2f, 0, -2.2f), MathF.PI)] },
        Climbs = 2, Middle = ground.Middle, Yaw = ground.Yaw,
        WayName = (_, side) => side == BlockSide.South ? "the road gate" : "the far gate",
    };

    /// <summary>Which houses suit a plot, by what that is for.</summary>
    private static readonly Dictionary<string, HousePlan[]> plans = new()
    {
        ["home"] = [.. ((string[])["tall house", "narrow house"]).SelectMany(kind => HouseKind.Coats.Select(coat => Plan(kind, coat.Name)))],
        ["trade"] = [Plan("corner shop"), Plan("oven house")], ["guard"] = [Plan("guard post")], ["inn"] = [Plan("town inn")], ["smithy"] = [Plan("town smithy")], ["barn"] = [Plan("barn")],
    };

    private static HousePlan Plan(string kind, string coat = "")
    {
        HouseKind of = HouseKind.Of(kind);
        return new(coat.Length == 0 ? kind : $"{kind}, {coat}", kind, new(of.Wide, of.Deep), of.High) { Doors = [new("door", new(0, 0, of.Deep / 2 + HouseKind.Step))], Rooms = of.Rooms };
    }

    /// <summary>The village with this number on such ground, or null where there is none, with why.</summary>
    internal static LaidTown? Lay(WalledGround ground, int number, out WhyNoTown? why)
    {
        if (!TownMaker.TryMake(Wish(ground, number), out BlockTown? town, out why)) return null;
        TownWall[] walls = [.. town.Plan.Walls];
        return new(town.Name, ground.Middle, WalledGround.Radius, [.. town.Houses.Select(House)])
        {
            IsStone = true, Streets = town.Plan.Streets, WaysIn = [.. town.Plan.WaysIn.OrderBy(way => way.Name != "the road gate")], InTheOpen = town.Spots(Building.OpenAir),
            Walls = [.. walls.Where(IsTheWall)], Ledges = [.. walls.Where(wall => !IsTheWall(wall))],
            Outside = [.. Earth(ground, town), .. Paving(town), .. Holding(walls.Where(wall => !IsTheWall(wall))), .. Towers(walls.First(IsTheWall)), .. Standing(town)],
        };

        static bool IsTheWall(TownWall wall) => wall.Name.StartsWith("the wall", StringComparison.Ordinal);
    }

    private static LaidHouse House(StandingHouse house)
    {
        string kind = house.House.Kind, coat = house.House.Name.Split(", ") is [_, var color] ? color : "";
        string name = kind switch { "town inn" => "the inn", "town smithy" => "the smithy", "barn" => "the barn", "guard post" => "the guard post", "corner shop" => $"shop {house.Number}", "oven house" => $"bakery {house.Number}", _ => $"house {house.Number}" };
        return new(house.Number, name, kind, house.Foot, house.Yaw) { Coat = coat.Length == 0 ? null : Array.Find(HouseKind.Coats, one => one.Name == coat).Color, Roof = coat.Length == 0 ? null : HouseKind.Fired[house.Number * 7 / 3 % HouseKind.Fired.Length] };
    }

    /// <summary>The ground itself: a terrace for each square, and what that is laid with. The land under it only comes near, for it is drawn in cells of a metre.</summary>
    private static IEnumerable<Box> Earth(WalledGround ground, BlockTown town)
    {
        const float deep = 3.5f;
        foreach ((Vector2 off, Vector2 size, float height) in ground.Terraces())
            yield return new(ground.At(off, height - Turf / 2 - deep / 2), new(size.X, deep, size.Y), TownBlocks.Ground('e')) { Turned = -ground.Yaw };
        const float letter = 2;
        foreach (CellGround one in ground.Cells)
            for (int row = 0; row < TownBlocks.Side / letter; row++)
            {
                // Letters that are the same side by side are one box.
                float from = 0;
                for (float to = letter; to <= TownBlocks.Side; to += letter)
                {
                    char here = Letter(to - letter / 2);
                    if (to < TownBlocks.Side && Letter(to + letter / 2) == here) continue;
                    if (here != 'e') yield return new(Middle((from + to) / 2) - Vector3.UnitY * Turf / 2, new(to - from, Turf, letter), TownBlocks.Ground(here)) { Turned = -ground.Yaw };
                    from = to;
                }

                char Letter(float x) => town.GroundAt(Middle(x)) ?? 'e';
                Vector3 Middle(float x) => ground.At(WalledGround.Off(one.Cell) + new Vector2(x, (row + .5f) * letter) - new Vector2(TownBlocks.Side / 2), one.Height);
            }
    }

    /// <summary>The streets, a finger's breadth over the ground, and stairs where they climb.</summary>
    private static IEnumerable<Box> Paving(BlockTown town)
    {
        const float proud = .03f, thick = .2f;
        Color cobbles = Color.FromSrgb(.47f, .45f, .42f), steps = Color.FromSrgb(.62f, .60f, .55f);
        foreach (RustyWorlds.Towns.Street street in town.Plan.Streets)
            for (int i = 1; i < street.Line.Count; i++)
            {
                (Vector3 from, Vector3 to) = (street.Line[i - 1], street.Line[i]);
                if (from.Y > to.Y) (from, to) = (to, from);
                Vector3 flat = new(to.X - from.X, 0, to.Z - from.Z), along = Vector3.Normalize(flat);
                (float length, float turned) = (flat.Length(), MathF.Atan2(-along.Z, along.X));
                if (to.Y - from.Y < .01f)
                {
                    // Where it bends, the outer corner is laid too.
                    if (i > 1) yield return new(street.Line[i - 1] + Vector3.UnitY * (proud - .005f - thick / 2), new(street.Width, thick, street.Width), cobbles) { Turned = turned };
                    yield return new((from + to) / 2 + Vector3.UnitY * (proud - thick / 2), new(length, thick, street.Width), cobbles) { Turned = turned };
                    continue;
                }
                int many = (int)MathF.Round((to.Y - from.Y) / WalledGround.Step);
                float tread = length / many;
                for (int k = 0; k < many; k++)
                {
                    float high = (k + 1) * (to.Y - from.Y) / many + proud;
                    yield return new(from + along * (k + .5f) * tread + Vector3.UnitY * (high / 2 - .1f), new(tread, high + .2f, street.Width), k % 2 == 0 ? steps : LaidTown.Quarry) { Turned = turned };
                }
            }
    }

    /// <summary>What holds the ground of a higher square, with an edge at the top that nobody walks over.</summary>
    private static IEnumerable<Box> Holding(IEnumerable<TownWall> ledges)
    {
        const float over = .55f;
        foreach (TownWall ledge in ledges)
        {
            Vector3 along = Vector3.Normalize(ledge.Line[1] - ledge.Line[0]);
            yield return new((ledge.Line[0] + ledge.Line[1]) / 2 + Vector3.UnitY * ((ledge.Height + over) / 2 - .1f), new(Vector3.Distance(ledge.Line[0], ledge.Line[1]), ledge.Height + over + .2f, ledge.Thick), LaidTown.Quarry) { Turned = MathF.Atan2(-along.Z, along.X) };
        }
    }

    /// <summary>A tower on each corner of the wall that looks outwards.</summary>
    private static IEnumerable<Box> Towers(TownWall wall)
    {
        const float wide = 3.6f, high = 6.6f;
        Vector3[] line = [.. wall.Line.Zip(wall.Line.Skip(1)).Where(part => Flat(part.Second - part.First).Length() > .01f).SelectMany(part => new[] { part.First, part.Second })];
        for (int i = 1; i < line.Length; i += 2)
        {
            (Vector3 was, Vector3 at, Vector3 next, Vector3 goes) = (line[i - 1], line[i], line[(i + 1) % line.Length], line[(i + 2) % line.Length]);
            (Vector3 comes, Vector3 leaves) = (Vector3.Normalize(Flat(at - was)), Vector3.Normalize(Flat(goes - next)));
            // It goes round with the clock, so it turns that way where it looks out.
            if (comes.X * leaves.Z - comes.Z * leaves.X < .5f) continue;
            float turned = MathF.Atan2(-comes.Z, comes.X);
            Vector3 foot = at with { Y = MathF.Min(at.Y, next.Y) };
            yield return new(foot + Vector3.UnitY * (high / 2 - .3f), new(wide, high + .6f, wide), LaidTown.Quarry) { Turned = turned };
            foreach (Box box in LaidTown.Roofed(foot + Vector3.UnitY * high, wide, turned)) yield return box;
        }

        static Vector3 Flat(Vector3 of) => of with { Y = 0 };
    }

    /// <summary>What the blocks have in them besides houses.</summary>
    private static IEnumerable<Box> Standing(BlockTown town)
    {
        foreach (CellGround one in town.Shape.Cells)
            foreach (Prop prop in TownBlocks.Props(town[one.Cell].Block.Name))
                if (town.Stands(one.Cell, prop.At) is var (at, yaw)) yield return new(at, prop.Size, prop.Color) { Turned = -yaw };
        foreach (TownSpot spot in town.Spots(Building.OpenAir))
            foreach (Box box in Station.Of(spot.Name)?.StandsAt(spot.At.Feet, spot.At.Yaw) ?? []) yield return box;
    }
}
