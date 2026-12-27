using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Tests.Towns;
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

        void Arrive() => IslandVillageTests.Arrive(host, stage, scene);
    }

    /// <summary>
    /// Whatever has something solid come up where the player stands, they are beside it before their next step. The Engine moves nobody who is in a wall, and the game would stop.
    /// </summary>
    [Fact]
    public void Whoever_is_built_over_is_set_down_beside_it()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        host.Call(_ => scene.GoToVillage());
        Arrive(host, stage, scene);
        TownLife life = scene.Life;
        LaidTown town = life.Laid!;

        // The well, a bench, a bed of beans and whatever else stands in the open, and the back wall of a house, where there was the farm before.
        Vector3[] open = [.. town.Outside.Where(box => box.Centre.Y - box.Size.Y / 2 < town.Middle.Y + .1f).Select(box => box.Centre with { Y = town.Middle.Y })];
        host.Call(_ => scene.HaveVillage(Farm.Name));
        Vector3[] free = [.. open.Where(IsFree), .. town.Houses.Select(house => house.At(new(0, 0, HouseKind.Thick / 2 - HouseKind.Of(house.Kind).Deep / 2))).Where(IsFree).Take(2)];
        Assert.True(free.Length > 6, $"The farm leaves only {free.Length} of {open.Length} free.");
        foreach (Vector3 at in free)
        {
            host.Call(_ => scene.HaveVillage(Farm.Name));
            Over(at, () => scene.HaveVillage(OldVillage.Name));
        }
        // A house that has burnt down and stands again.
        foreach (Vector3 at in TownPeopleTests.InHouse(town.House(5)))
        {
            host.Call(_ => life.Burn(5, true));
            Over(at, () => life.Burn(5, false));
        }
        // The gate, and the hole in the wall.
        Over(town.WaysIn[0].At.Feet, () => life.Shut(true));
        host.Call(_ => { life.Shut(false); life.Open(town.Middle + new Vector3(-40, 0, -10)); });
        Over(life.Town!.Plan!.WaysIn.Single(way => way.Name == LaidTown.Gap).At.Feet, () => life.Open(null));
        // Whoever is sent into a wall that stands already comes to stand beside it.
        Vector3 wall = Vector3.Lerp(town.Walls[0].Line[0], town.Walls[0].Line[1], .4f);
        host.Call(_ => scene.Brings(wall, 0));
        Arrive(host, stage, scene);
        Assert.True(HasRoom());
        Assert.InRange(Vector3.Distance(wall, stage.Player.Feet), .1f, 2);
        // The shelter is built where they stand, with the trail that leads there.
        Box side = scene.Land!.Trail!.Built().Where(box => box.Size.Y > 1.5f).MinBy(box => Vector3.Distance(box.Centre, scene.Land.Trail.Door));
        Assert.True(host.Call(_ => scene.HaveTrail(false)));
        Arrive(host, stage, scene);
        host.Call(_ => scene.Brings(side.Centre, 0));
        Arrive(host, stage, scene);
        Over(stage.Player.Feet, () => scene.HaveTrail(true), atOnce: false);
        host.Call(_ => stage.Dispose());

        bool IsFree(Vector3 at) => host.Call(_ => scene.Ground.Fits(stage.Player.Upright, at with { Y = town.Middle.Y + .05f }));

        void Over(Vector3 at, Action comesUp, bool atOnce = true)
        {
            host.Call(_ => scene.Brings(at, 0));
            Arrive(host, stage, scene);
            Assert.InRange(Vector3.Distance(at, stage.Player.Feet), 0, .5f);
            host.Call(_ => comesUp());
            if (atOnce) Assert.False(HasRoom(), $"Nothing comes up at {at}.");
            Arrive(host, stage, scene);
            Assert.True(HasRoom());
            Assert.InRange(Vector3.Distance(at, stage.Player.Feet), 0, 3);
            Assert.True(host.Call(_ => scene.Ground.Fits(IslandDog.Body, scene.Dog!.Feet + new Vector3(0, .02f, 0))));
            // They can walk on.
            Vector3 before = stage.Player.Feet;
            ulong step = 0;
            host.Call(_ => { for (; step < 30; step++) Assert.True(stage.Step(1f / 60)); });
            Assert.InRange(Vector3.Distance(before, stage.Player.Feet), 0, .2f);
        }

        bool HasRoom() => host.Call(_ => scene.Ground.Fits(stage.Player.Upright, stage.Player.Feet + new Vector3(0, .02f, 0)) && !(scene.Ground.FloorUnder(stage.Player.Feet, .3f, 0) > stage.Player.Feet.Y + .03f));
    }

    private static void Arrive(EngineTestHost host, Stage stage, IslandScene scene)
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
