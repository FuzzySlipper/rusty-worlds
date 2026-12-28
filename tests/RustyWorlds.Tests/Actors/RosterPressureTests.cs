using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Xunit;

namespace RustyWorlds.Tests.Actors;

/// <summary>Whose turn it is for whoever is in a roster: Strikes knows by itself who strikes, who waits and who has been noticed.</summary>
public sealed class RosterPressureTests
{
    private const float Seconds = 1f / 60;
    private static readonly PressureValues Loose = new() { Pause = 2, AtOnce = 2, Knows = 5, UnknownLast = true, FirstMisses = true };
    private static readonly Lunge Above = new(new(.4f, .12f, .6f) { Holds = .48f }, new(new(.2f, 1.95f, -.05f), new(.05f, 1.4f, .55f), 0, 140) { EndsUp = -8 }, new(1.4f, 2.2f) { ToSide = .35f }, new(60, .6f, 150, .25f)) { ComesTo = 1.8f, ComesAtMost = 1.5f };

    /// <summary>Without values for anybody everything is as it was: all strike together, and a first shot hits.</summary>
    [Fact]
    public void Nobody_has_it_unless_the_game_says_so()
    {
        Fight fight = new(null);
        ActorId one = fight.Put(new(-1, 0, -1)), other = fight.Put(new(1, 0, -1)), archer = fight.Put(new(0, 0, -15));
        Assert.True(fight.Begins(one, "cut") && fight.Begins(other, "cut") && fight.Begins(archer, "shoot"));
        fight.Goes(3);
        Assert.Equal(91, fight.Left);
        Assert.Null(fight.Strikes.PressureOn(fight.You));
    }

    /// <summary>Two hits are never together. Whoever is refused is told each time, and the log says it once.</summary>
    [Fact]
    public void Whoever_has_no_turn_does_not_begin()
    {
        Fight fight = new(Loose);
        ActorId one = fight.Put(new(-1, 0, -1)), other = fight.Put(new(1, 0, -1));
        OneWish mind = new("nothing");
        Assert.True(fight.Game.Roster.TryGet(other, out Actor? actor));
        actor.Add<IMind>(mind);
        Assert.True(fight.Begins(one, "cut"));
        float waited = 0;
        for (; !fight.Begins(other, "cut"); waited += Seconds) fight.Goes(Seconds, Seconds);
        Assert.Equal(.3f, waited, .02f);
        Assert.True(mind.Heard.Count(news => news is { Kind: NewsKind.Refused, Why: WhyMissed.NotTheirTurn }) > 15);
        Assert.Equal("not their turn", Assert.Single(fight.Game.Log.Last).Says);
        fight.Goes(1);
        Assert.Equal(94, fight.Left);
    }

    /// <summary>A blow at nobody in particular isn't asked for.</summary>
    [Fact]
    public void A_blow_at_nobody_needs_no_turn()
    {
        Fight fight = new(Loose with { AtOnce = 1 });
        ActorId one = fight.Put(new(-1, 0, -1)), other = fight.Put(new(1, 0, -1));
        Assert.True(fight.Begins(one, "cut"));
        Assert.False(fight.Begins(other, "slow"));
        fight.Strikes.Begin(other, "slow");
        Assert.Equal("slow", fight.DoingOf(other).Attack?.Name);
        Assert.Null(fight.Strikes.ThreatTo(fight.You, other) is { WantsTurn: true } waits ? waits : null);
    }

