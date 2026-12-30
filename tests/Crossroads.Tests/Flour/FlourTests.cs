using Crossroads.Flour;
using Crossroads.Wagon;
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
        play.Go(FlourPlay.AtTheCounter);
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

    private void Tell(string[] lines)
    {
        foreach (string line in lines) writes.WriteLine(line);
    }
}
