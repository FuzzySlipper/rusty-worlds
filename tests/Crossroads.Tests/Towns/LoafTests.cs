using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Settling;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace Crossroads.Tests.Towns;

/// <summary>The loaf that the baker brings the smith at noon: they meet half way, it goes from the one to the other once, and it is never in two places or in none.</summary>
public sealed class LoafTests(ITestOutputHelper output)
{
    [Fact]
    public void At_noon_it_goes_from_the_baker_to_the_smith_and_everybody_goes_on_with_their_day() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Bringing loaf = Noon(game);
        for (int day = 0; day < 2; day++)
        {
            Assert.True(Until(game, 10, () => loaf.Stage == Brings.Fetches), "Nobody fetches it.");
            (ActorId giver, ActorId taker) = (loaf.Giver, loaf.Taker);
            Assert.Null(loaf.Has);
            List<ActorId?> had = [null];
            (Vector3 Giver, Vector3 Taker)? stood = null;
            float moved = 0;
            Assert.True(Until(game, 90, () =>
            {
                if (loaf.Has != had[^1]) had.Add(loaf.Has);
                if (!loaf.Two.IsBusy) return loaf.Stage == Brings.Over;
                (Standing one, Standing other) = (game.Of(giver), game.Of(taker));
                if (stood is var (a, b)) moved = MathF.Max(moved, MathF.Max(Vector3.Distance(a, one.Feet), Vector3.Distance(b, other.Feet)));
                stood = (one.Feet, other.Feet);
                // Face to face, as far apart as their arms are long.
                Assert.InRange(Vector3.Distance(one.Feet with { Y = 0 }, other.Feet with { Y = 0 }), loaf.What.Gift.Apart - .03f, loaf.What.Gift.Apart + .03f);
                Vector3 way = Vector3.Normalize((other.Feet - one.Feet) with { Y = 0 });
                Assert.InRange(Vector3.Dot(Facing.Forward(one.Yaw), way), .995f, 1);
                Assert.InRange(Vector3.Dot(Facing.Forward(other.Yaw), -way), .995f, 1);
                return false;
            }), "They don't get to the end of it.");
            Assert.Equal([null, giver, taker, null], had);
            Assert.Equal(0, moved);
            Assert.Equal(("bakery", "smithy"), (KindOf(giver), KindOf(taker)));
            // It was eaten on their seat, and long before work begins again.
            output.WriteLine($"It is {game.Life.Hour:0.00} when it is eaten.");
            Assert.InRange(game.Life.Hour, 12, 12.8);
            // On the second day two of them come to the door of the bakery together.
            Assert.Empty(game.NotThere());
            game.Life.PassTo(11.98);
            game.Step();
            Assert.Equal(Brings.Waits, loaf.Stage);
        }

