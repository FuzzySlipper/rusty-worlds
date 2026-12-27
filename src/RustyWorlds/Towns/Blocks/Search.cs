namespace RustyWorlds.Towns.Blocks;

/// <summary>Lays blocks side by side until everything fits. It takes the cells in order, tries the blocks for each by their draw, and goes back when none is left.</summary>
internal sealed class Search : TownSoFar
{
    /// <summary>After so many tries it begins again with the blocks in another order, and each time it goes on for longer. A search that had bad luck early is often through at once the next time.</summary>
    private const int First = 2000;

    private const string NoWay = "would have something to visit where no way leads", TooSteep = "would have a street where the next block lies too much higher or lower",
        ComesApart = "would have a street that goes up where another one meets it, or that has no room to get up";

    private readonly TownWish wish;
    private readonly TownRule[] rules;
    private readonly IReadOnlyList<TurnedBlock> library;
    private readonly Dictionary<Cell, int> indices = [];
    private readonly Cell[] cells;
    private readonly int[] order;

    // For each cell the one beside it on each side, or -1, and what may lie there: the blocks by their draw, and their sides without those that are there twice.
    private readonly int[,] beside;
    private readonly int[][] mayLie;
    private readonly ulong[][] draw;

    // Cells with the same number lie so level beside each other that one simply walks from one to the next.
    private readonly int[] level;
    private readonly int[][][] sides;

    // For each rule that wants a number of something: the most that each cell can add, and whether one block can serve it and another one.
    private readonly (TownRule Rule, int Least, int[] AtMost, int Best)[] wanted;
    private readonly bool[,] shares;

    private readonly TurnedBlock?[] laid;
    private readonly int[] counts;
    private readonly int[] root;
    private readonly bool[] arrives;

    // Which sides of a block one gets to from which, where its streets climb: for the block and how much higher the ground lies beyond each side.
    private readonly Dictionary<(int Block, float North, float East, float South, float West), int[]?> climbing = [];
    private readonly int[]?[] joined;

    // Whether any block that may lie in a cell has a street on that side.
    private readonly bool[,] leads;
    private TurnedBlock?[] furthest;
    private int reached = -1;

    // Which of the joined streets is the town's, or -1 as long as none lies.
    private int network = -1;

    internal Search(TownWish wish, TownShape shape, IEnumerable<TownRule> rules, TownDraws draws)
    {
        (this.wish, Shape, this.rules, library) = (wish, shape, [.. rules], wish.Blocks.Turned);
        cells = [.. wish.Cells.Select(one => one.Cell)];
        for (int i = 0; i < cells.Length; i++) indices.Add(cells[i], i);
        order = [.. draws.Order(shape).Select(cell => indices[cell])];
        if (order.Length != cells.Length || order.Distinct().Count() != cells.Length) throw new ArgumentException("The order has to have each cell once.", nameof(draws));
        beside = new int[cells.Length, 4];
        for (int i = 0; i < cells.Length; i++)
            for (int side = 0; side < 4; side++) beside[i, side] = indices.GetValueOrDefault(cells[i].Beside((BlockSide)side), -1);
        level = Levels();
        mayLie = [.. cells.Select((cell, i) => wish.Fixed.TryGetValue(cell, out TurnedBlock? own) ? [own.Index] : library.Where(block => Bars(i, block) is null)
            .Select(block => block.Index).ToArray())];
        draw = [.. mayLie.Select((blocks, i) => blocks.Select(block => blocks.Length > 1 ? draws.Of(cells[i], library[block]) : 0).ToArray())];
        for (int i = 0; i < cells.Length; i++) Array.Sort([.. draw[i]], mayLie[i]);
        sides = [.. mayLie.Select(blocks => blocks.Select(block => library[block].Kinds).DistinctBy(kinds => (kinds[0], kinds[1], kinds[2], kinds[3])).ToArray())];
        (laid, furthest, counts) = (new TurnedBlock?[cells.Length], new TurnedBlock?[cells.Length], new int[wish.Blocks.Words.Count]);
        joined = new int[cells.Length][];
        (root, arrives, leads) = (new int[cells.Length * 4], new bool[cells.Length * 4], new bool[cells.Length, 4]);
        for (int i = 0; i < cells.Length; i++)
            for (int side = 0; side < 4; side++) leads[i, side] = mayLie[i].Any(block => library[block].IsStreet[side]);

        List<(TownRule, int, int[], int)> all = [];
        List<Func<Cell, TurnedBlock, int>> adds = [];
        foreach (TownRule rule in this.rules)
        {
            (int least, Func<Cell, TurnedBlock, int>? add) = rule switch
            {
                HowMany many => (many.Least, (Func<Cell, TurnedBlock, int>)((_, block) => block.Count(many.Word))),
                WaysOut ways => (ways.Least, (cell, block) => WaysOut.Of(shape, cell, block)),
                _ => (0, null),
            };
            if (least <= 0 || !wish.LooksAhead) continue;
            int[] atMost = [.. mayLie.Select((blocks, i) => blocks.Select(block => add!(cells[i], library[block])).DefaultIfEmpty(0).Max())];
            all.Add((rule, least, atMost, atMost.Max()));
            adds.Add(add!);
        }
        wanted = [.. all];
        shares = new bool[wanted.Length, wanted.Length];
        for (int one = 0; one < wanted.Length; one++)
            for (int other = 0; other < one; other++)
                shares[one, other] = shares[other, one] = mayLie.Select((blocks, i) => blocks.Any(block => adds[one](cells[i], library[block]) > 0 && adds[other](cells[i], library[block]) > 0)).Any(any => any);
    }

