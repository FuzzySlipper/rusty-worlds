using System.Numerics;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Asked = RustyWorlds.Playing.Asked;
using Xunit;
using GuardedBlow = RustyWorlds.Actors.GuardedBlow;

namespace Crossroads.Tests.Ring;

/// <summary>Who may hurt you next, whom you know about, and shots (docs/fighting.md, "Whose turn it is").</summary>
public sealed class PressureTests
{
    private const float Step = 1f / 60;
    private static readonly Vector3 Toward = -Vector3.UnitZ, Away = Vector3.UnitZ;

    public static TheoryData<string, string, string> Several => new()
    {
        { RingValues.Sword, RingValues.Sword, RingValues.Alone },
        { RingValues.Sword, RingValues.Archer, RingValues.Alone },
        { RingValues.Sword, RingValues.Axe, RingValues.Archer },
        { RingValues.Archer, RingValues.Gunner, RingValues.Alone },
    };

    /// <summary>It mustn't pay to look away, down or round and round. Whoever faces them guards and strikes back. At the floor one can still guard, but hits nobody.</summary>
    [Theory]
    [MemberData(nameof(Several))]
    public void Whoever_faces_them_fares_best(string one, string two, string three)
    {
        foreach (string like in RingValues.Pressures.Keys)
        {
            RingValues values = With(one, two, three, like);
            List<MadeUp.Faring> all = MadeUp.Looking(values, "fight", seconds: 90);
            // Against shots alone a guard does nothing, and looking away gets nobody more either.
            if (values.Foe.Kind.Shoots) Assert.All(all.Skip(1), other => Assert.True(other.Took >= all[0].Took * .85f, $"{like}: {MadeUp.Say(all)}"));
            else Assert.All(all.Skip(1), other => Assert.True((other.Looks == "floor" ? all[0].Took <= other.Took * 1.25f : all[0].Took < other.Took) && all[0].Dealt > other.Dealt, $"{like}: {MadeUp.Say(all)}"));
        }
    }

    /// <summary>Whoever only steps aside can do that by ear as well, but looking away gets them nothing: no more than half a blow a minute.</summary>
    [Theory]
    [MemberData(nameof(Several))]
    public void Stepping_aside_is_no_easier_for_whoever_looks_away(string one, string two, string three)
    {
        foreach (string like in RingValues.Pressures.Keys)
        {
            List<MadeUp.Faring> all = MadeUp.Looking(With(one, two, three, like), "step", seconds: 90);
            Assert.All(all.Skip(1), other => Assert.True(all[0].Took <= other.Took + 5, $"{like}: {MadeUp.Say(all)}"));
        }
    }

    /// <summary>Where somebody looks who only stands there decides who comes next, and not how much comes.</summary>
    [Theory]
    [MemberData(nameof(Several))]
    public void Looking_away_gets_nobody_less(string one, string two, string three)
    {
        foreach (string like in RingValues.Pressures.Keys)
        {
            List<MadeUp.Faring> all = MadeUp.Looking(With(one, two, three, like), "stand", seconds: 90);
            Assert.All(all.Skip(1), other => Assert.True(other.Took >= all[0].Took * .85f, $"{like}: {MadeUp.Say(all)}"));
        }
    }

    /// <summary>The first pair of the page: an archer, seen or not, misses with his first shot and may hit with his second.</summary>
    [Fact]
    public void An_archer_whom_you_see_and_one_whom_you_do_not_miss_alike()
    {
        foreach (Vector3 looks in (Vector3[])[Toward, Away])
        {
            RingFight fight = Begins(RingValues.Archer);
            List<Seen> shots = Shots(fight, 2, looks);
            Assert.Equal([Aimed.First, null], shots.Select(shot => shot.Shot!.Spared));
            Assert.Equal([Came.Missed, Came.Shot], shots.Select(shot => shot.Came));
        }
    }

    /// <summary>His first is the first that he looses. One that you broke off isn't it.</summary>
    [Fact]
    public void A_shot_that_you_broke_off_was_not_his_first()
    {
        RingFight fight = Begins(RingValues.Archer);
        Fighter he = fight.Foes[0];
        while (he.UnderWay is not { Shot: not null }) Goes(fight, Toward);
        fight.Strays(he, he, Away);
        Assert.Equal(Came.BrokenOff, he.Last!.Came);
        Assert.Equal(Aimed.First, Shots(fight, 1, Toward)[0].Shot!.Spared);
    }

