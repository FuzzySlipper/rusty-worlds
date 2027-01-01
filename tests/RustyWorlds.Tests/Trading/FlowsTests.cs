using System.Diagnostics;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Time;
using RustyWorlds.Trading;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Trading;

/// <summary>A wagon that brings torches, somebody who makes apples of them, and a town that eats those: what flows between stores, whoever looks.</summary>
public sealed class FlowsTests(ITestOutputHelper output)
{
    private const double Day = 24, Month = 30 * Day;

    [Fact]
    public void What_there_is_less_of_goes_as_far_as_it_goes_and_the_rest_is_told()
    {
        Bakery bakery = new();
        bakery.Fill("counter", Larder.Apple, 9);
        bakery.Flows.Add(bakery.Eats(14), 0);
        bakery.Flows.Settle(18);
        Assert.Equal(["18 eats 9 missing 5: SourceShort"], bakery.Told);
        Assert.Equal("", bakery.In("counter"));
    }

    [Fact]
    public void What_does_not_fit_stays_where_it_was()
    {
        Bakery bakery = new();
        bakery.Fill("wagon", Larder.Torch, 12);
        bakery.Fill("bin", Larder.Torch, 13);
        bakery.Flows.Add(bakery.Unloads(12), 0);
        bakery.Flows.Settle(7);
        Assert.Equal(["7 unloads 7 missing 5: Limit"], bakery.Told);
        Assert.Equal(("torch 5", "torch 20"), (bakery.In("wagon"), bakery.In("bin")));
    }

