using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Asked = RustyWorlds.Playing.Asked;
using BlowCurve = RustyWorlds.Actors.BlowCurve;
using DoingIs = RustyWorlds.Actors.DoingIs;
using Lunge = RustyWorlds.Actors.Lunge;
using Smear = RustyWorlds.Actors.Smear;
using Striker = RustyWorlds.Actors.Striker;
using TurnValues = RustyWorlds.Actors.TurnValues;
using WeaponArm = RustyWorlds.Actors.WeaponArm;

namespace Crossroads.Tests.Ring;

/// <summary>How a blow counts in the ring, as docs/fighting.md has it. You are moved here by hand, and he stands where he has threatened you from.</summary>
public sealed partial class BlowTests
{
    private const float Step = 1f / 60;

    /// <summary>The value and the motion say the same: the tip goes that way at the hit point, as it is drawn.</summary>
    [Fact]
    public void The_way_a_blow_throws_is_the_way_its_weapon_is_drawn()
    {
        foreach ((Form form, Blow blow, float drawn) in Kind.All.Values.Where(kind => !kind.Shoots).SelectMany(kind => kind.Blows.Select(blow => (kind.Form, blow, new RingValues()[kind.Name, $"{Crossroads.Ring.Words.Of(blow).Name}.drawn"]))).Append((Form.Man, Blow.FromLeft, 1.4f)))
        {
            float length = form.LengthOf(blow, drawn);
            Vector3 way = Vector3.Normalize(Tip(1) - Tip(.98f));
            Assert.True(Vector3.Dot(way, Swing.WayOf(blow)) > .8f, $"{blow} of {drawn} m is drawn going {way}");
            Assert.Equal(drawn, Tip(1).Z, .001f);

            Vector3 Tip(float into)
            {
                WeaponArm arm = form.Struck(blow, into);
                return arm.Hand + arm.Blade * length;
            }
        }
    }

    [Fact]
    public void The_curve_begins_at_the_drawn_blade_and_ends_at_the_climax()
    {
        BlowCurve curve = new(1.4f, 2.2f) { GrowsFrom = .5f };
        Assert.Equal([0, 0, 1.4f, 1.8f, 2.2f], ((float[])[0, .49f, .5f, .75f, 1]).Select(into => curve.Reaches(into)), (one, other) => MathF.Abs(one - other) < .001f);
    }

    [Theory]
    [InlineData(RingValues.Sword)]
    [InlineData(RingValues.Axe)]
    [InlineData(RingValues.Rat)]
    [InlineData(RingValues.Giant)]
    public void Who_stands_still_is_always_hit(string who) => Fight(who, (fight, _) =>
    {
        for (int i = 0; i < 6; i++) Assert.Contains(Next(fight, (_, _) => Vector3.Zero).Came, (Came[])[Came.Smear, Came.Blade]);
        Assert.Equal((6, 0), (fight.Struck, fight.Missed));
    });

    /// <summary>A shot has no curve. Until it leaves, the view from above draws no reach for it, and then as far as the weapon is drawn.</summary>
    [Theory]
    [InlineData(RingValues.Archer, 1)]
    [InlineData(RingValues.Gunner, 1.35f)]
    public void A_shot_reaches_nowhere_until_it_leaves(string who, float drawn)
    {
        RingValues values = new();
        values.Choose(who);
        BlowCurve curve = values.Foe.Curves[Blow.Shot];
        Assert.Equal((0, 0, drawn), (curve.Reaches(.5f), curve.Reaches(.99f), curve.Reaches(1)));
    }

