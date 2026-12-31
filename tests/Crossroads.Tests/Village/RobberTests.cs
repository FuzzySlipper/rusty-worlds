using System.Numerics;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using Robber = Crossroads.Village.RobberOnTheMoor;

namespace Crossroads.Tests.Village;

/// <summary>The quest that is written in the manner of an old game's scripts, played over the real Engine.</summary>
public sealed class RobberTests
{
    [Fact]
    public void Nothing_in_it_can_never_come() => Plays(play =>
        Assert.Empty(QuestKind.Check([Robber.Kind(play.Village, play.Village.Hours)], [Robber.Struck, Robber.Fell, Robber.Learns, Robber.Joins])));

    /// <summary>He is dead and the guard hears of it. With nobody on her way that is the end, and otherwise once she is at the stall, whichever comes first.</summary>
    [Theory]
    [InlineData(false, false, Robber.Done, 10)]
    [InlineData(true, false, Robber.Both, 15)]
    [InlineData(true, true, Robber.Both, 15)]
    public void It_ends_with_the_money_or_once_she_is_there_too(bool along, bool paidFirst, string end, int coins) => Plays(play =>
    {
        Asked(play);
        play.Village.Hours.Deals(QuestAnswer.Yes, null);
        Assert.Contains("5 bandage", Pack(play));
        play.Village.Dies(Quest(play)[Robber.Robber]!);
        play.Step(2);
        if (along)
        {
            play.Go(Robber.Holds + Vector3.UnitZ);
            play.Step(2);
            Assert.True(Quest(play).Has(Robber.SheAsks));
            play.Use(play.Village.Of("trader-1"));
            play.Step(2);
            Assert.True(Quest(play).Has(Robber.Along));
        }
        if (paidFirst) Reports(play);
        if (along)
        {
            play.Walk(new(0, 0, -20), new(0, 0, 4), VillageMap.Stall + Vector3.UnitZ * 3);
            play.Until(() => Quest(play).Has(Robber.There) || Quest(play).Has(Robber.ThereLast), 600, "she is at the stall");
        }
        if (!paidFirst) Reports(play);
        play.Step(2);
        Assert.Equal(end, Quest(play).End);
        Assert.Contains($"{coins} coin", Pack(play));
        GivenBack(play);
        if (along) Assert.False(play.Village.IsWithYou("trader-1"));
    });

    /// <summary>Hurt he shouts, and so many times, so far apart, a friend may come. While the player is off the moor nobody does.</summary>
    [Fact]
    public void His_friends_come_one_after_another_and_wait_for_the_player_to_be_there() => Plays(play =>
    {
        Asked(play);
        play.Go(new(8, 0, -8));
        play.Village.Wounds(Quest(play)[Robber.Robber]!);
        play.Step(2);
        Assert.Equal([Robber.Friend], Quest(play).Limits.Where(limit => limit != Robber.Dusk));
        play.Go(VillageMap.Stall);
        Whole(play);
        play.Step(60 * 14);
        // One was on his way, and turns round when the player is gone.
        Assert.Equal(0, play.Village.Hours.Dealings.FriendsTried);
        play.Village.Hours.Rest(1);
        play.Step(60 * 14);
        Assert.Equal(0, play.Village.Hours.Dealings.FriendsTried);
        Assert.Equal([Robber.Dusk], Quest(play).Limits);
        play.SaveAndLoad();
        List<double> tries = [];
        play.Go(new(14, 0, -3));
        int had = 0;
        play.Step(60 * 60, () =>
        {
            Whole(play);
            if (play.Village.Hours.Dealings.FriendsTried != had) tries.Add(play.Village.Hours.Now);
            had = play.Village.Hours.Dealings.FriendsTried;
        });
        Assert.Equal(Robber.Times, had);
        Assert.All(tries.Zip(tries.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, Robber.Apart - 1, Robber.Apart + 2));
        int came = play.Village.Happenings.Count(one => one is { What: "robber", Why: "friend" });
        Assert.InRange(came, 1, Robber.Times);
    });