    public override TownShape Shape { get; }
    public override TurnedBlock? this[Cell cell] => indices.TryGetValue(cell, out int index) ? laid[index] : null;
    public override IEnumerable<(Cell, TurnedBlock)> Laid
    {
        get
        {
            for (int i = 0; i < cells.Length; i++)
                if (laid[i] is TurnedBlock block) yield return (cells[i], block);
        }
    }

    public override int Count(string word) => wish.Blocks.Words.TryGetValue(word, out int index) ? counts[index] : 0;
    public override bool IsFixed(Cell cell) => wish.Fixed.ContainsKey(cell);

    /// <summary>How many blocks have been tried.</summary>
    internal int Tried { get; private set; }

    /// <summary>Whether it was given up before everything was tried.</summary>
    internal bool GaveUp { get; private set; }

    /// <summary>What was wrong before anything lay, if something was.</summary>
    internal string? Hopeless { get; private set; }

    /// <summary>What was wrong when for the first time every cell had a block, or null when it never got that far.</summary>
    internal string? Whole { get; private set; }

    /// <summary>What lay when it had got furthest.</summary>
    internal IReadOnlyDictionary<Cell, TurnedBlock> Furthest
    {
        get
        {
            Dictionary<Cell, TurnedBlock> lay = [];
            for (int i = 0; i < cells.Length; i++)
                if (furthest[i] is TurnedBlock block) lay.Add(cells[i], block);
            return lay;
        }
    }

    /// <summary>The block for each cell of the wish, in its order, or null when there is no such town.</summary>
    internal TurnedBlock[]? Run(int tries)
    {
        for (int i = 0; i < cells.Length; i++)
            if (mayLie[i].Length == 0) Hopeless = $"No block may lie at {cells[i]}.";
            else if (wish.Fixed.TryGetValue(cells[i], out TurnedBlock? own) && WhyNotLevel(i, own) is string steep) Hopeless = $"The block '{own}' that is laid by hand at {cells[i]} {steep}.";
        if (wish.LooksAhead && WhatIsMissing() is TownRule rule) Hopeless = $"There is no room for '{rule.Says}', whatever lies where.";
        if (Hopeless is not null) return null;
        if (!wish.LooksAhead) return Fill(0, tries) ? All() : null;
        for (int most = First; ; most += most / 2)
        {
            int until = Math.Min(tries, Tried + most);
            GaveUp = false;
            if (Fill(0, until)) return All();
            // Either everything was tried, or there are no tries left.
            if (!GaveUp || until == tries) return null;
            Shuffle();
        }

        TurnedBlock[] All() => [.. laid.Select(block => block!)];
    }