    /// <summary>What gets you out of which blow at Dagger's pace, if you go so long before the hit point, and that the smear still has you when you go late.</summary>
    [Theory]
    [InlineData(nameof(Blow.Above), "aside", .2f, false)]
    [InlineData(nameof(Blow.Above), "back", .2f, false)]
    [InlineData(nameof(Blow.Above), "aside", .07f, true)]
    [InlineData(nameof(Blow.Above), "back", .07f, true)]
    [InlineData(nameof(Blow.Above), "the other way", .2f, false)]
    [InlineData(nameof(Blow.Thrust), "aside", .2f, false)]
    [InlineData(nameof(Blow.Thrust), "the other way", .2f, false)]
    // Toward where the swing comes from is into it, at any time. With it is out of it, if you go far enough.
    [InlineData(nameof(Blow.FromRight), "aside", .3f, true)]
    [InlineData(nameof(Blow.FromRight), "aside", .2f, true)]
    [InlineData(nameof(Blow.FromRight), "aside", .07f, true)]
    [InlineData(nameof(Blow.FromRight), "the other way", .25f, false)]
    [InlineData(nameof(Blow.FromRight), "the other way", .12f, true)]
    [InlineData(nameof(Blow.FromRight), "back", .2f, false)]
    [InlineData(nameof(Blow.FromRight), "back", .07f, true)]
    public void A_step_in_time_gets_you_out(string blow, string way, float before, bool hit) => Fight(RingValues.Sword, (fight, values) =>
    {
        Seen seen = Next(fight, (now, away) => fight.Foes[0].BlowInto > now.Foe.HitsAt - before ? way switch { "aside" => Vector3.Cross(away, Vector3.UnitY), "the other way" => -Vector3.Cross(away, Vector3.UnitY), _ => away } * 3.5f : Vector3.Zero, Enum.Parse<Blow>(blow));
        Assert.True(hit == (seen.Came is Came.Smear or Came.Blade), seen.Says);
    });

    /// <summary>
    /// The blow that Patch said was wrong when he first played it: he had stepped into a swing from the side, and it missed him. He is walked
    /// here just as he went then, as seen from the enemy. The same way with the swing gets out of it.
    /// </summary>
    [Fact]
    public void Who_steps_into_a_swing_as_Patch_did_is_hit() => Fight(RingValues.Sword, (fight, values) =>
    {
        // To the enemy's right and ahead of him, in metres, from the start of the strike to the hit point.
        Vector2[] went = [new(.98f, 1.73f), new(1.09f, 1.63f), new(1.18f, 1.52f), new(1.24f, 1.40f)];
        foreach (int side in (int[])[1, -1])
        {
            Seen seen = Next(fight, (_, _) => Vector3.Zero, Blow.FromRight, at: _ =>
            {
                Fighter he = fight.Foes[0];
                if (he.Is != DoingIs.Strike) return null;
                float along = Math.Clamp(he.Into / values.Foe.Strike, 0, .999f) * 3;
                Vector2 there = Vector2.Lerp(went[(int)along], went[(int)along + 1], along % 1);
                return he.Feet + Striker.Turned(new(there.X * side, 0, there.Y), he.Yaw);
            });
            Assert.True(seen.Came == (side == 1 ? Came.Smear : Came.Missed), seen.Says);
            Assert.Contains(side == 1 ? "You stepped into the swing" : "You went with the swing", seen.Says);
        }
    });

    /// <summary>
    /// Whoever goes straight to the side, and not round him, also gets a little further away. Into the swing that is no way out either, whenever
    /// one begins, and with it one is out once one has gone far enough.
    /// </summary>
    [Fact]
    public void A_step_straight_to_the_side_into_a_swing_is_punished() => Fight(RingValues.Sword, (fight, values) =>
    {
        foreach (int side in (int[])[1, -1])
        foreach (float before in (float[])[.32f, .25f, .2f, .15f, .1f, .05f])
        {
            Vector3 beside = default;
            Seen seen = Next(fight, (now, _) =>
            {
                Fighter he = fight.Foes[0];
                // Across the way he strikes and a little outward, at Dagger's pace, as one goes who doesn't look quite at him.
                if (he.BlowInto < now.Foe.HitsAt - before) beside = Striker.Turned(Vector3.Normalize(new(side, 0, .2f)), he.Yaw);
                return he.BlowInto < now.Foe.HitsAt - before ? Vector3.Zero : beside * 3.5f;
            }, Blow.FromRight);
            bool hit = side == 1 || before < .2f;
            if (side == 1 || before is >= .25f or <= .1f) Assert.True((seen.Came is Came.Smear or Came.Blade) == hit, $"{side} {before}: {seen.Says}");
        }
    });

