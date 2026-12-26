using System.Numerics;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Village;
using Crossroads.Tests.Parish;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace Crossroads.Tests.Scenes;

/// <summary>A developer jumps about in the scenes.</summary>
public sealed class JumpingTests
{
    private static JumpDebugModule Jumps(Stage stage)
    {
        Jumps jumps = new(new Jumping(stage));
        return new(() => jumps, stage.Meddling);
    }

    [Fact]
    public void In_the_street_the_player_stands_by_every_door_person_and_thing_and_the_world_goes_on() => Loaded.InTheWindow("street", (product, window) =>
    {
        window.Tap(KeyboardControl.KeyT);
        JumpDebugModule jump = Jumps(product.Stage);
        List<RustyWorlds.Playing.Thing> things = [];
        product.Stage.Scene.About(things);
        foreach (string name in things.Select(one => one.Name).Distinct())
        {
            DebugCommandResult came = jump.To(name);
            if (came.Status != DebugCommandStatus.Success)
            {
                Assert.StartsWith("There is no", came.Message);
                continue;
            }
            Vector3 stood = product.Stage.Player.Feet;
            window.Update(3);
            Assert.InRange(Vector3.Distance(product.Stage.Player.Feet, stood), 0, .3f);
        }
        foreach (string name in new[] { "shop-door", "house-door", "inn-door", "keeper", "fox" }) Assert.Equal(DebugCommandStatus.Success, jump.To(name).Status);
        Assert.Equal(DebugCommandStatus.Success, jump.Bring("keeper").Status);
        Vector3 before = product.Stage.Player.Feet;
        window.Update(2);
        Crossroads.Street.Street street = ((StreetScene)product.Stage.Scene).Street;
        Assert.InRange(Vector3.Distance(street.Roster.StandingOf(street.Of("keeper")).Feet, before), 1, 3);
    });

    [Fact]
    public void At_night_the_player_stands_upstairs_and_on_the_stairs_as_well_as_under_them() => Loaded.InTheWindow("night", (product, window) =>
    {
        window.Tap(KeyboardControl.KeyT);
        JumpDebugModule jump = Jumps(product.Stage);
        Crossroads.Street.Street street = ((StreetScene)product.Stage.Scene).Street;
        float up = StreetMap.LoftFloor;
        foreach ((float x, float y, float z, float floor) in new[] { (-7.6f, up, -.6f, up), (-7.6f, 0, -.6f, 0), (-10, 1.4f, -1.3f, 1.6f) })
        {
            Assert.Equal(DebugCommandStatus.Success, jump.At(x, y, z).Status);
            window.Update(3);
            Assert.InRange(product.Stage.Player.Feet.Y, floor - .1f, floor + .1f);
        }
        // Under the stairs there is no room.
        Assert.Equal("You can't stand at -10.0 0.0 -1.3. Something solid is in the way.", jump.At(-10, 0, -1.3).Message);
        // The keeper sleeps upstairs, and from down in the shop one gets there too.
        foreach ((string name, float floor) in new[] { ("watchman", 0f), ("dog", 0), ("neighbour", 0), ("shelf", 0), ("keeper", up) })
        {
            Assert.Equal(DebugCommandStatus.Success, jump.To(name).Status);
            // On her bed is by the keeper too.
            Assert.InRange(product.Stage.Player.Feet.Y, floor - .1f, floor + .5f);
        }
        Assert.Equal(DebugCommandStatus.Success, jump.Bring("dog").Status);
        window.Update(1);
        Assert.InRange(street.Roster.StandingOf(street.Of("dog")).Feet.Y, up - .1f, up + .5f);
    });

    /// <summary>Whoever is away is measured as they will be made when they come.</summary>
    [Fact]
    public void Everybody_in_the_street_is_as_large_as_is_said_of_them() => Loaded.InTheWindow("night", (product, _) =>
    {
        StreetScene scene = (StreetScene)product.Stage.Scene;
        Crossroads.Street.Street street = scene.Street;
        foreach (ActorId who in street.Roster.Here) if (who != street.Player) Assert.Equal(street.Roster.StandingOf(who).Body, scene.BodyOf(who));
        Assert.True(scene.BodyOf(street.Of("dog"))!.Value.Height < scene.BodyOf(street.Of("watchman"))!.Value.Height);
    });

