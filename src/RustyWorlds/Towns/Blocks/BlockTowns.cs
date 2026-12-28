namespace RustyWorlds.Towns.Blocks;

/// <summary>
/// Towns that are made up from blocks, as whoever asks about a town hears of them. Each is made when somebody first asks. A game that has towns of other kinds too asks this one from its own <see cref="ITownSource"/>.
/// </summary>
/// <param name="wishes">What the game wants of a town, by its name.</param>
/// <param name="swaps">What has been swapped in a town before, as from a save.</param>
public sealed class BlockTowns(Func<string, TownWish> wishes, Func<string, IEnumerable<BlockSwap>>? swaps = null) : ITownSource
{
    private readonly Dictionary<string, BlockTown> made = new(StringComparer.Ordinal);

    /// <summary>A town. Where none can be made this throws and says why, so a game that isn't sure asks <see cref="TownMaker"/> beforehand.</summary>
    public BlockTown this[string town]
    {
        get
        {
            if (made.TryGetValue(town, out BlockTown? known)) return known;
            if (!TownMaker.TryMake(wishes(town), out BlockTown? next, out WhyNoTown? why)) throw new InvalidOperationException(why.Says);
            if (swaps is not null) next = next.With(swaps(town));
            made.Add(town, next);
            return next;
        }
    }

    /// <summary>A town that the game has had made already, such as on another thread. Nobody may have asked about it yet.</summary>
    public void Add(BlockTown town)
    {
        ArgumentNullException.ThrowIfNull(town);
        if (!made.TryAdd(town.Name, town)) throw new InvalidOperationException($"'{town.Name}' is there already.");
    }

    /// <summary>Swaps blocks in a town, besides those that have been swapped already. Say what comes back to the town (<see cref="Town.Say"/>).</summary>
    public MadeAnew Swap(string town, params IEnumerable<BlockSwap> more)
    {
        BlockTown before = this[town];
        made[town] = before.With([.. before.Swaps, .. more]);
        return made[town].Since(before);
    }

    public IReadOnlyList<Building> Buildings(string town) => this[town].Buildings;
    public TownPlan? Plan(string town) => this[town].Plan;
    public IReadOnlyList<TownSpot>? Spots(string town, int building) => this[town].Spots(building);
}
