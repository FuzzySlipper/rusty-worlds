using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>What the two games had already fixed that needs a pack, a floor or a picture to show. The rest is tested in Worlds.</summary>
public sealed class FixesTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Someone_whose_things_were_taken_is_not_given_them_again(bool saved) => VillagePlay.Run(homely: true, play =>
    {
        ActorId keeper = play.Village.Keeper;
        play.Step(5);
        Held had = play.Village.Search(keeper);
        Assert.Equal(new Held([new("apple", 6), new("coin", 12)], [new("hammer", 1)]), had);
        play.Go(VillagePlay.FarMoor);
        if (saved) play.SaveAndLoad();
        play.Go(VillagePlay.Street);
        Assert.Equal(Presence.Awake, play.Village.Roster.PresenceOf(keeper));
        Assert.Equal(Held.Nothing, play.Village.PackOf(keeper));
        Assert.Equal(had with { Stacks = [new("apple", 6), new("bandage", 3), new("coin", 12)] }, play.Village.PackOf(play.Village.Player));
    });

    [Fact]
    public void Everyone_stands_on_the_ground_before_their_first_step() => VillagePlay.Run(homely: true, play =>
    {
        ActorId guard = play.Village.Guard;
        play.Step(2);
        // Set down from a spot that hangs above the floor.
        play.Village.TakeAway(guard, "for the test");
        play.Step();
        play.Village.Roster.Send(guard, Whereabouts.At(new Spot(VillageMap.Village, VillageMap.GatePost + Vector3.UnitY * .4f)));
        play.Village.Roster.Step(play.Village.Roster.Now + 1);
        Assert.Equal(0, play.Village.Roster.StandingOf(guard).Feet.Y, 3);
        Assert.All(play.Village.Roster.Here, who => Assert.Equal(0, play.Village.Roster.StandingOf(who).Feet.Y, 2));
    });

    [Fact]
    public void A_roof_does_not_lift_whoever_is_beneath_it() => VillagePlay.Run(homely: true, play =>
    {
        ActorId keeper = play.Village.Keeper;
        play.Step(5);
        play.Village.Roster.Send(keeper, Whereabouts.At(VillageMap.SpotAt(new Vector3(9, 0, 10))));
        play.Until(() => Vector3.Distance(VillageMap.Stall, play.Village.Roster.StandingOf(keeper).Feet) < .6f, 1200, "her walking back under her awning");
        Assert.Equal(0, play.Village.Roster.StandingOf(keeper).Feet.Y, 2);
        play.SaveAndLoad();
        play.Step(5);
        Assert.Equal(0, play.Village.Roster.StandingOf(keeper).Feet.Y, 2);
    });

    [Fact]
    public void Whoever_went_into_the_inn_comes_out_of_the_inn() => VillagePlay.Run(homely: true, play =>
    {
        ActorId keeper = play.Village.Keeper;
        play.Rest(10.95);
        play.Step(5);
        Assert.False(OutOfSight(play, keeper));
        play.Until(() => OutOfSight(play, keeper), 1800, "her going in");
        Assert.True(Vector3.Distance(VillageMap.Inn, play.Village.Roster.StandingOf(keeper).Feet) < 1.3f);

        // Neither struck nor found while she is in, and out by the same door in the morning.
        play.Rest(24 + 6.9 - VillageMap.HourOf(play.Village.Roster.Now));
        play.Step(5);
        Assert.True(OutOfSight(play, keeper));
        play.Until(() => !OutOfSight(play, keeper), 900, "her coming out");
        Assert.InRange(VillageMap.HourOf(play.Village.Roster.Now), 6.9, 7.5);
        Assert.True(Vector3.Distance(VillageMap.Inn, play.Village.Roster.StandingOf(keeper).Feet) < 1.3f);
        play.Until(() => Vector3.Distance(VillageMap.Stall, play.Village.Roster.StandingOf(keeper).Feet) < 1, 1800, "her standing at her stall");
    });

    /// <summary>The same raid, once drawn at every step and once never: nothing about the picture reaches the fight.</summary>
    [Fact]
    public void How_anyone_is_drawn_does_not_change_the_fight()
    {
        Assert.Equal(Fight(drawn: false), Fight(drawn: true));

        static string Fight(bool drawn)
        {
            using EngineTestHost host = Loaded.Host();
            string seen = "";
            host.Call(engine =>
            {
                using VillageScene scene = new(new Making(engine, new()), new MortalRules(seed: 7), raiders: 6);
                for (int i = 0; i < 600; i++)
                {
                    scene.Look(-Vector3.UnitZ);
                    scene.Step(VillagePlay.Seconds, scene.PlayerFeet);
                    if (drawn) scene.Publish();
                }
                seen = scene.Observe().ToJsonString();
                Assert.Contains(nameof(Fate.Dead), seen);
            });
            return seen;
        }
    }

    private static bool OutOfSight(VillagePlay play, ActorId who) => play.Village.Roster.TryGet(who, out Actor? actor) && actor.Has<OutOfSight>();
}