    /// <summary>One from the other side is the same, mirrored: what is into the one is with the other.</summary>
    [Fact]
    public void A_swing_counts_where_its_blade_is_from_either_side()
    {
        foreach (Blow blow in (Blow[])[Blow.FromRight, Blow.FromLeft])
        {
            int from = Swing.SideOf(blow);
            RingValues values = new();
            Lunge lunge = values.Foe.LungeOf(Blow.FromRight);
            lunge = lunge with { Path = Form.Man.PathOf(blow), Curve = lunge.Curve with { From = Swing.From(blow) } };
            float? ahead = First(0, 1.8f), into = First(1.2f, 1.5f), with = First(-.9f, 1.7f);
            Assert.True(into < ahead, $"{blow}: {into} {ahead}");
            Assert.Null(with);
            // Before the blade comes by, nobody is met on the far side of it.
            Assert.True(ahead > .7f, $"{blow}: {ahead}");
            Assert.Null(First(0, 2.4f));

            float? First(float toward, float far)
            {
                for (float into = 0; into <= 1; into += .002f)
                {
                    if (lunge.Curve.Reaches(into) <= 0) continue;
                    Smear smear = lunge.SmearAt(into);
                    if (smear.From(new(toward * from, far), out _) <= RingFight.Body.Radius) return into;
                }
                return null;
            }
        }
    }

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
                if (now.Committed is not null) Assert.Equal(yaw ??= fight.Foes[0].Yaw, fight.Foes[0].Yaw);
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