    /// <summary>However a blow ends, the turn is free at that moment.</summary>
    [Theory]
    [InlineData("flinches")]
    [InlineData("staggers")]
    [InlineData("dies")]
    [InlineData("sleeps")]
    [InlineData("leaves")]
    [InlineData("strikes")]
    [InlineData("loses you")]
    public void A_turn_is_given_back_at_once(string how)
    {
        foreach (string with in (string[])["slow", "lunge"])
        {
            Fight fight = new(Loose with { AtOnce = 1, Apart = 0 });
            ActorId one = fight.Put(new(-.5f, 0, -2)), other = fight.Put(new(.5f, 0, -2));
            Assert.True(fight.Begins(one, with));
            fight.Goes(.3f);
            Assert.False(fight.Begins(other, "cut"));
            switch (how)
            {
                case "flinches": Assert.True(fight.DoingOf(one).Takes(HitDoes.Flinch, default, new())); break;
                case "staggers": Assert.True(fight.DoingOf(one).Takes(HitDoes.Stagger, default, new())); break;
                case "dies": fight.Game.Harm.Hurt(one, Blow.Everything("cold")); break;
                case "sleeps": fight.Game.Roster.Sleep(one); break;
                case "leaves": fight.Game.Roster.Leave(one); break;
                case "strikes": fight.Goes(with == "slow" ? 1.25f : .75f); break;
                default:
                    fight.Game.Roster.Sleep(fight.You);
                    fight.Game.Roster.Step(fight.Game.Roster.Now);
                    fight.Goes(Seconds);
                    fight.Game.Roster.Wake(fight.You);
                    break;
            }
            fight.Game.Roster.Step(fight.Game.Roster.Now);
            Assert.True(fight.Begins(other, "cut"), $"{with} {how}");
        }
    }

    /// <summary>Whoever aims at somebody who is gone for a moment has to begin again too. Where nobody has a pressure an ordinary attack goes on, as it always has.</summary>
    [Theory]
    [InlineData("shoot", true)]
    [InlineData("slow", true)]
    [InlineData("shoot", false)]
    [InlineData("slow", false)]
    public void An_attack_at_somebody_who_is_gone_is_broken_off(string with, bool pressure)
    {
        Fight fight = new(pressure ? Loose : null);
        ActorId one = fight.Put(new(0, 0, -2));
        Assert.True(fight.Begins(one, with));
        fight.Goes(.3f);
        fight.Game.Roster.Sleep(fight.You);
        fight.Game.Roster.Step(fight.Game.Roster.Now);
        fight.Goes(Seconds);
        Assert.Equal(pressure ? DoingIs.Free : DoingIs.Warning, fight.DoingOf(one).Is);
        if (pressure) Assert.Contains("fallen asleep", fight.Game.Log.Last[^1].Says);
    }

    /// <summary>Whoever isn't known about lets those go first who are and who want the turn. That is over as soon as they don't.</summary>
    [Theory]
    [InlineData("goes on", false)]
    [InlineData("stops asking", true)]
    [InlineData("dies", true)]
    [InlineData("sleeps", true)]
    [InlineData("leaves", true)]
    [InlineData("goes for another", true)]
    [InlineData("asks at another", true)]
    [InlineData("asks at a stranger", true)]
    public void Whoever_wants_the_turn_wants_it_only_as_long_as_they_can_and_ask(string how, bool goes)
    {
        Fight fight = new(Loose with { AtOnce = 1 });
        ActorId busy = fight.Put(new(-1, 0, -1)), known = fight.Put(new(1, 0, -1)), unknown = fight.Put(new(0, 0, 1)), another = fight.Put(new(3, 0, -1), "captain"), stranger = fight.Put(new(3, 0, 1));
        Assert.True(fight.Begins(busy, "cut"));
        Assert.False(fight.Begins(known, "cut"));
        Assert.True(fight.Strikes.ThreatTo(fight.You, known) is { WantsTurn: true });
        // The one who was busy is out of it now, so only the other's wish stands in the way.
        fight.DoingOf(busy).Takes(HitDoes.Stagger, default, new());
        Assert.False(fight.Begins(unknown, "cut"));
        switch (how)
        {
            case "goes on": fight.Goes(.9f); break;
            case "stops asking": fight.Goes(1.1f, step: 1.1f); break;
            case "dies": fight.Game.Harm.Hurt(known, Blow.Everything("cold")); break;
            case "sleeps": fight.Game.Roster.Sleep(known); break;
            case "leaves": fight.Game.Roster.Leave(known); break;
            case "asks at another": fight.Strikes.HasTurn(known, fight.Game.Attacks["cut"], another); break;
            case "asks at a stranger": Assert.True(fight.Strikes.HasTurn(known, fight.Game.Attacks["cut"], stranger)); break;
            default: fight.Strikes.Begin(known, "cut", at: another); break;
        }
        fight.Game.Roster.Step(fight.Game.Roster.Now);
        Assert.Equal(goes, fight.Begins(unknown, "cut"));
    }