    /// <summary>At nightfall it is over, whatever has come about by then, and it is said why.</summary>
    [Theory]
    [InlineData("", Robber.TooLate, "dusk")]
    [InlineData("dead", Robber.TooLate, "dusk, dead")]
    [InlineData("along", Robber.TooLate, "dusk, with her")]
    [InlineData("dead along told", Robber.Done, "dusk, paid")]
    public void At_nightfall_it_is_over(string what, string end, string said) => Plays(play =>
    {
        Asked(play);
        if (what.Contains("dead")) play.Village.Dies("robber-1");
        if (what.Contains("along")) Takes(play);
        play.Step(2);
        play.Go(VillageMap.PlayerStart);
        if (what.Contains("told")) Reports(play);
        double dusk = Quest(play).Until(Robber.Dusk)!.Value;
        play.Village.Hours.Rest((dusk - play.Village.Hours.Now) / Hours.Hour + .1);
        play.Step(2);
        Assert.Equal((end, dusk), (Quest(play).End, Quest(play).EndedAt));
        Assert.Contains(play.Village.Happenings, one => one is { What: "robber" } && one.Why == said);
        GivenBack(play);
        Assert.Equal(what.Contains("dead"), play.Village.Ledger.FateOf(play.Village.Of("robber-1")) == Fate.Dead);
        Assert.False(play.Village.IsHeld("trader-1"));
    });

    /// <summary>He isn't gone from under the player's eyes. The quest is over, still owes that, and sees to it later, also after a save.</summary>
    [Fact]
    public void At_nightfall_he_goes_once_nobody_is_near_him() => Plays(play =>
    {
        Asked(play);
        play.Go(Robber.Camp + new Vector3(4, 0, 9));
        play.Village.Hours.Quests.Make(Quest(play).Name, Robber.Dusk, play.Village.Hours.Now);
        play.Village.Hours.Clock.Look();
        play.Step();
        Assert.Equal(Robber.TooLate, Quest(play).End);
        Assert.True(play.Village.IsUp("robber-1"));
        Assert.Equal("robber-1 is still near the player.", Quest(play).Parts.First(held => held.Part == Robber.Robber).StillToDo);
        play.SaveAndLoad();
        play.Go(VillageMap.PlayerStart);
        play.Step(2);
        Assert.False(play.Village.IsUp("robber-1"));
        GivenBack(play);
    });

    /// <summary>Beaten by him the player lies there until after nightfall. No friend comes meanwhile, and he and those who have come are gone when they get up.</summary>
    [Fact]
    public void Whoever_was_beaten_gets_up_alone() => Plays(play =>
    {
        Asked(play);
        play.Village.Wounds("robber-1");
        play.Go(new(14, 0, -3));
        play.Village.Comes();
        play.Go(Robber.Camp + Vector3.UnitZ * 3);
        play.Until(() => play.Village.Ledger.FateOf(play.Village.Player) == Fate.Down, 3600, "they are beaten");
        int tried = play.Village.Hours.Dealings.FriendsTried;
        play.Step(60 * 6);
        Assert.Equal(tried, play.Village.Hours.Dealings.FriendsTried);
        play.Village.Hours.Rest();
        play.Step(2);
        Assert.Equal(Fate.Alive, play.Village.Ledger.FateOf(play.Village.Player));
        Assert.Equal(Robber.TooLate, Quest(play).End);
        GivenBack(play);
        Assert.Empty(play.Village.Raiders);
        Assert.False(play.Village.EnemyWithin(Hours.TooNear));
    });

    /// <summary>In the morning after there is another, and he may hold nobody. The quest goes without her then.</summary>
    [Fact]
    public void Another_comes_in_the_morning_and_he_may_hold_nobody() => Plays(play =>
    {
        List<string?> held = [];
        for (int day = 1; day <= 8; day++)
        {
            Asked(play);
            Assert.Equal($"robber-{day}", Quest(play)[Robber.Robber]);
            held.Add(Quest(play)[Robber.Trader]);
            play.Village.Dies($"robber-{day}");
            play.Step(2);
            Reports(play);
            play.Step(2);
            Assert.Equal(Robber.Done, Quest(play).End);
            GivenBack(play);
            play.Rest(24);
            play.Step(2);
        }
        Assert.Equal("trader-1", held[0]);
        Assert.Contains(null, held);
        Assert.True(held.Count(one => one is not null) > 1, string.Join(", ", held));
    });

