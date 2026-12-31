using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Living;

namespace RustyWorlds.Tests.Actors;

/// <summary>An enemy's blow at you for whoever is in a roster: Strikes has the clock, and the game moves the bodies.</summary>
public sealed class RosterLungeTests
{
    private const float Seconds = 1f / 60;

    private static readonly Lunge Above = new(new(.4f, .12f, .6f) { Holds = .48f }, new(new(.2f, 1.95f, -.05f), new(.05f, 1.4f, .55f), 0, 140) { EndsUp = -8 }, new(1.4f, 2.2f) { ToSide = .35f }, new(60, .6f, 150, .25f))
    {
        ComesTo = 1.8f, ComesAtMost = 1.5f,
    };

    private static readonly Lunge Side = Above with { Path = new(new(.62f, 1.4f, -.1f), new(.05f, 1.3f, .5f), 125, 12), Curve = new(1.4f, 2) { From = SwingsFrom.Right, Leads = 16, OutAt = .6f } };
    private static readonly Lunge Bite = Above with { Path = new(new(0, .22f, .1f), new(0, .3f, .26f), 0, 0), Curve = new(.4f, 1.4f) { ToSide = .3f }, ComesTo = 1, Leaps = 1.1f };

    [Fact]
    public void Who_sees_it_from_inside_is_met_by_the_curve_and_everybody_else_by_the_blade()
    {
        foreach (Lunge lunge in (Lunge[])[Above, Side])
        {
            Duel duel = new(lunge);
            duel.Strikes();
            Assert.Equal(17, duel.Game.LifeOf(duel.You));
            // He has come in as far as the blow brings him, and no further.
            Assert.Equal(-.6f, duel.Feet.Z, .01f);
            Assert.Equal("hit captain, 3 health", Assert.Single(duel.Game.Log.Last).Says);

            Duel seen = new(lunge, inside: false);
            seen.Strikes();
            Assert.Equal(20, seen.Game.LifeOf(seen.You));
            Assert.Equal(WhyMissed.TooFar, Assert.Single(seen.Game.Log.Last).Why);
        }
        Duel near = new(Above with { ComesTo = 1.3f }, inside: false);
        near.Strikes();
        Assert.Equal(17, near.Game.LifeOf(near.You));
    }

    /// <summary>Strikes doesn't know of zones. A game that asks about them where it moves the body has him stop before a ward, and he strikes from there.</summary>
    [Fact]
    public void A_lunge_stops_at_the_edge_of_a_ward_if_the_game_asks_about_it()
    {
        foreach (bool keepsOut in (bool[])[true, false])
        {
            Duel duel = new(Above);
            Zones zones = new(duel.Game.Ledger, duel.Game.Roster, new Bodies(duel.Game.Ledger, duel.Game.Roster, duel.Game.Harm, new Mending()), new Warding(keepsOut));
            zones.Lay(new ZoneKind("ward", new EffectKind("warded"), ZoneShape.Box(new(2, .5f), 2)), Hamlet.Gate, new(0, 0, -.9f));
            duel.Game.Holds = (who, to) => zones.MayStep(duel.Game.Roster.WalkerOf(who), to) ? to : duel.Game.Roster.StandingOf(who).Feet;
            duel.Strikes();
            Assert.Equal(17, duel.Game.LifeOf(duel.You));
            if (keepsOut) Assert.InRange(duel.Feet.Z, -.4f, -.3f);
            else Assert.Equal(-.6f, duel.Feet.Z, .01f);
        }
    }

    private sealed class Mending : IBodyRules
    {
        public double Mends(ActorId who, Actor actor) => 0;
    }

    private sealed class Warding(bool keepsOut) : IZoneRules
    {
        public bool KeepsOut(Zone zone, ActorId who) => keepsOut;
        public bool Avoids(Zone zone, ActorId who) => false;
    }

