using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>What somebody is doing, for a game that has no roster and passes the time itself.</summary>
public sealed class DoingTests
{
    private static readonly BlowTimes Cut = new(.4f, .1f, .5f) { Holds = .2f, Commits = .45f };
    private static readonly ReelValues Man = new();

    [Fact]
    public void A_blow_goes_through_its_parts_and_tells_each_moment_once_at_any_step()
    {
        foreach (float step in (float[])[1f / 480, 1f / 60, 1f / 47, .13f, 5])
        {
            Doing doing = new();
            doing.Begin(Cut);
            List<(string, float)> told = [];
            List<DoingIs> was = [doing.Is];
            float clock = 0;
            for (float passed = 0; passed < 1.4f; passed += step)
                for (float left = step; left > 0;)
                {
                    DoingStep now = doing.Step(left);
                    clock += left - now.Left;
                    left = now.Left;
                    if (now.Commits) told.Add(("commits", clock));
                    if (now.Hits) told.Add(("hits", clock));
                    if (now.Hits) Assert.True(doing is { Is: DoingIs.Strike, Over: > .9999f }, $"{doing.Is} {doing.Over}");
                    doing.Next();
                    if (doing.Is != was[^1]) was.Add(doing.Is);
                }
            Assert.Equal(["commits", "hits"], told.Select(one => one.Item1));
            Assert.Equal(.45f, told[0].Item2, .0001f);
            Assert.Equal(.7f, told[1].Item2, .0001f);
            Assert.Equal([DoingIs.Warning, DoingIs.Committed, DoingIs.Strike, DoingIs.Recovery, DoingIs.Free], was);
            Assert.Equal((1u, 5u), (doing.Count, doing.Changes));
        }
    }

    [Fact]
    public void How_much_is_over_runs_from_nothing_to_all_in_each_part_and_a_stance_agrees_with_it()
    {
        Doing doing = new() { Rest = Stance.Walking };
        doing.Begin(Cut);
        (DoingIs is_, float over) = (doing.Is, 0);
        for (int i = 0; i < 1000 && doing.Is != DoingIs.Free; i++)
        {
            Assert.Equal(Stance.Striking, doing.Now);
            doing.Step(MathF.Min(.01f, MathF.Max(1e-6f, doing.Until)));
            if (doing.Is != is_) (is_, over) = (doing.Is, 0);
            Assert.InRange(doing.Over, over, 1);
            over = doing.Over;
        }
        Assert.Equal((DoingIs.Free, Stance.Walking, 0), (doing.Is, doing.Now, doing.Over));
    }

    [Fact]
    public void Whoever_goes_on_aiming_commits_later_and_strikes_later()
    {
        Doing doing = new();
        doing.Begin(new BlowTimes(.5f, .1f, .5f) { Holds = .3f, Commits = .4f });
        int asked = 0;
        float clock = 0, committed = 0, hit = 0;
        while (doing.Is != DoingIs.Free)
        {
            DoingStep step = doing.Step(.01f);
            clock += .01f - step.Left;
            if (step.Commits && ++asked < 20) doing.Waits(.05f);
            else if (step.Commits) committed = clock;
            if (step.Hits) hit = clock;
        }
        Assert.Equal(20, asked);
        Assert.Equal(.4f + 19 * .05f, committed, .0001f);
        Assert.Equal(.9f + 19 * .05f, hit, .0001f);
    }

    [Theory]
    [InlineData(HitDoes.Flinch, DoingIs.Flinch, .3f)]
    [InlineData(HitDoes.Stagger, DoingIs.Stagger, .9f)]
    [InlineData(HitDoes.Fall, DoingIs.Down, 3f)]
    public void A_flinch_a_stagger_or_a_fall_takes_the_place_of_the_blow(HitDoes does, DoingIs becomes, float lasts)
    {
        Doing doing = new() { Guard = new Guard() };
        doing.Begin(Cut);
        doing.Guard.Press();
        doing.Step(.3f);
        uint changes = doing.Changes;
        Assert.True(doing.Takes(does, default, Man));
        Assert.Equal((becomes, 0, false, changes + 1), (doing.Is, doing.Over, doing.IsUnderWay, doing.Changes));
        float clock = 0;
        while (doing.Is == becomes)
        {
            DoingStep step = doing.Step(.02f);
            Assert.False(step.Hits || step.Commits);
            clock += .02f - step.Left;
        }
        Assert.InRange(clock, lasts, lasts + .021f);
    }

    [Fact]
    public void Nothing_and_a_jolt_leave_them_at_what_they_are_at()
    {
        Doing doing = new();
        doing.Begin(Cut);
        doing.Step(.3f);
        uint changes = doing.Changes;
        Assert.False(doing.Takes(HitDoes.Jolt, default, Man));
        Assert.False(doing.Takes(HitDoes.Nothing, Vector3.UnitX, Man));
        Assert.Equal((DoingIs.Warning, changes, true), (doing.Is, doing.Changes, doing.IsPushed));
    }

