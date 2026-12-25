using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>What becomes of someone while they are caught up is written with the moment it happened, not the moment you came back.</summary>
public sealed class OwnDayTests
{
    private const double Day = 24, LiesFor = 3;
    private const string Key = "deer/7", Moor = "moor";
    private static readonly JsonSerializerOptions WithPositions = new() { IncludeFields = true };

    [Theory]
    [InlineData("away", 1)]
    [InlineData("away", 10)]
    [InlineData("away", 7)]
    [InlineData("here", 1)]
    [InlineData("here", 10)]
    [InlineData("asleep", 1)]
    public void Brought_down_on_the_second_day_they_are_up_and_mending_on_the_tenth_however_the_time_is_cut(string how, int pieces)
    {
        Hamlet game = new() { Protected = { Hamlet.Gate } };
        ActorId guard = Bitten(game);
        game.OnCatchUp = (who, lapse) => Sicken(game, who, lapse);
        if (how == "away") game.Roster.Leave(guard);
        if (how == "asleep") game.Roster.Sleep(guard);
        game.Roster.Step(0);
        for (int piece = 1; piece <= pieces; piece++)
        {
            double now = 10 * Day * piece / pieces;
            if (how == "here") game.Roster.Jump(now);
            else game.Roster.Step(now);
            game.Roster.Visit(guard).Dispose();
        }

        Assert.Equal((Fate.Alive, 2 * Day + LiesFor), (game.Ledger.FateOf(guard), game.Ledger.FateSince(guard)));
        Assert.Equal(6, game.LifeOf(guard));
        Assert.Equal([$"{guard} Down by nobody: poison", $"{guard} Alive by nobody: rest"], game.Told.Where(line => line.Contains(" by nobody")));
    }