    [Theory]
    [InlineData(1f / 240)]
    [InlineData(1f / 7)]
    [InlineData(2f)]
    public void A_long_step_comes_to_the_same_as_many_short_ones(float step)
    {
        foreach (Lunge lunge in (Lunge[])[Above, Side])
        {
            (float at, Vector3 feet, float yaw) = Goes(Seconds);
            (float at, Vector3 feet, float yaw) like = Goes(step);
            Assert.Equal(at, like.at, .003f);
            Assert.True(Vector3.Distance(feet, like.feet) < .005f, $"{feet} {like.feet}");
            Assert.Equal(yaw, like.yaw, .003f);

            (float at, Vector3 feet, float yaw) Goes(float step)
            {
                Duel duel = new(lunge, aside: .3f);
                float at = 0;
                duel.Game.OnHurt = _ => at = duel.Doing.Into;
                duel.Strikes(step);
                Assert.Equal(17, duel.Game.LifeOf(duel.You));
                return (at, duel.Feet, duel.Yaw);
            }
        }
    }

    /// <summary>Two go for each other in one long step. Whoever comes to the hit point first strikes, and the other loses the blow, whichever of them is asked first.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void In_a_long_step_the_first_to_strike_is_still_the_first(bool guardFirst)
    {
        Duel duel = new(Above);
        duel.Game.Steps = new();
        duel.Game.StrikesAt = _ => StruckAt.SeenFromInside;
        duel.Game.Attacks["quick"] = new Attack("knife", Above with { Times = Above.Times with { Holds = .3f } });
        duel.Game.Roster.Walk(duel.You, new(0, 0, -2.4f), MathF.PI);
        (ActorId first, ActorId second) = guardFirst ? (duel.He, duel.You) : (duel.You, duel.He);
        Assert.True(duel.Game.Strikes.Begin(second, "lunge", at: first));
        Assert.True(duel.Game.Strikes.Begin(first, "quick", at: second));
        double had = duel.Game.LifeOf(first), other = duel.Game.LifeOf(second);
        duel.Game.Strikes.Step(3);
        Assert.Equal((had, other - 3), (duel.Game.LifeOf(first), duel.Game.LifeOf(second)));
    }

    /// <summary>The same against an ordinary swing, and against an arrow in the air: whatever comes first has the other lose the blow, in one long step as in many short ones.</summary>
    [Theory]
    [InlineData(1.1f, true)]
    [InlineData(.5f, false)]
    public void A_lunge_and_a_swing_or_a_shot_go_through_a_long_step_in_the_order_of_their_moments(float falls, bool lungeFirst)
    {
        foreach (bool shoots in (bool[])[false, true])
        foreach (bool guardLunges in (bool[])[true, false])
        foreach (float step in (float[])[Seconds, 3])
        {
            Duel duel = new(Above);
            duel.Game.Steps = new();
            duel.Game.StrikesAt = _ => StruckAt.SeenFromInside;
            duel.Game.Attacks["quick"] = new Attack("knife", Above with { Times = Above.Times with { Holds = .3f } });
            // An arrow is in the air for a tenth of a second, so it leaves that much sooner.
            duel.Game.Attacks["slow"] = shoots ? new Attack("bow", 30, falls - .1f, .1f) { Speed = 24 } : new Attack("club", 3, falls, .6f);
            duel.Game.Roster.Walk(duel.You, new(0, 0, -2.4f), MathF.PI);
            (ActorId lunges, ActorId swings) = guardLunges ? (duel.He, duel.You) : (duel.You, duel.He);
            Assert.True(duel.Game.Strikes.Begin(swings, "slow", at: lunges));
            Assert.True(duel.Game.Strikes.Begin(lunges, "quick", at: swings));
            double had = duel.Game.LifeOf(lunges), other = duel.Game.LifeOf(swings);
            for (float gone = 0; gone < 3 - .001f; gone += step) duel.Game.Strikes.Step(step);
            Assert.Equal(lungeFirst ? (had, other - 3) : (had - 3, other), (duel.Game.LifeOf(lunges), duel.Game.LifeOf(swings)));
        }
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(2.5f, false)]
    [InlineData(-2.5f, false)]
    [InlineData(.5f, true)]
    [InlineData(-.5f, true)]
    public void Who_stands_far_above_or_below_is_not_met(float up, bool meets)
    {
        foreach (Lunge lunge in (Lunge[])[Above, Side])
        {
            Duel duel = new(lunge, up: up);
            Assert.Equal(meets ? duel.You : null, duel.Game.Strikes.Ahead(duel.He, duel.Game.Attacks["lunge"], -Vector3.UnitZ));
            duel.Strikes();
            Assert.Equal(meets ? 17 : 20, duel.Game.LifeOf(duel.You));
            if (!meets) Assert.Contains(up > 0 ? "under them" : "over them", Assert.Single(duel.Game.Log.Last).Says);
        }
    }