    [Fact]
    public void In_the_village_the_hour_is_set_by_letting_the_time_pass() => Loaded.InTheWindow("village", (product, window) =>
    {
        JumpDebugModule jump = Jumps(product.Stage);
        Crossroads.Village.Village village = ((VillageScene)product.Stage.Scene).Village;
        double before = village.Hours.Now;
        Assert.StartsWith("It is 22:00.", jump.Hour(22).Message);
        Assert.Equal(22, VillageMap.HourOf(village.Hours.Now), .01);
        Assert.InRange(village.Hours.Now - before, 1, VillageMap.Day);
        Assert.Null(village.Hours.Clock.Passage);
        // The world is held while a developer types in a game that waits, and that doesn't hold them up.
        product.Stage.Paused = true;
        Assert.NotNull(product.Stage.Play.HeldBy);
        Assert.StartsWith("It is 23:00.", jump.Hour(23).Message);
        Assert.NotNull(product.Stage.Play.HeldBy);
        product.Stage.Paused = false;
        double evening = village.Hours.Now;
        DebugCommandResult came = jump.Hour(7);
        if (came.Status == DebugCommandStatus.Success) Assert.Equal(7, VillageMap.HourOf(village.Hours.Now), .01);
        else Assert.Contains(" now.", came.Message);
        Assert.True(village.Hours.Now > evening);
    });

    [Theory]
    [InlineData("wagon")]
    [InlineData("note")]
    public void On_the_road_the_hour_is_set_the_same_way(string scene) => Loaded.InTheWindow(scene, (product, _) =>
    {
        Crossroads.Wagon.WagonGame game = ((Crossroads.Wagon.WagonScene)product.Stage.Scene).Game;
        double before = game.Clock.Now;
        Assert.StartsWith("It is 12:30.", Jumps(product.Stage).Hour(12.5).Message);
        Assert.Equal(12.5 * 3600, game.Clock.Now % (24 * 3600), 1.0);
        Assert.True(game.Clock.Now > before);
        Assert.Null(game.Clock.Passage);
    });

    [Fact]
    public void An_hour_that_is_broken_off_on_the_way_has_changed_the_game() => Loaded.InTheWindow("village", (product, _) =>
    {
        Stage stage = product.Stage;
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        Assert.NotNull(village.Bodies.Give(village.Player, Ailments.Venom, 1000, lasts: 5 * VillageMap.Day, by: village.Of("guard")));
        double before = village.Hours.Now;
        DebugCommandResult came = Jumps(stage).Hour(22);
        Assert.Equal(DebugCommandStatus.InvalidArguments, came.Status);
        Assert.EndsWith(Meddling.Says, came.Message);
        Assert.True(village.Hours.Now > before);
        Assert.True(stage.Meddling.Happened);
        // Now it is refused before anything happens, and in the next game that doesn't count.
        stage.Meddling.Begin();
        before = village.Hours.Now;
        Assert.StartsWith("You are d", Jumps(stage).Hour(22).Message);
        Assert.Equal((before, false), (village.Hours.Now, stage.Meddling.Happened));
    });

    /// <summary>The passage is 1.3 m high. The player crouches in it, and the guard, who is on the heath, is taller than anybody.</summary>
    [Fact]
    public void Nobody_is_brought_from_far_away_to_where_only_the_player_fits() => TripsTests.Play((stage, scene) =>
    {
        TripsTests.Pass(stage, 30);
        TripsTests.Do(stage, "crouch");
        TripsTests.Pass(stage, 5);
        TripsTests.Arrive(stage, "visit passage");
        ActorId guard = stage.Scene.Inspector!.Find("guard")!.Value;
        Assert.Equal(Presence.Away, scene().Roster.PresenceOf(guard));
        Spot? was = scene().Roster.Where(guard);
        Vector3 feet = stage.Player.Feet;
        Assert.Equal("Something solid is in the way.", Last(Jumps(stage).Put("guard", feet.X, feet.Y, feet.Z).Message));
        Assert.Equal("Something solid is in the way.", Last(Jumps(stage).Bring("guard").Message));
        TripsTests.Pass(stage, 5);
        Assert.Equal((was, false), (scene().Roster.Where(guard), stage.Meddling.Happened));

        static string Last(string said) => said[(said.IndexOf(". ", StringComparison.Ordinal) + 2)..];
    });

    [Fact]
    public void A_game_somebody_jumped_in_saves_itself_only_once_it_is_begun_or_loaded_again() => Loaded.Play("village", stage =>
    {
        stage.Saves.Autosave.Ask(Saves.Arriving);
        TripsTests.Pass(stage, 1300);
        int kept = stage.Saves.Kept.Count;
        Assert.True(kept > 0);
        TripsTests.Do(stage, "save");
        Assert.EndsWith(Meddling.Says, Jumps(stage).On(1).Message);
        stage.Saves.Autosave.Ask(Saves.Arriving);
        TripsTests.Pass(stage, 1300);
        stage.Saves.Quit();
        Assert.Equal(kept + 1, stage.Saves.Kept.Count);
        // The same game goes on from a save of its own, and is still the one somebody jumped in.
        stage.Reload();
        Assert.True(stage.Meddling.Happened);
        stage.Start("village");
        Assert.False(stage.Meddling.Happened);
    });
}
