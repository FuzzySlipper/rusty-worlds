using Crossroads.Player;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;

namespace Crossroads.Scenes;

/// <summary>What one of the player's actions asks for in the scene now playing.</summary>
/// <param name="Action">The action as the Engine knows it. Which keys and buttons it has, the player chooses.</param>
/// <param name="Stands">What pressing, holding and letting go of it ask for, or null when <see cref="Hands"/> or the hotbar work it.</param>
/// <param name="Actions">Everything on the list it may ask for: which can depend on where the player stands, and on how long it is held.</param>
/// <param name="Asks">What a tap of it asks for now, or null when that is nothing.</param>
internal sealed record Key(InputAction Action, PlayerKey? Stands, IReadOnlyList<string> Actions, Func<Asked?> Asks)
{
    /// <summary>What it stands for when the player would rather hold it than press it once for on and once for off.</summary>
    internal PlayerKey? Holding { get; init; }

    /// <summary>What it stands for as the player has it now.</summary>
    internal PlayerKey? Now(PlayerControls controls) => Holding is not null && !controls.IsSwitched(Action) ? Holding : Stands;

    /// <summary>What it does on the hotbar, in place of asking by itself. Why nothing came of it, or null.</summary>
    internal Func<Refusal?>? OnHotbar { get; init; }

    internal string Name => Action.Name;

    internal static Key Of(InputAction action, Asked asked) => Of(action, PlayerKey.Once(asked));
    internal static Key Of(InputAction action, PlayerKey stands) => new(action, stands, [.. stands.Asks.Select(one => one.Do).Distinct()], () => stands.Asks.First());
}

/// <summary>
/// Everything in Crossroads that has a key, with the keys and the button it begins with. The Engine keeps what the player gives it
/// instead, and its options menu changes that. Walking, jumping and crouching are among the Engine's own (<see cref="FpsInput"/>).
/// <para>Each belongs to the places where it means something, and two can have the same key where no place has both. A list or a
/// chest that is open is such a place too.</para>
/// </summary>
internal static class Keys
{
    // The places. Each scene says which it is (IScene.Place), and the others are what the player has open or is about to choose.
    internal const string Room = "room", Containers = "containers", Walking = "walking", Village = "village", Street = "street", Parish = "parish", Island = "island", Wagon = "wagon", Note = "note", Ring = "ring", Night = "night", Downpour = "downpour";
    internal const string List = "list", Open = "open", Ringed = "commands", Filling = "filling", Choosing = "choosing", OnMap = "map", OnJournal = "journal", Lettering = "letters", InFlight = "in flight", Stands = "stands";

    /// <summary>Wherever the player walks about, and while they choose a scene: they needn't stop for that. A view that flies about goes by the same keys.</summary>
    internal static readonly string[] Afoot = [Room, Containers, Walking, Village, Street, Parish, Island, Wagon, Note, Ring, Night, Downpour, InFlight, Choosing];
    private static readonly string[] scenes = [.. Afoot[..^1]], walked = [.. Afoot[..^2]], things = [Village, Street, Parish, Wagon, Note, Night, Downpour], shown = [List, Open], chosen = [.. shown, Ringed], gone = [.. chosen, Filling, OnMap, OnJournal, Lettering];

    /// <summary>How many places the hotbar has.</summary>
    internal const int Places = 9;

    internal static readonly InputAction
        Use = new("use", "Use (hold for more)", KeyboardControl.KeyE, ControllerButton.Button2) { Group = "Things", Sets = [.. things, .. chosen, Stands] },
        Pack = new("pack", "Your pack", KeyboardControl.KeyI, ControllerButton.Button8) { Group = "Things", Sets = [.. things, Open] },

        Map = new("map", "Your map", KeyboardControl.KeyM, ControllerButton.Button7) { Group = "Things", Sets = [Parish] },
        // A controller has it on the ring, since no button is free in both scenes.
        Journal = new("journal", "Your journal", KeyboardControl.KeyJ) { Group = "Things", Sets = [Street, Parish, Night] },