    [Theory]
    [InlineData("here", false)]
    [InlineData("asleep", false)]
    [InlineData("away", false)]
    [InlineData("here", true)]
    [InlineData("asleep", true)]
    [InlineData("away", true)]
    public void A_save_does_not_show_how_the_time_was_cut_whether_they_live_or_died_on_the_second_day(string how, bool dies)
    {
        string whole = SavedAfter(1), daily = SavedAfter(10);
        Assert.Contains(dies ? "\"FateSince\":48" : "\"FateSince\":51", whole);
        Assert.Equal(whole, daily);

        string SavedAfter(int pieces)
        {
            Hamlet game = new();
            if (!dies) game.Protected.Add(Hamlet.Gate);
            ActorId guard = Bitten(game);
            game.OnCatchUp = (who, lapse) => Sicken(game, who, lapse);
            if (how == "away") game.Roster.Leave(guard);
            if (how == "asleep") game.Roster.Sleep(guard);
            game.Roster.Step(0);
            for (int piece = 1; piece <= pieces; piece++)
            {
                game.Roster.Jump(10 * Day * piece / pieces);
                if (how == "away") game.Roster.Visit(guard).Dispose();
            }
            return JsonSerializer.Serialize(game.Ledger.Read(), WithPositions);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void A_rule_for_getting_up_can_go_by_how_long_they_have_lain_there(int pieces)
    {
        Hamlet game = new() { Protected = { Hamlet.Gate } };
        ActorId guard = Bitten(game);
        game.OnGetsUp = who => game.Roster.TimeOf(who) - game.Ledger.FateSince(who) >= 3 * Day;
        game.OnCatchUp = (who, lapse) =>
        {
            for (double at = lapse.Now - lapse.Elapsed + Day; at <= lapse.Now; at += Day)
            {
                game.Roster.Reach(who, at);
                if (at == 2 * Day) game.Harm.Hurt(who, Blow.Everything("poison"));
                else if (at > 2 * Day) game.Harm.Heal(who, 1, "rest");
            }
        };
        game.Roster.Leave(guard);
        game.Roster.Step(0);
        for (int piece = 1; piece <= pieces; piece++)
        {
            game.Roster.Step(10 * Day * piece / pieces);
            game.Roster.Visit(guard).Dispose();
        }
        Assert.Equal((Fate.Alive, 5 * Day), (game.Ledger.FateOf(guard), game.Ledger.FateSince(guard)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_herd_recovers_from_the_day_its_first_was_lost_whichever_is_worked_out_first(bool laterFirst)
    {
        (Hamlet game, ActorId[] herd) = Moorland();
        Dictionary<ActorId, double> dies = new() { [herd[0]] = 2 * Day, [herd[1]] = 5 * Day };
        game.OnCatchUp = (who, lapse) => Die(game, dies, who);
        game.Roster.Step(10 * Day);
        foreach (ActorId who in laterFirst ? dies.Keys.Reverse() : dies.Keys) game.Roster.Visit(who).Dispose();

        Herd deer = game.Ledger.KnowHerd(Key, 5);
        Assert.Equal((3, 2 * Day), (deer.Count, deer.Since));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void A_loss_heard_of_after_a_birth_does_not_count_the_time_before_the_birth_again(bool saved, bool whole)
    {
        (Hamlet game, ActorId[] herd) = Moorland();
        if (!whole) game.Harm.Hurt(herd[2], Blow.Everything("arrow"));
        game.Harm.Hurt(herd[0], Blow.Everything("arrow"));
        game.Ledger.KnowHerd(Key, 5).Bear(4 * Day);
        game.Roster.Step(10 * Day);
        if (saved) game = new Hamlet(game.Ledger.Read(), 10 * Day) { Kinds = game.Kinds };
        Dictionary<ActorId, double> dies = new() { [herd[1]] = 2 * Day };
        game.OnCatchUp = (who, lapse) => Die(game, dies, who);
        game.Roster.Visit(herd[1]).Dispose();

        Herd deer = game.Ledger.KnowHerd(Key, 5);
        Assert.Equal((whole ? 1 : 2, 4 * Day), (deer.Lost, deer.Since));
    }

    [Fact]
    public void Someone_taken_out_of_the_world_while_they_are_caught_up_left_it_then()
    {
        (Hamlet game, ActorId[] herd) = Moorland();
        game.OnCatchUp = (who, lapse) =>
        {
            game.Roster.Reach(who, 3 * Day);
            game.Roster.Remove(who, "wandered off");
        };
        game.Roster.Step(10 * Day);
        game.Roster.Visit(herd[0]).Dispose();
        Assert.Equal(3 * Day, game.Ledger.KnowHerd(Key, 5).Since);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void Whoever_dies_on_the_way_lies_where_the_wagon_was_then_and_not_where_it_is_by_now(int pieces)
    {
        // A kilometre an hour. The guard walks beside it, with a poison that kills him on the second day, and the driver lives.
        Hamlet game = new() { Kinds = { ["driver"] = (10, new Body(Hamlet.Person)) }, Directs = (_, moment) => new Spot(Moor, new((float)moment * 1000, 0, 0)) };
        ActorId driver = game.Ledger.Know(ActorOrigin.Named("driver")), guard = game.Ledger.Know(ActorOrigin.Seeded(Hamlet.Gate, "guard"));
        game.Roster.Send(driver, Whereabouts.DirectedBy("the wagon"));
        game.Roster.Send(guard, Whereabouts.InCompanyOf(driver));
        game.Roster.Visit(guard).Dispose();
        game.OnCatchUp = (who, lapse) =>
        {
            if (lapse.Now >= 2 * Day) Die(game, new() { [guard] = 2 * Day }, who);
        };
        for (int piece = 1; piece <= pieces; piece++)
        {
            game.Roster.Step(10 * Day * piece / pieces);
            game.Roster.Visit(guard).Dispose();
        }
        Assert.Equal((Fate.Dead, 48_000f, 240_000f), (game.Ledger.FateOf(guard), game.Roster.Where(guard)!.Value.Feet.X, game.Roster.Where(driver)!.Value.Feet.X));
    }

    [Fact]
    public void A_game_that_says_no_moment_has_it_happen_when_that_stretch_ends()
    {
        Hamlet game = new() { Protected = { Hamlet.Gate } };
        ActorId guard = Bitten(game);
        game.OnCatchUp = (who, lapse) =>
        {
            if (lapse.Here) game.Harm.Hurt(who, Blow.Everything("poison"));
        };
        game.Roster.Sleep(guard);
        game.Roster.Step(0);
        game.Roster.Step(2 * Day);
        game.Roster.Leave(guard);
        game.Roster.Step(2 * Day);
        game.Roster.Step(10 * Day);
        game.Roster.Visit(guard).Dispose();
        Assert.Equal((Fate.Down, 2 * Day), (game.Ledger.FateOf(guard), game.Ledger.FateSince(guard)));
    }

    [Fact]
    public void How_far_someone_has_got_is_said_only_while_they_are_caught_up_forwards_and_within_the_stretch()
    {
        Hamlet game = new();
        ActorId guard = Bitten(game);
        game.Roster.Leave(guard);
        game.Roster.Step(Day);
        List<double> times = [];
        game.OnCatchUp = (who, lapse) =>
        {
            times.Add(game.Roster.TimeOf(who));
            game.Roster.Reach(who, 2 * Day);
            times.Add(game.Roster.TimeOf(who));
            Assert.Throws<ArgumentOutOfRangeException>(() => game.Roster.Reach(who, Day));
            Assert.Throws<ArgumentOutOfRangeException>(() => game.Roster.Reach(who, 4 * Day));
            Assert.Throws<ArgumentOutOfRangeException>(() => game.Roster.Reach(who, double.NaN));
            throw new InvalidOperationException("The game's own fault.");
        };
        game.Roster.Step(3 * Day);
        Assert.Throws<InvalidOperationException>(() => game.Roster.Visit(guard));
        times.Add(game.Roster.TimeOf(guard));
        Assert.Equal([3 * Day, 2 * Day, 3 * Day], times);
        Assert.Throws<InvalidOperationException>(() => game.Roster.Reach(guard, 3 * Day));
    }

    /// <summary>A guard with the wound that the poison came by. The ledger follows only those something has happened to.</summary>
    private static ActorId Bitten(Hamlet game)
    {
        ActorId guard = game.PutGuard();
        game.Harm.Hurt(guard, new Blow(1, "fangs"));
        return guard;
    }

    /// <summary>
    /// A poison takes five a day for two days, which is more than a guard has. Someone down gets up after three hours with two, and
    /// mends by half a point a day.
    /// </summary>
    private static void Sicken(Hamlet game, ActorId who, Lapse lapse)
    {
        for (double at = lapse.Now - lapse.Elapsed; ;)
        {
            double up = game.Ledger.FateOf(who) == Fate.Down ? game.Ledger.FateSince(who) + LiesFor : double.PositiveInfinity;
            at = Math.Min((Math.Floor(at / Day) + 1) * Day, up);
            if (at > lapse.Now) return;
            game.Roster.Reach(who, at);
            if (at == up) game.Harm.Heal(who, 2, "rest");
            else if (at <= 2 * Day) game.Harm.Hurt(who, new Blow(5, "poison"));
            else if (game.Ledger.FateOf(who) == Fate.Alive) game.Harm.Heal(who, .5, "rest");
        }
    }

    private static void Die(Hamlet game, Dictionary<ActorId, double> dies, ActorId who)
    {
        if (!dies.TryGetValue(who, out double day)) return;
        game.Roster.Reach(who, day);
        game.Harm.Hurt(who, Blow.Everything("poison"));
    }

    /// <summary>A herd of five that you have met, wounded and left.</summary>
    private static (Hamlet Game, ActorId[] Herd) Moorland()
    {
        Hamlet game = new() { Kinds = { [Key] = (5, new Body(new(.4f, 1.2f))) } };
        int at = 0;
        game.Roster.Belong(Moor, [.. game.Ledger.KnowHerd(Key, 5).Members.Select(member => new Placing(member, new Spot(Moor, new Vector3(at++ * 2, 0, 0))))]);
        game.Roster.Step(0);
        ActorId[] herd = [.. game.Roster.Here];
        foreach (ActorId who in herd) game.Harm.Hurt(who, new Blow(1, "arrow"));
        game.Roster.LeaveAll(Moor);
        game.Roster.Step(0);
        return (game, herd);
    }
}
