using System.Numerics;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Asked = RustyWorlds.Playing.Asked;
using DoingIs = RustyWorlds.Actors.DoingIs;
using GuardIs = RustyWorlds.Actors.GuardIs;
using GuardValues = RustyWorlds.Actors.GuardValues;

namespace Crossroads.Tests.Ring;

/// <summary>Your guard and his, as docs/fighting.md has them. You are moved by hand, and nothing is drawn.</summary>
public sealed class GuardTests
{
    private const float Step = 1f / 60;

    public static TheoryData<string> Enemies => new(RingValues.Enemies);

    /// <summary>A guard that is up at the hit point stops every blow from the front, a hundred of a hundred, however long ago it was raised and however long a step is.</summary>
    [Theory]
    [MemberData(nameof(Enemies))]
    public void A_guard_that_is_up_stops_every_blow_from_the_front(string who)
    {
        foreach (Blow blow in Kind.All[who].Blows)
            for (int i = 0; i < 100; i++)
            {
                RingFight fight = Begins(who, blow, seed: (uint)(i * 7919 + 1));
                Slide(fight, "guard.holds", 0);
                // It counts a tenth of a second after it was asked for, and that is heard at the next step.
                float before = .135f + i * .012f;
                Seen seen = Next(fight, now => Wants(fight, now, before), step: i % 3 == 0 ? 1f / 37 : Step);
                Assert.True(seen.Came is Came.Stopped or Came.Broke, $"{blow} {before}: {seen.Says}");
                Assert.Equal(0, fight.Struck);
            }
    }

    /// <summary>A hair too late is too late, and the sentence says by how much. The smear meets you before the hit point, and a guard has until the hit point all the same.</summary>
    [Theory]
    [MemberData(nameof(Enemies))]
    public void A_guard_that_comes_a_hair_too_late_stops_nothing(string who)
    {
        foreach (Blow blow in Kind.All[who].Blows)
            foreach (bool late in (bool[])[false, true])
            {
                RingFight fight = Begins(who, blow);
                GuardValues guard = fight.Values.Guard;
                Seen seen = Next(fight, now => Wants(fight, now, guard.Rises * guard.CountsFrom + (late ? -.002f : .002f)), step: 1f / 2000);
                Assert.True(late == seen.Came is Came.Blade or Came.Smear, $"{blow} {late}: {seen.Says}");
                if (!late) continue;
                // The hit may be told a hair before you press, and what you do then still belongs to it.
                for (int i = 0; i < 300; i++)
                {
                    Wants(fight, seen, guard.Rises * guard.CountsFrom - .002f);
                    Goes(fight, 1f / 2000);
                }
                Assert.Contains("Your guard was 0.01 s late: you asked for it only 0.10 s before the hit point.", seen.Says);
            }
    }

    /// <summary>
    /// A smear can be far ahead of the hit point, and touch you a fifth of a second before it. A guard that you ask for only then, or that turns to
    /// him only then, is as good as an early one, if it is up by the hit point. Once none could be up any more, the hit is told at once.
    /// </summary>
    [Fact]
    public void Until_the_hit_point_a_guard_can_still_come()
    {
        foreach ((float before, bool turns, bool stops) in ((float, bool, bool)[])[(.15f, false, true), (.106f, false, true), (.102f, false, false), (.02f, false, false), (.4f, true, true)])
        {
            RingFight fight = Begins(RingValues.Sword, Blow.Thrust);
            foreach ((string name, float to) in ((string, float)[])[("strike", .5f), ("thrust.climax", 4), ("comesTo", 2.4f), ("threatens", 2.4f)]) Slide(fight, name, to, RingValues.Sword);
            fight.Begin(new(0, 0, -2.4f), default);
            Fighter he = fight.Foes[0];
            double told = 0;
            Seen seen = Next(fight, now =>
            {
                told = he.BlowInto;
                Wants(fight, now, before);
            }, step: 1f / 2000, looks: him => turns && he.HitsIn is not < .03f ? Turned(him, 90) : him);
            Assert.True(stops == (seen.Came == Came.Stopped), $"{before} {turns}: {seen.Says}");
            if (stops) continue;
            // It met you long before, and is told as soon as nothing could stop it any more.
            Assert.True(seen.Ended < seen.Over - .15, $"{seen.Ended} {seen.Over}");
            if (before < .1f) Assert.Equal(seen.Over - fight.Values.Guard.Rises * fight.Values.Guard.CountsFrom, told, .002);
        }
    }

