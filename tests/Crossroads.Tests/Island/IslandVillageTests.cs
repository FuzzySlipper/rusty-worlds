using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Towns;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Towns;

namespace Crossroads.Tests.Island;

/// <summary>A village stands beyond the shelter, on ground of its own, and twelve people live in it while the player is near.</summary>
public sealed class IslandVillageTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(17)]
    public void Its_ground_is_level_and_a_road_goes_there_from_the_shelter(int seed)
    {
        IslandLand land = KeptIslands.Land((ulong)seed);
        if (land.Village is not IslandVillage village)
        {
            Assert.Null(land.Trail);
            return;
        }
        for (int way = 0; way < 16; way++)
            foreach (float off in (float[])[0, 20, OldVillage.Radius])
            {
                Vector3 at = village.Middle + new Vector3(MathF.Sin(way * MathF.PI / 8), 0, MathF.Cos(way * MathF.PI / 8)) * off;
                Assert.Equal(village.Middle.Y, land.Height(at.X, at.Z), .01);
            }
        Assert.True(village.Road.Steepest <= .141 && village.Road.Crossings.Count == 0);
        // The road comes to the gate, and the way to the well is trodden from there.
        LaidTown town = village.Stands(OldVillage.Name);
        Vector3 gate = town.WaysIn[0].At.Feet;
        Assert.True(land.At(gate.X, gate.Z).RoadShare > .5, "The road passes the gate by.");
        Assert.Equal(1, village.Trodden(town.Middle.X, town.Middle.Z));
    }

    [Fact]
    public void Whoever_comes_there_finds_its_people_and_they_go_when_the_player_is_far()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        // One begins far from it.
        Assert.False(scene.Life.IsHere);
        Vector3 begins = stage.Player.Feet;

        Assert.True(host.Call(_ => scene.GoToVillage()));
        Arrive();
        Assert.True(scene.Life.IsHere);
        LaidTown town = scene.Life.Laid!;
        foreach (ActorId who in scene.Life.People) Assert.InRange(Vector3.Distance(scene.Life.Roster.StandingOf(who).Feet, town.Middle), 0, town.Radius);
        Assert.Equal([], TownFaults.Of(scene.Life.Town!).Select(fault => fault.Says));

        // Another village on the same ground, while the player stands in the middle of the first and before a step is taken.
        host.Call(_ => scene.Brings(town.Middle + new Vector3(4, 0, 4), 0));
        Arrive();
        host.Call(_ =>
        {
            Assert.True(scene.HaveVillage(Farm.Name));
            Assert.NotEqual(Presence.Away, scene.Life.Roster.PresenceOf(scene.Life.Player));
        });
        Arrive();
        Assert.Equal((true, Farm.Name), (scene.Life.IsHere, scene.Life.PlaceAt(scene.Life.Roster.StandingOf(scene.Life.Player).Feet)));

        host.Call(_ => scene.Brings(begins, 0));
        Arrive();
        Assert.False(scene.Life.IsHere);
        Assert.All(scene.Life.People, who => Assert.Equal(Presence.Away, scene.Life.Roster.PresenceOf(who)));
        host.Call(_ => stage.Dispose());

        void Arrive()
        {
            Loaded.Wait(host, () => stage);
            for (int i = 0; i < 5 || scene.Life.Grid is { Usable: false }; i++)
            {
                Assert.True(i < 20_000, "The ways about the village are never found.");
                host.Call(_ => stage.Step(1f / 60));
                Thread.Sleep(1);
            }
            host.Call(_ => stage.Step(1f / 60));
        }
    }
}