    /// <summary>They have waited as long as they were refused, and after that they don't let others go first any more.</summary>
    [Fact]
    public void Nobody_waits_for_ever()
    {
        Fight fight = new(Loose);
        fight.Game.Attacks["ages"] = new Attack("ages", 3, 30, .3f);
        ActorId busy = fight.Put(new(-1, 0, -1)), known = fight.Put(new(1, 0, -1)), unknown = fight.Put(new(0, 0, 1));
        Assert.True(fight.Begins(busy, "ages"));
        float waited = 0;
        for (; waited < 4; waited += Seconds)
        {
            // Somebody who is known always wants to, and would always hit together with the other.
            Assert.False(fight.Strikes.HasTurn(known, new Attack("never", 3, 30 - waited, 0), fight.You));
            if (fight.Begins(unknown, "cut")) break;
            fight.Goes(Seconds);
        }
        Assert.Equal(Loose.Patience, waited, .03f);
    }

    /// <summary>Whoever can't see them coming has longer, and hears them.</summary>
    [Fact]
    public void An_arm_that_is_not_seen_stays_back_longer()
    {
        foreach ((string with, float longer) in ((string, float)[])[("cut", .25f), ("lunge", .2f)])
        {
            Fight fight = new(Loose);
            ActorId behind = fight.Put(new(0, 0, 1.5f)), ahead = fight.Put(new(0, 0, -1.5f));
            fight.Goes(Seconds);
            Assert.False(fight.Strikes.ThreatTo(fight.You, behind) is not null);
            Assert.True(fight.Begins(behind, with));
            Assert.Equal(longer, fight.DoingOf(behind).Longer, .001f);
            Assert.Equal(0, fight.Strikes.ThreatTo(fight.You, behind)!.SinceKnown);
            fight.DoingOf(behind).Takes(HitDoes.Stagger, default, new());
            Assert.True(fight.Begins(ahead, with));
            Assert.Equal(0, fight.DoingOf(ahead).Longer);
        }
    }

    /// <summary>What somebody else's blow really took begins the pause. Fire, poison and a fall don't.</summary>
    [Fact]
    public void Only_a_blow_begins_the_pause()
    {
        Fight fight = new(Loose);
        ActorId one = fight.Put(new(0, 0, -1));
        fight.Strikes.IsAfter(one, fight.You);
        fight.Game.Harm.Hurt(fight.You, new Blow(30, "fire"));
        fight.Goes(Seconds);
        Assert.Equal(0, fight.Pressure.Left);
        float most = 0;
        fight.Begins(one, "cut");
        for (int i = 0; i < 60; i++)
        {
            fight.Goes(Seconds);
            most = MathF.Max(most, fight.Pressure.Left);
        }
        // Three of a hundred.
        Assert.Equal(.6f, most, .02f);
        // And only what they still had.
        fight.Game.Harm.Hurt(fight.You, new Blow(66, "fire"));
        fight.Goes(1);
        fight.Game.Steps = new();
        fight.Game.AsksGuard = static (ref Impact<BlowAt> hit) => hit.TurnAside();
        fight.Begins(one, "cut");
        fight.Goes(1);
        Assert.Equal((1, 0), (fight.Left, fight.Pressure.Left));
    }

    /// <summary>A blow at nobody in particular begins it too, at the moment at which it lands, however long the step is. Nobody was known to be after them before.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(.5f)]
    [InlineData(Seconds)]
    public void The_pause_begins_when_the_blow_lands(float step)
    {
        foreach (string with in (string[])["cut", "shoot"])
        {
            Fight fight = new(Loose);
            ActorId one = fight.Put(new(0, 0, with == "cut" ? -1 : -8));
            Assert.True(fight.Strikes.Begin(one, with, aim: Vector3.UnitZ));
            // The cut lands after half a second, and the arrow after 1.4.
            fight.Goes(with == "cut" ? 1 : 2, step);
            Assert.Equal(97, fight.Left);
            Assert.Equal(with == "cut" ? .1f : 0, fight.Pressure.Left, .03f);
            if (with == "cut") continue;
            fight = new(Loose with { Pause = 20 });
            Assert.True(fight.Strikes.Begin(fight.Put(new(0, 0, -8)), with, aim: Vector3.UnitZ));
            fight.Goes(2, step);
            Assert.Equal(5.4f, fight.Pressure.Left, .04f);
        }
    }