    [Fact]
    public void A_leap_reaches_as_much_higher_as_it_carries_them_and_they_come_down_again()
    {
        Duel duel = new(Bite, up: 1.2f);
        float highest = 0;
        for (int i = 0; i < 180; i++)
        {
            if (i == 0) duel.Begins();
            duel.Game.Strikes.Step(Seconds);
            highest = MathF.Max(highest, duel.Doing.Rise);
        }
        Assert.Equal((17, 0), (duel.Game.LifeOf(duel.You), duel.Doing.Rise));
        Assert.Equal(1.1f, highest, .02f);
        Duel flat = new(Bite with { Leaps = 0 }, up: 1.2f);
        flat.Strikes();
        Assert.Equal(20, flat.Game.LifeOf(flat.You));
    }

    /// <summary>How somebody is struck at is theirs, whomever the blow is meant for.</summary>
    [Theory]
    [InlineData(false, 20)]
    [InlineData(true, 17)]
    public void Who_stands_beside_the_blade_is_met_only_if_they_see_it_from_inside(bool inside, int left)
    {
        Duel duel = new(Above);
        ActorId other = duel.Put("captain", new(.34f, 0, -2.3f));
        duel.Game.Attacks["lunge"] = duel.Game.Attacks["lunge"] with { Most = 2 };
        duel.Game.StrikesAt = who => who == duel.You || inside ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;
        duel.Strikes();
        Assert.Equal((17, left), (duel.Game.LifeOf(duel.You), duel.Game.LifeOf(other)));
    }

    [Fact]
    public void Who_stands_in_the_way_of_the_blade_is_met_by_it()
    {
        Duel duel = new(Above);
        ActorId other = duel.Put("captain", new(0, 0, -1.5f));
        duel.Game.Attacks["lunge"] = duel.Game.Attacks["lunge"] with { Most = 2 };
        duel.Strikes();
        Assert.Equal((17, 17), (duel.Game.LifeOf(duel.You), duel.Game.LifeOf(other)));
    }

    /// <summary>The time to get away is theirs whom it is meant for. A blow at nobody leaves none.</summary>
    [Fact]
    public void Only_the_one_it_is_meant_for_is_given_time()
    {
        Lunge late = Above with { Times = Above.Times with { Holds = 0 }, Turns = Above.Turns with { Until = 1.3f } };
        float inside = HitsAt(new(late)), outside = HitsAt(new(late, inside: false)), nobody = HitsAt(new(late), meant: false);
        Assert.Equal(late.TimesFor(StruckAt.SeenFromInside).HitsAt, inside, .0015f);
        Assert.Equal(late.TimesFor(StruckAt.SeenFromOutside).HitsAt, outside, .0015f);
        Assert.Equal(outside, nobody);
        Assert.True(inside > outside + .1f, $"{inside} {outside}");

        static float HitsAt(Duel duel, bool meant = true)
        {
            Assert.True(duel.Game.Strikes.Begin(duel.He, "lunge", at: meant ? duel.You : null));
            while (duel.Doing.IsComing) duel.Game.Strikes.Step(.001f);
            return duel.Doing.Into;
        }
    }

