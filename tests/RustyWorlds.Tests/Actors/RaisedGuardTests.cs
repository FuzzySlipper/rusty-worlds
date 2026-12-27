using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>A guard with the stamina of a game that keeps its own: what is raised, held, met and broken.</summary>
public sealed class RaisedGuardTests
{
    private const float Sixtieth = 1f / 60;

    /// <summary>Somebody who guards, as a game has them: the stamina is theirs, and comes back while the guard costs nothing.</summary>
    private sealed class Someone
    {
        internal readonly Guard Guard = new();
        internal GuardValues Values = new();
        internal float Breath = 60, Back;
        internal GuardHands Hands;
        internal bool Forbidden;
        internal GuardNow Now => new() { Values = Values, Breath = Breath, Hands = Hands, Forbidden = Forbidden };

        internal GuardStep Goes(float seconds)
        {
            GuardStep step = Guard.Step(seconds, Now);
            Breath = step.Spends > 0 ? Breath - step.Spends : MathF.Min(MathF.Max(60, Breath), Breath + Back * seconds);
            return step;
        }

        internal void Goes(float seconds, float at)
        {
            for (int i = 0, all = (int)MathF.Round(seconds / at); i < all; i++) Goes(at);
        }

        internal GuardMet Meets(float costs, float off = 0)
        {
            GuardedBlow blow = Guard.Meets(Now, off, costs);
            GuardMet met = Guard.Takes(Now, ref blow);
            Breath -= blow.Spends;
            return met;
        }

        internal Someone Loaded()
        {
            Someone again = new() { Values = Values, Breath = Breath, Back = Back, Hands = Hands, Forbidden = Forbidden };
            again.Guard.State = Guard.State;
            return again;
        }
    }

    [Fact]
    public void What_is_seen_and_what_counts_are_one_height_on_the_way_up_and_down()
    {
        Someone who = new();
        who.Guard.Press();
        Assert.True(who.Goes(0).Rose);
        Assert.Equal(GuardMet.Down, who.Meets(10));
        for (int i = 0; i < 360; i++)
        {
            who.Goes(.001f);
            if (i == 100) who.Guard.Release();
            Assert.Equal(who.Guard.Height >= .8f - 1e-4f, who.Guard.Counts(who.Values));
            Assert.InRange(who.Guard.Height, 0, 1);
        }
        Assert.Equal(GuardIs.Falling, who.Guard.Does);
        Assert.False(who.Guard.Counts(who.Values));
        Assert.Equal(0, who.Guard.Counted);
        who.Goes(1);
        Assert.Equal((GuardIs.Down, 0f), (who.Guard.Does, who.Guard.Height));
    }

    /// <summary>The same guard in exact moments, in steps of 1/60 s, and in one long step, also through the moment at which holding it breaks it.</summary>
    [Theory]
    [InlineData(.4f, 60, 0)]
    [InlineData(1.5f, 60, 0)]
    [InlineData(6, 60, 0)]
    [InlineData(6, 10, 0)]
    [InlineData(3.55f, 10, 0)]
    [InlineData(2.5f, 1, 0)]
    [InlineData(1.1f, 0, 0)]
    [InlineData(4, 10, .3f)]
    [InlineData(1.9f, 3, .3f)]
    [InlineData(4, 10, 1)]
    public void Steps_of_any_length_come_to_the_same(float seconds, float breath, float fromStart)
    {
        Someone exact = new(), sixty = new(), once = new();
        foreach (Someone who in (Someone[])[exact, sixty, once])
        {
            (who.Breath, who.Values) = (breath, who.Values with { FromStart = fromStart });
            who.Guard.Press();
            who.Goes(0);
        }
        bool exactly = false, bySixty = false;
        for (float left = seconds; left > 1e-5f;)
        {
            float piece = MathF.Min(left, exact.Guard.Until(exact.Now));
            exactly |= exact.Goes(piece).Broke;
            left -= piece;
        }
        for (int i = 0; i < (int)MathF.Round(seconds * 60); i++) bySixty |= sixty.Goes(Sixtieth).Broke;
        Assert.Equal((exactly, exactly), (bySixty, once.Goes(seconds).Broke));
        foreach (Someone who in (Someone[])[sixty, once])
        {
            Assert.Equal(exact.Breath, who.Breath, .01f);
            Assert.Equal(exact.Guard.Up, who.Guard.Up, .001f);
            Assert.Equal(exact.Guard.WasDown, who.Guard.WasDown, .001f);
            Assert.Equal(exact.Guard.Counted, who.Guard.Counted, .001f);
            Assert.Equal(exact.Guard.State.Tires, who.Guard.State.Tires, .001f);
            Assert.Equal(exact.Guard.Height, who.Guard.Height, .01f);
            Assert.Equal((exact.Guard.Does, exact.Guard.Out), (who.Guard.Does, who.Guard.Out));
        }
        if (!exactly) Assert.Equal(seconds - .8f * .13f, once.Guard.Counted, .001f);
    }