    /// <summary>Nor does it matter who else is after them already, and whether that was said before the blow began or after.</summary>
    [Theory]
    [InlineData("before")]
    [InlineData("after")]
    [InlineData("asks after")]
    public void The_pause_begins_as_the_blow_lands_whoever_else_is_after_them(string when)
    {
        foreach (float step in (float[])[1, .5f, Seconds])
        {
            Fight fight = new(Loose);
            ActorId one = fight.Put(new(0, 0, -1)), other = fight.Put(new(0, 0, -15));
            if (when == "before") fight.Strikes.IsAfter(other, fight.You);
            Assert.True(fight.Strikes.Begin(one, "cut", aim: Vector3.UnitZ));
            if (when == "after") fight.Strikes.IsAfter(other, fight.You);
            if (when == "asks after") fight.Strikes.HasTurn(other, fight.Game.Attacks["cut"], fight.You);
            fight.Goes(1, step);
            Assert.Equal(97, fight.Left);
            Assert.Equal(.1f, fight.Pressure.Left, .03f);
        }
    }

    /// <summary>The first shot of each goes past, and the next may hit. Then there is the pause, in which others miss.</summary>
    [Fact]
    public void The_first_shot_goes_past_and_then_there_is_the_pause()
    {
        Fight fight = new(Loose with { Pause = 20 });
        ActorId archer = fight.Put(new(0, 0, -15)), second = fight.Put(new(4, 0, -15));
        fight.Shoots(archer);
        Assert.Equal((100, true), (fight.Left, fight.Strikes.ThreatTo(fight.You, archer)!.HasShot));
        Assert.Contains("meant to miss, because it was the first at them", fight.Game.Log.Last[^1].Says);
        Assert.Equal(Spared.First, fight.Game.Ended[^1].Shot.Spared);
        fight.Shoots(second);
        fight.Shoots(archer);
        Assert.Equal(97, fight.Left);
        fight.Shoots(second);
        Assert.Equal((97, Spared.JustHit), (fight.Left, fight.Game.Ended[^1].Shot.Spared));
        fight.Goes(6);
        fight.Shoots(second);
        Assert.Equal((94, Spared.No), (fight.Left, fight.Game.Ended[^1].Shot.Spared));
    }

    /// <summary>Two archers who loose together: one of the two shots may hit.</summary>
    [Fact]
    public void Of_two_shots_together_one_may_hit()
    {
        Fight fight = new(Loose with { FirstMisses = false });
        ActorId one = fight.Put(new(-2, 0, -15)), other = fight.Put(new(2, 0, -15));
        Assert.True(fight.Begins(one, "shoot") && fight.Begins(other, "shoot"));
        fight.Goes(4);
        Assert.Equal(97, fight.Left);
        Assert.Equal([Spared.No, Spared.AnotherShot], fight.Game.Ended.Select(end => end.Shot.Spared).Order());
    }

    /// <summary>It is aimed at where they will be when it comes, and from the commitment on nothing follows them any more.</summary>
    [Fact]
    public void A_shot_that_may_hit_is_settled_before_it_leaves()
    {
        Fight fight = new(Loose with { FirstMisses = false });
        ActorId archer = fight.Put(new(0, 0, -15));
        fight.Game.Walks = _ => new(2, 0, 0);
        Assert.True(fight.Begins(archer, "shoot"));
        fight.Goes(.55f);
        Assert.Equal(DoingIs.Warning, fight.DoingOf(archer).Is);
        fight.Goes(.1f);
        Assert.Equal(DoingIs.Committed, fight.DoingOf(archer).Is);
        fight.Strikes.Aim(archer, Vector3.UnitX);
        fight.Goes(.4f);
        Vector3 way = fight.Strikes.Shots[0].Way;
        // Four tenths until it leaves, and three quarters in the air.
        Assert.Equal(2 * 1.15f / 15, way.X / way.Z, .01f);
    }

