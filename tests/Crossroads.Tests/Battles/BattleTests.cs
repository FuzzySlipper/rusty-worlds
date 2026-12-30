using Crossroads.Battles;
using Crossroads.Tests.Scenes;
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
            Battle battle = Fought(Bridge(Odds.Weak), seed, Player("the wall"));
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
        Assert.All(early, one => Assert.Matches("^(There is|You hear) (shooting|shouting) from the (bridge|ford)( again)?\\.$", one.Says));
        Assert.DoesNotContain(battle.You.Noticed, one => one.Says.Contains("decides"));
    }

    /// <summary>Whoever is told at night what the player saw thinks about it in the morning, and sends nobody out in the dark.</summary>
    [Fact]
    public void Nobody_sets_out_at_night_whatever_the_player_tells()
    {
        // The first one that isn't over by the evening.
        Battle battle = Enumerable.Range(1, 20).Select(seed =>
        {
            Battle one = new(BattleGround.Field(Odds.Even), (ulong)seed);
            one.You.Comes();
            while (one.Day == 1 && one.Won is null) one.RunTo(one.Now + 60);
            return one;
        }).First(one => one.Day == 2);
        battle.You.Goes("your leader");
        battle.RunTo(battle.Now + 1200);
        Assert.Null(battle.You.Does(Deed.Tell));
        double morning = 86400 + battle.Ground.Begin;
        battle.RunTo(morning - 1);
        Assert.Contains(battle.Story, line => line.At > battle.Ground.Evening && line.Kind == "deed");
        Assert.DoesNotContain(battle.Story, line => line.At > battle.Ground.Evening && line.Kind is "decides" or "order" && line.At > battle.Ground.Evening);
        Assert.All(battle.Units, unit => Assert.True(unit.Stage is Stage.Camp or Stage.Away, $"{unit.Name} {unit.Stage}"));
        battle.RunTo(morning + 1200);
        Assert.Contains(battle.Story, line => line.At > morning && line.Kind == "decides" && line.Side == 0);
    }

    /// <summary>The others' leader takes the way for open until a runner says otherwise, and that takes him the way from there.</summary>
    [Fact]
    public void Whoever_leads_learns_only_from_a_runner_that_a_way_is_closed()
    {
        int learned = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            Battle battle = new(Bridge(Odds.Weak), seed);
            battle.You.Comes("the lane");
            Assert.Null(battle.You.Does(Deed.Wall));
            while (battle.Closed is null) battle.RunTo(battle.Now + 10);
            Assert.DoesNotContain("the lane", battle.Minds[1].Barred);
            while (battle.NextAt is double next)
            {
                battle.Happen(next);
                if (!battle.Minds[1].Barred.Contains("the lane")) continue;
                double found = battle.Story.First(line => line.Says.Contains("find no way through at the lane")).At;
                Assert.InRange(battle.Now - found, 20, 1800);
                learned++;
                break;
            }
        }
        Assert.InRange(learned, 5, 20);
    }

    /// <summary>The town can't keep the ford for ever, and has a second plan. Whoever leads it takes it up for a reason they were told of, and not always.</summary>
    [Fact]
    public void The_town_leaves_the_ford_for_the_lane_when_too_many_come()
    {
        Line[] left = [.. Enumerable.Range(1, 40).SelectMany(seed => Fought(Bridge(Odds.Even), (ulong)seed).Story.Where(line => line.Side == 0 && line.Says.Contains("decides to leave the ford and hold the lane")))];
        Assert.InRange(left.Length, 8, 38);
        Assert.All(left, line => Assert.Contains("how many more they are", line.Why));
    }

    /// <summary>Whoever is made up to do a deed does it in both battles, or the counts would tell of something that never happened.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void Every_made_up_player_does_their_deeds(bool field)
    {
        foreach (MadeUp player in MadeUp.All)
            if (player.Deeds is { } deeds)
            {
                Battle battle = Fought(Of(field), 1, player);
                Assert.All(deeds, one => Assert.Contains(one.Deed, battle.You.Done));
            }
    }

    /// <summary>Whoever plays with keys has only the page, so what they are told has to be there.</summary>
    [Fact]
    public void The_page_says_what_somebody_answered_until_something_happens() => Loaded.Play("battle-bridge", stage =>
    {
        string Page() => stage.Scene.Notice((key, says) => says)!;
        Assert.DoesNotContain("carry somebody out", Page());
        Assert.Null(stage.Ask(new("whither")));
        Assert.Contains("walk there", Page());
        Assert.Null(stage.Ask(new("walk")));
        Assert.Null(stage.Ask(new("pass")));
        Assert.DoesNotContain("walk there", Page());
        Assert.Null(stage.Ask(new("ask")));
        string said = stage.Scene.CameOf("ask")!;
        Assert.Contains(said, Page());
        Assert.Null(stage.Ask(new("pass")));
        Assert.DoesNotContain(said, Page());
    });

    /// <summary>Somebody who doesn't run can hold a company, but not to the last one.</summary>
    [Fact]
    public void No_company_stands_until_nobody_is_left()
    {
        for (ulong seed = 1; seed <= 30; seed++)
        {
            Battle battle = Fought(Bridge(Odds.Hopeless), seed, Player("fights along"));
            Assert.All(battle.Units, unit => Assert.True(unit.Company.Strength > 0, $"{unit.Name} in {seed}"));
        }
    }

    [Fact]
    public void Somebody_can_be_carried_out_only_from_where_they_fell()
    {
        Battle battle = new(Bridge(Odds.Even), 1);
        battle.You.Comes("the lane");
        battle.RunTo(battle.Now + 1200);
        Assert.True(battle.LyingAt("the bridge") > 0);
        Assert.NotNull(battle.You.WhyNot(Deed.Wounded));
        battle.You.Goes("the bridge");
        battle.RunTo(battle.Now + 200);
        int lie = battle.LyingAt("the bridge");
        Assert.Null(battle.You.Does(Deed.Wounded));
        while (battle.You.Doing is not null) battle.RunTo(battle.Now + 1);
        Assert.Equal(1, battle.You.Brought);
        Assert.True(battle.LyingAt("the bridge") >= lie - 1);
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

    /// <summary>Whoever has said that it is enough asks themselves again later. Until dark there is no quiet of half a day, and what there is of it isn't silent.</summary>
    [Fact]
    public void Once_it_is_enough_the_day_still_goes_on()
    {
        int days = 0, again = 0, busy = 0;
        List<double> longest = [];
        for (ulong seed = 1; seed <= 30; seed++)
        {
            Battle battle = Fought(BattleGround.Field(Odds.Even), seed, Player("fights along"));
            Line[] day = [.. battle.Story.Where(line => line.At <= battle.Ground.Evening)];
            foreach (int side in (int[])[0, 1])
            {
                double? enough = null;
                foreach (Line line in day.Where(line => line.Side == side))
                {
                    if (line.Kind == "decides" && line.Says.Contains("leave it at that")) enough = line.At;
                    else if (line.Kind == "decides" && line.Says.Contains("once more today"))
                    {
                        again++;
                        Assert.True(line.At - enough >= 1800, $"{seed}: {line.Says} after {line.At - enough} seconds");
                        Assert.Contains("how long it has been quiet", line.Why);
                        enough = null;
                    }
                    // Meanwhile they take nothing but what was theirs.
                    else if (enough is not null && line.Kind == "decides") Assert.DoesNotContain("decides to take the", line.Says);
                }
            }
            if (battle.Day == 1) continue;
            days++;
            if (day.Any(line => line.Kind == "order" && line.Says.Contains("to keep them busy"))) busy++;
            double[] blows = [battle.Ground.Begin, .. day.Where(line => line.Says.Contains("come to blows")).Select(line => line.At), battle.Ground.Evening];
            longest.Add(blows.Zip(blows.Skip(1), (one, next) => next - one).Max());
        }
        longest.Sort();
        Assert.True(days >= 15, $"only {days} of 30 go into a second day");
        Assert.Equal(days, busy);
        Assert.True(again >= days, $"they try again only {again} times");
        Assert.InRange(longest[longest.Count / 2] / 3600, .5, 4.5);
        Assert.InRange(longest[longest.Count * 9 / 10] / 3600, .5, 6);
    }

    /// <summary>A gun that the player has put out of action is quiet for the rest of the day, and no longer.</summary>
    [Fact]
    public void A_nailed_gun_fires_again_in_the_morning()
    {
        Battle battle = Enumerable.Range(1, 30).Select(seed => Fought(BattleGround.Field(Odds.Even), (ulong)seed, Player("both guns"))).First(one => one.Day == 2 && one.EndedAt > 86400 + one.Ground.Begin + 5400);
        double nailed = battle.Story.First(line => line.Kind == "deed").At;
        Line[] fires = [.. battle.Story.Where(line => line.Says.StartsWith("The left gun fires"))];
        Assert.DoesNotContain(fires, line => line.At > nailed && line.At <= battle.Ground.Evening);
        Assert.Contains(fires, line => line.At > 86400);
    }

    /// <summary>Who leads after the first one has fallen isn't always the same: some go home soon, some see it through, and it takes them longer or shorter to begin.</summary>
    [Fact]
    public void Whoever_comes_after_the_fallen_leader_differs()
    {
        (double Until, float Resolve) After(Odds odds, ulong seed)
        {
            Battle battle = new(Bridge(odds), seed);
            battle.RunTo(battle.Now + 1080);
            battle.You.Comes("their hill");
            Assert.Null(battle.You.Does(Deed.Officer));
            battle.RunTo(battle.Now + 60);
            Mind mind = battle.Minds[1];
            Assert.True(mind.Fell);
            return (mind.NobodyUntil - battle.Now, mind.Resolve);
        }
        (double Until, float Resolve)[] weak = [.. Enumerable.Range(1, 40).Select(seed => After(Odds.Weak, (ulong)seed))];
        Assert.True(weak.Min(one => one.Resolve) < .2f && weak.Max(one => one.Resolve) > .55f, $"{weak.Min(one => one.Resolve)} to {weak.Max(one => one.Resolve)}");
        Assert.True(weak.Min(one => one.Until) < 700 && weak.Max(one => one.Until) > 1600, $"{weak.Min(one => one.Until)} to {weak.Max(one => one.Until)}");
        // Where it is hopeless whoever comes is as sure of it as the first one.
        Assert.All(Enumerable.Range(1, 10), seed => Assert.Equal(1, After(Odds.Hopeless, (ulong)seed).Resolve));
    }

    /// <summary>What happens often is told together, and not in the same words each time.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void The_player_doesnt_read_the_same_line_over_and_over(bool field)
    {
        for (ulong seed = 1; seed <= 5; seed++)
        {
            Battle battle = Fought(Of(field), seed, Player("fights along"));
            string[] says = [.. battle.You.Noticed.Select(one => one.Says)];
            Assert.All(says.Zip(says.Skip(1)), two => Assert.NotEqual(two.First, two.Second));
            // What they do themselves is told as often as they do it.
            var most = says.Where(one => !one.StartsWith("You take") && !one.StartsWith("You set out") && !one.StartsWith("You are at")).GroupBy(one => one).MaxBy(one => one.Count())!;
            Assert.True(most.Count() <= Math.Max(4, says.Length / 20), $"{seed}: \"{most.Key}\" {most.Count()} times in {says.Length}");
            Assert.Contains(says, one => one.Contains(" more of ") && one.EndsWith(" down."));
        }
    }

    /// <summary>The numbers in what the player is told are what really fell before them, and nobody is counted twice.</summary>
    [Fact]
    public void No_more_are_told_to_be_down_than_are()
    {
        string[] numbers = ["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"];
        for (ulong seed = 1; seed <= 10; seed++)
        {
            Battle battle = Fought(Bridge(Odds.Even), seed, Player("fights along"));
            int all = 0;
            foreach (Unit unit in battle.Units.Where(unit => unit.Side == 0))
            {
                int told = battle.You.Noticed.SelectMany(one => System.Text.RegularExpressions.Regex.Matches(one.Says, $"(\\w+)( more)? of {unit.Name}\\b.* down\\.")).Sum(one => Array.IndexOf(numbers, one.Groups[1].Value.ToLowerInvariant()) is >= 0 and int number ? number : int.Parse(one.Groups[1].Value));
                Assert.InRange(told, 0, battle.Story.Where(line => line.Shot is Shot shot && shot.Side == 1 && shot.On == unit.Name).Sum(line => line.Shot!.Value.Falls));
                all += told;
            }
            Assert.True(all > 0);
        }
    }

    /// <summary>A company that runs has a reason, and the story says which. In the camp it finds its heart again before it goes out once more.</summary>
    [Fact]
    public void Whoever_runs_has_a_reason_and_comes_back_only_after_a_rest()
    {
        int ran = 0, back = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            Battle battle = Fought(BattleGround.Field(Odds.Even), seed);
            foreach (Line line in battle.Story.Where(line => line.Kind == "fight" && line.Says.Contains(" run from ")))
            {
                ran++;
                Unit unit = battle.Units.First(unit => line.Says.StartsWith(unit.Name, StringComparison.OrdinalIgnoreCase));
                if (!line.Says.Contains(": 0 of")) Assert.Matches("^(broken|wavering), ", line.Why);
                if (battle.Story.FirstOrDefault(next => next.At > line.At && next.Kind == "order" && next.Says.StartsWith(unit.Name, StringComparison.OrdinalIgnoreCase) && next.Says.Contains(" set out ")) is not { At: > 0 } again) continue;
                back++;
                Assert.True(again.At - line.At > Company.Heartened.Rests, $"{seed}: {unit.Name} ran at {line.At} and go again at {again.At}");
            }
        }
        Assert.True(ran > 5 && back > 0, $"{ran} ran and {back} went out again");
    }

    /// <summary>
    /// A leader whose runner is stopped doesn't know it. Until he should have been there they take the order for given, and only when the company still stands in the camp after that do they see
    /// that it came to nothing, and grow unsure. Of a report that never came they learn nothing at all.
    /// </summary>
    [Fact]
    public void A_leader_learns_only_in_time_that_an_order_came_to_nothing()
    {
        int orders = 0, reports = 0, noticed = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            Battle battle = new(Bridge(Odds.Even), seed);
            Mind mind = battle.Minds[1];
            battle.RunTo(battle.Now + 300);
            battle.You.Comes("their road");
            Assert.Null(battle.You.Does(Deed.Runner));
            battle.RunTo(battle.Now + 30);
            int told = battle.Story.Count;
            Dictionary<string, double> sent = [];
            while (battle.NextAt is double next && next < battle.You.StopsRunnersUntil)
            {
                int unheeded = mind.Unheeded;
                battle.Happen(next);
                Line[] news = [.. battle.Story.Skip(told)];
                told = battle.Story.Count;
                // What they have just noticed belongs to orders that should have arrived long ago.
                int late = sent.Count(one => one.Value <= next);
                Assert.InRange(mind.Unheeded - unheeded, 0, late);
                noticed += mind.Unheeded - unheeded;
                if (mind.Unheeded > unheeded) foreach (string name in sent.Where(one => one.Value <= next).Select(one => one.Key).ToArray()) sent.Remove(name);
                foreach (Line line in news.Where(line => line.Side == 1 && line.Says.Contains("never gets there")))
                {
                    if (line.Says.StartsWith("A runner sets out")) { reports++; continue; }
                    orders++;
                    string name = battle.Units.First(unit => line.Says.Contains($"order for {unit.Name} ")).Name;
                    Assert.True(mind.Due[name] > next + 20, $"{seed}: {name} should have gone by {mind.Due[name] - next} seconds");
                    Assert.NotEqual("", mind.Told[name].Where);
                    sent[name] = mind.Due[name];
                }
            }
        }
        Assert.True(orders > 20 && reports > 20 && noticed > 10, $"{orders} orders and {reports} reports lost, {noticed} orders noticed");
    }

    /// <summary>
    /// A company runs when about as many of it are down as there are of ten single soldiers when the last of them has run (docs/far-fights.md, "With hearts"): two of ten in a mob, half of the
    /// soldiers, and seven of ten old ones.
    /// </summary>
    [Theory, InlineData(0f, .1f, .35f), InlineData(.5f, .38f, .62f), InlineData(1f, .62f, .85f)]
    public void A_company_runs_when_as_many_are_down_as_of_single_soldiers(float steady, float least, float most)
    {
        List<float> down = [];
        for (ulong seed = 1; seed <= 60; seed++)
        {
            BattleGround ground = Bridge(Odds.Even);
            Battle battle = new(ground with { Companies = [.. ground.Companies.Select(one => one with { Steady = steady })] }, seed);
            HashSet<string> ran = [];
            while (battle.Won is null && battle.NextAt is double next)
            {
                Dictionary<string, int> had = battle.Units.ToDictionary(unit => unit.Name, unit => unit.Company.Strength);
                battle.Happen(next);
                foreach (Unit unit in battle.Units) if (unit.Stage is Stage.Runs && ran.Add(unit.Name)) down.Add(1 - (float)had[unit.Name] / unit.Company.Full);
            }
        }
        Assert.True(down.Count > 2, $"only {down.Count} ran");
        Assert.InRange(down.Average(), least, most);
    }

    /// <summary>Where the others are far more, whoever stands beside the player says that lying in wait for a runner isn't worth it. They say so once, and it can be done all the same.</summary>
    [Fact]
    public void Whoever_goes_for_their_runners_is_told_when_they_are_needed_more_in_the_row()
    {
        foreach (bool field in (bool[])[false, true])
            foreach (Odds odds in Enum.GetValues<Odds>())
                foreach (string from in (string[])["the camp", "your leader", field ? "the hedge" : "the bridge", "their hill", "their road"])
                {
                    Battle battle = new(field ? BattleGround.Field(odds) : Bridge(odds), 3);
                    battle.RunTo(battle.Now + 60);
                    battle.You.Comes(from);
                    int Told() => battle.You.Noticed.Count(one => one.Says.Contains("more than out there") || one.Says.Contains("One runner less"));
                    if (from != "their road") Assert.Null(battle.You.Goes("their road"));
                    // On their hill there is nobody who would say it.
                    bool alone = from is "their hill" or "their road";
                    Assert.Equal(odds is not Odds.Even && !alone ? 1 : 0, Told());
                    for (double at = battle.Now; battle.Won is null && battle.You.Place != "their road"; at += 30) battle.RunTo(at);
                    if (battle.Won is not null) continue;
                    Assert.Null(battle.You.Does(Deed.Runner));
                    Assert.Equal(odds is not Odds.Even ? 1 : 0, Told());
                    battle.RunTo(battle.Now + 40);
                    Assert.Contains(Deed.Runner, battle.You.Done);
                }
    }

    /// <summary>To stop their runners is worth something, and by itself it doesn't harm the player's side.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void Stopping_their_runners_helps(bool field)
    {
        // A battle in the field takes ten times as long to work out.
        int alone = 0, only = 0, along = 0, battles = field ? 50 : 100;
        for (ulong seed = 1; seed <= (ulong)battles; seed++)
        {
            if (Fought(Of(field), seed).Won == 0) alone++;
            if (Fought(Of(field), seed, Player("the runners") with { Fights = false }).Won == 0) only++;
            if (Fought(Of(field), seed, Player("the runners")).Won == 0) along++;
        }
        Assert.True(along > alone + battles / 20, $"{along} with it and {alone} without");
        Assert.True(only > alone - battles / 6, $"{only} with nothing else and {alone} without");
    }

    /// <summary>Where it is hopeless he can still stand with those who go last, and then some more get away.</summary>
    [Fact]
    public void Somebody_who_stays_until_the_end_brings_some_more_away()
    {
        int alone = 0, along = 0;
        for (ulong seed = 1; seed <= 100; seed++)
        {
            alone += Fought(Bridge(Odds.Hopeless), seed).After![0].Away;
            along += Fought(Bridge(Odds.Hopeless), seed, Player("fights along")).After![0].Away;
        }
        Assert.True(along > alone + 100, $"{along / 100d} with him and {alone / 100d} without");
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