    [Fact]
    public void Aiming_turns_nobody_faster_and_after_the_commitment_not_at_all()
    {
        // At somebody it changes nothing.
        Duel duel = new(Above);
        duel.Begins();
        for (int i = 0; i < 100; i++)
        {
            duel.Game.Strikes.Aim(duel.He, Vector3.UnitX);
            duel.Game.Strikes.Step(Seconds);
            Assert.Equal(0, duel.Yaw, .0001f);
        }
        Assert.Equal(17, duel.Game.LifeOf(duel.You));

        // At nobody they turn that way, by their values.
        duel = new(Above);
        Assert.True(duel.Game.Strikes.Begin(duel.He, "lunge", Vector3.UnitX));
        float was = 0;
        for (int i = 0; i < 60; i++)
        {
            if (duel.Doing.Lunging.IsCommitted) duel.Game.Strikes.Aim(duel.He, -Vector3.UnitX);
            bool committed = duel.Doing.Lunging.IsCommitted;
            duel.Game.Strikes.Step(Seconds);
            float turned = MathF.Abs(duel.Yaw - was) * 180 / MathF.PI;
            Assert.True(turned <= (committed ? 0 : 60 * Seconds) + .001f, $"{turned}");
            was = duel.Yaw;
        }
        Assert.InRange(MathF.Abs(was), .05f, .3f);
        Assert.Equal(0, duel.Feet.Length(), .0001f);
    }

    /// <summary>It is asked from where he really is, and what a wall held back isn't there.</summary>
    [Fact]
    public void Who_is_stopped_by_a_wall_strikes_short()
    {
        Duel duel = new(Above);
        duel.Game.Holds = (_, feet) => feet with { Z = MathF.Max(feet.Z, -.1f) };
        duel.Strikes();
        Assert.Equal(-.1f, duel.Feet.Z, .0001f);
        Assert.Equal(20, duel.Game.LifeOf(duel.You));
        LoggedStrike logged = Assert.Single(duel.Game.Log.Last);
        Assert.Equal(WhyMissed.TooFar, logged.Why);
        Assert.Equal(.1f, logged.Metres!.Value, .01f);
    }

    [Fact]
    public void A_wall_between_them_stops_the_blow()
    {
        Duel duel = new(Above);
        duel.Game.Walls.Add((new(-1, 0, -1.6f), new(1, 3, -1.5f)));
        duel.Strikes();
        Assert.Equal((20, WhyMissed.Between), (duel.Game.LifeOf(duel.You), Assert.Single(duel.Game.Log.Last).Why));
    }

    [Theory]
    [InlineData("he falls", "down")]
    [InlineData("he sleeps", "asleep")]
    [InlineData("he leaves", "left")]
    [InlineData("you fall", "is down")]
    [InlineData("you sleep", "has fallen asleep")]
    [InlineData("you leave", "has left")]
    public void It_is_lost_when_either_of_them_is_gone_and_leaves_nothing_behind(string how, string says)
    {
        foreach (float when in (float[])[.2f, .8f, .95f])
        {
            Duel duel = new(Bite with { Leaps = 1 }, aside: .5f);
            duel.Begins();
            for (float gone = 0; gone < when; gone += Seconds) duel.Game.Strikes.Step(Seconds);
            Doing doing = duel.Doing;
            doing.Takes(HitDoes.Jolt, Vector3.UnitZ, new() { Pushed = .5f });
            ActorId who = how.StartsWith("he") ? duel.He : duel.You;
            if (how.Contains("fall")) duel.Game.Harm.Hurt(who, Blow.Everything("cold"));
            else if (how.Contains("sleep")) duel.Game.Roster.Sleep(who);
            else duel.Game.Roster.Leave(who);
            duel.Game.Roster.Step(duel.Game.Roster.Now);
            duel.Game.Strikes.Step(Seconds);
            Assert.Contains(says, Assert.Single(duel.Game.Log.Last).Says);
            if (how == "he leaves") continue;
            // At once, and not only after a while.
            if (how.StartsWith("you")) Assert.Equal((0, false, default, 0, DoingIs.Free), (doing.Rise, doing.IsPushed, doing.Goes(), doing.Lunging.Spin, doing.Is));
            Vector3 stood = duel.Feet;
            // Whoever wakes again goes on with nothing.
            if (how == "he sleeps")
            {
                duel.Game.Roster.Wake(duel.He);
                duel.Game.Roster.Step(duel.Game.Roster.Now);
            }
            for (int i = 0; i < 60; i++) duel.Game.Strikes.Step(Seconds);
            Assert.Equal((0, 0, false, null, false), (doing.Rise, doing.Lunging.Spin, doing.Lunging.IsCommitted, doing.Lunging.Lunge, doing.IsComing));
            // The dead take no part in the steps. Whoever gets up again has slept, and that ends a push.
            if (how != "he falls") Assert.False(doing.IsPushed);
            Assert.Equal(stood, duel.Feet);
            Assert.Null(doing.Attack);
        }
    }

