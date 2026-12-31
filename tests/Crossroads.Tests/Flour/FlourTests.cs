using System.Numerics;
using Crossroads.Flour;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Wagon;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Questing;
using RustyWorlds.Roads;
using Xunit.Abstractions;

namespace Crossroads.Tests.Flour;

/// <summary>Each way in which the morning of the flour can go, whole and cut at random.</summary>
public sealed class FlourTests(ITestOutputHelper writes)
{
    [Fact]
    public void Nothing_in_it_can_never_come() => FlourPlay.Run(play => Assert.Empty(play.Flour.Faults()), cuts: 0);

    [Fact]
    public void Whoever_gives_their_word_and_clears_the_road_is_paid() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Yes);
        play.Go(FlourPlay.AtTheTree);
        play.To(1, 10.1);
        play.Do(FlourMap.Tree, "clear");
        play.To(1, 11);
        Assert.Equal(FlourMorning.Kept, play.Quest.End);
        // They weren't there when the wagon came, and ask first.
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.HasCome);
        play.Say("baker", FlourAsking.Pay);
        Assert.Equal(FlourMorning.Pays, play.Flour.Coins);
        play.To(3, 10);
    }));

    [Fact]
    public void Three_sacks_carried_are_enough_and_she_can_be_told_of_them() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Yes);
        play.Go(FlourPlay.ByTheWagon);
        play.To(1, 10.1);
        play.Move(WagonMap.Wagon, "take", 3);
        play.Go(FlourPlay.ByTheBin);
        play.To(1, 10.5);
        // She is at the gate, looking down the road.
        Assert.Equal(FlourMorning.AtTheGate, play.Flour.Now.BakerAt);
        play.Move(FlourMap.Bin, "put", 3);
        Assert.True(play.Quest.Has(FlourMorning.InTheBin));
        Assert.True(play.Quest.IsOpen);
        play.Go(FlourMap.Lookout.Feet with { Z = -24.8f });
        play.Say("baker", FlourAsking.IsHere);
        Assert.Equal(FlourMorning.Kept, play.Quest.End);
        play.Say("baker", FlourAsking.Pay);
        // The tree still lies there, and the carter goes home with what he has.
        play.To(2, 9);
        Assert.True(play.Flour.TreeLies);
        Assert.Equal(3, play.Flour.Loaves);
    }));

    [Fact]
    public void After_a_no_the_smith_goes_at_noon_and_clears_the_road() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.No);
        play.To(1, 11.99);
        Assert.Equal(FlourMorning.AtTheAnvil, play.Flour.Now.SmithAt);
        play.To(1, 14);
        Assert.Equal(FlourMorning.WithoutYou, play.Quest.End);
        Assert.Equal(FlourMap.Smith, Assert.Single(play.Game.Happenings, one => one.What == "cleared").By);
        Assert.Equal(0, play.Flour.Owes);
        play.To(2, 10);
    }));

    [Fact]
    public void Whoever_says_no_and_goes_all_the_same_does_it_with_the_smith() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.No);
        play.Go(FlourPlay.AtTheTree);
        play.To(1, 12.4);
        Assert.True(play.Flour.SmithIsAtIt);
        play.Do(FlourMap.Tree, "clear");
        Assert.Equal(FlourMap.Smith, Assert.Single(play.Game.Happenings, one => one.What == "cleared").With);
        play.Go(FlourPlay.AtTheCounter);
        play.To(1, 14);
        Assert.Equal(FlourMorning.WithoutYou, play.Quest.End);
        Assert.Equal(FlourMorning.AtTheAnvil, play.Flour.Now.SmithAt);
        play.Say("baker", FlourAsking.Cleared);
    }));

    [Fact]
    public void Whoever_gives_their_word_and_sleeps_is_not_asked_again() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Yes);
        play.To(2, 8.6);
        Assert.Equal(FlourMorning.TooLate, play.Quest.End);
        play.To(2, 11);
        // The tree still lies there, and she has only her brother now.
        Assert.Single(play.Flour.Quests.All);
        Assert.False(play.Flour.Trusts);
        Assert.True(play.Flour.TreeLies);
        play.To(3, 10);
        Assert.False(play.Flour.TreeLies);
        Assert.Equal(14, play.Flour.Loaves);
    }));

    [Fact]
    public void Whoever_would_sleep_past_it_is_told_each_time_it_comes_to_that() => FlourPlay.Run(play =>
    {
        int Told() => play.Game.Happenings.Count(one => one.What == "warned");
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Yes);
        play.To(2, 4);
        play.Game.RestHours(5);
        Assert.Equal(1, Told());
        Assert.Equal(4, play.Game.Clock.Now / FlourMap.Hour % 24, .01);
        // They rest for less instead, and later for too long again.
        play.Game.RestHours(4);
        Assert.Equal(1, Told());
        play.Game.RestHours(1);
        Assert.Equal(2, Told());
        Assert.True(play.Quest.IsOpen);
        // Whoever means it does it.
        play.Game.RestHours(1);
        Assert.Equal(2, Told());
        Assert.Equal(FlourMorning.TooLate, play.Quest.End);
    }, cuts: 0);

    [Fact]
    public void A_word_taken_back_in_time_has_the_smith_go() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Yes);
        play.To(1, 13);
        play.Say("baker", FlourAsking.GiveBack);
        play.To(1, 16);
        Assert.Equal(FlourMorning.WithoutYou, play.Quest.End);
    }));

    [Fact]
    public void Nobody_answers_and_from_the_second_day_on_her_brother_goes() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.FarOff);
        play.To(2, 9);
        Assert.Equal(FlourMorning.TooLate, play.Quest.End);
        Assert.Equal(QuestAnswer.None, play.Quest.Answer);
        Assert.True(play.Flour.TreeLies);
        play.To(2, 15);
        Assert.Equal(FlourMorning.WithoutYou, play.Quest.End);
        Assert.Equal(FlourMap.Smith, Assert.Single(play.Game.Happenings, one => one.What == "cleared").By);
    }));

    [Theory]
    [InlineData(FlourMap.Baker)]
    [InlineData(FlourMap.Carter)]
    [InlineData(FlourMap.Smith)]
    public void It_goes_on_without_whoever_has_died(string who) => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.No);
        play.To(1, 11);
        play.Kill(RustyWorlds.Actors.ActorOrigin.Named(who));
        play.To(1, 15);
        Assert.Equal(who switch { FlourMap.Baker => FlourMorning.NobodyWaits, FlourMap.Carter => FlourMorning.WithoutYou, _ => null }, play.Quest.End);
        play.To(2, 10);
    }));

    /// <summary>Whatever was said, and before or after the smith has gone or the sacks are in the bin: once she is dead nobody waits for it, and nothing is held any more.</summary>
    [Fact]
    public void She_can_die_in_every_state_and_nobody_waits_for_it_then()
    {
        string?[][] said = [[], [FlourAsking.Later], [FlourAsking.Yes], [FlourAsking.No], [FlourAsking.Yes, FlourAsking.GiveBack]];
        foreach (string?[] answers in said)
            foreach (double hour in (double[])[10, 12.05, 12.5])
                FlourPlay.Run(play =>
                {
                    play.Go(FlourPlay.AtTheCounter);
                    play.Say("baker", FlourAsking.Wrong);
                    foreach (string? answer in answers) play.Say("baker", answer!);
                    play.Go(FlourPlay.FarOff);
                    play.To(1, hour);
                    if (!play.Quest.IsOpen) return;
                    play.Kill(RustyWorlds.Actors.ActorOrigin.Named(FlourMap.Baker));
                    play.To(1, hour + .1);
                    Assert.Equal((FlourMorning.NobodyWaits, FlourMap.Baker, false), (play.Quest.End, play.Quest[FlourMorning.Asker], play.Quest.Holds(FlourMorning.Asker)));
                    Assert.NotNull(Assert.Single(play.Quest.Parts).GivenBack);
                }, cuts: 0);
    }

    /// <summary>In a game that was saved before quests had parts she still waits, and can still die.</summary>
    [Fact]
    public void An_older_save_goes_on_with_her_as_the_one_who_asks() => FlourPlay.Run(play =>
    {
        QuestsState now = play.Flour.Quests.Read();
        QuestState its = now.Quests[^1];
        play.Flour.Quests.Restore(now with { Quests = [its with { Waits = [.. its.Waits, new(FlourMorning.IsDead, its.Began, false)], Parts = [] }] });
        Assert.Empty(play.Game.Warned);
        Assert.Equal(FlourMap.Baker, play.Quest[FlourMorning.Asker]);
        play.Kill(RustyWorlds.Actors.ActorOrigin.Named(FlourMap.Baker));
        play.To(1, 10.2);
        Assert.Equal(FlourMorning.NobodyWaits, play.Quest.End);
    }, cuts: 0);

    [Fact]
    public void A_log_of_the_players_own_keeps_the_wagon_until_the_smith_takes_it_away() => Tell(FlourPlay.Run(play =>
    {
        // The third morning, with the road free. What came on the first is baked on the second.
        play.Go(FlourPlay.AtTheTree);
        play.Do(FlourMap.Tree, "clear");
        play.Go(FlourPlay.ByTheWagon with { Z = 4 });
        play.To(3, 5);
        play.Game.PutDown(WagonMap.Log, new(WagonMap.Place, new(12, 0, 0)));
        // A log stops it before open eyes, and it stays there when they are gone.
        play.Watch(3, 5.45);
        Assert.Equal(Halt.InTheWay, play.Game.Way!.Held!.Kind);
        play.Go(FlourPlay.AtTheCounter);
        play.To(3, 9.6);
        Assert.True(play.Quest.IsOpen);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.No);
        play.To(3, 15);
        Assert.Equal(FlourMorning.WithoutYou, play.Quest.End);
    }));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_log_laid_across_the_road_beforehand_keeps_the_wagon_though_nobody_sees_it_come(bool beforeItSetsOut) => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheTree);
        play.Do(FlourMap.Tree, "clear");
        play.Go(FlourPlay.ByTheWagon with { Z = 4 });
        play.To(3, beforeItSetsOut ? 5 : 5.26);
        string log = play.Game.PutDown(WagonMap.Log, new(WagonMap.Place, new(12, 0, 0)));
        play.Go(FlourPlay.AtTheCounter);
        play.To(3, 9.6);
        Assert.Equal((Halt.InTheWay, log), (play.Game.Way!.Held!.Kind, play.Game.Way.Held.By));
        Assert.Equal(0ul, play.Flour.Sacks);
        // Once it is out of the way the wagon goes on by itself, near or far.
        play.Game.Things.Move(log, new(WagonMap.Place, new(12, 0, 6)));
        play.To(3, 11);
        Assert.Null(play.Game.Way);
        Assert.True(play.Flour.Sacks > 0);
    }));

    [Fact]
    public void Two_sacks_are_too_few_and_nobody_says_that_there_was_no_bread() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Yes);
        play.Go(FlourPlay.ByTheWagon);
        play.To(1, 10.1);
        play.Move(WagonMap.Wagon, "take", 2);
        play.Go(FlourPlay.ByTheBin);
        play.Move(FlourMap.Bin, "put", 2);
        play.Go(FlourPlay.FarOff with { X = 0 });
        play.To(2, 8.6);
        Assert.Equal((FlourMorning.TooLate, 2), (play.Quest.End, play.Flour.Loaves));
        Assert.Contains("I don't know what came of it", Page(play));
        play.To(2, 20.5);
        // She has asked for some again meanwhile. What she says of today tells them nothing of what came of the last time.
        play.To(3, 9.6);
        play.Go(FlourPlay.AtTheCounter);
        Assert.Contains("no bread this morning", play.Say("baker", FlourAsking.Wrong));
        Assert.Equal(2, play.Flour.Quests.All.Count);
        Assert.Contains("I don't know what came of it", Page(play));
        Assert.DoesNotContain("two loaves", Page(play));
        Assert.Contains("Yesterday? There was flour for two loaves", play.Say("baker", FlourAsking.HasCome));
        Assert.DoesNotContain("I don't know", Page(play));
        Assert.Contains("There was flour for two loaves.", Page(play));
        Assert.DoesNotContain("no bread", Page(play));
        Assert.Contains(play.Flour.Feelings.Read(play.Now).Single(one => one.Who == FlourMap.Baker).Causes, one => one.What.Contains("flour for two loaves"));
    }));

    [Fact]
    public void That_there_was_no_bread_this_morning_tells_what_came_of_it() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Later);
        play.Go(FlourPlay.FarOff with { X = 0 });
        play.To(2, 9.6);
        Assert.Contains("I don't know what came of it", Page(play));
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        Assert.Contains("It was too late. There was no bread.", Page(play));
        Assert.Null(play.Flour.OverUnheard);
    }));

    [Fact]
    public void The_journal_says_only_what_the_player_has_heard() => Tell(FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        Assert.Null(play.Flour.Journal.Rules.Find(FlourPages.OfTheFlour));
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.No);
        string before = Page(play);
        play.Go(FlourPlay.FarOff with { X = 0 });
        play.To(1, 15);
        Assert.Equal(FlourMorning.WithoutYou, play.Quest.End);
        Assert.Equal(before, Page(play));
        play.To(2, 8.6);
        Assert.Equal($"{before}\nday 2, 08:30 has gone by. I don't know what came of it.", Page(play));
        // It wasn't kept from them, so whoever asks is told.
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.HasCome);
        Assert.Contains("She has her flour", Page(play));
        Assert.DoesNotContain("I don't know", Page(play));
        // What she would ask on a later day isn't there before she has.
        play.Go(FlourPlay.FarOff with { X = 0 });
        for (int day = 3; play.Flour.Quests.All.Count == 1 && day < 20; day++) play.To(day, 9.6);
        Assert.Equal(2, play.Flour.Quests.All.Count);
        Assert.DoesNotContain("\n\n", Page(play));
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        Assert.Contains("\n\n", Page(play));
    }));

    /// <summary>With the game's own words and a saved game in its place, from another scene.</summary>
    [Fact]
    public void A_promise_is_still_given_in_a_saved_game()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "flour");
        Loaded.Wait(host, () => stage);
        FlourMorning Flour() => ((WagonScene)stage.Scene).Game.Flour!;
        string page = host.Call(_ =>
        {
            Assert.Null(stage.Ask(new("go", FlourMap.Baker)));
            for (int i = 0; stage.Play.UnderWay.Contains(Stage.Walking) && i < 600; i++) stage.Step(1 / 60f);
            Assert.Null(stage.Ask(new(FlourAsking.Wrong, FlourMap.Baker)));
            stage.Step(1 / 60f);
            Assert.Null(stage.Ask(new(FlourAsking.Yes, FlourMap.Baker)));
            stage.Step(1 / 60f);
            Assert.Equal(QuestAnswer.Yes, Flour().Quest!.Answer);
            Assert.Null(stage.Ask(new("save")));
            return Flour().Journal.Rules.Find(FlourPages.OfTheFlour)!.Words;
        });
        host.Call(_ => stage.Start("room"));
        host.Call(_ => Assert.Null(stage.Ask(new("load", To: Saves.ByHand))));
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            Assert.Equal(("flour", QuestAnswer.Yes, true), (stage.Name, Flour().Quest!.Answer, Flour().Quest!.IsOpen));
            Assert.Equal(page, Flour().Journal.Rules.Find(FlourPages.OfTheFlour)!.Words);
            stage.Dispose();
        });
    }

    [Fact]
    public void The_three_turn_to_whoever_talks_to_them_and_back_to_what_they_were_at() => FlourPlay.Run(play =>
    {
        float Yaw(string who) => play.Game.Roster.StandingOf(play.Game.Called(who)!.Value).Yaw;
        bool Faces(string who) => MathF.Abs(MathF.IEEERemainder(Yaw(who) - RustyWorlds.Walking.Facing.Yaw(play.Feet - play.Game.Roster.StandingOf(play.Game.Called(who)!.Value).Feet), MathF.Tau)) < .01f;
        foreach ((string who, System.Numerics.Vector3 beside) in new[] { (FlourMap.Baker, FlourPlay.AtTheCounter with { X = 50.6f }), (FlourMap.Smith, FlourMap.Anvil.Feet + new System.Numerics.Vector3(1.4f, 0, 1)), (FlourMap.Carter, play.Game.Roster.Where(play.Game.Of(FlourMorning.Carter))!.Value.Feet + new System.Numerics.Vector3(.6f, 0, 1.8f)) })
        {
            play.Go(beside);
            float before = Yaw(who);
            Assert.False(Faces(who));
            play.Say(who, FlourAsking.Talk.Name);
            Assert.True(Faces(who), who);
            play.SaveAndLoad();
            play.Step();
            play.Go(beside with { Z = beside.Z + 6 });
            Assert.Equal(before, Yaw(who), .01f);
        }
        // Flour in the bin isn't a word said to her.
        play.Go(FlourPlay.ByTheWagon);
        play.Move(WagonMap.Wagon, "take", 3);
        play.Go(FlourPlay.ByTheBin);
        float works = Yaw(FlourMap.Baker);
        play.Move(FlourMap.Bin, "put", 3);
        Assert.False(play.Quest.IsOpen);
        Assert.Equal(works, Yaw(FlourMap.Baker), .01f);
    }, cuts: 0);

    private static string Page(FlourPlay play) => play.Flour.Journal.Rules.Find(FlourPages.OfTheFlour)!.Words;

    private void Tell(string[] lines)
    {
        foreach (string line in lines) writes.WriteLine(line);
    }

    /// <summary>She comes back from the gate at 10:35 while the player stands somewhere on her way. She is at the counter all the same, a moment later than with nobody there.</summary>
    [Theory]
    [InlineData(45, -26.24f)]
    [InlineData(47, -26f)]
    [InlineData(49.8f, -25.1f)]
    [InlineData(51.6f, -25.1f)]
    [InlineData(51.2f, -25.3f)]
    public void She_goes_round_whoever_stands_in_her_way(float x, float z)
    {
        double free = Back(new(58, 0, -20)), late = Back(new(x, 0, z));
        writes.WriteLine($"{late - free:0.00} s of play later");
        Assert.InRange(late - free, 0, GoingRound.Patience + .5);

        double Back(Vector3 stands)
        {
            double took = 0;
            FlourPlay.Run(play =>
            {
                play.Go(FlourPlay.AtTheCounter);
                play.To(1, 10.5);
                Assert.Equal(FlourMorning.AtTheGate, play.Flour.Now.BakerAt);
                play.Go(stands);
                play.Watch(1, 10 + 35 / 60d);
                double began = play.Now;
                Vector3? was = null;
                while (play.Flour.Now.BakerAt != FlourMorning.AtTheCounter)
                {
                    play.Step();
                    Vector3? now = play.Game.Called(FlourMap.Baker) is ActorId baker ? play.Game.Roster.StandingOf(baker).Feet : null;
                    if (play.Flour.Now.BakerAt == FlourMorning.OnTheWay && now is Vector3 here)
                    {
                        Assert.True(Vector3.Distance(here with { Y = 0 }, stands) > .599f, $"she walks through the player at {now}");
                        Assert.True(was is not Vector3 before || Vector3.Distance(here, before) < .12f, $"she jumps from {was} to {now}");
                    }
                    was = now;
                    Assert.True(play.Now - began < 60 * FlourMap.Pace, $"she never comes, and stands at {now}");
                }
                took = (play.Now - began) / FlourMap.Pace;
                play.Step();
                Vector3 stood = play.Game.Roster.StandingOf(play.Game.Called(FlourMap.Baker)!.Value).Feet;
                Assert.True(Vector3.Distance(stood with { Y = 0 }, stands) > .599f, $"she stands in the player at {stood}");
                Assert.DoesNotContain(play.Game.Happenings, one => one.What == "asks to pass");
                writes.WriteLine($"at the counter she stands at {was}");
            }, cuts: 0);
            return took;
        }
    }

    /// <summary>In a passage as wide as she is there is no way round. She asks once, sees the flour from there, and goes on as soon as the player does.</summary>
    [Fact]
    public void Where_there_is_no_room_she_asks_once_and_sees_the_flour_all_the_same() => FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Yes);
        play.Go(FlourPlay.ByTheWagon);
        play.To(1, 10.1);
        play.Move(WagonMap.Wagon, "take", 3);
        play.Go(FlourPlay.ByTheBin);
        play.To(1, 10.5);
        play.Move(FlourMap.Bin, "put", 3);
        // Two bales stand on both sides of the player.
        Vector3 between = new(49.2f, 0, -25.65f);
        play.Narrow(between);
        play.Go(between);
        play.Watch(1, 10 + 45 / 60d);
        Assert.Equal(FlourMorning.OnTheWay, play.Flour.Now.BakerAt);
        Assert.Equal(FlourMap.Baker, Assert.Single(play.Game.Happenings, one => one.What == "asks to pass").Who);
        Assert.Equal(FlourMorning.Kept, play.Quest.End);
        // Whoever waits for the player can be spoken to.
        play.Say("baker", FlourAsking.Pay);
        Assert.Equal(FlourMorning.Pays, play.Flour.Coins);
        play.Go(FlourPlay.InTheYard);
        play.Watch(1, 10 + 50 / 60d);
        Assert.Equal(FlourMorning.AtTheCounter, play.Flour.Now.BakerAt);
    }, cuts: 0);

    /// <summary>The wagon comes only when she has asked already. She sees the sacks being put into the bin from where she stands, and doesn't ask again. It is the same on her way out to the gate and on her way back.</summary>
    [Theory]
    [InlineData(10.1, FlourMorning.AtTheCounter)]
    [InlineData(10.5, FlourMorning.AtTheGate)]
    public void Held_up_beside_the_bin_she_sees_what_comes_into_it_later(double cleared, string from) => FlourPlay.Run(play =>
    {
        play.Go(FlourPlay.AtTheCounter);
        play.Say("baker", FlourAsking.Wrong);
        play.Say("baker", FlourAsking.Yes);
        play.To(1, cleared);
        Assert.Equal(from, play.Flour.Now.BakerAt);
        play.Go(FlourPlay.AtTheTree);
        play.Do(FlourMap.Tree, "clear");
        Vector3 between = new(49.2f, 0, -25.65f);
        play.Narrow(between);
        play.Go(between);
        while (!play.Game.Happenings.Any(one => one.What == "asks to pass")) play.Step();
        Assert.True(play.Flour.Sacks < FlourMorning.Wanted);
        Assert.True(play.Quest.IsOpen);
        double asked = play.Now;
        while (play.Flour.Sacks < FlourMorning.Wanted)
        {
            play.Step();
            Assert.True(play.Now < asked + 3 * FlourMap.Hour, "The wagon never comes.");
        }
        play.Step();
        writes.WriteLine($"asked at {FlourWords.When(asked)}, the flour came at {FlourWords.When(play.Now)}");
        Assert.Equal(FlourMorning.OnTheWay, play.Flour.Now.BakerAt);
        Assert.Equal(FlourMorning.Kept, play.Quest.End);
        Assert.Single(play.Game.Happenings, one => one.What == "asks to pass");
        play.Say("baker", FlourAsking.Pay);
        Assert.Equal(FlourMorning.Pays, play.Flour.Coins);
    }, cuts: 0);
}
