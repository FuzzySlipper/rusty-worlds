using System.Numerics;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Ring;

/// <summary>How a blow counts in the ring, as docs/fighting.md has it. You are moved here by hand, and he stands where he has threatened you from.</summary>
public sealed class BlowTests
{
    private const float Step = 1f / 60;

    /// <summary>The value and the motion say the same: the tip goes that way at the hit point, as it is drawn.</summary>
    [Fact]
    public void The_way_a_blow_throws_is_the_way_its_weapon_is_drawn()
    {
        foreach (Blow blow in Enum.GetValues<Blow>())
        {
            float length = Swing.LengthOf(blow, 1.4f);
            Vector3 way = Vector3.Normalize(Tip(1) - Tip(.98f));
            Assert.True(Vector3.Dot(way, Swing.WayOf(blow)) > .8f, $"{blow} is drawn going {way}");
            Assert.Equal(1.4f, Tip(1).Z, .001f);

            Vector3 Tip(float into)
            {
                Swing.Arm arm = Swing.Struck(blow, into);
                return arm.Hand + arm.Blade * length;
            }
        }
    }

    [Fact]
    public void The_curve_begins_at_the_drawn_blade_and_ends_at_the_climax()
    {
        Curve curve = new(1.4f, 2.2f, .35f);
        Assert.Equal([0, 0, 1.4f, 1.8f, 2.2f], ((float[])[0, .49f, .5f, .75f, 1]).Select(into => Swing.Reaches(curve, .5f, into)), (one, other) => MathF.Abs(one - other) < .001f);
    }

    [Theory]
    [InlineData(RingValues.Sword)]
    [InlineData(RingValues.Axe)]
    public void Who_stands_still_is_always_hit(string who) => Fight(who, (fight, _) =>
    {
        for (int i = 0; i < 6; i++) Assert.Contains(Next(fight, (_, _) => Vector3.Zero).Came, (Came[])[Came.Smear, Came.Blade]);
        Assert.Equal((6, 0), (fight.Struck, fight.Missed));
    });

    /// <summary>What gets you out of which blow at Dagger's pace, if you go so long before the hit point, and that the smear still has you when you go late.</summary>
    [Theory]
    [InlineData(nameof(Blow.Above), "aside", .2f, false)]
    [InlineData(nameof(Blow.Above), "back", .2f, false)]
    [InlineData(nameof(Blow.Above), "aside", .07f, true)]
    [InlineData(nameof(Blow.Above), "back", .07f, true)]
    [InlineData(nameof(Blow.Thrust), "aside", .2f, false)]
    [InlineData(nameof(Blow.FromRight), "back", .2f, false)]
    [InlineData(nameof(Blow.FromRight), "aside", .2f, true)]
    public void A_step_in_time_gets_you_out(string blow, string way, float before, bool hit) => Fight(RingValues.Sword, (fight, values) =>
    {
        Seen seen = Next(fight, (now, away) => fight.BlowInto > now.Foe.HitsAt - before ? way == "aside" ? Vector3.Cross(away, Vector3.UnitY) * 3.5f : away * 3.5f : Vector3.Zero, Enum.Parse<Blow>(blow));
        Assert.True(hit == (seen.Came is Came.Smear or Came.Blade), seen.Says);
    });

    /// <summary>A rule and no value: whatever the sliders say, nothing of him turns after he has committed himself, and there is time left.</summary>
    [Theory]
    [InlineData(0, 60, 0)]
    [InlineData(.6f, 60, .25f)]
    [InlineData(1, 300, .05f)]
    [InlineData(1.3f, 720, 0)]
    [InlineData(1.3f, 720, .6f)]
    public void Nothing_follows_you_once_he_has_committed_himself(float until, float fast, float smooth) => Fight(RingValues.Sword, (fight, values) =>
    {
        values.Turn(new(fast, until, 540, smooth));
        Slide(values, "hold", 0);
        for (int i = 0; i < 4; i++)
        {
            float? yaw = null;
            Seen seen = Next(fight, (now, away) =>
            {
                if (now.Committed is not null) Assert.Equal(yaw ??= fight.Yaw, fight.Yaw);
                return Vector3.Cross(away, Vector3.UnitY) * 3.5f;
            });
            Assert.InRange(seen.Foe.HitsAt - seen.Committed!.Value, RingValues.LeastTime - .001, 5);
        }
    });