    /// <summary>Their stamina comes back between two updates, and they tap in the same one: there is enough, so it comes up. A little less isn't enough.</summary>
    [Theory]
    [InlineData(25, Sixtieth, true)]
    [InlineData(25, 0, true)]
    [InlineData(25, 10, true)]
    [InlineData(24.99f, Sixtieth, false)]
    [InlineData(24.99f, 0, false)]
    public void A_tap_goes_by_the_stamina_there_is_now(float breath, float seconds, bool comes)
    {
        Someone who = new() { Breath = 8, Values = new() { Grace = 0, Grows = 0 } };
        who.Guard.Press();
        who.Goes(.3f);
        Assert.Equal(GuardMet.Broke, who.Meets(20));
        who.Guard.Release();
        who.Goes(1);
        Assert.Equal((GuardIs.Down, true), (who.Guard.Does, who.Guard.Out));
        who.Breath = breath;
        who.Guard.Press();
        who.Guard.Release();
        GuardStep step = who.Goes(seconds);
        Assert.Equal((comes, comes ? KeptDown.Nothing : KeptDown.Breath), (step.Rose, step.Kept));
    }

    [Theory]
    [InlineData(Sixtieth)]
    [InlineData(.05f)]
    [InlineData(100)]
    public void It_breaks_when_it_should_whatever_the_step(float at)
    {
        Someone who = new() { Breath = 10, Values = new() { Grace = 0, Grows = 0 } };
        who.Guard.Press();
        float passed = 0;
        bool broke = false;
        for (; passed < 90 && !broke; passed += at) broke = who.Goes(at).Broke;
        Assert.True(broke);
        // Ten at five a second.
        if (at < 1) Assert.InRange(passed, 2 - at, 2 + at + .001f);
        Assert.True(who.Guard.Out);
        Assert.InRange(who.Breath, 0, 1e-3f);
        Assert.False(who.Guard.Counts(who.Values));
    }

    [Fact]
    public void A_broken_one_stops_nothing_and_waits_for_enough_stamina()
    {
        Someone who = new() { Breath = 8, Values = new() { Grace = 0, Grows = 0 } };
        who.Guard.Press();
        who.Goes(.3f);
        Assert.Equal(GuardMet.Broke, who.Meets(20));
        Assert.Equal(0, who.Breath, .001f);
        Assert.Equal(GuardMet.Down, who.Meets(1));
        // Still held, it says why it stays down, and comes up by itself at 25.
        who.Goes(.1f);
        Assert.Equal((KeptDown.Breath, false), (who.Guard.KeptDown, who.Guard.WantsTime && who.Guard.Does == GuardIs.Down));
        who.Breath = 24.9f;
        who.Goes(1);
        Assert.Equal(GuardIs.Down, who.Guard.Does);
        who.Breath = 25;
        who.Goes(Sixtieth);
        Assert.True(who.Guard.IsUp);
    }

    [Fact]
    public void A_tap_for_which_there_is_no_stamina_is_forgotten_and_told()
    {
        Someone who = new() { Breath = 0 };
        who.Guard.RunsOut();
        who.Guard.Press();
        who.Guard.Release();
        Assert.Equal(KeptDown.Breath, who.Goes(Sixtieth).Kept);
        who.Breath = 60;
        Assert.Equal(KeptDown.Nothing, who.Goes(1).Kept);
        Assert.False(who.Guard.Wanted);
        Assert.Equal(GuardIs.Down, who.Guard.Does);
    }

    /// <summary>Without any stamina a fresh one can still be raised, since it costs nothing yet, and breaks as soon as it costs something. A tired one stays down.</summary>
    [Fact]
    public void With_no_stamina_left_only_a_fresh_one_comes_up()
    {
        Someone who = new() { Breath = 0 };
        who.Guard.Press();
        who.Goes(.5f);
        Assert.Equal(GuardMet.Stopped, who.Meets(20));
        Assert.True(who.Goes(.2f).Broke);

        Someone tired = new();
        tired.Guard.Press();
        tired.Goes(1);
        tired.Guard.Swings();
        tired.Breath = 0;
        tired.Goes(.1f);
        Assert.Equal((false, KeptDown.Breath), (tired.Guard.IsUp, tired.Guard.KeptDown));
    }