    /// <summary>Puts the blocks for each cell in another order, which follows from the one before.</summary>
    private void Shuffle()
    {
        for (int i = 0; i < cells.Length; i++)
        {
            Array.Sort(draw[i]);
            Array.Sort(mayLie[i]);
            for (int one = 0; one < draw[i].Length; one++)
            {
                ulong mixed = unchecked((draw[i][one] ^ draw[i][one] >> 30) * 0xBF58476D1CE4E5B9 + (ulong)mayLie[i][one]);
                draw[i][one] = mixed ^ mixed >> 31;
            }
            Array.Sort([.. draw[i]], mayLie[i]);
        }
    }

    private bool Fill(int index, int tries)
    {
        if (Tried > tries)
        {
            GaveUp = true;
            return false;
        }
        bool isFurthest = index > reached;
        if (isFurthest) (reached, furthest) = (index, [.. laid]);
        if (index == order.Length)
        {
            string? wrong = WhyNotWhole();
            if (isFurthest) Whole = wrong;
            return wrong is null;
        }
        int at = order[index];
        foreach (int next in mayLie[at])
        {
            TurnedBlock block = library[next];
            if (!Fits(at, block) || Refuses(at, block) is not null) continue;
            Tried++;
            Lay(at, block);
            if (!(wish.LooksAhead && WhyDead(at) is not null) && Fill(index + 1, tries)) return true;
            Lift(at, block);
            if (GaveUp) return false;
        }
        return false;
    }

    private void Lay(int at, TurnedBlock block)
    {
        (laid[at], joined[at]) = (block, JoinedAt(at, block));
        for (int i = 0; i < counts.Length; i++) counts[i] += block.Counts[i];
    }

    private void Lift(int at, TurnedBlock block)
    {
        laid[at] = null;
        for (int i = 0; i < counts.Length; i++) counts[i] -= block.Counts[i];
    }

    /// <summary>Why a block may never lie in a cell, or null when it may.</summary>
    private string? Bars(int at, TurnedBlock block)
    {
        if (block.Block.OnlyToSwap) return "would only be there to be swapped in";
        if (WhyNotLevel(at, block) is string steep) return steep;
        if (block.IsCutOffAlone && level.Count(one => one == level[at]) == 1) return NoWay;
        foreach (TownRule rule in rules)
            if (!rule.MayLie(Shape, cells[at], block)) return Breaks(rule);
        return null;
    }

    /// <summary>Why the streets of a block can't go up or down to the cells beside this one, or null when they can.</summary>
    private string? WhyNotLevel(int at, TurnedBlock block)
    {
        for (int side = 0; side < 4; side++)
            if (block.IsStreet[side] && beside[at, side] is >= 0 and int next && !Climbs(at, next, block.Straight[side])) return TooSteep;
        return JoinedAt(at, block) is null ? ComesApart : null;
    }

    /// <summary>Which sides one gets to from which within a block that lies here. A street climbs in the lower block, and there it can pass over another that it would meet on level ground.</summary>
    private int[]? JoinedAt(int at, TurnedBlock block)
    {
        Span<float> rises = stackalloc float[4];
        bool any = false;
        for (int side = 0; side < 4; side++)
        {
            rises[side] = block.IsStreet[side] && beside[at, side] is >= 0 and int next && !IsWallBetween(at, next) ? MathF.Max(0, wish.Cells[next].Height - wish.Cells[at].Height) : 0;
            any |= rises[side] > 0;
        }
        if (!any) return block.Joined;
        (int, float, float, float, float) key = (block.Index, rises[0], rises[1], rises[2], rises[3]);
        if (!climbing.TryGetValue(key, out int[]? found)) climbing.Add(key, found = block.JoinedWith(rises, wish.Slope));
        return found;
    }

    private bool IsWallBetween(int at, int next) => wish.Wall is not null && wish.Cells[at].Outside != wish.Cells[next].Outside;