    /// <summary>The second pair: in a pause a swordsman begins at the same moment, seen or not. Unseen his blow falls later by what he holds longer, and the one after it comes no later.</summary>
    [Fact]
    public void A_swordsman_strikes_in_a_pause_whether_you_see_him_or_not()
    {
        (List<Seen> seen, float after) = Blows(Toward);
        (List<Seen> unseen, float still) = Blows(Away);
        Assert.True(after > 3 && still > 3, $"The pause was nearly over: {after} and {still} s");
        Assert.Equal(seen[0].Started, unseen[0].Started, .001);
        Assert.Equal(seen[0].Foe.HitsAt + .25f, unseen[0].Foe.HitsAt, .001f);
        Assert.Equal(seen[1].Started, unseen[1].Started, .02);

        static (List<Seen>, float Left) Blows(Vector3 looks)
        {
            RingFight fight = Begins(RingValues.Sword);
            fight.Pressure.Hurt(.3f);
            Assert.Equal(6, fight.Pressure.Left);
            List<Seen> all = [];
            float left = 0;
            while (all.Count < 2)
            {
                Goes(fight, looks);
                if (fight.Foes[0].UnderWay is not { } now || all.Contains(now)) continue;
                if (all.Count == 0) left = fight.Pressure.Left;
                all.Add(now);
            }
            return (all, left);
        }
    }

    [Fact]
    public void A_bigger_hit_gives_a_longer_pause_and_in_it_shots_miss()
    {
        foreach ((string who, float pause) in ((string, float)[])[(RingValues.Archer, 2), (RingValues.Gunner, 6)])
        {
            RingFight fight = Begins(who, values => Slide(values, "waits", 0, who));
            Seen hit = Shots(fight, 2, Toward)[1];
            Assert.Equal(Came.Shot, hit.Came);
            Assert.InRange(fight.Pressure.Left, pause - 2 * Step, pause);
            while (fight.Pressure.Left > 0)
            {
                Goes(fight, Toward);
                if (fight.Foes[0].UnderWay is { Shot: { } aimed } now && now.Number > hit.Number && fight.Clock - now.Started - now.Committed < Step) Assert.Equal("you had just been hit", aimed.Spared);
            }
        }
    }

    /// <summary>What you stop or get away from gives no pause.</summary>
    [Fact]
    public void A_blow_that_you_stopped_gives_no_pause()
    {
        RingFight fight = Begins(RingValues.Sword);
        fight.Yours.Asks(true);
        while (fight.Stopped == 0) Goes(fight, Toward);
        Assert.Equal((0f, 0), (fight.Pressure.Left, fight.Struck));
    }

