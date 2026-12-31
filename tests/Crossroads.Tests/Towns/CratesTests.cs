using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Settling;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace Crossroads.Tests.Towns;

/// <summary>The crates at the beans: one after the other is carried over in the morning and back in the afternoon, and none is ever in two places or in none.</summary>
public sealed class CratesTests(ITestOutputHelper output)
{
    private const string Beans = "beans -20";
    private static readonly Haulage what = Haulage.Of(Beans)!;

    [Fact]
    public void One_after_the_other_is_carried_over_in_the_morning_and_back_in_the_afternoon() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId who = Worker(game);
        Spot at = game.Town.SpotOf(who)!.Value;
        game.Life.PassTo(9.3);
        game.Step(1);
        Assert.Equal(2, There(game, at));
        Assert.Equal(Hauls.Nothing, game.Life.HaulsOf(who).Stage);

        // It leaves the ground and comes back to it only where they stand before it, and in between they have it.
        Assert.True(Until(game, 20, () => game.Life.HaulsOf(who).Has(what.Load)), "They take up none.");
        Assert.Null(game.Life.Lies(Beans, 2));
        IsBefore(game, who, Haulage.Lies(at, 2, isThere: false));
        Assert.True(Until(game, 40, () => !game.Life.HaulsOf(who).Has(what.Load)), "They never put it down.");
        Assert.Equal(Haulage.Lies(at, 2, isThere: true), game.Life.Lies(Beans, 2));
        IsBefore(game, who, Haulage.Lies(at, 2, isThere: true));
        // Then they go back to the beans.
        game.Step(15);
        Assert.Empty(game.NotThere());
        Assert.Equal(3, There(game, at));

