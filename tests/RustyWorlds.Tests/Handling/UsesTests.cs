using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Handling;

public sealed class UsesTests
{
    private readonly Cottage game = new();

    /// <summary>Wandering #9811, #11289: one way to use a thing, with the same checks and the same news of it.</summary>
    [Fact]
    public void Everybody_uses_things_in_the_same_way()
    {
        Tells post = new(Tells.One("sniff"));
        game.Add("chest", new(0, 0, -1), new Lid());
        game.Add("post", new(0, 0, -3), post);
        ActorId keeper = game.Put("keeper", new(0, 0, -2)), wolf = game.Put("wolf", new(1, 0, -2));
        OneWish mind = new("open");
        game.Of(keeper).Add<IMind>(mind);
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
        Assert.Null(game.Uses.Begin(keeper, "chest", "shut"));
        Assert.Equal("You can't do that with it as it is now.", game.Uses.Begin(keeper, "chest", "shut")!.Why);
        Assert.Equal("It takes hands.", game.Uses.Begin(wolf, "chest")!.Why);
        Assert.Null(game.Uses.Begin(wolf, "post"));
        Assert.Equal(["player open chest: Done", "keeper shut chest: Done", "wolf sniff post: Done"], game.Told);
        Assert.Equal([(NewsKind.Used, "chest"), (NewsKind.Refused, "chest")], mind.Heard.Select(news => (news.Kind, news.Thing)));
        Assert.False(game.Of("chest").Get<Lid>().Open);
    }

    /// <summary>Dagger #9473: nearness is asked each time, from the outside of the body to the nearest side of the thing.</summary>
    [Fact]
    public void Near_enough_is_asked_each_time()
    {
        game.Add("chest", new(0, 0, -2), new Lid());
        // From .3 before the player to 1.7 is 1.4 m.
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
        game.Walk(game.Player, new(0, 0, .2f));
        Refusal refusal = game.Uses.Begin(game.Player, "chest")!;
        Assert.Equal((RefusalKind.TooFar, "It is 1.6 m away, and you have to be within 1.5 m."), (refusal.Kind, refusal.Why));
        Assert.Equal(refusal, game.Uses.WouldRefuse(game.Player, "chest"));
        Assert.True(game.Of("chest").Get<Lid>().Open);
        game.Add("rope", new(0, 0, -2), new Shape(new Extent(new(-.1f, 0, -.1f), new(.1f, 3, .1f))) { Reach = 2.5f }, 0, new Tells(Tells.One("pull")));
        Assert.Null(game.Uses.Begin(game.Player, "rope"));
        // On the shelf overhead it is out of reach, and not on one a little above their head.
        game.Add("jar", new(0, 3.2f, .2f), new Lid());
        game.Add("bowl", new(0, 4, .2f), new Lid());
        Assert.Null(game.Uses.Begin(game.Player, "jar"));
        Assert.Equal(RefusalKind.TooFar, game.Uses.Begin(game.Player, "bowl")!.Kind);
    }

    /// <summary>Wandering #10985: nothing is used through rock, a floor or a shut door.</summary>
    [Fact]
    public void Nothing_is_used_through_a_wall_or_a_floor()
    {
        game.Add("chest", new(0, 0, -1.5f), new Lid());
        game.Add("below", new(1, -1.2f, 0), new Lid());
        game.Village.Walls.Add((new(-3, 0, -1), new(3, 3, -.8f)));
        game.Village.Walls.Add((new(-3, -.2f, -3), new(3, 0, 3)));
        Assert.Equal("Something stands between you and it.", game.Uses.Begin(game.Player, "chest")!.Why);
        Assert.Equal("Something stands between you and it.", game.Uses.Begin(game.Player, "below")!.Why);
        // Over a low wall they reach.
        game.Village.Walls[0] = (new(-3, 0, -1), new(3, .9f, -.8f));
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
        // A chest that is solid itself doesn't stand in its own way.
        game.Village.Walls[0] = (new(-.4f, 0, -1.8f), new(.4f, .8f, -1.2f));
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
    }

