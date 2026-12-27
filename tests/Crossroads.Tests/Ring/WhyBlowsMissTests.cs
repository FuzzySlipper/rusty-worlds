using System.Numerics;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Blow = Crossroads.Ring.Blow;
using Seen = Crossroads.Ring.Seen;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Ring;

/// <summary>Every blow and shot of the ring that doesn't land says why, and it is what the ring itself went by (docs/developer-tools.md).</summary>
public sealed class WhyBlowsMissTests
{
    private const float Step = 1f / 60;
    private static readonly Vector3 Toward = -Vector3.UnitZ, Away = Vector3.UnitZ;

    [Fact]
    public void One_that_lands_and_one_that_a_guard_stops()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above);
        LoggedStrike lands = Next(fight, _ => default);
        Assert.Equal(("fighter", "you", true, ""), (lands.By, lands.Whom, lands.Landed, lands.Why));
        Assert.Equal(fight.Values.Foe.Takes * 100, lands.Struck[0].Harm, .001);
        fight.Yours.Asks(true);
        LoggedStrike stopped = Next(fight, _ => default);
        Assert.Equal((false, RingLog.Guarded), (stopped.Landed, stopped.Says));
        Assert.Equal(1, fight.Stopped);
    }

    /// <summary>Whoever leaves the lane after he has committed himself has stepped away, by exactly what the ring measured.</summary>
    [Theory]
    [InlineData(0, 3)]
    [InlineData(3, 0)]
    [InlineData(-3, 0)]
    public void Whoever_steps_out_of_the_way_is_told_by_how_much(float aside, float back)
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above);
        LoggedStrike one = Next(fight, now => now.Committed is null ? default : new Vector3(aside, 0, back) * Step);
        Seen seen = fight.Last!;
        Assert.Equal((Came.Missed, WhyMissed.SteppedAway), (seen.Came, one.Why));
        Assert.True(one.Moved > .5f, $"{one.Moved}");
        // You look at him, so what is your right is his left.
        Assert.Equal(aside == 0 ? null : aside > 0 ? "left" : "right", one.Side);
        Assert.Equal(aside == 0 ? seen.Ahead - seen.Curve.Climax : MathF.Abs(seen.Aside) - seen.Curve.ToSide, one.Metres!.Value, .001f);
        // The lane is as long as the blow reaches.
        Assert.Equal(4, one.Outline!.Count);
        Assert.Equal(seen.Curve.Climax, Vector3.Distance(one.Outline[1], one.Outline[2]), .001f);
    }

    /// <summary>A swing from the side is a fan and no lane, and says how far its smear stayed from you.</summary>
    [Fact]
    public void A_sweep_that_does_not_reach_you_says_so()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.FromRight);
        LoggedStrike one = Next(fight, now => now.Committed is null ? default : Away * 3 * Step);
        Assert.Equal((WhyMissed.SteppedAway, null), (one.Why, one.Side));
        Assert.Equal(fight.Last!.Gap, one.Metres!.Value, .001f);
        Assert.True(one.Outline!.Count > 4);
    }

    /// <summary>He strikes too short, and a small step while he does isn't what saved you.</summary>
    [Fact]
    public void A_step_that_did_not_matter_is_no_reason()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above);
        // Once he has committed himself he is put further off, so that he can't reach you.
        LoggedStrike one = Next(fight, now =>
        {
            if (now.Committed is null) return default;
            fight.Foes[0].Stand(fight.You - Vector3.UnitZ * 5, MathF.PI);
            return Away * .6f * Step;
        });
        Assert.True(one.Moved > .15f && one.Moved < one.Metres, $"{one}");
        Assert.Equal(WhyMissed.TooFar, one.Why);
    }

    /// <summary>One who was out of reach when he committed himself and comes nearer, but not near enough, hasn't stepped away. That goes for each way to miss.</summary>
    [Theory]
    [InlineData("above", 0, .5f, 0, -.3f, WhyMissed.TooFar)]
    [InlineData("above", .5f, 0, -.3f, 0, WhyMissed.Beside)]
    [InlineData("side", 0, 1.2f, 0, -.3f, WhyMissed.TooFar)]
    [InlineData("aimed", 0, .5f, 0, -.3f, WhyMissed.TooFar)]
    public void Whoever_was_never_in_its_way_has_not_stepped_away(string how, float outAside, float outBack, float byAside, float byBack, string why)
    {
        RingFight fight = Begins(RingValues.Sword, how == "side" ? Blow.FromRight : Blow.Above, also: values => values.Count(how == "aimed" ? "dark-messiah" : "as-the-page"));
        bool put = false;
        Vector3 at = default;
        LoggedStrike one = Next(fight, now =>
        {
            if (now.Committed is null) return default;
            Fighter he = fight.Foes[0];
            if (!put)
            {
                // Where he will strike to, and so far outside of it. He counts it as where you stood.
                float beyond = how == "above" && outAside > 0 ? now.Curve.Climax / 2 : now.Curve.Climax;
                at = new(outAside > 0 ? now.Curve.ToSide + outAside : 0, 0, beyond + outBack);
                (put, now.YouThen) = (true, at);
                he.Stand(default, MathF.PI);
                return at - fight.You;
            }
            he.Stand(default, MathF.PI);
            Vector3 to = at + new Vector3(byAside, 0, byBack), left = to - fight.You;
            return left.Length() < .05f ? left : Vector3.Normalize(left) * .05f;
        });
        Assert.Equal((false, why), (one.Landed, one.Why));
        Assert.InRange(one.Moved, .25f, .35f);
        Assert.True(how == "side" || MathF.Abs(one.Metres!.Value - .2f) < .02f, $"{one}");
    }

    /// <summary>Off, nothing is noted for it, in a blow that misses, one that meets the post, or a shot.</summary>
    [Fact]
    public void Off_the_ring_notes_nothing_for_it()
    {
        foreach (string who in (string[])[RingValues.Sword, RingValues.Archer])
        {
            RingFight fight = Begins(who);
            fight.Log.Switch(false);
            for (int i = 0; i < 60 * 30; i++)
            {
                Vector3 you = new(MathF.Sin(i * .05f) * 2, 0, 0);
                fight.Step(Step, you, you + Vector3.UnitY * 1.6f, Toward);
                if (fight.Last is { } seen) Assert.Equal((null, false, null, null, null), (seen.YouThen, seen.WouldHaveMet, seen.Short, seen.Wall, seen.InTheWay));
            }
            Assert.True(fight.Missed > 0);
        }
    }

    [Fact]
    public void What_stands_between_is_named_for_his_blow_and_for_yours() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        scene.Values.Choose(RingValues.Sword);
        foreach (string name in (string[])["guard.often", "guard.against"]) Slide(scene.Values, name, 0);
        RingFight fight = new(scene.Values, scene.Ground.Barriers) { Only = Blow.Above };
        fight.Log.Switch(true);
        // He begins beside the post, for he doesn't strike at whom he can't see. Once he has committed himself it stands between you.
        Vector3 post = RingScene.Pillar.Centre with { Y = 0 }, off = Vector3.UnitZ * (RingScene.Pillar.Size.Z / 2 + .4f), beside = Vector3.UnitX * 2, you = default;
        fight.Begin(post - off + beside, post + off + beside);
        for (int i = 0; i < 60 * 60 && !fight.Log.Last.Any(one => one.By == "fighter"); i++)
        {
            Vector3 aside = fight.Foes[0].UnderWay?.Committed is null ? beside : default;
            you = post + off + aside;
            fight.Foes[0].Stand(post - off + aside, MathF.PI);
            fight.Step(Step, you, you + Vector3.UnitY * 1.6f, Toward);
        }
        LoggedStrike one = fight.Log.Last.First(one => one.By == "fighter");
        Assert.Equal((Came.WallBetween, WhyMissed.Between, "the post"), (fight.Last!.Came, one.Why, one.Between));
        Strikes(fight, you);
        one = Until(fight, "you", you);
        Assert.Equal((WhyMissed.Between, "the post", "fighter"), (one.Why, one.Between, one.Whom));
        Assert.NotNull(one.StoppedAt);
    });

    [Fact]
    public void Yours_says_how_far_beside_or_short_it_was_and_who_was_nearest()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above, far: 6);
        Strikes(fight, default);
        LoggedStrike one = Until(fight, "you", default, Toward);
        Assert.Equal((WhyMissed.TooFar, "fighter", false), (one.Why, one.Whom, one.WasMeant));
        Assert.StartsWith("nearest was fighter, ", one.Says, StringComparison.Ordinal);
        Strikes(fight, default);
        one = Until(fight, "you", default, Vector3.UnitX);
        Assert.Equal((WhyMissed.Beside, "left"), (one.Why, one.Side));
        // And a guard instead of a blow is a blow that never fell.
        Strikes(fight, default);
        fight.Yours.Asks(true);
        one = fight.Log.Last[^1];
        Assert.Equal("broken off, because you guarded instead", one.Says);
    }

    [Fact]
    public void His_guard_and_a_hit_of_yours_are_told()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above, far: 1.6f, also: values => Slide(values, "guard.often", 1));
        HashSet<string> told = [];
        for (int i = 0; i < 60 * 60; i++)
        {
            fight.Strike(hard: false);
            fight.Step(Step, default, Vector3.UnitY * 1.6f, Vector3.Normalize(fight.Foes[0].Feet + Vector3.UnitY * -.4f));
            foreach (LoggedStrike one in fight.Log.Last) told.Add($"{one.By}: {(one.Landed ? "landed" : one.Why)}");
        }
        Assert.Contains("you: landed", told);
        Assert.Contains("you: guarded", told);
        // Yours that lands in his warning breaks his off.
        Assert.Contains("fighter: broken off", told);
    }

    /// <summary>The first shot is meant to miss, and says that and not that he aimed badly.</summary>
    [Fact]
    public void A_shot_that_is_let_off_says_so_and_the_next_one_lands()
    {
        RingFight fight = Begins(RingValues.Archer);
        LoggedStrike first = Next(fight, _ => default), second = Next(fight, _ => default);
        Assert.Equal((true, false, RingLog.LetOff, $"let off, because {Pressure.First}"), (first.IsShot, first.Landed, first.Why, first.Says));
        Assert.True(second.Landed);
    }

    /// <summary>He doesn't shoot through a friend. After he has waited long enough he lowers the bow, and that is told too.</summary>
    [Fact]
    public void A_bow_that_is_lowered_because_a_friend_is_in_the_way_says_so()
    {
        RingValues values = new();
        values.Choose(RingValues.Archer);
        (_, _) = (values.Joined(RingValues.InFront), values.JoinedBy(RingValues.Sword));
        RingFight fight = new(values, null);
        fight.Log.Switch(true);
        fight.Begin(new(0, 0, -8), default);
        for (int i = 0; i < 60 * 60 && fight.Log.Last.All(one => one.By != "fighter"); i++)
        {
            // The other steps between them once he aims. Before that he wouldn't begin.
            fight.Foes[1].Stand(fight.Foes[0].Feet / 2 + (fight.Foes[0].UnderWay is null ? Vector3.UnitX * 3 : default), MathF.PI);
            fight.Step(Step, default, Vector3.UnitY * 1.6f, Toward);
        }
        LoggedStrike one = fight.Log.Last.First(one => one.By == "fighter");
        Assert.Equal((false, RingLog.Lowered, "lowered, because fighter-2 stood in the way"), (one.Landed, one.Why, one.Says));
        Assert.Equal("fighter-2", one.Between);
    }

    [Fact]
    public void A_shot_that_you_leave_goes_past_you_by_the_gap_it_had()
    {
        RingFight fight = Begins(RingValues.Archer, also: values => values.Press(RingValues.Pressures["tactical"]));
        LoggedStrike one = Next(fight, now => now.Committed is null ? default : Vector3.UnitX * 4 * Step);
        Assert.Equal((WhyMissed.SteppedAway, "left"), (one.Why, one.Side));
        Assert.Equal(fight.Last!.Gap, one.Metres!.Value, .001f);
    }

    /// <summary>With everything that flies and strikes, the fight is the same to the last figure, looked at or not.</summary>
    [Fact]
    public void The_fight_goes_the_same_way_whether_anybody_looks_or_not()
    {
        string off = Everything(false), on = Everything(true);
        Assert.Equal(off, on);

        static string Everything(bool on)
        {
            RingValues values = new();
            values.Choose(RingValues.Sword);
            (_, _) = (values.Joined(RingValues.InFront), values.JoinedBy(RingValues.Archer));
            (_, _) = (values.Thirds(RingValues.Behind), values.ThirdBy(RingValues.Gunner));
            values.Press(RingValues.Pressures["adventurous"]);
            RingFight fight = new(values, null);
            fight.Log.Switch(on);
            fight.Begin(new(0, 0, -2.4f), default);
            string all = "";
            for (int i = 0; i < 3000; i++)
            {
                if (i % 50 == 0) fight.Strike(hard: i % 100 == 0);
                if (i % 170 == 60) fight.Yours.Asks(true);
                if (i % 170 == 120) fight.Yours.Asks(false);
                Vector3 you = new(MathF.Sin(i * .01f), 0, 0);
                fight.Step(Step, you, you + Vector3.UnitY * 1.6f, Toward);
                if (i % 100 == 0) all += fight.Everything;
            }
            Assert.Equal(on, fight.Log.Last.Count > 10);
            Assert.All(fight.Log.Last, one => Assert.True(one.Landed || one.Why.Length > 0, $"{one}"));
            return all + fight.Everything;
        }
    }

    private static void Slide(RingValues values, string name, float to) => values.Set(RingValues.All.First(dial => dial.Owner == values.Who && dial.Name == name), to);

    private static RingFight Begins(string who, Blow? only = null, float? far = null, Action<RingValues>? also = null)
    {
        RingValues values = new();
        values.Choose(who);
        if (values.Foe.Kind.Guards) foreach (string name in (string[])["guard.often", "guard.against"]) Slide(values, name, 0);
        values.Press(RingValues.Pressures["adventurous"]);
        also?.Invoke(values);
        RingFight fight = new(values, null) { Only = only };
        fight.Log.Switch(true);
        fight.Begin(new(0, 0, -(far ?? values.Foe.Threatens)), default);
        return fight;
    }

    /// <summary>What the log has of the next blow of his. You look at him, and go as far as it says each step while it is under way.</summary>
    private static LoggedStrike Next(RingFight fight, Func<Seen, Vector3> goes)
    {
        long before = fight.Log.Last.LastOrDefault()?.Number ?? 0;
        Vector3 you = fight.You;
        for (int i = 0; i < 60 * 60; i++)
        {
            if (fight.Foes[0].UnderWay is { } now) you += goes(now);
            else if (fight.Last is { Came: Came.UnderWay } flies) you += goes(flies);
            fight.Step(Step, you, you + Vector3.UnitY * 1.6f, Vector3.Normalize((fight.Foes[0].Feet - you) with { Y = 0 }));
            if (fight.Log.Last.LastOrDefault() is { } one && one.Number > before) return one;
        }
        throw new InvalidOperationException("He never struck.");
    }

    /// <summary>You strike as soon as you can.</summary>
    private static void Strikes(RingFight fight, Vector3 you)
    {
        for (int i = 0; !fight.Strike(hard: false); i++)
        {
            Assert.True(i < 60 * 5, "You never could.");
            fight.Step(Step, you, you + Vector3.UnitY * 1.6f, Toward);
        }
    }

    private static LoggedStrike Until(RingFight fight, string by, Vector3 you, Vector3? looks = null)
    {
        long before = fight.Log.Last.LastOrDefault()?.Number ?? 0;
        for (int i = 0; i < 60 * 5; i++)
        {
            fight.Step(Step, you, you + Vector3.UnitY * 1.6f, looks ?? Toward);
            if (fight.Log.Last.LastOrDefault(one => one.By == by) is { } one && one.Number > before) return one;
        }
        throw new InvalidOperationException("Nobody struck.");
    }
}