        Strike = new("strike", "Strike (hold to strike hard)", PointerButton.Primary, ControllerButton.Button7) { SecondKey = KeyboardControl.KeyJ, Group = "Fighting", Sets = [Village, Wagon, Downpour, Ring] },
        Shoot = new("shoot", "Shoot", PointerButton.Secondary, ControllerButton.Button6) { SecondKey = KeyboardControl.KeyK, Group = "Fighting", Sets = [Village, Parish, Wagon, Downpour] },
        Guard = new("guard", "Guard", PointerButton.Secondary, ControllerButton.Button6) { SecondKey = KeyboardControl.KeyK, Group = "Fighting", Sets = [Ring] },
        Rest = new("rest", "Rest", KeyboardControl.KeyF, ControllerButton.Button5) { Group = "Fighting", Sets = [Village, Parish, Wagon, Note, Downpour] },

        UseChosen = new("use-chosen", "Do what is chosen", KeyboardControl.Digit0, ControllerButton.Button3) { SecondKey = PointerButton.Middle, Group = "Hotbar", Sets = things },
        PreviousPlace = new("previous-place", "The place before", WheelDirection.Up, ControllerButton.Button14) { Group = "Hotbar", Sets = things },
        NextPlace = new("next-place", "The next place", WheelDirection.Down, ControllerButton.Button15) { Group = "Hotbar", Sets = things },

        Commands = new("commands", "Your commands (hold, point and let go)", KeyboardControl.KeyQ, ControllerButton.Button10) { SecondKey = PointerButton.Back, Group = "Commands", Sets = [.. walked, Ringed] },
        RingBack = new("commands-back", "Back to the ring before, or close", KeyboardControl.Backspace, ControllerButton.Button1) { Group = "Commands", Sets = [Ringed] },

        World = new("world", "World waits or runs", KeyboardControl.KeyT, ControllerButton.Button13) { Group = "Time", Sets = scenes },
        Pause = new("pause", "Pause", KeyboardControl.KeyP, ControllerButton.Button12) { Group = "Time", Sets = scenes },
        OneStep = new("one-step", "One step", KeyboardControl.KeyN) { Group = "Time", Sets = scenes },
        HalfSecond = new("half-second", "Half a second", KeyboardControl.KeyH, ControllerButton.Button4) { Group = "Time", Sets = scenes },
        UntilReady = new("until-ready", "Until you can act again", KeyboardControl.KeyG) { Group = "Time", Sets = scenes },
        UntilNews = new("until-news", "Until something happens", KeyboardControl.KeyB) { Group = "Time", Sets = scenes },