    /// <summary>Dagger #9694: a thing in a wall is used from its open side, and the wall behind it doesn't hide it.</summary>
    [Fact]
    public void A_thing_with_one_open_side_is_used_from_there_alone()
    {
        game.Village.Walls.Add((new(-3, 0, -1.2f), new(3, 3, -1)));
        // Its board lies a little inside the wall, as an artist may leave it.
        game.Add("board", new(0, 1, -1.05f), new Shape(new Extent(new(-.4f, 0, -.05f), new(.4f, .6f, .02f))) { Facing = Vector3.UnitZ }, 0, new Tells(Tells.One("read")));
        Assert.Equal("board", game.At(new(.2f, 1.3f, -1.05f)));
        Assert.Null(game.Uses.Begin(game.Player, "board"));
        game.Sight.Look(game.Gaze, 0);
        Assert.True(game.Sight.Sees("board"));
        game.Village.Walls.Clear();
        game.Walk(game.Player, new(0, 0, -2));
        Assert.Null(game.At(new(.2f, 1.3f, -1.05f)));
        Assert.Equal("You can't get at it from this side.", game.Uses.Begin(game.Player, "board")!.Why);
        game.Sight.Look(game.Gaze, 0);
        Assert.False(game.Sight.Sees("board"));
    }

    /// <summary>A pick in the pocket comes before opening, for whoever has one, and only at what has a lock.</summary>
    [Fact]
    public void What_someone_carries_adds_a_use_and_can_come_first()
    {
        ActorId keeper = game.Put("keeper", new(0, 0, -2));
        game.Add("chest", new(0, 0, -1), new Lid(), new Latch());
        game.Add("barrel", new(1, 0, -1), new Lid());
        game.Of(game.Player).Give(new Pick());
        Assert.Equal("Pick the lock, Open", game.Offers(game.Player, "chest"));
        Assert.Equal("Open", game.Offers(keeper, "chest"));
        Assert.Equal("Open", game.Offers(game.Player, "barrel"));
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
        game.Step(20);
        Assert.Equal(["player pick chest: Began", "player pick chest: Done"], game.Told);
        Assert.Equal("Open", game.Offers(game.Player, "chest"));
        game.Of("chest").Get<Latch>().Shut = true;
        Assert.True(game.Of(game.Player).Take<Pick>());
        Assert.False(game.Of(game.Player).Take<Pick>());
        Assert.Equal("Open", game.Offers(game.Player, "chest"));
    }

    /// <summary>Dagger #9797, #11413: the hour and somebody's standing count at every use, and no part of it waits in a mode.</summary>
    [Fact]
    public void The_game_changes_what_is_offered_as_things_stand_now()
    {
        bool night = false;
        game.Add("door", new(0, 0, -1), new Lid(), new Tells(Tells.One("knock"), Tells.One("open", "Kick it in")));
        game.Arranged = (asking, uses) =>
        {
            if (!night || asking.Who != game.Player) return;
            for (int i = 0; i < uses.Count; i++) if (uses[i].Verb.Name == "open") uses[i] = uses[i] with { Words = "Break in", Minded = true };
            uses.Reverse();
        };
        // A verb is one use, and the first part that has it counts.
        Assert.Equal("Open, knock", game.Offers(game.Player, "door"));
        night = true;
        Assert.Equal("knock, Break in", game.Offers(game.Player, "door"));
        Assert.Equal("Open, knock", game.Offers(game.Put("keeper", new(0, 0, -2)), "door"));
        Assert.Null(game.Uses.Begin(game.Player, "door", "open"));
        Assert.True(game.All[^1].Minded);
    }

    [Fact]
    public void A_warning_or_a_quest_comes_first_once_and_then_the_use_is_asked_for_again()
    {
        bool quest = true;
        game.FirstOf = (asking, _) => quest && asking.Who == game.Player ? "The old man takes your arm." : null;
        game.Add("chest", new(0, 0, -1), new Lid(), new Warning("It says: keep out."));
        Assert.Null(game.Uses.WouldRefuse(game.Player, "chest"));
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
        Assert.False(game.Of("chest").Get<Lid>().Open);
        quest = false;
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
        Assert.Equal(["player open chest: Waits, It says: keep out.", "player open chest: Waits, The old man takes your arm.", "player open chest: Done"], game.Told);
    }

