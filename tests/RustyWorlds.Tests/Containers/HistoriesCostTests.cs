using System.Diagnostics;
using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Tests.Handling;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Containers;

/// <summary>What it costs that something is followed, and that nothing is.</summary>
[Collection(ByThemselves.Name)]
public sealed class HistoriesCostTests(ITestOutputHelper output)
{
    private readonly Cottage game = new();
    private Larder Larder => game.Larder;

    private HoldsThings Chest(string id, float x, params (ItemDefinition Item, ulong Count)[] first)
    {
        game.Add(id, new(x, 0, -1), Larder.Chest(first));
        game.Contents.TryGet(id, out HoldsThings? its);
        _ = its!.Lots.Count;
        return its;
    }

    /// <summary>One hammer goes to and fro. The least of many is what it takes when nothing else is going on.</summary>
    private (long Bytes, double Microseconds) Moves(HoldsThings from, HoldsThings to, EntityId hammer)
    {
        (long bytes, double time) = (long.MaxValue, double.MaxValue);
        for (int round = 0; round < 40; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread(), began = Stopwatch.GetTimestamp();
            for (int i = 0; i < 50; i++)
            {
                using ContainerEdit edit = Larder.Containers.Edit();
                edit.MoveUnique(i % 2 == 0 ? from.Container : to.Container, i % 2 == 0 ? to.Container : from.Container, hammer, WhenFull.RefuseAll);
                Assert.True(edit.Publish());
            }
            time = Math.Min(time, Stopwatch.GetElapsedTime(began).TotalMicroseconds / 50);
            bytes = Math.Min(bytes, (GC.GetAllocatedBytesForCurrentThread() - before) / 50);
        }
        return (bytes, time);
    }

    /// <summary>A game that follows nothing remembers nothing of what has gone, however much that is, and whether or not it has loaded a save.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void Where_nothing_is_followed_nothing_is_kept_of_what_has_gone(bool loaded)
    {
        Cottage game = new(follows: false) { Made = (_, _) => Cottage.Bag };
        if (loaded) game.Restore([new("lost", false, false, new Dictionary<string, string>()) { Kind = "bag" }]);
        Come(2000);
        long before = GC.GetTotalMemory(true);
        Come(20000);
        long more = GC.GetTotalMemory(true) - before;
        output.WriteLine($"{more} bytes more after 20,000 things have come and gone");
        Assert.InRange(more, long.MinValue, 100_000);
        GC.KeepAlive(game);

        void Come(int many)
        {
            for (int i = 0; i < many; i++) game.Things.Remove(game.Things.Put("bag", Cottage.Spot(new(0, 0, -1), 0)));
        }
    }

    [Fact]
    public void What_is_not_followed_costs_nothing_however_much_else_is()
    {
        HoldsThings one = Chest("one", 0, (Larder.Hammer, 1)), other = Chest("other", 3);
        EntityId hammer = one.Lots[0].Unique!.Value;
        (long bytes, double time) = Moves(one, other, hammer);
        // A hundred are followed, each in a chest of its own.
        for (int i = 0; i < 100; i++) Assert.True(game.Contents.Follow($"ring {i}", Chest($"chest {i}", 6 + i * 3, (Larder.Ring, 1)).Lots[0]));
        // The store has become fuller, which costs the Engine something. So the same is measured once more with nobody following them.
        (long many, double manyTime) = Moves(one, other, hammer);
        for (int i = 0; i < 100; i++) Larder.Histories.Forget($"ring {i}");
        (long none, double noneTime) = Moves(one, other, hammer);
        Assert.True(game.Contents.Follow("the hammer", one.Lots[0]));
        (long followed, double followedTime) = Moves(one, other, hammer);
        int text = JsonSerializer.Serialize(Larder.Histories.Read(), new JsonSerializerOptions { IncludeFields = true }).Length;
        output.WriteLine($"One move of one hammer: {bytes} bytes, {time:0.0} us. With a hundred others followed {many} bytes, {manyTime:0.0} us, and with the same hundred not followed {none} bytes, {noneTime:0.0} us. Followed itself {followed} bytes, {followedTime:0.0} us. Its history of 20 lines takes {text} letters.");
        Assert.Equal(none, many);
        Assert.InRange(followed - none, 1, 2500);
        Assert.InRange(text, 1000, 8000);
    }

    /// <summary>A chest that goes looks only for what was in it.</summary>
    [Fact]
    public void A_thing_that_goes_asks_only_for_what_it_held()
    {
        for (int i = 0; i < 100; i++) Assert.True(game.Contents.Follow($"ring {i}", Chest($"chest {i}", i * 3, (Larder.Ring, 1)).Lots[0]));
        for (int i = 0; i < 100; i += 2) game.Things.Remove($"chest {i}");
        Assert.All(Enumerable.Range(0, 100), i => Assert.Equal(i % 2 == 0, Larder.Histories.Of($"ring {i}")!.IsOver));
        Assert.Empty(game.Warned);
    }
}