    [Fact]
    public void A_fresh_one_stops_a_blow_for_nothing_and_a_tired_one_pays()
    {
        Someone who = new();
        who.Guard.Press();
        who.Goes(.5f);
        Assert.Equal((GuardMet.Stopped, 60f), (who.Meets(20), who.Breath));
        who.Goes(2);
        float before = who.Breath;
        Assert.Equal((GuardMet.Stopped, before - 20), (who.Meets(20), who.Breath));
        // Tapping doesn't make it fresh: it forgets no faster than it rests.
        who.Guard.Release();
        who.Goes(.3f);
        who.Guard.Press();
        who.Goes(.2f);
        Assert.False(who.Guard.Fresh(who.Values));
    }

    [Fact]
    public void It_covers_a_side_and_no_more()
    {
        Someone who = new();
        who.Guard.Press();
        who.Goes(.2f);
        foreach (float yaw in (float[])[0, 1, 3, -2.5f])
        {
            Vector3 looks = new(MathF.Sin(yaw), 0, -MathF.Cos(yaw)), right = Vector3.Cross(looks, Vector3.UnitY), at = new(3, 1, -7);
            Assert.Equal(0, Guard.Off(at, looks, at + looks * 2 + Vector3.UnitY * 5), .01f);
            Assert.Equal(90, Guard.Off(at, looks, at + right), .01f);
            Assert.Equal(-45, Guard.Off(at, looks, at + looks - right), .01f);
        }
        Assert.Equal(GuardMet.Stopped, who.Meets(0, -59));
        Assert.Equal(GuardMet.Aside, who.Meets(0, 61));
    }

    [Fact]
    public void A_game_can_let_a_part_through_or_all_of_it_and_break_a_guard_or_spare_it()
    {
        Someone who = new() { Values = new() { Grace = 0, Grows = 0 } };
        who.Guard.Press();
        who.Goes(.2f);
        GuardedBlow blow = who.Guard.Meets(who.Now, 0, 20);
        Assert.Equal((1f, 20f, false), (blow.Stops, blow.Costs, blow.Breaks));
        blow.Stops = .5f;
        Assert.Equal(GuardMet.Partly, who.Guard.Takes(who.Now, ref blow));
        Assert.Equal(20, blow.Spends);

        blow = who.Guard.Meets(who.Now, 0, 0);
        blow.Stops = 0;
        Assert.Equal(GuardMet.Through, who.Guard.Takes(who.Now, ref blow));
        Assert.True(who.Guard.Counts(who.Values));

        // One that would break is spared, and keeps a little.
        blow = who.Guard.Meets(who.Now, 0, 500);
        Assert.True(blow.Breaks);
        blow.Breaks = false;
        Assert.Equal(GuardMet.Stopped, who.Guard.Takes(who.Now, ref blow));
        Assert.InRange(who.Breath - blow.Spends, 1e-5f, 1e-3f);

        // And one from the side that it doesn't cover is stopped, and breaks it.
        blow = who.Guard.Meets(who.Now, 170, 5);
        (blow.Stops, blow.Breaks) = (1, true);
        Assert.Equal(GuardMet.Broke, who.Guard.Takes(who.Now, ref blow));
        Assert.False(who.Guard.Counts(who.Values));
    }

    [Fact]
    public void Two_blows_at_one_moment_can_get_two_answers()
    {
        Someone who = new() { Breath = 15, Values = new() { Grace = 0, Grows = 0 } };
        who.Guard.Press();
        who.Goes(.2f);
        Assert.Equal(GuardMet.Stopped, who.Meets(10));
        Assert.Equal(GuardMet.Broke, who.Meets(10));
        Assert.Equal(GuardMet.Down, who.Meets(10));
    }

    /// <summary>A key that goes down and up between two updates, however far apart they are, still shows a whole short guard.</summary>
    [Fact]
    public void A_tap_within_one_update_is_a_whole_short_guard()
    {
        foreach (float at in (float[])[Sixtieth, .01f])
        {
            Someone who = new();
            who.Guard.Press();
            who.Guard.Release();
            Assert.True(who.Guard.WantsTime);
            float up = 0;
            for (float passed = 0; passed < 1; passed += at)
            {
                who.Goes(at);
                if (who.Guard.IsUp) up += at;
            }
            Assert.InRange(up, .3f - at - .001f, .3f + at);
            Assert.False(who.Guard.WantsTime);
        }
    }

