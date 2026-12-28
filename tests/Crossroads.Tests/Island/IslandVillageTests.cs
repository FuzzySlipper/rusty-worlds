using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Tests.Towns;
using Crossroads.Towns;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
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
        // The same in the walled village, where houses have a second floor over the furniture.
        host.Call(_ => scene.GoToVillage(true));
        Arrive(host, stage, scene);
        for (int number = 2; number <= 3; number++)
        {
            LaidTown next = scene.Land!.Walls!.Stands(number)!;
            foreach (Vector3 at in next.Houses.Select(house => house.At(new(0, 0, HouseKind.Thick / 2 - HouseKind.Of(house.Kind).Deep / 2))).Where(at => host.Call(_ => scene.Ground.Fits(stage.Player.Upright, at + new Vector3(0, .05f, 0)))).Take(1).ToArray())
                Over(at, () => scene.HaveWalled(number));
            Assert.Equal(next.Name, life.Laid!.Name);
        }
        LaidTown walled = life.Laid!;
        foreach (LaidHouse house in walled.Houses.DistinctBy(house => house.Kind).Where(house => HouseKind.Of(house.Kind).Parts.Length > 0))
            foreach (Vector3 at in TownPeopleTests.InHouse(house))
            {
                host.Call(_ => life.Burn(house.Number, true));
                Over(at, () => life.Burn(house.Number, false));
            }
        Over(walled.WaysIn[0].At.Feet, () => life.Shut(true));
        host.Call(_ => { life.Shut(false); life.Open(walled.Middle + new Vector3(-50, 0, 0)); });
        Over(life.Town!.Plan!.WaysIn.Single(way => way.Name == LaidTown.Gap).At.Feet, () => life.Open(null));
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

    /// <summary>You fire at the well, and by noon the guard's notice hangs there: it is seen among the things of the island, read and torn down by typing.</summary>
    [Fact]
    public void The_notice_is_seen_and_can_be_read_and_torn_down_by_typing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        host.Call(_ => scene.GoToVillage());
        Arrive(host, stage, scene);
        Vector3 before = host.Call(_ =>
        {
            Assert.Null(stage.Ask(new("fire")));
            Assert.Empty(Notices());
            Assert.Null(scene.PassTo(12.5).Not);
            Thing notice = Assert.Single(Notices());
            Assert.Equal($"island {scene.Seed}", notice.Place);
            Vector3 away = Vector3.Normalize((notice.Feet - scene.Life.Laid!.Middle) with { Y = 0 });
            return notice.Feet with { Y = scene.Life.Laid.Middle.Y } + away;
        });
        host.Call(_ => scene.Brings(before, 0));
        Arrive(host, stage, scene);
        host.Call(_ =>
        {
            Assert.Null(stage.Ask(new("read", "notice")));
            stage.Step(1f / 60);
            Assert.StartsWith("The notice says: ", scene.Life.Heard);
            Assert.Null(stage.Ask(new("tear", "notice")));
            stage.Step(1f / 60);
            Assert.Empty(Notices());
            Assert.False(scene.Life.Talk.Hangs);
            stage.Dispose();
        });

        Thing[] Notices()
        {
            List<Thing> all = [];
            scene.About(all);
            return [.. all.Where(one => one.Id == TownTalk.Notice)];
        }
    }

    /// <summary>You fire at the well, help up whoever you have hit, and say that you are sorry, all of it by typing.</summary>
    [Fact]
    public void Whoever_was_hit_is_helped_up_and_told_that_you_are_sorry_by_typing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        host.Call(_ => scene.GoToVillage());
        Arrive(host, stage, scene);
        ActorId hit = default;
        Vector3 beside = host.Call(_ =>
        {
            Assert.Null(stage.Ask(new("fire")));
            hit = scene.Life.Answers.Shots[^1].Hit!.Value;
            return scene.Life.Roster.StandingOf(hit).Feet + Vector3.UnitX;
        });
        host.Call(_ => scene.Brings(beside, 0));
        Arrive(host, stage, scene);
        host.Call(_ =>
        {
            string name = scene.Life.NameOf(hit);
            Assert.NotNull(stage.Ask(new("sorry", name)));
            Assert.Null(stage.Ask(new("raise", name)));
            stage.Step(1f / 60);
            Assert.Equal($"You help {name} up.", scene.Life.Heard);
            Assert.True(scene.Life.Answers.IsUp(hit));
            Assert.Null(stage.Ask(new("sorry", name)));
            stage.Step(1f / 60);
            Assert.StartsWith($"{name} ", scene.Life.Heard);
            Assert.Contains($"{name}: liking 4, fear 0, for you helped me up", scene.Life.Feelings.Tells());
            stage.Dispose();
        });
    }

    /// <summary>You fire at the well, and ask whoever stands nearest what they know, from whom, and whether they mind, all of it by typing.</summary>
    [Fact]
    public void The_villagers_are_asked_by_typing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        host.Call(_ => scene.GoToVillage());
        Arrive(host, stage, scene);
        ActorId hit = default;
        Vector3 beside = host.Call(_ =>
        {
            Assert.Null(stage.Ask(new("fire")));
            hit = scene.Life.Answers.Shots[^1].Hit!.Value;
            return scene.Life.Roster.StandingOf(hit).Feet + Vector3.UnitX;
        });
        host.Call(_ => scene.Brings(beside, 0));
        Arrive(host, stage, scene);
        host.Call(_ =>
        {
            string name = scene.Life.NameOf(hit);
            Assert.Null(stage.Ask(new("raise", name)));
            Assert.Equal("They haven't told you anything yet.", stage.Ask(new("who-told", name))?.Why);
            Assert.Equal($"{name}: \"I was shot. Who it was I can't say.\"", Asks("ask"));
            Assert.Equal($"{name}: \"From nobody. I was here myself.\"", Asks("who-told"));
            Assert.Equal($"{name}: \"No. You helped me up. I haven't forgotten that.\"", Asks("mind"));
            Assert.Contains(scene.Life.Asking.Heard(), line => line.Contains($"Told by {name}", StringComparison.Ordinal));
            stage.Dispose();

            string? Asks(string verb)
            {
                Assert.Null(stage.Ask(new(verb, name)));
                stage.Step(1f / 60);
                return scene.Life.Heard;
            }
        });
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