        // Where nothing is struck, a click uses what they point at, as the key for things does.
        Choose = new("choose", "Do what is chosen, or use", PointerButton.Primary) { Group = "With something open", Sets = [.. chosen, Street, Parish, Note, Night] },
        LineUp = new("line-up", "The line above", KeyboardControl.ArrowUp, ControllerButton.Button12) { Group = "With something open", Sets = gone },
        LineDown = new("line-down", "The line below", KeyboardControl.ArrowDown, ControllerButton.Button13) { SecondKey = PointerButton.Secondary, Group = "With something open", Sets = gone },
        ToLeft = new("to-left", "To the left", KeyboardControl.ArrowLeft, ControllerButton.Button14) { Group = "With something open", Sets = [Open, Ringed, Filling, OnMap, OnJournal, Lettering] },
        ToRight = new("to-right", "To the right", KeyboardControl.ArrowRight, ControllerButton.Button15) { Group = "With something open", Sets = [Open, Ringed, Filling, OnMap, OnJournal, Lettering] },
        PickUp = new("pick-up", "Pick it up, put it down, put a mark, or read it", KeyboardControl.Space, ControllerButton.Button0) { Group = "With something open", Sets = [Open, Filling, OnMap, OnJournal, Lettering] },
        PickHalf = new("pick-half", "Pick up half of it", KeyboardControl.KeyH, ControllerButton.Button4) { Group = "With something open", Sets = [Open] },
        Fewer = new("fewer", "Fewer, further off, or a note up", KeyboardControl.Minus, ControllerButton.Button6) { Group = "With something open", Sets = [Open, OnMap, OnJournal] },
        More = new("more", "More, nearer, or a note down", KeyboardControl.Equal, ControllerButton.Button7) { Group = "With something open", Sets = [Open, OnMap, OnJournal] },
        AnotherUse = new("another-use", "Something else with it", KeyboardControl.KeyF, ControllerButton.Button3) { SecondKey = PointerButton.Middle, Group = "With something open", Sets = [Open] },
        OtherSide = new("other-side", "The other side, or another map", KeyboardControl.KeyX, ControllerButton.Button5) { Group = "With something open", Sets = [Open, Filling, OnMap] },
        SortPack = new("sort-pack", "Sort it", KeyboardControl.KeyZ, ControllerButton.Button10) { Group = "With something open", Sets = [Open] },
        Close = new("close", "Let go of it, or close", KeyboardControl.Backspace, ControllerButton.Button1) { Group = "With something open", Sets = [.. shown, Filling, OnMap, OnJournal, Lettering] },
        ToHotbar = new("to-hotbar", "Put it on the hotbar", KeyboardControl.KeyB, ControllerButton.Button11) { Group = "With something open", Sets = [Open, Ringed] },
        TakeOff = new("take-off", "Take it off the hotbar or the map, or out of the journal", KeyboardControl.Delete, ControllerButton.Button3) { Group = "With something open", Sets = [Filling, OnMap, OnJournal] },

        MapAway = new("map-away", "Put the map away", KeyboardControl.KeyM) { Group = "With something open", Sets = [OnMap] },

        NewNote = new("new-note", "Write a new note", KeyboardControl.KeyN, ControllerButton.Button5) { Group = "Journal", Sets = [OnJournal] },
        ChangeNote = new("change-note", "Write in the note", KeyboardControl.KeyE, ControllerButton.Button2) { Group = "Journal", Sets = [OnJournal] },
        KeepNote = new("keep-note", "Keep what is written", KeyboardControl.Enter, ControllerButton.Button5) { Group = "Journal", Sets = [Lettering] },
        LetterBack = new("letter-back", "Take back a letter", KeyboardControl.Delete, ControllerButton.Button2) { Group = "Journal", Sets = [Lettering] },
        LetterSpace = new("letter-space", "A space", KeyboardControl.KeyX, ControllerButton.Button3) { Group = "Journal", Sets = [Lettering] },
        JournalAway = new("journal-away", "Put the journal away", KeyboardControl.KeyJ) { Group = "Journal", Sets = [OnJournal] },

        Take = new("take", "Take") { Follows = Use, Group = "Containers", Sets = [Containers] },
        Stow = new("stow", "Put something in", KeyboardControl.KeyF, ControllerButton.Button3) { Group = "Containers", Sets = [Containers] },
        Door = new("door", "Open or shut the door") { Follows = Use, Group = "Walking hall", Sets = [Walking] },
        Flood = new("flood", "Flood or drain the corridor", KeyboardControl.KeyF, ControllerButton.Button3) { Group = "Walking hall", Sets = [Walking] },

        Recall = new("recall", "Recall", KeyboardControl.KeyX) { Group = "Parish", Sets = [Parish] },
        Anchor = new("anchor", "Set the anchor", KeyboardControl.KeyZ) { Group = "Parish", Sets = [Parish] },
        Journey = new("journey", "Set out on a journey", KeyboardControl.KeyO) { Group = "Parish", Sets = [Parish] },
        Visit = new("visit", "Visit the next place", KeyboardControl.KeyV) { Group = "Parish", Sets = [Parish] },
        Unstick = new("unstick", "Get unstuck", KeyboardControl.KeyU) { Group = "Parish", Sets = [Parish] },
        Faint = new("faint", "Faint", KeyboardControl.KeyL) { Group = "Parish", Sets = [Parish] },
        PutDown = new("put-down", "Put something down", KeyboardControl.Comma) { Group = "Parish", Sets = [Parish] },