    /// <summary>What the two sets are for: walking round him at Dagger's pace gets you out of the calm one's blows, and not out of the sharp one's warning.</summary>
    [Fact]
    public void The_sharp_one_keeps_up_with_you_until_he_commits_himself_and_the_calm_one_does_not()
    {
        Assert.True(Off(Turning.Calm) > .3f && Off(Turning.Sharp) < .1f, $"{Off(Turning.Calm)} {Off(Turning.Sharp)}");

        static float Off(Turning turning)
        {
            float off = 0;
            Fight(RingValues.Sword, (fight, values) =>
            {
                values.Turn(turning);
                Next(fight, (now, away) =>
                {
                    if (now.Committed is null) off = MathF.Abs(MathF.IEEERemainder(Facing.Yaw(away) - fight.Yaw, MathF.Tau));
                    return Vector3.Cross(away, Vector3.UnitY) * 3.5f;
                });
            });
            return off;
        }
    }

    /// <summary>The step in which the hit point falls asks at exactly that moment, so a slow machine decides the same.</summary>
    [Fact]
    public void How_long_a_step_is_does_not_matter()
    {
        string[] all = [.. ((float[])[1f / 120, 1f / 60, 1f / 30]).Select(step =>
        {
            string says = "";
            Fight(RingValues.Sword, (fight, _) => says = string.Join(' ', Enumerable.Range(0, 4).Select(_ => { Seen seen = Next(fight, (_, _) => Vector3.Zero, step: step); return $"{seen.Came} {seen.Ended:0.000}"; })));
            return says;
        })];
        Assert.Single(all.Distinct());
    }

    [Fact]
    public void A_post_between_you_stops_it() => Fight(RingValues.Sword, (fight, _) =>
    {
        // He has begun, and then you are behind the post.
        Seen seen = Next(fight, (_, _) => Vector3.Zero, at: now => now.Committed is null ? null : new Vector3(-3.5f, 0, 1) + Vector3.Normalize(new Vector3(-3.5f, 0, 1) - fight.Feet) * .6f);
        Assert.NotEqual(Came.Smear, seen.Came);
        Assert.NotEqual(Came.Blade, seen.Came);
    });

    /// <summary>Your own blow goes by the line from your eyes, and what is drawn decides only which way he goes.</summary>
    [Fact]
    public void Your_blow_meets_whom_you_look_at_and_throws_him_the_way_it_swings() => Fight(RingValues.Sword, (fight, values) =>
    {
        Vector3 you = fight.Feet + new Vector3(0, 0, 1.8f), eyes = you + Vector3.UnitY * 1.2f, right = Vector3.UnitX;
        Slide(values, "waits", 5);
        Assert.Equal("under the crosshair", fight.Reached(eyes, -Vector3.UnitZ));
        // His side is 30 cm from his middle. 33 beside it only the second line meets him, and 40 beside it nothing.
        Assert.Equal("just beside the crosshair", fight.Reached(eyes + right * .33f, -Vector3.UnitZ));
        Assert.Null(fight.Reached(eyes + right * .4f, -Vector3.UnitZ));
        Slide(values, "thick", 0, RingValues.You);
        Assert.Null(fight.Reached(eyes + right * .33f, -Vector3.UnitZ));
        Assert.Null(fight.Reached(eyes + Vector3.UnitZ, -Vector3.UnitZ));

        foreach (Blow blow in (Blow[])[Blow.FromRight, Blow.FromLeft])
        {
            Vector3 was = fight.Feet;
            Assert.True(fight.Strike(hard: false));
            Assert.False(fight.Strike(hard: false));
            for (int i = 0; i < 90; i++) fight.Step(Step, you, eyes, -Vector3.UnitZ);
            Assert.Equal(blow, fight.YourBlow);
            // Looking down -Z, your left is -X.
            Assert.Equal(blow == Blow.FromRight ? -1 : 1, fight.Thrown.X, .001f);
            Assert.True((fight.Feet.X - was.X) * fight.Thrown.X > .1f, $"{was} {fight.Feet}");
        }
        Assert.Equal(2, fight.YouStruck);
    }, start: new(0, 0, -.7f));

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    public void A_flinch_ends_his_blow_if_the_values_say_so_and_a_stagger_always(bool hard, bool flinchStops, bool ends) => Fight(RingValues.Axe, (fight, values) =>
    {
        Slide(values, "flinchStops", flinchStops ? 1 : 0);
        Slide(values, "warning", 2);
        // He is in reach all the while, for he threatens from nearer.
        Slide(values, "threatens", 1.8f);
        Seen seen = Next(fight, (now, _) =>
        {
            if (fight.BlowInto > .3 && fight.YouStruck == 0) fight.Strike(hard);
            return Vector3.Zero;
        }, looksAtHim: true);
        Assert.Equal(1, fight.YouStruck);
        Assert.Equal(ends, seen.Came == Came.BrokenOff);
    });