    /// <summary>Each part is lost once in every state that playing brings it into. It always comes to an end that it has named, and everything is given back.</summary>
    [Fact]
    public void Whatever_is_lost_in_whatever_state_it_comes_to_an_end()
    {
        string[] steps = ["asks", "yes", "hurt", "near", "along", "dead", "told", "there"];
        string[][] ways = [["asks", "yes", "hurt", "dead", "told"], ["asks", "near", "along", "dead", "told", "there"], ["asks", "hurt", "along", "dead", "there", "told"], ["asks", "dead", "along", "there"], ["asks", "along", "there", "dead"]];
        HashSet<string> ends = [], tried = [];
        foreach (string[] way in ways)
            for (int far = 0; far <= way.Length; far++)
                foreach (string part in (string[])["", Robber.Guard, Robber.Trader])
                {
                    string how = $"{string.Join(' ', way.Take(far))}: {part}";
                    if (!tried.Add(how)) continue;
                    Plays(play =>
                    {
                        foreach (string step in way.Take(far)) Does(play, step);
                        if (Quest(play).IsOpen && part != "" && Quest(play).Holds(part)) play.Village.Dies(Quest(play)[part]!);
                        play.Step(2);
                        play.SaveAndLoad();
                        play.Go(VillageMap.PlayerStart);
                        if (Quest(play).IsOpen) play.Rest(12);
                        play.Step(2);
                        Assert.True(Quest(play).End is not null && Quest(play).Fault is null, $"{how}: {string.Join(", ", Quest(play).Waits)} {Quest(play).Fault}");
                        ends.Add(Quest(play).End!);
                        GivenBack(play);
                    });
                }
        Assert.All(ways, way => Assert.Subset(steps.ToHashSet(), way.ToHashSet()));
        Assert.Equal(((string[])[Robber.Done, Robber.Both, Robber.TooLate, Robber.NobodyAsks]).Order(), ends.Order());

        static void Does(VillagePlay play, string step)
        {
            switch (step)
            {
                case "asks": Asked(play); break;
                case "yes": play.Village.Hours.Deals(QuestAnswer.Yes, null); break;
                case "hurt": play.Go(new(8, 0, -8)); play.Village.Wounds("robber-1"); break;
                case "near": play.Go(Robber.Holds + Vector3.UnitZ); break;
                case "along": Takes(play); break;
                case "dead": play.Village.Dies("robber-1"); break;
                case "told": Reports(play); break;
                case "there": play.Village.IsBrought("trader-1"); play.Go(VillageMap.Stall + Vector3.UnitZ * 3); break;
            }
            play.Step(2);
            Whole(play);
        }
    }

    /// <summary>A save after every step, and the same things have come about at the same moments.</summary>
    [Fact]
    public void A_save_at_any_moment_changes_nothing()
    {
        Assert.Equal(Goes(false), Goes(true));

        static string Goes(bool saves)
        {
            string told = "";
            Plays(play =>
            {
                play.Go(new(8, 0, -8));
                Asked(play);
                play.Village.Wounds("robber-1");
                for (int i = 0; i < 60; i++)
                {
                    play.Step(30);
                    if (saves) play.SaveAndLoad();
                }
                play.Village.Dies("robber-1");
                play.Step(2);
                if (saves) play.SaveAndLoad();
                Reports(play);
                play.Step(2);
                told = string.Join('\n', Quest(play).End, play.Village.Hours.Dealings.FriendsTried, string.Join('\n', play.Village.Happenings.Where(one => one.What == "robber").Select(one => $"{one.At:0.000} {VillageWords.Say(one)}")));
            });
            return told;
        }
    }

    /// <summary>The ground of the moor goes when the player is far enough off, and she may still be out there then. She catches up.</summary>
    [Fact]
    public void Whoever_goes_with_the_player_isnt_left_behind() => Plays(play =>
    {
        Asked(play);
        Takes(play);
        play.Go(VillageMap.PlayerStart);
        play.Until(() => play.Village.IsBeside("trader-1"), 60, "she has caught up");
        play.Walk(VillageMap.Stall + Vector3.UnitZ * 3);
        play.Until(() => Quest(play).Has(Robber.There), 900, "she is at the stall");
    });

    /// <summary>An arrow from further off than he sees brings him at a run, and whoever walks backwards from him is caught too. Every other raider does the same.</summary>
    [Theory]
    [InlineData("robber", 0)]
    [InlineData("robber", 1.5f)]
    [InlineData("raider", 0)]
    [InlineData("raider", 1.5f)]
    public void Whoever_is_shot_from_afar_goes_for_the_shooter(string kind, float back) => Plays(play =>
    {
        ActorId target = Shoots(play, kind);
        for (int i = 0; i < 12 * 60 && Away() > 1.8f; i++)
        {
            play.Feet += Vector3.UnitZ * back * VillagePlay.Seconds;
            play.Step();
        }
        Assert.InRange(Away(), 0, 1.8f);
        play.Until(() => play.Missing(play.Village.Player) > 0, 3 * 60, $"the {kind} strikes the shooter");
        Assert.Equal(Fate.Alive, play.Village.Ledger.FateOf(target));

        float Away() => Vector3.Distance(play.Village.Roster.StandingOf(target).Feet, play.Feet);
    });