    [Theory]
    [InlineData("nothing", "Done")]
    [InlineData("is hit", "BrokeOff, A blow broke it off.")]
    [InlineData("walks off", "BrokeOff, It was too far away.")]
    [InlineData("strikes out", "BrokeOff, It was left for an attack.")]
    [InlineData("falls", "BrokeOff, Whoever was at it is down.")]
    [InlineData("lets go", "BrokeOff, It was let go.")]
    [InlineData("it goes", "BrokeOff, It isn't there any more.")]
    [InlineData("it is another", "BrokeOff, It isn't there any more.")]
    [InlineData("it changes", "BrokeOff, It isn't as it was. It would be \"Dig deeper\" now.")]
    public void What_takes_time_is_done_at_the_end_or_not_at_all(string what, string came)
    {
        foreach (string whose in new[] { "player", "keeper" })
        {
            Cottage game = new();
            ActorId who = whose == "player" ? game.Player : game.Put("keeper", new(0, 0, -2));
            Tells heap = new(Tells.One("dig") with { Takes = 1 });
            game.Add("heap", new(0, 0, -1), heap);
            Assert.Null(game.Uses.Begin(who, "heap"));
            game.Step(10);
            Assert.True(game.Uses.TryGetUnderway(who, out Underway at) && MathF.Abs(at.Into - .5f) < .001f && at.Takes == 1);
            Assert.Equal(RefusalKind.NotReady, game.Uses.Begin(who, "heap")!.Kind);
            if (what == "is hit") game.Village.Harm.Hurt(who, new Blow(1, "a stone"));
            if (what == "falls") game.Village.Harm.Hurt(who, Blow.Everything("a rock"));
            if (what == "walks off") game.Walk(who, new(0, 0, 3));
            if (what == "strikes out") Assert.True(game.Village.Strikes.Begin(who, "cut"));
            if (what == "lets go") game.Uses.Stop(who);
            if (what is "it goes" or "it is another") game.Things.Remove("heap");
            if (what == "it is another") game.Things.Restore([]);
            if (what == "it is another") game.Add("heap", new(0, 0, -1), heap);
            if (what == "it changes") heap.Offered[0] = heap.Offered[0] with { Words = "Dig deeper" };
            game.Step(9);
            Assert.Empty(heap.Done);
            game.Step(3);
            Assert.Equal([$"{whose} dig heap: Began", $"{whose} dig heap: {came}"], game.Told);
            Assert.Equal(what == "nothing" ? 1 : 0, heap.Done.Count);
            Assert.False(game.Uses.Busy(who));
        }
    }

    [Fact]
    public void Two_at_the_same_thing_each_have_their_own_time_and_the_second_finds_it_done()
    {
        ActorId keeper = game.Put("keeper", new(0, 0, -2));
        Tells heap = new(Tells.One("dig") with { Takes = .5f });
        heap.Does = _ => game.Things.Remove("heap");
        game.Add("heap", new(0, 0, -1), heap);
        Assert.Null(game.Uses.Begin(game.Player, "heap"));
        game.Step(2);
        Assert.Null(game.Uses.Begin(keeper, "heap"));
        game.Step(20);
        Assert.Equal(["player dig heap: Began", "keeper dig heap: Began", "player dig heap: Done", "keeper dig heap: BrokeOff, It isn't there any more."], game.Told);
    }

    /// <summary>Dagger #11405: what somebody chose is never done to another thing or in another way.</summary>
    [Fact]
    public void What_was_named_is_done_or_nothing_is()
    {
        game.Add("chest", new(0, 0, -1), new Lid());
        game.At(new(0, .5f, -1));
        Named open = game.Pointing.Named(0);
        Assert.Null(game.Uses.Begin(game.Player, open));
        Refusal refusal = game.Uses.Begin(game.Player, open)!;
        Assert.Equal((RefusalKind.Changed, "It isn't as it was, and that can't be done any more."), (refusal.Kind, refusal.Why));
        game.Things.Leave("chest");
        game.Things.Restore([]);
        game.Add("chest", new(0, 0, -1), new Lid());
        Assert.Equal("It isn't there any more.", game.Uses.Begin(game.Player, open)!.Why);
        Assert.False(game.Of("chest").Get<Lid>().Open);
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
    }

    [Fact]
    public void What_comes_to_nothing_says_why_and_changes_nothing()
    {
        game.Add("chest", new(0, 0, -1), new Lid { Stuck = true });
        game.Add("gate", new(1, 0, -1), new Tells(Tells.One("open") with { WhyNot = "It is barred." }));
        Assert.Equal("It is stuck.", game.Uses.Begin(game.Player, "chest")!.Why);
        Assert.Equal("It is barred.", game.Uses.Begin(game.Player, "gate")!.Why);
        Assert.Equal("You can't do that with it as it is now.", game.Uses.Begin(game.Player, "gate", "sing")!.Why);
        Assert.Equal(["player open chest: Failed, It is stuck."], game.Told);
        game.Add("stone", new(-1, 0, 0));
        Assert.Equal("There is nothing you can do with it.", game.Uses.Begin(game.Player, "stone")!.Why);
    }