    /// <summary>Whether a street can go from one cell to the next: it doesn't climb too much, and there is room for the steps if they lie here. Through the wall it goes level.</summary>
    private bool Climbs(int at, int next, float straight)
    {
        float up = wish.Cells[next].Height - wish.Cells[at].Height;
        if (IsWallBetween(at, next)) return MathF.Abs(up) <= BlockSet.Close;
        return MathF.Abs(up) <= wish.Climbs && up * wish.Slope <= straight;
    }

    private bool Fits(int at, TurnedBlock block) => Fits(at, block.Kinds);

    private bool Fits(int at, int[] kinds)
    {
        for (int side = 0; side < 4; side++)
            if (beside[at, side] is >= 0 and int next && laid[next] is TurnedBlock other && !wish.Blocks.Meets(kinds[side], other.Kinds[(side + 2) % 4])) return false;
        return true;
    }

    private TownRule? Refuses(int at, TurnedBlock block)
    {
        foreach (TownRule rule in rules)
            if (!rule.MayLay(this, cells[at], block)) return rule;
        return null;
    }

    /// <summary>What is wrong now that every cell has a block, or null when everything holds.</summary>
    private string? WhyNotWhole()
    {
        if ((Streets() ?? CutOff()) is string wrong) return wrong;
        foreach (TownRule rule in rules)
            if (!rule.Holds(this)) return Breaks(rule);
        return null;
    }

    private static string Breaks(TownRule rule) => $"would break '{rule.Says}'";

    /// <summary>Why there can be no town any more with what has been laid here, or null when there still may.</summary>
    private string? WhyDead(int at)
    {
        for (int side = 0; side < 4; side++)
        {
            if (beside[at, side] is not (>= 0 and int next) || laid[next] is not null) continue;
            bool any = false;
            foreach (int[] kinds in sides[next])
                if (any = Fits(next, kinds)) break;
            if (!any) return "would leave a cell beside them where nothing fits";
        }
        return Streets() ?? CutOff() ?? (WhatIsMissing() is TownRule rule ? $"would leave no room for '{rule.Says}'" : null);
    }

    private int[] Levels()
    {
        int[] found = [.. Enumerable.Range(0, cells.Length)];
        for (int i = 0; i < cells.Length; i++)
            for (int side = 1; side < 3; side++)
            {
                if (beside[i, side] is not (>= 0 and int next) || MathF.Abs(wish.Cells[i].Height - wish.Cells[next].Height) > BlockTown.Step) continue;
                if (IsWallBetween(i, next)) continue;
                (int one, int other) = (found[i], found[next]);
                for (int of = 0; of < found.Length; of++)
                    if (found[of] == other) found[of] = one;
            }
        return found;
    }

    /// <summary>Whether there is something to visit where no street leads, and the ground about it is too steep to walk over from one. Then it says so.</summary>
    private string? CutOff()
    {
        for (int i = 0; i < laid.Length; i++)
        {
            if (laid[i]?.IsCutOffAlone != true) continue;
            bool may = false;
            for (int other = 0; other < laid.Length && !may; other++) may = level[other] == level[i] && IsReached(other);
            if (!may) return NoWay;
        }
        return null;
    }

    /// <summary>A rule that wants more than there is room for, or null.</summary>
    private TownRule? WhatIsMissing()
    {
        int left = 0, blocks = 0;
        foreach (TurnedBlock? block in laid)
            if (block is null) left++;
        Span<bool> counted = stackalloc bool[wanted.Length];
        for (int i = 0; i < wanted.Length; i++)
        {
            (TownRule rule, int least, int[] atMost, int best) = wanted[i];
            int missing = least - (rule is HowMany many ? Count(many.Word) : Out());
            if (missing <= 0) continue;
            int room = 0;
            for (int cell = 0; cell < laid.Length; cell++)
                if (laid[cell] is null) room += atMost[cell];
            if (room < missing) return rule;
            // Rules that no block can serve together each need blocks of their own.
            bool alone = true;
            for (int other = 0; other < i; other++) alone &= !(counted[other] && shares[i, other]);
            if (!alone) continue;
            counted[i] = true;
            if ((blocks += (missing + best - 1) / best) > left) return rule;
        }
        return null;
    }

