using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace RustyWorlds.Towns.Blocks;

/// <summary>Why there is no town. What isn't known yet is found out when it is first asked, and that can take as long as the search did.</summary>
public sealed class WhyNoTown
{
    private readonly Lazy<IReadOnlyList<TownRule>> without;
    private readonly Lazy<string> says;

    internal WhyNoTown(bool gaveUp, IReadOnlyDictionary<Cell, TurnedBlock> closest, Cell? stuck, Func<IReadOnlyList<TownRule>> without, Func<WhyNoTown, string> says)
    {
        (GaveUp, Closest, Stuck, this.without) = (gaveUp, closest, stuck, new(without));
        this.says = new(() => says(this));
    }

    /// <summary>The rules of which it is enough to leave out one, whichever it is, and there would be a town. Empty when no single one is to blame.</summary>
    public IReadOnlyList<TownRule> Without => without.Value;

    /// <summary>Whether the search ran out of tries (<see cref="TownWish.Tries"/>). If not, everything was tried, and there is no such town.</summary>
    public bool GaveUp { get; }

    /// <summary>What lay when it had got furthest.</summary>
    public IReadOnlyDictionary<Cell, TurnedBlock> Closest { get; }

    /// <summary>The cell for which there was no block then, or null when every cell had one and the town still was no good. <see cref="Says"/> tells what was wrong with it.</summary>
    public Cell? Stuck { get; }

    /// <summary>All of it in words.</summary>
    public string Says => says.Value;

    public override string ToString() => Says;
}

/// <summary>
/// Makes up a town from blocks that somebody drew by hand. They are laid side by side until all their sides match, every street is reached from where one arrives and the game's rules are kept. Then each
/// plot gets a house, and the town a wall if it wants one. The same wish always comes to the same town.
/// </summary>
public static class TownMaker
{
    /// <summary>The most rules that a game can rather keep, because each doubles how often is searched.</summary>
    private const int MostRather = 6;

    /// <summary>Makes a town, or says why there is none. It can take a while for a large town and may run on any thread.</summary>
    /// <param name="wish">What the game wants.</param>
    /// <param name="town">The town.</param>
    /// <param name="why">Why there is none.</param>
    public static bool TryMake(TownWish wish, [NotNullWhen(true)] out BlockTown? town, [NotNullWhen(false)] out WhyNoTown? why)
    {
        ArgumentNullException.ThrowIfNull(wish);
        Look(wish);
        TownDraws draws = wish.Draws ?? new(wish.Name);
        (town, why) = (null, null);
        Search? best = null;
        bool gaveUp = false;
        for (int without = 0; without < 1 << wish.Rather.Count; without++)
            foreach (BlockSide arrival in wish.Arrivals)
            {
                Search search = SearchFor(wish, arrival, draws, without, null);
                if (search.Run(wish.Tries) is TurnedBlock[] blocks)
                {
                    town = new BlockTown(wish, search.Shape, draws, blocks, [.. wish.Rather.Where((_, i) => (without >> i & 1) != 0).Select(rather => rather.Rule)]);
                    return true;
                }
                gaveUp |= search.GaveUp;
                if (best is null || search.Furthest.Count > best.Furthest.Count) best = search;
            }
        why = Explain(wish, draws, best!, gaveUp);
        return false;
    }

    private static Search SearchFor(TownWish wish, BlockSide arrival, TownDraws draws, int without, TownRule? leftOut)
    {
        List<TownRule> rules = [.. wish.Rules.Where(rule => rule != leftOut)];
        for (int i = 0; i < wish.Rather.Count; i++)
            if (((without >> i & 1) == 0 ? wish.Rather[i].Rule : wish.Rather[i].Otherwise) is TownRule rule) rules.Add(rule);
        return new Search(wish, new TownShape(wish, arrival, [.. rules]), rules, draws);
    }

    private static WhyNoTown Explain(TownWish wish, TownDraws draws, Search best, bool gaveUp)
    {
        // With one rule less there may be a town. That names the one to blame better than any count of refusals.
        IReadOnlyList<TownRule> Blamed() => [.. wish.Rules.Where(rule => wish.Arrivals.Any(arrival => SearchFor(wish with { LooksAhead = true }, arrival, draws, (1 << wish.Rather.Count) - 1, rule).Run(wish.Tries / 10) is not null))];
        IReadOnlyDictionary<Cell, TurnedBlock> closest = best.Furthest;
        (Cell? stuck, IReadOnlyList<(string Why, int Many)> kept) = best.Stuck();
        return new(gaveUp, closest, stuck, Blamed, Say);

        string Say(WhyNoTown why)
        {
            StringBuilder says = new($"There is no town '{wish.Name}' {(gaveUp ? $"within {wish.Tries} tries" : "with these blocks and rules")}.");
            if (why.Without.Count > 0) says.Append($" There would be one without {string.Join(", or without ", why.Without.Select(rule => $"'{rule.Says}'"))}.");
            if (best.Hopeless is not null) return says.Append($" {best.Hopeless}").ToString();
            says.Append(stuck is null ? $" Every cell got a block, but that {best.Whole}." : $" It got to {closest.Count} of {wish.Cells.Count} blocks, and none could be laid at {stuck}.");
            if (stuck is not null) says.Append(kept.Count == 0 ? " None has the sides for it." : $" Of those that have the sides for it, {string.Join(", ", kept.Take(4).Select(one => $"{one.Many} {one.Why}"))}.");
            return says.ToString();
        }
    }

    private static void Look(TownWish wish)
    {
        if (wish.Cells.Count == 0) throw Wrong("it has no cells");
        if (wish.Cells.GroupBy(one => one.Cell).FirstOrDefault(same => same.Count() > 1) is { Key: Cell twice }) throw Wrong($"it has the cell {twice} twice");
        if (wish.Cells.Any(one => !float.IsFinite(one.Height))) throw Wrong("a cell has no height");
        if (wish.Arrivals.Count == 0) throw Wrong("it says no side from which one arrives");
        if (wish.Rather.Count > MostRather) throw Wrong($"it has {wish.Rather.Count} rules that it would rather keep, and {MostRather} are the most");
        foreach ((Cell cell, TurnedBlock block) in wish.Fixed)
        {
            if (!wish.Cells.Any(one => one.Cell == cell)) throw Wrong($"a block is laid by hand at {cell}, where it has no cell");
            if (wish.Blocks.Find(block.Block.Name, block.Turning) != block) throw Wrong($"the block '{block}' that is laid by hand at {cell} isn't one of its blocks");
        }
        if (wish.Wall is not WallPlan wall) return;
        if (!(wall.Thick > 0 && wall.Strip >= wall.Thick && wall.Height > 0 && wall.GateWidth > 0 && wall.GateWidth < wish.Blocks.Side)) throw Wrong("its wall doesn't stand on its strip, or has no height or gate");
        Cell[] inside = [.. wish.Cells.Where(one => !one.Outside).Select(one => one.Cell)];
        if (inside.Length == 0) throw Wrong("nothing lies within its wall");
        (int west, int east, int north, int south) = (inside.Min(cell => cell.Column), inside.Max(cell => cell.Column), inside.Min(cell => cell.Row), inside.Max(cell => cell.Row));
        foreach (CellGround one in wish.Cells)
            if (one.Outside && one.Cell.Column >= west && one.Cell.Column <= east && one.Cell.Row >= north && one.Cell.Row <= south) throw Wrong($"the cell {one.Cell} is said to lie outside the wall, and lies between those within");

        ArgumentException Wrong(string says) => new($"The town '{wish.Name}' can't be made: {says}.", nameof(wish));
    }
}