        AnotherIsland = new("island", "Another island", KeyboardControl.KeyM, ControllerButton.Button2) { Group = "Island", Sets = [Island] },

        WhatCounted = new("what-counted", "Look at what counted, or go on", KeyboardControl.KeyV, ControllerButton.Button3) { Group = "Ring", Sets = [Ring] },
        ThatWasWrong = new("wrong", "That was wrong", KeyboardControl.KeyX, ControllerButton.Button5) { Group = "Ring", Sets = [Ring] },

        Heads = new("heads", "How much each has taken in", KeyboardControl.KeyV, ControllerButton.Button5) { Group = "Night", Sets = [Night] },
        Why = new("why", "Why somebody noticed you", KeyboardControl.KeyX, ControllerButton.Button7) { Group = "Night", Sets = [Night] },
        Follow = new("follow", "Who knows what by now", KeyboardControl.KeyO) { Group = "Night", Sets = [Night] },
        Marks = new("marks", "The mark at the edge of the picture", KeyboardControl.KeyU) { Group = "Night", Sets = [Night] },
        Rain = new("rain", "Rain, or not", KeyboardControl.KeyL) { Group = "Night", Sets = [Night] },

        Hurry = new("hurry", "Time goes faster, or as it does", KeyboardControl.KeyV) { Group = "Downpour", Sets = [Downpour] },
        PushStorm = new("push", "Push the storm away, or stop", KeyboardControl.KeyL) { Group = "Downpour", Sets = [Downpour] },

        Fly = new("fly", "The view flies off, or comes back", KeyboardControl.Tab, ControllerButton.Button11) { Group = "Flying view", Sets = scenes },
        FlyFaster = new("fly-faster", "Faster", WheelDirection.Up, ControllerButton.Button7) { Group = "Flying view", Sets = [InFlight] },
        FlySlower = new("fly-slower", "Slower", WheelDirection.Down, ControllerButton.Button6) { Group = "Flying view", Sets = [InFlight] },
        FlyLevel = new("fly-level", "Keep the height, or not", KeyboardControl.KeyQ, ControllerButton.Button3) { Group = "Flying view", Sets = [InFlight] },
        SetDown = new("set-down", "Stand under the view", KeyboardControl.KeyE, ControllerButton.Button2) { Group = "Flying view", Sets = [InFlight] },

        Restart = new("restart", "Start again", KeyboardControl.KeyR) { Group = "Scenes", Sets = scenes },
        Scenes = new("scenes", "Another scene (hold it)", KeyboardControl.KeyY) { Group = "Scenes", Sets = Afoot },
        Type = new("type", "Play by typing", KeyboardControl.Slash) { Group = "Scenes" },
        Developer = new("developer", "Developer menu", KeyboardControl.Backquote) { Group = "Scenes" };

    /// <summary>The places of the hotbar, on the number keys.</summary>
    internal static readonly InputAction[] Numbers =
        [.. Enumerable.Range(1, Places).Select(place => new InputAction($"place-{place}", $"Place {place}", KeyboardControl.Digit1 + (uint)(place - 1)) { Group = "Hotbar", Sets = things })];

    /// <summary>The scenes in their order, on the number keys while <see cref="Scenes"/> is held. The 0 comes after the 9, for the tenth, and the keys after it.</summary>
    internal static readonly InputAction[] Starts =
        [.. SceneList.All.Select((scene, i) => new InputAction($"start-{scene.Name}", $"Start {scene.Name}", i switch { 10 => KeyboardControl.Minus, 11 => KeyboardControl.Equal, 12 => KeyboardControl.BracketLeft, 13 => KeyboardControl.BracketRight, 14 => KeyboardControl.Backslash, 15 => KeyboardControl.Semicolon, 16 => KeyboardControl.Quote, 17 => KeyboardControl.Comma, 18 => KeyboardControl.Period, _ => KeyboardControl.Digit0 + (uint)((i + 1) % 10) }) { Group = "Scenes", Sets = [Choosing] })];