        static float Off(TurnValues turning)
        {
            float off = 0;
            Fight(RingValues.Sword, (fight, values) =>
            {
                values.Turn(turning);
                Next(fight, (now, away) =>
                {
                    if (now.Committed is null) off = MathF.Abs(MathF.IEEERemainder(Facing.Yaw(away) - fight.Foes[0].Yaw, MathF.Tau));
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
        Seen seen = Next(fight, (_, _) => Vector3.Zero, at: now => now.Committed is null ? null : new Vector3(-3.5f, 0, 1) + Vector3.Normalize(new Vector3(-3.5f, 0, 1) - fight.Foes[0].Feet) * .6f);
        Assert.NotEqual(Came.Smear, seen.Came);
        Assert.NotEqual(Came.Blade, seen.Came);
    });

    /// <summary>Your own blow goes by the line from your eyes, and what is drawn decides only which way he goes.</summary>
    [Fact]
    public void Your_blow_meets_whom_you_look_at_and_throws_him_the_way_it_swings() => Fight(RingValues.Sword, (fight, values) =>
    {
        Vector3 you = fight.Foes[0].Feet + new Vector3(0, 0, 1.8f), eyes = you + Vector3.UnitY * 1.2f, right = Vector3.UnitX;
        Slide(values, "waits", 5);
        Assert.Equal("under the crosshair", By(eyes));
        // His side is 30 cm from his middle. 33 beside it only the second line meets him, and 40 beside it nothing.
        Assert.Equal("just beside the crosshair", By(eyes + right * .33f));
        Assert.Null(By(eyes + right * .4f));
        Slide(values, "thick", 0, RingValues.You);
        Assert.Null(By(eyes + right * .33f));
        Assert.Null(By(eyes + Vector3.UnitZ));

        foreach (Blow blow in (Blow[])[Blow.FromRight, Blow.FromLeft])
        {
            Vector3 was = fight.Foes[0].Feet;
            Assert.True(fight.Strike(hard: false));
            Assert.False(fight.Strike(hard: false));
            for (int i = 0; i < 90; i++) fight.Step(Step, you, eyes, -Vector3.UnitZ);
            Assert.Equal(blow, fight.Yours.Blow);
            // Looking down -Z, your left is -X.
            Assert.Equal(blow == Blow.FromRight ? -1 : 1, fight.Foes[0].Thrown.X, .001f);
            Assert.True((fight.Foes[0].Feet.X - was.X) * fight.Foes[0].Thrown.X > .1f, $"{was} {fight.Foes[0].Feet}");
        }
        Assert.Equal(2, fight.YouStruck);

        string? By(Vector3 from) => fight.Reached(from, -Vector3.UnitZ).Select(one => one.By).FirstOrDefault();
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
            if (fight.Foes[0].BlowInto > .3 && fight.YouStruck == 0) fight.Strike(hard);
            return Vector3.Zero;
        }, looksAtHim: true);
        Assert.Equal(1, fight.YouStruck);
        Assert.Equal(ends, seen.Came == Came.BrokenOff);
    });

    /// <summary>
    /// What is seen is true. While you strike at him without a pause, nothing of his meets you but in the strike of the blow he is in, and
    /// after a blow he begins no other before he has been free for as long as he waits.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void He_hits_only_out_of_the_blow_that_he_is_in(bool hard, bool flinchStops) => Fight(RingValues.Sword, (fight, values) =>
    {
        Slide(values, "flinchStops", flinchStops ? 1 : 0);
        Slide(values, "waits", .5f);
        Slide(values, "waitsLonger", 0);
        Slide(values, "threatens", 1.8f);
        Fighter he = fight.Foes[0];
        List<DoingIs> did = [];
        DoingIs was = he.Is;
        float free = 0;
        int hits = 0, begun = 0;
        for (float passed = 0; passed < 40; passed += Step)
        {
            fight.Strike(hard);
            Vector3 eyes = at + Vector3.UnitY * 1.65f;
            fight.Step(Step, at, eyes, Vector3.Normalize(he.Feet + Vector3.UnitY * 1.2f - eyes));
            did.Add(he.Is);
            bool hit = fight.Happened.Any(one => one.What == "hit"), begins = he.Is == DoingIs.Warning && was != DoingIs.Warning;
            // The step in which he hits may also be the one in which his strike ends, or yours breaks it off just after.
            if (hit) Assert.Contains(DoingIs.Strike, (DoingIs[])[was, he.Is]);
            if (hit) hits++;
            if (begins) Assert.Equal(DoingIs.Free, was);
            if (begins && begun++ > 0) Assert.True(free > .5f - 2 * Step, $"He began after {free} s.");
            Assert.Equal(he.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike, he.UnderWay is not null);
            // A flinch in between only puts it off.
            free = he.UnderWay is not null ? 0 : he.Is == DoingIs.Free ? free + Step : free;
            was = he.Is;
        }
        Assert.Equal(hard, did.Contains(DoingIs.Stagger));
        Assert.Equal(!hard, did.Contains(DoingIs.Flinch));
        Assert.True(begun > 3);
        // One who goes on with his blow gets to hit you.
        if (!hard && !flinchStops) Assert.True(hits > 1);
    });

    /// <summary>However fast he was turning between two blows, in the warning he turns no faster than its own value has it.</summary>
    [Fact]
    public void A_warning_without_turning_holds_him_still_from_its_beginning() => Fight(RingValues.Sword, (fight, values) =>
    {
        Slide(values, "turnsSmoothly", .25f);
        Slide(values, "turnsInWarning", 0);
        Slide(values, "waits", .5f);
        Slide(values, "waitsLonger", 0);
        Fighter he = fight.Foes[0];
        Vector3 middle = he.Feet;
        float angle = 0, turned = 0, before = he.Yaw;
        for (float passed = 0; passed < 20 && he.UnderWay is null; passed += Step)
        {
            // Round and round him.
            angle += 1.2f * Step;
            at = he.Feet + new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * values.Foe.Threatens;
            (turned, before) = (MathF.Abs(MathF.IEEERemainder(he.Yaw - before, MathF.Tau)), he.Yaw);
            fight.Step(Step, at, at + Vector3.UnitY * 1.65f, Vector3.Normalize(he.Feet - at));
        }
        Assert.NotNull(he.UnderWay);
        Assert.True(turned > .005f, $"He wasn't turning before it: {turned}");
        float yaw = he.Yaw;
        while (he.UnderWay is { Committed: null })
        {
            fight.Step(Step, at, at + Vector3.UnitY * 1.65f, Vector3.Normalize(he.Feet - at));
            Assert.Equal(yaw, he.Yaw, .0001f);
        }
    });

