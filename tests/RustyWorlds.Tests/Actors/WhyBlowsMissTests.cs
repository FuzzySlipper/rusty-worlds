using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using Seen = RustyWorlds.Tests.Developing.Seen;

namespace RustyWorlds.Tests.Actors;

/// <summary>Every blow and shot that doesn't land says why, and nothing in the fight goes otherwise for that.</summary>
public sealed class WhyBlowsMissTests
{
    private const float Seconds = .05f;

    [Fact]
    public void A_swing_that_is_too_short_says_by_how_much()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 2.2f);
        LoggedStrike one = Strike(game, wolf, "cut", at: guard);
        Assert.Equal((WhyMissed.TooFar, "guard", true, false), (one.Why, one.Whom, one.WasMeant, one.Landed));
        // From the middle of the one to the skin of the other, less the reach.
        Assert.Equal(2.2f - .3f - 1.5f, one.Metres!.Value, .001f);
        Assert.Equal("wolf, sword at guard: 40 cm out of reach", $"{one}");
        Assert.Equal((new Vector3(0, .9f, 0), new Vector3(0, .9f, -1.5f), new Vector3(0, 0, -2.2f)), (one.From, one.To, one.Stood));
    }

    /// <summary>The orc that struck past the player for good stood 25 to 35 degrees off, and nobody could see it.</summary>
    [Theory]
    [InlineData(-90, "left")]
    [InlineData(90, "right")]
    public void A_swing_past_somebody_says_how_far_off_they_stood_and_on_which_side(float turned, string side)
    {
        Hamlet game = Field();
        ActorId orc = Put(game, "orc", 0), guard = Put(game, "guard", 1);
        // Whoever aims to the right has them on the left.
        float yaw = -turned * MathF.PI / 180;
        LoggedStrike one = Strike(game, orc, "cut", new(MathF.Sin(yaw), 0, -MathF.Cos(yaw)), guard);
        Assert.Equal((WhyMissed.Beside, side), (one.Why, one.Side));
        Assert.Equal(90, one.Off!.Value, .01f);
        // A swing takes in 45 degrees, and a little more for the room they take.
        Assert.Equal(45 - MathF.Asin(.3f) * 180 / MathF.PI, one.Degrees!.Value, .01f);
        Assert.Equal($"28° too far to the {side}, at 90°", one.Says);
    }

    [Fact]
    public void Whoever_steps_back_or_aside_while_it_comes_has_stepped_away()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 1.2f);
        LoggedStrike back = Strike(game, wolf, "cut", at: guard, meanwhile: () => game.Roster.Walk(guard, new(0, 0, -2.4f), 0));
        Assert.Equal((WhyMissed.SteppedAway, "stepped away, 60 cm out of reach, 1.2 m from where they stood when it began"), (back.Why, back.Says));
        game.Roster.Walk(guard, new(0, 0, -1), 0);
        LoggedStrike aside = Strike(game, wolf, "cut", at: guard, meanwhile: () => game.Roster.Walk(guard, new(1, 0, .5f), 0));
        Assert.Equal((WhyMissed.SteppedAway, "right"), (aside.Why, aside.Side));
        Assert.Equal(new Vector3(0, 0, -1), aside.StoodFirst);
        // An arrow is aimed at where they stood, and flies past.
        game.Roster.Walk(guard, new(0, 0, -10), 0);
        LoggedStrike arrow = Strike(game, wolf, "shoot", at: guard, meanwhile: () => game.Roster.Walk(guard, new(-1, 0, -10), 0));
        Assert.Equal((WhyMissed.SteppedAway, "left"), (arrow.Why, arrow.Side));
        Assert.Equal(1 - .3f - .05f, arrow.Metres!.Value, .001f);
    }

    /// <summary>What a creature of Dagger did thirty times through a wall, without a word about it.</summary>
    [Theory]
    [InlineData("cut")]
    [InlineData("shoot")]
    public void What_stands_in_between_is_named_with_where_it_was_met(string deed)
    {
        Hamlet game = Field();
        game.Walls.Add((new(-9, 0, -.8f), new(9, 3, -.6f)));
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 1.3f);
        LoggedStrike one = Strike(game, wolf, deed, at: guard);
        Assert.Equal((WhyMissed.Between, "a wall", "a wall in between"), (one.Why, one.Between, one.Says));
        Assert.Equal(-.6f, one.StoppedAt!.Value.Z, .01f);
    }

    [Fact]
    public void An_arrow_that_somebody_else_catches_names_them_and_whom_it_was_meant_for()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), child = Put(game, "child", 4), guard = Put(game, "guard", 9);
        LoggedStrike one = Strike(game, wolf, "shoot", -Vector3.UnitZ, guard);
        Assert.Equal((true, WhyMissed.Between, "child"), (one.Landed, one.Why, one.Between));
        Assert.Equal("wolf, bow at guard: hit child, 3 health, and not guard: child in between", $"{one}");
        Assert.Equal(17, game.LifeOf(guard) + game.LifeOf(child) + 5);
    }

    [Fact]
    public void An_arrow_says_how_far_beside_over_or_short_it_went()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 10);
        LoggedStrike beside = Strike(game, wolf, "shoot", new(.1f, 0, -1), guard);
        Assert.Equal((WhyMissed.Beside, "left"), (beside.Why, beside.Side));
        // By how far their middle is from the line, less the room both take.
        Assert.Equal(1 / MathF.Sqrt(1.01f) - .35f, beside.Metres!.Value, .001f);
        LoggedStrike over = Strike(game, wolf, "shoot", new(0, .2f, -1), guard);
        Assert.Equal((WhyMissed.Beside, "over"), (over.Why, over.Side));
        Assert.Equal(.9f + 2 - 1.8f - .05f, over.Metres!.Value, .001f);
        // It flies into the wall behind them, and that isn't why.
        game.Walls.Add((new(-9, 0, -14), new(9, 9, -13)));
        Assert.Equal(WhyMissed.Beside, Strike(game, wolf, "shoot", new(.1f, 0, -1), guard).Why);
        game.Walls.Clear();
        game.Attacks["shoot"] = game.Attacks["shoot"] with { Reach = 8 };
        LoggedStrike shorter = Strike(game, wolf, "shoot", at: guard);
        Assert.Equal((WhyMissed.TooFar, "1.7 m out of reach", -8), (shorter.Why, shorter.Says, MathF.Round(shorter.To.Z, 3)));
    }

    /// <summary>What only a game knows: a guard, a dodge, the dice, or somebody who is let off.</summary>
    [Theory]
    [InlineData("guarded")]
    [InlineData("dodged")]
    [InlineData("by chance")]
    [InlineData("let off")]
    public void A_game_names_its_own_reasons(string why)
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 1);
        game.Misses = _ => why;
        foreach (string deed in (string[])["cut", "shoot"])
        {
            LoggedStrike one = Strike(game, wolf, deed, at: guard);
            Assert.Equal((why, false, why), (one.Why, one.Landed, one.Says));
            Assert.Equal(new Vector3(0, 0, -1), one.Stood);
        }
        // Of a sweep that strikes one and not the other both are told.
        ActorId child = Put(game, "child", 1.4f);
        game.Misses = who => who == guard ? why : null;
        Assert.Equal($"wolf, scythe at guard: hit child, 3 health, and not guard: {why}", $"{Strike(game, wolf, "sweep", at: guard)}");
    }

    [Fact]
    public void A_friend_the_dead_the_hidden_and_whoever_is_gone_are_each_told_apart()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0, side: "wild"), other = Put(game, "guard", 1, side: "wild");
        Assert.Equal(WhyMissed.Spared, Strike(game, wolf, "cut", at: other).Why);
        Assert.Equal(WhyMissed.Spared, Strike(game, wolf, "shoot", at: other).Why);
        game.Roster.Send(other, Whereabouts.At(new Spot(Hamlet.Gate, new(30, 0, 30))));
        game.Roster.Step(game.Roster.Now);
        ActorId hidden = Put(game, "child", 1);
        game.Roster.Hide(hidden, "indoors");
        Assert.Equal(WhyMissed.OutOfSight, Strike(game, wolf, "cut", at: hidden).Why);
        game.Roster.Show(hidden);
        Assert.Equal(WhyMissed.Gone, Strike(game, wolf, "cut", at: hidden, meanwhile: () => game.Harm.Hurt(hidden, Blow.Everything("a fall"))).Why);
    }

    [Fact]
    public void A_blow_that_never_fell_says_what_became_of_whoever_struck()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 1);
        LoggedStrike slept = Strike(game, guard, "cut", Vector3.UnitZ, wolf, () => game.Roster.Sleep(guard), () => game.Roster.Wake(guard));
        Assert.Equal((WhyMissed.BrokenOff, "broken off, because they fell asleep"), (slept.Why, slept.Says));
        LoggedStrike fell = Strike(game, wolf, "cut", at: guard, meanwhile: () => game.Harm.Hurt(wolf, Blow.Everything("a fall")));
        Assert.Equal("wolf, sword at guard: broken off, because they went down first", $"{fell}");
    }

    [Fact]
    public void One_that_is_meant_for_nobody_says_who_was_nearest()
    {
        Hamlet game = Field();
        ActorId player = Put(game, "guard", 0);
        Assert.Equal((WhyMissed.Nobody, "guard, sword: nobody near"), (Strike(game, player, "cut").Why, $"{game.Log.Last[^1]}"));
        ActorId child = Put(game, "child", 2);
        LoggedStrike one = Strike(game, player, "cut");
        Assert.Equal((WhyMissed.TooFar, false, "guard, sword: nearest was child, 30 cm out of reach"), (one.Why, one.WasMeant, $"{one}"));
        Assert.Equal("guard, sword: hit child, 3 health", Text(() => game.Roster.Walk(child, new(0, 0, -1), 0)));
        // An arrow names whom it came nearest to on its way, and with nobody about what it flew into.
        game.Walls.Add((new(-9, 0, -14), new(9, 9, -13)));
        Assert.Equal("guard, bow: nearest was child, 75 cm too far to the left", $"{Strike(game, player, "shoot", new(1, 0, 0), meanwhile: () => game.Roster.Walk(child, new(5, 0, -1), 0))}");
        // One that passes everybody by far is about the wall.
        game.Roster.Walk(child, new(3, 0, -5), 0);
        Assert.Equal((WhyMissed.Between, "guard, bow: stopped by a wall"), (Strike(game, player, "shoot").Why, $"{game.Log.Last[^1]}"));

        string Text(Action before)
        {
            before();
            return $"{Strike(game, player, "cut")}";
        }
    }

    [Fact]
    public void An_arrow_over_ground_that_is_no_longer_there_says_so()
    {
        bool gone = false;
        Hamlet game = new() { Kinds = { ["wolf"] = (20, new Body(Hamlet.Person)) }, Half = spot => gone && spot.Feet.Z < -5 ? Ground.Elsewhere : Ground.Ready };
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 30);
        LoggedStrike one = Strike(game, wolf, "shoot", at: guard, meanwhile: () => gone = true);
        Assert.Equal((WhyMissed.NoGround, "guard", "it flew to where the ground isn't loaded, so nobody knows what it would have met"), (one.Why, one.Whom, one.Says));
        Assert.InRange(one.To.Z, -8, -5);
    }

    /// <summary>A long swing says how near it came at its best moment, and not at its last.</summary>
    [Fact]
    public void Of_a_swing_that_lasts_the_nearest_moment_counts()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 2.5f);
        float at = 2.5f;
        LoggedStrike one = Strike(game, wolf, "sweep", at: guard, everyStep: () => game.Roster.Walk(guard, new(0, 0, -(at += .1f)), 0));
        Assert.Equal(WhyMissed.TooFar, one.Why);
        Assert.InRange(one.Metres!.Value, .5f, .8f);
        Assert.Equal(-one.Stood!.Value.Z - .3f - 2, one.Metres.Value, .001f);
    }

    [Fact]
    public void Switched_on_in_the_middle_it_tells_of_what_is_already_under_way()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 30);
        game.Log.Switch(false);
        game.Strikes.Begin(wolf, "shoot", new(.1f, 0, -1), guard);
        for (int i = 0; i < 10; i++) game.Strikes.Step(Seconds);
        Assert.Equal(1, game.Strikes.Shots.Length);
        game.Log.Switch(true);
        for (int i = 0; i < 60; i++) game.Strikes.Step(Seconds);
        LoggedStrike one = Assert.Single(game.Log.Last);
        Assert.Equal((WhyMissed.Beside, "guard"), (one.Why, one.Whom));
        Assert.True(Vector3.Distance(one.From, new(0, .9f, 0)) < .001f, $"{one.From}");
        // Off, it forgets them, and begins to count anew.
        game.Log.Switch(false);
        Assert.Empty(game.Log.Last);
        for (int i = 0; i < StrikeLog.Most + 5; i++) Strike(game, wolf, "cut");
        Assert.Equal((StrikeLog.Most, StrikeLog.Most + 5), (game.Log.Last.Count, game.Log.Last[^1].Number));
    }

    /// <summary>The same brawl with the log and without it: who was told what, who lost how much, and where every arrow is.</summary>
    [Fact]
    public void The_fight_goes_the_same_way_whether_anybody_looks_or_not()
    {
        Assert.Equal(Lived(false), Lived(true));

        static string Lived(bool on)
        {
            Hamlet game = new() { Between = (one, other) => one == other ? Attitude.Friendly : Attitude.Hostile };
            game.Log.Switch(on);
            game.Walls.Add((new(-1, 0, -2.1f), new(.4f, 3, -2)));
            Random dice = new(7);
            List<ActorId> all = [.. Enumerable.Range(0, 8).Select(i => Put(game, i % 3 == 0 ? "captain" : "guard", i * .6f, side: i % 2 == 0 ? "red" : "blue", aside: i % 3 * .7f))];
            int asked = 0;
            game.Misses = _ => asked++ % 4 == 0 ? "dodged" : null;
            string lived = "";
            for (int step = 0; step < 400; step++)
            {
                if (step % 5 == 0)
                {
                    ActorId who = all[dice.Next(all.Count)], at = all[dice.Next(all.Count)];
                    if (game.Ledger.FateOf(who) == Fate.Alive) game.Strikes.Begin(who, (string[])["cut", "sweep", "shoot"] is var deeds ? deeds[dice.Next(3)] : "", dice.Next(3) == 0 ? new(dice.NextSingle() - .5f, 0, dice.NextSingle() - .5f) : null, dice.Next(3) == 0 ? null : at);
                    game.Roster.Walk(at, game.Roster.WalkerOf(at).Feet + new Vector3(dice.NextSingle() - .5f, 0, dice.NextSingle() - .5f), dice.NextSingle() * 6);
                }
                game.Roster.Step(game.Roster.Now + Seconds);
                game.Strikes.Step(Seconds);
                foreach (Shot shot in game.Strikes.Shots) lived += $"{shot}\n";
                lived += string.Join(' ', all.Select(who => $"{game.LifeOf(who)}")) + "\n";
            }
            if (on)
            {
                Assert.Equal(StrikeLog.Most, game.Log.Last.Count);
                Assert.All(game.Log.Last, one => Assert.True(one.Landed || one.Why.Length > 0, $"{one}"));
                Assert.All(game.Log.Last, one => Assert.NotEqual("", one.Says));
            }
            return $"{lived}{asked}\n{string.Join('\n', game.Told)}";
        }
    }

    [Fact]
    public void Off_it_makes_no_memory()
    {
        Hamlet game = Field();
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 1.9f);
        game.Log.Switch(false);
        long least = long.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            Assert.True(game.Strikes.Begin(wolf, "sweep", Vector3.UnitZ, guard));
            game.Strikes.Step(Seconds);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int step = 0; step < 20; step++) game.Strikes.Step(Seconds);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }

    [Fact]
    public void What_missed_is_drawn_where_it_was_while_it_is_on_and_in_a_world_that_stands_still_too()
    {
        Hamlet game = Field();
        game.Log.Switch(false);
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 2.2f);
        Seen seen = new(new BlowsOverlay(game.Log, game.Roster));
        seen.Draw(place: Hamlet.Gate);
        Assert.False(game.Log.IsOn);
        seen.Overlays.Switch("blows", true);
        seen.Draw(place: Hamlet.Gate);
        Assert.Empty(seen.Sets["blows"]);
        Strike(game, wolf, "cut", at: guard, on: false);
        for (int i = 0; i < 100; i++) seen.Draw(steps: 0, place: Hamlet.Gate);
        Assert.Equal(["wolf, sword at guard", "40 cm out of reach"], seen.Words("blows"));
        Assert.Contains(seen.Of("blows", Ink.Refused), one => MathF.Abs(Vector3.Distance(one.A, new(0, .9f, 0)) - 1.5f) < .001f);
        // The one before it is still there, in grey.
        Strike(game, wolf, "cut", Vector3.UnitZ, guard, on: false);
        seen.Draw(place: Hamlet.Gate);
        Assert.Equal(4, seen.Words("blows").Length);
        Assert.NotEmpty(seen.Of("blows", Ink.Quiet));
        // Whoever looks out of the guard's eyes has the words where it came from, and no body about themselves.
        int drawn = seen.Sets["blows"].Length;
        seen.Draw(place: Hamlet.Gate, at: new(0, 0, -2.2f), fromWithin: true);
        Assert.True(seen.Sets["blows"].Length < drawn);
        Assert.All(seen.Sets["blows"].Where(one => one.Shape == OverlayShape.Label), one => Assert.InRange(one.A.Z, -.01f, .01f));
        for (int i = 0; i < 300; i++) game.Strikes.Step(Seconds);
        seen.Draw(place: Hamlet.Gate);
        Assert.Empty(seen.Sets["blows"]);
        seen.Overlays.Switch("blows", false);
        Assert.False(game.Log.IsOn);
    }

    [Fact]
    public void A_page_a_line_and_data_tell_the_same_blows()
    {
        Hamlet game = Field();
        game.Log.Switch(false);
        StrikeLog? log = null;
        BlowsDebugModule commands = new(() => log);
        DeveloperPage page = EveryGamesPages.Blows(() => log);
        Assert.False(commands.List().Succeeded || commands.Data().Succeeded);
        Assert.Equal("Nobody strikes here.", (string?)Lines()[0]!["text"]);
        log = game.Log;
        Assert.Contains("overlays.on blows", commands.List().Message);
        JsonNode tick = Assert.Single(Lines())!;
        Assert.Equal((false, "overlays.on blows", "overlays.off blows"), ((bool)tick["isOn"]!, (string)tick["on"]!, (string)tick["off"]!));
        ActorId wolf = Put(game, "wolf", 0), guard = Put(game, "guard", 2.2f);
        Strike(game, wolf, "cut", at: guard);
        game.Roster.Walk(guard, new(0, 0, -1), 0);
        Strike(game, wolf, "cut", at: guard);
        // The last one is on top for whoever reads, and the first one first for a tool.
        Assert.Equal(["2  2.8 s ago  wolf, sword at guard: hit guard, 3 health", "1  5.8 s ago  wolf, sword at guard: 40 cm out of reach"], commands.List().Message.Split('\n'));
        Assert.Equal(["2. wolf, sword at guard", "1. wolf, sword at guard"], Lines().Where(line => (string)line!["kind"]! == "row").Select(line => (string)line!["text"]!));
        JsonArray blows = JsonNode.Parse(commands.Data().Message)!["blows"]!.AsArray();
        Assert.Equal((false, "too far", .4), ((bool)blows[0]!["landed"]!, (string)blows[0]!["why"]!, (double)blows[0]!["metres"]!));
        Assert.Equal((true, null, 3), ((bool)blows[1]!["landed"]!, (string?)blows[1]!["why"], (double)blows[1]!["struck"]![0]!["harm"]!));

        JsonArray Lines() => JsonNode.Parse(new MenuDebugModule(() => [page]).Data("blows").Message)!["lines"]!.AsArray();
    }

    private static Hamlet Field() => new() { Kinds = { ["wolf"] = (20, new Body(Hamlet.Person)), ["orc"] = (20, new Body(Hamlet.Person)) } };

    private static ActorId Put(Hamlet game, string kind, float ahead, string? side = null, float aside = 0)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, new Vector3(aside, 0, -ahead)));
        game.Roster.Step(game.Roster.Now);
        game.Names[who] = kind;
        if (side is not null && game.Roster.TryGet(who, out Actor? actor)) actor.Add(new Side(side));
        return who;
    }

    /// <summary>One blow from its beginning until long after it, and what the log has of it.</summary>
    /// <param name="meanwhile">What happens once it has begun.</param>
    /// <param name="after">What happens a moment later.</param>
    /// <param name="everyStep">What happens before each step.</param>
    /// <param name="on">Whether to switch the log on for it.</param>
    private static LoggedStrike Strike(Hamlet game, ActorId who, string deed, Vector3? aim = null, ActorId? at = null, Action? meanwhile = null, Action? after = null, Action? everyStep = null, bool on = true)
    {
        if (on) game.Log.Switch(true);
        long number = game.Log.Last.LastOrDefault()?.Number ?? 0;
        Assert.True(game.Strikes.Begin(who, deed, aim, at));
        meanwhile?.Invoke();
        for (int i = 0; i < 60; i++)
        {
            if (i == 2) after?.Invoke();
            everyStep?.Invoke();
            game.Roster.Step(game.Roster.Now + Seconds);
            game.Strikes.Step(Seconds);
        }
        LoggedStrike one = game.Log.Last[^1];
        Assert.Equal(number + 1, one.Number);
        return one;
    }
}