    /// <summary>All of them, in the order in which the menu has them.</summary>
    internal static readonly InputAction[] All =
    [
        Use, Pack, Map, Journal, Strike, Shoot, Guard, Rest,
        .. Numbers, PreviousPlace, NextPlace, UseChosen, Commands, RingBack,
        World, Pause, OneStep, HalfSecond, UntilReady, UntilNews,
        Choose, LineUp, LineDown, ToLeft, ToRight, PickUp, PickHalf, Fewer, More, AnotherUse, OtherSide, SortPack, Close, ToHotbar, TakeOff, MapAway,
        NewNote, ChangeNote, KeepNote, LetterBack, LetterSpace, JournalAway,
        Take, Stow, Door, Flood,
        Recall, Anchor, Journey, Visit, Unstick, Faint, PutDown,
        AnotherIsland,
        WhatCounted, ThatWasWrong,
        Heads, Why, Follow, Marks, Rain,
        Hurry, PushStorm,
        Fly, FlyFaster, FlySlower, FlyLevel, SetDown,
        Restart, Scenes, .. Starts, Type, Developer,
    ];

    /// <summary>What they ask for in every scene.</summary>
    internal static IEnumerable<Key> Everywhere(FpsInput input) =>
    [
        .. SceneList.All.Select((scene, i) => Key.Of(Starts[i], new Asked("start", scene.Name))),
        Key.Of(input.Jump!, new Asked("jump")),
        Key.Of(input.Crouch!, new Asked("crouch")) with { Holding = PlayerKey.While(new Asked("crouch", "down"), new Asked("crouch", "up")) },
        Key.Of(Restart, new Asked("restart")),
        Key.Of(World, new Asked("world")),
        Key.Of(Pause, new Asked("pause")),
        Key.Of(OneStep, new Asked("wait", "step")),
        Key.Of(HalfSecond, new Asked("wait", Much: .5)),
        Key.Of(UntilReady, new Asked("wait", "ready")),
        Key.Of(UntilNews, new Asked("wait", "news")),
    ];

    /// <summary>Each number asks for what lies on its place, and the one for what is chosen for that.</summary>
    internal static IEnumerable<Key> ForHotbar(Hotbar hotbar) =>
    [
        .. Enumerable.Range(1, hotbar.Count).Select(place => new Key(Numbers[place - 1], null, hotbar[place] is Asked now ? [now.Do] : [], () => hotbar[place]) { OnHotbar = () => hotbar.Press(place) }),
        new Key(UseChosen, null, [.. Enumerable.Range(1, hotbar.Count).Select(place => hotbar[place]?.Do).OfType<string>().Distinct()], () => hotbar.Chosen is int place ? hotbar[place] : null) { OnHotbar = hotbar.Use },
    ];

    /// <summary>The one for things. <see cref="Hands"/> work it, because it can be held, and ask for what it does. A tap is in words "use".</summary>
    internal static Key ForUse(Hands hands, PlayerBody player) => new(Use, null, hands.Words.Names, () => new Asked("use", hands.At(player.Gaze)));

    /// <summary>The one for what they carry. With anything open it closes that.</summary>
    internal static readonly Key ForPack = Key.Of(Pack, new Asked("pack"));

    /// <summary>The ways to walk, which the Engine reads for as long as they are held, and what does the same in words.</summary>
    internal static IEnumerable<(InputAction Action, Asked Asked)> Ways(FpsInput input) =>
        [(input.Forward!, new("hold", "forward")), (input.Back!, new("hold", "back")), (input.Left!, new("hold", "left")), (input.Right!, new("hold", "right"))];

    /// <summary>What is moved and no key, and what does the same in words.</summary>
    internal static readonly (string Name, Asked Asked)[] Moved =
    [
        ("the mouse", new("turn")),
        ("the left stick", new("hold", "forward")),
        ("the right stick", new("turn")),
    ];