    /// <summary>What was wrong is the blow that you saw, with the values it had, and of the ten only if it is one of them.</summary>
    [Fact]
    public void What_was_wrong_is_the_blow_itself_with_its_own_values() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        Slide(scene.Values, "waits", .3f);
        Slide(scene.Values, "waitsLonger", 0);
        scene.Doing = new("stand");
        Until(() => scene.Doing.Over);
        Assert.Contains("0 of them", scene.Doing.Says);
        Wrong();
        Assert.Contains("1 of them", scene.Doing.Says);
        string written = scene.Doing.Written.ToJsonString();
        Assert.Equal(written, new System.Text.Json.Nodes.JsonArray([.. scene.Store.Done.TakeLast(10).Select(one => one!.DeepClone())]).ToJsonString());

        // Ten more, and then an eleventh, of which they know nothing. A slider that moves while it is under way isn't what it was struck with.
        scene.Doing = new("stand");
        Until(() => scene.Doing.Over);
        written = scene.Doing.Written.ToJsonString();
        int tenth = scene.Fight.Last!.Number;
        Until(() => scene.Fight.Foes[0].UnderWay?.Number > tenth);
        float had = scene.Values.Foe.Turning.InWarning;
        Slide(scene.Values, "turnsInWarning", had / 2);
        Until(() => scene.Fight.Last!.Number > tenth);
        Wrong();
        Assert.Equal(written, scene.Doing.Written.ToJsonString());
        Assert.Equal(written, new JsonArray([.. scene.Store.Done.TakeLast(10).Select(one => one!.DeepClone())]).ToJsonString());
        System.Text.Json.Nodes.JsonObject last = (System.Text.Json.Nodes.JsonObject)scene.Store.WrongOnes[^1]!;
        RingValues then = new();
        then.Take((System.Text.Json.Nodes.JsonObject)last["values"]!.DeepClone());
        Assert.Equal(had, then.Foe.Turning.InWarning, .001f);
        Assert.Equal(tenth + 1, (int)last["blow"]!["number"]!);

        void Until(Func<bool> so)
        {
            for (int i = 0; i < 60 * 120 && !so(); i++) scene.Step(1f / 60, scene.PlayerFeet);
            Assert.True(so());
        }