    /// <summary>A shot that isn't meant to hit goes where nobody else stands either, friend or stranger.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void A_spared_shot_hits_nobody_else_on_purpose(bool left, bool right)
    {
        HashSet<int> sides = [];
        for (int i = 0; i < 12; i++)
        {
            Fight fight = new(Loose);
            // Others of whom nothing comes, so that each time it is another who shoots.
            for (int more = 0; more < i; more++) fight.Put(new(30 + more, 0, 30));
            ActorId archer = fight.Put(new(0, 0, -15));
            List<ActorId> beside = [];
            foreach (string kind in (string[])["guard", "child"])
            {
                if (left) beside.Add(fight.Put(new(-.8f, 0, kind == "guard" ? 1 : -1), kind));
                if (right) beside.Add(fight.Put(new(.8f, 0, kind == "guard" ? 1 : -1), kind));
            }
            double[] had = [.. beside.Select(fight.Game.LifeOf)];
            Assert.True(fight.Begins(archer, "shoot"));
            fight.Goes(1.05f);
            Vector3 way = fight.Strikes.Shots[0].Way;
            sides.Add(MathF.Sign(way.X));
            fight.Goes(3);
            Assert.Equal(100, fight.Left);
            Assert.Equal(had, beside.Select(fight.Game.LifeOf));
            Assert.Null(fight.Game.Ended[^1].Who);
            if (left && right) Assert.True(way.Y < -.03f, $"{way}");
        }
        // With room on both sides it goes by either, and else by the free one or into the ground.
        if (!left && !right) Assert.Equal(2, sides.Count);
    }

    /// <summary>
    /// Nobody has looked who stands behind the first solid thing on its way. So a shot that isn't meant to hit ends there, also where every other shot goes on through.
    /// </summary>
    [Fact]
    public void A_spared_shot_goes_through_nothing()
    {
        for (int i = 0; i < 6; i++)
        {
            Fight fight = new(Loose);
            for (int more = 0; more < i; more++) fight.Put(new(30 + more, 0, -30));
            ActorId archer = fight.Put(new(0, 0, -15));
            fight.Game.Walls.Add((new(-20, -9, 1), new(20, 9, 1.4f)));
            // Close together, and none of the archer's own.
            ActorId[] behind = [.. Enumerable.Range(-10, 21).Select(at => fight.Put(new(at * .4f, 0, 2.5f), "child"))];
            int asked = 0;
            fight.Game.GoesThrough = _ =>
            {
                asked++;
                return new(.4f, 1);
            };
            fight.Shoots(archer);
            Assert.Equal((Spared.First, EndedOn.Wall, 0), (fight.Game.Ended[^1].Shot.Spared, fight.Game.Ended[^1].On, asked));
            Assert.All(behind, one => Assert.Equal(5, fight.Game.LifeOf(one)));
            // One that is meant for nobody goes through it, and hits them.
            Assert.True(fight.Strikes.Begin(archer, "shoot", Vector3.UnitZ + Vector3.UnitX * .1f));
            fight.Goes(4);
            Assert.Equal((EndedOn.Somebody, 1), (fight.Game.Ended[^1].On, asked));
        }
    }

    /// <summary>With somebody in the very way of it, it goes into the ground before them.</summary>
    [Theory]
    [InlineData(-10)]
    [InlineData(-14.2f)]
    [InlineData(-1)]
    public void A_spared_shot_goes_into_the_ground_before_whoever_is_in_the_way(float z)
    {
        for (int i = 0; i < 6; i++)
        {
            Fight fight = new(Loose);
            for (int more = 0; more < i; more++) fight.Put(new(30 + more, 0, 30));
            ActorId archer = fight.Put(new(0, 0, -15));
            ActorId[] between = [fight.Put(new(0, 0, z), "captain"), fight.Put(new(-.6f, 0, z)), fight.Put(new(.6f, 0, z))];
            double[] had = [.. between.Select(fight.Game.LifeOf)];
            Assert.True(fight.Begins(archer, "shoot"));
            fight.Goes(4);
            Assert.Equal(had, between.Select(fight.Game.LifeOf));
            Assert.Equal((100, Spared.First), (fight.Left, Assert.Single(fight.Game.Ended).Shot.Spared));
        }
    }