    private int Out()
    {
        int many = 0;
        for (int i = 0; i < laid.Length; i++)
            if (laid[i] is TurnedBlock block) many += WaysOut.Of(Shape, cells[i], block);
        return many;
    }

    /// <summary>
    /// What is wrong with the streets that lie, or null: some can't be reached any more from the others or from where one arrives. Where nothing lies yet a street can go wherever a block would let it.
    /// </summary>
    private string? Streets()
    {
        for (int i = 0; i < root.Length; i++) (root[i], arrives[i]) = (i, false);
        for (int i = 0; i < laid.Length; i++)
            for (int side = 0; side < 4; side++)
            {
                if (!Leads(i, side)) continue;
                for (int other = 0; other < side; other++)
                    if (Leads(i, other) && (laid[i] is null || joined[i]![other] == joined[i]![side])) Join(i * 4 + other, i * 4 + side);
                int next = beside[i, side];
                if (next >= 0 && Leads(next, (side + 2) % 4)) Join(i * 4 + side, next * 4 + (side + 2) % 4);
            }
        int arrival = (int)Shape.Arrival;
        for (int i = 0; i < laid.Length; i++)
            if (beside[i, arrival] < 0 && Leads(i, arrival)) arrives[Root(i * 4 + arrival)] = true;
        (network, bool isAll) = (-1, true);
        for (int i = 0; i < laid.Length; i++)
        {
            isAll &= laid[i] is not null;
            for (int side = 0; side < 4; side++)
            {
                if (laid[i]?.IsStreet[side] != true) continue;
                int of = Root(i * 4 + side);
                if (!arrives[of]) return "would leave a street that can't be reached from where one arrives";
                if (network < 0) network = of;
                if (of != network) return "would leave two parts of the town with no street between them";
            }
        }
        return isAll && network < 0 ? "would leave no street that leads in" : null;
    }

    /// <summary>Whether a street comes to a cell, or still can. It goes by what <see cref="Streets"/> has just joined.</summary>
    private bool IsReached(int at)
    {
        for (int side = 0; side < 4; side++)
            if (Leads(at, side) && Root(at * 4 + side) is int of && arrives[of] && (network < 0 || of == network)) return true;
        return false;
    }

    private bool Leads(int at, int side) => laid[at] is TurnedBlock block ? block.IsStreet[side] : leads[at, side];

    private void Join(int one, int other) => root[Root(one)] = Root(other);

    private int Root(int of)
    {
        while (root[of] != of) of = root[of] = root[root[of]];
        return of;
    }

    /// <summary>Which cell got no block when the search had got furthest, and what kept how many of the blocks out of it, the most first.</summary>
    internal (Cell? Cell, IReadOnlyList<(string Why, int Many)> Kept) Stuck()
    {
        if (reached < 0 || reached >= order.Length) return (null, []);
        Array.Clear(counts);
        Array.Clear(laid);
        for (int i = 0; i < laid.Length; i++)
            if (furthest[i] is TurnedBlock lay) Lay(i, lay);
        int at = order[reached];
        Dictionary<string, int> why = [];
        foreach (TurnedBlock block in wish.Fixed.TryGetValue(cells[at], out TurnedBlock? own) ? [own] : library)
        {
            // One that doesn't even fit its neighbours tells nobody anything.
            if (!Fits(at, block) || block.Block.OnlyToSwap) continue;
            string? kept = own is null ? Bars(at, block) : null;
            if (kept is null && Refuses(at, block) is TownRule rule) kept = Breaks(rule);
            if (kept is null)
            {
                Lay(at, block);
                kept = (wish.LooksAhead ? WhyDead(at) : null) ?? "would fit and lead no further";
                Lift(at, block);
            }
            why[kept] = why.GetValueOrDefault(kept) + 1;
        }
        return (cells[at], [.. why.OrderByDescending(one => one.Value).ThenBy(one => one.Key, StringComparer.Ordinal).Select(one => (one.Key, one.Value))]);
    }
}
