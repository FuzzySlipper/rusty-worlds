using Crossroads.Village;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;

namespace Crossroads.Tests.Village;

/// <summary>What the keeper wants, as a developer looks into it and has it come about (<see cref="ErrandTests"/> plays it).</summary>
public sealed class KeepersVenisonTests
{
    /// <summary>Everything in it can come, and nothing in the village is told by a name.</summary>
    [Fact]
    public void Nothing_in_it_can_never_come() => VillagePlay.Run(homely: true, play =>
        Assert.Empty(QuestKind.Check([KeepersVenison.Kind(play.Village, play.Village.Hours)], [])));

    [Fact]
    public void A_developer_has_her_ask_and_brings_it_by_typing() => VillagePlay.Run(homely: true, play =>
    {
        Meddling meddling = new();
        QuestsDebugModule types = Types(play, meddling);
        Assert.Equal("the keeper's venison, 1: waits for she asks", types.List().Message);
        Assert.Equal("the keeper's venison, 1: under way, taken day 1, 09:00\n  waits for 'she asks' since day 1, 09:00: a night slept well, and to be about in the village by day\n    asked at every look", types.Why("venison").Message);
        Assert.False(types.Make("venison", "it is brought").Succeeded);
        Assert.False(meddling.Happened);

        Assert.Equal($"the keeper's venison, 1: waits for it is brought, noon. {Meddling.Says}", types.Make("venison", "she asks").Message);
        Assert.Equal("keeper asks you for 2 venison by noon of day 3. Come to the stall with it, and you get 5 coins.", VillageWords.Say(play.Village.Happenings[^1]));
        Assert.Contains("  'noon' comes day 3, 12:00, and runs since day 1, 09:00: she cooks it then", types.Why("keeper").Message);
        Assert.Equal("the keeper's venison, 1: kept.", types.Make("venison", "it is brought").Message);
        // It is handed over like any other: five coins for it, and nothing left.
        Assert.Contains("coin", play.Village.PackOf(play.Village.Player).ToString());
        Assert.DoesNotContain("venison", play.Village.PackOf(play.Village.Player).ToString());
        Assert.Equal("done", VillageFacts.Of(play.Village)["dealings"]!["errand"]!.GetValue<string>());
        Assert.False(types.Make("venison", "noon").Succeeded);
    });

    [Fact]
    public void A_developer_has_it_be_too_late_by_typing_and_it_stays_so_after_loading() => VillagePlay.Run(homely: true, play =>
    {
        QuestsDebugModule types = Types(play, new Meddling());
        types.Make("venison", "she asks");
        Assert.Equal("the keeper's venison, 1: too late.", types.Make("venison", "noon").Message);
        play.SaveAndLoad();
        Assert.Equal("the keeper's venison, 1: too late", types.List().Message);
        play.Rest(24);
        play.Step(5);
        Assert.Equal(["asked", "too late"], play.Village.Happenings.Where(one => one.What == "errand").Select(one => one.Why));
    });

    /// <summary>With nobody at the stall it can't be handed over, by typing either, and it is said why.</summary>
    [Fact]
    public void Nobody_takes_it_while_the_stall_is_left() => VillagePlay.Run(homely: true, play =>
    {
        QuestsDebugModule types = Types(play, new Meddling());
        types.Make("venison", "she asks");
        foreach (string who in (string[])["keeper", "cousin"]) play.Village.TakeAway(play.Village.Of(who), "a visit");
        play.Step();
        Assert.Equal("Nobody keeps the stall, so nobody can take it.", types.Make("venison", "it is brought").Message);
        Assert.True(play.Village.Hours.Venison!.IsOpen);
        Assert.DoesNotContain("venison", play.Village.PackOf(play.Village.Player).ToString());
    });

    private static QuestsDebugModule Types(VillagePlay play, Meddling meddling) => new(() => play.Village.Hours.Quests, () => play.Village.Hours.Clock, VillageFacts.TimeOf, meddling);
}
