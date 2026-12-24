using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>Coming, going, being sent and being gone, and what a save has of it at any moment.</summary>
public sealed class ComingAndGoingTests
{
    private static readonly ActorOrigin Captain = ActorOrigin.Seeded(Hamlet.Gate, "captain");
    private static readonly Spot Mill = new(Hamlet.Mill, new Vector3(50, 0, 0));

    [Fact]
    public void Someone_keeping_company_can_be_asked_about_after_a_load_though_nothing_happened_to_the_other()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard(), captain = game.Ledger.Know(Captain);
        game.Roster.Send(guard, Whereabouts.InCompanyOf(captain));
        Hamlet loaded = new(game.Ledger.Read());
        Assert.Null(loaded.Roster.Where(guard));
        Assert.Equal([guard, captain], new[] { guard, captain }.Where(loaded.Ledger.Knows));
        Assert.Throws<ArgumentException>(() => game.Roster.Send(captain, Whereabouts.InCompanyOf(guard)));
    }

    [Fact]
    public void What_was_asked_just_before_a_save_is_in_it()
    {
        ActorId guard = default;
        Hamlet After(Action<Hamlet> asked)
        {
            Hamlet game = new();
            guard = game.PutGuard();
            game.Harm.Hurt(guard, new Blow(1, "bite"));
            asked(game);
            // Until the next step they are still here, and the save says what is to be.
            Assert.NotEqual(Presence.Away, game.Roster.PresenceOf(guard));
            return new Hamlet(game.Ledger.Read());
        }
        Assert.Equal(Fate.Removed, After(game => game.Roster.Remove(guard, "sailed")).Ledger.FateOf(guard));
        Assert.Equal(Mill, After(game => game.Roster.Send(guard, Whereabouts.At(Mill))).Roster.Where(guard));
        Assert.Equal("held", After(game => game.Roster.Send(guard, Whereabouts.Nowhere("held"))).Ledger.WhereaboutsOf(guard)!.Why);
        Assert.Equal("cleared", After(game =>
        {
            game.Harm.Hurt(guard, Blow.Everything("bite"));
            game.Roster.ClearBody(guard);
        }).Ledger.WhereaboutsOf(guard)!.Why);
    }

    [Fact]
    public void Someone_removed_goes_with_a_reason_and_without_a_death()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        Assert.Throws<ArgumentException>(() => game.Roster.Remove(guard, " "));
        game.Told.Clear();
        game.Roster.Remove(guard, "sailed");
        game.Roster.Remove(guard, "sailed again");
        game.Roster.Step(1);
        Assert.Equal([$"{guard} removed: sailed", $"{guard} going: Removed, life 10"], game.Told);
        game.PutGuard();
        Assert.Empty(game.Roster.Here);
        Assert.Equal(0, game.Harm.Hurt(guard, new Blow(1, "bite")).Amount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Someone_removed_or_cleared_away_is_as_gone_after_a_save_as_before(bool removed)
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        if (!removed) game.Harm.Hurt(guard, Blow.Everything("bite"));
        if (removed) game.Roster.Remove(guard, "sailed");
        else game.Roster.ClearBody(guard);
        game.Roster.Step(1);
        for (int load = 0; load < 3; load++)
        {
            game.PutGuard();
            Assert.Empty(game.Roster.Here);
            Assert.Throws<InvalidOperationException>(() => game.Roster.Send(guard, null));
            game = new Hamlet(game.Ledger.Read());
        }
        Assert.Equal(removed ? Fate.Removed : Fate.Dead, game.Ledger.FateOf(guard));
    }

    [Fact]
    public void Someone_going_through_a_door_goes_whole_and_takes_their_company()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        game.Roster.Belong(Hamlet.Gate, [new(Captain, Hamlet.Post)]);
        ActorId left = game.Roster.Make(ActorOrigin.Made("guard"), Hamlet.Post);
        game.Roster.Step(0);
        ActorId captain = game.Ledger.Know(Captain);
        game.Roster.Send(captain, Whereabouts.InCompanyOf(guard));
        EntityId[] before = [Entity(guard), Entity(captain)];

        // The place behind them is left in the same breath, before or after.
        game.Roster.LeaveAll(Hamlet.Gate);
        game.Roster.Send(guard, Whereabouts.At(Mill));
        game.Roster.Step(1);
        Assert.Equal((before[0], before[1]), (Entity(guard), Entity(captain)));
        Assert.Equal((Hamlet.Mill, Hamlet.Mill), (game.Roster.Where(guard)!.Value.Place, game.Roster.Where(captain)!.Value.Place));
        Assert.Equal(2, game.Roster.Awake.Length);
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(left));
        game.Roster.Send(guard, Whereabouts.At(Hamlet.Post));
        game.Roster.LeaveAll(Hamlet.Mill);
        game.Roster.Step(2);
        Assert.Equal((before[0], before[1]), (Entity(guard), Entity(captain)));
        Assert.DoesNotContain(game.Told, line => line.StartsWith($"{guard} going"));

        EntityId Entity(ActorId who) => game.Roster.TryGet(who, out Actor? actor) ? actor.Entity : default;
    }

    [Fact]
    public void They_wait_whole_while_the_ground_beyond_loads_and_live_through_the_wait_once()
    {
        Hamlet game = new() { Grounds = { [Hamlet.Mill] = Ground.Loading } };
        ActorId guard = game.PutGuard();
        game.Roster.Belong(Hamlet.Gate, [new(Captain, Hamlet.Post)]);
        game.Roster.Step(0);
        ActorId captain = game.Ledger.Know(Captain);
        game.Roster.Send(captain, Whereabouts.InCompanyOf(guard));
        game.Harm.Hurt(guard, new Blow(5, "bite"));
        game.Roster.TryGet(guard, out Actor? before);
        game.Roster.Send(guard, Whereabouts.At(Mill));
        game.Roster.LeaveAll(Hamlet.Gate);
        for (int now = 0; now <= 60; now += 30) game.Roster.Step(now);
        Assert.Equal((Presence.Asleep, Presence.Asleep), (game.Roster.PresenceOf(guard), game.Roster.PresenceOf(captain)));
        Assert.Equal(Mill, new Hamlet(game.Ledger.Read(), 60).Roster.Where(guard));

        game.Grounds[Hamlet.Mill] = Ground.Ready;
        game.Roster.Step(120);
        game.Roster.Step(120);
        Assert.True(game.Roster.TryGet(guard, out Actor? after));
        Assert.Equal(before!.Entity, after.Entity);
        Assert.Equal((Mill, Hamlet.Mill), (game.Roster.Where(guard), game.Roster.Where(captain)!.Value.Place));
        Assert.Equal((Presence.Awake, Presence.Awake), (game.Roster.PresenceOf(guard), game.Roster.PresenceOf(captain)));
        Assert.Equal([$"{guard} caught up 120 here"], game.Told.Where(line => line.StartsWith($"{guard} caught")));
        Assert.Equal(7, game.LifeOf(guard));
    }

    [Theory]
    [InlineData(Hamlet.Gate)]
    [InlineData(Hamlet.Mill)]
    public void Where_there_is_no_room_the_game_is_told_and_they_stay_where_they_stood(string place)
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        game.HasRoom = _ => false;
        game.Roster.Send(guard, Whereabouts.At(new Spot(place, Vector3.Zero)));
        game.Roster.Step(1);
        Assert.Contains($"{guard} had no room", game.Told);
        Assert.Equal((Hamlet.Post, Presence.Awake), (game.Roster.Where(guard), game.Roster.PresenceOf(guard)));
        Assert.Empty(game.Ledger.Read().Entries);
    }

    [Fact]
    public void A_grudge_against_someone_forgotten_is_forgotten()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard(), wolf = game.Roster.Make(ActorOrigin.Made("guard", Hamlet.Gate), Hamlet.Post);
        game.Roster.Step(1);
        game.Ledger.Hold(guard, wolf, Attitude.Hostile);
        game.Harm.Hurt(wolf, Blow.Everything("bite"));
        game.Roster.ClearBody(wolf);
        Assert.DoesNotContain(game.Ledger.Read().Entries, entry => entry.Id == wolf);
        game.Roster.Step(2);
        Assert.Empty(game.Ledger.Read().Entries);
        Assert.Null(game.Ledger.FateIfKnown(wolf));
    }

    [Fact]
    public void Someone_healed_while_away_leaves_nothing_in_the_save()
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        game.Harm.Hurt(guard, new Blow(4, "bite"));
        game.Roster.Leave(guard);
        game.Roster.Step(0);
        game.Roster.Step(6000);
        Assert.Equal(10, game.LifeOf(guard));
        Assert.Empty(game.Ledger.Read().Entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Time_asleep_here_and_time_away_are_told_apart_and_each_counts_once(bool saved)
    {
        Hamlet game = new();
        ActorId guard = game.PutGuard();
        game.Harm.Hurt(guard, new Blow(9, "bite"));
        game.Roster.Sleep(guard);
        game.Roster.Step(0);
        game.Roster.Step(60);
        if (saved) game = new Hamlet(game.Ledger.Read(), 60);
        else
        {
            game.Roster.Leave(guard);
            game.Roster.Step(60);
        }
        game.Told.Clear();
        game.Roster.Step(180);
        game.Roster.Belong(Hamlet.Gate, [new(ActorOrigin.Seeded(Hamlet.Gate, "guard"), Hamlet.Post)]);
        game.Roster.Step(180);
        Assert.Equal([$"{guard} caught up 60 here", $"{guard} caught up 120 away"], game.Told.Where(line => line.Contains("caught")));
        Assert.Equal(4, game.LifeOf(guard));
    }

    [Fact]
    public void Those_near_a_point_are_found_where_they_stand_now_and_only_in_their_own_scene()
    {
        Hamlet game = new() { Alone = Hamlet.Mill };
        ActorId guard = game.PutGuard(), below = game.Roster.Make(ActorOrigin.Made("captain"), new Spot(Hamlet.Mill, Hamlet.Post.Feet));
        ActorId[] crowd = [.. Enumerable.Range(0, 200).Select(i => game.Roster.Make(ActorOrigin.Made("guard"), new Spot(Hamlet.Gate, new Vector3(i * 3 + 20, 0, i % 7))))];
        game.Roster.Step(0);
        Nearby found = new();
        Assert.Equal([guard], Near(Hamlet.Post.Feet, 2));
        Assert.Equal(crowd.Take(4), Near(new Vector3(24, 1, 2), 6).Order());

        game.Roster.Send(crowd[150], Whereabouts.At(Hamlet.Post with { Feet = Hamlet.Post.Feet + Vector3.UnitX }));
        game.Roster.Leave(crowd[0]);
        game.Roster.Hide(crowd[1], "indoors");
        game.Harm.Hurt(crowd[2], Blow.Everything("bite"));
        game.Roster.Step(1);
        Assert.Equal(new HashSet<ActorId> { guard, crowd[150] }, Near(Hamlet.Post.Feet, 2).ToHashSet());
        Assert.Equal([crowd[2], crowd[3]], Near(new Vector3(24, 1, 2), 6).Order());
        Assert.Equal((Fate.Dead, true), (found.All[0].Who == crowd[2] ? found.All[0].Fate : found.All[1].Fate, found.Any(walker => walker.Down)));
        game.Roster.Show(crowd[1]);
        Assert.Equal(3, Near(new Vector3(24, 1, 2), 6).Length);
        Assert.Equal(200, Near(Vector3.Zero, 10_000).Length);

        // The scene's origin moves, and everyone is found the same distance off.
        game.Offset = new Vector3(-1000, 0, 0);
        foreach (ActorId who in game.Roster.Here)
        {
            game.Roster.TryGet(who, out Actor? actor);
            Transform transform = game.Store.Get(actor!.Entity, EngineComponentTypes.Transform);
            game.Store.Set(actor.Entity, EngineComponentTypes.Transform, transform with { Translation = transform.Translation + game.Offset });
        }
        game.Roster.OriginMoved();
        Assert.Empty(Near(Hamlet.Post.Feet, 2));
        Assert.Equal(new HashSet<ActorId> { guard, crowd[150] }, Near(Hamlet.Post.Feet + game.Offset, 2).ToHashSet());
        Assert.Equal(Hamlet.Post.Feet, game.Roster.Where(guard)!.Value.Feet);
        Assert.Equal(Hamlet.Mill, game.Roster.Where(below)!.Value.Place);

        ActorId[] Near(Vector3 at, float reach)
        {
            game.Roster.Near(Hamlet.Gate, at, reach, found);
            return [.. found.All.ToArray().Select(standing => standing.Who)];
        }
    }

    [Fact]
    public void What_is_bound_to_someone_is_told_however_they_go()
    {
        foreach ((Action<Hamlet, ActorId> go, Loosening why) in new (Action<Hamlet, ActorId>, Loosening)[]
        {
            ((game, who) => game.Roster.Sleep(who), Loosening.Asleep),
            ((game, who) => game.Roster.Leave(who), Loosening.Left),
            ((game, who) => game.Roster.LeaveAll(Hamlet.Gate), Loosening.Left),
            ((game, who) => game.Roster.Send(who, Whereabouts.At(Mill)), Loosening.Moved),
            ((game, who) => game.Roster.Remove(who, "sailed"), Loosening.Removed),
            ((game, who) => game.Harm.Hurt(who, Blow.Everything("bite")), Loosening.Died),
        })
        {
            Hamlet game = new();
            ActorId guard = game.PutGuard();
            Tie seal = new(true), spell = new(false);
            game.Roster.Ties.Bind(guard, seal);
            game.Roster.Ties.Bind(guard, spell);
            go(game, guard);
            game.Roster.Step(1);
            Assert.Equal([(why, 10d - (why == Loosening.Died ? 10 : 0))], seal.Heard);
            Assert.Equal(seal.Heard, spell.Heard);
            Assert.Equal(why == Loosening.Removed ? [] : [spell], game.Roster.Ties.Of(guard));
        }
    }

    private sealed class Tie(bool ends) : ITie
    {
        internal List<(Loosening, double)> Heard { get; } = [];

        public bool Ends(ActorId who, Actor actor, Loosening why)
        {
            Heard.Add((why, actor.Get<Rusty.Engine.Mechanics.StatsComponent>().GetTrack(Hamlet.Life).Current));
            return ends;
        }
    }
}
