using Rusty.Engine;

namespace Crossroads.Scenes;

/// <summary>One key of the keyboard, or one button of the mouse or of a controller.</summary>
internal readonly record struct Control(KeyboardControl Key = default, PointerButton Mouse = default, ControllerButton Pad = default)
{
    public static implicit operator Control(KeyboardControl key) => new(Key: key);
    public static implicit operator Control(PointerButton button) => new(Mouse: button);
    public static implicit operator Control(ControllerButton button) => new(Pad: button);

    /// <summary>What went down or came up, or null for anything else the Engine tells of.</summary>
    internal static Control? Of(in ProductInputEvent one) => one.Edge is not (InputEdge.Pressed or InputEdge.Released) ? null : one.Kind switch
    {
        InputEventKind.Key when one.Keyboard != default => one.Keyboard,
        InputEventKind.PointerButton when one.PointerButton != default => one.PointerButton,
        InputEventKind.ControllerButton when one.ControllerButton != default => one.ControllerButton,
        _ => null,
    };

    public override string ToString() => Key != default ? Key.ToString() : Mouse != default ? $"{Mouse} button" : Pad.ToString();
}