    /// <summary>He runs to where he last knew the shooter to be, looks no further than that, and goes back to his fire.</summary>
    [Fact]
    public void A_shooter_who_is_out_of_sight_is_looked_for_where_they_were() => Plays(play =>
    {
        ActorId robber = Shoots(play, "robber");
        play.Step(2);
        Vector3 shotFrom = play.Feet;
        play.Go(new(12, 0, 11));
        play.Until(() => Away(shotFrom) < 2, 8 * 60, "he is where the arrow came from");
        play.Until(() => Away(Robber.Camp) < 4, 30 * 60, "he is back at his fire");
        Assert.Equal(0, play.Missing(play.Village.Player));

        float Away(Vector3 spot) => Vector3.Distance(play.Village.Roster.StandingOf(robber).Feet, spot);
    });

    /// <summary>She is the one who needs help. Among robbers she keeps close and strikes nobody.</summary>
    [Fact]
    public void She_leaves_the_fighting_to_the_player() => Plays(play =>
    {
        Asked(play);
        Takes(play);
        for (int i = 0; i < 3; i++) play.Village.Comes();
        play.Step(60 * 6, () => Whole(play));
        Assert.Contains(play.Village.Happenings, one => one is { What: "hit", By: string by } && by.StartsWith("outlaw", StringComparison.Ordinal));
        Assert.DoesNotContain(play.Village.Happenings, one => one is { What: "hit", By: "trader-1" });
    });

    /// <summary>The quest is asked only when something has come about. What is looked at in every step makes no new memory, wherever she is.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("hurt")]
    [InlineData("along")]
    [InlineData("dead along told")]
    public void What_every_step_looks_at_makes_no_new_memory(string what) => Plays(play =>
    {
        Asked(play);
        if (what.Contains("hurt")) play.Village.Wounds("robber-1");
        if (what.Contains("dead")) play.Village.Dies("robber-1");
        if (what.Contains("along")) Takes(play);
        if (what.Contains("told")) Reports(play);
        play.Go(what == "hurt" ? VillageMap.Stall : new(0, 0, -20));
        play.Step(5);
        long least = long.MaxValue;
        for (int i = 0; i < 200; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            play.Village.LooksAfterHer();
            play.Village.Hours.Catches();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    });

    /// <summary>In a village without a robber there is no word of him.</summary>
    [Fact]
    public void Elsewhere_there_is_no_robber() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(VillagePlay.FarMoor);
        play.Rest(3);
        Assert.Single(play.Village.Hours.Quests.All);
        Assert.Null(play.Village.Called("robber-1"));
        Assert.DoesNotContain(play.Village.Happenings, one => one.What == "robber");
    });

    private static void Plays(Action<VillagePlay> play) => VillagePlay.Run(homely: true, play, robbers: true);
    private static Quest Quest(VillagePlay play) => play.Village.Hours.Robbery!;
    private static string Pack(VillagePlay play) => play.Village.PackOf(play.Village.Player).ToString();
    private static void Whole(VillagePlay play) => play.Village.Harm.Heal(play.Village.Player, 1000, "a test");

    /// <summary>The player hits a robber or a raider with an arrow from more than twenty metres off, on open ground.</summary>
    private static ActorId Shoots(VillagePlay play, string kind)
    {
        play.Go(new(1, 0, -14));
        if (kind == "raider") play.Village.Raid(1);
        ActorId target = kind == "raider" ? play.Village.Raiders.Single() : play.Village.Of(Quest(play)[Robber.Robber]!);
        if (kind == "raider") play.Village.Roster.Send(target, Whereabouts.At(VillageMap.SpotAt(new(1, 0, -38))));
        play.Step(2);
        Assert.InRange(Vector3.Distance(play.Village.Roster.StandingOf(target).Feet, play.Feet), 20, 30);
        play.Until(() =>
        {
            if (!play.Village.ArrowFlies) play.ShootAt(target);
            return play.Missing(target) > 0;
        }, 1200, "an arrow hits");
        return target;
    }

    private static void Asked(VillagePlay play)
    {
        Vector3 was = play.Feet;
        play.Go(VillageMap.PlayerStart);
        play.Village.Hours.Clock.Look();
        play.Until(() => Quest(play).Has(Robber.Asks), 600, "he asks");
        play.Go(was);
    }

    private static void Takes(VillagePlay play)
    {
        play.Go(Robber.Holds + Vector3.UnitZ);
        Assert.Null(play.Village.Frees("trader-1"));
        play.Step(2);
    }

    private static void Reports(VillagePlay play)
    {
        play.Go(VillageMap.GatePost + Vector3.UnitZ);
        play.Village.Hours.Deals(null, null);
        play.Step();
    }

    private static void GivenBack(VillagePlay play) => Assert.All(Quest(play).Parts.Where(held => held.What is not null), held => Assert.True(held.GivenBack is not null, $"{held.Part}: {held.StillToDo}"));
}
