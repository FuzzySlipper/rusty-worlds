using System.Text.Json;
using Crossroads.Battles;
using static Crossroads.Battles.BattleGround;

namespace Crossroads.Tests.Battles;

/// <summary>A whole battle between two sides who know only what reaches them, with and without the player (#13234).</summary>
public sealed class BattleTests
{
    private static Battle Fought(BattleGround ground, ulong seed, MadeUp? player = null, YourPart? part = null)
    {
        Battle battle = new(ground, seed, part);
        if (player is null) battle.RunTo(); else player.Play(battle);
        return battle;
    }

    private static MadeUp Player(string name) => Array.Find(MadeUp.All, one => one.Name == name)!;
    private static BattleGround Of(bool field, Odds odds = Odds.Even) => field ? BattleGround.Field(odds) : Bridge(odds);

    [Theory, InlineData(false), InlineData(true)]
    public void However_the_time_is_cut_it_is_the_same_battle(bool field)
    {
        string whole = Fought(Of(field), 5).AsStory();
        Battle cut = new(Of(field), 5);
        for (double at = cut.Now; cut.Won is null; at += 7.3) cut.RunTo(at);
        Assert.Equal(whole, cut.AsStory());
    }

    /// <summary>Whoever only watches changes nothing, and whoever walks away changes nothing more from there on that they hadn't changed before.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void Whoever_only_watches_changes_nothing(bool field)
    {
        for (ulong seed = 1; seed <= 5; seed++) Assert.Equal(Fought(Of(field), seed).AsStory(), Fought(Of(field), seed, Player("stands about")).AsStory());
    }

    [Theory, InlineData(false), InlineData(true)]
    public void At_every_moment_each_soldier_stands_or_has_fallen_and_nobody_is_in_two_places(bool field)
    {
        Battle battle = new(Of(field), 3);
        while (battle.NextAt is double next)
        {
            battle.Happen(next);
            foreach (Unit unit in battle.Units)
            {
                Assert.Equal(unit.Company.Full, unit.Company.Strength + unit.Company.Fallen.Select(one => one.Number).Distinct().Count());
                Assert.True(unit.At == "" == unit.Stage is Stage.Camp or Stage.Back or Stage.Runs or Stage.Away, $"{unit.Name} {unit.Stage} {unit.At}");
                Assert.InRange(unit.Company.Heart, 0, 1);
            }
            foreach (Stretch one in battle.Ground.Stretches)
                foreach (int side in (int[])[0, 1])
                    Assert.True(battle.Units.Count(unit => unit.Side == side && unit.At == one.Name && unit.Fights) <= one.Room, $"{one.Name} at {battle.Now}");
        }
    }

    /// <summary>What a leader knows of a stretch was so when somebody saw it, and it took the runner time to bring it.</summary>
    [Fact]
    public void Whoever_leads_knows_the_ford_only_from_runners()
    {
        Battle battle = new(Bridge(Odds.Even), 1);
        List<double> late = [];
        double seen = battle.Now;
        while (battle.NextAt is double next)
        {
            battle.Happen(next);
            Report known = battle.Minds[1].Knows["the ford"];
            if (known.Seen == seen) continue;
            seen = known.Seen;
            late.Add(battle.Now - known.Seen);
        }
        Assert.NotEmpty(late);
        Assert.All(late, one => Assert.InRange(one, 60, 400));
    }

    [Fact]
    public void While_the_player_lies_on_their_road_no_order_gets_through()
    {
        Battle battle = new(Bridge(Odds.Even), 4);
        battle.You.Comes();
        Assert.Null(battle.You.Goes("their road"));
        battle.RunTo(battle.Now + 900);
        Assert.Null(battle.You.Does(Deed.Runner));
        battle.RunTo(battle.Now + 60);
        double from = battle.Now;
        Assert.True(battle.You.StopsRunnersUntil > from + 600);
        battle.RunTo(battle.You.StopsRunnersUntil - 1);
        // Whoever was on the way already gets there.
        Assert.DoesNotContain(battle.Story, line => line.At > from + 200 && line.Side == 1 && line.Kind is "order" && line.Says.Contains("set out"));
    }

