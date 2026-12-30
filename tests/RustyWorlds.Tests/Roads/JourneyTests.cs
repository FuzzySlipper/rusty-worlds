using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Roads;

/// <summary>A wagon goes on whether or not anybody watches, and comes to every stop at the same moment either way.</summary>
public sealed class JourneyTests
{
    /// <summary>Who watches: nobody, somebody all the way, or somebody in the middle third.</summary>
    private static Func<double, Spot, bool> Watched(string how, double pace) => how switch
    {
        "never" => (_, _) => false,
        "always" => (_, _) => true,
        _ => (now, _) => now / pace is >= 20 and < 45,
    };

    public static TheoryData<string, double, int> Ways()
    {
        TheoryData<string, double, int> ways = [];
        foreach (string how in (string[])["never", "always", "in the middle"])
            foreach (double pace in (double[])[1, 30])
                for (int seed = 0; seed < 4; seed++) ways.Add(how, pace, seed);
        return ways;
    }

    /// <summary>
    /// The gate never shuts, shuts at the very moment the wagon comes to it and opens later, or shuts just after. The time is cut
    /// into steps of a sixtieth, or at random with a save now and then.
    /// </summary>
    [Theory]
    [MemberData(nameof(Ways))]
    public void It_comes_to_the_gate_and_the_store_at_the_same_moments_whoever_watches(string how, double pace, int seed)
    {
        double gate = 40 * pace, store = 60 * pace;
        foreach ((double? shuts, double? opens, string[] told) in new (double?, double?, string[])[]
        {
            (null, null, [$"{gate}: passes the gate", $"{store}: arrives with driver, guard-1, guard-2"]),
            (gate, gate + 60 * pace, [$"{gate}: waits for the gate", $"{gate + 60 * pace}: passes the gate", $"{store + 60 * pace}: arrives with driver, guard-1, guard-2"]),
            (gate + .001 * pace, null, [$"{gate}: passes the gate", $"{store}: arrives with driver, guard-1, guard-2"]),
        })
        {
            Carters game = new Carters { ShutsAt = shuts, OpensAt = opens, Watches = Watched(how, pace) }.SetOut(speed: Carters.Speed / pace);
            Random dice = new(seed);
            for (double until = 130 * pace; game.Clock.Now < until - 1e-6;)
            {
                game.Play(seed == 0 ? until : Math.Min(until, game.Clock.Now + dice.NextDouble() * 20 * pace), pace, seed == 0 ? null : () => dice.NextDouble() * .1);
                if (seed > 0) game = game.SaveAndLoad();
            }
            Assert.Equal(told, game.Told);
        }
    }

    [Fact]
    public void Its_moments_are_the_same_to_the_last_digit_however_often_it_is_seen()
    {
        Carters seen = new Carters { Watches = (now, _) => (int)(now * 3) % 2 == 0 }.SetOut();
        Assert.Equal((40d, false), (seen.One!.Next, seen.One.InPlay));
        int came = 0;
        bool was = false;
        while (seen.Clock.Now < 39.9)
        {
            seen.Step(1 / 60d);
            if (seen.One!.InPlay && !was) came++;
            was = seen.One.InPlay;
            Assert.Equal(40d, seen.One.Next);
            Assert.Equal(seen.Clock.Now * Carters.Speed, seen.One.At(seen.Clock.Now), 9);
            if (was) Assert.Equal(seen.One.At(seen.Clock.Now), seen.One.Body, 9);
        }
        Assert.True(came > 40, $"It came into play {came} times.");
    }

    [Fact]
    public void Its_people_are_with_it_near_and_far_and_never_in_two_places()
    {
        Carters game = new Carters { Watches = (now, _) => now is >= 10 and < 20 }.SetOut();
        ActorId driver = game.Know(Carters.Driver), guard = game.Know(Carters.Second);
        game.Play(9);
        Assert.Equal((Presence.Away, game.Roster.Where(guard)), (game.Roster.PresenceOf(driver), game.Roster.Where(driver)));
        Assert.Equal(12.6f, game.Roster.Where(guard)!.Value.Feet.X, .001f);
        game.Play(15);
        Assert.Equal((Presence.Awake, Presence.Awake), (game.Roster.PresenceOf(driver), game.Roster.PresenceOf(guard)));
        Assert.Equal(21, game.Roster.Where(driver)!.Value.Feet.X, .001f);
        // While they are seen each has a body of their own: this one has stopped to look at something.
        Assert.Equal(14, game.Roster.Where(guard)!.Value.Feet.X, .1f);
        game.Play(25);
        Assert.Equal((Presence.Away, Presence.Away), (game.Roster.PresenceOf(driver), game.Roster.PresenceOf(guard)));
        Assert.Equal(game.Roster.Where(driver), game.Roster.Where(guard));
        Assert.Equal(-7, game.Roster.Where(driver)!.Value.Feet.Z, .001f);
        Assert.Empty(game.Roster.Here);
    }