    [Fact]
    public void Nobody_begins_one_at_somebody_who_is_not_there()
    {
        Duel duel = new(Above);
        OneWish mind = new("nothing");
        Assert.True(duel.Game.Roster.TryGet(duel.He, out Actor? actor));
        actor.Add<IMind>(mind);
        duel.Game.Roster.Sleep(duel.You);
        duel.Game.Roster.Step(duel.Game.Roster.Now);
        Assert.True(duel.Game.Strikes.Begin(duel.He, "lunge", at: duel.You));
        Assert.Equal((NewsKind.Refused, "gone"), (mind.Heard[^1].Kind, mind.Heard[^1].Why));
        Assert.DoesNotContain(duel.Game.Told, told => told.Contains("began"));
    }

    /// <summary>Whoever is felled by the smear has the blow end as any other, and nobody loses it for that.</summary>
    [Fact]
    public void One_that_fells_them_is_not_lost()
    {
        Duel duel = new(Above);
        duel.Game.Harm.Hurt(duel.You, new Blow(18, "cold"));
        duel.Strikes();
        Assert.Equal(Fate.Dead, duel.Game.Ledger.FateOf(duel.You));
        Assert.Equal("", Assert.Single(duel.Game.Log.Last).Why);
    }

    /// <summary>The smear meets them before the hit point. A guard that can still be up by then is waited for, and no longer than that.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData(.01f, true)]
    [InlineData(.5f, false)]
    public void A_guard_that_can_still_be_up_by_the_hit_point_is_waited_for(float? takes, bool waits)
    {
        Duel duel = new(Above);
        float at = 0;
        duel.Game.Guarding = _ => takes;
        duel.Game.OnHurt = _ => at = duel.Doing.Into;
        duel.Strikes();
        Assert.Equal(17, duel.Game.LifeOf(duel.You));
        Assert.True(waits ? at > duel.HitsAt - .0105f : at < duel.HitsAt - .02f, $"{at} of {duel.HitsAt}");
    }

    /// <summary>As long as it waits for a guard it hasn't struck. So whoever it is meant for can still get out of it, by sleeping, leaving or falling to another.</summary>
    [Theory]
    [InlineData("sleep", "has fallen asleep")]
    [InlineData("leave", "has left")]
    [InlineData("fall", "is down")]
    public void One_that_waits_for_a_guard_is_lost_with_them(string how, string says)
    {
        Duel duel = new(Above);
        bool asked = false;
        duel.Game.Guarding = _ =>
        {
            asked = true;
            return .001f;
        };
        duel.Begins();
        while (!asked) duel.Game.Strikes.Step(1f / 240);
        Assert.Equal(20, duel.Game.LifeOf(duel.You));
        if (how == "sleep") duel.Game.Roster.Sleep(duel.You);
        else if (how == "leave") duel.Game.Roster.Leave(duel.You);
        else duel.Game.Harm.Hurt(duel.You, Blow.Everything("cold"));
        duel.Game.Roster.Step(duel.Game.Roster.Now);
        List<string> hurt = [];
        duel.Game.OnHurt = _ => hurt.Add("again");
        for (int i = 0; i < 60; i++) duel.Game.Strikes.Step(1f / 240);
        Assert.Empty(hurt);
        Assert.Contains(says, Assert.Single(duel.Game.Log.Last).Says);
        Assert.Equal(DoingIs.Free, duel.Doing.Is);
    }