        // The rest of the day at its own pace. Nobody is late for noon by more than a crate, and by the evening all lie where they lay.
        Until(game, 1000, () => game.Life.Hour > 12.2);
        Assert.Equal(6, There(game, at));
        Until(game, 1000, () => game.Life.Hour > 17);
        Assert.Equal(0, There(game, at));
    });

    [Fact]
    public void Whatever_was_to_be_carried_while_nobody_looked_has_been() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Spot at = game.Town.SpotOf(Worker(game))!.Value;
        foreach ((double hour, int there) in new[] { (7.5, 0), (8.1, 1), (10.1, 4), (12.5, 6), (15.1, 2), (20, 0) })
        {
            game.Life.PassTo(hour);
            game.Step(.1);
            Assert.Equal(there, There(game, at));
        }
    });

    [Fact]
    public void Whoever_answers_while_they_take_one_up_moves_their_mouth() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId who = Worker(game);
        game.Life.PassTo(9.3);
        Bodies bodies = game.Drawn();
        ulong id = game.Life.DrawnAs(who);
        bodies.SeenFrom = game.Town.SpotOf(who)!.Value.Feet;
        Assert.True(Until(game, 30, () => game.Life.HaulsOf(who) is { Stage: Hauls.TakesUp, Into: > .1f }));
        Assert.Equal(0, Mouth());
        game.Life.Says(who, "Good day.");
        float said = 0;
        for (int step = 0; step < 28; step++) said = MathF.Max(said, Mouth());
        Assert.InRange(said, .3f, 1);
        // They have said it and still lift.
        for (int step = 0; step < 12; step++) Mouth();
        Assert.Equal(Hauls.TakesUp, game.Life.HaulsOf(who).Stage);
        Assert.Equal(0, Mouth());

        float Mouth()
        {
            game.Step();
            game.Draw(id);
            (_, _, float open, float round) = bodies.FaceOf(id)!.Value;
            return MathF.Max(open, round);
        }
    }, files: true);

    [Fact]
    public void Whoever_is_spoken_to_ends_what_they_have_begun_and_then_waits_with_it() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId who = Worker(game);
        Assert.True(Until(game, 30, () => game.Life.HaulsOf(who) is { Stage: Hauls.TakesUp, Into: > .1f }));
        float yaw = game.Of(who).Yaw;
        Speak();
        while (game.Life.HaulsOf(who).Stage == Hauls.TakesUp)
        {
            Assert.InRange(MathF.Abs(MathF.IEEERemainder(game.Of(who).Yaw - yaw, MathF.Tau)), 0, .06f);
            game.Step();
        }
        // They stand there with it and look at whoever speaks to them.
        Vector3 feet = game.Of(who).Feet;
        game.Step(2);
        Assert.Equal(Hauls.Carries, game.Life.HaulsOf(who).Stage);
        Assert.InRange(Vector3.Distance(feet, game.Of(who).Feet), 0, .01f);
        Vector3 way = Vector3.Normalize((game.Player - feet) with { Y = 0 });
        Assert.True(Vector3.Dot(way, Facing.Forward(game.Of(who).Yaw)) > .9f, "They don't turn to whoever speaks to them.");
        // Nobody speaks to them any more, and they go on.
        game.Player = new(-55, 0, -55);
        Assert.True(Until(game, 40, () => game.Life.HaulsOf(who).Stage == Hauls.Nothing), "They never go on.");
        Assert.NotNull(game.Life.Lies(Beans, 2));

        void Speak()
        {
            game.Player = game.Of(who).Feet + Facing.Forward(yaw + 2) * 1.3f;
            game.Life.Says(who, "\"Good day.\"");
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Whoever_is_called_away_or_falls_leaves_it_where_they_are_and_it_is_fetched_from_there(bool falls) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId who = Worker(game);
        Spot at = game.Town.SpotOf(who)!.Value;
        // It takes them a few seconds to hear of it.
        Assert.True(Until(game, 40, () => game.Life.HaulsOf(who) is { Stage: Hauls.TakesUp, Into: > .5f }));
        if (falls) game.Step(3.5);
        Assert.Equal(falls ? Hauls.Carries : Hauls.TakesUp, game.Life.HaulsOf(who).Stage);
        if (falls) game.Life.Answers.Shoot(null, who);
        else
        {
            game.Life.Answers.Shoot(null, game.Life.People.Where(one => one != who).OrderBy(one => Vector3.Distance(game.Of(one).Feet, game.Of(who).Feet)).First());
            Assert.True(Until(game, 30, () => game.Life.Answers.HasSetOut(who)), "Nobody calls them away.");
        }
        Assert.True(Until(game, 10, () => game.Life.HaulsOf(who).Stage == Hauls.Nothing), "They keep it.");
        Assert.Equal(falls, !game.Life.Answers.IsUp(who));
        Spot lies = game.Life.Lies(Beans, 2)!.Value;
        Assert.True(Vector3.Distance(lies.Feet, Haulage.Lies(at, 2, false).Feet) > .8f && Vector3.Distance(lies.Feet, Haulage.Lies(at, 2, true).Feet) > .8f, $"It lies at {lies.Feet}, {Vector3.Distance(lies.Feet, Haulage.Lies(at, 2, false).Feet):0.00} m from where it was and {Vector3.Distance(lies.Feet, Haulage.Lies(at, 2, true).Feet):0.00} m from where it goes.");
        // In the step in which they let go of it they may set out already.
        Assert.InRange(Vector3.Distance(lies.Feet, game.Of(who).Feet), .3f, .8f);
        game.Reload();
        Assert.Equal(lies, game.Life.Lies(Beans, 2));
        if (falls) return;
        // When they are back it comes first.
        Assert.True(Until(game, 600, () => game.Life.HaulsOf(who).Has(what.Load)), "They leave it there.");
        IsBefore(game, who, lies);
        Assert.Null(game.Life.Lies(Beans, 2));
        Assert.True(Until(game, 40, () => game.Life.HaulsOf(who).Stage == Hauls.Nothing));
        Assert.NotEqual(lies, game.Life.Lies(Beans, 2));
        output.WriteLine($"It is {game.Life.Hour:0.00}, and {There(game, at)} are on the far side.");
    });

    [Theory]
    [InlineData(Hauls.Comes, 0)]
    [InlineData(Hauls.TakesUp, .2f)]
    [InlineData(Hauls.TakesUp, .7f)]
    [InlineData(Hauls.Carries, 0)]
    [InlineData(Hauls.PutsDown, .3f)]
    [InlineData(Hauls.PutsDown, .8f)]
    public void A_save_has_them_in_the_middle_of_it(Hauls stage, float into) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId who = Worker(game);
        Spot at = game.Town.SpotOf(who)!.Value;
        Assert.True(Until(game, 60, () => game.Life.HaulsOf(who) is Hauling hauls && hauls.Stage == stage && hauls.Into >= into));
        (Hauling before, Spot? lay, Vector3 feet) = (game.Life.HaulsOf(who), game.Life.Lies(Beans, 2), game.Of(who).Feet);
        game.Reload();
        game.Step();
        who = game.Life.People.Single(one => game.Town.NameOf(one) == Beans);
        Assert.Equal(stage, game.Life.HaulsOf(who).Stage);
        Assert.InRange(game.Life.HaulsOf(who).Into - before.Into, 0, .05f);
        Assert.Equal(lay, game.Life.Lies(Beans, 2));
        Assert.InRange(Vector3.Distance(feet, game.Of(who).Feet), 0, .2f);
        Assert.True(Until(game, 60, () => game.Life.HaulsOf(who).Stage == Hauls.Nothing));
        Assert.Equal(3, There(game, at));
    });

    [Fact]
    public void Nothing_is_made_anew_for_it_in_a_step() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId who = Worker(game);
        long most = 0;
        // Each new way is thought about once.
        foreach (Hauls stage in new[] { Hauls.TakesUp, Hauls.Carries, Hauls.PutsDown })
        {
            Assert.True(Until(game, 60, () => game.Life.HaulsOf(who).Stage == stage));
            game.Step(.5);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 40; i++) game.Step();
            most = Math.Max(most, (GC.GetAllocatedBytesForCurrentThread() - before) / 40);
            Assert.Equal(stage, game.Life.HaulsOf(who).Stage);
        }
        output.WriteLine($"It is {most} bytes a step.");
        Assert.InRange(most, 0, 64);
    });

    [Fact]
    public void In_a_save_from_before_there_were_crates_they_lie_where_they_would() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Spot at = game.Town.SpotOf(Worker(game))!.Value;
        game.Reload(text =>
        {
            System.Text.Json.Nodes.JsonNode all = System.Text.Json.Nodes.JsonNode.Parse(text)!;
            System.Text.Json.Nodes.JsonObject life = all["Life"]!.AsObject();
            Assert.True(life.Remove("Yards"));
            foreach (System.Text.Json.Nodes.JsonNode? one in life["Stand"]!.AsArray()) one!.AsObject().Remove("Hauls");
            return all.ToJsonString();
        });
        game.Step(.1);
        Assert.Equal(2, There(game, at));
    });

    /// <summary>Whoever works at the beans, a little before they are to fetch the third crate.</summary>
    private static ActorId Worker(TownPlay game)
    {
        game.Life.PassTo(9.3);
        game.Step(.5);
        return game.Life.People.Single(who => game.Town.NameOf(who) == Beans);
    }

    private static bool Until(TownPlay game, double seconds, Func<bool> done)
    {
        for (double t = 0; t < seconds; t += TownPlay.Seconds)
        {
            if (done()) return true;
            game.Step();
        }
        return done();
    }

    private static void IsBefore(TownPlay game, ActorId who, Spot lies)
    {
        Spot stands = Haulage.StandsAt(lies);
        Assert.InRange(Vector3.Distance(stands.Feet, game.Of(who).Feet), 0, .03f);
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(stands.Yaw - game.Of(who).Yaw, MathF.Tau)), 0, .06f);
    }

    /// <summary>How many lie on the far side. All others lie on this one.</summary>
    private static int There(TownPlay game, Spot at)
    {
        int there = 0;
        for (int i = 0; i < what.Many; i++)
        {
            Spot? lies = game.Life.Lies(Beans, i);
            if (lies == Haulage.Lies(at, i, isThere: true)) there++;
            else Assert.Equal(Haulage.Lies(at, i, isThere: false), lies);
        }
        return there;
    }
}
