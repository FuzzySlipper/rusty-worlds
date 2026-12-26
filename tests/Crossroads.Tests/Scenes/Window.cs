using System.Text.Json;
using Crossroads.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Input;

namespace Crossroads.Tests.Scenes;

/// <summary>What the Engine does of a window: it sends updates, and as many steps with them as the rate it was given comes to.</summary>
internal sealed class Window(IEngineContext engine, CrossroadsProduct product, uint atOnce)
{
    private ulong step;
    private double kept = 1;

    /// <summary>How many steps come with the next update, for a machine that is now quick and now slow.</summary>
    internal Func<uint>? Uneven { get; set; }

    /// <summary>How long an update is, by which a stick turns the view. Left out, it is as long as its steps.</summary>
    internal double? Seconds { get; init; }

    internal double Rate => engine.GameplayTime.Read().Rate;

    /// <summary>Begins another call of the Engine. The host of the tests keeps no rate from one to the next, as the Engine does with a window.</summary>
    internal void GoOn() => engine.GameplayTime.SetRate(kept);

    internal void Update(int times)
    {
        for (int i = 0; i < times; i++) Send();
    }

    internal void Send(params ProductInputEvent[] input)
    {
        double rate = Rate;
        uint admitted = rate > 0 ? Uneven?.Invoke() ?? atOnce : 0;
        product.Update(new ProductUpdate(new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, step, 60, admitted, 0, 1d / 60, true, rate, 0, Seconds ?? atOnce / 60d), input));
        step += admitted;
        kept = Rate;
    }

    internal void Tap(KeyboardControl key)
    {
        Send(Edge(key, InputEdge.Pressed));
        Send(Edge(key, InputEdge.Released));
    }

    /// <summary>A key, a mouse button or a button of a controller that goes down or comes up. The wheel only turns, and that is down.</summary>
    internal static ProductInputEvent Edge(ActionControl control, InputEdge edge) => new()
    {
        Kind = control.Keyboard != default ? InputEventKind.Key : control.PointerButton != default ? InputEventKind.PointerButton : control.Wheel != default ? InputEventKind.Wheel : InputEventKind.ControllerButton,
        Keyboard = control.Keyboard, PointerButton = control.PointerButton, ControllerButton = control.ControllerButton, Edge = edge,
        Y = edge != InputEdge.Pressed ? 0 : control.Wheel == WheelDirection.Up ? -100 : control.Wheel == WheelDirection.Down ? 100 : 0,
    };

    /// <summary>Every key and button that an action begins with.</summary>
    internal static IEnumerable<ActionControl> Of(InputAction action) =>
        action.Follows is InputAction other && action.Key == default && action.Button == default ? Of(other) : ((ActionControl[])[action.Key, action.SecondKey, action.Button]).Where(control => control != default);

    /// <summary>The key of a scene, with the other one held that it needs, and the loading screen after it. The ground of an island takes longer than one call of the Engine.</summary>
    internal void Start(KeyboardControl number, bool arrives = true)
    {
        Send(Edge(Keys.Scenes.Key, InputEdge.Pressed));
        Tap(number);
        Send(Edge(Keys.Scenes.Key, InputEdge.Released));
        for (int i = 0; arrives && product.Stage.Loading!.IsOpen; i++)
        {
            Assert.True(i < 100, "It never arrived.");
            Send();
        }
    }

    /// <summary>How many steps the village lives through in so many updates, and in those in which a key goes down and up.</summary>
    internal double Played(int updates, KeyboardControl? tap = null)
    {
        RustyWorlds.Time.Clock clock = ((VillageScene)product.Stage.Scene).Village.Hours.Clock;
        double before = clock.Played;
        if (tap is KeyboardControl key) Tap(key);
        Update(updates);
        return Math.Round((clock.Played - before) * 60, 3);
    }

    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    /// <summary>Everything there is to a scene, to the last digit.</summary>
    internal static string All(Stage stage)
    {
        string all = $"{stage.Player.Feet} {stage.Player.Grounded} {stage.Scene.Observe()?.ToJsonString()}";
        if (stage.Scene is not VillageScene { Village: var village }) return all;
        return $"{all} {village.Hours.Clock.Played:R} {string.Join(' ', village.Roster.Here.Select(village.Roster.StandingOf))} {JsonSerializer.Serialize(village.Save(), Plain)}";
    }
}