    /// <summary>The scene's own origin moves with the player in a large world, also in the middle of a blow.</summary>
    [Fact]
    public void The_scene_may_move_under_a_blow()
    {
        Duel duel = new(Above);
        duel.Begins();
        for (int i = 0; i < 100; i++)
        {
            if (i == 50)
            {
                duel.Game.Offset = new(-1000, 0, 0);
                foreach (ActorId who in (ActorId[])[duel.He, duel.You])
                {
                    Assert.True(duel.Game.Roster.TryGet(who, out Actor? actor));
                    Transform stood = duel.Game.Store.Get(actor.Entity, EngineComponentTypes.Transform);
                    duel.Game.Store.Set(actor.Entity, EngineComponentTypes.Transform, stood with { Translation = stood.Translation + duel.Game.Offset });
                }
                duel.Game.Roster.OriginMoved();
            }
            duel.Game.Strikes.Step(Seconds);
        }
        Assert.Equal(17, duel.Game.LifeOf(duel.You));
        Assert.Equal(-.6f, duel.Feet.Z, .01f);
    }

    [Fact]
    public void Its_times_and_its_reach_are_said_once()
    {
        Attack attack = new("sword", Above) { Push = .3f, Most = 2 };
        Assert.Equal((.88f, .12f, .6f, 3.7f, 1.6f), (attack.WindUp, attack.Lasts, attack.Recovery, attack.Reach, attack.Whole));
        foreach (Func<Attack> both in (Func<Attack>[])[() => attack with { WindUp = 1 }, () => attack with { Recovery = 1 }, () => attack with { Lasts = 1 }, () => attack with { Reach = 1 }, () => attack with { HalfArc = 1 }, () => attack with { Speed = 1 }, () => new("bow", Above) { Speed = 20 }])
            Assert.Contains("has a Lunge", Assert.Throws<InvalidOperationException>(() => _ = both()).Message);
        // What isn't the lunge's to say can be changed.
        Assert.Equal(1, (attack with { Push = 1 }).Push);
    }

    [Fact]
    public void Who_is_in_reach_goes_by_how_far_it_comes_in_and_by_how_they_are_struck_at()
    {
        // 2.2 m of curve and 1.5 m of way, or 1.4 m of blade.
        foreach ((float far, bool inside, bool reaches) in ((float, bool, bool)[])[(3.6f, true, true), (3.9f, true, false), (3.1f, false, true), (3.6f, false, false)])
        {
            Duel duel = new(Above, inside, far: far);
            Attack attack = duel.Game.Attacks["lunge"];
            List<InteractionCandidate> found = [];
            duel.Game.Strikes.InReach(duel.He, attack, new(0, 1.6f, 0), -Vector3.UnitZ, .3f, _ => true, found);
            Assert.Equal((reaches ? duel.You : null, reaches ? 1 : 0), (duel.Game.Strikes.Ahead(duel.He, attack, -Vector3.UnitZ), found.Count));
        }
    }

    /// <summary>A game that keeps the moments of its blows itself asks from where he has come to.</summary>
    [Fact]
    public void Whom_it_meets_can_be_asked_for_the_hit_point_alone()
    {
        foreach ((float far, bool meets) in ((float, bool)[])[(2.1f, true), (2.4f, false)])
        {
            Duel duel = new(Above, far: far);
            List<ActorId> met = [];
            duel.Game.Strikes.Meets(duel.He, duel.Game.Attacks["lunge"], -Vector3.UnitZ, duel.You, met);
            Assert.Equal(meets ? [duel.You] : [], met);
            met.Clear();
            duel.Game.Strikes.Meets(duel.He, duel.Game.Attacks["lunge"], Vector3.UnitX, duel.You, met);
            Assert.Empty(met);
        }
    }

    [Fact]
    public void The_log_says_that_you_stepped_out_of_it_by_how_much_and_where_it_counted()
    {
        Duel duel = new(Above);
        duel.Begins();
        for (int i = 0; i < 70; i++)
        {
            // To his left, once he has committed himself.
            if (duel.Doing.Lunging.IsCommitted && duel.Doing.Into < .8f) duel.Game.Roster.Walk(duel.You, duel.Game.Roster.StandingOf(duel.You).Feet - Vector3.UnitX * .02f, 0);
            duel.Game.Strikes.Step(Seconds);
        }
        LoggedStrike logged = Assert.Single(duel.Game.Log.Last);
        Assert.Equal((WhyMissed.SteppedAway, "left", 4, false), (logged.Why, logged.Side, logged.Outline!.Count, logged.IsShot));
        Assert.Equal(MathF.Abs(duel.Game.Roster.StandingOf(duel.You).Feet.X) - .35f, logged.Metres!.Value, .02f);
    }

