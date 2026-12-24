using Crossroads.Village;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Village;

/// <summary>How many blows someone has struck, which their dice go by, is kept while there is something else to keep of them.</summary>
public sealed class BlowsTests
{
    [Fact]
    public void The_count_of_someones_blows_keeps_nobody_in_the_save() => VillagePlay.Run(homely: false, play =>
    {
        ActorId guard = play.Village.Guard, folk = play.Village.Of("folk-1"), wolf = play.Village.Of("wolf-1");
        for (int i = 0; i < 3; i++) foreach (ActorId one in (ActorId[])[guard, folk]) play.Village.BlowOf(one, Crossroads.Village.Village.Sword, wolf);
        play.Village.Harm.Hurt(guard, new Blow(1, "a fall"));
        Assert.Equal(new Dictionary<string, int> { ["folk-1"] = 3, ["guard"] = 3 }, play.Village.Save().People.Blows);

        // Here both counts are kept, also through a save.
        play.SaveAndLoad();
        Assert.Equal(3, play.Village.Save().People.Blows["folk-1"]);

        // Out of the player's sight the guard's wound still is worth an entry, and with it the count. Folk-1 is as ever.
        play.Go(VillagePlay.FarMoor);
        play.Until(() => play.Village.Roster.PresenceOf(play.Village.Of("folk-1")) == Presence.Away && play.Village.Roster.PresenceOf(play.Village.Guard) == Presence.Away, 600, "both are away");
        Assert.Equal(3, play.Village.Save().People.Blows["guard"]);
        Assert.False(play.Village.Save().People.Blows.ContainsKey("folk-1"));
        Assert.DoesNotContain(play.Village.Save().People.Ledger.Entries, entry => entry.Id == folk);
    });
}
