using System.Numerics;
using Crossroads.Village;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Village;

/// <summary>
/// One shopkeeper from her stall and back to it, under two sets of rules that share nothing. Everything the player does is
/// done with the same keys as in the window.
/// </summary>
public sealed class StoryTests
{
    private static readonly HeldTool Hammer = new("hammer", 1);
    private static readonly Vector3 AtTheStall = VillageMap.Stall + new Vector3(1.5f, 0, 0), QuietMoor = new(-13, 0, -19);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_shopkeeper_is_attacked_fights_back_makes_peace_joins_and_goes_home(bool homely) => VillagePlay.Run(homely, play =>
    {
        ActorId keeper = play.Village.Keeper, cousin = play.Village.Of("cousin"), player = play.Village.Player;
        play.Go(AtTheStall);
        play.Step(30);
        Assert.Equal(keeper, play.Village.Posts.Holder("stall"));
        Assert.True(Vector3.Distance(VillageMap.Stall, play.Village.Roster.StandingOf(keeper).Feet) < 1.5f);

        // Attacked.
        play.Until(() =>
        {
            play.Village.Controls.Hold(Vector3.Zero, play.Village.Roster.StandingOf(keeper).Middle - play.Village.Roster.StandingOf(player).Middle);
            play.Village.Controls.Press("strike");
            return play.Missing(keeper) > 0;
        }, 600, "a blow that hurts her");
        play.Village.Controls.Release();
        Assert.Equal(Attitude.Hostile, play.Village.Ledger.Holds(keeper, player));

        // She fights back, with the hammer from her own pack.
        play.Until(() => play.Missing(player) > 0, 1200, "a blow of hers that hurts the player");
        Assert.True(play.Village.Roster.TryGet(keeper, out Actor? actor));
        Assert.Equal("hammer", actor.Get<Doing>().Attack?.Name);

        // Peace, and she comes along. The wound is what it was, but for what time has mended.
        play.Village.Deal(keeper);
        Assert.Equal("keeper makes peace with you.", play.Village.Outcome);
        (double wound, double at) = (play.Missing(keeper), play.Village.Roster.Now);
        double hurt = play.Missing(player);
        play.Step(120);
        Assert.True(play.Missing(player) <= hurt);
        play.Village.Deal(keeper);
        Assert.Equal("keeper comes with you.", play.Village.Outcome);
        play.Step(5);
        Still("beside the player");
        Assert.Equal(cousin, play.Village.Posts.Holder("stall"));
        Assert.Equal(Presence.Awake, play.Village.Roster.PresenceOf(cousin));

        // Out on the moor, where no wolves are for once, and saved there.
        foreach (string wolf in (string[])["wolf-1", "wolf-2"]) play.Village.Roster.Remove(play.Village.Of(wolf), "this story isn't about them");
        play.Walk(new(8.5f, 0, 9), new(0, 0, 3), new(0, 0, -3), QuietMoor);
        play.Step(10);
        Assert.Equal(Presence.Away, play.Village.Roster.PresenceOf(cousin));
        Assert.Equal(VillageMap.Moor, play.Village.Roster.Where(keeper)?.Place);
        play.SaveAndLoad();
        play.Step(10);
        Assert.Equal(Presence.Awake, play.Village.Roster.PresenceOf(keeper));
        Assert.Equal(player, play.Village.Ledger.WhereaboutsOf(keeper)?.With);
        Still("on the moor after a load");

        // Home again, and at her stall as before.
        play.Walk(new(0, 0, -3), new(0, 0, 3), new(8.5f, 0, 9), AtTheStall);
        play.Step(30);
        Assert.Equal(cousin, play.Village.Posts.Holder("stall"));
        Assert.True(Vector3.Distance(play.Feet, play.Village.Roster.StandingOf(keeper).Feet) < 3);
        // The cousin is at hand as well, so she is spoken to by name.
        play.Village.Part(keeper);
        play.Step(5);
        Assert.Equal(keeper, play.Village.Posts.Holder("stall"));
        Assert.Equal(Presence.Away, play.Village.Roster.PresenceOf(cousin));
        play.Until(() => Vector3.Distance(VillageMap.Stall, play.Village.Roster.StandingOf(keeper).Feet) < 1, 900, "her standing at her stall");
        Still("home");
        play.SaveAndLoad();
        play.Step(5);
        Still("home after a load");
        Assert.True(play.Missing(keeper) > 0);
        Assert.DoesNotContain(play.Changes, change => change.Who == keeper);

        void Still(string where)
        {
            Assert.Equal(keeper, play.Village.Keeper);
            Assert.Contains(Hammer, play.Village.PackOf(keeper).Tools);
            double mended = homely ? (play.Village.Roster.Now - at) / (2 * VillageMap.Day) : 0;
            Assert.True(Math.Abs(wound - mended - play.Missing(keeper)) < 1e-6, $"Her wound {where}: {play.Missing(keeper)}, and it was {wound}, of which {mended} has mended.");
        }
    });
}