    /// <summary>Whoever walks into one is hit, as by any shot.</summary>
    [Fact]
    public void Whoever_walks_into_a_spared_shot_is_hit()
    {
        Fight fight = new(Loose);
        ActorId archer = fight.Put(new(0, 0, -15));
        Assert.True(fight.Begins(archer, "shoot"));
        fight.Goes(1.05f);
        Shot shot = fight.Strikes.Shots[0];
        Assert.NotEqual(Spared.No, shot.Spared);
        Vector3 to = shot.At + shot.Way * 8;
        fight.Game.Roster.Walk(fight.You, to with { Y = 0 }, 0);
        fight.Goes(3);
        Assert.Equal(97, fight.Left);
        Assert.True(fight.Pressure.Left > 0 || fight.Strikes.ThreatTo(fight.You, archer)!.SinceKnown < 3);
    }

    /// <summary>From near they go on aiming until they have aimed twice as long as they need. That uses the first shot up. In the pause they aim on until it is over.</summary>
    [Fact]
    public void From_near_nobody_misses_on_purpose()
    {
        Fight fight = new(Loose with { Pause = 40 });
        ActorId archer = fight.Put(new(0, 0, -4));
        Assert.True(fight.Begins(archer, "shoot"));
        float took = 0;
        for (; fight.Strikes.Shots.Length == 0; took += Seconds) fight.Goes(Seconds);
        // Six tenths until the commitment and as much again, and then four tenths more.
        Assert.Equal(1.6f, took, .03f);
        fight.Goes(1);
        Assert.Equal((97, true), (fight.Left, fight.Strikes.ThreatTo(fight.You, archer)!.HasShot));
        float left = fight.Pressure.Left;
        Assert.True(fight.Begins(archer, "shoot"));
        for (took = 0; fight.Strikes.Shots.Length == 0; took += Seconds) fight.Goes(Seconds);
        Assert.Equal(left + .4f, took, .04f);
        fight.Goes(1);
        Assert.Equal(94, fight.Left);
    }

    /// <summary>It belongs to a pair. One of two may know about an enemy whom the other doesn't, and each has a first shot to come.</summary>
    [Fact]
    public void It_is_another_for_each_of_two()
    {
        Fight fight = new(Loose);
        ActorId other = fight.Put(new(6, 0, 0), "captain"), archer = fight.Put(new(0, 0, -15));
        fight.Game.Roster.Walk(other, new(6, 0, 0), MathF.PI);
        fight.Strikes.IsAfter(archer, fight.You);
        fight.Strikes.IsAfter(archer, other);
        fight.Goes(Seconds);
        Assert.Equal((true, false), (fight.Pressure.Knows(fight.Strikes.ThreatTo(fight.You, archer)!), fight.Strikes.PressureOn(other)!.Knows(fight.Strikes.ThreatTo(other, archer)!)));
        fight.Shoots(archer);
        fight.Shoots(archer);
        Assert.Equal(97, fight.Left);
        Assert.True(fight.Strikes.Begin(archer, "shoot", at: other));
        fight.Goes(4);
        Assert.Equal((100, Spared.First), (fight.Game.LifeOf(other), fight.Game.Ended[^1].Shot.Spared));
        Assert.True(fight.Strikes.PressureOn(other)!.Left == 0);
    }

    /// <summary>The dead are after nobody. Of everybody else only the game knows when they have given up.</summary>
    [Fact]
    public void A_fight_is_over_when_they_are_dead_or_the_game_says_so()
    {
        Fight fight = new(Loose);
        ActorId archer = fight.Put(new(0, 0, -15)), second = fight.Put(new(4, 0, -15)), third = fight.Put(new(-4, 0, -15));
        foreach (ActorId who in (ActorId[])[archer, second, third]) fight.Shoots(who);
        fight.Goes(20);
        Assert.All((ActorId[])[archer, second, third], who => Assert.True(fight.Strikes.ThreatTo(fight.You, who)!.HasShot));
        fight.Game.Harm.Hurt(archer, Blow.Everything("cold"));
        fight.Game.Roster.Remove(second, "gone");
        fight.Goes(Seconds);
        Assert.Equal((null, null), (fight.Strikes.ThreatTo(fight.You, archer), fight.Strikes.ThreatTo(fight.You, second)));
        Assert.Same(fight.Strikes.ThreatTo(fight.You, third), Assert.Single(fight.Pressure.Threats));
        fight.Strikes.FightIsOver(fight.You);
        Assert.Empty(fight.Pressure.Threats);
        fight.Shoots(third);
        Assert.Equal((100, Spared.First), (fight.Left, fight.Game.Ended[^1].Shot.Spared));
    }

