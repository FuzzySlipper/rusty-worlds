using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// What the two games had already fixed about the people and creatures in them, one test for each thing that isn't tested
/// beside what it belongs to. The table in docs/actors.md names the tasks.
/// </summary>
public sealed class FixesTests
{
    private static readonly ActorOrigin One = ActorOrigin.Seeded(Hamlet.Gate, "guard"), Other = ActorOrigin.Named("captain");

    [Theory]
    [InlineData("joined", false)]
    [InlineData("joined", true)]
    [InlineData("moved", false)]
    [InlineData("moved", true)]
    public void Someone_who_joined_you_or_moved_is_never_also_at_home(string how, bool saved)
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard(), leader = Leader(game);
        game.Roster.Send(guard, how == "joined" ? Whereabouts.InCompanyOf(leader) : Whereabouts.At(new Spot(Hamlet.Mill, new(9, 0, 9))));
        if (how == "joined") game.Roster.Send(leader, Whereabouts.At(new Spot(Hamlet.Mill, new(9, 0, 9))));
        game.Roster.Step(1);
        if (saved)
        {
            game = new Hamlet(game.Ledger.Read(), 1);
            game.Roster.Belong(Hamlet.Mill, []);
        }
        for (int visit = 0; visit < 3; visit++)
        {
            Assert.Equal(guard, game.PutGuard());
            Assert.Single(game.Roster.Here, who => who == guard);
            Assert.Equal(Hamlet.Mill, game.Roster.Where(guard)?.Place);
        }
    }

    [Fact]
    public void Two_people_of_one_side_are_not_taken_for_each_other_when_one_moves()
    {
        Hamlet game = new();
        ActorId moved = game.Ledger.Know(One), stays = game.Ledger.Know(Other);
        game.Roster.Belong(Hamlet.Gate, [new(One, Hamlet.Post), new(Other, Hamlet.Post with { Feet = new(4, 0, 3) })]);
        game.Roster.Step(0);
        foreach (ActorId who in (ActorId[])[moved, stays]) Actor(game, who).Add(new Side("watch"));
        game.Harm.Hurt(stays, new Blow(4, "bite"));
        game.Roster.Send(moved, Whereabouts.At(new Spot(Hamlet.Mill, new(9, 0, 9))));
        game.Roster.Step(1);

        Assert.NotEqual(moved, stays);
        Assert.Equal((Hamlet.Mill, Hamlet.Gate), (game.Roster.Where(moved)?.Place, game.Roster.Where(stays)?.Place));
        Assert.Equal((10, 16), (game.LifeOf(moved), game.LifeOf(stays)));
        Assert.Equal([One, Other], game.Ledger.Read().Entries.Select(entry => entry.Origin).OrderBy(origin => origin.Kind));
    }

    [Fact]
    public void A_guard_promoted_on_the_spot_has_the_same_number_name_and_place_after_a_save()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        game.Harm.Hurt(guard, new Blow(4, "bite"));
        Actor(game, guard).Replace(new Trade("captain"));
        game.Harm.Renew(guard, game.Numbers("captain"), Renewal.Kept, "promoted");

        Hamlet later = new(game.Ledger.Read());
        Assert.Equal(guard, later.PutGuard());
        Assert.Equal((guard, One, Hamlet.Post), (Assert.Single(later.Roster.Here), later.Ledger.OriginOf(guard), later.Roster.Where(guard)!.Value));
        Assert.Equal(("captain", 16), (Actor(later, guard).Get<Trade>().Name, later.LifeOf(guard)));
    }

    [Fact]
    public void A_hireling_who_turned_on_you_is_still_hostile_after_a_save()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard(), leader = Leader(game);
        Actor(game, guard).Add(new Side("party"));
        Actor(game, leader).Add(new Side("party"));
        game.Roster.Send(guard, Whereabouts.InCompanyOf(leader));
        game.Roster.Step(1);
        Assert.Equal(Attitude.Friendly, game.Sides.Of(guard, leader));
        game.Ledger.Hold(guard, leader, Attitude.Hostile);
        game.Roster.Send(guard, Whereabouts.At(game.Roster.Where(guard)!.Value));

        Hamlet later = new(game.Ledger.Read(), 1);
        later.Roster.Belong(Hamlet.Gate, [new(Other, Hamlet.Post)]);
        later.PutGuard();
        Assert.Equal(Attitude.Hostile, later.Sides.Of(guard, leader));
        Assert.Null(later.Ledger.WhereaboutsOf(guard)?.With);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Someone_removed_while_others_are_being_set_down_does_not_break_the_arrival(bool theLastOne)
    {
        Hamlet game = new();
        ActorOrigin[] all = [One, Other, ActorOrigin.Named("child")];
        ActorId gone = game.Ledger.Know(theLastOne ? all[2] : all[0]);
        game.OnCame = who =>
        {
            if (who == game.Ledger.Know(all[1])) game.Roster.Remove(gone, "a quest");
        };
        game.Roster.Belong(Hamlet.Gate, all.Select((who, i) => new Placing(who, Hamlet.Post with { Feet = new(i, 0, 0) })));
        game.Roster.Step(1);
        game.Roster.Step(2);
        Assert.Equal(2, game.Roster.Here.Count);
        Assert.DoesNotContain(gone, game.Roster.Here);
        Assert.Equal(Fate.Removed, game.Ledger.FateOf(gone));
    }

    [Fact]
    public void Those_who_arrive_where_you_are_not_wait_there_and_never_join_the_fight_where_you_are()
    {
        Hamlet game = new() { MindOf = _ => new OneWish("cut") };
        game.PutGuard();
        game.Grounds[Hamlet.Mill] = Ground.Elsewhere;
        ActorId raider = game.Roster.Make(ActorOrigin.Made("captain", Hamlet.Mill, 1), new Spot(Hamlet.Mill, Hamlet.Post.Feet));
        for (int step = 1; step < 10; step++)
        {
            game.Roster.Step(step);
            game.Minds.Step(.1f);
        }
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(raider));
        Assert.DoesNotContain(raider, game.Wishes.Keys);

        // They are there when you come, and nowhere else.
        game.Grounds[Hamlet.Mill] = Ground.Ready;
        game.Roster.Belong(Hamlet.Mill, []);
        game.Roster.Step(10);
        Assert.Equal((Presence.Awake, Hamlet.Mill), (game.Roster.PresenceOf(raider), game.Roster.Where(raider)?.Place));
    }

    [Fact]
    public void A_pack_whose_ground_is_half_loaded_gets_the_rest_when_it_loads()
    {
        bool loaded = false;
        Hamlet game = new() { Half = spot => loaded || spot.Feet.X < 2 ? Ground.Ready : Ground.Loading };
        Herd herd = game.Ledger.KnowHerd("captain", 4);
        Placing[] pack = [.. herd.Members.Select((member, i) => new Placing(member, new Spot(Hamlet.Gate, new(i, 0, 0))))];
        game.Roster.Belong(Hamlet.Gate, pack);
        game.Roster.Step(1);
        Assert.Equal(2, game.Roster.Here.Count);
        // Asking again meanwhile makes nobody twice.
        game.Roster.Belong(Hamlet.Gate, pack);
        game.Roster.Step(2);
        Assert.Equal(2, game.Roster.Here.Count);
        loaded = true;
        game.Roster.Step(3);
        Assert.Equal(pack.Select(one => game.Ledger.Know(one.Who)).Order(), game.Roster.Here.Order());
        Assert.Equal(4, herd.Count);
    }

    [Fact]
    public void A_ghost_is_sent_away_and_raised_again_without_counting_as_dead()
    {
        Hamlet game = new();
        ActorId ghost = game.PutGuard();
        game.Harm.Hurt(ghost, new Blow(4, "salt"));
        for (int night = 0; night < 3; night++)
        {
            game.Roster.Send(ghost, Whereabouts.Nowhere("laid to rest"));
            game.Roster.Step(night + .5);
            Assert.Empty(game.Roster.Here);
            game = new Hamlet(game.Ledger.Read(), night + .5) { OnCatchUp = (_, _) => { } };
            game.PutGuard();
            Assert.Empty(game.Roster.Here);
            game.Roster.Send(ghost, Whereabouts.At(new Spot(Hamlet.Gate, new(night, 0, 0))));
            game.Roster.Step(night + 1);
            Assert.Equal([ghost], game.Roster.Here);
            Assert.Equal((Fate.Alive, 6), (game.Ledger.FateOf(ghost), game.LifeOf(ghost)));
            Assert.DoesNotContain(game.Told, told => told.Contains("Dead") || told.Contains("removed"));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_oldest_bodies_are_cleared_first_also_after_a_save(bool saved)
    {
        Hamlet game = new();
        List<ActorId> died = [];
        // Made in one order and killed in another, so that a number can't stand in for an age.
        ActorId[] made = [.. Enumerable.Range(0, 5).Select(i => game.Roster.Make(ActorOrigin.Made("child", Hamlet.Gate, (ulong)i), new Spot(Hamlet.Gate, new(i, 0, 0))))];
        game.Roster.Step(1);
        foreach (int i in (int[])[3, 0, 4, 1, 2])
        {
            game.Roster.Step(game.Roster.Now + 10);
            game.Harm.Hurt(made[i], Blow.Everything("bite"));
            died.Add(made[i]);
        }
        if (saved)
        {
            game = new Hamlet(game.Ledger.Read(), game.Roster.Now);
            game.Roster.Belong(Hamlet.Gate, []);
            game.Roster.Step(game.Roster.Now);
            Assert.Equal(5, game.Roster.Here.Count);
        }
        game.Roster.ClearOldest(Hamlet.Gate, 2);
        game.Roster.Step(game.Roster.Now + 1);
        Assert.Equal(died[3..].Order(), game.Roster.Here.Order());
        Assert.All(died[..3], who => Assert.False(game.Ledger.Knows(who)));
    }

    [Fact]
    public void Someone_made_after_another_was_forgotten_never_has_their_number()
    {
        Hamlet game = new();
        HashSet<ActorId> numbers = [];
        for (int i = 0; i < 20; i++)
        {
            ActorId raider = game.Roster.Make(ActorOrigin.Made("child", Hamlet.Gate, 7), Hamlet.Post);
            Assert.True(numbers.Add(raider));
            game.Roster.Step(i);
            game.Harm.Hurt(raider, Blow.Everything("bite"));
            game.Roster.ClearBody(raider);
            game.Roster.Step(i + .5);
            Assert.False(game.Ledger.Knows(raider));
            if (i % 5 == 0) game = new Hamlet(game.Ledger.Read(), i + .5);
        }
    }

    /// <summary>What someone has used up is the game's own, and comes back by the clock: none of it while asleep has passed unseen, and none counts twice.</summary>
    [Fact]
    public void What_was_spent_stays_spent_while_asleep_and_recovers_with_nobody_there()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        game.Harm.Hurt(guard, new Blow(8, "a spell of his own"));
        game.Roster.Sleep(guard);
        game.Roster.Step(1);
        Assert.Equal(Presence.Asleep, game.Roster.PresenceOf(guard));
        Assert.True(game.Roster.TryGet(guard, out Actor? asleep));
        double before = asleep.Get<Rusty.Engine.Mechanics.StatsComponent>().GetTrack(Hamlet.Life).Current;
        for (int step = 2; step < 100; step++) game.Roster.Step(step);
        Assert.Equal(before, asleep.Get<Rusty.Engine.Mechanics.StatsComponent>().GetTrack(Hamlet.Life).Current);

        // Gone four minutes and come back: a point a minute, for all the time since he fell asleep.
        game.Roster.LeaveAll(Hamlet.Gate);
        game.Roster.Step(101);
        game.Roster.Step(301);
        game.PutGuard();
        Assert.Equal(2 + 300 / 60.0, game.LifeOf(guard), 6);
    }

    private static ActorId Leader(Hamlet game)
    {
        game.Roster.Send(game.Ledger.Know(Other), Whereabouts.At(Hamlet.Post with { Feet = new(5, 0, 5) }));
        game.Roster.Step(game.Roster.Now);
        return game.Ledger.Know(Other);
    }

    private static Actor Actor(Hamlet game, ActorId who) => game.Roster.TryGet(who, out Actor? actor) ? actor : throw new InvalidOperationException($"{who} isn't here.");
}