        string KindOf(ActorId who) => game.Life.Laid!.Houses.Single(house => $"the {house.Kind}" == house.Name && Vector3.Distance(house.Foot, game.Of(who).Feet) < 6).Kind;
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whoever_is_spoken_to_takes_their_hand_back_first_and_they_go_on_afterwards(bool giver) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Bringing loaf = Noon(game);
        Assert.True(Until(game, 60, () => loaf.Two is { Stage: Gives.Reaches, Into: > .6f }));
        ActorId who = giver ? loaf.Giver : loaf.Taker;
        game.Player = game.Of(who).Feet + new Vector3(0, 0, 2);
        float yaw = game.Of(who).Yaw;
        game.Life.Says(who, "\"Good day.\"");
        while (loaf.Two.IsBusy)
        {
            game.Step();
            if (loaf.Two.IsBusy) Assert.InRange(MathF.Abs(MathF.IEEERemainder(game.Of(who).Yaw - yaw, MathF.Tau)), 0, .06f);
        }
        Assert.Equal(loaf.Giver, loaf.Has);
        game.Step(1.5);
        Vector3 way = Vector3.Normalize((game.Player - game.Of(who).Feet) with { Y = 0 });
        Assert.InRange(Vector3.Dot(Facing.Forward(game.Of(who).Yaw), way), .99f, 1);
        Assert.True(Until(game, 30, () => loaf.Has == loaf.Taker), "They leave it at that.");
    });

    [Theory]
    [InlineData(nameof(Brings.Fetches), false)]
    [InlineData(nameof(Brings.Brings), false)]
    [InlineData(nameof(Brings.Brings), true)]
    [InlineData(nameof(Brings.Goes), false)]
    public void If_one_of_them_falls_whoever_has_it_keeps_it_and_whoever_falls_with_it_lets_go(string named, bool giver) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Brings stage = Enum.Parse<Brings>(named);
        Bringing loaf = Noon(game);
        Assert.True(Until(game, 60, () => loaf.Stage == stage && (stage != Brings.Brings || loaf.Two is { Stage: Gives.Reaches, Into: > .5f })));
        (ActorId who, ActorId? had) = (giver ? loaf.Giver : loaf.Taker, loaf.Has);
        game.Life.Answers.Shoot(null, who);
        Assert.True(Until(game, 5, () => loaf.Stage is Brings.Goes or Brings.Over && !loaf.Two.IsBusy), $"They are still at {loaf.Stage}.");
        if (had == who) game.Step();
        Assert.Equal(had == who ? null : had, loaf.Has);
        if (had != who) return;
        Spot lies = loaf.Fell!.Value;
        Assert.InRange(Vector3.Distance(lies.Feet, game.Of(who).Feet), .4f, .6f);
        game.Reload();
        Assert.Equal(lies, game.Life.Loaf.Fell);
        // It isn't there for ever.
        game.Life.PassTo(9);
        game.Step(.5);
        Assert.Null(game.Life.Loaf.Fell);
    });

    [Theory]
    [InlineData(nameof(Brings.Fetches), Gives.Nothing)]
    [InlineData(nameof(Brings.Brings), Gives.Comes)]
    [InlineData(nameof(Brings.Brings), Gives.Reaches)]
    [InlineData(nameof(Brings.Brings), Gives.DrawsBack)]
    [InlineData(nameof(Brings.Goes), Gives.Nothing)]
    public void A_save_has_them_in_the_middle_of_it(string named, Gives gives) => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Brings stage = Enum.Parse<Brings>(named);
        Bringing loaf = Noon(game);
        Assert.True(Until(game, 60, () => loaf.Stage == stage && loaf.Two.Stage == gives && (stage != Brings.Fetches || loaf.Takes > .6f) && (!loaf.Two.IsBusy || loaf.Two.Into > .4f)));
        (string? had, float into, float takes, string giver, Vector3 feet) = (loaf.Has is ActorId has ? game.Life.NameOf(has) : null, loaf.Two.Into, loaf.Takes, game.Life.NameOf(loaf.Giver), game.Of(loaf.Giver).Feet);
        game.Reload();
        game.Step();
        loaf = game.Life.Loaf;
        Assert.Equal((stage, gives, had, giver), (loaf.Stage, loaf.Two.Stage, loaf.Has is ActorId now ? game.Life.NameOf(now) : null, game.Life.NameOf(loaf.Giver)));
        Assert.InRange(loaf.Two.Into - into, 0, .05f);
        Assert.InRange(loaf.Takes - takes, 0, .05f);
        Assert.InRange(Vector3.Distance(feet, game.Of(loaf.Giver).Feet), 0, .2f);
        Assert.True(Until(game, 90, () => loaf.Stage == Brings.Over), "They don't go on with it.");
    });

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void If_one_of_them_never_gets_there_both_go_on_with_their_day(bool giver, bool taker)
    {
        // They are awake and could, but somebody stands in the way of the one or the other.
        (ActorId one, ActorId other) = (new(1), new(2));
        foreach (bool hasIt in new[] { false, true })
        {
            Bringing loaf = new(Present.Loaf);
            loaf.Begins(one, other, default, default);
            for (float at = 0; hasIt && loaf.Stage == Brings.Fetches; at += .05f) loaf.Step((true, true, false), (true, false, false), false, .05f);
            Assert.Equal(hasIt ? one : null, loaf.Has);
            // Whoever is spoken to on the way hasn't given up.
            for (float at = 0; at < 60; at += .05f) loaf.Step((true, false, true), (true, false, false), false, .05f);
            Assert.True(loaf.Wants(one) && loaf.Wants(other));
            float tried = 0;
            for (; tried < 60 && (loaf.Wants(one) || loaf.Wants(other)); tried += .05f) loaf.Step((true, giver && hasIt, false), (true, taker, false), false, .05f);
            Assert.InRange(tried, Present.Loaf.Gift.Waits - .1f, Bringing.Tries + .1f);
            Assert.Equal(hasIt ? one : null, loaf.Has);
        }
    }

    [Fact]
    public void It_lies_on_the_counter_only_while_the_bakery_stands() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        int bakery = game.Life.Laid!.Houses.Single(house => house.Kind == "bakery").Number;
        game.Life.PassTo(9);
        game.Step(.5);
        Assert.NotNull(game.Life.LoafLies());
        game.Life.Burn(bakery, true);
        Assert.Null(game.Life.LoafLies());
        game.Life.Burn(bakery, false);
        Assert.NotNull(game.Life.LoafLies());
        // It burns while the baker is on the way to the counter.
        Bringing loaf = Noon(game);
        Assert.True(Until(game, 10, () => loaf.Stage == Brings.Fetches));
        game.Life.Burn(bakery, true);
        game.Step(.2);
        Assert.Equal((Brings.Over, null), (loaf.Stage, loaf.Has));
    });

    [Fact]
    public void When_hours_pass_at_once_it_is_over() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Bringing loaf = Noon(game);
        Assert.True(Until(game, 60, () => loaf.Two.Stage == Gives.Reaches));
        game.Life.PassTo(15);
        game.Step(.5);
        Assert.Null(loaf.Has);
        Assert.False(loaf.Two.IsBusy);
        Assert.Empty(game.NotThere());
    });

    [Fact]
    public void In_a_save_from_before_there_was_one_they_begin_with_it_at_noon() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Noon(game);
        game.Reload(text =>
        {
            System.Text.Json.Nodes.JsonNode all = System.Text.Json.Nodes.JsonNode.Parse(text)!;
            Assert.True(all["Life"]!.AsObject().Remove("Loaf"));
            return all.ToJsonString();
        });
        Assert.True(Until(game, 60, () => game.Life.Loaf.Has == game.Life.Loaf.Taker && game.Life.Loaf.Has is not null));
    });

    [Fact]
    public void Nothing_is_made_anew_for_it_in_a_step() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Bringing loaf = Noon(game);
        foreach (Gives stage in new[] { Gives.Comes, Gives.Reaches, Gives.DrawsBack })
        {
            Assert.True(Until(game, 60, () => loaf.Two.Stage == stage));
            game.Step(stage == Gives.Comes ? 4 : .2);
            int makes = 0;
            for (int i = 0; i < 20; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                game.Step();
                if (GC.GetAllocatedBytesForCurrentThread() > before) makes++;
            }
            output.WriteLine($"{stage}: {makes} of 20 steps make anything.");
            Assert.Equal(stage, loaf.Two.Stage);
            // At noon everybody is on their way, and one or another looks theirs up anew.
            Assert.InRange(makes, 0, 4);
        }
    });

    /// <summary>A little before noon.</summary>
    private static Bringing Noon(TownPlay game)
    {
        game.Life.PassTo(11.98);
        game.Step(.5);
        return game.Life.Loaf;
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
}
