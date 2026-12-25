using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>A place that is grown anew has whole herds again, whatever became of the old ones.</summary>
public sealed class ForgottenHerdTests
{
    private const string Bats = "bats/3", Moles = "moles/3", Cave = "cave";

    [Theory]
    [InlineData(7)]
    [InlineData(3)]
    [InlineData(9)]
    public void Named_again_in_the_same_breath_it_is_whole_whatever_became_of_its_members_and_wherever_they_were(int begins)
    {
        Hamlet game = Underground();
        ActorId guard = game.PutGuard();
        ActorId[] bats = Come(game, Bats, 7);
        game.Harm.Hurt(bats[0], Blow.Everything("arrow"));
        game.Harm.Hurt(bats[1], new Blow(2, "arrow"));
        game.Roster.Sleep(bats[2]);
        game.Harm.Hurt(bats[3], new Blow(2, "arrow"));
        game.Roster.Leave(bats[3]);
        game.Roster.Send(bats[4], Whereabouts.InCompanyOf(guard));
        game.Harm.Hurt(bats[5], Blow.Everything("arrow"));
        game.Roster.ClearBody(bats[5]);
        game.Harm.Hurt(bats[6], Blow.Everything("arrow"));
        game.Roster.Step(10);
        // One is on its way back when the cave goes, and a body is cleared away in the same breath.
        game.Roster.Send(bats[3], Whereabouts.At(new Spot(Cave, Vector3.One)));
        game.Roster.ClearBody(bats[6]);

        game.Roster.ForgetHerd(Bats, "the cave was grown anew");
        Assert.DoesNotContain(bats, game.Ledger.Knows);
        Assert.Equal([guard], game.Roster.Here);
        ActorId[] again = Come(game, Bats, begins);
        Assert.Equal((begins, 0, null), (game.Ledger.KnowHerd(Bats, begins).Count, game.Ledger.KnowHerd(Bats, begins).Lost, game.Ledger.KnowHerd(Bats, begins).Since));
        Assert.Equal(begins, again.Length);
        Assert.All(again, bat => Assert.Equal((Fate.Alive, Presence.Awake, 5d), (game.Ledger.FateOf(bat), game.Roster.PresenceOf(bat), game.LifeOf(bat))));
        game.Roster.Step(20);
        Assert.Equal(begins + 1, game.Roster.Here.Count);
        Assert.Equal((0, 0), (game.Ledger.Read().Entries.Count, game.Ledger.Read().Herds.Count));
    }

    [Fact]
    public void Losses_from_before_a_save_are_forgotten_and_stay_so()
    {
        Hamlet game = Underground();
        ActorId[] bats = Come(game, Bats, 4);
        foreach (ActorId bat in bats) game.Harm.Hurt(bat, Blow.Everything("arrow"));
        Hamlet loaded = Underground(game.Ledger.Read());
        Assert.Equal(0, loaded.Ledger.KnowHerd(Bats, 4).Count);
        loaded.Roster.ForgetHerd(Bats, "the cave was grown anew");
        Hamlet later = Underground(loaded.Ledger.Read());
        Assert.Equal((4, 4), (Come(loaded, Bats, 4).Length, Come(later, Bats, 4).Length));
    }

    [Fact]
    public void Nobody_holds_anything_toward_them_or_is_bound_to_them_and_whoever_went_with_one_stays_where_it_was()
    {
        Hamlet game = Underground();
        ActorId guard = game.PutGuard();
        ActorId[] bats = Come(game, Bats, 2);
        game.Ledger.Hold(guard, bats[0], Attitude.Hostile);
        Rope rope = new();
        game.Roster.Ties.Bind(bats[0], rope);
        game.Roster.Send(guard, Whereabouts.InCompanyOf(bats[1]));
        game.Roster.Step(1);

        game.Roster.ForgetHerd(Bats, "the cave was grown anew");
        Come(game, Bats, 2);
        Assert.Null(game.Ledger.Holds(guard, bats[0]));
        Assert.Equal([Loosening.Removed], rope.Told);
        Assert.Empty(game.Roster.Ties.Of(bats[0]));
        Assert.Null(game.Ledger.WhereaboutsOf(guard)?.With);
        Assert.Contains(guard, game.Roster.Here);
    }

    [Fact]
    public void After_a_load_nobody_holds_anything_toward_one_that_nothing_had_happened_to()
    {
        Hamlet game = Underground();
        ActorId guard = game.PutGuard(), bat = Come(game, Bats, 2)[0];
        game.Ledger.Hold(guard, bat, Attitude.Hostile);
        for (int load = 0; load < 2; load++) game = Underground(game.Ledger.Read());
        Assert.Equal(Attitude.Hostile, game.Ledger.Holds(guard, bat));

        game.Roster.ForgetHerd(Bats, "the cave was grown anew");
        Assert.Equal(bat, Come(game, Bats, 2)[0]);
        Assert.Null(game.Ledger.Holds(guard, bat));
        LedgerState<Kept, string> saved = game.Ledger.Read();
        Assert.Empty(saved.Entries);
        Assert.Null(Underground(saved).Ledger.FateIfKnown(guard));
    }