    [Fact]
    public void What_stands_in_its_way_holds_it_up_for_as_long_as_it_stands_there_even_if_all_it_lacks_is_a_centimetre()
    {
        Carters game = new Carters { Watches = (_, _) => true }.SetOut();
        game.Play(38);
        game.InTheWay = ("a barrel", 55.99);
        game.Play(45);
        Assert.Equal((null, new Held(Halt.InTheWay, "a barrel"), 55.99), (game.One!.Next, game.One.Held, game.One.Body));
        Assert.Empty(game.Told);
        game.InTheWay = null;
        game.Play(70);
        Assert.Equal(["45.007: passes the gate", "65.007: arrives with driver, guard-1, guard-2"], game.Told);
    }

    [Theory]
    [InlineData(false, 60 + 5)]
    [InlineData(true, 60 + 30)]
    public void Whoever_stood_in_its_way_is_gone_when_nobody_is_near_and_a_tree_is_not(bool tree, double arrives)
    {
        // Stopped at 14 metres from the tenth second on. The player goes away after 15 seconds, and the tree is cleared after 40.
        Carters game = new Carters { Watches = (now, _) => now < 15, InTheWay = ("something", 14), Stays = _ => tree }.SetOut();
        game.Play(30);
        Assert.Equal((false, tree ? new Held(Halt.InTheWay, "something", Stays: true) : null), (game.One!.InPlay, game.One.Held));
        game = game.SaveAndLoad();
        game.InTheWay = null;
        game.Play(40);
        game.Journeys.TryAgain("something");
        game.Play(100);
        Assert.Equal(arrives, double.Parse(game.Told[^1].Split(':')[0]), .02);
    }

    /// <summary>A log is laid across the way, before or beyond the gate, and taken away long after the wagon has come to it.</summary>
    [Theory]
    [InlineData(14, "110: passes the gate", "130: arrives with driver, guard-1, guard-2")]
    [InlineData(70, "40: passes the gate", "90: arrives with driver, guard-1, guard-2")]
    public void What_lies_across_its_way_holds_it_up_at_the_same_moment_whoever_watches(double metres, params string[] told)
    {
        foreach (Func<double, Spot, bool> watches in (Func<double, Spot, bool>[])[(_, _) => false, (_, _) => true, (now, _) => now % 14 < 7])
        {
            foreach (string cut in (string[])["played", "rested", "saved"])
            {
                Carters game = new Carters { Watches = watches }.SetOut();
                void On(double until)
                {
                    while (until - game.Clock.Now > 1e-9)
                    {
                        double some = Math.Min(until, game.Clock.Now + 3.7);
                        if (cut == "rested") game.Rest(some - game.Clock.Now);
                        else game.Play(some);
                        if (cut == "saved") game = game.SaveAndLoad();
                    }
                }
                On(3);
                game.Journeys.LiesAcross(game.One!, "a log", metres);
                On(80);
                Assert.Equal((new Held(Halt.InTheWay, "a log", Stays: true), metres, null), (game.One!.Held, game.One.At(80), game.One.Next));
                game.Journeys.TryAgain("a log");
                Assert.Null(game.One.Across);
                On(140);
                // Taken away in view it goes on with the next step of play, and else at once.
                Assert.Equal(told.Length, game.Told.Count);
                foreach ((string want, string got) in told.Zip(game.Told)) Assert.Equal((double.Parse(want.Split(':')[0]), want.Split(':')[1]), (double.Parse(got.Split(':')[0]), got.Split(':')[1]), (one, other) => Math.Abs(one.Item1 - other.Item1) < .02 && one.Item2 == other.Item2);
            }
        }
    }

    [Fact]
    public void What_is_taken_away_before_it_comes_there_changes_no_moment()
    {
        Carters game = new Carters().SetOut();
        game.Play(3);
        double? next = game.One!.Next;
        game.Journeys.LiesAcross(game.One, "a log", 14);
        Assert.Equal(10, game.One.Next);
        game.Play(7);
        game.Journeys.TryAgain("a log");
        Assert.Equal((next, null), (game.One.Next, game.One.Held));
        game.Play(100);
        Assert.Equal(["40: passes the gate", "60: arrives with driver, guard-1, guard-2"], game.Told);
        // One that lies where it has been already stops it where it is.
        Carters late = new Carters().SetOut();
        late.Play(20);
        late.Journeys.LiesAcross(late.One!, "a log", 14);
        late.Play(30);
        Assert.Equal((28, "a log"), (late.One!.At(30), late.One.Held!.By));
    }