    /// <summary>A fight of four, in which everybody decides twice a second, comes to the same in long steps as in short ones.</summary>
    [Fact]
    public void Long_and_short_steps_come_to_the_same()
    {
        foreach (bool lunges in (bool[])[false, true])
        {
            (double left, float pause, string shots, int began) = Fights(Seconds);
            Assert.True(left < 95 && shots.Contains(nameof(Spared.JustHit)), $"{left} {shots}");
            foreach (float step in (float[])[1f / 240, .1f, .5f])
            {
                (double left, float pause, string shots, int began) like = Fights(step);
                Assert.Equal((left, shots, began), (like.left, like.shots, like.began));
                Assert.Equal(pause, like.pause, .05f);
            }

            (double, float, string, int) Fights(float step)
            {
                Fight fight = new(Loose);
                // None of them ends at a moment at which somebody decides. There rounding would.
                fight.Game.Attacks["cut"] = new Attack("cut", 3, .43f, .29f);
                fight.Game.Attacks["slow"] = new Attack("slow", 3, 1.37f, .31f);
                fight.Game.Attacks["shoot"] = new Attack("bow", 40, .91f, .33f) { Speed = 21 };
                ActorId one = fight.Put(new(-1, 0, -1.2f)), other = fight.Put(new(1, 0, -1.2f)), archer = fight.Put(new(0, 0, -15)), behind = fight.Put(new(0, 0, 1.5f));
                int began = 0;
                for (int i = 0; i < 24; i++)
                {
                    foreach ((ActorId who, string with) in ((ActorId, string)[])[(one, "cut"), (behind, "cut"), (other, lunges ? "lunge" : "slow"), (archer, "shoot")])
                        if (fight.DoingOf(who).Is == DoingIs.Free && fight.Begins(who, with)) began++;
                    fight.Goes(.5f, step);
                }
                return (fight.Left, fight.Pressure.Left, string.Join(' ', fight.Game.Ended.Select(end => end.Shot.Spared)), began);
            }
        }
    }

    /// <summary>In a world that waits looking takes no time, and standing still uses up no pause.</summary>
    [Fact]
    public void Looking_about_takes_no_time()
    {
        Fight fight = new(Loose);
        ActorId behind = fight.Put(new(0, 0, 9));
        fight.Strikes.IsAfter(behind, fight.You);
        Assert.False(fight.Pressure.Knows(fight.Strikes.ThreatTo(fight.You, behind)!));
        fight.Game.Roster.Walk(fight.You, default, MathF.PI);
        fight.Strikes.LooksAbout(fight.You);
        Assert.True(fight.Pressure.Knows(fight.Strikes.ThreatTo(fight.You, behind)!));
        fight.Game.Walls.Add((new(-2, 0, 4), new(2, 3, 5)));
        fight.Goes(6);
        Assert.False(fight.Pressure.Knows(fight.Strikes.ThreatTo(fight.You, behind)!));
    }

    [Fact]
    public void A_save_keeps_it()
    {
        Fight fight = new(Loose with { Pause = 40 });
        ActorId archer = fight.Put(new(0, 0, -15));
        fight.Shoots(archer);
        fight.Shoots(archer);
        PressureState kept = fight.Strikes.KeepsPressure(fight.You)!;
        Fight loaded = new(Loose with { Pause = 40 });
        Assert.Equal(archer, loaded.Put(new(0, 0, -15)));
        loaded.Strikes.Restores(loaded.You, kept);
        Assert.True(kept.Left > 5);
        Assert.Equal((kept.Left, kept.Threats[0].State), (loaded.Pressure.Left, loaded.Strikes.ThreatTo(loaded.You, archer)!.State));
        Assert.Null(loaded.Strikes.KeepsPressure(archer));
    }

