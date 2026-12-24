using System.Numerics;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Handling;

/// <summary>Finds that come to the player by themselves, by the same rules as everything else.</summary>
public sealed class GathersTests
{
    private readonly Cottage game = new();
    private readonly Larder.Pack pack;
    private readonly List<string> refused = [];
    private readonly Gathers gathers;

    public GathersTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        pack = game.Larder.PackFor(game.Player);
        game.Gathers = gathers = Make(game);
        game.Made = Bag(game);
    }

    private Gathers Make(Cottage game) => new(game.Uses, game.Player, (thing, refusal) => refused.Add($"{thing}: {refusal.Why}"));

    private static Func<string, Rusty.Engine.Entities.Actor, Shape> Bag(Cottage game) => (kind, thing) =>
    {
        thing.Give(game.Larder.Bag()).Give(new Loose()).Give(new Called(Sort: kind)).Add(new ComesByItself("take"));
        return Cottage.Bag;
    };

    private void Find(string id, Vector3 at, params (Rusty.Engine.Mechanics.ItemDefinition, ulong)[] holds) => game.Add(id, at, game.Larder.Bag(holds), new ComesByItself("take"));

    private void Step(Vector3 to, int steps = 3)
    {
        game.Walk(game.Player, to);
        for (int i = 0; i < steps; i++)
        {
            game.Step();
            gathers.Step();
        }
    }

    /// <summary>Wandering #11783.</summary>
    [Fact]
    public void A_find_comes_when_they_get_near_and_is_told_of_like_any_other()
    {
        Find("coins", new(0, 0, -5), (Larder.Coin, 7));
        Step(Vector3.Zero);
        Assert.Equal("", game.Larder.In(pack));
        Step(new(0, 0, -4));
        Assert.Equal("coin 7", game.Larder.In(pack));
        Assert.Equal("player take coins: Done", Assert.Single(game.Told));
        Assert.Equal((Larder.Coin.Id, 7UL), (game.All[^1].Hands!.Went.Single().Item, game.All[^1].Hands!.Went.Single().Count));
        Assert.False(game.Uses.TryGet("coins", out _));
        Assert.Empty(refused);
    }

    [Fact]
    public void What_doesn_t_fit_stays_there_and_is_told_once_each_time_they_come()
    {
        pack.Carries = 5;
        Find("apples", new(0, 0, -5), (Larder.Apple, 9));
        Step(new(0, 0, -4), 20);
        Assert.Equal(("apple 5", "apple 4"), (game.Larder.In(pack), game.Larder.In("apples")));
        Assert.Equal((4UL, "You can't carry any more."), (game.All.Single().Hands!.Stayed, game.All.Single().Hands!.WhyStayed));
        // A little to and fro isn't going away.
        Step(new(0, 0, -2.6f), 5);
        Step(new(0, 0, -4), 5);
        Assert.Empty(refused);
        Step(Vector3.Zero);
        Step(new(0, 0, -4), 20);
        Assert.Equal(["apples: You can't carry any more."], refused);
        // The key takes it all the same as soon as there is room.
        pack.Carries = 20;
        Step(new(0, 0, -4), 5);
        Assert.Equal("apple 4", game.Larder.In("apples"));
        Assert.Null(game.Uses.Begin(game.Player, "apples", "take"));
        Assert.Equal("apple 9", game.Larder.In(pack));
    }

    [Fact]
    public void What_they_put_down_stays_down_until_they_come_back_for_it_also_after_a_load()
    {
        game.Larder.Put(pack, Larder.Apple, 3);
        Assert.Null(game.Uses.Begin(game.Player, "player", "drop", new Portion(game.Larder.Lot(pack, "apple"))));
        Step(Vector3.Zero, 20);
        Assert.Equal("", game.Larder.In(pack));
        IReadOnlyList<string> left = gathers.Read();

        Cottage later = new();
        later.Village.Walls.AddRange(game.Village.Walls);
        later.Made = Bag(later);
        Larder.Pack again = later.Larder.PackFor(later.Player);
        Gathers then = Make(later);
        then.Restore(left);
        // The place comes a little later than they do.
        for (int i = 0; i < 3; i++) then.Step();
        later.Things.Restore(game.Things.Read());
        for (int i = 0; i < 10; i++)
        {
            later.Step();
            then.Step();
        }
        Assert.Equal(("", "apple 3"), (later.Larder.In(again), later.Larder.In(left.Single())));

        Step(new(0, 0, 6));
        Assert.Empty(gathers.Read());
        Step(Vector3.Zero);
        Assert.Equal("apple 3", game.Larder.In(pack));
    }

    [Fact]
    public void Nothing_comes_through_a_wall_or_that_somebody_would_mind_or_while_they_are_at_something()
    {
        game.Village.Walls.Add((new(-3, 0, -1), new(3, 3, -.9f)));
        Find("behind", new(0, 0, -1.4f), (Larder.Coin, 1));
        Find("whose", new(1, 0, 0), (Larder.Coin, 2));
        Find("free", new(-1, 0, 0), (Larder.Coin, 4));
        game.Add("latch", new(0, 0, .8f), new Tells(Tells.One("lift") with { Takes = 1 }));
        game.Arranged = (asking, uses) => { for (int i = 0; i < uses.Count; i++) if (asking.Of.Id == "whose") uses[i] = uses[i] with { Minded = true }; };
        Assert.Null(game.Uses.Begin(game.Player, "latch", "lift"));
        Step(Vector3.Zero, 5);
        Assert.Equal("", game.Larder.In(pack));
        Step(Vector3.Zero, 20);
        Assert.Equal("coin 4", game.Larder.In(pack));
        Assert.Empty(refused);
    }

    [Fact]
    public void A_step_with_many_finds_about_allocates_nothing()
    {
        pack.Carries = 0;
        for (int i = 0; i < 200; i++) Find($"find-{i}", new(i % 20 * .15f - 1.5f, 0, i / 20 * .15f - .7f), (Larder.Apple, 1));
        Step(Vector3.Zero, 3);
        Assert.InRange(refused.Count, 100, 200);
        long least = long.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int step = 0; step < 50; step++) gathers.Step();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
