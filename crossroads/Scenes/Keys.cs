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
    internal const string Room = "room", Containers = "containers", Walking = "walking", Village = "village", Street = "street", Parish = "parish", Island = "island", Wagon = "wagon", Note = "note", Flour = "flour", Ring = "ring", Night = "night", Downpour = "downpour", Barrels = "barrels", Market = "market", HandsPlace = "hands", WaterPlace = "water", FieldPlace = "field", BattlePlace = "battle", Gate = "gate", FieldOfWar = "field-of-war", Houses = "houses", Letter = "letter", Breach = "breach", Skirmish = "skirmish", Yard = "yard";
    internal const string List = "list", Open = "open", Ringed = "commands", Filling = "filling", OnMap = "map", OnJournal = "journal", Lettering = "letters", Talking = "talking", InFlight = "in flight", Stands = "stands";

    /// <summary>Wherever the player walks about. A view that flies about goes by the same keys.</summary>
    internal static readonly string[] Afoot = [Room, Containers, Walking, Village, Street, Parish, Island, Wagon, Note, Flour, Ring, Night, Downpour, Barrels, Market, HandsPlace, WaterPlace, FieldPlace, Gate, BattlePlace, FieldOfWar, Breach, Houses, Letter, Skirmish, Yard, InFlight];
    private static readonly string[] scenes = Afoot, walked = [.. Afoot[..^1]], things = [Village, Street, Parish, Island, Wagon, Note, Flour, Night, Downpour, Gate], shown = [List, Open], chosen = [.. shown, Ringed], gone = [.. chosen, Filling, OnMap, OnJournal, Lettering, Talking];

    /// <summary>How many places the hotbar has.</summary>
    internal const int Places = 9;

    internal static readonly InputAction
        Use = new("use", "Use (hold for more)", KeyboardControl.KeyE, ControllerButton.Button2) { Group = "Things", Sets = [.. things, Letter, .. chosen, Talking, Stands] },
        ThrowCarried = new("throw-carried", "Throw what you carry", PointerButton.Secondary, ControllerButton.Button6) { SecondKey = KeyboardControl.KeyK, Group = "Things", Sets = [Street] },
        Pack = new("pack", "Your pack", KeyboardControl.KeyI, ControllerButton.Button8) { Group = "Things", Sets = things },

        Map = new("map", "Your map", KeyboardControl.KeyM, ControllerButton.Button7) { Group = "Things", Sets = [Parish] },
        // A controller has it on the ring, since no button is free in both scenes.
        Journal = new("journal", "Your journal", KeyboardControl.KeyJ) { Group = "Things", Sets = [Street, Parish, Flour, Night, Letter] },

        Strike = new("strike", "Strike (hold to strike hard)", PointerButton.Primary, ControllerButton.Button7) { SecondKey = KeyboardControl.KeyJ, Group = "Fighting", Sets = [Village, Island, Wagon, Downpour, Ring, HandsPlace, Gate, Skirmish, Yard] },
        Shoot = new("shoot", "Shoot", PointerButton.Secondary, ControllerButton.Button6) { SecondKey = KeyboardControl.KeyK, Group = "Fighting", Sets = [Village, Parish, Island, Wagon, Downpour, Barrels] },
        Throw = new("throw", "Throw (one with a fuse: hold to light it, let go to throw it)", PointerButton.Primary, ControllerButton.Button7) { SecondKey = KeyboardControl.KeyJ, Group = "Fighting", Sets = [Barrels, Market] },
        Guard = new("guard", "Guard", PointerButton.Secondary, ControllerButton.Button6) { SecondKey = KeyboardControl.KeyK, Group = "Fighting", Sets = [Ring, HandsPlace, Skirmish, Yard] },
        Rest = new("rest", "Rest", KeyboardControl.KeyF, ControllerButton.Button5) { Group = "Fighting", Sets = [Village, Parish, Wagon, Note, Flour, Downpour, Breach, Houses, Letter, Skirmish, Yard] },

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
        PickUp = new("pick-up", "Pick it up, put it down, put a mark, or read it", KeyboardControl.Space, ControllerButton.Button0) { Group = "With something open", Sets = [Ringed, Open, Filling, OnMap, OnJournal, Lettering, Talking] },
        PickHalf = new("pick-half", "Pick up half of it", KeyboardControl.KeyH, ControllerButton.Button4) { Group = "With something open", Sets = [Open] },
        Fewer = new("fewer", "Fewer, further off, or a note up", KeyboardControl.Minus, ControllerButton.Button6) { Group = "With something open", Sets = [Open, OnMap, OnJournal, Talking] },
        More = new("more", "More, nearer, or a note down", KeyboardControl.Equal, ControllerButton.Button7) { Group = "With something open", Sets = [Open, OnMap, OnJournal, Talking] },
        AnotherUse = new("another-use", "Something else with it", KeyboardControl.KeyF, ControllerButton.Button3) { SecondKey = PointerButton.Middle, Group = "With something open", Sets = [Open] },
        OtherSide = new("other-side", "The other side, or another map", KeyboardControl.KeyX, ControllerButton.Button5) { Group = "With something open", Sets = [Open, Filling, OnMap] },
        SortPack = new("sort-pack", "Sort it", KeyboardControl.KeyZ, ControllerButton.Button10) { Group = "With something open", Sets = [Open] },
        NextFilter = new("next-filter", "Show only one kind of things, or put the pack away", KeyboardControl.KeyV, ControllerButton.Button8) { Group = "With something open", Sets = [Open] },
        PackAway = new("pack-away", "Put the pack away", KeyboardControl.KeyI) { Group = "With something open", Sets = [Open] },
        Close = new("close", "Let go of it, or close", KeyboardControl.Backspace, ControllerButton.Button1) { Group = "With something open", Sets = [.. shown, Filling, OnMap, OnJournal, Lettering, Talking] },
        ToHotbar = new("to-hotbar", "Put it on the hotbar", KeyboardControl.KeyB, ControllerButton.Button11) { Group = "With something open", Sets = [Open, Ringed] },
        TakeOff = new("take-off", "Take it off the hotbar or the map, or out of the journal", KeyboardControl.Delete, ControllerButton.Button3) { Group = "With something open", Sets = [Filling, OnMap, OnJournal] },

        MapAway = new("map-away", "Put the map away", KeyboardControl.KeyM) { Group = "With something open", Sets = [OnMap] },

        NewNote = new("new-note", "Write a new note", KeyboardControl.KeyN, ControllerButton.Button5) { Group = "Journal", Sets = [OnJournal] },
        ChangeNote = new("change-note", "Write in the note", KeyboardControl.KeyE, ControllerButton.Button2) { Group = "Journal", Sets = [OnJournal] },
        KeepNote = new("keep-note", "Keep what is written", KeyboardControl.Enter, ControllerButton.Button5) { Group = "Journal", Sets = [Lettering] },
        LetterBack = new("letter-back", "Take back a letter", KeyboardControl.Delete, ControllerButton.Button2) { Group = "Journal", Sets = [Lettering] },
        LetterSpace = new("letter-space", "A space", KeyboardControl.KeyX, ControllerButton.Button3) { Group = "Journal", Sets = [Lettering] },
        JournalAway = new("journal-away", "Put the journal away", KeyboardControl.KeyJ) { Group = "Journal", Sets = [OnJournal] },

        Take = new("take", "Take") { Follows = Use, Group = "Containers", Sets = [Containers, Houses] },
        Stow = new("stow", "Put something in", KeyboardControl.KeyF, ControllerButton.Button3) { Group = "Containers", Sets = [Containers] },
        Door = new("door", "Open or shut the door") { Follows = Use, Group = "Walking hall", Sets = [Walking] },

        Recall = new("recall", "Recall", KeyboardControl.KeyX) { Group = "Parish", Sets = [Parish] },
        Anchor = new("anchor", "Set the anchor", KeyboardControl.KeyZ) { Group = "Parish", Sets = [Parish] },
        Journey = new("journey", "Set out on a journey", KeyboardControl.KeyO) { Group = "Parish", Sets = [Parish] },
        Unstick = new("unstick", "Get unstuck", KeyboardControl.KeyU) { Group = "Parish", Sets = [Parish] },
        PutDown = new("put-down", "Put something down", KeyboardControl.Comma) { Group = "Parish", Sets = [Parish] },


        CastBolt = new("cast-bolt", "Cast the bolt", KeyboardControl.Digit1, ControllerButton.Button14) { Group = "Ring", Sets = [Ring, HandsPlace] },
        CastFireball = new("cast-fireball", "Cast the fireball, or let go of the one you hold", KeyboardControl.Digit2, ControllerButton.Button15) { Group = "Ring", Sets = [Ring] },
        ReadyFireball = new("ready-fireball", "Make a fireball ready and hold it", KeyboardControl.Digit3, ControllerButton.Button2) { Group = "Ring", Sets = [Ring] },
        KeepBeam = new("keep-beam", "Keep up a beam while you hold it", KeyboardControl.Digit4, ControllerButton.Button8) { Group = "Ring", Sets = [Ring] },
        KeepShield = new("keep-shield", "Keep up a shield against spells while you hold it", KeyboardControl.Digit5, ControllerButton.Button9) { Group = "Ring", Sets = [Ring] },
        WhatCounted = new("what-counted", "Look at what counted, or go on", KeyboardControl.KeyV, ControllerButton.Button3) { Group = "Ring", Sets = [Ring] },
        ThatWasWrong = new("wrong", "That was wrong", KeyboardControl.KeyX, ControllerButton.Button5) { Group = "Ring", Sets = [Ring] },
        YardView = new("yard-view", "Look from above at parts, places and turns", KeyboardControl.KeyV, ControllerButton.Button3) { Group = "Yard", Sets = [Yard] },

        ReadyWard = new("ready-ward", "Make a left-hand ward ready, or put it away", KeyboardControl.KeyV, ControllerButton.Button2) { Group = "Hands", Sets = [HandsPlace] },
        Prime = new("prime", "Prime the rifle in two stages, or pause", KeyboardControl.KeyF, ControllerButton.Button5) { Group = "Hands", Sets = [HandsPlace] },
        NextHeld = new("next-held", "Switch to the next prop in your right hand", KeyboardControl.KeyX, ControllerButton.Button15) { Group = "Hands", Sets = [HandsPlace] },
        OffHand = new("off-hand", "Hold or put away the off-hand lantern", KeyboardControl.KeyZ, ControllerButton.Button3) { Group = "Hands", Sets = [HandsPlace] },

        FireGun = new("fire-gun", "Have the gun fire at what you point at", PointerButton.Primary, ControllerButton.Button7) { SecondKey = KeyboardControl.KeyJ, Group = "The breach", Sets = [Breach] },
        CallWagon = new("call-wagon", "Have the next wagon set out", KeyboardControl.KeyX, ControllerButton.Button3) { Group = "The breach", Sets = [Breach] },
        BringStone = new("bring-stone", "Bring the masons stone", KeyboardControl.KeyV, ControllerButton.Button2) { Group = "The breach", Sets = [Breach] },
        SetFire = new("set-fire", "Hold your torch to what you point at", PointerButton.Primary, ControllerButton.Button7) { SecondKey = KeyboardControl.KeyL, Group = "Houses", Sets = [Houses, Letter] },
        ThrowWater = new("throw-water", "Throw a bucket of water", PointerButton.Secondary, ControllerButton.Button6) { SecondKey = KeyboardControl.KeyK, Group = "Houses", Sets = [Houses, Letter] },
        LayBomb = new("lay-bomb", "Lay a bomb", KeyboardControl.KeyX, ControllerButton.Button3) { Group = "Houses", Sets = [Houses, Letter] },
        PutLetter = new("put-letter", "Put the letter down, or into the drawer beside you", KeyboardControl.KeyZ, ControllerButton.Button14) { Group = "Houses", Sets = [Letter] },
        BurnLetter = new("burn-letter", "Burn the letter", KeyboardControl.KeyV, ControllerButton.Button15) { Group = "Houses", Sets = [Letter] },

        FieldMode = new("field-mode", "Switch travel mode (walker or wagon)", KeyboardControl.KeyX, ControllerButton.Button15) { Group = "Field travel", Sets = [FieldPlace] },
        FieldGoal = new("field-goal", "Cycle open-ground destination", KeyboardControl.KeyZ, ControllerButton.Button3) { Group = "Field travel", Sets = [FieldPlace] },
        FieldGate = new("field-gate", "Toggle the stone bridge gate", KeyboardControl.KeyV, ControllerButton.Button2) { Group = "Field travel", Sets = [FieldPlace] },
        FieldGo = new("field-go", "Set out on the route or advance along it", KeyboardControl.KeyF, ControllerButton.Button5) { Group = "Field travel", Sets = [FieldPlace] },
        FieldStepDown = new("field-step-down", "Step down onto the real ground", KeyboardControl.KeyE, ControllerButton.Button6) { Group = "Field travel", Sets = [FieldPlace] },


        BattleChoose = new("battle-choose", "Choose where to walk", KeyboardControl.Digit1, ControllerButton.Button14) { Group = "Battle", Sets = [BattlePlace] },
        BattleWalk = new("battle-walk", "Walk there", KeyboardControl.Digit2, ControllerButton.Button15) { Group = "Battle", Sets = [BattlePlace] },
        BattleRow = new("battle-row", "Stand in the row, or step out", KeyboardControl.Digit3, ControllerButton.Button2) { Group = "Battle", Sets = [BattlePlace] },
        BattleDeed = new("battle-deed", "Do what one person can do here", KeyboardControl.Digit4, ControllerButton.Button3) { Group = "Battle", Sets = [BattlePlace] },
        BattleAsk = new("battle-ask", "Ask whoever is beside you", KeyboardControl.Digit5, ControllerButton.Button5) { Group = "Battle", Sets = [BattlePlace] },
        BattlePass = new("battle-pass", "Until something happens", KeyboardControl.Digit6, ControllerButton.Button6) { Group = "Battle", Sets = [BattlePlace] },

        Fly = new("fly", "The view flies off, or comes back", KeyboardControl.Tab, ControllerButton.Button11) { Group = "Flying view", Sets = scenes },
        FlyFaster = new("fly-faster", "Faster", WheelDirection.Up, ControllerButton.Button7) { Group = "Flying view", Sets = [InFlight] },
        FlySlower = new("fly-slower", "Slower", WheelDirection.Down, ControllerButton.Button6) { Group = "Flying view", Sets = [InFlight] },
        FlyLevel = new("fly-level", "Keep the height, or not", KeyboardControl.KeyQ, ControllerButton.Button3) { Group = "Flying view", Sets = [InFlight] },
        SetDown = new("set-down", "Stand under the view", KeyboardControl.KeyE, ControllerButton.Button2) { Group = "Flying view", Sets = [InFlight] },

        Restart = new("restart", "Start again", KeyboardControl.KeyR) { Group = "Scenes", Sets = scenes },
        Type = new("type", "Play by typing", KeyboardControl.Slash) { Group = "Scenes" },
        Developer = new("developer", "Developer menu", KeyboardControl.Backquote) { Group = "Scenes" };

    /// <summary>The places of the hotbar, on the number keys (also choose numbered slices on the radial or lines in conversation).</summary>
    internal static readonly InputAction[] Numbers =
        [.. Enumerable.Range(1, Places).Select(place => new InputAction($"place-{place}", $"Place {place}", KeyboardControl.Digit1 + (uint)(place - 1)) { Group = "Hotbar", Sets = [.. things, Ringed, Talking] })];


    /// <summary>All of them, in the order in which the menu has them.</summary>
    internal static readonly InputAction[] All =
    [
        Use, ThrowCarried, Pack, Map, Journal, Strike, Shoot, Throw, Guard, Rest,
        .. Numbers, PreviousPlace, NextPlace, UseChosen, Commands, RingBack,
        World, Pause, OneStep, HalfSecond, UntilReady, UntilNews,
        Choose, LineUp, LineDown, ToLeft, ToRight, PickUp, PickHalf, Fewer, More, AnotherUse, OtherSide, SortPack, NextFilter, Close, ToHotbar, TakeOff, MapAway, PackAway,
        NewNote, ChangeNote, KeepNote, LetterBack, LetterSpace, JournalAway,
        Take, Stow, Door,
        Recall, Anchor, Journey, Unstick, PutDown,
        CastBolt, CastFireball, ReadyFireball, KeepBeam, KeepShield, WhatCounted, ThatWasWrong, YardView,
        ReadyWard, Prime, NextHeld, OffHand,
        FireGun, CallWagon, BringStone,
        SetFire, ThrowWater, LayBomb, PutLetter, BurnLetter,
        FieldMode, FieldGoal, FieldGate, FieldGo, FieldStepDown,
        BattleChoose, BattleWalk, BattleRow, BattleDeed, BattleAsk, BattlePass,
        Fly, FlyFaster, FlySlower, FlyLevel, SetDown,
        Restart, Type, Developer,
    ];

    /// <summary>What they ask for in every scene.</summary>
    internal static IEnumerable<Key> Everywhere(FpsInput input) =>
    [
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

    /// <summary>The one for things. <see cref="Hands"/> work it, because it can be held, and ask for what it does. A tap is in words "use", or puts down what is carried.</summary>
    internal static Key ForUse(Hands hands, PlayerBody player, IScene scene) =>
        new(Use, null, scene.Carrying is { } carry ? new WithExtra(hands.Words.Names, carry.PlaceAction) : hands.Words.Names,
            () => scene.Carrying is { } c && c.IsCarrying() ? new Asked(c.PlaceAction) : new Asked("use", hands.At(player.Gaze)));

    private sealed class WithExtra(IReadOnlyList<string> inner, string extra) : IReadOnlyList<string>
    {
        public int Count => inner.Count + 1;
        public string this[int index] => index < inner.Count ? inner[index] : extra;
        public IEnumerator<string> GetEnumerator()
        {
            foreach (string item in inner) yield return item;
            yield return extra;
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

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
        ("restart", "It is for trying things out. The ring has it."),
        (Notebook.OpenAction, "No button is free wherever there is a journal. The ring has it."),
    ];

    /// <summary>Every action with a key that asks for nothing on the list, and why. A test finds any that is missing here.</summary>
    internal static readonly (string Name, string Why)[] NoWord =
    [
        (PreviousPlace.Name, "It chooses a place on the hotbar. In words you say what lies there."),
        (NextPlace.Name, "It chooses a place on the hotbar. In words you say what lies there."),
        (Commands.Name, "It shows the ring. In words you type what stands on it."),
        (RingBack.Name, "It is for the ring. In words you type what stands on it."),
        .. ((InputAction[])[ToHotbar, TakeOff]).Select(one => (one.Name, "In words you say what goes where: 'hotbar 3 eat bread', 'hotbar 3 empty'.")),
        .. ((InputAction[])[Choose, LineUp, LineDown, ToLeft, ToRight, PickUp, PickHalf, Fewer, More, AnotherUse, OtherSide, SortPack, NextFilter, Close]).Select(one => (one.Name, "It is for what is open. In words you say what you want of it.")),
        (PackAway.Name, "It is for the pack that is open. In words there is none to put away."),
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
        ("log", "It is a line of the ring, and opens the text log and line to type in."),
        ("release", "It is a line of the ring, and happens by itself when you let go or fall."),
        ("note", "It is typed in the console."),
        ("mark", "It is typed in the console."),
        ("within", "With keys you stop when you like."),
        ("expect", "It is for scripts."),
        .. ((string[])["start", "heads", "why", "follow", "marks", "rain", "hurry", "push", "lightning", "travel", "route", "meeting", "field", "gate", "battle", "flood", "close-ground", "island", "shot", "fire", "darken", "set-off", "wide", "even", "thin-walls", "they-run", "carts", "patient", "fireproof", "ring-of-fire", "minute", "equip", "sheathe", "hide-hands", "dummy", "policy", "dive", "surface", "water-breathing", "protect", "revive", "stealing", "neighbours", "firemen", "befalls", "prefer-front", "tactical", "yard-gate", "scenario", "away"]).Select(one => (one, "It is for trying things out. The developer menu has it.")),
        .. ((string[])["knows", "why-not"]).Select(one => (one, "The developer menu shows it for everybody at once.")),
    ];
}
