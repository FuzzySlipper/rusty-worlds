using Crossroads.Player;
using Rusty.Engine;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;

namespace Crossroads.Scenes;

/// <summary>A key or a button, and what it asks for.</summary>
/// <param name="Control">Which it is.</param>
/// <param name="Stands">What pressing, holding and letting go of it ask for, or null when <see cref="Hands"/> or the hotbar work it.</param>
/// <param name="Actions">Every action it may ask for: which one can depend on where the player stands, and on how long it is held.</param>
/// <param name="Asks">What a tap of it asks for now, or null when that is nothing.</param>
internal sealed record Key(Control Control, PlayerKey? Stands, IReadOnlyList<string> Actions, Func<Asked?> Asks)
{
    /// <summary>Another key that has to be down for it, or null. Without that one the same key may stand for something else.</summary>
    internal KeyboardControl? With { get; init; }

    /// <summary>What it does on the hotbar, in place of asking by itself. Why nothing came of it, or null.</summary>
    internal Func<Refusal?>? OnHotbar { get; init; }

    internal string Name => With is KeyboardControl other ? $"{other}+{Control}" : Control.ToString();

    internal static Key Of(Control control, Asked asked) => Of(control, PlayerKey.Once(asked));
    internal static Key Of(Control control, PlayerKey stands) => new(control, stands, [.. stands.Asks.Select(one => one.Do).Distinct()], () => stands.Asks.First());
}

/// <summary>What the controls ask for in every scene.</summary>
internal static class Keys
{
    /// <summary>
    /// With Y held down the number keys start the scenes in their order. Space jumps, C crouches, and R starts the scene now
    /// playing again. T has the world wait or run, and P pauses it. The rest let time pass by hand: N one step, H half a second,
    /// G until the player can act again, B until something happens.
    /// </summary>
    internal static readonly Key[] Everywhere =
    [
        .. SceneList.All.Select((scene, i) => Key.Of(KeyboardControl.Digit1 + (uint)i, new Asked("start", scene.Name)) with { With = ForScenes }),
        Key.Of(KeyboardControl.Space, new Asked("jump")),
        Key.Of(KeyboardControl.KeyC, new Asked("crouch")),
        Key.Of(KeyboardControl.KeyR, new Asked("restart")),
        Key.Of(KeyboardControl.KeyT, new Asked("world")),
        Key.Of(KeyboardControl.KeyP, new Asked("pause")),
        Key.Of(KeyboardControl.KeyN, new Asked("wait", "step")),
        Key.Of(KeyboardControl.KeyH, new Asked("wait", Much: .5)),
        Key.Of(KeyboardControl.KeyG, new Asked("wait", "ready")),
        Key.Of(KeyboardControl.KeyB, new Asked("wait", "news")),
        Key.Of(ControllerButton.Button0, new Asked("jump")),
        Key.Of(ControllerButton.Button1, new Asked("crouch")),
        Key.Of(ControllerButton.Button4, new Asked("wait", Much: .5)),
        Key.Of(ControllerButton.Button9, new Asked("pause")),
    ];

    /// <summary>What has to be held for the number keys to start scenes. By themselves they are the hotbar's.</summary>
    internal const KeyboardControl ForScenes = KeyboardControl.KeyY;

    /// <summary>How many places the hotbar has, one for each number key but the 0.</summary>
    internal const int Places = 9;

    /// <summary>
    /// The number keys press the places of the hotbar. The wheel and the controller's cross go along it (<see cref="Along"/>), and
    /// the wheel's own button, 0, or the controller's upper button asks for what is chosen.
    /// </summary>
    internal static IEnumerable<Key> ForHotbar(Hotbar hotbar) =>
    [
        .. Enumerable.Range(1, hotbar.Count).Select(place => Of(KeyboardControl.Digit1 + (uint)(place - 1), () => hotbar[place], () => hotbar.Press(place))),
        .. ((Control[])[KeyboardControl.Digit0, PointerButton.Middle, ControllerButton.Button3]).Select(control => new Key(control, null, [.. OnIt(hotbar)], () => hotbar.Chosen is int place ? hotbar[place] : null) { OnHotbar = hotbar.Use }),
    ];

    private static Key Of(Control control, Func<Asked?> asks, Func<Refusal?> does) => new(control, null, asks() is Asked now ? [now.Do] : [], asks) { OnHotbar = does };
    private static IEnumerable<string> OnIt(Hotbar hotbar) => Enumerable.Range(1, hotbar.Count).Select(place => hotbar[place]?.Do).OfType<string>().Distinct();

    /// <summary>How many places further along the hotbar a button goes, or 0 for any other. It chooses, and asks for nothing.</summary>
    internal static int Along(Control control) => control.Pad switch { ControllerButton.Button14 => -1, ControllerButton.Button15 => 1, _ => 0 };

    /// <summary>The one key for things, and its button. <see cref="Hands"/> works them, because they can be held, and asks for what they do. A tap is in words "use".</summary>
    internal static IEnumerable<Key> ForUse(Hands hands, PlayerBody player) =>
        ((Control[])[KeyboardControl.KeyE, ControllerButton.Button2]).Select(control => new Key(control, null, hands.Words.Names, () => new Asked("use", hands.At(player.Gaze))));

    /// <summary>The key and the button for what they carry. With anything open they are the hands', and close it.</summary>
    internal static readonly Key[] ForPack = [Key.Of(KeyboardControl.KeyI, new Asked("pack")), Key.Of(ControllerButton.Button8, new Asked("pack"))];

    /// <summary>What is held or moved for as long as it lasts, which the Engine reads, and the action that does the same in words.</summary>
    internal static readonly (string Name, Asked Asked)[] Held =
    [
        (nameof(KeyboardControl.KeyW), new("hold", "forward")),
        (nameof(KeyboardControl.KeyS), new("hold", "back")),
        (nameof(KeyboardControl.KeyA), new("hold", "left")),
        (nameof(KeyboardControl.KeyD), new("hold", "right")),
        ("the mouse", new("turn")),
        ("the left stick", new("hold", "forward")),
        ("the right stick", new("turn")),
    ];

    /// <summary>Every action that has a key and no button on a controller, and why. A test finds any that is missing here.</summary>
    internal static readonly (string Name, string Why)[] NoButton =
    [
        ("start", "It is for trying things out, at a keyboard."),
        ("restart", "It is for trying things out, at a keyboard."),
        ("world", "Whether the world waits is chosen once, and no button is left for it."),
    ];

    /// <summary>Every key and every action that has no partner, and why. A test finds any that is missing here.</summary>
    internal static readonly (string Name, string Why)[] LeftOut =
    [
        ("Escape", "It lets go of the mouse, which belongs to the window."),
        ("KeyY", "It does nothing by itself. With it the number keys start the scenes."),
        ("Button14", "It chooses a place on the hotbar. In words you say what lies there."),
        ("Button15", "It chooses a place on the hotbar. In words you say what lies there."),
        ("the wheel", "It chooses a place on the hotbar. In words you say what lies there."),
        ("go", "With keys you find the way yourself."),
        ("look", "In the window you see it."),
        ("map", "In the window you see it."),
        ("deal", "With the key you hold E, and see the list."),
        ("reload", "It is for trying out the save. The window has no menu to save in."),
        ("help", "The window shows its keys."),
        ("note", "It is typed in the console."),
        ("mark", "It is typed in the console."),
        ("within", "With keys you stop when you like."),
        ("expect", "It is for scripts."),
    ];
}