    /// <summary>A hundred who all want to strike one: neither a step nor a refusal allocates. They stand behind, because the test's own walls allocate for each look.</summary>
    [Fact]
    public void A_step_allocates_nothing_for_those_who_wait()
    {
        Fight fight = new(Loose);
        fight.Game.Log.Switch(false);
        ActorId[] all = [.. Enumerable.Range(0, 100).Select(i => fight.Put(new(i % 10 - 4.5f, 0, i / 10 + 1)))];
        Attack slow = fight.Game.Attacks["slow"];
        Assert.True(fight.Begins(all[0], "slow") && fight.Begins(all[1], "cut"));
        for (int i = 0; i < 10; i++) Goes();
        // The least of five, for the runtime may make something of its own meanwhile.
        long leastAsked = long.MaxValue, leastStepped = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++) Asks();
            long asked = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++) fight.Strikes.Step(Seconds);
            long stepped = GC.GetAllocatedBytesForCurrentThread();
            (leastAsked, leastStepped) = (Math.Min(leastAsked, asked - before), Math.Min(leastStepped, stepped - asked));
        }
        fight.Game.Presses = _ => null;
        Assert.Equal((0, 0), (leastAsked, leastStepped));

        void Goes()
        {
            Asks();
            fight.Strikes.Step(Seconds);
        }

        void Asks()
        {
            for (int i = 2; i < all.Length; i++) fight.Strikes.HasTurn(all[i], slow, fight.You);
        }
    }

    /// <summary>Somebody seen from inside, who has a hundred to lose and looks along -Z, and whoever comes for them.</summary>
    private sealed class Fight
    {
        internal Fight(PressureValues? values)
        {
            Game.Log.Switch(true);
            Game.Attacks["cut"] = new Attack("cut", 3, .5f, .3f);
            Game.Attacks["slow"] = new Attack("slow", 3, 1.5f, .3f);
            Game.Attacks["shoot"] = new Attack("bow", 40, 1, .3f) { Speed = 20 };
            Game.Attacks["lunge"] = new Attack("lunge", Above);
            You = Put(default, "captain");
            Game.Presses = who => Game.Names.GetValueOrDefault(who) == "captain" ? values : null;
            Game.StrikesAt = who => who == You ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;
        }

        internal Hamlet Game { get; } = new()
        {
            Between = static (side, other) => side == other ? Attitude.Friendly : Attitude.Hostile,
            Kinds = new() { ["captain"] = (100, new Body(Hamlet.Person)), ["guard"] = (10, new Body(Hamlet.Person)), ["child"] = (5, new Body(new BodySize(.2f, 1.1f))) },
        };

        internal ActorId You { get; }
        internal Strikes Strikes => Game.Strikes;
        internal Pressure Pressure => Strikes.PressureOn(You)!;
        internal double Left => Game.LifeOf(You);

        internal ActorId Put(Vector3 feet, string kind = "guard")
        {
            ActorId who = Game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, feet));
            Game.Roster.Step(Game.Roster.Now);
            Game.Names[who] = kind;
            if (Game.Roster.TryGet(who, out Actor? actor)) actor.Add(new Side(kind));
            return who;
        }

        internal Doing DoingOf(ActorId who)
        {
            Assert.True(Game.Roster.TryGet(who, out Actor? actor));
            if (!actor.TryGet(out Doing? doing)) actor.Add(doing = new Doing());
            return doing;
        }

        /// <summary>Whether they have really begun it.</summary>
        internal bool Begins(ActorId who, string with)
        {
            uint count = DoingOf(who).Count;
            Assert.True(Strikes.Begin(who, with, at: You));
            return DoingOf(who).Count != count;
        }

        /// <summary>One shot, from the beginning until it has come to its end and they are free again.</summary>
        internal void Shoots(ActorId who)
        {
            int ended = Game.Ended.Count;
            Assert.True(Begins(who, "shoot"));
            for (int i = 0; i < 600 && (Game.Ended.Count == ended || DoingOf(who).Is != DoingIs.Free); i++) Goes(Seconds);
            Assert.Equal(ended + 1, Game.Ended.Count);
        }

        internal void Goes(float seconds, float step = Seconds)
        {
            int steps = Math.Max(1, (int)MathF.Round(seconds / step));
            for (int i = 0; i < steps; i++) Strikes.Step(seconds / steps);
        }
    }
}
