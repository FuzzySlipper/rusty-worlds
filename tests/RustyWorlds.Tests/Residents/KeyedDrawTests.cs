using RustyWorlds.Residents;

namespace RustyWorlds.Tests.Residents;

public sealed class KeyedDrawTests
{
    [Fact]
    public void Hash_is_deterministic_and_separates_adjacent_strings()
    {
        ulong a = KeyedDraw.Hash(42UL, "p-1", "hat", "cap");
        ulong b = KeyedDraw.Hash(42UL, "p-1", "hat", "cap");
        Assert.Equal(a, b);

        // Adjacent string boundaries never alias.
        Assert.NotEqual(
            KeyedDraw.Hash(42UL, "ab", "c", "d"),
            KeyedDraw.Hash(42UL, "a", "bc", "d"));
        Assert.NotEqual(
            KeyedDraw.Hash(42UL, "a", "b", "cd"),
            KeyedDraw.Hash(42UL, "a", "bc", "d"));
        Assert.NotEqual(
            KeyedDraw.Hash(42UL, "p-1", "hat", "cap"),
            KeyedDraw.Hash(43UL, "p-1", "hat", "cap"));
    }

    [Fact]
    public void Unit_stays_strictly_inside_open_unit_interval()
    {
        for (ulong seed = 0; seed < 2000; seed++)
        {
            double u = KeyedDraw.Unit(seed, $"person-{seed}", "part", "candidate");
            Assert.True(u > 0.0 && u < 1.0, $"Expected 0 < u < 1, got {u}.");
        }
    }

    [Fact]
    public void Chance_is_monotone_and_respects_bounds()
    {
        Assert.False(KeyedDraw.Chance(1UL, "p-1", "gate", 0.0));
        Assert.False(KeyedDraw.Chance(1UL, "p-1", "gate", -0.5));
        Assert.True(KeyedDraw.Chance(1UL, "p-1", "gate", 1.0));
        Assert.True(KeyedDraw.Chance(1UL, "p-1", "gate", 1.5));

        double[] thresholds = [0.05, 0.15, 0.30, 0.50, 0.75, 0.95];
        for (int i = 0; i < 500; i++)
        {
            string id = $"resident-{i}";
            bool seenTrue = false;
            foreach (double p in thresholds)
            {
                bool hit = KeyedDraw.Chance(99UL, id, "outsider", p);
                if (seenTrue)
                    Assert.True(hit, $"Chance flipped true->false for '{id}' at p={p}.");
                if (hit) seenTrue = true;
            }
        }
    }

    [Fact]
    public void RangeInt_stays_within_bounds_and_handles_degenerate_range()
    {
        Assert.Equal(170, KeyedDraw.RangeInt(7UL, "p-1", "height", "m", 170, 170));
        Assert.Equal(170, KeyedDraw.RangeInt(7UL, "p-1", "height", "m", 170, 160));

        HashSet<int> seen = [];
        for (ulong s = 0; s < 500; s++)
        {
            int v = KeyedDraw.RangeInt(s, "p-1", "height", "m", 160, 165);
            Assert.InRange(v, 160, 165);
            seen.Add(v);
        }
        Assert.Equal(6, seen.Count);
    }

    [Fact]
    public void Pick_is_order_independent_and_addition_stable()
    {
        string[] basePool = ["alpha", "beta", "gamma", "delta"];
        string[] reversed = [.. basePool.Reverse()];
        string[] extended = [.. basePool, "epsilon"];

        int switchedToNew = 0;
        for (int i = 0; i < 500; i++)
        {
            string id = $"id-{i}";
            string a = KeyedDraw.Pick(123UL, id, "cut", basePool);
            string b = KeyedDraw.Pick(123UL, id, "cut", reversed);
            Assert.Equal(a, b);

            string c = KeyedDraw.Pick(123UL, id, "cut", extended);
            if (c != a)
            {
                Assert.Equal("epsilon", c);
                switchedToNew++;
            }
        }

        Assert.InRange(switchedToNew, 50, 160);
    }

    [Fact]
    public void PickWeighted_is_order_independent_addition_stable_and_matches_distribution()
    {
        (string Key, double Weight)[] weighted = [("common", 70.0), ("uncommon", 20.0), ("rare", 10.0)];
        (string Key, double Weight)[] reordered = [("rare", 10.0), ("common", 70.0), ("uncommon", 20.0)];
        (string Key, double Weight)[] withNew = [.. weighted, ("novel", 25.0)];

        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        int switchedToNew = 0;

        for (int i = 0; i < 10_000; i++)
        {
            string id = $"sample-{i}";
            string first = KeyedDraw.PickWeighted(77UL, id, "trait", weighted);
            string second = KeyedDraw.PickWeighted(77UL, id, "trait", reordered);
            Assert.Equal(first, second);
            counts[first] = counts.GetValueOrDefault(first) + 1;

            if (i < 1000)
            {
                string after = KeyedDraw.PickWeighted(77UL, id, "trait", withNew);
                if (after != first)
                {
                    Assert.Equal("novel", after);
                    switchedToNew++;
                }
            }
        }

        Assert.InRange(counts["common"], 6700, 7300);
        Assert.InRange(counts["uncommon"], 1750, 2250);
        Assert.InRange(counts["rare"], 800, 1200);
        Assert.InRange(switchedToNew, 130, 280);

        // Non-positive / NaN weights fall back cleanly to unweighted Pick.
        (string Key, double Weight)[] allZero = [("a", 0.0), ("b", -1.0), ("c", double.NaN)];
        string fallback = KeyedDraw.PickWeighted(5UL, "p-1", "x", allZero);
        Assert.Equal(KeyedDraw.Pick(5UL, "p-1", "x", ["a", "b", "c"]), fallback);
    }

    [Fact]
    public void RankAll_produces_identical_order_regardless_of_input_permutation()
    {
        string[] forward = ["n1", "n2", "n3", "n4", "n5", "n6"];
        string[] shuffled = ["n4", "n1", "n6", "n2", "n5", "n3"];

        string[] rankA = KeyedDraw.RankAll(31UL, "p-9", "given", forward);
        string[] rankB = KeyedDraw.RankAll(31UL, "p-9", "given", shuffled);

        Assert.Equal(rankA, rankB);
        Assert.Equal(KeyedDraw.Pick(31UL, "p-9", "given", forward), rankA[0]);
    }
}