    /// <summary>What is saved under a name, and what a game takes over, is every value, and it comes back as it was.</summary>
    [Fact]
    public void Values_come_back_as_they_were_written()
    {
        RingValues values = new(), again = new();
        foreach (Dial dial in RingValues.All) values.Set(dial, dial.First == dial.Most ? dial.Least : dial.Most);
        values.Choose(RingValues.Axe);
        values.Look("wandering");
        string written = values.Write().ToJsonString();
        Assert.NotEqual(written, again.Write().ToJsonString());
        again.Take((System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(written)!);
        Assert.Equal(written, again.Write().ToJsonString());
    }

    private static void Slide(RingValues values, string name, float to, string? owner = null) => values.Set(RingValues.All.First(dial => dial.Owner == (owner ?? values.Who) && dial.Name == name), to);

    private static void Fight(string who, Action<RingFight, RingValues> play, Vector3? start = null) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        scene.Values.Choose(who);
        // Without a wait between blows that differs, and with the arm steady, a test knows what comes.
        RingFight fight = new(scene.Values, scene.Ground.Barriers);
        at = start ?? new(0, 0, 0);
        fight.Begin(at - new Vector3(0, 0, start is null ? 2.4f : 1.8f), at);
        play(fight, scene.Values);
    });

    [ThreadStatic] private static Vector3 at;

    /// <summary>Lets time pass until his next blow is over, the next of its kind if one is asked for, and says what came of it.</summary>
    /// <param name="goes">How fast you go, given his blow and the way from him to you.</param>
    private static Seen Next(RingFight fight, Func<Seen, Vector3, Vector3> goes, Blow? kind = null, float step = Step, Func<Seen, Vector3?>? at = null, bool looksAtHim = false)
    {
        int before = fight.Last?.Number ?? 0;
        for (float passed = 0; passed < 60; passed += step)
        {
            Vector3 to = (BlowTests.at - fight.Feet) with { Y = 0 }, him = -Vector3.Normalize(to);
            if (fight.UnderWay is { } now && now.Number > before && (kind is null || now.Blow == kind))
            {
                BlowTests.at += goes(now, -him) * step;
                if (at?.Invoke(now) is Vector3 there) BlowTests.at = there;
            }
            Vector3 eyes = BlowTests.at + Vector3.UnitY * 1.65f;
            fight.Step(step, BlowTests.at, eyes, looksAtHim ? Vector3.Normalize(fight.Feet + Vector3.UnitY * 1.2f - eyes) : him);
            if (fight.Last is { } last && last.Number > before && last.Came != Came.UnderWay && fight.UnderWay is null && (kind is null || last.Blow == kind)) return last;
        }
        throw new InvalidOperationException("He never struck.");
    }
}
