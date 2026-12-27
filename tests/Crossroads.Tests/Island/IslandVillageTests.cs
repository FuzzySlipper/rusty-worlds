using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Towns;
using Rusty.Engine.Debugging;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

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

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(17)]
    public void The_land_lies_under_the_walled_village_and_a_road_comes_to_its_gate(int seed)
    {
        IslandLand land = KeptIslands.Land((ulong)seed);
        if (land.Trail is null)
        {
            Assert.Null(land.Walls);
            return;
        }
        Assert.NotNull(land.Walls);
        WalledGround site = land.Walls.Ground;
        Assert.InRange(site.Cells.Max(one => one.Height) - site.Cells.Min(one => one.Height), 3, 10);
        // Under every square and its strip the land lies a little lower than the floor, so it never comes up through that.
        foreach ((Vector2 off, Vector2 size, _) in site.Terraces())
            for (float x = -.5f; x <= .5f; x += .1f)
                for (float z = -.5f; z <= .5f; z += .1f)
                {
                    Vector3 at = site.At(off + new Vector2(x, z) * size * .999f);
                    float floor = site.FloorAt(at.X, at.Z)!.Value;
                    Assert.InRange(floor - land.Height(at.X, at.Z), .05, 3.4);
                    Assert.Equal(floor, land.Walks(at.X, at.Z).Height, .001);
                }
        Assert.True(land.Walls.Road.Steepest <= .141 && land.Walls.Road.Crossings.Count == 0);
        for (int number = 1; number <= 12; number++)
        {
            LaidTown? town = land.Walls.Stands(number);
            Assert.True(town is not null, $"There is no walled village {number} on island {seed}.");
            Vector3 gate = town.WaysIn[0].At.Feet, before = gate - Facing.Forward(town.WaysIn[0].At.Yaw) * 4;
            Assert.True(land.At(before.X, before.Z).RoadShare > .5, "The road passes the gate by.");
            Assert.InRange((float)land.Walks(before.X, before.Z).Height - gate.Y, -.6, .6);
        }
    }

    [Fact]
    public void The_twelve_live_in_whichever_village_the_player_is_near()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        LaidTown[] towns = [.. scene.Life.Standing];
        Assert.Equal(2, towns.Length);
        for (int i = 0; i < 3; i++)
        {
            bool walls = i % 2 == 0;
            LaidTown town = towns.Single(one => one.IsStone == walls);
            Assert.True(host.Call(_ => scene.GoToVillage(walls)));
            Arrive(host, stage, scene);
            Assert.Equal((true, town.Name), (scene.Life.IsHere, scene.Life.Laid!.Name));
            foreach (ActorId who in scene.Life.People) Assert.InRange(Vector3.Distance(scene.Life.Roster.StandingOf(who).Feet, town.Middle), 0, town.Radius);
            Assert.Equal([], TownFaults.Of(scene.Life.Town!).Select(fault => fault.Says));
        }
        // Another number, while the player stands in the market of the first.
        host.Call(_ => Assert.True(scene.HaveWalled(2)));
        Arrive(host, stage, scene);
        Assert.Equal((true, WalledVillage.Called(2)), (scene.Life.IsHere, scene.Life.Laid!.Name));
        host.Call(_ => stage.Dispose());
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
        Arrive(host, stage, scene);
        Assert.True(scene.Life.IsHere);
        LaidTown town = scene.Life.Laid!;
        foreach (ActorId who in scene.Life.People) Assert.InRange(Vector3.Distance(scene.Life.Roster.StandingOf(who).Feet, town.Middle), 0, town.Radius);
        Assert.Equal([], TownFaults.Of(scene.Life.Town!).Select(fault => fault.Says));

        // Another village on the same ground, while the player stands in the middle of the first and before a step is taken.
        host.Call(_ => scene.Brings(town.Middle + new Vector3(4, 0, 4), 0));
        Arrive(host, stage, scene);
        host.Call(_ =>
        {
            Assert.True(scene.HaveVillage(Farm.Name));
            Assert.NotEqual(Presence.Away, scene.Life.Roster.PresenceOf(scene.Life.Player));
        });
        Arrive(host, stage, scene);
        Assert.Equal((true, Farm.Name), (scene.Life.IsHere, scene.Life.PlaceAt(scene.Life.Roster.StandingOf(scene.Life.Player).Feet)));

        host.Call(_ => scene.Brings(begins, 0));
        Arrive(host, stage, scene);
        Assert.False(scene.Life.IsHere);
        Assert.All(scene.Life.People, who => Assert.Equal(Presence.Away, scene.Life.Roster.PresenceOf(who)));
        host.Call(_ => stage.Dispose());
    }

    /// <summary>Walls, houses and gates can come to stand where the player is.</summary>
    [Fact]
    public void Whoever_is_built_over_is_set_down_beside_it()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        TownDebugModule tools = new(() => stage);
        host.Call(_ => scene.GoToVillage(true));
        Arrive(host, stage, scene);
        // In the gate, and where the wall is open.
        StandIn(scene.Life.Laid!.WaysIn[0].At.Feet);
        Do(() => tools.Gates(true));
        Do(() => tools.Gates(false));
        Do(() => tools.Gap(true));
        StandIn(scene.Life.Town!.Plan!.WaysIn.Single(way => way.Name == LaidTown.Gap).At.Feet);
        Do(() => tools.Gap(false));
        // Under the back wall of a house in the next village.
        for (int number = 2; number <= 3; number++)
        {
            LaidTown next = scene.Land!.Walls!.Stands(number)!;
            StandIn(next.Houses.Select(house => house.At(new(0, 0, HouseKind.Of(house.Kind).Deep / -2 + .1f))).First(at => host.Call(_ => scene.Ground.Fits(stage.Player.Upright, at + new Vector3(0, .05f, 0)))));
            Do(() => tools.Walled(number));
            Assert.Equal(next.Name, scene.Life.Laid!.Name);
        }
        host.Call(_ => stage.Dispose());

        void StandIn(Vector3 at)
        {
            host.Call(_ => scene.Brings(at, 0));
            Arrive(host, stage, scene);
        }

        void Do(Func<DebugCommandResult> does)
        {
            Vector3 before = stage.Player.Feet;
            host.Call(_ => Assert.Equal(DebugCommandStatus.Success, does().Status));
            Arrive(host, stage, scene);
            Assert.InRange(Vector3.Distance(before, stage.Player.Feet), 0, 6);
            Assert.True(host.Call(_ => scene.Ground.Fits(stage.Player.Upright, stage.Player.Feet + new Vector3(0, .02f, 0))));
        }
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