    /// <summary>Everything on the list that has a key and no button on a controller, and why. A test finds any that is missing here.</summary>
    internal static readonly (string Name, string Why)[] NoButton =
    [
        ("start", "It is for trying things out. The ring has it."),
        ("restart", "It is for trying things out. The ring has it."),
        (Notebook.OpenAction, "No button is free wherever there is a journal. The ring has it."),
        .. ((string[])["follow", "marks", "rain"]).Select(one => (one, "It is for finding out how the night should be, at a keyboard.")),
        .. ((string[])["hurry", "push"]).Select(one => (one, "It is for finding out how the weather should be, at a keyboard.")),
    ];

    /// <summary>Every action with a key that asks for nothing on the list, and why. A test finds any that is missing here.</summary>
    internal static readonly (string Name, string Why)[] NoWord =
    [
        (Scenes.Name, "It does nothing by itself. While it is held, the numbers and the keys after them start the scenes."),
        (PreviousPlace.Name, "It chooses a place on the hotbar. In words you say what lies there."),
        (NextPlace.Name, "It chooses a place on the hotbar. In words you say what lies there."),
        (Commands.Name, "It shows the ring. In words you type what stands on it."),
        (RingBack.Name, "It is for the ring. In words you type what stands on it."),
        .. ((InputAction[])[ToHotbar, TakeOff]).Select(one => (one.Name, "In words you say what goes where: 'hotbar 3 eat bread', 'hotbar 3 empty'.")),
        .. ((InputAction[])[Choose, LineUp, LineDown, ToLeft, ToRight, PickUp, PickHalf, Fewer, More, AnotherUse, OtherSide, SortPack, Close]).Select(one => (one.Name, "It is for what is open. In words you say what you want of it.")),
        (MapAway.Name, "It is for the map that is open. In words there is none to put away."),
        .. ((InputAction[])[NewNote, ChangeNote, KeepNote, LetterBack, LetterSpace, JournalAway]).Select(one => (one.Name, "It is for the journal that is open. In words you type 'journal' and what you want of it.")),
        (Type.Name, "It opens the line in which everything is typed."),
        (Developer.Name, "It opens the menu for whoever makes the game."),
        .. ((InputAction[])[Fly, FlyFaster, FlySlower, FlyLevel, SetDown]).Select(one => (one.Name, "It is for whoever makes the game and looks a place over. A player's own eyes stay where they are, and in words one sees with those.")),
    ];

    /// <summary>Everything that can be typed and has no key, and why. A test finds any that is missing here.</summary>
    internal static readonly (string Name, string Why)[] LeftOut =
    [
        ("go", "With keys you find the way yourself."),
        ("look", "In the window you see it."),
        ("map", "In the window you see it. With maps of their own the key for that shows them."),
        ("deal", "With the key for things held down, you see the list."),
        ("reload", "It is for trying out the save. The window has no menu to save in."),
        .. ((string[])["save", "saves", "load", "autosave"]).Select(one => (one, "The window has no menu to save in. It is typed.")),
        ("loading", "It is for trying things out, at a keyboard."),
        ("help", "The window shows its keys."),
        ("keys", "The options menu has them."),
        ("move", "With keys you open your pack, pick it up and put it down there."),
        ("split", "With keys you open your pack and pick up half of it, or as many as you like."),
        ("sort", "With keys you open your pack first."),
        ("hotbar", "With keys you put it there from your pack or the ring, and see what lies there."),
        ("commands", "With keys you put it there from your pack or the ring, and see what lies there."),
        (Quick.FillAction, "It is a line of the ring."),
        ("note", "It is typed in the console."),
        ("mark", "It is typed in the console."),
        ("within", "With keys you stop when you like."),
        ("expect", "It is for scripts."),
        .. ((string[])["knows", "why-not"]).Select(one => (one, "The key that says who knows what, and the one that says why, show it for everybody at once.")),
    ];
}