        void Wrong() => Assert.Null(stage.Ask(Asked.Read("wrong")!.Value));
    });

    /// <summary>The crosshair strikes from your eyes where they are, also when you crouch.</summary>
    [Fact]
    public void Your_blow_starts_at_your_eyes_when_you_crouch() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        foreach (bool crouched in (bool[])[false, true])
        {
            PlayerTuning mine = RingValues.Cameras[scene.Values.Camera];
            scene.Reshape(new(mine.Radius, crouched ? mine.CrouchedHeight : mine.Height));
            Vector3 feet = scene.Fight.Foes[0].Feet + new Vector3(0, 0, 1.2f), face = scene.Fight.Foes[0].Feet + Vector3.UnitY * 1.65f;
            Vector3 eyes = feet + Vector3.UnitY * ((crouched ? mine.CrouchedHeight : mine.Height) - mine.EyeBelowTop);
            scene.Look(Vector3.Normalize(face - eyes));
            scene.Step(1f / 600, feet);
            Assert.Contains("\"reach\":true", scene.Panel);
        }
    });

    /// <summary>What is drawn takes a moment to follow, and changes nothing by it.</summary>
    [Fact]
    public void How_fast_the_picture_follows_decides_nothing()
    {
        string[] both = new string[2];
        for (int i = 0; i < 2; i++)
        {
            float blends = i * .3f;
            bool behind = false;
            Fight(RingValues.Axe, (fight, values) =>
            {
                Slide(values, "blends", blends, RingValues.Ring);
                Slide(values, "flinchStops", 1);
                Slide(values, "threatens", 1.8f);
                for (float passed = 0; passed < 20; passed += Step)
                {
                    fight.Strike(hard: false);
                    Vector3 eyes = at + Vector3.UnitY * 1.65f;
                    fight.Step(Step, at, eyes, Vector3.Normalize(fight.Foes[0].Feet + Vector3.UnitY * 1.2f - eyes));
                    behind |= Vector3.Distance(fight.Foes[0].ArmDrawn().Hand, fight.Foes[0].ArmNow().Hand) > .1f;
                }
                both[i] = fight.Everything;
            });
            Assert.Equal(i == 1, behind);
        }
        Assert.Equal(both[0], both[1]);
    }

    /// <summary>
    /// With the first guesses, somebody who needs a quarter of a second to react gets out of every blow of everyone, and whoever stands still,
    /// or at Dagger's pace steps aside too late, is hit. This is what catches it when somebody changes a time.
    /// </summary>
    [Fact]
    public void A_made_up_player_can_escape_every_blow_and_only_in_time()
    {
        foreach (string who in RingValues.Enemies)
        foreach (string camera in (string[])["dagger", "wandering"])
        foreach ((string name, TurnValues turning) in RingValues.Turnings)
        {
            RingValues values = new();
            values.Choose(who);
            values.Look(camera);
            values.Turn(turning);
            List<MadeUp.Result> all = MadeUp.All(values, times: 5);
            string says = $"{who} {camera} {name}\n{MadeUp.Say(all)}";
            Assert.All(all.Where(one => one.Does == "stand"), one => Assert.True(one.Hit == 1, says));
            Assert.All(all.GroupBy(one => one.Blow), blow => Assert.True(blow.Any(one => one.Does is "right" or "left" or "back" && one.Hit == 0), says));
            // Into a swing from the side is no way out of it, and with it or back is. At Wandering's pace one can run right through and past its reach.
            if (camera == "dagger") Assert.All(all.Where(one => one is { Blow: Blow.FromRight, Does: "right" }), one => Assert.True(one.Hit == 1, says));
            Assert.All(all.Where(one => one is { Blow: Blow.FromRight, Does: "left" or "back" }), one => Assert.True(one.Hit == 0, says));
            // Out of one from above, a step to either side is enough.
            Assert.All(all.Where(one => one is { Blow: Blow.Above, Does: "right" or "left" }), one => Assert.True(one.Hit == 0, says));
            // A guard asked for as he commits himself stops every blow, and one that begins to rise too late none.
            Assert.All(all.Where(one => one.Does is "guard" or "guard late"), one => Assert.True(one.Hit == (one.Does == "guard" ? 0 : 1), says));
            // At Wandering's pace, twice as fast, the last tenth of a second is enough for some.
            if (camera == "dagger") Assert.All(all.Where(one => one.Does is "right late" or "left late"), one => Assert.True(one.Hit == 1, says));
        }
    }

    /// <summary>What the page says of the other ways: aimed at you, only distance helps, and nothing else does.</summary>
    [Fact]
    public void In_the_way_of_Dark_Messiah_a_step_aside_does_not_help()
    {
        RingValues values = new();
        values.Count("dark-messiah");
        List<MadeUp.Result> all = MadeUp.All(values, times: 3);
        Assert.All(all.Where(one => one.Does is "right" or "left"), one => Assert.True(one.Hit == 1, MadeUp.Say(all)));
        Assert.All(all.Where(one => one.Does == "back"), one => Assert.True(one.Hit == 0, MadeUp.Say(all)));
    }

    /// <summary>Two of them never hit you at nearly the same time, and the one behind you warns longer and is told apart.</summary>
    [Theory]
    [InlineData(RingValues.InFront)]
    [InlineData(RingValues.Behind)]
    public void Two_of_them_leave_you_time_between(string second) => Fight(RingValues.Sword, (fight, values) =>
    {
        Slide(values, "waits", 0);
        values.Joined(second);
        List<(float At, int Who)> hits = [];
        float passed = 0;
        for (; passed < 60; passed += Step)
        {
            fight.Step(Step, at, at + Vector3.UnitY * 1.65f, -Vector3.UnitZ);
            foreach (Told told in fight.Happened)
            {
                if (told.What is "hit" or "missed") hits.Add((passed, told.Foe));
                if (told.What != "draws back behind") continue;
                Assert.Equal((2, .75f), (told.Foe, fight.Foes[1].Values.Warning));
            }
        }
        Assert.Contains(hits, hit => hit.Who == 1);
        Assert.Contains(hits, hit => hit.Who == 2);
        for (int i = 1; i < hits.Count; i++) Assert.InRange(hits[i].At - hits[i - 1].At, values.Pressure.Apart - 2 * Step, 60);
    });

    /// <summary>What is saved under a name, and what a game takes over, is every value, and it comes back as it was.</summary>
    [Fact]
    public void Values_come_back_as_they_were_written()
    {
        RingValues values = new(), again = new();
        foreach (Dial dial in RingValues.All) values.Set(dial, dial.First == dial.Most ? dial.Least : dial.Most);
        values.Choose(RingValues.Axe);
        values.Look("wandering");
        values.Joined(RingValues.Behind);
        values.Count("only-reaches");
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
        if (scene.Values.Foe.Kind.Guards) foreach (string name in (string[])["guard.often", "guard.against"]) Slide(scene.Values, name, 0);
        // Without a wait between blows that differs, and with the arm steady, a test knows what comes.
        RingFight fight = new(scene.Values, scene.Ground.Barriers);
        at = start ?? new(0, 0, 0);
        between = scene.Ground.Barriers;
        fight.Begin(at - new Vector3(0, 0, start is null ? scene.Values.Foe.Threatens : 1.8f), at);
        play(fight, scene.Values);
    });

    [ThreadStatic] private static Vector3 at;
    [ThreadStatic] private static Barriers? between;

    /// <summary>Lets time pass until his next blow is over, the next of its kind if one is asked for, and says what came of it.</summary>
    /// <param name="goes">How fast you go, given his blow and the way from him to you.</param>
    private static Seen Next(RingFight fight, Func<Seen, Vector3, Vector3> goes, Blow? kind = null, float step = Step, Func<Seen, Vector3?>? at = null, bool looksAtHim = false)
    {
        int before = fight.Last?.Number ?? 0;
        for (float passed = 0; passed < 60; passed += step)
        {
            Vector3 to = (BlowTests.at - fight.Foes[0].Feet) with { Y = 0 }, him = -Vector3.Normalize(to);
            if (fight.Foes[0].UnderWay is { } now && now.Number > before && (kind is null || now.Blow == kind))
            {
                BlowTests.at += goes(now, -him) * step;
                if (at?.Invoke(now) is Vector3 there) BlowTests.at = there;
            }
            Vector3 eyes = BlowTests.at + Vector3.UnitY * 1.65f;
            fight.Step(step, BlowTests.at, eyes, looksAtHim ? Vector3.Normalize(fight.Foes[0].Feet + Vector3.UnitY * 1.2f - eyes) : him);
            if (fight.Last is { } last && last.Number > before && last.Came != Came.UnderWay && fight.Foes[0].UnderWay is null && (kind is null || last.Blow == kind)) return last;
        }
        throw new InvalidOperationException("He never struck.");
    }
}