    [Fact]
    public void It_waits_for_a_swing_and_breaks_off_one_that_gives_way_only_if_asked_anew()
    {
        Someone who = new();
        who.Guard.Press();
        who.Goes(.2f);
        // Held through a blow of their own, it doesn't break that off and comes up afterwards.
        who.Guard.Swings();
        Assert.Equal(0, who.Guard.Height);
        who.Hands = GuardHands.GiveWay;
        Assert.Equal(KeptDown.Hands, who.Goes(.1f).Kept);
        Assert.True(who.Guard.WantsTime);
        who.Guard.Press();
        Assert.True(who.Goes(0).Rose);

        who.Guard.Swings();
        who.Guard.Press();
        who.Hands = GuardHands.Taken;
        Assert.False(who.Goes(.5f).Rose);
        who.Hands = GuardHands.Free;
        Assert.True(who.Goes(0).Rose);
    }

    [Fact]
    public void One_that_is_up_comes_down_for_hands_that_are_taken_and_for_a_game_that_forbids_it()
    {
        foreach (bool forbids in (bool[])[false, true])
        {
            Someone who = new();
            who.Guard.Press();
            who.Goes(.2f);
            if (forbids) who.Forbidden = true;
            else who.Hands = GuardHands.Taken;
            who.Goes(0);
            Assert.Equal((GuardIs.Falling, forbids ? KeptDown.Forbidden : KeptDown.Hands), (who.Guard.Does, who.Guard.KeptDown));
            who.Goes(1);
            Assert.Equal(GuardIs.Down, who.Guard.Does);
        }
    }

    /// <summary>What a game needs that has something of its own for a guard raised at the right moment, and not for one that is tapped all the time.</summary>
    [Fact]
    public void It_says_how_long_it_has_counted_and_how_long_it_was_down_before()
    {
        foreach (float at in (float[])[.001f, .05f])
        {
            Someone who = new();
            Assert.Equal(1000, who.Guard.WasDown);
            who.Guard.Press();
            who.Goes(.2f, at);
            Assert.Equal((.2f - .8f * .13f, 1000f), (who.Guard.Counted, who.Guard.WasDown), Near);
            who.Goes(.15f, at);
            who.Guard.Release();
            who.Goes(0);
            Assert.Equal(0, who.Guard.WasDown);
            who.Goes(.15f, at);
            Assert.Equal((0f, .15f), (who.Guard.Counted, who.Guard.WasDown), Near);
            who.Guard.Press();
            who.Goes(.1f, at);
            // It turned round halfway, and it has counted only since it was far enough up again.
            Assert.Equal(.15f, who.Guard.WasDown, .001f);
            Assert.InRange(who.Guard.Counted, .001f, .1f);
            // Both are right after a load as well.
            Guard loaded = who.Loaded().Guard;
            Assert.Equal((who.Guard.Counted, who.Guard.WasDown), (loaded.Counted, loaded.WasDown));
        }
    }

    [Fact]
    public void One_that_is_asked_for_again_as_it_comes_down_is_no_new_one()
    {
        Someone who = new();
        who.Guard.Press();
        who.Goes(.5f);
        who.Guard.Release();
        who.Goes(0);
        who.Guard.Press();
        who.Goes(.1f);
        Assert.Equal(.6f, who.Guard.Up, .001f);
        Assert.Equal(0, who.Guard.WasDown);
        Assert.Equal(.6f - .8f * .13f, who.Guard.Counted, .001f);
    }

    /// <summary>Saved in the middle of rising, holding, falling and out of breath, it goes on the same.</summary>
    [Theory]
    [InlineData(.05f)]
    [InlineData(1.1f)]
    [InlineData(2.2f)]
    [InlineData(4)]
    [InlineData(5.5f)]
    public void A_save_goes_on_the_same(float when)
    {
        Someone who = new() { Breath = 14, Back = 8 }, loaded = null!;
        for (int i = 0; i < 60 * 12; i++)
        {
            float at = i * Sixtieth;
            if (loaded is null && at >= when) loaded = who.Loaded();
            foreach (Someone one in loaded is null ? (Someone[])[who] : [who, loaded])
            {
                if (i % 200 == 0) one.Guard.Press();
                if (i % 200 == 130) one.Guard.Release();
                one.Goes(Sixtieth);
                if (i % 90 == 0) one.Meets(6);
            }
            if (loaded is not null) Assert.Equal((who.Guard.State, who.Breath), (loaded.Guard.State, loaded.Breath));
        }
        Assert.NotNull(loaded);
    }