    [Fact]
    public void A_guard_is_what_they_are_doing_and_one_that_rises_ends_the_rest_of_a_blow()
    {
        Guard guard = new();
        Doing doing = new() { Guard = guard };
        GuardNow now = new() { Values = new(), Breath = 60 };
        guard.Press();
        Assert.True(doing.Guards(0, now).Rose);
        Assert.Equal(DoingIs.Guard, doing.Is);
        // Their own blow takes their arms, and the guard waits.
        doing.Begin(new BlowTimes(.2f, 0, .5f));
        Assert.Equal((DoingIs.Warning, 0), (doing.Is, guard.Height));
        Assert.False(doing.Guards(.1f, now with { Hands = GuardHands.Taken }).Rose);
        Assert.True(doing.Step(.2f).Hits);
        doing.Next();
        Assert.Equal(DoingIs.Recovery, doing.Is);
        Assert.True(doing.Guards(0, now).Rose);
        Assert.Equal((DoingIs.Guard, Stance.Standing), (doing.Is, doing.Now));
        // None rises while they stagger, however long it is held.
        doing.Takes(HitDoes.Stagger, default, Man);
        Assert.False(doing.Guards(.5f, now).Rose);
        Assert.Equal((DoingIs.Stagger, 0), (doing.Is, guard.Height));
    }

    [Fact]
    public void Whose_weapon_is_turned_aside_is_open_from_the_hit_point_on()
    {
        Doing doing = new();
        doing.Begin(new BlowTimes(.2f, .1f, .5f));
        doing.Step(.2f);
        doing.Step(.05f);
        doing.Opens(1.2f);
        Assert.Equal(DoingIs.Strike, doing.Is);
        Assert.True(doing.Step(1).Hits);
        doing.Next();
        Assert.Equal((DoingIs.Recovery, true, 1.2f), (doing.Is, doing.IsOpen, doing.Until));
        // A flinch in it frees nobody sooner.
        doing.Step(.1f);
        doing.Takes(HitDoes.Flinch, default, Man);
        Assert.Equal(1.1f, doing.Until, .0001f);
    }

    /// <summary>However a push is cut into steps, and also where the world waits in the middle of it, it comes to the same.</summary>
    [Fact]
    public void A_push_is_used_up_once()
    {
        foreach (float step in (float[])[1f / 480, 1f / 60, .04f, 1])
        {
            Doing doing = new();
            doing.Takes(HitDoes.Flinch, new(.6f, 0, 0), Man);
            float at = 0;
            for (int i = 0; i * step < 1; i++)
            {
                for (float left = step; left > 0;)
                {
                    left = doing.Step(left).Left;
                    at += doing.Goes().X;
                }
                // The world waits, and whoever moves the bodies asks all the same.
                at += doing.Goes().X + doing.Goes().X;
            }
            Assert.Equal(.6f, at, .0001f);
        }
    }

    [Fact]
    public void A_push_that_nobody_asked_for_is_not_kept_for_later()
    {
        Doing doing = new();
        doing.Takes(HitDoes.Flinch, new(.6f, 0, 0), Man with { Pushed = .2f });
        // They are held by something for the first half.
        for (int i = 0; i < 10; i++) doing.Step(.01f);
        float at = 0;
        for (int i = 0; i < 100; i++)
        {
            doing.Step(.01f);
            at += doing.Goes().X;
        }
        Assert.Equal(.3f, at, .0001f);
    }

    [Theory]
    [InlineData(HitDoes.Flinch)]
    [InlineData(HitDoes.Stagger)]
    [InlineData(HitDoes.Fall)]
    public void A_save_in_the_middle_of_it_goes_on_to_the_same_end(HitDoes does)
    {
        Doing doing = new(), loaded = new();
        doing.Takes(does, new(.6f, 0, .2f), Man);
        for (int i = 0; i < 5; i++) doing.Step(.02f);
        doing.Goes();
        loaded.State = doing.State;
        Assert.Equal((doing.Is, doing.Until, doing.Over), (loaded.Is, loaded.Until, loaded.Over));
        (Vector3 one, Vector3 other) = (default, default);
        for (int i = 0; i < 300; i++)
        {
            Assert.Equal(doing.Step(.02f).Ends, loaded.Step(.02f).Ends);
            (one, other) = (one + doing.Goes(), other + loaded.Goes());
            Assert.Equal(doing.Is, loaded.Is);
        }
        // To the last digit, or a fight that was saved would sooner or later go another way.
        Assert.True(one == other && one.X > .15f, $"{one} {other}");
        // And how soon they flinch again.
        Assert.Equal(doing.State, loaded.State);
    }

