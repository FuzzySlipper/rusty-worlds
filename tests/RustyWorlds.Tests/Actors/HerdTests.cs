using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>A herd is one entry, and only an animal that something has happened to has one of its own.</summary>
public sealed class HerdTests
{
    private const string Key = "deer/7", Moor = "moor";

    [Fact]
    public void A_herd_that_nothing_happened_to_saves_nothing_and_comes_once()
    {
        Hamlet game = Moorland();
        Assert.Equal(5, Come(game).Length);
        Assert.Equal(5, Come(game).Length);
        Assert.Equal((0, 0), (game.Ledger.Read().Entries.Count, game.Ledger.Read().Herds.Count));
    }

    [Theory]
    [InlineData("killed here")]
    [InlineData("killed while away")]
    [InlineData("killed while away and laid down")]
    [InlineData("tamed")]
    public void An_animal_that_dies_or_leaves_for_good_is_lost_to_its_herd_wherever_it_was(string how)
    {
        Hamlet game = Moorland();
        ActorId[] herd = Come(game);
        ActorId lost = herd[2];
        if (how.Contains("away")) Empty(game);
        game.Roster.Step(10);
        if (how == "tamed") game.Roster.Remove(lost, "tamed");
        else
        {
            // Nobody knows where one of an unseen herd died, so there is a body only if the game lays it down.
            if (how.EndsWith("laid down")) game.OnDeath = who => game.Roster.Send(who, Whereabouts.At(new Spot(Moor, Vector3.Zero)));
            game.Harm.Hurt(lost, Blow.Everything("arrow"));
        }
        bool body = how is "killed here" or "killed while away and laid down";

        // Hunted stays hunted, in this game and after a save, with a body for as long as it lies there.
        Empty(game);
        foreach (Hamlet later in new[] { game, new Hamlet(game.Ledger.Read(), 10) { Kinds = game.Kinds } })
        {
            Assert.Equal((4, 1, 10d), (later.Ledger.KnowHerd(Key, 5).Count, later.Ledger.KnowHerd(Key, 5).Lost, later.Ledger.KnowHerd(Key, 5).Since));
            ActorId[] back = Come(later);
            Assert.Equal(body ? 5 : 4, back.Length);
            Assert.Equal(4, back.Count(who => later.Ledger.FateOf(who) == Fate.Alive));
            if (body) later.Roster.ClearBody(lost);
            later.Roster.Step(10);
            Assert.False(later.Ledger.Knows(lost));
            Assert.Empty(later.Ledger.Read().Entries);
            Assert.Equal(4, Assert.Single(later.Ledger.Read().Herds).Members.Count);
        }
    }

    [Fact]
    public void One_born_to_replace_it_is_someone_new_with_a_number_never_given_before()
    {
        Hamlet game = Moorland();
        ActorId[] herd = Come(game);
        ActorId hunter = game.Roster.Make(ActorOrigin.Made("guard"), new Spot(Moor, Vector3.Zero));
        game.Roster.Step(0);
        game.Ledger.Hold(hunter, herd[0], Attitude.Hostile);
        game.Harm.Hurt(herd[0], Blow.Everything("arrow"));
        game.Roster.ClearBody(herd[0]);
        ActorOrigin born = game.Ledger.KnowHerd(Key, 5).Bear(20);
        ActorId young = game.Ledger.Know(born);
        Assert.DoesNotContain(young, herd);
        Assert.Null(game.Ledger.Holds(hunter, young));
        Assert.Null(game.Ledger.KnowHerd(Key, 5).Since);
        game.Harm.Hurt(young, Blow.Everything("arrow"));
        Hamlet loaded = new(game.Ledger.Read(), 20) { Kinds = game.Kinds };
        ActorId second = loaded.Ledger.Know(loaded.Ledger.KnowHerd(Key, 5).Bear(20));
        Assert.DoesNotContain(second, herd.Append(young));
        Assert.Equal(5, Come(loaded).Count(who => who != hunter));
        // The first animal's own origin doesn't bring it back.
        Assert.DoesNotContain(herd[0], loaded.Roster.Here);
    }

    [Fact]
    public void A_wounded_animal_has_an_entry_keeps_its_place_in_the_herd_and_loses_the_entry_once_healed()
    {
        Hamlet game = Moorland();
        ActorId[] herd = Come(game);
        game.Harm.Hurt(herd[1], new Blow(2, "arrow"));
        Empty(game);
        Hamlet loaded = new(game.Ledger.Read()) { Kinds = game.Kinds };
        Assert.Equal((herd[1], 1), (Assert.Single(loaded.Ledger.Read().Entries).Id, loaded.Ledger.Read().Entries.Count));
        Assert.Empty(loaded.Ledger.Read().Herds);
        Assert.Equal(herd.Order(), Come(loaded).Order());
        Assert.Equal(3, loaded.LifeOf(herd[1]));
        Empty(loaded);
        loaded.Roster.Step(600);
        Assert.Equal(herd.Order(), Come(loaded).Order());
        Assert.Equal(5, loaded.LifeOf(herd[1]));
        Assert.Empty(loaded.Ledger.Read().Entries);
    }

    private static Hamlet Moorland() => new() { Kinds = { [Key] = (5, new Body(new(.4f, 1.2f))) } };

    private static ActorId[] Come(Hamlet game)
    {
        int at = 0;
        game.Roster.Belong(Moor, [.. game.Ledger.KnowHerd(Key, 5).Members.Select(member => new Placing(member, new Spot(Moor, new Vector3(at++ * 2, 0, 0))))]);
        game.Roster.Step(game.Roster.Now);
        return [.. game.Roster.Here];
    }

    private static void Empty(Hamlet game)
    {
        game.Roster.LeaveAll(Moor);
        game.Roster.Step(game.Roster.Now);
    }
}