    [Fact]
    public void Nobody_gets_through_where_the_wall_came_down()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            Battle battle = Fought(Bridge(Odds.Weak), seed, Player("the lane"));
            double fell = battle.Story.First(line => line.Kind == "deed").At;
            Assert.DoesNotContain(battle.Story, line => line.At > fell && line.Side == 1 && line.Where == "the lane" && line.Says.Contains(" have the lane"));
        }
    }

    [Fact]
    public void The_player_sees_only_what_is_where_they_stand()
    {
        Battle battle = new(Bridge(Odds.Even), 2);
        battle.You.Comes("the lane");
        battle.RunTo();
        // Nothing happens at the lane for a long time, and from elsewhere they hear shots and shouts and no more.
        Noticed[] early = [.. battle.You.Noticed.Where(one => one.At < battle.Ground.Begin + 1800).Skip(1)];
        Assert.NotEmpty(early);
        Assert.All(early, one => Assert.Matches("^There is (shooting|shouting) from the (bridge|ford)\\.$", one.Says));
        Assert.DoesNotContain(battle.You.Noticed, one => one.Says.Contains("decides"));
    }

    /// <summary>At night both go back. The lightly hurt are there again in the morning, and the dead aren't.</summary>
    [Fact]
    public void A_night_lies_between_the_two_days()
    {
        Battle battle = Enumerable.Range(1, 20).Select(seed => Fought(BattleGround.Field(Odds.Even), (ulong)seed)).First(one => one.Day == 2);
        double evening = battle.Ground.Evening, morning = 86400 + battle.Ground.Begin;
        Assert.DoesNotContain(battle.Story, line => line.At > evening && line.At < morning);
        Assert.Contains(battle.Story, line => line.At >= morning && line.Kind == "volley");
        Assert.DoesNotContain(battle.Units.SelectMany(unit => unit.Company.Fallen), one => one.At < evening && one.How is Gone.LightlyHurt);
        Assert.Contains(battle.Units.SelectMany(unit => unit.Company.Fallen), one => one.At < evening && one.How is Gone.Dead);
    }

    /// <summary>
    /// Patch's measure, wide enough for a hundred battles each: even sides are open and he tips them, a much weaker one needs a deed, and a hopeless one is lost whatever he does. The
    /// pace is his too: after ten minutes hardly anybody has fallen.
    /// </summary>
    [Fact]
    public void The_player_tips_even_sides_and_never_a_hopeless_one()
    {
        double Won(Odds odds, string? player)
        {
            int won = 0;
            for (ulong seed = 1; seed <= 100; seed++) if (Fought(Bridge(odds), seed, player is null ? null : Player(player)).Won == 0) won++;
            return won;
        }
        double alone = Won(Odds.Even, null), along = Won(Odds.Even, "fights along"), weak = Won(Odds.Weak, null);
        Assert.InRange(alone, 35, 68);
        Assert.True(along > alone, $"{along} with the player and {alone} without");
        Assert.InRange(Won(Odds.Even, "their leader falls"), 85, 100);
        Assert.InRange(weak, 0, 18);
        Assert.True(Won(Odds.Weak, "their leader falls") > weak + 8);
        Assert.Equal((0, 0), (Won(Odds.Hopeless, null), Won(Odds.Hopeless, "their leader falls")));

        for (ulong seed = 1; seed <= 100; seed++)
        {
            Battle battle = new(Bridge(Odds.Even), seed);
            battle.RunTo(battle.Now + 600);
            foreach (int side in (int[])[0, 1]) Assert.True(battle.StrengthOf(side) >= battle.BeganWith(side) * .9);
        }
    }
}