    /// <summary>However often it is saved meanwhile, a push ends in the very same spot.</summary>
    [Fact]
    public void A_push_that_is_saved_at_every_step_goes_just_as_far()
    {
        Doing doing = new(), loaded = new();
        foreach (Doing one in (Doing[])[doing, loaded]) one.Takes(HitDoes.Stagger, new(.61f, 0, .23f), Man);
        (Vector3 one, Vector3 other) at = default;
        for (int i = 0; i < 100; i++)
        {
            loaded = new() { State = loaded.State };
            doing.Step(1f / 60);
            loaded.Step(1f / 60);
            at = (at.one + doing.Goes(), at.other + loaded.Goes());
            Assert.Equal(doing.State, loaded.State);
        }
        Assert.True(at.one == at.other && at.one.X > .15f, $"{at.one} {at.other}");
    }

    /// <summary>A save from before the whole push was kept has only what was left of it, and that still goes on.</summary>
    [Fact]
    public void An_older_save_goes_on_with_what_was_left_of_a_push()
    {
        Doing doing = new(), loaded = new();
        doing.Takes(HitDoes.Stagger, new(.6f, 0, .2f), Man);
        for (int i = 0; i < 5; i++) doing.Step(.02f);
        loaded.State = doing.State with { PushWhole = default, PushTakes = 0 };
        (Vector3 one, Vector3 other) = (default, default);
        for (int i = 0; i < 100; i++)
        {
            doing.Step(.02f);
            loaded.Step(.02f);
            (one, other) = (one + doing.Goes(), other + loaded.Goes());
        }
        Assert.True(Vector3.Distance(one, other) < 1e-5f && one.X > .15f, $"{one} {other}");
    }

    /// <summary>What the blow before this one had is no part of a save.</summary>
    [Fact]
    public void A_blow_without_a_commit_keeps_nothing_of_the_one_before()
    {
        Doing doing = new(), loaded = new();
        doing.Begin(Cut);
        for (int i = 0; i < 200; i++)
            for (float left = .01f; left > 0; doing.Next()) left = doing.Step(left).Left;
        doing.Begin(new BlowTimes(.2f, .1f, .5f));
        doing.Step(.05f);
        loaded.State = doing.State;
        Assert.Equal(0, doing.State.Blow!.Value.Committed);
        Assert.Equal(doing.State, loaded.State);
    }

    [Fact]
    public void Whoever_is_open_still_is_after_loading()
    {
        Doing doing = new(), loaded = new();
        doing.Begin(new BlowTimes(.2f, 0, .5f));
        doing.Opens(1.2f);
        doing.Step(.2f);
        doing.Step(.3f);
        loaded.State = doing.State;
        Assert.Equal((DoingIs.Recovery, true, doing.Until, doing.Over), (loaded.Is, loaded.IsOpen, loaded.Until, loaded.Over));
        loaded.Step(1);
        loaded.Next();
        Assert.Equal((DoingIs.Free, false), (loaded.Is, loaded.IsOpen));
    }

    /// <summary>A blow under way and its push both continue from a save through commit, strike and recovery.</summary>
    [Fact]
    public void A_save_keeps_a_blow_under_way_and_the_push()
    {
        foreach (float saveAt in (float[])[.2f, .42f, .5f, .65f, .85f])
        {
            Doing doing = new(), loaded = new();
            doing.Begin(Cut);
            doing.Takes(HitDoes.Jolt, Vector3.UnitX, Man);
            for (float passed = 0; passed < saveAt; passed += .01f)
            {
                for (float left = .01f; left > 0;)
                {
                    left = doing.Step(left).Left;
                    doing.Next();
                }
            }
            doing.Goes();
            loaded.State = doing.State;
            Assert.Equal((doing.Is, doing.IsHeld, doing.IsUnderWay, doing.Count, doing.IsPushed), (loaded.Is, loaded.IsHeld, loaded.IsUnderWay, loaded.Count, loaded.IsPushed));
            Assert.Equal(doing.Into, loaded.Into, 1e-5f);
            Assert.Equal(doing.Until, loaded.Until, 1e-5f);

            List<(string, DoingIs)> a = [], b = [];
            (Vector3 pa, Vector3 pb) = (default, default);
            for (int i = 0; i < 150; i++)
            {
                for (float left = .01f; left > 0;)
                {
                    DoingStep sa = doing.Step(left);
                    if (sa.Commits) a.Add(("commits", doing.Is));
                    if (sa.Hits) a.Add(("hits", doing.Is));
                    doing.Next();
                    left = sa.Left;
                }
                for (float left = .01f; left > 0;)
                {
                    DoingStep sb = loaded.Step(left);
                    if (sb.Commits) b.Add(("commits", loaded.Is));
                    if (sb.Hits) b.Add(("hits", loaded.Is));
                    loaded.Next();
                    left = sb.Left;
                }
                (pa, pb) = (pa + doing.Goes(), pb + loaded.Goes());
                Assert.Equal(doing.Is, loaded.Is);
            }
            Assert.Equal(a, b);
            Assert.True(Vector3.Distance(pa, pb) < 1e-5f, $"{pa} vs {pb}");
        }
        Assert.Equal(DoingIs.Free, new DoingState().Is);
    }
}