    /// <summary>A window that loses the keys, or a load that forgets them, lets go of it. That is no way to a fresh guard or to breath.</summary>
    [Fact]
    public void Dropping_it_keeps_how_tired_it_is_and_whether_it_broke()
    {
        Someone who = new();
        who.Guard.Press();
        who.Goes(1.5f);
        float tired = who.Guard.Tired(who.Values);
        who.Guard.Drops();
        Assert.Equal(tired, who.Guard.Tired(who.Values));
        who.Goes(0);
        Assert.Equal(GuardIs.Falling, who.Guard.Does);
        Assert.False(who.Guard.Wanted);

        // Also one that was only just tapped.
        Someone tapped = new();
        tapped.Guard.Press();
        tapped.Goes(.05f);
        tapped.Guard.Drops();
        tapped.Goes(0);
        Assert.False(tapped.Guard.IsUp);

        who.Guard.RunsOut();
        who.Guard.Drops();
        Assert.True(who.Loaded().Guard.Out);
    }

    /// <summary>Somebody sleeps for hours, with the guard dropped and the stamina filled first: it is fresh again, and it takes no time to work out.</summary>
    [Fact]
    public void Hours_pass_in_one_step()
    {
        Someone who = new() { Breath = 1, Values = new() { Grace = 0, Grows = 0 } };
        who.Guard.Press();
        who.Goes(1);
        Assert.True(who.Guard.Out);
        who.Guard.Drops();
        who.Breath = 60;
        who.Goes(8 * 3600);
        Assert.Equal((GuardIs.Down, false, 0f, 1000f), (who.Guard.Does, who.Guard.Out, who.Guard.State.Tires, who.Guard.WasDown));

        // And held all that time it breaks, waits and costs no more than there is.
        who.Guard.Press();
        who.Goes(8 * 3600);
        Assert.InRange(who.Breath, 0, 60);
    }

    [Theory]
    [InlineData(.6f, 1.4f, 2, 0)]
    [InlineData(.2f, .3f, 1, .25f)]
    [InlineData(0, 3, 5, 0)]
    public void Its_cost_grows_smoothly(float grace, float grows, float bends, float from)
    {
        GuardValues values = new() { Grace = grace, Grows = grows, Bends = bends, FromStart = from };
        const float piece = .001f;
        float before = from, sum = 0;
        for (int i = 1; i * piece < grace + grows + 1; i++)
        {
            float now = values.After(i * piece);
            Assert.InRange(now - before, 0, bends / grows * piece * 1.05f);
            sum += (before + now) / 2 * piece;
            before = now;
        }
        Assert.Equal((from, 1f), (values.After(grace), before));
        Someone fine = new() { Breath = 1000, Values = values }, coarse = new() { Breath = 1000, Values = values };
        foreach (Someone who in (Someone[])[fine, coarse]) who.Guard.Press();
        fine.Goes(grace + grows + 1, piece);
        coarse.Goes(grace + grows + 1, .25f);
        Assert.Equal(5 * sum, 1000 - fine.Breath, .06f);
        Assert.Equal(fine.Breath, coarse.Breath, .06f);
    }

    [Fact]
    public void A_flat_one_costs_the_whole_from_the_first_moment()
    {
        Someone who = new() { Values = new() { FromStart = 1 } };
        who.Guard.Press();
        who.Goes(.5f);
        Assert.Equal(57.5f, who.Breath, .001f);
        Assert.Equal(GuardMet.Stopped, who.Meets(20));
        Assert.Equal(37.5f, who.Breath, .001f);
    }

    [Fact]
    public void A_step_and_a_blow_use_no_memory()
    {
        Someone who = new() { Back = 8 };
        who.Guard.Press();
        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int i = 0; i < 500; i++)
            {
                who.Goes(Sixtieth);
                if (i % 50 == 0) who.Meets(3);
            }
        }));
    }

    private static bool Near((float, float) one, (float, float) other) => MathF.Abs(one.Item1 - other.Item1) < .001f && MathF.Abs(one.Item2 - other.Item2) < .001f;
}