    /// <summary>Your sliders work at once, also in the middle of his blow. What V shows and X writes down are the ones that decided it.</summary>
    [Fact]
    public void What_is_written_down_are_the_rules_that_decided()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above);
        Slide(fight, "strike", .2f, RingValues.Sword);
        fight.Yours.Asks(true);
        Seen seen = Next(fight, now =>
        {
            if (fight.Foes[0].BlowInto > .2) Slide(fight, "guard.covers", 30);
            // One of his own counts only from his next blow on.
            Slide(fight, "warning", 1, RingValues.Sword);
        }, looks: him => Turned(him, 45));
        Assert.Contains("and it covers 30.", seen.Says);
        Assert.Equal(30, (double)RingPanel.Of(seen)!["guard"]!["covers"]!);
        Assert.Equal(30, (double)seen.Values[RingValues.You]!["guard.covers"]!);
        Assert.NotEqual(1, (double)seen.Values[RingValues.Sword]!["warning"]!);
        // And moving one afterwards changes nothing about it.
        Slide(fight, "guard.covers", 90);
        Assert.Equal(30, (double)seen.Values[RingValues.You]!["guard.covers"]!);

        fight = Begins(RingValues.Sword, Blow.Above);
        fight.Yours.Asks(true);
        seen = Next(fight, now =>
        {
            if (fight.Foes[0].BlowInto <= .2) return;
            Slide(fight, "dagger.dice", 1);
            Slide(fight, "dagger.chance", 0);
        });
        Assert.Equal(Guarded.Dice, seen.Guard);
        Assert.True((bool)RingPanel.Of(seen)!["guard"]!["dice"]!);
        Assert.True((bool)seen.Values[RingValues.You]!["dagger.dice"]!);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(55, true)]
    [InlineData(-55, true)]
    [InlineData(65, false)]
    [InlineData(-90, false)]
    [InlineData(180, false)]
    public void It_goes_by_where_he_stands(float off, bool stops)
    {
        RingFight fight = Begins(RingValues.Sword, Blow.FromRight);
        fight.Yours.Asks(true);
        // He stands so many degrees to the right of where you look.
        Seen seen = Next(fight, _ => { }, looks: him => Turned(him, -off));
        Assert.True(stops == (seen.Came == Came.Stopped), seen.Says);
        if (!stops && off != 180) Assert.Contains($"he stood {MathF.Abs(off):0} degrees to your {(off < 0 ? "left" : "right")}, and it covers 60", seen.Says);
    }

    /// <summary>Held without an end it falls when you are out of breath, and comes back only after a clear pause, and then for a good while. In Dagger it flickers.</summary>
    [Fact]
    public void Out_of_breath_it_does_not_flicker()
    {
        (List<float> up, List<float> down) = Periods(dagger: false);
        Assert.True(up.Count >= 3);
        Assert.All(up, one => Assert.True(one > 2, $"{one}"));
        Assert.All(down, one => Assert.True(one > 1, $"{one}"));
        (up, _) = Periods(dagger: true);
        Assert.True(up.Skip(1).Count(one => one < .1f) > 10, string.Join(' ', up));

        static (List<float> Up, List<float> Down) Periods(bool dagger)
        {
            RingFight fight = Begins(RingValues.Sword, null);
            Slide(fight, "threatens", 5, RingValues.Sword);
            Slide(fight, "waits", 5, RingValues.Sword);
            fight.Values.Guards(dagger ? RingValues.AsDagger : RingValues.AsThePage);
            fight.Yours.Asks(true);
            List<float> up = [], down = [];
            float since = 0;
            bool was = false;
            for (float passed = 0; passed < 60; passed += Step)
            {
                fight.Step(Step, default, Eyes(default), Vector3.UnitX);
                since += Step;
                if (fight.Yours.Counts == was) continue;
                // The first moment, before it has risen, is no pause.
                if (was) up.Add(since);
                else if (up.Count > 0) down.Add(since);
                (was, since) = (!was, 0);
            }
            return (up, down);
        }
    }

    /// <summary>
    /// What you see and what holds agree at every moment, whatever you ask for: your guard stops a blow as long as your arms are at least so
    /// far up as the value has it. In the way of Dagger they don't.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Picture_and_rule_agree(bool dagger)
    {
        RingFight fight = Begins(RingValues.Sword, null);
        if (dagger) Slide(fight, "dagger.gap", 1);
        Random dice = new(7);
        int apart = 0, counted = 0;
        for (int i = 0; i < 20000; i++)
        {
            if (dice.Next(12) == 0) fight.Yours.Asks(true);
            if (dice.Next(12) == 0) fight.Yours.Asks(false);
            if (dice.Next(60) == 0) fight.Strike(dice.Next(2) == 0);
            fight.Step(1f / 240, default, Eyes(default), -Vector3.UnitZ);
            if (fight.Yours.Counts) counted++;
            // Nothing counts by the hair of a step before or after the arms are there.
            if (fight.Yours.Counts != fight.Yours.Height >= fight.Values.Guard.CountsFrom - .001f) apart++;
        }
        Assert.True(counted > 1000);
        if (dagger) Assert.True(apart > 500);
        else Assert.Equal(0, apart);
    }

    [Fact]
    public void A_tap_shows_a_whole_short_one()
    {
        RingFight fight = Begins(RingValues.Sword, null);
        fight.Yours.Asks(true);
        fight.Yours.Asks(false);
        float up = 0, most = 0;
        for (int i = 0; i < 120; i++)
        {
            Goes(fight, Step);
            if (fight.Yours.GuardIs is GuardIs.Rising or GuardIs.Up) up += Step;
            most = MathF.Max(most, fight.Yours.Height);
        }
        Assert.Equal(1, most);
        Assert.Equal(fight.Values.Guard.Least, up, Step + .001f);
        Assert.Equal(DoingIs.Free, fight.Yours.Is);
    }

    /// <summary>Asked for in your own swing: before you commit yourself it breaks the swing off, and after that it comes up as the blow has fallen. Each can be turned off.</summary>
    [Theory]
    [InlineData(.1f, "", true, 0)]
    [InlineData(.25f, "", false, .3f)]
    [InlineData(.1f, "guard.breaksOff", false, .3f)]
    [InlineData(.25f, "guard.cutsRecovery", false, .85f)]
    [InlineData(.1f, "dagger.swingHolds", false, .3f)]
    public void In_your_own_swing(float asked, string other, bool breaksOff, float rises)
    {
        RingFight fight = Begins(RingValues.Sword, null);
        if (other != "") Slide(fight, other, other.StartsWith("dagger") ? 1 : 0);
        Assert.True(fight.Strike(hard: false));
        bool falls = false;
        float at = 0;
        while (fight.Yours.GuardIs is not (GuardIs.Rising or GuardIs.Up))
        {
            if (at >= asked - .0001f && !fight.Yours.Holds) fight.Yours.Asks(true);
            if (fight.Yours.GuardIs == GuardIs.Rising) break;
            if (at > 0) Assert.True(!fight.Yours.Holds || fight.Yours.HeldBack == YourSide.OwnSwing);
            Goes(fight, .01f);
            at += .01f;
            falls |= fight.Happened.Exists(one => one.What.StartsWith("you "));
            Assert.True(at < 2);
        }
        Assert.Equal(!breaksOff, falls);
        Assert.Equal(breaksOff ? asked : rises, at, .0151f);
    }

    /// <summary>Whoever strikes out of his guard as a blow comes down is hit, and told so.</summary>
    [Fact]
    public void Striking_out_of_it_opens_you()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above);
        fight.Yours.Asks(true);
        bool struck = false;
        Seen seen = Next(fight, now =>
        {
            if (!struck && fight.Foes[0].BlowInto > now.Over - .1f) struck = fight.Strike(hard: false);
        });
        Assert.Equal(Came.Smear, seen.Came);
        Assert.Contains($"before the hit point: {YourSide.OwnSwing}.", seen.Says);
        Assert.Contains("Your guard was down again 0.", seen.Says);
    }

    /// <summary>A guard that is held while you strike comes up again afterwards, and doesn't break off the blow you struck out of it.</summary>
    [Fact]
    public void You_can_strike_out_of_it()
    {
        RingFight fight = Begins(RingValues.Sword, null);
        fight.Yours.Asks(true);
        for (int i = 0; i < 30; i++) Goes(fight, Step);
        Assert.True(fight.Yours.Counts);
        Assert.NotNull(fight.Yours.CountsSince);
        Assert.True(fight.Strike(hard: false));
        Assert.False(fight.Yours.Counts);
        Assert.Null(fight.Yours.CountsSince);
        bool fell = false;
        for (int i = 0; i < 40; i++)
        {
            Goes(fight, Step);
            fell |= fight.Happened.Exists(one => one.What.StartsWith("you "));
        }
        Assert.True(fell);
        Assert.True(fight.Yours.Counts);
    }

    [Fact]
    public void A_stopped_blow_costs_breath_and_the_last_of_it_breaks_the_guard()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above);
        fight.Values.Guards(RingValues.AsBefore);
        Slide(fight, "guard.holds", 0);
        Slide(fight, "breath.back", 0);
        fight.Yours.Asks(true);
        List<Came> came = [];
        for (int i = 0; i < 5; i++) came.Add(Next(fight, _ => { }).Came);
        // 60 of breath, and each costs 15.
        Assert.Equal([Came.Stopped, Came.Stopped, Came.Stopped, Came.Broke, Came.Smear], came);
        Assert.Contains(YourSide.NoBreath, fight.Last!.Says);

        // What is written down of one that breaks says from when on it was up, and when it fell.
        fight = Begins(RingValues.Sword, Blow.Above);
        fight.Values.Guards(RingValues.AsBefore);
        Slide(fight, "above.costsGuard", 60, RingValues.Sword);
        Seen seen = Next(fight, now => Wants(fight, now, .4f));
        Assert.Equal(Came.Broke, seen.Came);
        Assert.Equal(seen.Over - .4f + fight.Values.Guard.Rises * fight.Values.Guard.CountsFrom, seen.Counted!.Value, Step + .001f);
        Assert.Equal(seen.Ended, seen.Down!.Value, .001f);
    }

    [Fact]
    public void As_in_Dagger_it_is_only_a_chance_from_every_side()
    {
        int stopped = 0;
        const int all = 400;
        RingFight fight = Begins(RingValues.Sword, Blow.FromRight);
        fight.Values.Guards(RingValues.AsDagger);
        Assert.Equal(RingValues.AsDagger, fight.Values.GuardsLike);
        Slide(fight, "guard.holds", 0);
        fight.Yours.Asks(true);
        for (int i = 0; i < all; i++)
        {
            Seen seen = Next(fight, _ => { }, looks: him => Turned(him, i % 4 * 90));
            Assert.True(seen.Counted < 0);
            if (seen.Came == Came.Stopped) stopped++;
            else Assert.Contains("the dice went against it", seen.Says);
        }
        Assert.InRange(stopped / (float)all, .29f, .43f);
    }

    /// <summary>His guard holds for as long as it is seen, a hard blow costs him more, and without breath it breaks. He strikes only once it has come down.</summary>
    [Fact]
    public void His_guard_holds_while_you_see_it()
    {
        foreach (bool hard in (bool[])[false, true])
        {
            RingFight fight = Begins(RingValues.Sword, null, far: 1.8f);
            fight.Values.Guards(RingValues.AsBefore);
            Slide(fight, "guard.often", 1, RingValues.Sword);
            Slide(fight, "guard.against", 1, RingValues.Sword);
            Slide(fight, "guard.lasts", 3, RingValues.Sword);
            Slide(fight, "threatens", 1.8f, RingValues.Sword);
            Slide(fight, "breath.back", 0);
            Fighter he = fight.Foes[0];
            int stopped = 0;
            DoingIs was = he.Is;
            for (float passed = 0; passed < 60 && !fight.Happened.Exists(one => one.What == "you break his guard"); passed += Step)
            {
                bool sure = he.GuardCounts && he.GuardIs == GuardIs.Up;
                if (he.GuardIs == GuardIs.Up) fight.Strike(hard);
                Goes(fight, Step);
                if (fight.Happened.Exists(one => one.What == "he stops it")) stopped++;
                if (sure) Assert.DoesNotContain(fight.Happened, one => one.What == "you hit");
                if (he.Is == DoingIs.Warning && was != DoingIs.Warning) Assert.Equal(DoingIs.Free, was);
                was = he.Is;
            }
            // 30 of breath, a light one costs 8 and a hard one 18.
            Assert.Equal(hard ? 1 : 3, stopped);
            Assert.Equal(DoingIs.Stagger, he.Is);
        }
    }

    /// <summary>He covers himself in front only.</summary>
    [Fact]
    public void His_guard_can_be_passed_from_the_side()
    {
        RingFight fight = Begins(RingValues.Sword, null, far: 1.5f);
        Slide(fight, "guard.often", 1, RingValues.Sword);
        Slide(fight, "guard.lasts", 4, RingValues.Sword);
        Slide(fight, "threatens", 1.5f, RingValues.Sword);
        Slide(fight, "turnsBetween", 10, RingValues.Sword);
        Fighter he = fight.Foes[0];
        while (he.GuardIs != GuardIs.Up) Goes(fight, Step);
        Vector3 beside = he.Feet + Vector3.UnitX * 1.4f;
        fight.Strike(hard: false);
        for (int i = 0; i < 30; i++) fight.Step(Step, beside, Eyes(beside), Vector3.Normalize(he.Feet + Vector3.UnitY * 1.2f - Eyes(beside)));
        Assert.Equal(1, fight.YouStruck);
        Assert.Contains("past his guard", fight.YourCame);
    }

    /// <summary>In a world that waits a guard takes its time and no more, and comes to the same as in one that runs.</summary>
    [Fact]
    public void It_is_the_same_whether_the_world_runs_or_waits()
    {
        string[] all = new string[2];
        int steps = 0;
        foreach (bool waits in (bool[])[true, false])
            Loaded.Play("ring", stage =>
            {
                RingScene scene = (RingScene)stage.Scene;
                stage.Play.Waits = waits;
                Assert.Null(stage.Ask(Asked.Read("guard 1.5")!.Value));
                if (waits)
                {
                    while (stage.Step(default, Step)) steps++;
                    // Up for so long, and then your arms come down.
                    Assert.Equal(1.5f + scene.Values.Guard.Falls, steps * Step, .05f);
                }
                else for (int i = 0; i < steps; i++) Assert.True(stage.Step(default, Step));
                all[waits ? 0 : 1] = scene.Fight.Everything;
            });
        Assert.Equal(all[0], all[1]);
    }

    /// <summary>With the keys: a heavy blow that you draw back for is called off into your guard, and letting the key go strikes nothing. As in Dagger it holds the guard back.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_heavy_blow_can_be_called_off_into_it(bool dagger) => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        if (dagger) scene.Values.Guards(RingValues.AsDagger);
        Key strike = stage.Keys.Single(key => key.Name == "strike"), guard = stage.Keys.Single(key => key.Name == "guard");
        Press(strike, ActionEdge.Pressed);
        Steps(24);
        Press(guard, ActionEdge.Pressed);
        Steps(24);
        Assert.Equal(!dagger, scene.Fight.Yours.Counts);
        Assert.Equal(dagger ? YourSide.DrawingBack : null, scene.Fight.Yours.HeldBack);
        Press(strike, ActionEdge.Released);
        Steps(2);
        Assert.Equal(dagger ? DoingIs.Warning : DoingIs.Guard, scene.Fight.Yours.Is);
        Press(guard, ActionEdge.Released);
        Steps(100);
        Assert.Equal(DoingIs.Free, scene.Fight.Yours.Is);

        void Press(Key key, ActionEdge edge) => stage.Presses.Take(key.Now(stage.Controls)!, edge);
        void Steps(int many)
        {
            for (int i = 0; i < many; i++) stage.Step(default, Step);
        }
    });

    /// <summary>
    /// What Patch missed in Dagger (#11411): every press shows a guard, also one in the middle of a swing, a hold lasts until the key comes up,
    /// and with the mouse, the keyboard and a controller it is the same to the last digit. That what is seen and what holds agree is a test of its own.
    /// </summary>
    [Fact]
    public void Every_press_shows_a_guard_and_a_hold_lasts_whatever_is_pressed()
    {
        List<string> all = [];
        foreach (ActionControl control in Window.Of(Keys.Guard))
            Loaded.InTheWindow("ring", (product, window) =>
            {
                product.Stage.Play.Waits = false;
                RingScene scene = (RingScene)product.Stage.Scene;
                RingFight fight = scene.Fight;
                // Nothing here is about breath, and the world isn't to stand still after a blow of his.
                Slide(fight, "guard.holds", 0);
                foreach (Blow blow in Kind.All[RingValues.Sword].Blows) Slide(fight, $"{Crossroads.Ring.Words.Of(blow).Name}.costsGuard", 0, RingValues.Sword);
                Slide(fight, "holds", 0, RingValues.Ring);
                window.Send();
                List<string> how = [];
                // Each at another moment of a swing of your own, from before it to long after.
                for (int at = -1; at < 60; at += 3)
                    foreach (int down in (int[])[1, 5, 40, 90])
                    {
                        if (at >= 0) Assert.True(fight.Strike(hard: at % 2 == 0));
                        window.Update(Math.Max(0, at));
                        float left = fight.Yours.Is switch { DoingIs.Warning => fight.Yours.Until, _ => 0 };
                        window.Send(Window.Edge(control, InputEdge.Pressed));
                        int counts = 0, first = -1, gaps = 0;
                        for (int i = 1; i <= 130; i++)
                        {
                            window.Send(i == down ? [Window.Edge(control, InputEdge.Released)] : []);
                            if (fight.Yours.Counts)
                            {
                                counts++;
                                if (first < 0) first = i;
                            }
                            else if (first >= 0 && i < down) gaps++;
                        }
                        string says = $"{control} {at} {down}: from {first}, {counts} steps, {gaps} without";
                        Assert.True(first >= 0 && first * Step <= left + scene.Values.Guard.Rises + 2 * Step, says);
                        Assert.True(counts * Step >= scene.Values.Guard.Least - scene.Values.Guard.Rises && gaps == 0 && counts >= down - first, says);
                        Assert.Equal(DoingIs.Free, fight.Yours.Is);
                        how.Add($"{at} {down} {first} {counts}");
                    }
                all.Add($"{string.Join('\n', how)}\n{fight.Everything}");
            });
        Assert.Equal(3, all.Count);
        Assert.All(all, one => Assert.Equal(all[0], one));
    }

    private static void Slide(RingFight fight, string name, float to, string owner = RingValues.You) => fight.Values.Set(RingValues.All.First(dial => dial.Owner == owner && dial.Name == name), to);

    private static Vector3 Eyes(Vector3 feet) => feet + Vector3.UnitY * 1.65f;
    private static Vector3 Turned(Vector3 way, float degrees) => Vector3.Transform(way, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -degrees * MathF.PI / 180));

    private static RingFight Begins(string who, Blow? blow, uint seed = 1, float? far = null)
    {
        RingValues values = new();
        values.Choose(who);
        RingFight fight = new(values, null, seed) { Only = blow };
        if (values.Foe.Kind.Guards) foreach (string name in (string[])["guard.often", "guard.against"]) Slide(fight, name, 0, who);
        fight.Begin(new(0, 0, -(far ?? values.Foe.Threatens)), default);
        return fight;
    }

    /// <summary>One step in which you stand still and look at him.</summary>
    private static void Goes(RingFight fight, float step) => fight.Step(step, default, Eyes(default), Vector3.Normalize(fight.Foes[0].Feet + Vector3.UnitY * MathF.Min(1.2f, fight.Foes[0].Kind.Body.Height / 2) - Eyes(default)));

    private static void Wants(RingFight fight, Seen now, float before)
    {
        if (!fight.Yours.Holds && fight.Clock - now.Started >= now.Over - before) fight.Yours.Asks(true);
    }

    /// <summary>Lets time pass until his next blow is over. You stand still, and look at him unless something else is said.</summary>
    private static Seen Next(RingFight fight, Action<Seen> does, float step = Step, Func<Vector3, Vector3>? looks = null)
    {
        int before = fight.Last is { Came: not Came.UnderWay } last ? last.Number : 0;
        for (float passed = 0; passed < 60; passed += step)
        {
            if (fight.Foes[0].UnderWay is { } now) does(now);
            Vector3 him = Vector3.Normalize(fight.Foes[0].Feet with { Y = 0 });
            fight.Step(step, default, Eyes(default), looks?.Invoke(him) ?? him);
            if (fight.Last is { } seen && seen.Number > before && seen.Came != Came.UnderWay) return seen;
        }
        throw new InvalidOperationException("He never struck.");
    }
}