    [Fact]
    public void A_part_that_goes_wrong_is_left_out_with_one_warning()
    {
        Tells sign = new(Tells.One("read"));
        game.Add("chest", new(0, 0, -1), sign, new Lid());
        sign.Fails = true;
        for (int i = 0; i < 3; i++) Assert.Equal("Open", game.Offers(game.Player, "chest"));
        Assert.Equal(["Tells of 'chest' is left out: the sign has lost its letters"], game.Warned);
        Tells bell = new(Tells.One("ring")) { Does = _ => throw new InvalidOperationException("the clapper is gone") };
        game.Add("bell", new(1, 0, -1), bell);
        Assert.Equal("Nothing comes of it.", game.Uses.Begin(game.Player, "bell")!.Why);
        Assert.Equal("", game.Offers(game.Player, "bell"));
        Assert.Equal(2, game.Warned.Count);
    }

    /// <summary>Dagger #11350 and #10119: a body is used where it lies, and for what the dead are good for.</summary>
    [Fact]
    public void People_are_used_like_things_the_dead_where_they_lie()
    {
        ActorId keeper = game.Put("keeper", new(0, 0, -1.5f));
        game.Of(keeper).Give(new Folk(game.Village.Ledger));
        Assert.Equal("keeper", game.At(new(0, 1.7f, -1.5f)));
        Assert.Equal("Talk", game.Offers(game.Player, "keeper"));
        Assert.Null(game.Uses.Begin(game.Player, "keeper"));
        game.Village.Harm.Hurt(keeper, Blow.Everything("a fall"));
        Assert.Equal("Search", game.Offers(game.Player, "keeper"));
        Assert.Null(game.At(new(0, 1.7f, -1.5f)));
        Assert.Equal("keeper", game.At(new(.5f, .1f, -1.5f)));
        Assert.Equal("You can't do that with it as it is now.", game.Uses.Begin(game.Player, "keeper", "talk")!.Why);
        Assert.Null(game.Uses.Begin(game.Player, "keeper"));
        Assert.Equal(["player talk keeper: Done", "player search keeper: Done"], game.Told);
        // They use nothing themselves any more, and nobody uses themselves.
        game.Add("chest", new(0, 0, -1), new Lid());
        Assert.Equal("You can't while you are down.", game.Uses.Begin(keeper, "chest")!.Why);
        List<Usable> near = [];
        game.Uses.Near(game.Player, game.Eyes, 3, near);
        Assert.DoesNotContain(near, one => one.Id == "player");
        game.Village.Roster.Hide(keeper, "taken away");
        Assert.False(game.Uses.TryGet("keeper", out _));
    }

    /// <summary>What it is heard from is this side of the thing, so a knock isn't deadened by the door that is knocked at.</summary>
    [Fact]
    public void A_use_is_heard_from_where_it_is_done()
    {
        game.Village.Walls.Add((new(-3, 0, -1.2f), new(3, 3, -1)));
        game.Add("door", new(0, 0, -1.1f), new Shape(new Extent(new(-.5f, 0, -.12f), new(.5f, 2, .12f))), 0, new Tells(Tells.One("knock") with { Carries = 12 }));
        Assert.Null(game.Uses.Begin(game.Player, "door"));
        Used knock = game.All[0];
        Assert.Equal(12, knock.Carries);
        Assert.Equal(1, game.Barriers.Heard(knock.Where, new(0, 1.6f, 3)));
        Assert.Equal(.5f, game.Barriers.Heard(knock.Where, new(0, 1.6f, -3)));
    }

    [Fact]
    public void A_use_under_way_is_heard_where_it_is_once_the_origin_has_moved()
    {
        game.Add("door", new(0, 0, -1.1f), Cottage.Box, 0, new Tells(Tells.One("pick") with { Takes = 1, Carries = 12 }));
        Assert.Null(game.Uses.Begin(game.Player, "door"));
        Vector3 from = game.All[^1].Where, by = new(-40, 0, 8);
        game.Things.MoveOrigin(by);
        game.Uses.MoveOrigin(by);
        game.Uses.Stop(game.Player);
        Assert.Equal((UsedHow.BrokeOff, from + by), (game.All[^1].How, game.All[^1].Where));
    }

    /// <summary>What there is to do with somebody: to talk while they are up, and to search them once they are dead.</summary>
    private sealed class Folk(Ledger ledger) : IOffersUses
    {
        private static readonly Use Talk = new(new Verb("talk", ""), "Talk"), Search = new(new Verb("search", ""), "Search");
        public IReadOnlyList<Verb> Verbs { get; } = [Talk.Verb, Search.Verb];
        public void Offer(in Asking asking, List<Use> uses) => uses.Add(ledger.FateOf(asking.Of.Person!.Value) == Fate.Alive ? Talk : Search);
        public string? Do(in Asking asking, Verb verb) => null;
    }
}