    [Fact]
    public void A_save_in_front_of_whoever_stands_in_its_way_does_not_leave_it_waiting_for_someone_who_has_gone()
    {
        Carters game = new Carters { Watches = (now, _) => now < 15, InTheWay = ("you", 14) }.SetOut();
        game.Play(14.99);
        game = game.SaveAndLoad();
        Assert.Equal(new Held(Halt.InTheWay, "you"), game.One!.Held);
        game.Watches = (_, _) => false;
        game.Play(100);
        Assert.Equal(64.99, double.Parse(game.Told[^1].Split(':')[0]), .02);
    }

    /// <summary>
    /// Pushed off its leg, and round the first bend, by somebody who stays, by nobody anyone sees, and by somebody who is gone in the
    /// same step. It is saved halfway back.
    /// </summary>
    [Theory]
    [InlineData(50, 38, -22, 94)]
    [InlineData(30, 26, 0, 88)]
    public void Pushed_off_its_road_it_goes_back_to_it_first_and_never_round_the_gate(double had, float x, float z, double metres)
    {
        foreach ((bool watched, bool leaves) in ((bool, bool)[])[(false, false), (true, false), (true, true)])
        {
            Carters game = new Carters { Watches = (_, _) => watched }.SetOut();
            game.Play(had / Carters.Speed);
            Assert.Equal(watched, game.One!.InPlay);
            game.Journeys.Pushed(game.One!, new Vector3(x, 0, z));
            if (leaves)
            {
                game.Watches = (_, _) => false;
                game.Journeys.Step(0);
                Assert.False(game.One.InPlay);
            }
            Assert.Equal(new Vector3(x, 0, z), game.One!.SpotAt(game.One.At(game.Clock.Now)).Feet);
            game.Play(had / Carters.Speed + 3.5);
            game = game.SaveAndLoad();
            game.Play(100);
            Assert.Equal([$"{Math.Round((metres - 28) / Carters.Speed, 3)}: passes the gate", $"{Math.Round(metres / Carters.Speed, 3)}: arrives with driver, guard-1, guard-2"], game.Told);
        }
    }

    /// <summary>
    /// The game rolls its body along straight lines only: up to a bend, and on from there. So what lies beyond a bend stops it however
    /// long a step is and wherever it ends. The way back to the road has bends too, one of them where it meets the road.
    /// </summary>
    [Fact]
    public void Round_a_bend_it_rolls_in_two_pieces()
    {
        Carters game = new Carters { Watches = (_, _) => true, Back = () => [new Vector3(20, 0, 3)] }.SetOut(guards: 0);
        List<(double From, double To)> rolls = [];
        game.Step(10 / Carters.Speed);
        game.Rolling = (from, to) => rolls.Add((Math.Round(from, 6), Math.Round(to, 6)));
        game.Step(20 / Carters.Speed);
        Assert.Equal([(10, 28), (28, 30)], rolls);
        rolls.Clear();
        // Eight metres west of its road, and it has to go four south first, round something. It is back on it at 29.
        game.Journeys.Pushed(game.One!, new Vector3(20, 0, -1));
        const double joins = 29;
        double off = 4 + Math.Sqrt(64 + 16), begins = joins - off;
        game.Step((off + 1) / Carters.Speed);
        Assert.Equal([(begins, begins + 4), (begins + 4, joins), (joins, joins + 1)], rolls, Same);

        static bool Same((double From, double To) one, (double From, double To) other) => Math.Abs(one.From - other.From) < 1e-4 && Math.Abs(one.To - other.To) < 1e-4;
    }

    [Fact]
    public void Where_there_is_no_way_back_it_waits_and_never_strikes_out_across_country()
    {
        Carters game = new Carters { Back = () => null }.SetOut();
        game.Play(10);
        game.Journeys.Pushed(game.One!, new Vector3(14, 0, 5));
        game = game.SaveAndLoad();
        game.Play(200);
        Assert.Equal((Halt.NoWayBack, new Vector3(14, 0, 5), 0), (game.One!.Held!.Kind, game.Roster.Where(game.Know(Carters.Driver))!.Value.Feet, game.Told.Count));
        // Somebody pulls it a little further along, from where a way of ten metres leads back.
        game.Back = () => [new Vector3(14, 0, 7), new Vector3(10, 0, 7)];
        game.Journeys.Pushed(game.One, new Vector3(14, 0, 6));
        game.Play(300);
        Assert.Equal(200 + (1 + 4 + Math.Sqrt(16 + 49) + 70) / Carters.Speed, double.Parse(game.Told[^1].Split(':')[0]), .001);
    }

    [Fact]
    public void Without_room_it_comes_a_little_later_and_has_lost_nothing()
    {
        Carters game = new Carters { Watches = (_, _) => true, Room = spot => spot.Feet.X is < 5 or > 12 }.SetOut();
        game.Room = spot => spot.Feet.X > 12;
        game.Play(8);
        Assert.False(game.One!.InPlay);
        game.Play(10);
        Assert.True(game.One.InPlay);
        game.Play(70);
        Assert.Equal(["40: passes the gate", "60: arrives with driver, guard-1, guard-2"], game.Told);
    }

