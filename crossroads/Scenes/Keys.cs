using Crossroads.Player;
using Rusty.Engine;
using RustyWorlds.Playing;

namespace Crossroads.Scenes;

/// <summary>A key or a mouse button, and the action it asks for when it goes down.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="Down">Whether it went down in the input last read.</param>
/// <param name="Actions">Every action it may ask for: which one can depend on where the player stands.</param>
/// <param name="Asks">What it asks for now.</param>
internal sealed record Key(string Name, Func<PlayerBody, bool> Down, IReadOnlyList<string> Actions, Func<Asked> Asks)
{
    internal static Key Of(KeyboardControl key, Asked asked) => Of(key, [asked.Do], () => asked);
    internal static Key Of(KeyboardControl key, IReadOnlyList<string> actions, Func<Asked> asks) => new(key.ToString(), player => player.Pressed(key), actions, asks);
    internal static Key Of(PointerButton button, Asked asked) => new($"{button} button", player => player.Pressed(button), [asked.Do], () => asked);
}

/// <summary>What the controls ask for in every scene.</summary>
internal static class Keys
{
    /// <summary>
    /// The number keys start the scenes in their order, Space jumps, C crouches, and R starts the scene now playing again. T has the world wait or run, and
    /// P pauses it. The rest let time pass by hand: N one step, H half a second, G until the player can act again, B until
    /// something happens.
    /// </summary>
    internal static readonly Key[] Everywhere =
    [
        .. SceneList.All.Select((scene, i) => Key.Of(KeyboardControl.Digit1 + (uint)i, new Asked("start", scene.Name))),
        Key.Of(KeyboardControl.Space, new Asked("jump")),
        Key.Of(KeyboardControl.KeyC, new Asked("crouch")),
        Key.Of(KeyboardControl.KeyR, new Asked("restart")),
        Key.Of(KeyboardControl.KeyT, new Asked("world")),
        Key.Of(KeyboardControl.KeyP, new Asked("pause")),
        Key.Of(KeyboardControl.KeyN, new Asked("wait", "step")),
        Key.Of(KeyboardControl.KeyH, new Asked("wait", Much: .5)),
        Key.Of(KeyboardControl.KeyG, new Asked("wait", "ready")),
        Key.Of(KeyboardControl.KeyB, new Asked("wait", "news")),
    ];

    /// <summary>The one key for things. <see cref="Hands"/> works it, because it can be held, and asks for what it does. A tap is in words "use".</summary>
    internal static Key ForUse(Hands hands, PlayerBody player) => new(nameof(KeyboardControl.KeyE), _ => false, hands.Words.Names, () => new Asked("use", hands.At(player.Gaze)));

    /// <summary>The key for what they carry. It closes what it has opened.</summary>
    internal static Key ForPack(Hands hands) => new(nameof(KeyboardControl.KeyI), player => (player.Pressed(KeyboardControl.KeyI) || player.Pressed(ControllerButton.Button8)) && !hands.CloseIfOpen(), ["pack"], () => new Asked("pack"));

    /// <summary>What is held or moved for as long as it lasts, which the Engine reads, and the action that does the same in words.</summary>
    internal static readonly (string Name, Asked Asked)[] Held =
    [
        (nameof(KeyboardControl.KeyW), new("hold", "forward")),
        (nameof(KeyboardControl.KeyS), new("hold", "back")),
        (nameof(KeyboardControl.KeyA), new("hold", "left")),
        (nameof(KeyboardControl.KeyD), new("hold", "right")),
        ("the mouse", new("turn")),
    ];

    /// <summary>Every key and every action that has no partner, and why. A test finds any that is missing here.</summary>
    internal static readonly (string Name, string Why)[] LeftOut =
    [
        ("Escape", "It lets go of the mouse, which belongs to the window."),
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