    /// <summary>What is nobody has no view that a blow could fill, so the drawn weapon has to touch it.</summary>
    [Fact]
    public void Something_that_breaks_is_struck_by_the_blade()
    {
        foreach ((float z, bool struck) in ((float, bool)[])[(-1.3f, true), (-1.9f, false)])
        {
            Duel duel = new(Above, inside: false);
            duel.Game.Seals.Add(new(7, new(-1, 0, z - .1f), new(1, 2, z)));
            Assert.True(duel.Game.Strikes.Begin(duel.He, "lunge"));
            for (int i = 0; i < 100; i++) duel.Game.Strikes.Step(Seconds);
            Assert.Equal(struck ? 1 : 0, duel.Game.Told.Count(told => told.Contains("struck thing 7")));
        }
    }

    [Fact]
    public void A_game_that_moves_nobody_hears_so()
    {
        IStrikeRules rules = new Nothing();
        Assert.Contains("IStrikeRules.Comes", Assert.Throws<InvalidOperationException>(() => rules.Comes(default, null!, default, 0)).Message);
    }

    [Fact]
    public void A_step_with_a_blow_under_way_allocates_nothing()
    {
        Duel duel = new(Side);
        duel.Game.Log.Switch(false);
        duel.Game.Attacks["lunge"] = duel.Game.Attacks["lunge"] with { };
        long least = long.MaxValue;
        for (int blow = 0; blow < 5; blow++)
        {
            duel.Game.Roster.Walk(duel.You, new(3, 0, -2.4f), 0);
            duel.Game.Roster.Walk(duel.He, default, 0);
            duel.Begins();
            duel.Game.Holds = static (_, _) => default;
            duel.Game.Strikes.Step(Seconds);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 58; i++) duel.Game.Strikes.Step(Seconds);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            for (int i = 0; i < 60; i++) duel.Game.Strikes.Step(Seconds);
        }
        // The same steps with somebody who only stands there make as much.
        Assert.Equal(0, least);
    }

    private sealed class Nothing : IStrikeRules
    {
        public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal) => throw new NotSupportedException();
        public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why) => throw new NotSupportedException();
        public bool Spares(ActorId who, ActorId met) => false;
    }

    /// <summary>He stands at nothing and faces -Z, and you stand ahead of him.</summary>
    private sealed class Duel
    {
        internal Duel(Lunge lunge, bool inside = true, float far = 2.4f, float up = 0, float aside = 0)
        {
            Game.Log.Switch(true);
            Game.Attacks["lunge"] = new Attack("sword", lunge);
            He = Put("guard", default);
            You = Put("captain", new(aside, up, -far));
            Game.StrikesAt = who => inside && who == You ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;
        }

        internal Hamlet Game { get; } = new() { Between = static (_, _) => Attitude.Hostile };
        internal ActorId He { get; }
        internal ActorId You { get; }
        internal Vector3 Feet => Game.Roster.InPlace(Hamlet.Gate, Game.Roster.StandingOf(He).Feet);
        internal float Yaw => Game.Roster.StandingOf(He).Yaw;
        internal float HitsAt => Game.Attacks["lunge"].Lunge!.TimesFor(StruckAt.SeenFromInside).HitsAt;
        internal Doing Doing => Game.Roster.TryGet(He, out Actor? actor) && actor.TryGet(out Doing? doing) ? doing : throw new InvalidOperationException();

        internal ActorId Put(string kind, Vector3 feet)
        {
            ActorId who = Game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, feet));
            Game.Roster.Step(Game.Roster.Now);
            Game.Names[who] = kind;
            return who;
        }

        internal void Begins() => Assert.True(Game.Strikes.Begin(He, "lunge", at: You));

        internal void Strikes(float step = Seconds)
        {
            Begins();
            for (float gone = 0; gone < 1.9f; gone += step) Game.Strikes.Step(step);
        }
    }
}