    [Fact]
    public void You_know_about_whom_you_saw_for_a_while_and_up_and_down_do_not_count()
    {
        RingFight fight = Begins(RingValues.Sword);
        Fighter he = fight.Foes[0];
        Assert.False(fight.Knows(he));
        Looks(new(0, -5, -1), 1);
        Assert.True(fight.Knows(he));
        // Past 45 degrees he isn't in the picture any more, however wide it is.
        Looks(new(1.05f, 0, -1), 290);
        Assert.True(fight.Knows(he));
        Looks(new(1.05f, 0, -1), 20);
        Assert.False(fight.Knows(he));
        // Looking round takes no time, so it goes for a world that waits as well.
        fight.LooksAt(Toward);
        Assert.True(fight.Knows(he));

        // He is held where he can't strike, or you would hear him.
        void Looks(Vector3 way, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                he.Stand(new(0, 0, -6), MathF.PI);
                Goes(fight, Vector3.Normalize(way));
            }
        }
    }

    /// <summary>With one turn for three of them, whoever you don't know about lets those go first whom you do, but not for ever. In a tactical game nobody lets anybody.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whoever_you_do_not_know_about_goes_last_but_not_never(bool last)
    {
        RingValues values = With(RingValues.Sword, RingValues.Sword, RingValues.Axe, "adventurous");
        values.Press(values.Pressure with { AtOnce = 1, UnknownLast = last });
        // Two are soon ready again, so that one of them always wants the one turn, and the third waits three seconds as it is.
        foreach ((string name, float to) in ((string, float)[])[("waitsLonger", 0), ("waits", .5f), ("recovery", .1f)]) Slide(values, name, to);
        foreach ((string name, float to) in ((string, float)[])[("waitsLonger", 0), ("waits", 3)]) Slide(values, name, to, RingValues.Axe);
        RingFight fight = new(values, null);
        fight.Begin(new(0, 0, -2.4f), default);
        Fighter unknown = fight.Foes[2];
        List<float> waited = [];
        float wants = 0;
        for (int i = 0; i < 60 * 120; i++)
        {
            // Whatever you see and hear, here it is said whom you know about.
            foreach (Fighter foe in fight.Foes) foe.Threat.State = foe.Threat.State with { SinceKnown = foe == unknown ? 100 : 0 };
            bool another = fight.Foes.Any(foe => foe != unknown && foe.Threat.WantsTurn), was = unknown.UnderWay is null;
            wants = unknown.Threat.WantsTurn ? wants + Step : 0;
            float so = wants;
            Goes(fight, Toward);
            if (was && unknown.UnderWay is not null && another) waited.Add(so);
        }
        Assert.NotEmpty(waited);
        if (last) Assert.All(waited, one => Assert.InRange(one, 2.8f, 5.2f));
        else Assert.All(waited, one => Assert.InRange(one, 0, 1.5f));
    }

    [Fact]
    public void No_more_strike_at_once_than_the_game_says()
    {
        foreach (int atOnce in (int[])[1, 2, 3])
        {
            RingValues values = With(RingValues.Sword, RingValues.Axe, RingValues.Rat, "adventurous");
            values.Press(values.Pressure with { AtOnce = atOnce });
            foreach (string who in RingValues.Enemies) Slide(values, "waits", 0, who);
            RingFight fight = new(values, null);
            fight.Begin(new(0, 0, -2.4f), default);
            int most = 0;
            for (int i = 0; i < 60 * 40; i++)
            {
                Goes(fight, Toward);
                most = Math.Max(most, fight.Foes.Count(foe => foe.UnderWay is not null));
            }
            Assert.Equal(atOnce, most);
        }
    }

    /// <summary>One that is meant to miss is aimed where you see it, on the side that you go away from, and doesn't touch whoever goes on as they did.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void A_shot_that_is_meant_to_miss_misses_whoever_goes_on(int side)
    {
        for (uint dice = 1; dice < 20; dice++)
        {
            foreach (Vector3 looks in (Vector3[])[Toward, Away])
            {
                RingFight fight = Begins(RingValues.Archer, dice: dice);
                Vector3 you = default;
                while (fight.Last is null or { Came: Came.UnderWay })
                {
                    you.X += side * 4 * Step;
                    fight.Step(Step, you, you + Vector3.UnitY * 1.6f, looks);
                }
                Seen shot = fight.Last;
                Assert.Equal((Aimed.First, Came.Missed), (shot.Shot!.Spared, shot.Came));
                Assert.InRange(shot.Gap, .05f, 1.6f);
                float beside = shot.Shot.Aim.X - shot.Shot.Going.X;
                if (side != 0) Assert.True(beside * side < 0, $"{beside} while you go {side}");
                // From behind it never strikes the ground at your back, where you wouldn't see it.
                if (looks == Away) Assert.True(shot.Shot.Aim.Y > 1);
            }
        }
    }

    /// <summary>But it flies as it flies: whoever walks into it is hit, and gets the pause.</summary>
    [Fact]
    public void Whoever_runs_into_a_shot_that_was_meant_to_miss_is_hit()
    {
        RingFight fight = Begins(RingValues.Archer);
        while (fight.Shots.Count == 0) Goes(fight, Away);
        Shot shot = fight.Shots[0];
        Vector3 there = shot.Seen.Shot!.Aim with { Y = 0 };
        Vector3 you = fight.You;
        while (shot.Flies)
        {
            you = Vector3.Lerp(you, there, MathF.Min(1, 6 * Step / MathF.Max(.001f, Vector3.Distance(there, you))));
            fight.Step(Step, you, you + Vector3.UnitY * 1.6f, Away);
        }
        Assert.Equal(Came.Shot, shot.Seen.Came);
        Assert.Contains("but you ran into it", shot.Seen.Says, StringComparison.Ordinal);
        Assert.True(fight.Pressure.Left > 1.9f);
    }

    /// <summary>Nothing follows you once he has settled where it goes. Even from a gun one gets away by turning while he is about to fire.</summary>
    [Theory]
    [InlineData(RingValues.Archer)]
    [InlineData(RingValues.Gunner)]
    public void A_shot_that_is_meant_to_hit_does_not_follow_you(string who)
    {
        RingFight stands = Begins(who, Tactical), goes = Begins(who, Tactical);
        Assert.Equal(Came.Shot, Shots(stands, 1, Toward)[0].Came);
        Vector3 you = default;
        while (goes.Last is null or { Came: Came.UnderWay })
        {
            // A quarter of a second after he has settled it.
            if (goes.Foes[0].Last is { Committed: double at } now && goes.Clock - now.Started > at + MadeUp.Reacts) you.X += 4 * Step;
            goes.Step(Step, you, you + Vector3.UnitY * 1.6f, Toward);
        }
        Assert.Equal((Came.Missed, (string?)null), (goes.Last.Came, goes.Last.Shot!.Spared));

        static void Tactical(RingValues values) => values.Press(RingValues.Pressures["tactical"]);
    }

    /// <summary>And one who goes on evenly is where it was aimed.</summary>
    [Fact]
    public void Whoever_goes_on_as_they_did_is_hit()
    {
        RingFight fight = Begins(RingValues.Archer, values => values.Press(RingValues.Pressures["tactical"]));
        Vector3 you = default;
        while (fight.Last is null or { Came: Came.UnderWay })
        {
            you.X += 3 * Step;
            fight.Step(Step, you, you + Vector3.UnitY * 1.6f, Toward);
        }
        Assert.Equal(Came.Shot, fight.Last.Came);
    }

    /// <summary>From up close a miss would look silly. There he aims twice as long the first time, and in a pause until it is over.</summary>
    [Fact]
    public void Nobody_misses_on_purpose_from_up_close()
    {
        RingFight fight = Begins(RingValues.Archer, values => Slide(values, "threatens", 3, RingValues.Archer));
        List<Seen> shots = Shots(fight, 3, Toward);
        Assert.All(shots, shot => Assert.Equal((Came.Shot, (string?)null), (shot.Came, shot.Shot!.Spared)));
        FoeValues his = shots[0].Foe;
        Assert.Equal(his.HitsAt + his.CommitsAt, shots[0].Ended, .12);
        // And that counts as his first.
        Assert.True(fight.Foes[0].Threat.HasShot);
    }

    /// <summary>Of those who are settled at the same time only one is meant to hit you.</summary>
    [Fact]
    public void Of_a_volley_one_may_hit()
    {
        RingValues values = With(RingValues.Gunner, RingValues.Gunner, RingValues.Gunner, "tactical");
        Slide(values, "waitsLonger", 0, RingValues.Gunner);
        RingFight fight = new(values, null);
        fight.Begin(new(0, 0, -8), default);
        HashSet<Seen> all = [];
        for (int i = 0; i < 60 * 60; i++)
        {
            Goes(fight, Toward);
            foreach (Shot shot in fight.Shots) all.Add(shot.Seen);
            int meant = fight.Foes.Count(foe => foe.UnderWay?.Shot is { Spared: null }) + fight.Shots.Count(shot => shot.HurtsIn is not null);
            Assert.InRange(meant, 0, 1);
        }
        Assert.Contains(all, shot => shot.Shot!.Spared is null);
        Assert.Contains(all, shot => shot.Shot!.Spared is not null);
    }

    /// <summary>He doesn't shoot while another of them stands in the line, and hits one who runs into it.</summary>
    [Fact]
    public void Whoever_of_them_is_in_the_way_is_hit()
    {
        RingFight fight = Begins(RingValues.Archer, values => { values.Joined(RingValues.InFront); values.JoinedBy(RingValues.Fists); });
        (Fighter archer, Fighter other) = (fight.Foes[0], fight.Foes[1]);
        other.Stand(new(0, 0, -4), 0);
        Goes(fight, Toward);
        Assert.NotNull(fight.InLine(archer));
        // Out of his way until he has loosed, and then right before it.
        while (fight.Shots.Count == 0)
        {
            other.Stand(new(3, 0, 3), 0);
            Goes(fight, Toward);
        }
        Shot shot = fight.Shots[0];
        while (shot.Flies)
        {
            other.Stand((shot.At + shot.Way * .7f) with { Y = 0 }, 0);
            Goes(fight, Toward);
        }
        Assert.Equal(Came.AnotherOne, shot.Seen.Came);
        Assert.Equal(1, other.Bore);
        Assert.Equal(0, fight.Pressure.Left);
    }

    /// <summary>In a real room a shot gets all the way to you, from any side, and what is solid stops it.</summary>
    [Fact]
    public void A_shot_flies_through_the_room_and_ends_at_a_wall() => Loaded.Play("ring", stage =>
    {
        RingScene scene = (RingScene)stage.Scene;
        scene.Values.Reset();
        scene.Values.Choose(RingValues.Archer);
        scene.Values.Press(RingValues.Pressures["tactical"]);
        RingFight fight = new(scene.Values, scene.Ground.Barriers);
        Vector3 you = new(1.3f, 0, 4);
        fight.Begin(new(-2.1f, 0, -3.2f), you);
        while (fight.Struck + fight.Missed == 0) fight.Step(Step, you, you + Vector3.UnitY * 1.6f, Toward);
        Shot shot = fight.Shots[0];
        Assert.Equal(Came.Shot, shot.Seen.Came);
        // The post stands at -3.5, 1, and is half a metre thick.
        Shot other = new(fight, shot.By, shot.Seen, new(-3.5f, 1.2f, -4), Away, 35);
        while (other.Flies) other.Step(Step);
        Assert.Equal(.75f, other.At.Z, .05f);
    });

    /// <summary>A guard doesn't stop a shot, but a game can say that something does, as a shield an arrow and not a ball.</summary>
    [Theory]
    [InlineData(RingValues.Archer, false)]
    [InlineData(RingValues.Archer, true)]
    [InlineData(RingValues.Gunner, true)]
    public void What_a_guard_does_to_a_shot_is_the_games_to_say(string who, bool shield)
    {
        GuardRules rules = shield ? new() { Meets = static (ref GuardedBlow blow, ref Exchange of) => { if (of.With == Held.Bow) blow.Stops = 1; } } : GuardRules.Usual;
        RingFight fight = Begins(who, values => values.Press(RingValues.Pressures["tactical"]), rules: rules);
        fight.Yours.Asks(true);
        Seen shot = Shots(fight, 1, Toward)[0];
        bool stops = shield && who == RingValues.Archer;
        Assert.Equal(stops ? Came.Stopped : Came.Shot, shot.Came);
        Assert.Equal(stops ? 0 : 1, fight.Struck);
        if (!stops) Assert.EndsWith("Your guard was up, but it doesn't stop that.", shot.Says, StringComparison.Ordinal);
    }

    /// <summary>The same steps give the same fight, with everything that flies.</summary>
    [Fact]
    public void The_same_fight_goes_the_same_way()
    {
        Assert.Equal(Everything(), Everything());

        static string Everything()
        {
            RingFight fight = new(With(RingValues.Sword, RingValues.Archer, RingValues.Gunner, "adventurous"), null);
            fight.Begin(new(0, 0, -2.4f), default);
            for (int i = 0; i < 1500; i++) Goes(fight, Toward);
            Assert.True(fight.Struck > 0);
            return fight.Everything;
        }
    }

    /// <summary>
    /// In a world that waits, looking round tells you who is there while an arrow hangs in the air and the pause stands still. Whatever comes
    /// after that is the same as in a world that runs, at the same moment of it.
    /// </summary>
    [Fact]
    public void It_is_the_same_whether_the_world_runs_or_waits()
    {
        string[] all = new string[2];
        // What was done, and before which step.
        List<(int Step, bool Turns)> done = [];
        int steps = 0;
        foreach (bool waits in (bool[])[true, false])
            Loaded.Play("ring", stage =>
            {
                RingScene scene = (RingScene)stage.Scene;
                RingValues values = scene.Values;
                values.Reset();
                values.Choose(RingValues.Archer);
                // A slow arrow, a long pause and a short memory, so that all three can be seen at once.
                Slide(values, "flies", 5);
                Slide(values, "waits", 0);
                Slide(values, "pause", 6, RingValues.Ring);
                Slide(values, "knows", .5f, RingValues.Ring);
                stage.Play.Waits = waits;
                Turns(stage);
                if (waits) Waits(stage, scene.Fight);
                else
                {
                    for (int i = 0; i < steps; i++)
                    {
                        foreach ((_, bool turns) in done.Where(one => one.Step == i)) Does(stage, turns);
                        Assert.True(stage.Step(default, Step));
                    }
                }
                all[waits ? 0 : 1] = scene.Fight.Everything;
            });
        Assert.Equal(all[0], all[1]);

        void Waits(Stage stage, RingFight fight)
        {
            Fighter he = fight.Foes[0];
            for (int turned = -1; turned < 0 || steps < turned + 400;)
            {
                if (stage.Step(default, Step))
                {
                    Assert.True(++steps < 60 * 60, "It never came to that.");
                    continue;
                }
                // Now the world waits for you.
                if (turned < 0 && fight.Pressure.Left > 0 && !fight.Knows(he) && fight.Shots.FirstOrDefault(one => one.Flies) is { } shot)
                {
                    (double clock, float pause, Vector3 at) = (fight.Clock, fight.Pressure.Left, shot.At);
                    Turns(stage);
                    done.Add((turned = steps, true));
                    for (int i = 0; i < 60; i++) Assert.False(stage.Step(default, Step));
                    Assert.True(fight.Knows(he));
                    Assert.Equal((clock, pause, at), (fight.Clock, fight.Pressure.Left, shot.At));
                }
                Does(stage, turns: false);
                done.Add((steps, false));
            }
        }

        static void Does(Stage stage, bool turns)
        {
            if (turns) Turns(stage);
            else Assert.Null(stage.Ask(Asked.Read("guard .5")!.Value));
        }

        static void Turns(Stage stage)
        {
            stage.Player.LookBy(180, 0);
            stage.Hold(default);
        }
    }

    /// <summary>The look from above has its place below what the scene says, so that says only what isn't in it, and names no key that does nothing meanwhile.</summary>
    [Fact]
    public void While_you_look_from_above_it_says_less() => Loaded.Play("ring", stage =>
    {
        RingFight fight = ((RingScene)stage.Scene).Fight;
        for (int i = 0; fight.Last is null or { Came: Came.UnderWay }; i++)
        {
            Assert.True(i < 60 * 60);
            stage.Step(default, Step);
        }
        string lines = fight.Last!.Lines;
        Assert.Contains(lines, stage.Notice);
        Assert.DoesNotContain("guards while you hold it", stage.Notice);
        Assert.Contains("guards while you hold it", stage.SceneHelp);
        Assert.Null(stage.Ask(Asked.Read("what-counted")!.Value));
        Assert.DoesNotContain(lines, stage.Notice);
        Assert.DoesNotContain("guards while you hold it", stage.SceneHelp);
        Assert.Contains("goes on", stage.SceneHelp);
    });

    /// <summary>What it says of one enemy and of two is of one and of two, although a third is chosen.</summary>
    [Fact]
    public void A_third_enemy_is_not_in_what_the_made_up_player_says_of_one_and_two()
    {
        RingValues two = With(RingValues.Sword, RingValues.Sword, RingValues.Alone, "adventurous"), three = With(RingValues.Sword, RingValues.Sword, RingValues.Rat, "adventurous");
        List<MadeUp.Guarding> guards = MadeUp.Guards(three, 20);
        Assert.Equal([1, 2], guards.Select(one => one.Foes).Distinct());
        Assert.Equal(MadeUp.Guards(two, 20), guards);
        Assert.Equal(MadeUp.All(two, 3), MadeUp.All(three, 3));
    }

    private static RingValues With(string one, string two, string three, string like)
    {
        RingValues values = new();
        values.Choose(one);
        foreach (string who in (string[])[RingValues.Sword, RingValues.Axe]) foreach (string name in (string[])["guard.often", "guard.against"]) Slide(values, name, 0, who);
        if (two != RingValues.Alone) (_, _) = (values.Joined(RingValues.InFront), values.JoinedBy(two));
        // The third comes at your back.
        if (three != RingValues.Alone) (_, _) = (values.Thirds(RingValues.Behind), values.ThirdBy(three));
        values.Press(RingValues.Pressures[like]);
        return values;
    }

    private static RingFight Begins(string who, Action<RingValues>? also = null, uint dice = 1, GuardRules? rules = null)
    {
        RingValues values = With(who, RingValues.Alone, RingValues.Alone, "adventurous");
        also?.Invoke(values);
        RingFight fight = new(values, null, dice) { Rules = rules ?? GuardRules.Usual };
        fight.Begin(new(0, 0, -values.Foe.Threatens), default);
        return fight;
    }

    private static void Slide(RingValues values, string name, float to, string? owner = null) => values.Set(RingValues.All.First(dial => dial.Owner == (owner ?? values.Who) && dial.Name == name), to);
    private static void Goes(RingFight fight, Vector3 looks) => fight.Step(Step, default, Vector3.UnitY * 1.6f, looks);

    /// <summary>The next so many shots, once they have come to their end.</summary>
    private static List<Seen> Shots(RingFight fight, int many, Vector3 looks)
    {
        List<Seen> all = [];
        for (int i = 0; all.Count < many; i++)
        {
            Assert.True(i < 60 * 60, "Nobody shot.");
            Goes(fight, looks);
            if (fight.Last is { Blow: Blow.Shot } last && last.Came is not (Came.UnderWay or Came.BrokenOff) && !all.Contains(last)) all.Add(last);
        }
        return all;
    }
}
