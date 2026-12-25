using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;
using static Crossroads.Tests.Scenes.Window;

namespace Crossroads.Tests.Scenes;

/// <summary>A key has the view fly about in any scene, and nothing in the world knows of it until the player is set down under it.</summary>
public sealed class FlyingTests
{
    public static TheoryData<string> Names => new(SceneList.All.Select(scene => scene.Name));

    [Theory]
    [MemberData(nameof(Names))]
    public void One_key_has_the_view_fly_off_and_come_back_and_the_player_stays_as_they_were(string scene) => Loaded.InTheWindow(scene, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(120);
        string stood = All(stage), body = stage.Player.Everything;
        Vector3 eyes = stage.Player.Eyes;
        window.Tap(Keys.Fly.Key.Keyboard);
        Assert.Equal((true, eyes), (stage.View.IsUp, stage.View.Eyes));
        // The world waits for the player, and flying is nothing that has it go on. Paused it flies as well.
        for (int paused = 0; paused < 2; paused++)
        {
            Vector3 before = stage.View.Eyes;
            stage.Paused = paused == 1;
            window.Send(Down(KeyboardControl.KeyW), Down(KeyboardControl.Space), Mouse(200, -40));
            window.Update(30);
            window.Send(Up(KeyboardControl.KeyW), Up(KeyboardControl.Space));
            Assert.InRange(Vector3.Distance(before, stage.View.Eyes), stage.View.Speed * .4f, stage.View.Speed * .6f);
            Assert.StartsWith($"You fly at {stage.View.Speed:0} m a second, ", stage.Notice);
        }
        stage.Paused = false;
        Assert.Equal((stood, body), (All(stage), stage.Player.Everything));
        // Whoever comes back with a key held down doesn't walk off with it.
        window.Send(Down(KeyboardControl.KeyW));
        window.Tap(Keys.Fly.Key.Keyboard);
        window.Update(30);
        window.Send(Up(KeyboardControl.KeyW));
        Assert.False(stage.View.IsUp);
        Assert.Equal((stood, body), (All(stage), stage.Player.Everything));
        Assert.DoesNotContain("You fly", stage.Notice);
        Assert.Null(stage.Play.TakenBy);
    });

    /// <summary>The same half minute twice, once with the view up all the time: the raid, the shopkeeper, the wolf and the wagon do the same.</summary>
    [Theory]
    [InlineData("raid")]
    [InlineData("street")]
    [InlineData("parish")]
    [InlineData("island")]
    [InlineData("wagon")]
    public void The_world_goes_on_as_if_nobody_flew(string scene)
    {
        Assert.Equal(Lived(flies: false), Lived(flies: true));

        string Lived(bool flies)
        {
            string lived = "";
            Loaded.InTheWindow(scene, (product, window) =>
            {
                window.Send(Down(KeyboardControl.KeyT), Up(KeyboardControl.KeyT));
                if (flies) window.Tap(Keys.Fly.Key.Keyboard);
                else window.Update(2);
                Assert.False(product.Stage.Play.Waits);
                if (flies) window.Send(Down(KeyboardControl.KeyW), Mouse(300, 90));
                else window.Send();
                for (int second = 0; second < 30; second++)
                {
                    window.Update(60);
                    lived += $"{All(product.Stage)}\n";
                }
                Assert.Equal(flies, product.Stage.View.IsUp);
            });
            return lived;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_wheel_or_the_triggers_set_the_speed_and_neither_chooses_on_the_hotbar_meanwhile(bool pad) => Loaded.InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        int? chosen = stage.Hotbar!.Chosen;
        ActionControl fly = pad ? Keys.Fly.Button : Keys.Fly.Key, faster = pad ? Keys.FlyFaster.Button : Keys.FlyFaster.Key, slower = pad ? Keys.FlySlower.Button : Keys.FlySlower.Key;
        Press(fly);
        Assert.Equal(4, stage.View.Speed);
        Press(faster);
        Press(faster);
        Assert.Equal(12, stage.View.Speed);
        Assert.Contains("You fly at 12 m a second, 2 m above the ground.", stage.Notice);
        Press(slower);
        Assert.Equal(7, stage.View.Speed);
        Assert.Equal(chosen, stage.Hotbar.Chosen);
        Press(pad ? Keys.FlyLevel.Button : Keys.FlyLevel.Key);
        Assert.Contains("You fly level at 7 m a second", stage.Notice);
        // It keeps both for the next flight in this scene.
        Press(fly);
        Press(fly);
        Assert.Equal((7f, true), (stage.View.Speed, stage.View.Level));
        Assert.Contains(pad ? "The left stick flies" : "WASD flies where you look, Space goes straight up, C straight down", stage.KeysHelp.Keys);
        Press(fly);
        Assert.Contains($"{stage.Controls.Label(Keys.Fly, pad)} lets the view fly about without you", stage.KeysHelp.Keys);

        void Press(ActionControl control)
        {
            window.Send(Edge(control, InputEdge.Pressed));
            window.Send(Edge(control, InputEdge.Released));
        }
    });

    [Theory]
    [MemberData(nameof(Names))]
    public void Another_key_sets_the_player_down_under_the_view(string scene)
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(host, scene);
        Stage stage = product.Stage;
        Vector3 spot = host.Call(_ =>
        {
            window.GoOn();
            window.Update(60);
            Vector3 feet = stage.Player.Feet;
            // Two metres off, wherever there is room for that.
            Vector3 beside = Enumerable.Range(0, 16).Select(turn => feet + 2 * RustyWorlds.Walking.Facing.Forward(turn * MathF.Tau / 16))
                .First(at => stage.Scene.Under(at + Vector3.UnitY, stage.Player.Size, stage.Player.Steepest) is { Stop: RustyWorlds.Flying.LandingStop.None } under && MathF.Abs(under.Feet.Y - feet.Y) < .5f);
            stage.View.GoOver(beside.X, beside.Z, 1, new LookState(1, -.5f));
            window.Update(1);
            Assert.Equal(feet, stage.Player.Feet);
            window.Tap(Keys.SetDown.Key.Keyboard);
            return beside;
        });
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            window.GoOn();
            window.Update(1);
            Assert.Equal((false, null), (stage.View.IsUp, stage.View.WhyNot));
            Assert.InRange(Across(spot, stage.Player.Feet), 0, .01f);
            Assert.Equal((1f, -.5f), (stage.Player.Looks.YawRadians, stage.Player.Looks.PitchRadians), Near);
            // They stand there and go on from there.
            stage.Play.LetPass(1);
            window.Update(90);
            Assert.True(stage.Player.Grounded);
            Assert.InRange(Across(spot, stage.Player.Feet), 0, .1f);
            window.Send(Down(KeyboardControl.KeyW));
            window.Update(20);
            window.Send(Up(KeyboardControl.KeyW));
            Assert.InRange(Across(spot, stage.Player.Feet), .01f, 2);
            product.Dispose();
        });
    }

    [Fact]
    public void Where_nobody_can_stand_the_view_stays_and_says_why() => Loaded.InTheWindow("room", (product, window) =>
    {
        Stage stage = product.Stage;
        Vector3 feet = stage.Player.Feet;
        stage.View.GoOver(500, 500, 10, default);
        window.Tap(Keys.SetDown.Key.Keyboard);
        Assert.Equal((true, feet), (stage.View.IsUp, stage.Player.Feet));
        Assert.Equal("You fly at 4 m a second, with no ground under you.\nThere is no ground under you.", stage.Notice);
        window.Send(Down(KeyboardControl.KeyW));
        window.Update(1);
        Assert.Equal("You fly at 4 m a second, with no ground under you.", stage.Notice);
        // Another scene begins with the player's own eyes.
        window.Send(Up(KeyboardControl.KeyW));
        window.Start(KeyboardControl.Digit1);
        Assert.False(stage.View.IsUp);
    });

    /// <summary>
    /// They fly three kilometres over the island as fast as it goes and stop low over a river. The world lives on the whole way. The
    /// ground is drawn as finely there as it was about the player, but it is solid only once they are set down.
    /// </summary>
    [Fact]
    public void On_the_island_the_drawn_ground_follows_the_view_and_the_solid_ground_the_player()
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(host, "island");
        Stage stage = product.Stage;
        IslandScene scene = (IslandScene)stage.Scene;
        IslandLand land = scene.Land!;
        Vector3 feet = stage.Player.Feet, river = land.Places.Rivers.MaxBy(at => Across(at, feet));
        Assert.True(Across(river, feet) > 2500);
        double played = 0;
        host.Call(_ =>
        {
            window.GoOn();
            stage.Play.Waits = false;
            window.Tap(Keys.Fly.Key.Keyboard);
            stage.View.Choose(500);
            Vector3 way = river - stage.Player.Eyes;
            stage.View.GoOver(feet.X, feet.Z, 300, new LookState(RustyWorlds.Walking.Facing.Yaw(way), 0));
            Assert.Equal(0u, scene.RingUnder(stage.View.Eyes));
            Assert.Equal(2u, scene.RingUnder(river));
            played = stage.Played;
            window.Send(Down(KeyboardControl.KeyW));
        });
        int updates = (int)(Across(river, feet) / 500 * 60);
        for (int i = 0; i < updates; i++)
            host.Call(_ =>
            {
                window.GoOn();
                window.Update(1);
                Assert.False(scene.Loads, "The world stands still for ground that is only looked at.");
            });
        host.Call(_ =>
        {
            window.GoOn();
            window.Send(Up(KeyboardControl.KeyW));
            Assert.InRange(Across(river, stage.View.Eyes), 0, 60);
            // The world lived through every update of it, the two in which the key went down and up among them.
            Assert.Equal(updates + 2, (stage.Played - played) * 60, 3);
            stage.View.GoOver(river.X, river.Z, 3, stage.View.Look);
        });
        for (int i = 0; !host.Call(_ => { window.GoOn(); window.Update(1); return scene.IsDrawn; }); i++)
        {
            Assert.True(i < 5000, "The ground there is never drawn.");
            Thread.Sleep(1);
        }
        host.Call(_ =>
        {
            window.GoOn();
            Assert.Equal((0u, 2u), (scene.RingUnder(river), scene.RingUnder(feet)));
            Assert.Equal(feet, stage.Player.Feet);
            Assert.NotNull(scene.Ground.FloorUnder(feet, 2, 2));
            Assert.Null(scene.Ground.FloorUnder(river, 5, 5));
            Assert.InRange(Across(scene.Dog!.Feet, feet), 0, 4);
            window.Tap(Keys.SetDown.Key.Keyboard);
            Assert.Equal((true, "The world is held by the ground that is loading."), (scene.Loads, stage.TimeInWords));
        });
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            window.GoOn();
            window.Update(60);
            Assert.False(stage.View.IsUp);
            Assert.True(stage.Player.Grounded);
            Assert.InRange(Across(river, stage.Player.Feet), 0, .5f);
            Assert.Equal(land.Height(stage.Player.Feet.X, stage.Player.Feet.Z), stage.Player.Feet.Y, .3);
            Assert.InRange(Across(scene.Dog!.Feet, stage.Player.Feet), 0, 4);
            Assert.Contains("river 0 m", stage.Notice);
            // But not where they would have to swim.
            Vector3 sea = land.On(6000, 0);
            stage.View.GoOver(sea.X, sea.Z, 80, default);
            Assert.False(stage.View.SetDown());
            Assert.Equal($"You fly at 500 m a second, {stage.View.Eyes.Y - IslandLand.Sea:0} m above the water.\nThe water under you is too deep to stand in.", stage.Notice);
            stage.View.GoOver(sea.X, sea.Z, 1, default);
            Assert.Contains(" m under water.", stage.Notice);
            product.Dispose();
        });
    }

    /// <summary>Whoever is on their way to an island isn't there yet, and what flies meanwhile begins again from their eyes once they are.</summary>
    [Fact]
    public void A_view_that_flies_off_while_an_island_loads_begins_from_where_the_player_comes_to_stand()
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = host.Call(engine =>
        {
            CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            product.Stage.Start("island");
            window.Send();
            FliesOff(product.Stage, window);
            return (product, window);
        });
        Stage stage = product.Stage;
        IslandScene scene = (IslandScene)stage.Scene;
        Arrives(1);
        // On the way from one to the next the old one is still under them.
        host.Call(_ =>
        {
            window.GoOn();
            window.Tap(Keys.Fly.Key.Keyboard);
            window.Tap(Keys.AnotherIsland.Key.Keyboard);
            FliesOff(stage, window);
        });
        Arrives(2);
        // And they can be taken there while it flies.
        host.Call(_ =>
        {
            window.GoOn();
            // One that no other test plays on, so that it still has to be made.
            Assert.Null(stage.Ask(new("island", Much: 33)));
            Assert.True(scene.Loads);
        });
        Arrives(33);
        host.Call(_ => product.Dispose());

        void Arrives(ulong island)
        {
            Loaded.Wait(host, () => stage);
            host.Call(_ =>
            {
                window.GoOn();
                window.Update(1);
                Assert.Equal(island, scene.Seed);
                Assert.True(stage.View.IsUp);
                // Their body settles on the ground by a hair after that.
                Assert.InRange(Vector3.Distance(stage.Player.Eyes, stage.View.Eyes), 0, .01f);
                Assert.InRange(Across(((IslandLand)scene.Land!).Start, stage.View.Eyes), 0, .5f);
                Assert.StartsWith("You fly at 60 m a second, 2 m above the ground.", stage.Notice);
                // It flies on from there.
                window.Send(Down(KeyboardControl.KeyW));
                window.Update(30);
                window.Send(Up(KeyboardControl.KeyW));
                Assert.InRange(Vector3.Distance(stage.Player.Eyes, stage.View.Eyes), 25, 35);
            });
        }

        static void FliesOff(Stage stage, Window window)
        {
            window.Tap(Keys.Fly.Key.Keyboard);
            Assert.Equal((true, true), (stage.View.IsUp, stage.Scene.Loads));
            Assert.DoesNotContain("You fly", stage.Notice);
        }
    }

    /// <summary>A tool can have the view look down on a spot, for a picture of it.</summary>
    [Fact]
    public void A_tool_flies_it_over_a_spot_and_reads_where_it_is() => Loaded.InTheWindow("village", (product, window) =>
    {
        RustyWorlds.Flying.FlyingDebugModule tool = new(product.Stage.View);
        Assert.Equal("""{"flies":false}""", tool.Read().Message);
        Assert.NotEqual(Rusty.Engine.Debugging.DebugCommandStatus.Success, tool.SetDown().Status);
        Assert.Contains("\"above\":20", tool.Over(3, -4, 20, 90, -90).Message);
        window.Update(2);
        Assert.InRange(product.Stage.View.Forward.Y, -1, -.999f);
        Assert.NotEqual(Rusty.Engine.Debugging.DebugCommandStatus.Success, tool.Over(3, -4, 20, 90, -100).Status);
        Assert.Equal("""{"flies":false}""", tool.Back().Message);
    });

    private static readonly EqualityComparer<(float, float)> Near = EqualityComparer<(float, float)>.Create((one, other) => MathF.Abs(one.Item1 - other.Item1) + MathF.Abs(one.Item2 - other.Item2) < .001f);

    private static float Across(Vector3 one, Vector3 other) => Vector2.Distance(new(one.X, one.Z), new(other.X, other.Z));
    private static ProductInputEvent Down(KeyboardControl key) => Edge(key, InputEdge.Pressed);
    private static ProductInputEvent Up(KeyboardControl key) => Edge(key, InputEdge.Released);
    private static ProductInputEvent Mouse(float x, float y) => new() { Kind = InputEventKind.PointerDelta, X = x, Y = y };
}
