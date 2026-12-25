using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;

namespace Crossroads.Tests.Scenes;

/// <summary>What helps the player to point: each device its own, people, things and enemies apart, and a tester as much as they ask for.</summary>
public sealed class PointingTests
{
    private const float Degree = MathF.PI / 180;

    /// <summary>
    /// The stick is slowed near the lever and drawn to it, and the mouse isn't. Whichever they used last decides, also about how far
    /// beside a thing still means it. With no help at all only the mark counts.
    /// </summary>
    [Fact]
    public void Each_device_gets_its_own_help() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        Vector3 lever = Lever(stage);
        // Its edge is some six degrees from its middle. From another eight it is meant with the stick, and not with the mouse.
        Off(14);
        window.Send(Mouse(1));
        Assert.Null(stage.Hands!.Pointing.At);
        window.Send(Stick(.35f));
        window.Send(Stick(0));
        window.Send();
        Assert.Equal((true, "lever"), (stage.Controls.OnController, stage.Hands.Pointing.At?.Id));
        window.Send(Mouse(1));
        window.Send();
        Assert.False(stage.Controls.OnController);

        // The same push of the stick, slight or hard, turns the view less with the lever ahead. With much help it goes right there.
        foreach (float push in (float[])[.35f, .7f])
        {
            float free = Pushed(PointingFor.Nothing, push), helped = Pushed(null, push);
            Assert.True(helped < free * .9f, $"{helped} of {free} degrees with help");
        }
        Assert.InRange(Pushed(PointingFor.Much, .35f), 3.9f, 4.6f);
        // The mouse goes just as far as it is moved.
        Assert.Equal(Moved(PointingFor.Nothing), Moved(null));

        // A tester may ask for much with the mouse too, or for nothing with anything.
        stage.Help = PointingFor.Much;
        Off(24);
        window.Send(Mouse(1));
        window.Send();
        Assert.Equal("lever", stage.Hands.Pointing.At?.Id);
        stage.Help = PointingFor.Nothing;
        Off(8);
        window.Send(Mouse(1));
        window.Send();
        Assert.Null(stage.Hands.Pointing.At);

        void Off(float degrees)
        {
            stage.Player.LookAt(lever);
            stage.Player.LookBy(-degrees, 0);
        }

        float Pushed(PointingTuning? help, float push) => Turned(help, () => window.Send(Stick(push)));
        float Moved(PointingTuning? help) => Turned(help, () => window.Send(Mouse(8)));
        float Turned(PointingTuning? help, Action turn)
        {
            stage.Help = help;
            turn();
            Off(4);
            window.Send(Stick(0));
            float was = stage.Player.YawDegrees;
            // Still on the near side of it, for nothing holds back whoever turns away.
            for (int i = 0; i < 3; i++) turn();
            float by = stage.Player.YawDegrees - was;
            window.Send(Stick(0));
            return by;
        }
    });

    /// <summary>With the stick the view goes gently after a raider while the player walks. With the mouse it stays where it is, and an arrow goes along the view.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_view_follows_an_enemy_only_with_the_stick(bool stick) => InTheWindow("raid", (product, window) =>
    {
        Stage stage = product.Stage;
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        ActorId raider = village.Roster.Here.First(village.IsEnemy);
        window.Send(Stick(.35f));
        window.Send(Stick(0));
        if (!stick) window.Send(Mouse(1));
        // Out in the open, with the raider a little to the right.
        village.Roster.Walk(raider, stage.Player.Feet + new Vector3(0, 0, -6), 0);
        village.Roster.Moved(raider);
        Vector3 middle = village.Roster.StandingOf(raider).Middle;
        stage.Player.LookAt(middle);
        stage.Player.LookBy(-4, 0);
        float was = stage.Player.YawDegrees, pitch = stage.Player.PitchDegrees;
        // Nobody turns and nobody walks, and the view stays.
        window.Send();
        Assert.Equal((was, pitch), (stage.Player.YawDegrees, stage.Player.PitchDegrees));
        window.Send(stick ? new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis1, X = -1 } : Window.Edge(KeyboardControl.KeyW, InputEdge.Pressed));
        window.Update(2);
        Assert.Equal(stick, stage.Player.YawDegrees > was);
        if (!stick) Assert.Equal((was, pitch), (stage.Player.YawDegrees, stage.Player.PitchDegrees));
    });

    private static Vector3 Lever(Stage stage)
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        Assert.True(street.Uses.TryGet("lever", out Usable lever));
        Vector3 middle = lever.Placed.Bounds.Middle;
        stage.Player.Place(new Vector3(1.6f, 0, -4.7f), 0);
        return middle;
    }

    private static ProductInputEvent Stick(float right) => new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis2, X = right };
    private static ProductInputEvent Mouse(float right) => new() { Kind = InputEventKind.PointerDelta, X = right };

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            product.Stage.Start(scene);
            window.Send();
            play(product, window);
        });
    }
}