    [Fact]
    public void After_a_load_a_herd_the_game_has_not_named_yet_is_forgotten_with_its_wounded()
    {
        Hamlet game = Underground();
        ActorId bat = Come(game, Bats, 2)[1];
        game.Harm.Hurt(bat, new Blow(2, "arrow"));
        Hamlet loaded = Underground(game.Ledger.Read());
        Assert.True(loaded.Ledger.Knows(bat));
        loaded.Roster.ForgetHerd(Bats, "the cave was grown anew");
        Assert.False(loaded.Ledger.Knows(bat));
        LedgerState<Kept, string> saved = loaded.Ledger.Read();
        Assert.Equal((0, 0), (saved.Entries.Count, saved.Herds.Count));
        Assert.Equal((5, 5d), (Come(loaded, Bats, 5).Length, loaded.LifeOf(bat)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_is_still_bound_to_one_who_left_is_told_while_it_can_be_read_and_is_not_bound_to_the_new_one(bool killed)
    {
        Hamlet game = Underground();
        ActorId bat = Come(game, Bats, 2)[0];
        Rope rope = new();
        game.Roster.Ties.Bind(bat, rope);
        game.Harm.Hurt(bat, killed ? Blow.Everything("arrow") : new Blow(2, "arrow"));
        game.Roster.Leave(bat);
        game.Roster.Step(1);
        Assert.Equal([rope], game.Roster.Ties.Of(bat));

        game.Roster.ForgetHerd(Bats, "the cave was grown anew");
        Assert.Equal(bat, Come(game, Bats, 2)[0]);
        Assert.Empty(game.Roster.Ties.Of(bat));
        Assert.Equal(killed ? [Loosening.Died, Loosening.Left, Loosening.Cleared] : [Loosening.Left, Loosening.Removed], rope.Told);
        Assert.Equal(killed ? 0 : 3, rope.Life);
        Assert.Equal(5, game.LifeOf(bat));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Someone_away_who_is_removed_or_cleared_the_ordinary_way_has_their_ties_told_once_too(bool removed)
    {
        Hamlet game = Underground();
        ActorId guard = game.PutGuard();
        Rope rope = new();
        game.Roster.Ties.Bind(guard, rope);
        game.Harm.Hurt(guard, removed ? new Blow(4, "bite") : Blow.Everything("bite"));
        game.Roster.Leave(guard);
        game.Roster.Step(1);
        rope.Told.Clear();
        int caughtUp = 0;
        game.OnCatchUp = (_, _) => caughtUp++;
        if (removed) game.Roster.Remove(guard, "sailed");
        else game.Roster.ClearBody(guard);
        game.Roster.Step(2);
        Assert.Equal([removed ? Loosening.Removed : Loosening.Cleared], rope.Told);
        Assert.Equal(removed ? 6 : 0, rope.Life);
        Assert.Empty(game.Roster.Ties.Of(guard));
        // They are read as they left, and not worked out up to now: nothing may become of someone who is gone.
        Assert.Equal(0, caughtUp);
    }

    [Fact]
    public void Other_herds_and_other_people_are_left_alone()
    {
        Hamlet game = Underground();
        ActorId guard = game.PutGuard();
        ActorId[] moles = Come(game, Moles, 3), all = Come(game, Bats, 2);
        game.Harm.Hurt(guard, new Blow(1, "bite"));
        game.Harm.Hurt(moles[0], Blow.Everything("arrow"));
        game.Harm.Hurt(moles[1], new Blow(1, "arrow"));
        game.Told.Clear();
        game.Roster.ForgetHerd(Bats, "the cave was grown anew");
        game.Roster.Step(1);
        Assert.Equal((2, 9d, 4d), (game.Ledger.KnowHerd(Moles, 3).Count, game.LifeOf(guard), game.LifeOf(moles[1])));
        Assert.All(game.Told, line => Assert.Contains(all, bat => line.StartsWith($"{bat} ", StringComparison.Ordinal)));
        Assert.Equal(4, game.Roster.Here.Count);
    }

    [Fact]
    public void Forgetting_a_herd_nobody_knows_does_nothing_and_needs_a_reason()
    {
        Hamlet game = Underground();
        game.Roster.ForgetHerd(Bats, "the cave was grown anew");
        Assert.Empty(game.Told);
        Assert.Equal(5, game.Ledger.KnowHerd(Bats, 5).Count);
        Assert.Throws<ArgumentException>(() => game.Roster.ForgetHerd(Bats, " "));
    }

    [Fact]
    public void While_one_of_them_is_being_looked_at_nothing_is_forgotten()
    {
        Hamlet game = Underground();
        ActorId[] bats = Come(game, Bats, 2);
        game.Roster.Leave(bats[1]);
        game.Roster.Step(1);
        foreach (ActorId bat in bats)
            using (game.Roster.Visit(bat))
                Assert.Throws<InvalidOperationException>(() => game.Roster.ForgetHerd(Bats, "the cave was grown anew"));
        Assert.All(bats, bat => Assert.Equal(Fate.Alive, game.Ledger.FateOf(bat)));
        game.Roster.ForgetHerd(Bats, "the cave was grown anew");
        Assert.DoesNotContain(bats, game.Ledger.Knows);
    }

    private sealed class Rope : ITie
    {
        internal List<Loosening> Told { get; } = [];
        internal double Life { get; private set; }
        public bool Ends(ActorId who, Actor actor, Loosening why)
        {
            Told.Add(why);
            Life = actor.Get<StatsComponent>().GetTrack(Hamlet.Life).Current;
            return why == Loosening.Removed;
        }
    }

    private static Hamlet Underground(LedgerState<Kept, string>? saved = null) => new(saved)
    {
        Kinds = { [Bats] = (5, new Body(new(.4f, 1.2f))), [Moles] = (5, new Body(new(.4f, 1.2f))) },
    };

    /// <summary>Names the herd and has all of it come, and says who they are.</summary>
    private static ActorId[] Come(Hamlet game, string key, int began)
    {
        ActorOrigin[] members = [.. game.Ledger.KnowHerd(key, began).Members];
        game.Roster.Belong(Cave, [.. members.Select((member, at) => new Placing(member, new Spot(Cave, new Vector3(at * 2, 0, key.Length))))]);
        game.Roster.Step(game.Roster.Now);
        return [.. members.Select(game.Ledger.Know)];
    }
}
