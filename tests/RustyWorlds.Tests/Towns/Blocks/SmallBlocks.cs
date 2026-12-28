using System.Numerics;
using RustyWorlds.Towns;
using RustyWorlds.Towns.Blocks;

namespace RustyWorlds.Tests.Towns.Blocks;

/// <summary>Eight plain blocks of sixteen metres, a few houses, and any number of wishes made of them.</summary>
internal static class SmallBlocks
{
    internal const float Long = 16;
    internal static readonly GoodFor Bed = new("sleep", "home"), Counter = new("work"), Sits = new("sit"), Watch = new("watch");

    private static readonly Plot West = new("west", new(3.1f, 8), MathF.PI / 2, new(9, 5)) { Words = ["home"] }, East = new("east", new(12.9f, 8), -MathF.PI / 2, new(9, 5)) { Words = ["home"] };

    internal static readonly Block[] All =
    [
        Lane("lane", "street", "open", "street", "open", [North, South]) with { Plots = [West, East] },
        Lane("shop lane", "street", "open", "street", "open", [North, South]) with { Plots = [West, East with { Words = ["shop"] }] },
        Lane("corner", "street", "street", "open", "open", [North, new(8, 8), new(16, 8)]) with { Plots = [West, new("south", new(9, 13.1f), 0, new(5, 5)) { Words = ["home"] }] },
        Lane("tee", "street", "street", "street", "open", [North, South], [new(8, 8), new(16, 8)]) with { Plots = [West] },
        Lane("inn", "street", "street", "street", "open", [North, South], [new(8, 8), new(16, 8)]) with { Plots = [West with { Words = ["inn"] }] },
        Lane("square", "street", "street", "street", "street", [North, South], [new(0, 8), new(16, 8)]) with { Words = ["market"], Spots = [new("well", Sits, new(5, 0, 5), 2) { Rest = new(Posture.Sits, new(4.4f, .5f, 5), 1) }] },
        Lane("end", "street", "open", "open", "open", [North, new(8, 9)]) with { Plots = [new("south", new(8, 13.2f), 0, new(9, 5)) { Words = ["home"] }] },
        new("green", "open", "open", "open", "open") { Words = ["green"], Spots = [new("bench", Sits, new(8, 0, 8))], Ground = ["ab", "cd"] },
    ];

    internal static readonly BlockSet Set = new(Long, ["street"], All);

    // The door of the second is beside the middle, and the third is smaller.
    private static readonly HousePlan[] Homes = [Home("gable", 8, 5), Home("long", 9, 4.5f) with { Doors = [new("door", new(2.5f, 0, 2.95f))] }, Home("hut", 5, 4)];
    private static readonly HousePlan Inn = Home("inn", 9, 5) with { Kind = "inn", Spots = [new("bed", Bed, new(-2, 0, -1)) { Rest = new(Posture.Lies, new(-3, .5f, -1), .5f) }, new("bar", Counter, new(1, 0, 0))] }, Shop = Home("shop", 7, 5) with { Kind = "shop", Spots = [new("counter", Counter, new(0, 0, 1))] };

    internal static IReadOnlyList<HousePlan> Houses(PlotAt at) => at.Plot.Words.Contains("inn") ? [Inn] : at.Plot.Words.Contains("shop") ? [Shop] : [.. Homes.Where(house => house.Size.X <= at.Plot.Size.X)];

    internal static readonly WallPlan Wall = new("wall", 6, 2, 4, 3, 3.5f) { Spots = [new("watch", Watch, new(3, 4, 0)) { Rest = new(Posture.Sits, new(3, 4.5f, -1), .3f) }] };

    /// <summary>A town of so many blocks.</summary>
    internal static TownWish Wish(string name, int columns, int rows, params TownRule[] rules) => new(name, Set, [.. Cells(columns, rows)]) { Houses = Houses, Rules = rules };

    internal static IEnumerable<CellGround> Cells(int columns, int rows) => Enumerable.Range(0, rows).SelectMany(row => Enumerable.Range(0, columns).Select(column => new CellGround(new(column, row))));

    internal static BlockTown Made(TownWish wish) => TownMaker.TryMake(wish, out BlockTown? town, out WhyNoTown? why) ? town : throw new InvalidOperationException(why.Says);

    /// <summary>The town as those who ask about towns have it.</summary>
    internal static Town Ask(BlockTown town)
    {
        BlockTowns source = new(_ => throw new InvalidOperationException("Nobody asked for another town."));
        source.Add(town);
        return new RustyWorlds.Towns.Towns(source, new Nothing())[town.Name];
    }

    private static Vector2 North => new(8, 0);
    private static Vector2 South => new(8, 16);

    private static Block Lane(string name, string north, string east, string south, string west, params Vector2[][] lines) =>
        new(name, north, east, south, west) { Streets = [.. lines.Select((line, i) => new BlockStreet($"street {i + 1}", line, 4))] };

    private static HousePlan Home(string name, float wide, float deep) => new(name, "home", new(wide, deep), 4) { Spots = [new("bed", Bed, new(0, 0, -1))] };

    internal sealed class Nothing : ITownRules;
}