    [Fact]
    public void Nothing_is_made_by_halves()
    {
        Bakery bakery = new();
        bakery.Fill("bin", Larder.Torch, 5);
        bakery.Fill("counter", Larder.Apple, 31);
        bakery.Flows.Add(bakery.Bakes(), 0);
        bakery.Flows.Settle(8);
        // Nine more would fit, and it is four at a time.
        Assert.Equal(["8 bakes 2 missing 2: Limit"], bakery.Told);
        Assert.Equal(("torch 3", "apple 39"), (bakery.In("bin"), bakery.In("counter")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_nobody_there_it_is_left_out_or_waits_for_somebody(bool waits)
    {
        Bakery bakery = new() { Baker = (_, _) => false };
        bakery.Fill("bin", Larder.Torch, 20);
        bakery.Flows.Add(bakery.Bakes(waits), 0);
        bakery.Flows.Settle(3 * Day);
        Assert.Equal(3, bakery.Told.Count);
        Assert.All(bakery.Told, said => Assert.EndsWith("bakes 0 missing 4: nobody bakes", said));
        Assert.Equal(waits, bakery.Flows.Last("bakes")!.Value.Waits);
        Assert.False(bakery.Flows.Look(3 * Day));
        bakery.Baker = (_, _) => true;
        Assert.Equal(waits, bakery.Flows.Look(3 * Day + 1));
        // Three days are missed, and it is made up for once.
        Assert.Equal(waits ? "apple 16" : "", bakery.In("counter"));
        Assert.False(bakery.Flows.Look(3 * Day + 2));
    }

    [Fact]
    public void What_waits_still_waits_after_loading()
    {
        Bakery bakery = new() { Baker = (_, _) => false };
        bakery.Fill("bin", Larder.Torch, 4);
        bakery.Flows.Add(bakery.Bakes(waits: true), 0);
        bakery.Flows.Settle(10);
        FlowState saved = Assert.Single(bakery.Flows.Read());
        Assert.Equal(new FlowState("bakes", 8, 8), saved);
        Assert.Equal(saved, bakery.Flows.Remove("bakes"));
        Assert.Null(bakery.Flows.NextAt);
        bakery.Baker = (_, _) => true;
        bakery.Flows.Add(bakery.Bakes(waits: true), 10, saved);
        Assert.True(bakery.Flows.Look(10));
        Assert.Equal("", bakery.In("bin"));
    }

    [Fact]
    public void At_one_moment_they_go_in_the_order_of_the_list()
    {
        Bakery bakery = new();
        bakery.Fill("bin", Larder.Torch, 1);
        bakery.Flows.Add(bakery.Bakes(at: 18, many: 1), 0);
        bakery.Flows.Add(bakery.Eats(4), 0);
        bakery.Flows.Settle(18);
        Assert.Equal(["18 bakes 1 missing 0", "18 eats 4 missing 0"], bakery.Told);
    }

    [Fact]
    public void Whoever_is_told_may_take_one_off()
    {
        Bakery bakery = new();
        Flow last = bakery.Eats(1);
        bakery.Flows.Add(new Flow("ends it", Flow.EachDay(18, Day), _ => 0, _ => throw new InvalidOperationException()) { Told = _ => bakery.Flows.Remove("eats") }, 0);
        bakery.Flows.Add(last, 0);
        bakery.Flows.Settle(18);
        Assert.Empty(bakery.Told);
    }

    [Fact]
    public void A_moment_that_is_not_later_is_a_mistake()
    {
        Bakery bakery = new();
        Assert.Throws<InvalidOperationException>(() => bakery.Flows.Add(new Flow("stuck", at => at, _ => 1, _ => throw new InvalidOperationException()), 5));
        bakery.Flows.Add(bakery.Eats(1), 0);
        Assert.Throws<ArgumentException>(() => bakery.Flows.Add(bakery.Eats(1), 0));
        Assert.Throws<ArgumentException>(() => bakery.Flows.Add(bakery.Bakes(), 0, new FlowState("eats", 0)));
    }

    [Fact]
    public void A_month_is_the_same_slept_through_watched_far_away_and_saved_in_the_middle()
    {
        string slept = Month_of(clock => { clock.Begin("sleep", Month); clock.Pass(); });
        string watched = Month_of(static clock => { while (clock.Now < Month) clock.Step(.25); });
        string inPieces = Month_of(static clock => { while (clock.Now < Month) { clock.Begin("sleep", Math.Min(7.3, Month - clock.Now)); clock.Pass(); } });
        string far = Month_of(static clock => { clock.Begin("sleep", Month); clock.Pass(); }, here: false);
        Assert.Equal(slept, watched);
        Assert.Equal(slept, inPieces);
        Assert.Equal(slept, far);
        foreach (double middle in new[] { 7, 8, 100.5, 11 * Day + 9, 29 * Day }) Assert.Equal(slept, Month_of(clock => { clock.Begin("sleep", Month - clock.Now); clock.Pass(); }, savedAt: middle));
        // All that can go wrong has gone wrong in it, or this says little.
        foreach (string stop in new[] { "Limit", "SourceShort", "nobody bakes" }) Assert.Contains(stop, slept);
    }

    [Fact]
    public void Between_its_moments_it_makes_no_new_memory() => Memory.None(() =>
    {
        Bakery bakery = new();
        bakery.Flows.Add(bakery.Bakes(waits: true), 0);
        bakery.Flows.Settle(1);
        bakery.Flows.Look(1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            bakery.Flows.Settle(1);
            bakery.Flows.Look(1);
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    });

    /// <summary>It says how long it takes and asks for nothing, since the machine is shared.</summary>
    [Fact]
    public void A_month_for_fifty_stores()
    {
        Cottage game = new(counts: true);
        Flows flows = new(game.Contents);
        ulong went = 0;
        for (int i = 0; i < 50; i++)
        {
            string store = $"store {i}";
            flows.Add(new Flow($"comes {i}", Flow.EachDay(6, Day), _ => 14, times => new Deal(new Goes(Party.Nobody, store, Larder.Apple.Id, times))) { Told = its => went += its.Went }, 0);
            flows.Add(new Flow($"goes {i}", Flow.EachDay(18, Day), _ => 12, times => new Deal(new Goes(store, Party.Nobody, Larder.Apple.Id, times))), 0);
        }
        long before = Stopwatch.GetTimestamp();
        flows.Settle(Month);
        output.WriteLine($"3,000 deals in 50 stores that aren't here: {Stopwatch.GetElapsedTime(before).TotalMilliseconds:0} ms");
        Assert.Equal(50ul * 30 * 14, went);
        Assert.Equal(50ul * 30 * 2, game.Larder.Tally.All.Single() is var all ? all.Came - all.Went : 0);
    }

    private static string Month_of(Action<Clock> passes, bool here = true, double? savedAt = null)
    {
        // The baker is ill for four days, and the wagon doesn't come for some.
        Bakery bakery = new(here: here) { Baker = Baker };
        bakery.AddAll();
        if (savedAt is double middle)
        {
            Clock before = bakery.Runs(0);
            before.Begin("sleep", middle);
            before.Pass();
            bakery = bakery.Reloaded(here: !here, middle);
            bakery.Baker = Baker;
        }
        passes(bakery.Runs(savedAt ?? 0));
        return $"{string.Join('\n', bakery.Told)}\n{bakery.All()}";

        static bool Baker(double at, bool waits) => at is < 10 * Day or > 14 * Day;
    }

    private sealed class Rules : ITimeRules { }

    /// <summary>The stores, and what flows between them.</summary>
    private sealed class Bakery
    {
        private static readonly string[] Stores = ["wagon", "bin", "counter"];
        private readonly Cottage game = new(counts: true);
        
        internal Bakery(bool here = false, IReadOnlyList<ThingState>? saved = null)
        {
            (game.Larder.Most["bin"], game.Larder.Most["counter"]) = (20, 40);
            Flows = new Flows(game.Contents);
            if (saved is not null) game.Things.Restore(new(0, saved));
            if (here) foreach (string store in Stores) game.Add(store, new(Array.IndexOf(Stores, store), 0, -1), new HoldsThings(game.Contents) { Look = Larder.Look });
        }

        internal Flows Flows { get; }
        internal List<string> Told { get; private init; } = [];
        internal Func<double, bool, bool> Baker { get; set; } = (_, _) => true;

        internal void AddAll(double at = 0, IReadOnlyList<FlowState>? saved = null)
        {
            Flow comes = new("comes", Flow.EachDay(6, Day), day => day is > 20 * Day and < 26 * Day ? 0ul : 5, times => new Deal(new Goes(Party.Nobody, "wagon", Larder.Torch.Id, times)));
            foreach (Flow flow in new[] { comes, Unloads(5), Bakes(), Eats(14) }) Flows.Add(flow, at, saved?.First(one => one.Name == flow.Name));
        }

        internal Flow Unloads(ulong many) => new("unloads", Flow.EachDay(7, Day), _ => many, times => new Deal(new Goes("wagon", "bin", Larder.Torch.Id, times))) { Told = Tell };
        internal Flow Bakes(bool waits = false, double at = 8, ulong many = 4) => new("bakes", Flow.EachDay(at, Day), _ => many,
            times => new Deal(new Goes("bin", Party.Nobody, Larder.Torch.Id, times), new Goes(Party.Nobody, "counter", Larder.Apple.Id, 4 * times))) { WhyNot = its => Baker(its, waits) ? null : "nobody bakes", Waits = waits, Told = Tell };
        internal Flow Eats(ulong many) => new("eats", Flow.EachDay(18, Day), _ => many, times => new Deal(new Goes("counter", Party.Nobody, Larder.Apple.Id, times))) { Told = Tell };

        private void Tell(Flowed its) => Told.Add($"{its.At:0.##} {its.Of.Name} {its.Went} missing {its.Missing}{((its.Why ?? its.Stop?.Stop.ToString()) is string why ? $": {why}" : "")}");

        internal Clock Runs(double at) => new(new Rules(), [new Due("flows", () => Flows.NextAt, moment => Flows.SettleAt(moment))], at);

        internal Bakery Reloaded(bool here, double at)
        {
            Bakery again = new(here, game.Changed) { Told = Told };
            again.game.Larder.Tally.Restore(game.Larder.Tally.State);
            again.AddAll(at, Flows.Read());
            return again;
        }

        internal void Fill(string store, ItemDefinition item, ulong many) => Assert.NotNull(game.Contents.Do(new Deal(new Goes(Party.Nobody, store, item.Id, many)), out _));

        internal string In(string store)
        {
            string all = "";
            game.Contents.Change(store, (_, its) => all = string.Join(", ", game.Larder.Containers.Read(its).Stacks.GroupBy(one => one.Definition.Value).Select(kind => $"{kind.Key} {kind.Sum(one => (long)one.Quantity)}")));
            return all;
        }

        /// <summary>What lies where, and what came and went.</summary>
        internal string All() => $"{string.Join('\n', Stores.Select(store => $"{store}: {In(store)}"))}\n{string.Join('\n', game.Larder.Tally.All)}";
    }
}