    [Fact]
    public void A_guard_who_finds_no_room_comes_as_soon_as_there_is_some()
    {
        Carters game = new Carters { Watches = (_, _) => true }.SetOut();
        ActorId guard = game.Know(Carters.Second);
        game.Game.FindsRoom = (who, near, _) => who == guard && near.Feet.X < 10 ? null : near;
        game.Play(5);
        Assert.Equal((true, Presence.Away), (game.One!.InPlay, game.Roster.PresenceOf(guard)));
        Assert.Equal(game.Roster.Where(game.Know(Carters.Driver)), game.Roster.Where(guard));
        game.Play(9);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(guard));
        game.Play(70);
        Assert.Equal("60: arrives with driver, guard-1, guard-2", game.Told[^1]);
    }

    /// <summary>Guards walk beside a wagon. While there is no room for its driver there is none, and so nobody walks there either.</summary>
    [Fact]
    public void Its_guards_do_not_come_without_it()
    {
        Carters game = new Carters { Watches = (_, _) => true }.SetOut();
        ActorId driver = game.Know(Carters.Driver);
        game.Game.FindsRoom = (who, near, _) => who == driver && near.Feet.X < 10 ? null : near;
        game.Play(5);
        Assert.Equal((false, 0), (game.One!.InPlay, game.Roster.Here.Count));
        game.Play(12);
        Assert.Equal((true, 3), (game.One.InPlay, game.Roster.Here.Count));
        game.Play(70);
        Assert.Equal(["40: passes the gate", "60: arrives with driver, guard-1, guard-2"], game.Told);
    }

    /// <summary>The driver dies of a wound after twenty seconds, and nobody may have seen it. Then a guard dies too.</summary>
    [Theory]
    [InlineData(2, false, "50: passes the gate", "70: arrives with guard-1, guard-2")]
    [InlineData(2, true, "60: passes the gate", "80: arrives with guard-2")]
    [InlineData(1, true, "35: stands at 28, 7")]
    [InlineData(0, false, "20: stands at 28, 0")]
    public void When_the_driver_dies_the_next_one_takes_the_reins_from_that_moment_and_the_dead_lie_where_it_was(int guards, bool guardToo, params string[] told)
    {
        foreach (string how in (string[])["never", "always", "in the middle", "asleep"])
        {
            Carters game = new Carters { Watches = Watched(how, 1) }.SetOut(guards);
            game.Wound(Carters.Driver, 20);
            // Five seconds after they took the reins, when it has come seven metres further.
            if (guardToo) game.Wound(Carters.First, 35);
            if (how == "asleep") game.Rest(90);
            else game.Play(45);
            game = game.SaveAndLoad();
            game.Play(90);
            Assert.Equal(told, game.Told);
            Lies(game, Carters.Driver, new Vector3(28, 0, 0));
            if (guardToo) Lies(game, Carters.First, new Vector3(28, .5f, -7), within: how == "never" ? .001f : 8);
        }

        static void Lies(Carters game, ActorOrigin who, Vector3 feet, float within = .1f)
        {
            ActorId dead = game.Know(who);
            Assert.Equal(Fate.Dead, game.Game.Ledger.FateOf(dead));
            Assert.True(Vector3.Distance(feet, game.Roster.Where(dead)!.Value.Feet) <= within, $"{who.Name} lies at {game.Roster.Where(dead)!.Value.Feet} and not at {feet}.");
        }
    }

    [Fact]
    public void A_gate_that_opens_before_the_reins_are_taken_again_is_asked_about_once_they_are()
    {
        Carters game = new Carters { ShutsAt = 40, OpensAt = 55 }.SetOut();
        game.Wound(Carters.Driver, 50);
        game.Play(100);
        Assert.Equal(["40: waits for the gate", "60: passes the gate", "80: arrives with guard-1, guard-2"], game.Told);
    }

    [Fact]
    public void Someone_the_game_sends_elsewhere_travels_no_further_with_it()
    {
        Carters game = new Carters { Watches = (now, _) => now > 20 }.SetOut();
        ActorId driver = game.Know(Carters.Driver), guard = game.Know(Carters.First);
        game.Play(10);
        game.Roster.Send(guard, Whereabouts.Nowhere("hired"));
        game.Play(30);
        game.Roster.Send(driver, Whereabouts.Nowhere("in a cell"));
        game.Play(100);
        Assert.Equal(["50: passes the gate", "70: arrives with guard-2"], game.Told);
        Assert.Equal((null, "in a cell"), (game.Roster.Where(guard), game.Game.Ledger.WhereaboutsOf(driver)!.Why));
    }

    /// <summary>The player lies down beside it. Nobody is awake to see it, and it is there again when they get up.</summary>
    [Fact]
    public void While_hours_pass_at_once_it_goes_on_and_is_there_when_the_player_wakes()
    {
        Carters game = new Carters { Watches = (_, _) => true, ShutsAt = 40, OpensAt = 50 }.SetOut();
        game.Play(12);
        Assert.True(game.One!.InPlay);
        game.Rest(33);
        Assert.Equal((true, 56d, new Held(Halt.Gate, "gate")), (game.One.InPlay, game.One.Body, game.One.Held));
        game.Rest(12);
        Assert.Equal((true, 65.8), (game.One.InPlay, Math.Round(game.One.Body, 6)));
        game.Rest(20);
        Assert.Equal(["40: waits for the gate", "50: passes the gate", "70: arrives with driver, guard-1, guard-2"], game.Told);
    }

    [Fact]
    public void At_another_speed_it_goes_on_from_where_it_is_and_the_same_speed_again_changes_nothing()
    {
        Carters game = new Carters().SetOut();
        game.Play(10);
        game.Journeys.SetSpeed(game.One!, Carters.Speed);
        Assert.Equal(40, game.One!.Next);
        game.Journeys.SetSpeed(game.One, 0);
        game.Play(20);
        Assert.Equal((null, 14d), (game.One.Next, Math.Round(game.One.At(20), 9)));
        game.Journeys.SetSpeed(game.One, 2.8);
        game.Play(100);
        Assert.Equal(["35: passes the gate", "45: arrives with driver, guard-1, guard-2"], game.Told);
    }

    [Fact]
    public void All_that_are_due_at_one_moment_are_settled_in_the_order_in_which_they_set_out()
    {
        Carters game = new Carters().SetOut();
        game.Journeys.SetOut("cart", RoadTests.Bent, Carters.Speed, game.Know(ActorOrigin.Seeded(Hamlet.Gate, "guard")));
        game.Play(39);
        Assert.Equal(40, game.Journeys.NextAt);
        game.Clock.Begin(Carters.Sleep, 22);
        Assert.Equal(Passing.Over, game.Clock.Pass());
        Assert.Equal(["40: passes the gate", "40: passes the gate", "60: arrives with driver, guard-1, guard-2", "60: arrives with guard"], game.Told);
        Assert.Equal((null, 0), (game.Journeys.NextAt, game.Journeys.All.Count));
    }

    /// <summary>Its road leads over a bridge, round, and back beneath it. While nobody is near, where it is can be told without any ground.</summary>
    [Fact]
    public void Far_away_a_road_that_crosses_itself_needs_no_ground()
    {
        Carters game = new(road: Looped);
        game.Game.FindsRoom = (_, _, _) => throw new InvalidOperationException("Nobody is near, so no ground is there to be asked.");
        game.SetOut();
        ActorId driver = game.Know(Carters.Driver);
        game.Play(OnTheBridge);
        Assert.Equal(new Vector3(20, 5, 0), Rounded(game.Roster.Where(driver)!.Value.Feet));
        game.Play(BeneathTheBridge);
        Assert.Equal(new Vector3(20, 0, 0), Rounded(game.Roster.Where(driver)!.Value.Feet));
        game.Play(200);
        Assert.Equal(LoopedArrival, game.Told);
    }

    /// <summary>
    /// The same road on real ground: a bridge with its top at 5.1 m, and a floor at .2 m beneath it. Somebody sees the wagon on the
    /// bridge, then nobody does, the Engine moves the scene's origin, and somebody sees it again below. Each time it stands on the
    /// floor of its own stretch before it has rolled at all, goes on along that, and arrives when it would have anyway.
    /// </summary>
    [Fact]
    public void Where_its_road_crosses_itself_it_comes_into_play_on_the_real_floor_of_its_own_stretch() => Bed.Run([], bed =>
    {
        bed.Lay(new Solid(new(-10, -1, -30), new(50, .2f, 30)), new Solid(new(-10, 4.6f, -2), new(50, 5.1f, 2)));
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Carters game = new(road: Looped);
        // Only the Engine says which floor there is. It is asked in the scene's coordinates, from a little over the road's line.
        float FloorBy(Vector3 at) => ground.FloorUnder(game.Roster.InScene("heath", at), .5f, 1) is float floor ? floor - game.Game.Offset.Y : throw new InvalidOperationException($"There is no floor by {at}.");
        game.Floor = FloorBy;
        game.Game.FindsRoom = (_, near, _) => near with { Feet = near.Feet with { Y = FloorBy(near.Feet) } };
        game.SetOut(guards: 0);
        ActorId driver = game.Know(Carters.Driver);

        game.Play(OnTheBridge);
        ComesIntoPlayAt(new(20, 5.1f, 0));
        RollsOnAt(5.1f);

        game.Watches = (_, _) => false;
        game.Step(0);
        Assert.False(game.One!.InPlay);
        Vector3 by = new(-4000, 64, 1000);
        bed.MoveOrigin(by);
        game.Game.Offset = by;

        game.Play(BeneathTheBridge);
        ComesIntoPlayAt(new(20, .2f, 0));
        RollsOnAt(.2f);
        game.Play(200);
        Assert.Equal(["85.714: arrives with driver"], game.Told);

        void ComesIntoPlayAt(Vector3 at)
        {
            int rolled = game.Rolls;
            game.Watches = (_, _) => true;
            game.Step(0);
            Assert.True(game.One!.InPlay);
            Assert.Equal(rolled, game.Rolls);
            Assert.Equal(at, Rounded(game.Roster.Where(driver)!.Value.Feet));
            Assert.Equal(at + game.Game.Offset, Rounded(game.Roster.StandingOf(driver).Feet));
        }

        void RollsOnAt(float floor)
        {
            double along = game.One!.At(game.Clock.Now);
            game.Play(game.Clock.Now + 1);
            Assert.Equal(along + Carters.Speed, game.One!.At(game.Clock.Now), 6);
            Vector3 stands = game.Roster.Where(driver)!.Value.Feet;
            Assert.Equal(floor, stands.Y, 2);
            Assert.Equal(Looped.At(along + Carters.Speed).Feet with { Y = 0 }, stands with { Y = 0 }, (one, other) => Vector3.Distance(one, other) < .01f);
        }
    });

    /// <summary>Forty metres over a bridge, down and round, and back beneath it.</summary>
    private static readonly Road Looped = new("loop", "heath", [new(0, 5, 0), new(40, 5, 0), new(40, 0, 20), new(20, 0, 20), new(20, 0, -20)]);
    private const double OnTheBridge = 20 / Carters.Speed;

    private static double BeneathTheBridge => (Looped.Length - 20) / Carters.Speed;
    private static string[] LoopedArrival => [$"{Math.Round(Looped.Length / Carters.Speed, 3)}: arrives with driver, guard-1, guard-2"];
    private static Vector3 Rounded(Vector3 at) => new(MathF.Round(at.X, 1) + 0f, MathF.Round(at.Y, 1) + 0f, MathF.Round(at.Z, 1) + 0f);

    /// <summary>A thousand on the road, fifty of them in play: a step in which none is due takes no new memory.</summary>
    [Fact]
    public void A_step_with_a_thousand_on_the_road_takes_no_new_memory()
    {
        Carters game = Thousand();
        game.Play(8);
        Assert.Equal((1000, 50), (game.Journeys.All.Count, game.Journeys.All.Count(one => one.InPlay)));
        int rolls = game.Rolls;
        Assert.Equal(0, Memory.Least(5, () => game.Journeys.Step(0, 1)));
        Assert.Equal(0, Memory.Least(5, () => game.Journeys.Step(1 / 6000d, 1)));
        Assert.True(game.Rolls - rolls >= 50, "Nobody rolled.");
    }

    /// <summary>
    /// How long a step takes with a thousand on the road. By default it only sees that this runs. To time it, on a machine that does
    /// nothing else, give RUSTY_WORLDS_TIMING the full path of a file for the figures and run this one test with -c Release.
    /// </summary>
    [Fact]
    public void The_time_of_a_step_with_a_thousand_on_the_road_can_be_measured()
    {
        string? file = Environment.GetEnvironmentVariable("RUSTY_WORLDS_TIMING");
        int steps = file is null ? 5 : 1200;
        List<string> lines = [];
        foreach (bool near in (bool[])[false, true])
        {
            Carters game = Thousand();
            if (!near) game.Watches = (_, _) => false;
            game.Play(8);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{game.Journeys.All.Count} on the road, {game.Journeys.All.Count(one => one.InPlay)} in play: journeys {Median(() => game.Journeys.Step(1e-6, 1)):0.0} µs, the clock's question {Median(() => _ = game.Journeys.NextAt):0.00} µs"));
        }
        Assert.Equal(2, lines.Count);
        if (file is not null) File.WriteAllLines(file, lines);

        double Median(Action what)
        {
            double[] took = new double[steps];
            for (int i = 0; i < steps; i++)
            {
                long from = Stopwatch.GetTimestamp();
                what();
                took[i] = Stopwatch.GetElapsedTime(from).TotalMicroseconds;
            }
            Array.Sort(took);
            return took[steps / 2];
        }
    }

    /// <summary>A thousand carts, each with a driver, that set out one after the other. The player watches the last fifty.</summary>
    private static Carters Thousand()
    {
        Carters game = new() { Watches = (_, spot) => spot.Feet.Z > 1 };
        game.Game.Kinds["carter"] = (10, new Body(Hamlet.Person));
        game.Game.Ledger.KnowHerd("carter", 1000);
        for (int i = 0; i < 1000; i++)
        {
            float side = i < 950 ? 0 : i;
            Road own = new($"road {i}", "heath", [new(0, 0, side), new(1000, 0, side)]);
            game.Journeys.SetOut($"cart {i}", own, 1 + i * .001, game.Know(ActorOrigin.Born("carter", (ulong)i)));
        }
        return game;
    }

    [Fact]
    public void A_journey_that_cannot_be_is_refused()
    {
        Carters game = new Carters().SetOut();
        ActorId driver = game.Know(Carters.Driver), guard = game.Know(ActorOrigin.Seeded(Hamlet.Gate, "guard"));
        Assert.Throws<ArgumentException>(() => game.Journeys.SetOut(Carters.Wagon, RoadTests.Bent, 1, guard));
        Assert.Throws<ArgumentException>(() => game.Journeys.SetOut("cart", RoadTests.Bent, 1, driver));
        Assert.Throws<ArgumentException>(() => game.Journeys.SetOut("cart", RoadTests.Bent, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => game.Journeys.SetOut("cart", RoadTests.Bent, double.NaN, guard));
        Assert.Throws<InvalidOperationException>(() => game.Journeys.Restore([], _ => RoadTests.Bent));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ending_a_journey_on_the_road_stops_only_that_journey_and_survives_save(bool watched)
    {
        Carters game = new Carters { Watches = (_, _) => watched }.SetOut();
        ActorId driver = game.Know(Carters.Driver), first = game.Know(Carters.First), second = game.Know(Carters.Second);
        ActorId otherDriver = game.Know(ActorOrigin.Seeded(Hamlet.Gate, "guard"));
        Journey other = game.Journeys.SetOut("other", RoadTests.Bent, Carters.Speed, otherDriver);
        Journey wagon = game.One!;

        game.Play(20);
        Assert.Equal(watched, wagon.InPlay);
        Spot? endedAt = null;
        int peopleWhenEnded = -1;
        game.OnEnded = (j, spot, _) =>
        {
            if (j == wagon) (endedAt, peopleWhenEnded) = (spot, j.People.Count);
        };

        Assert.True(game.Journeys.End(wagon));
        Assert.False(game.Journeys.End(wagon));
        Assert.DoesNotContain(wagon, game.Journeys.All);
        Assert.Null(game.One);
        Assert.Null(game.Journeys.Where(driver, game.Clock.Now));
        Assert.Equal(3, peopleWhenEnded);
        Assert.Equal(new Vector3(28, 0, 0), Rounded(endedAt!.Value.Feet));
        // Everyone on the ended journey is off DirectedBy/InCompanyOf and stands where they were.
        foreach (ActorId who in (ActorId[])[driver, first, second])
        {
            Whereabouts? where = game.Game.Ledger.WhereaboutsOf(who);
            Assert.Equal(WhereKind.At, where?.Kind);
            if (!watched) Assert.Equal(endedAt.Value, where!.Spot);
        }
        // The other journey is the exact same object and continues untouched.
        Assert.Same(other, Assert.Single(game.Journeys.All));
        Assert.Equal(40d, game.Journeys.NextAt);

        // Saving straight after does not bring the ended journey back; advancing past 40 and 60 runs only the other journey.
        game = game.SaveAndLoad();
        Assert.Null(game.One);
        Assert.Single(game.Journeys.All, one => one.Name == "other");
        game.Play(80);
        Assert.Equal(["20: stands at 28, 0", "40: passes the gate", "60: arrives with guard"], game.Told);
    }

    [Fact]
    public void Ending_a_journey_settles_what_was_due_before_now_first_and_nothing_after()
    {
        // Gate due at 40, roster advanced to 50 before End: gate settles first, then ends at 70 m (50 s) without arriving.
        Carters pastGate = new Carters().SetOut();
        pastGate.Roster.Pass(50);
        Assert.True(pastGate.Journeys.End(pastGate.One!));
        Assert.Equal(["40: passes the gate", "50: stands at 42, 28"], pastGate.Told);

        // Arrival due at 60, roster advanced to 65 before End: arrival happens first and End returns false without firing Ended.
        Carters pastArrival = new Carters().SetOut();
        pastArrival.Roster.Pass(65);
        Assert.False(pastArrival.Journeys.End(pastArrival.One!));
        Assert.Equal(["40: passes the gate", "60: arrives with driver, guard-1, guard-2"], pastArrival.Told);

        // Unseen driver died at 20, roster advanced to 35 with no guards: death settles at 20 and End does not fire Ended a second time.
        Carters driverDead = new Carters().SetOut(guards: 0);
        driverDead.Wound(Carters.Driver, 20);
        driverDead.Roster.Pass(35);
        Assert.False(driverDead.Journeys.End(driverDead.One!));
        Assert.Equal(["20: stands at 28, 0"], driverDead.Told);

        // Unseen driver died at 50 AFTER the open gate at 40, roster advanced to 55: gate settles at 40 first, then death ends at 50 (14 m past the gate).
        Carters deadAfterGate = new Carters().SetOut(guards: 0);
        deadAfterGate.Wound(Carters.Driver, 50);
        deadAfterGate.Roster.Pass(55);
        Assert.False(deadAfterGate.Journeys.End(deadAfterGate.One!));
        Assert.Equal(["40: passes the gate", "50: stands at 42, 28"], deadAfterGate.Told);

        // Unseen driver died at 65 AFTER arrival at 60, roster advanced to 70: arrival at 60 settles first and is not erased.
        Carters deadAfterArrival = new Carters().SetOut(guards: 0);
        deadAfterArrival.Wound(Carters.Driver, 65);
        deadAfterArrival.Roster.Pass(70);
        Assert.False(deadAfterArrival.Journeys.End(deadAfterArrival.One!));
        Assert.Equal(["40: passes the gate", "60: arrives with driver"], deadAfterArrival.Told);
    }

    [Fact]
    public void Ending_from_inside_way_back_reports_and_places_away_travellers_at_the_pushed_spot()
    {
        Carters game = new Carters().SetOut();
        Journey wagon = game.One!;
        ActorId driver = game.Know(Carters.Driver), first = game.Know(Carters.First), second = game.Know(Carters.Second);
        Vector3 pushed = new(0, 0, 5);
        Spot? endedAt = null;
        game.OnEnded = (j, spot, _) => { if (j == wagon) endedAt = spot; };
        game.Back = () =>
        {
            Assert.True(game.Journeys.End(wagon));
            return [];
        };

        game.Journeys.Pushed(wagon, pushed);
        Assert.Empty(game.Journeys.All);
        Assert.Equal(pushed, endedAt!.Value.Feet);
        Assert.Equal(["0: stands at 0, -5"], game.Told);
        foreach (ActorId who in (ActorId[])[driver, first, second])
            Assert.Equal(pushed, game.Game.Ledger.WhereaboutsOf(who)!.Spot!.Value.Feet);
        // Push must not have mutated Held or Next after End ran.
        Assert.Equal(Halt.NoWayBack, wagon.Held!.Kind);
        Assert.Null(wagon.Next);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ending_a_journey_from_inside_a_gate_answer_stops_it_there_without_passing_or_waiting(bool gateAnswer)
    {
        Carters game = new Carters().SetOut();
        Journey wagon = game.One!;
        game.OnGate = (j, _, _) =>
        {
            Assert.True(game.Journeys.End(j));
            return gateAnswer;
        };

        game.Play(80);
        Assert.Empty(game.Journeys.All);
        Assert.Null(wagon.Held);
        Assert.Equal(0, wagon.Passed);
        Assert.Equal(["40: stands at 28, 28"], game.Told);
    }

    [Fact]
    public void Ending_a_journey_from_inside_roll_takes_over_and_stays_in_the_way_is_safe()
    {
        // From inside Roll while in play.
        Carters inRoll = new Carters { Watches = (_, _) => true }.SetOut();
        Journey rolling = inRoll.One!;
        inRoll.Rolling = (_, _) =>
        {
            if (inRoll.Clock.Now >= 10) Assert.True(inRoll.Journeys.End(rolling));
        };
        inRoll.Play(80);
        Assert.Empty(inRoll.Journeys.All);
        Assert.Single(inRoll.Told);

        // From inside TakesOver when a driver dies.
        Carters inTakeover = new Carters().SetOut();
        Journey taking = inTakeover.One!;
        inTakeover.Wound(Carters.Driver, 20);
        inTakeover.OnTakesOver = (j, _) =>
        {
            Assert.True(inTakeover.Journeys.End(j));
            return new Takeover(j.People[0], 10);
        };
        inTakeover.Play(80);
        Assert.Empty(inTakeover.Journeys.All);
        Assert.Single(inTakeover.Told);

        // From inside StaysInTheWay when leaving play while blocked.
        Carters inStays = new Carters { Watches = (now, _) => now < 15, InTheWay = ("debris", 14) }.SetOut();
        Journey blocked = inStays.One!;
        inStays.Stays = _ =>
        {
            Assert.True(inStays.Journeys.End(blocked));
            return true;
        };
        inStays.Play(80);
        Assert.Empty(inStays.Journeys.All);
        Assert.Single(inStays.Told);
    }

    [Fact]
    public void Ending_a_journey_lets_its_driver_or_name_set_out_again_even_from_inside_ended()
    {
        Carters game = new Carters().SetOut();
        ActorId driver = game.Know(Carters.Driver);
        Journey first = game.One!;
        Journey? replacement = null;
        game.OnEnded = (j, _, _) =>
        {
            if (j == first) replacement = game.Journeys.SetOut(Carters.Wagon, RoadTests.Bent, Carters.Speed, driver);
        };

        game.Play(10);
        Assert.True(game.Journeys.End(first));
        Assert.NotNull(replacement);
        Assert.Same(replacement, game.One);
        game.Play(100);
        Assert.Equal(["10: stands at 14, 0", "50: passes the gate", "70: arrives with driver"], game.Told);
    }
}
