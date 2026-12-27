using System.Globalization;
using System.Numerics;
using System.Text.Json;
using RustyWorlds.Towns.Blocks;

namespace RustyWorlds.Tests.Towns.Blocks;

/// <summary>
/// The towns of a game that made up its own before Worlds could: Rusty Wandering, at its commit 049e0663. Its folder has the blocks without any looks, and what the game's own code made of them.
/// What stands here is what the game would say to Worlds: its rules, its order and its dice.
/// </summary>
internal sealed class LaidBefore
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Towns", "Blocks", "Laid");
    private static readonly string[] Services = ["inn", "provisioner"];

    private readonly Dictionary<string, BlockSet> sets = [];
    private readonly Dictionary<(string Block, string Plot), string[]> fits = [];
    private readonly Dictionary<string, (string[]? Kinds, string[]? Wealth, Vector2? Axle)> buildings = [];
    private readonly Dictionary<string, HousePlan> houses = [];
    private readonly string[][] handLaid;
    private readonly BlockSide handLaidFrom;

    internal LaidBefore()
    {
        using JsonDocument file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, "blocks.json")));
        JsonElement root = file.RootElement;
        string[][] lists = [.. root.GetProperty("lists").EnumerateArray().Select(list => list.GetString()!.Split(' '))];
        foreach (JsonElement one in root.GetProperty("buildings").EnumerateArray())
        {
            string key = one.GetProperty("key").GetString()!;
            buildings.Add(key, (Strings(one, "kinds"), Strings(one, "wealth"), one.GetProperty("axle") is { ValueKind: JsonValueKind.Array } axle ? new(axle[0].GetSingle(), axle[1].GetSingle()) : null));
            houses.Add(key, new HousePlan(key, "building", Vector2.One, 1) { Doors = [] });
        }
        List<(Block Block, string[] Kinds)> blocks = [];
        foreach (JsonElement one in root.GetProperty("blocks").EnumerateArray())
        {
            string key = one.GetProperty("key").GetString()!, role = one.GetProperty("role").GetString()!;
            string[] sides = one.GetProperty("sides").GetString()!.Split(' '), ground = Strings(one, "ground")!;
            JsonElement[] plots = [.. one.GetProperty("plots").EnumerateArray()];
            foreach (JsonElement plot in plots) fits.Add((key, plot.GetProperty("slot").GetString()!), lists[int.Parse(plot.GetProperty("fill").GetString()![4..], CultureInfo.InvariantCulture)]);
            bool isOffice = plots.Any(plot => plot.GetProperty("slot").GetString() is "reckoning-house" or "signal-house");
            blocks.Add((new Block(key, sides[0], sides[1], sides[2], sides[3])
            {
                Words = [$"role:{role}", .. isOffice ? (string[])["office"] : []],
                Plots = [.. plots.Select(plot => new Plot(plot.GetProperty("slot").GetString()!, new(plot.GetProperty("x").GetSingle(), plot.GetProperty("z").GetSingle()), YawOf(plot.GetProperty("yaw").GetSingle()),
                    new(plot.GetProperty("wide").GetSingle(), plot.GetProperty("deep").GetSingle()))
                {
                    Beyond = 3,
                    Words = [$"type:{plot.GetProperty("type").GetString()}", .. plot.GetProperty("service").GetString() is string service ? (string[])[$"keeps:{service}"] : []],
                })],
                Streets = [.. Enum.GetValues<BlockSide>().Where(side => sides[(int)side] == "street").Select(side => new BlockStreet($"{side}", [EndOf(side), new(16)], 4))],
                Ground = ground,
                Turnings = [.. one.GetProperty("turns").GetString()!.Split(' ').Select(TurningOf)],
                OnlyToSwap = one.GetProperty("swaps").ValueKind == JsonValueKind.String,
            }, Strings(one, "kinds")!));
        }
        foreach (string kind in (string[])["Port", "Town", "Village", "Hamlet", "Farmstead", "TradingPost"])
            sets.Add(kind, new BlockSet(32, ["street"], blocks.Where(block => block.Kinds.Contains(kind)).Select(block => block.Block)));
        JsonElement hand = root.GetProperty("handLaid");
        (handLaidFrom, handLaid) = (Enum.Parse<BlockSide>(hand.GetProperty("arrival").GetString()!), [.. Strings(hand, "rows")!.Select(row => row.Split(' '))]);
    }

    /// <summary>What the game had asked for, and what came of it.</summary>
    internal sealed record Case(string Key, string Kind, string Reason, int Columns, int Rows, bool Inland, bool Capital, ulong Water, int FirstRow)
    {
        internal string Source { get; init; } = "";

        /// <summary>Whether its search ran out of tries on the way to this town.</summary>
        internal bool GaveUp { get; init; }
        internal BlockSide Arrival { get; init; }
        internal string Blocks { get; init; } = "";
        internal string Houses { get; init; } = "";
        internal string Swaps { get; init; } = "";

        internal bool Rural => Kind is not ("Port" or "Town");
        internal int Cells => Columns * Rows;
        internal ulong Identity { get; } = Hash(Key);
        internal ulong Draw(string purpose) => LaidBefore.Draw(Identity, purpose);
    }

    internal static IEnumerable<Case> Towns => File.ReadLines(Path.Combine(Folder, "towns.txt")).Select(line => line.Split('|')).Select(part => Read(part) with
    {
        Source = part[8], GaveUp = part[9].Length > 0, Arrival = Enum.Parse<BlockSide>(part[10]), Blocks = part[11], Houses = part[12],
    });

    internal static IEnumerable<Case> Swapped => File.ReadLines(Path.Combine(Folder, "swaps.txt")).Select(line => line.Split('|')).Select(part => Read(part) with { Swaps = part[8], Houses = part[9] });

    private static Case Read(string[] part) => new(part[0], part[1], part[2], part[3][0] - '0', part[3][2] - '0', part[4] == "inland", part[5].Length > 0, ulong.Parse(part[6], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        int.Parse(part[7], CultureInfo.InvariantCulture));

    /// <summary>The same town by Worlds: as it was laid by hand, or else by the rules.</summary>
    internal (BlockTown? Town, string Source, WhyNoTown? Why) Make(Case of, bool looksAhead = false)
    {
        if (of.Kind == "Port")
        {
            bool mirrored = !of.Capital && of.Draw("mirror") % 2 != 0;
            if (TownMaker.TryMake(ByHand(of, mirrored), out BlockTown? laid, out _)) return (laid, mirrored ? "port/mirrored" : "port", null);
        }
        return TownMaker.TryMake(ByRules(of) with { LooksAhead = looksAhead }, out BlockTown? town, out WhyNoTown? why) ? (town, "rules", null) : (null, "none", why);
    }

    private TownWish Wish(Case of) => new(of.Key, sets[of.Kind], [.. Enumerable.Range(0, of.Columns).SelectMany(column => Enumerable.Range(0, of.Rows).Select(row => new CellGround(new(column, row))))])
    {
        Draws = new Dice(of),
        Houses = at => [.. Suited(of, at).Select(key => houses[key])],
    };

    private TownWish ByHand(Case of, bool mirrored)
    {
        Dictionary<Cell, TurnedBlock> cells = [];
        for (int column = 0; column < of.Columns; column++)
            for (int row = 0; row < of.Rows; row++)
            {
                int from = row + of.FirstRow;
                (string block, Turning turning) = Parse(handLaid[mirrored ? handLaid.Length - 1 - from : from][column + handLaid[0].Length - of.Columns]);
                cells.Add(new(column, row), sets["Port"][block, mirrored ? new(-turning.Quarters, !turning.Mirrored) : turning]);
            }
        return Wish(of) with
        {
            Fixed = cells, Arrivals = [mirrored ? handLaidFrom == BlockSide.North ? BlockSide.South : BlockSide.North : handLaidFrom],
            Rules = [.. Always(of), new HowMany("office", 0, 1), new HowMany("role:market", (of.Columns - 1) * of.Rows >= 3 ? 1 : 0, (of.Columns - 1) * of.Rows >= 3 ? 1 : 0)],
        };
    }

    private static IEnumerable<TownRule> Always(Case of)
    {
        foreach (string service in Services) yield return new HowMany($"keeps:{service}", LeastKept(of, service), 1);
        if (of.Rural) yield break;
        yield return new HowMany("type:house", 2);
        if ((of.Columns - 1) * of.Rows >= 4) yield return new HowMany("role:houses", 1);
    }

    private static int LeastKept(Case of, string service) => of.Kind switch { "Port" or "Town" => 1, "TradingPost" => service == "provisioner" ? 1 : 0, _ => 0 };

    private TownWish ByRules(Case of)
    {
        int front = of.Columns - 1, land = of.Rural ? of.Cells : front * of.Rows;
        bool village = of.Kind == "Village", market = of.Rural ? village && of.Cells >= 3 && of.Draw("village-market") % 2 == 0 : land >= 3, yard = village && of.Cells >= 2;
        bool wantsMill = !of.Inland && of.Water != 0 && (of.Kind == "Town" || yard && of.Draw("village-mill") % 2 == 0);
        bool wantsOffice = of.Kind == "Town" || village && (of.Cells >= 3 || of.Reason == "Crossroads");
        HowMany mill = new("type:mill", 1, 1), office = new("office", 1, 1);
        List<RatherRule> rather = [];
        if (wantsOffice) rather.Add(new(office, new HowMany("office", 0, 0)));
        if (wantsMill) rather.Add(new(mill, new HowMany("type:mill", 0, 0)));
        BlockSide from = of.Draw("arrival") % 2 == 0 ? BlockSide.North : BlockSide.South;
        return Wish(of) with
        {
            Arrivals = [from, from == BlockSide.North ? BlockSide.South : BlockSide.North],
            Rather = rather,
            Rules =
            [
                .. Always(of), .. wantsOffice ? (TownRule[])[] : [new HowMany("office", 0, 0)], .. wantsMill ? (TownRule[])[] : [new HowMany("type:mill", 0, 0)],
                new HowMany("role:market", market ? 1 : 0, market ? 1 : 0), new HowMany("role:yard", yard ? 1 : 0, yard ? 1 : 0),
                new Waterside(of), new StillOwed(of, mill, office, market, yard, land),
                new Where("the market where one arrives", "role:market", (town, cell, block) => town.Behind(cell) == 0 && block[town.Arrival] == "street"),
                new Where("a yard with its mill", "role:yard", (town, _, block) => !town.Keeps(mill) || block.Count("type:mill") > 0),
                new Where("the inn near where one arrives", "keeps:inn", (town, cell, _) => town.Behind(cell) <= (of.Rows - 1) / 2),
                new Where("houses behind", "role:houses", (town, cell, _) => of.Rows == 1 || town.Behind(cell) > 0),
                new Where("gardens on the land side", "role:garden", (_, cell, _) => cell.Column == 0),
                new Where("the wheel in deep water", "type:mill", (_, cell, block) => TurnsInWater(of, cell, block)),
            ],
        };
    }

    /// <summary>Quays along the water and nowhere else, and no lane into it.</summary>
    private sealed class Waterside(Case of) : TownRule("quays along the water")
    {
        public override bool MayLie(TownShape town, Cell cell, TurnedBlock block)
        {
            bool front = cell.Column == of.Columns - 1, mill = block.Count("type:mill") > 0;
            foreach (BlockSide side in Enum.GetValues<BlockSide>())
                if (block[side] == "rim" || block[side] == "water" && !(front && side == BlockSide.East && (!of.Rural || !of.Inland && mill))) return false;
            if (of.Rural) return block.Count("role:quay") == 0 && !(front && !of.Inland && block[BlockSide.East] == "street");
            return front == block.Count("role:quay") > 0 && (!front || block[BlockSide.East] == "water");
        }
    }

    /// <summary>Its own way of looking ahead: as many cells have to be left as blocks are still owed. It counts each by itself, and so it misses a town now and then where one block would have served for two.</summary>
    private sealed class StillOwed(Case of, TownRule mill, TownRule office, bool market, bool yard, int land) : TownRule("room for what is still owed")
    {
        private static readonly string[] Keeps = [.. Services.Select(service => $"keeps:{service}")];
        private readonly int[] least = [.. Services.Select(service => LeastKept(of, service))];
        private readonly bool isVillage = of.Kind == "Village", houses = !of.Rural && land >= 4;

        public override bool MayLay(TownSoFar town, Cell cell, TurnedBlock block)
        {
            int front = of.Columns - 1, cells = land, frontCells = of.Rows;
            foreach ((Cell at, _) in town.Laid)
            {
                if (at.Column == front) frontCells--;
                if (of.Rural || at.Column != front) cells--;
            }
            int Kept(string word) => town.Count(word) + block.Count(word);
            bool owesMill = town.Shape.Keeps(mill) && Kept("type:mill") == 0, owesOffice = town.Shape.Keeps(office) && Kept("office") == 0;
            int owedOnLand = least[0] + least[1] + (market ? 1 : 0) + (houses ? 1 : 0);
            if (cell.Column == front && frontCells - 1 < (owesMill ? 1 : 0) + (owesOffice && !of.Rural && land <= owedOnLand ? 1 : 0)) return false;
            if (!of.Rural && cell.Column == front) return true;
            (int inns, int stores) = (Kept(Keeps[0]), Kept(Keeps[1]));
            int missing = (inns < least[0] ? 1 : 0) + (stores < least[1] ? 1 : 0), unserved = isVillage && inns + stores == 0 ? 1 : 0;
            return cells - 1 >= Math.Max(missing, unserved) + (market && Kept("role:market") == 0 ? 1 : 0) + (houses && Kept("role:houses") == 0 ? 1 : 0) + (yard && Kept("role:yard") == 0 ? 1 : 0) + (owesOffice ? 1 : 0);
        }

        public override bool Holds(TownSoFar town) => of.Kind != "Village" || Services.Sum(service => town.Count($"keeps:{service}")) > 0;
    }

    private bool TurnsInWater(Case of, Cell cell, TurnedBlock block)
    {
        foreach (Plot plot in block.Plots.Where(plot => plot.Words.Contains("type:mill")))
        {
            if (fits[(block.Block.Name, plot.Name)].Select(key => buildings[key].Axle).FirstOrDefault(axle => axle is not null) is not Vector2 axle) return false;
            // The wheel often turns right between two tiles, so this is worked out as the game does it, to the last digit.
            float yaw = MathF.Round((540 - plot.Yaw * 180 / MathF.PI) % 360) % 360 * MathF.PI / 180, across = plot.At.Y + (-axle.X * MathF.Sin(yaw) + axle.Y * MathF.Cos(yaw));
            int bit = cell.Row * 16 + Math.Clamp((int)(across / 2), 0, 15);
            if (bit >= 64 || (of.Water >> bit & 1) == 0) return false;
        }
        return true;
    }

    /// <summary>The buildings for a plot that suit this kind of town, and of those the ones that are nearest to how rich it is. Its middle is a step richer than the rest.</summary>
    private IEnumerable<string> Suited(Case of, PlotAt at)
    {
        string[] all = fits[(at.Block.Block.Name, at.Plot.Name)], suited = [.. all.Where(key => buildings[key].Kinds?.Contains(of.Kind) != false)];
        if (suited.Length == 0) suited = all;
        int rich = Math.Min(2, WealthOf(of) + (at.Block.Count("role:market") > 0 || at.Block.Count("keeps:inn") > 0 ? 1 : 0));
        int Far(string key) => buildings[key].Wealth?.Min(built => Math.Abs(Array.IndexOf(["Modest", "Comfortable", "Rich"], built) - rich)) ?? 0;
        int nearest = suited.Min(Far);
        return suited.Where(key => Far(key) == nearest);
    }

    private static int WealthOf(Case of)
    {
        bool OneIn(ulong count) => of.Draw("wealth") % count == 0;
        return of.Kind switch
        {
            _ when of.Capital => 2,
            "Port" => OneIn(3) ? 2 : 1,
            "Town" when of.Reason is "Confluence" or "BoatHead" or "LakeOutlet" => OneIn(4) ? 2 : 1,
            "Town" => OneIn(2) ? 0 : 1,
            "Village" or "Hamlet" => OneIn(3) ? 1 : 0,
            _ => 0,
        };
    }

    /// <summary>Its dice, and the quays first.</summary>
    private sealed class Dice(Case of) : TownDraws(of.Key)
    {
        public override IEnumerable<Cell> Order(TownShape shape) => shape.Cells.Select(one => one.Cell).OrderBy(cell => of.Rural || cell.Column < of.Columns - 1)
            .ThenBy(cell => of.Rural || cell.Column < of.Columns - 1 ? shape.Behind(cell) : cell.Row).ThenByDescending(cell => cell.Column);

        public override ulong Of(Cell cell, TurnedBlock block) => of.Draw($"cell/{cell.Column}/{cell.Row}/{Variant(block)}");
        public override ulong Of(Cell cell, Plot plot, TurnedBlock? swapped) => of.Draw($"fill/{cell.Column}/{cell.Row}/{plot.Name}{(swapped is null ? "" : $"/{Variant(swapped)}")}");
    }

    private static ulong Draw(ulong identity, string purpose)
    {
        ulong mixed = unchecked(identity + Hash(purpose) * 0x9E3779B97F4A7C15);
        mixed = unchecked((mixed ^ mixed >> 30) * 0xBF58476D1CE4E5B9);
        mixed = unchecked((mixed ^ mixed >> 27) * 0x94D049BB133111EB);
        return mixed ^ mixed >> 31;
    }

    private static ulong Hash(string text)
    {
        ulong hash = 0xCBF29CE484222325;
        foreach (char c in text) hash = unchecked((hash ^ c) * 0x100000001B3);
        return hash;
    }

    /// <summary>The game writes a turn in degrees the other way round, and f for a mirrored one.</summary>
    internal static string Variant(TurnedBlock block) => block.Turning == default ? block.Block.Name : $"{block.Block.Name}@{(4 - block.Turning.Quarters) % 4 * 90}{(block.Turning.Mirrored ? "f" : "")}";

    internal static (string Block, Turning Turning) Parse(string variant) => variant.Split('@') is [string block, string turn] ? (block, TurningOf(turn)) : (variant, default);

    private static Turning TurningOf(string text) => new(-int.Parse(text.TrimEnd('f'), CultureInfo.InvariantCulture) / 90, text.EndsWith('f'));

    /// <summary>In the game a house at 0 looks south, and turns the other way round.</summary>
    private static float YawOf(float degrees) => MathF.PI - degrees * MathF.PI / 180;

    private static Vector2 EndOf(BlockSide side) => side switch { BlockSide.North => new(16, 0), BlockSide.East => new(32, 16), BlockSide.South => new(16, 32), _ => new(0, 16) };

    private static string[]? Strings(JsonElement of, string name) => of.GetProperty(name) is { ValueKind: JsonValueKind.Array } list ? [.. list.EnumerateArray().Select(one => one.GetString()!)] : null;
}
