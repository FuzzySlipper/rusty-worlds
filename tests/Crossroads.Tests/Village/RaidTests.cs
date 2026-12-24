using Crossroads.Village;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Village;

/// <summary>Raiders come upon the village, in front of the player and with nobody there to see.</summary>
public sealed class RaidTests
{
    private static readonly string[] People = ["guard", "keeper", "folk-1", "folk-2", "folk-3", "folk-4"];

    [Fact]
    public void A_raid_in_front_of_you_leaves_people_lying_and_nobody_dead_until_one_is_killed_on_purpose() => VillagePlay.Run(homely: true, play =>
    {
        play.Village.Raid(9);
        play.Until(() => play.Village.Raiders.Count == 0, 9000, "the end of the raid");
        ActorId[] hit = [.. People.Select(play.Village.Of).Where(who => play.Changes.Any(change => change.Who == who))];
        Assert.True(hit.Length >= 4, $"Only {hit.Length} went down.");
        Recover(play, hit);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_raid_nobody_saw_leaves_everyone_lying_and_nobody_dead(bool savedAtOnce) => VillagePlay.Run(homely: true, play =>
    {
        ActorId[] all = [.. People.Select(play.Village.Of)];
        play.Go(VillagePlay.FarMoor);
        play.Village.RaidUnseen();
        if (savedAtOnce) play.SaveAndLoad();
        play.Go(VillagePlay.Street);
        play.Step(5);
        Assert.All(all, who => Assert.Equal(Fate.Down, play.Village.Roster.StandingOf(who).Fate));
        Recover(play, all);
    });

    /// <summary>The same raid under rules that protect nobody, so it is the protection that kept them alive.</summary>
    [Fact]
    public void Where_nobody_is_protected_the_same_raid_kills() => VillagePlay.Run(homely: false, play =>
    {
        play.Village.Raid(9);
        play.Until(() => play.Village.Raiders.Count == 0, 9000, "the end of the raid");
        Assert.Contains(People.Select(play.Village.Of), who => play.Village.Ledger.FateOf(who) == Fate.Dead);
    });

    /// <summary>They get up, also after a save, and one killed on purpose is the only one who never does.</summary>
    private static void Recover(VillagePlay play, ActorId[] hit)
    {
        Assert.All(People, who => Assert.NotEqual(Fate.Dead, play.Village.Ledger.FateOf(play.Village.Of(who))));
        Assert.Contains(hit, who => play.Village.Ledger.FateOf(who) == Fate.Down);
        play.SaveAndLoad();
        play.Step(5);
        Assert.Contains(hit, who => play.Village.Ledger.FateOf(who) == Fate.Down);
        play.Village.Rest(14);
        play.Step(5);
        Assert.All(hit, who => Assert.Equal(Fate.Alive, play.Village.Ledger.FateOf(who)));

        ActorId keeper = play.Village.Keeper;
        play.Village.Harm.Hurt(keeper, Blow.Everything("a blade", play.Village.Player));
        play.Village.Harm.Hurt(keeper, Blow.Everything("a blade", play.Village.Player));
        Assert.Equal(Fate.Down, play.Village.Ledger.FateOf(keeper));
        play.Village.Harm.KillOnPurpose(keeper, "the story asks for it", play.Village.Player);
        play.SaveAndLoad();
        play.Village.Rest(100);
        play.Step(5);
        Assert.Equal(Fate.Dead, play.Village.Ledger.FateOf(keeper));
        Assert.Equal(play.Village.Of("cousin"), play.Village.Posts.Holder("stall"));
        Assert.Equal([keeper], play.Changes.Where(change => change.Is == Fate.Dead && People.Contains(play.Village.NameOf(change.Who))).Select(change => change.Who));
    }
}
