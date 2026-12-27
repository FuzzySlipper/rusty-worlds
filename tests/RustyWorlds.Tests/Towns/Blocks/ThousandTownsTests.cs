using System.Diagnostics;
using RustyWorlds.Towns;
using RustyWorlds.Towns.Blocks;
using Xunit.Abstractions;
using static RustyWorlds.Tests.Towns.Blocks.SmallBlocks;

namespace RustyWorlds.Tests.Towns.Blocks;

/// <summary>Many towns of all shapes, on level ground and on hills, with and without a wall. Nothing may be wrong with any of them, and where there is none it says why.</summary>
public sealed class ThousandTownsTests(ITestOutputHelper output)
{
    [Fact]
    public void Nothing_is_wrong_with_a_thousand_towns_and_each_that_can_t_be_made_says_why()
    {
        List<string> wrong = [];
        List<WhyNoTown> none = [];
        (int made, int walled, int climbing, int outside) = (0, 0, 0, 0);
        double making = 0, slowest = 0;
        for (int i = 0; i < 1000; i++)
        {
            TownWish wish = Any(i);
            long from = Stopwatch.GetTimestamp();
            bool isMade = TownMaker.TryMake(wish, out BlockTown? town, out WhyNoTown? why);
            double took = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            (making, slowest) = (making + took, Math.Max(slowest, took));
            if (!isMade)
            {
                none.Add(why!);
                continue;
            }
            made++;
            if (wish.Wall is not null) walled++;
            if (town!.Steps.Count > 0) climbing++;
            if (wish.Cells.Any(one => one.Outside)) outside++;
            wrong.AddRange(TownFaults.Of(Ask(town)).Select(fault => $"{wish.Name}: {fault.Says} at {fault.At}"));
            wrong.AddRange(CutOff(town).Select(street => $"{wish.Name}: no street leads to '{street}'"));
            wrong.AddRange(wish.Rules.OfType<HowMany>().Where(rule => wish.Cells.Sum(one => town[one.Cell].Count(rule.Word)) is int many && (many < rule.Least || many > rule.Most)).Select(rule => $"{wish.Name}: not {rule}"));
        }
        output.WriteLine($"{made} made, {walled} with a wall, {climbing} with steps, {outside} with blocks outside; {none.Count} not, {none.Count(why => why.GaveUp)} given up. {making / 1000:0.00} ms each, {slowest:0} ms the slowest.");
        foreach (WhyNoTown why in none.Take(6)) output.WriteLine(why.Says);
        Assert.True(wrong.Count == 0, $"{wrong.Count}\n{string.Join('\n', wrong.Take(20))}");
        Assert.True(made > 970 && walled > 450 && climbing > 400 && outside > 100 && none.Count == 25, $"{made} {walled} {climbing} {outside} {none.Count}");
        Assert.All(none, why => Assert.True(why.Says.Length > 40 && (why.Stuck is not null || why.Without.Count > 0), why.Says));
    }

    /// <summary>A town that follows from its number: from one block to five by six, some with corners missing.</summary>
    internal static TownWish Any(int i)
    {
        Random dice = new(i);
        (int columns, int rows) = (dice.Next(1, 6), dice.Next(1, 7));
        bool hasWall = i % 2 == 0;
        (double right, double down) = (dice.NextDouble() * 1.6 - .8, dice.NextDouble() * 1.6 - .8);
        bool isHilly = dice.Next(2) == 0;
        List<CellGround> cells = [.. Cells(columns, rows).Select(one => one with { Height = isHilly ? MathF.Round((float)(one.Cell.Column * right + one.Cell.Row * down) * 2) / 2 : 0 })];
        // A corner or two is missing, but what is left hangs together.
        if (columns > 2 && rows > 2)
            foreach (Cell corner in (Cell[])[new(0, 0), new(columns - 1, rows - 1)])
                if (dice.Next(3) == 0) cells.RemoveAll(one => one.Cell == corner);
        if (hasWall && rows > 1 && dice.Next(3) == 0) cells.AddRange(Enumerable.Range(0, dice.Next(1, 3)).Select(more => new CellGround(new(columns / 2, rows + more), cells.First(one => one.Cell == new Cell(columns / 2, rows - 1)).Height, true)));
        int many = cells.Count;
        // Now and then it wants what can't be.
        TownRule[] impossible = i % 40 != 7 ? [] : (i / 40 % 4) switch
        {
            0 => [new HowMany("inn", many + 1)],
            1 => [new HowMany("shop", 1), new OnlyIf("no shops here", "shop", _ => false)],
            2 => [new WaysOut(4 * many + 1, 4 * many + 1)],
            _ => [new HowMany("green", many)],
        };
        return new TownWish($"town {i}", Set, cells)
        {
            Houses = Houses, Wall = hasWall ? Wall : null, Arrivals = i % 3 == 0 ? [BlockSide.South, BlockSide.North] : Enum.GetValues<BlockSide>(), Climbs = 1, Yaw = i, Middle = new(100, 20, -50),
            Rules =
            [
                new HowMany("inn", many >= 3 ? 1 : 0, i % 40 == 7 ? int.MaxValue : 1), new HowMany("shop", many >= 6 ? 2 : 0, 4), new HowMany("green", 0, 1 + many / 4),
                new HowMany("market", many >= 9 ? 1 : 0, 1), new HowMany("home", 1), new WaysOut(many > 4 ? 2 : 1, 4),
                new Where("the market not at the edge", "market", (town, cell, _) => town.Behind(cell) > 0 || many < 9), .. impossible,
            ],
        };
    }

    /// <summary>The streets to which no other leads, from the first way in along the places where they meet.</summary>
    internal static IEnumerable<string> CutOff(BlockTown town)
    {
        ILookup<string, string> next = town.Plan.Meetings.SelectMany(one => (((string, string)[])[(one.Street, one.With), (one.With, one.Street)])).ToLookup(one => one.Item1, one => one.Item2);
        HashSet<string> reached = [town.Plan.WaysIn[0].Name];
        Queue<string> open = new(reached);
        while (open.TryDequeue(out string? at))
            foreach (string other in next[at])
                if (reached.Add(other)) open.Enqueue(other);
        return town.Plan.Streets.Select(street => street.Name).Concat(town.Plan.WaysIn.Select(way => way.Name)).Where(name => !reached.Contains(name));
    }
}
