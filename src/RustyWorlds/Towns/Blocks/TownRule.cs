namespace RustyWorlds.Towns.Blocks;

/// <summary>What is settled about a town before the first block lies.</summary>
public sealed class TownShape
{
    private readonly Dictionary<Cell, CellGround> cells;
    private readonly HashSet<TownRule> kept;

    internal TownShape(TownWish wish, BlockSide arrival, HashSet<TownRule> kept)
    {
        (Name, Cells, Arrival, this.kept) = (wish.Name, wish.Cells, arrival, kept);
        cells = wish.Cells.ToDictionary(cell => cell.Cell);
        (Least, Most) = (new(wish.Cells.Min(one => one.Cell.Column), wish.Cells.Min(one => one.Cell.Row)), new(wish.Cells.Max(one => one.Cell.Column), wish.Cells.Max(one => one.Cell.Row)));
    }

    /// <summary>The town's name.</summary>
    public string Name { get; }

    /// <summary>The cells that get a block.</summary>
    public IReadOnlyList<CellGround> Cells { get; }

    /// <summary>The side from which one arrives.</summary>
    public BlockSide Arrival { get; }

    /// <summary>The lowest column and row of all, and the highest.</summary>
    public Cell Least { get; }
    public Cell Most { get; }

    /// <summary>What the ground of a cell is like, or null when it gets no block.</summary>
    public CellGround? this[Cell cell] => cells.TryGetValue(cell, out CellGround ground) ? ground : null;

    /// <summary>How many rows or columns a cell lies behind the side from which one arrives.</summary>
    public int Behind(Cell cell) => Arrival switch
    {
        BlockSide.North => cell.Row - Least.Row,
        BlockSide.East => Most.Column - cell.Column,
        BlockSide.South => Most.Row - cell.Row,
        _ => cell.Column - Least.Column,
    };

    /// <summary>Whether a rule counts this time. One that the game would rather keep may have been given up (<see cref="TownWish.Rather"/>).</summary>
    public bool Keeps(TownRule rule) => kept.Contains(rule);
}

/// <summary>A town that is being laid, as far as it has got. It is only good while a rule is asked.</summary>
public abstract class TownSoFar
{
    public abstract TownShape Shape { get; }

    /// <summary>The block that lies in a cell, or null while none does.</summary>
    public abstract TurnedBlock? this[Cell cell] { get; }

    /// <summary>Everything that lies so far.</summary>
    public abstract IEnumerable<(Cell Cell, TurnedBlock Block)> Laid { get; }

    /// <summary>How many of the words of all these blocks and their plots are this one.</summary>
    public abstract int Count(string word);

    /// <summary>Whether the game has laid this one itself.</summary>
    public abstract bool IsFixed(Cell cell);
}

/// <summary>
/// Something a town has to have, or mustn't. Worlds knows a few sorts (<see cref="HowMany"/>, <see cref="Where"/>, <see cref="OnlyIf"/>, <see cref="WaysOut"/>), and a game can write its own. A rule
/// goes by what it is given and by nothing that changes, or the same town comes out differently the next time.
/// </summary>
/// <param name="says">What it wants, in words. That is what stands there when a town can't be made for it.</param>
public abstract class TownRule(string says)
{
    /// <summary>What it wants, in words.</summary>
    public string Says { get; } = says;

    /// <summary>
    /// Whether a block may lie in a cell at all, whatever else lies there. It is asked once for each, before anything is laid, so the more is said here the sooner a town is found. A block that the game
    /// has laid itself may lie where it is, and nobody asks.
    /// </summary>
    public virtual bool MayLie(TownShape town, Cell cell, TurnedBlock block) => true;

    /// <summary>Whether a block may be laid in a cell next, with what lies so far. It is asked very often.</summary>
    public virtual bool MayLay(TownSoFar town, Cell cell, TurnedBlock block) => true;

    /// <summary>Whether the finished town is as it should be.</summary>
    public virtual bool Holds(TownSoFar town) => true;

    public override string ToString() => Says;
}

/// <summary>How many there are of something: exactly one inn, at most one market.</summary>
/// <param name="word">A word of the blocks or their plots.</param>
/// <param name="least">How many there have to be.</param>
/// <param name="most">How many there may be.</param>
public sealed class HowMany(string word, int least, int most = int.MaxValue) : TownRule(least == most ? $"exactly {least} '{word}'" : most == int.MaxValue ? $"at least {least} '{word}'" : least == 0 ? $"at most {most} '{word}'" : $"{least} to {most} '{word}'")
{
    public string Word => word;
    public int Least { get; } = least;
    public int Most { get; } = most >= least ? most : throw new ArgumentException($"There can't be at least {least} and at most {most}.", nameof(most));

    public override bool MayLie(TownShape town, Cell cell, TurnedBlock block) => block.Count(word) <= Most;
    public override bool MayLay(TownSoFar town, Cell cell, TurnedBlock block) => block.Count(word) is not (> 0 and int its) || town.Count(word) + its <= Most;
    public override bool Holds(TownSoFar town) => town.Count(word) is int many && many >= Least && many <= Most;
}

/// <summary>Where something may lie: the market where one arrives, gardens at the back, a mill where the water is deep enough for its wheel.</summary>
/// <param name="says">The same in words.</param>
/// <param name="word">A word of the blocks or their plots.</param>
/// <param name="there">Whether a block with that word may lie in a cell.</param>
public sealed class Where(string says, string word, Func<TownShape, Cell, TurnedBlock, bool> there) : TownRule(says)
{
    public override bool MayLie(TownShape town, Cell cell, TurnedBlock block) => block.Count(word) == 0 || there(town, cell, block);
}

/// <summary>What there is only in some towns: a market only in one of three blocks or more.</summary>
/// <param name="says">The same in words.</param>
/// <param name="word">A word of the blocks or their plots.</param>
/// <param name="when">Whether this town may have it.</param>
public sealed class OnlyIf(string says, string word, Func<TownShape, bool> when) : TownRule(says)
{
    public override bool MayLie(TownShape town, Cell cell, TurnedBlock block) => block.Count(word) == 0 || when(town);
}

/// <summary>How many streets lead out of the town. In a town with a wall each of them has a gate.</summary>
/// <param name="least">How many there have to be. One there always has to be, on the side from which one arrives.</param>
/// <param name="most">How many there may be.</param>
public sealed class WaysOut(int least, int most) : TownRule(least == most ? $"exactly {least} streets that lead out" : $"{least} to {most} streets that lead out")
{
    public override bool MayLie(TownShape town, Cell cell, TurnedBlock block) => Of(town, cell, block) <= most;

    public override bool MayLay(TownSoFar town, Cell cell, TurnedBlock block)
    {
        int its = Of(town.Shape, cell, block);
        if (its == 0) return true;
        foreach ((Cell at, TurnedBlock lies) in town.Laid) its += Of(town.Shape, at, lies);
        return its <= most;
    }

    public override bool Holds(TownSoFar town)
    {
        int all = town.Laid.Sum(one => Of(town.Shape, one.Cell, one.Block));
        return all >= least && all <= most;
    }

    internal static int Of(TownShape town, Cell cell, TurnedBlock block)
    {
        int many = 0;
        for (int side = 0; side < 4; side++)
            if (block.IsStreet[side] && town[cell.Beside((BlockSide)side)] is null) many++;
        return many;
    }

    internal int Least => least;
}
