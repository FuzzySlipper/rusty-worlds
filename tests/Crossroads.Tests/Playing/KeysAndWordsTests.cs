using System.Numerics;
using Crossroads.Causeway;
using Crossroads.Flour;
using Crossroads.Houses;
using Crossroads.Island;
using Crossroads.Parish;
using Crossroads.Player;
using Crossroads.Scenes;
using Hands = Crossroads.Scenes.Hands;
using Crossroads.Tests.Scenes;
using Crossroads.Tests.Village;
using Crossroads.Street;
using Crossroads.Village;
using Crossroads.Wagon;
using Crossroads.WatchGate;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Playing;

/// <summary>Whatever can be done with a key can be asked for in words, and comes to the same. Every key in turn is tried in <see cref="EveryKeyInTurnTests"/>.</summary>
public sealed class KeysAndWordsTests
{
    private const float Step = 1f / 60;

    /// <summary>What there is to ask and to switch in the street at night.</summary>
    private static readonly string[] AtNight = ["heads", "why", "follow", "marks", "rain", "knows", "why-not"], InTheRain = ["hurry", "push", "lightning"],
        AmongTheBarrels = ["set-off", "wide", "even", "thin-walls", "they-run"], OnMarketDay = ["carts", "patient", "fireproof", "ring-of-fire", "minute"],
        InTheHands = ["equip", "sheathe", "hide-hands", "dummy"], InTheWater = ["policy", "dive", "surface", "water-breathing", "protect", "revive"],
        // What is at the wagon, far from the yard, and what one says to somebody only once they have said something: that has tests of its own.
        AwayFromTheBaker = ["take", "put", "shut", "open", "shove", "clear", "promise", "refuse", "later", "give-back", "it-is-here", "has-it-come", "pay", "who-cleared"],
        // The same of the letter: these come once something else has been said or done, or belong to somebody who stands elsewhere.
        LaterWithTheLetter = ["refuse", "later", "hand-over", "she-has-it", "bring-back", "it-is-gone", "what-came-of-it", "pay", "where-is-she", "where-is-the-letter", "sell", "buy-back", "burn-letter"];

    // The causeway on three of its mornings.
    private static bool OnTheCauseway(string scene) => scene is "causeway" or "note" || IsRainy(scene);
    private static bool IsRainy(string scene) => scene.StartsWith("downpour", StringComparison.Ordinal);

    public static TheoryData<string> Names => new(SceneList.All.Select(scene => scene.Name));

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_key_has_its_action_and_every_action_its_key(string scene) => Play(scene, stage =>
    {
        // The keyboard with the mouse and the controller each for itself, so that neither hides what the other lacks.
        string[] byKey = [.. stage.Keys.Where(key => stage.Controls.Label(key.Action, false).Length > 0).SelectMany(key => key.Actions), .. stage.WalkingKeys.Select(way => way.Asked.Do), .. Keys.Moved.Where(moved => !moved.Name.EndsWith("stick")).Select(moved => moved.Asked.Do)];
        string[] byButton = [.. stage.Keys.Where(key => stage.Controls.Label(key.Action, true).Length > 0).SelectMany(key => key.Actions), .. Keys.Moved.Where(moved => moved.Name.EndsWith("stick")).Select(moved => moved.Asked.Do)];
        string[] asked = [.. byKey, .. byButton];
        string[] listed = [.. stage.Actions.All.Select(action => action.Name), "keys", .. Typist.Asides.Select(aside => aside.Form.Split(' ')[0])], left = [.. Keys.LeftOut.Select(one => one.Name)];
        // Not every scene has a hotbar.
        if (stage.Hotbar is null) left = [.. left.Except(["hotbar", "commands", "arrange"])];
        else listed = [.. listed, "hotbar", "commands"];
        // The keys for the places of a pack are those of the hotbar.
        if (stage.Hotbar is null && stage.Scene.PackHasPlaces) left = [.. left, PackPlaces.Name];
        // These are for a pack with places, which not everyone has.
        if (stage.Hands?.Search is null) left = [.. left.Except(["move", "split", "sort"])];
        // Only at night there is anybody to get past.
        if (scene != "night") left = [.. left.Except(scene == "houses" ? AtNight.Except(["rain"]) : AtNight)];
        // Over the battle it marks who is a person. Whether they can lose heart, and how steady they are, is on its page.
        if (scene == "skirmish") left = [.. left, "marks", "hearts", "steady"];
        if (scene != "wagon") left = [.. left.Except(["travel", "route", "meeting"])];
        if (!IsRainy(scene)) left = [.. left.Except(InTheRain)];
        if (!scene.StartsWith("walking")) left = [.. left.Except(["flood"])];
        if (scene != "parish") left = [.. left.Except(["close-ground"])];
        if (scene != "island") left = [.. left.Except(["island", "shot", "fire", "darken"])];
        if (scene != "barrels") left = [.. left.Except(AmongTheBarrels)];
        if (scene != "market") left = [.. left.Except(OnMarketDay)];
        if (scene != "hands") left = [.. left.Except(InTheHands)];
        if (scene != "water") left = [.. left.Except(InTheWater)];
        if (scene != "field") left = [.. left.Except(["field"])];
        if (scene != "gate") left = [.. left.Except(["gate"])];
        if (scene is not ("houses" or "letter")) left = [.. left.Except(["neighbours", "firemen"])];
        if (scene is not ("letter" or "robber")) left = [.. left.Except(["befalls"])];
        if (!scene.StartsWith("battle-")) left = [.. left.Except(["battle"])];
        if (scene != "street") left = [.. left.Except(["release", "stealing"])];
        if (scene is not ("yard" or "road" or "hill")) left = [.. left.Except(["prefer-front", "tactical", "yard-gate", "scenario", "away"])];
        Assert.Empty(asked.Except(listed));
        Assert.Empty(listed.Except(byKey).Except(left));
        Assert.Empty(left.Intersect(asked));
        Assert.All(left, one => Assert.Contains(one, listed));
        Assert.Distinct(stage.Keys.Select(key => key.Name));
        // Each of them means something here, and so has its key here.
        Assert.All(stage.Keys, key => Assert.True(key.Action.Sets.Contains(stage.Scene.Place), key.Name));
        // A controller has fewer buttons, and reaches the rest by the hotbar, or by the list that the one for using things shows.
        string[] without = [.. Keys.NoButton.Select(one => one.Name).Where(one => (one != Notebook.OpenAction || stage.Notebook is not null))];
        Assert.Empty(byKey.Except(byButton).Except(without));
        Assert.Empty(without.Intersect(byButton));
        Assert.Empty(without.Except(byKey));
    });

    /// <summary>
    /// Whatever the options menu shows either asks for something on the list in some scene, or is said to ask for nothing. The
    /// Engine has given each the keys it begins with, so no two that mean something in one place begin with the same.
    /// </summary>
    [Fact]
    public void Everything_in_the_menu_does_something()
    {
        HashSet<string> does = [];
        foreach (string scene in SceneList.All.Select(scene => scene.Name))
            Play(scene, stage =>
            {
                does.UnionWith([.. stage.Keys.Select(key => key.Name), .. stage.WalkingKeys.Select(way => way.Action.Name)]);
                InputAction[] all = [.. Keys.All, .. stage.WalkingKeys.Select(way => way.Action), .. stage.Keys.Select(key => key.Action).Where(action => action.Name is "jump" or "crouch")];
                Assert.Equal(all.Select(action => action.Name).Order(), stage.Controls.All.ToArray().Select(one => one.Name).Order());
                foreach (InputAction action in all) Assert.Equal((action.Name, Window.Of(action).Count()), (action.Name, One(stage, action.Name).Controls.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length));
            });
        string[] nothing = [.. Keys.NoWord.Select(one => one.Name)];
        Assert.Empty(does.Intersect(nothing));
        Assert.Equal(Keys.All.Select(action => action.Name).Order(), does.Except(["jump", "crouch", "forward", "back", "left", "right"]).Concat(nothing).Order());
    }

    /// <summary>Presses every key there is but those on the list. One that did anything would be a way to play that has no words.</summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void No_key_does_anything_that_the_list_does_not_have(string scene) => InTheWindow(scene, (product, window) =>
    {
        HashSet<ActionControl> listed = [.. product.Stage.Keys.Select(key => key.Action).Concat(product.Stage.WalkingKeys.Select(way => way.Action)).Append(Keys.Commands).Append(Keys.Type).Append(Keys.Developer).Append(Keys.Fly).SelectMany(Window.Of)];
        window.Update(600);
        string stood = All(product.Stage);
        foreach (KeyboardControl key in Enum.GetValues<KeyboardControl>())
        {
            if (listed.Contains(key)) continue;
            window.Tap(key);
            window.Update(2);
            Assert.True(All(product.Stage) == stood, $"{key} does something, and no action does.");
        }
        foreach (PointerButton button in Enum.GetValues<PointerButton>())
        {
            if (listed.Contains(button)) continue;
            window.Send(new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = button, Edge = InputEdge.Pressed });
            window.Send(new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = button, Edge = InputEdge.Released });
            window.Update(2);
            Assert.True(All(product.Stage) == stood, $"The {button} button does something, and no action does.");
        }
        foreach (ControllerButton button in Enum.GetValues<ControllerButton>())
        {
            if (listed.Contains(button)) continue;
            window.Send(Edge(button, InputEdge.Pressed), Edge(button, InputEdge.Released));
            window.Update(2);
            Assert.True(All(product.Stage) == stood, $"{button} does something, and no action does.");
        }
    });

    /// <summary>
    /// While it is paused nothing can be done but turn the view, choose how time goes, and use what is in the pack. All else is
    /// refused with that, by key, by button and in words, and nothing of it comes once the pause is over.
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void In_a_pause_all_but_the_pack_is_refused_and_says_so(string scene) => InTheWindow(scene, (product, window) =>
    {
        const string Why = "The world is held by the pause key.";
        Stage stage = product.Stage;
        window.Update(600);
        Assert.Null(stage.Ask(new("pause")));
        string stood = All(stage);
        string[] goOn = [.. stage.Actions.All.Where(action => action.WhileHeld).Select(action => action.Name)];
        Assert.Empty(goOn.Except(["turn", "wait", "world", "pause", "start", "restart", "reload", "save", "saves", "load", "autosave", "loading", "log", "deal", "use-place", "move", "split", "sort", "arrange", Stage.MapAction, Notebook.OpenAction, "what-counted", "wrong", "yard-view", "travel", "route", "meeting", "field", "field-mode", "field-goal", "field-gate", "field-go", "field-step-down", .. AtNight]).Except(stage.Hands?.Words.Names ?? []));
        // The list grows as they come to know of things.
        HashSet<string> done = [];
        while (stage.Actions.All.FirstOrDefault(action => done.Add(action.Name)) is PlayerAction action)
        {
            if (action.WhileHeld) continue;
            Asked asked = new(action.Name, action.NeedsOne ? action.Choices!().First() : null, action.NeedsMuch ? action.Much!.Least : null);
            Assert.Equal((asked, Why), (asked, stage.Ask(asked)?.Why));
        }
        foreach (Key key in stage.Keys)
        {
            if (key.Asks() is null || key.Actions.Any(goOn.Contains)) continue;
            foreach (ActionControl control in Window.Of(key.Action))
            {
                Assert.Null(stage.Ask(new("turn", "left", 0)));
                window.Send(Edge(control, InputEdge.Pressed));
                window.Update(2);
                window.Send(Edge(control, InputEdge.Released));
                Assert.Equal((key.Name, control, Why), (key.Name, control, stage.Refused?.Why));
            }
        }
        Assert.Equal(stood, All(stage));
        Assert.Null(stage.Ask(new("pause")));
        window.Update(5);
        Assert.Equal((null, null), (stage.Play.TakenBy, stage.Presses.Kept));
    });

    /// <summary>
    /// The same at each thing and person within reach that could be used just then: the key, the button, the list that the key shows
    /// and every word for it. What is in their own pack can be used, which the tests of the pack and the bandage go through.
    /// </summary>
    [Theory]
    [InlineData("village", 7, 0)]
    [InlineData("raid", 6, 0)]
    [InlineData("street", 10, 6)]
    [InlineData("parish", 2, 0)]
    [InlineData("wagon", 5, 1)]
    public void In_a_pause_nothing_in_the_world_can_be_used(string scene, int things, int withAList) => InTheWindow(scene, (product, window) =>
    {
        const string Why = "The world is held by the pause key.";
        Stage stage = product.Stage;
        Hands hands = stage.Hands!;
        (Uses uses, ActorId player) = (stage.Scene.Usable!.Value.Uses, stage.Scene.Usable.Value.Player);
        List<Usable> all = [];
        uses.Near(player, stage.Player.Feet, 1000, all);
        List<string> tried = [];
        int lists = 0;
        foreach (Usable thing in all.ToArray())
        {
            if (!Reach(thing.Id) || hands.At(stage.Player.Gaze) is not string name) continue;
            Use[] offered = [.. hands.Pointing.Offered];
            Assert.Null(stage.Ask(new("pause")));
            string stood = All(stage);
            foreach (ProductInputEvent key in (ProductInputEvent[])[Edge(KeyboardControl.KeyE, default), Edge(ControllerButton.Button2, default)])
            {
                Again();
                Press(key, 0);
                Assert.Equal((thing.Id, Why), (thing.Id, stage.Refused?.Why));
                // Holding it shows the list where there is one, and the next press does what is chosen there.
                Again();
                Press(key, 60);
                if (hands.Key.Showing is null) continue;
                lists++;
                Again();
                Press(key, 0);
                Assert.Equal((thing.Id, Why), (thing.Id, stage.Refused?.Why));
                hands.Key.Close();
            }
            foreach (string verb in offered.Where(use => use.WhyNot is null).Select(use => use.Verb.Name).Append("use"))
                Assert.Equal((thing.Id, verb, Why), (thing.Id, verb, stage.Ask(new(verb, name))?.Why));
            Assert.Equal((thing.Id, stood), (thing.Id, All(stage)));
            Assert.Null(stage.Ask(new("pause")));
            window.Update(2);
            Assert.Equal((thing.Id, null, null), (thing.Id, stage.Play.TakenBy, stage.Presses.Kept));
            tried.Add(thing.Id);
        }
        Assert.True(tried.Count >= things && lists >= withAList, $"{tried.Count} of {all.Count}, {lists} lists: {string.Join(", ", tried)}, of {string.Join(", ", all.Select(one => one.Id))}");

        bool Reach(string id)
        {
            for (int i = 0; i < 24; i++)
            {
                if (!uses.TryGet(id, out Usable thing)) return false;
                Vector3 middle = thing.Placed.Bounds.Middle;
                (float sin, float cos) = MathF.SinCos(i % 8 * MathF.PI / 4);
                float off = .9f + i / 8 * .4f;
                Vector3 beside = new(middle.X + sin * off, .02f, middle.Z + cos * off);
                if (!stage.Scene.Ground.Fits(stage.Player.Upright, beside)) continue;
                stage.Player.Place(beside, 0);
                stage.Player.LookAt(middle);
                // One step, and then everybody knows where they stand.
                Assert.Null(stage.Ask(new("wait", "step")));
                window.Update(2);
                stage.Player.LookAt(middle);
                window.Send();
                if (hands.Pointing.At?.Id == id && hands.Pointing.Offered.Count > 0 && hands.Words.WouldRefuse(id) is null) return true;
            }
            return false;
        }

        void Again() => Assert.Null(stage.Ask(new("turn", "left", 0)));

        void Press(ProductInputEvent key, int updates)
        {
            window.Send(key with { Edge = InputEdge.Pressed });
            window.Update(updates);
            window.Send(key with { Edge = InputEdge.Released });
        }
    });

    /// <summary>The hotbar says so as well at each place but the bandage's, and what is chosen there isn't done by button either.</summary>
    [Fact]
    public void In_a_pause_the_hotbar_says_so_too() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(60);
        window.Tap(KeyboardControl.KeyP);
        Assert.Equal(["The world is held by the pause key.", "The world is held by the pause key.", "The world is held by the pause key.", "You aren't hurt."], stage.OnHotbar().Select(place => place.WhyNot));
        window.Send(Edge(ControllerButton.Button15, InputEdge.Pressed), Edge(ControllerButton.Button15, InputEdge.Released));
        window.Send(Edge(ControllerButton.Button3, InputEdge.Pressed), Edge(ControllerButton.Button3, InputEdge.Released));
        Assert.Equal("The world is held by the pause key.", stage.Refused?.Why);
        window.Tap(KeyboardControl.KeyP);
        window.Update(5);
        Assert.Null(stage.Play.TakenBy);
    });

    /// <summary>
    /// A stick pushed all the way for a while is the same walk as typed, to the last digit, and the other turns the view as far as
    /// typed. In a world that waits it goes on for as long as the stick is pushed.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_sticks_walk_and_turn_as_the_words_do(bool waits) => InTheWindow("room", (product, window) => Play("room", stage =>
    {
        product.Stage.Play.Waits = stage.Play.Waits = waits;
        window.Update(60);
        KeepUp();
        Vector3 from = stage.Player.Feet;
        window.Send(Stick(ControllerAxis.Axis1, -1));
        window.Update(waits ? 45 : 44);
        window.Send(Stick(ControllerAxis.Axis1, 0));
        window.Update(60);
        Assert.Null(stage.Ask(new("hold", "forward", .75)));
        KeepUp();
        Assert.True(Vector3.Distance(from, stage.Player.Feet) > 2, $"{from} {stage.Player.Feet}");
        Assert.Equal(Window.All(stage), Window.All(product.Stage));

        float yaw = product.Stage.Player.YawDegrees;
        string stood = Window.All(product.Stage);
        window.Send(Stick(ControllerAxis.Axis2, .5f));
        window.Update(20);
        window.Send(Stick(ControllerAxis.Axis2, 0));
        float turned = product.Stage.Player.YawDegrees - yaw;
        Assert.True(turned > 5, $"{turned}");
        window.Update(20);
        Assert.Equal(turned, product.Stage.Player.YawDegrees - yaw);
        Assert.Equal(stood, Window.All(product.Stage));
        Assert.Null(stage.Ask(new("turn", "right", turned)));
        Assert.Equal(product.Stage.Player.YawDegrees, stage.Player.YawDegrees, .001);

        void KeepUp()
        {
            while (stage.Played < product.Stage.Played - .001) Assert.True(stage.Step(default, Step));
        }
    }));

    [Fact]
    public void The_view_turns_as_far_in_words_as_with_the_mouse() => InTheWindow("room", (product, window) => Play("room", stage =>
    {
        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 100, Y = 30 });
        PlayerBody seen = product.Stage.Player;
        Assert.True(seen.YawDegrees > 5 && seen.PitchDegrees < -1, $"{seen.YawDegrees} {seen.PitchDegrees}");
        Assert.Null(stage.Ask(new("turn", Much: seen.YawDegrees)));
        Assert.Null(stage.Ask(new("turn", "down", -seen.PitchDegrees)));
        Assert.Equal((seen.YawDegrees, seen.PitchDegrees), (stage.Player.YawDegrees, stage.Player.PitchDegrees), (one, other) => MathF.Abs(one.Item1 - other.Item1) + MathF.Abs(one.Item2 - other.Item2) < .001f);
        Assert.Null(stage.Ask(new("turn", "left", seen.YawDegrees)));
        Assert.Equal(0, stage.Player.YawDegrees, .001);
    }));

    /// <summary>
    /// Every action where it can be done, in a world that waits: it goes on because of what the list says and of nothing else,
    /// and for an action that takes no time it doesn't go on at all.
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void The_list_says_truly_what_an_action_takes_time_for(string scene) => Play(scene, goes: stage =>
    {
        // Whoever can be talked to on the island is in its village.
        if (stage.Scene is IslandScene island) Assert.True(island.GoToVillage());
    }, play: stage =>
    {
        stage.Play.Waits = true;
        Settle();
        bool inVillage = stage.Scene is VillageScene;
        // The list grows as they come to know of things.
        HashSet<string> done = [];
        while (stage.Actions.All.OrderByDescending(action => OnlyByDay(action.Name)).FirstOrDefault(action => done.Add(action.Name)) is PlayerAction action)
        {
            Asked asked = action.Name switch
            {
                "hold" => new("hold", "back", .5),
                "turn" => new("turn", Much: 15),
                "wait" => new("wait", Much: .5),
                "go" => new("go", "south", 1),
                // Whether the world waits is what the rest is measured by, another scene begins in the air, and saving does nothing to this one.
                "world" or "pause" or "start" or "restart" or "reload" or "save" or "saves" or "load" or "autosave" or "loading" or "island" => default,
                "drop" or "eat" or "put" when scene is "street" or "island" => new(action.Name, "bread"),
                "buy" or "take" when scene == "island" => new(action.Name, "torch", 1),
                "sell" or "offer" when scene == "island" => new(action.Name, "bread", 1),
                "drop" or "put" when (scene is "wagon" or "flour" || OnTheCauseway(scene)) => new(action.Name, "beans"),
                "travel" when scene == "wagon" => new("travel", "forward"),
                "route" when scene == "wagon" => new("route", "to-store"),
                "meeting" when scene == "wagon" => new("meeting", "watch"),
                "field" when scene == "field" => new("field", "go-store"),
                "gate" when scene == "gate" => new("gate", "face"),
                "take" or "put" or "wear" or "take-off" when scene == "gate" => new(action.Name, "coat"),
                "split" when scene == "gate" => default,
                "battle" => new("battle", "even", 1),
                "walk" when scene.StartsWith("battle-") => new("walk", "your-leader"),
                "deed" => new("deed", "tell"),
                PackPlaces.Name => new(action.Name, Much: 1),
                "move" => new(action.Name, InThePack(), 3),
                "split" => new(action.Name, InThePack(), 1),
                "sort" => new(action.Name),
                "take" when inVillage => new(action.Name, "venison"),
                "put" when inVillage => new(action.Name, "bandage"),
                "apply" => new(action.Name, "bandage"),
                "smear" => new(action.Name, "venom"),
                "eat" => new(action.Name, "venison"),
                "knows" or "why-not" => new(action.Name, "watchman"),
                "set-off" => new(action.Name, "barrel-1"),
                "wide" => new(action.Name, Much: 6),
                // They are soldiers from the start, which is 50.
                "steady" => new(action.Name, Much: 80),
                "cast" or "ready" when scene == "ring" => new(action.Name, "fireball"),
                "keep" when scene == "ring" => new(action.Name, "beam", .5),
                "aim" when scene == "breach" => new(action.Name, "stretch"),
                "befalls" => new(action.Name, scene == "robber" ? "robber-hurt" : "she-moves"),
                "light" or "douse" or "bomb" when scene is "houses" or "letter" => new(action.Name, "left-front"),
                "policy" when scene == "water" => new(action.Name, "immediate"),
                "stealing" when scene == "street" => new(action.Name, "policy"),
                _ => new(action.Name),
            };
            // One fires in the village itself, helps up whoever is hit and is sorry for it. That has tests of its own.
            if (action.Name is "fire" or "raise" or "sorry" or "ask" or "who-told" && scene == "island") continue;
            // What one does with the things of the street is tried by day.
            if (scene == "night" && !AtNight.Contains(action.Name)) continue;
            if (scene == "letter" && LaterWithTheLetter.Contains(action.Name)) continue;
            if (scene == "flour" && AwayFromTheBaker.Contains(action.Name)) continue;
            // Under the rules in which anyone can die nobody lies there beaten.
            // By the table there is no storm that anybody could push.
            if (asked == default || scene == "village-mortal" && action.Name == "aid" || scene == "downpour-by-day" && action.Name == "push") continue;
            if (stage.Scene is IslandScene && action.Name is ("talk" or "use" or "mind")) BeforeTheGuard();
            if (stage.Scene is IslandScene)
            {
                InTheShop(action.Name);
                asked = WithGear(action.Name) ?? asked;
            }
            string? by = scene == "island" ? null : scene is "houses" or "letter" ? action.Name switch { "use" or "talk" when scene is "letter" => "smith", "light" or "douse" or "bomb" or "deal" => "left-door", _ => null } : scene == "street" ? InTheStreet(action.Name) : scene == "parish" ? InTheParish(action.Name) : scene == "gate" ? AtTheGate(action.Name) : (scene == "wagon" || OnTheCauseway(scene)) ? OnTheRoad(action.Name) : scene == "flour" ? action.Name is "use" or "talk" or FlourAsking.Wrong or FlourAsking.Wagon ? "baker" : null : action.Name switch { "take" or "put" when inVillage => Hunted(), "take" or "stow" => "chest", "use" => "keeper", "room" => "inn-door", "travel" => "gateway", "aid" or "peace" or "invite" or "part" or "surrender" or "yes" or "no" or "report" => "guard", "escort" => "trader-1", "search" => Hunted(), _ => null };
            if (by is not null) StandBy(by);
            // In a raid the guard may have been struck since, and so may the player: how the fight goes is not what this is about.
            if (by == "guard") Village().Harm.Heal(Village().Guard, 1000, "a rest");
            if (scene == "raid") Village().Harm.Heal(Village().Player, 1000, "a rest");
            // At its edge nobody is near enough to be somebody.
            if (stage.Scene is Crossroads.Skirmish.SkirmishScene && action.Name == "deal")
            {
                stage.Player.Place(new(0, 0, 14), 0);
                Assert.Null(stage.Ask(new("wait", Much: .5)));
                Settle();
                stage.Sight.Look(stage.Player.Gaze, stage.Played);
            }
            switch (action.Name)
            {
                // The ring has just brought them to the spot it knows.
                case "anchor": Assert.Null(stage.Ask(new("go", "south", 1))); Settle(); break;
                case "put" when scene != "letter":
                case "take" when inVillage:
                    Assert.Null(stage.Ask(new("search", by)));
                    Settle();
                    break;
                // The first wagon has arrived by then.
                case "wagon" when scene == "breach": Assert.Null(stage.Ask(new("rest", Much: 1))); Settle(); break;
                // They come only if something burns, and if anybody may help.
                case "firemen" when stage.Scene is HousesScene { Game: var houses }:
                    houses.Neighbours.Help = true;
                    houses.Light(houses.SiteOf(1).Part(HouseMap.Front));
                    Settle();
                    break;
                // The letter lies upstairs, or where it has just been put down.
                case "take" when scene is "houses" or "letter": Assert.Null(stage.Ask(new("go", "letter"))); Settle(); break;
                // What they threw has had all of them go off.
                case "set-off": Assert.Null(stage.Ask(new("restart"))); Settle(); break;
                // Nobody waits a minute while somebody burns.
                case "minute" when stage.Scene is Crossroads.Market.MarketScene { Game: var market }: while (market.NoTime is not null) market.Step(Step, stage.Player.Feet, default); break;
                // They have one ready from the action before.
                case "keep" when stage.Scene is Crossroads.Ring.RingScene ring: Assert.True(ring.Fight.Spells!.PutsAway()); break;
                // Only an empty rifle can be primed, and a ready ward has to be put away before switching to a two-handed prop.
                case "prime" when stage.Scene is Crossroads.Holding.HoldingScene handsScene:
                    if (handsScene.Game.PlayerDoing.Of(RustyWorlds.Actors.Hands.Left).Ready is not null) Assert.Null(stage.Ask(new("ward")));
                    Assert.Null(stage.Ask(new("equip", Crossroads.Holding.HoldingGame.Rifle)));
                    Settle();
                    if (handsScene.Game.RifleLoaded) { Assert.Null(stage.Ask(new("strike"))); Settle(); }
                    break;
                case "equip" when stage.Scene is Crossroads.Holding.HoldingScene handsEquip:
                    asked = new("equip", handsEquip.Game.Hands.RequestedOf(RustyWorlds.Actors.Hands.Right) == Crossroads.Holding.HoldingGame.Blade
                        ? Crossroads.Holding.HoldingGame.Rifle
                        : Crossroads.Holding.HoldingGame.Blade);
                    break;
                case "field-go" when stage.Scene is Crossroads.Field.FieldScene fieldGo:
                    fieldGo.Game.Configure(mode: Crossroads.Field.FieldMode.Walker, goal: Crossroads.Field.FieldMap.SouthBranchPlace);
                    break;
                case "field-step-down" when stage.Scene is Crossroads.Field.FieldScene fieldStep && !fieldStep.Game.Travel.IsActive:
                    fieldStep.Game.Configure(mode: Crossroads.Field.FieldMode.Walker, goal: Crossroads.Field.FieldMap.SouthBranchPlace);
                    Assert.Null(stage.Ask(new("field-go")));
                    break;
                case "row" or "deed" when stage.Scene is Crossroads.Battles.BattleScene:
                    Assert.Null(stage.Ask(new("walk", action.Name == "deed" ? "your-leader" : scene == "battle-field" ? "farm" : "bridge")));
                    Assert.Null(stage.Ask(new("pass", Much: 5)));
                    break;
                // A room costs a coin.
                case "room": Village().Take(Village().Keeper, "coin", 1); break;
                case "aid": Village().Harm.Hurt(Village().Guard, Blow.Everything("a fall")); break;
                case "smear": Village().Take(Village().Of("wolf-1"), "venom", 1); break;
                case "sort" when inVillage: Assert.Null(stage.Ask(new("move", "bandage", 3))); break;
                case "apply": Village().Harm.Hurt(Village().Player, new Blow(5, "a fall")); break;
                case "eat" when scene is not ("street" or "island"): Village().Take(Village().Ledger.Know(Village().Ledger.KnowHerd(Crossroads.Village.Village.Deer, 0).Members.First()), "venison", 1); break;
                case "peace" or "surrender": Village().Ledger.Hold(Village().Guard, Village().Player, Attitude.Hostile); break;
                case "deal": asked = new("deal", stage.Sight.Known.ToArray().First(one => one.InView && stage.Actions.WouldRefuse(new("deal", one.Thing.Name)) is null).Thing.Name); break;
                case "revive" when stage.Scene is Crossroads.Water.WaterScene water: water.Harm.Hurt(water.PlayerId, new Blow(10, "a test")); break;
            }
            // A flask that they have lit and kept goes off in their hand.
            if (stage.Scene is Crossroads.Barrels.BarrelsScene { Game: var barrels }) barrels.Harm.Heal(barrels.Player, 1000, "a rest");
            string before = All(stage);
            if (scene == "raid" && action.Name is ("rest" or "travel") && stage.Actions.WouldRefuse(asked) is Refusal near)
            {
                Assert.Equal((RefusalKind.AgainstTheRules, $"You can't {(action.Name == "rest" ? "rest" : "set out")} with an enemy so near."), (near.Kind, near.Why));
                continue;
            }
            Assert.True(stage.Ask(asked) is null, $"{asked}: {stage.Refused?.Why}");
            Assert.Equal((asked, action.Takes), (asked, stage.Play.ByHand ? "time by hand" : stage.Play.TakenBy));
            Assert.Equal((asked, action.Takes is not null), (asked, Settle() > 0));
            // The guard of the island says the same again to whoever has just used them, for that is to talk to them.
            // With the people of the letter it is only a good day. Where there is nothing to use, that is only an answer, and so is what they carry, or what a body in the village has. Lightning to try is only seen and heard, and what comes of a shot in the village is seen once time passes.
            if (action.Name is not ("lightning" or "shot" or "pack" or "arrange" or "loading" or "log" or Stage.MapAction or Notebook.OpenAction) && !((inVillage || scene == "island") && action.Name == "search") && !(scene == "island" && action.Name == "talk") && !(scene == "letter" && action.Name is ("use" or "talk")) && (action.Name != "deal" || stage.Hands is not null) && (!AtNight.Contains(action.Name) || action.Name is "rain" or "marks")) Assert.NotEqual((asked, before), (asked, All(stage)));
            // The look at a blow holds the world until it is asked for again.
            if (action.Name == "what-counted") Assert.Null(stage.Ask(asked));
            // Clear the closed-ground mound before later movement actions run.
            if (action.Name == "close-ground") Assert.Null(stage.Ask(new("close-ground", "clear")));
            // Travelling holds the world until stepping back down onto the road.
            if (action.Name is "travel" or "route" && scene == "wagon")
            {
                Assert.Null(stage.Ask(new("travel", "step-down")));
                while (stage.Scene.Loads) stage.Meanwhile();
            }
            if (action.Name is "field-go" or "field" && scene == "field" && stage.Scene is Crossroads.Field.FieldScene fieldAfter && fieldAfter.Game.Travel.IsActive)
            {
                Assert.Null(stage.Ask(new("field-step-down")));
                while (stage.Scene.Loads) stage.Meanwhile();
            }
        }

        // What there is to say about the robber, before a rest or a journey has taken the day. No first, for after a yes there is none.
        int OnlyByDay(string name) => scene != "robber" ? 0 : name switch { "no" => 4, "yes" => 3, "report" => 2, "escort" => 1, _ => 0 };

        // The guard of the island's village, who works outdoors.
        void BeforeTheGuard()
        {
            Crossroads.Towns.TownLife life = ((IslandScene)stage.Scene).Life;
            Standing at = life.Roster.StandingOf(life.People[7]);
            stage.Player.Place(at.Feet + Facing.Forward(at.Yaw) * 1.2f, 0);
            stage.Player.LookAt(at.Feet + Vector3.UnitY * 1.5f);
            Assert.Null(stage.Ask(new("wait", Much: .5)));
            Settle();
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
        }

        // With a coat, a sword, a lantern and oil, and as much of that worn and lit as it takes. In the village nobody draws a sword.
        Asked? WithGear(string verb)
        {
            if (verb is not ("wear" or "take-off" or "strike" or "light" or "put-out" or "set-down" or "pour" or "darken")) return null;
            Crossroads.Trade.VillageTrade trade = ((IslandScene)stage.Scene).Life.Trade;
            Assert.True(trade.Contents.Change(trade.Player, (edit, pack) => edit.Empty(pack)));
            foreach (ItemDefinitionId one in (ItemDefinitionId[])[Crossroads.Trade.TradeGoods.Coat.Id, Crossroads.Trade.TradeGoods.Sword.Id, Crossroads.Containers.Goods.Lantern.Id])
                Assert.NotNull(trade.Contents.Do(new Deal(new Goes(trade.Player, ((IWearRules)trade.Gear).Make(one))), out _));
            Assert.NotNull(trade.Contents.Do(new Deal(new Goes(Party.Nobody, trade.Player, Crossroads.Trade.TradeGoods.Oil.Id, 1)), out _));
            if (verb == "strike")
            {
                IslandScene island = (IslandScene)stage.Scene;
                Vector3 outside = island.Life.Laid!.Middle + Vector3.UnitX * (island.Life.Laid.Radius + 2);
                stage.Player.Place(outside with { Y = (float)island.Land!.Stands(outside.X, outside.Z).Height }, 0);
                Assert.Null(stage.Ask(new("wait", Much: .5)));
                Settle();
            }
            (string? first, string of) = verb switch { "wear" => (null, "coat"), "take-off" => ("wear", "coat"), "strike" => ("wear", "sword"), "light" => (null, "lantern"), "pour" => (null, "oil"), _ => ("light", "lantern") };
            if (first is not null) { Assert.Null(stage.Ask(new(first, of))); Settle(); }
            if (verb == "pour")
            {
                Lot lantern = Contents.PackOf(PlayerOf(trade))!.Lots.First(lot => lot.Item == Crossroads.Containers.Goods.Lantern.Id);
                trade.Gear.Lights.Set(Contents.PackOf(PlayerOf(trade))!.Container, lantern.Unique!.Value, lantern.Item, new(false, 1));
            }
            return verb is "strike" or "darken" ? new Asked(verb) : new Asked(verb, of);

            Actor PlayerOf(Crossroads.Trade.VillageTrade its) => ((IslandScene)stage.Scene).Life.Roster.TryGet(its.Player, out Actor? player) ? player : throw new InvalidOperationException("The player isn't here.");
        }

        // Before the counter of the village's shop, with bread in the first place of the pack and someone there who sells.
        void InTheShop(string verb)
        {
            if (verb is not (PackPlaces.Name or "eat" or "move" or "split" or "sort" or "search" or "prices" or "buy" or "sell" or "offer" or "take")) return;
            Crossroads.Trade.VillageTrade trade = ((IslandScene)stage.Scene).Life.Trade;
            Assert.True(trade.Contents.Change(trade.Player, (edit, pack) => { edit.Empty(pack); trade.Goods.Put(edit, pack, StreetGoods.Bread, 3); trade.Goods.Put(edit, pack, Crossroads.Trade.TradeGoods.Copper, 9); }));
            if (verb == "sort") Assert.Null(stage.Ask(new("move", "bread", 7)));
            if (verb is not ("search" or "prices" or "buy" or "sell" or "offer" or "take")) return;
            Crossroads.Trade.Shop shop = trade.Shops.First(one => one.House.Kind == "shop");
            for (int i = 0; i < 40 && trade.KeeperOf(shop) is null; i++) { Assert.Null(stage.Ask(new("wait", Much: 5))); Settle(); }
            Assert.NotNull(trade.KeeperOf(shop));
            stage.Player.Place(shop.Stands.Centre - Vector3.UnitY * (shop.Stands.Size.Y / 2) + Facing.Forward(shop.House.Yaw) * (shop.Stands.Size.Z / 2 + .5f), 0);
            stage.Player.LookAt(shop.Stands.Centre);
            Assert.Null(stage.Ask(new("wait", Much: .5)));
            Settle();
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
            if (verb is "search" or "prices") return;
            Assert.Null(stage.Ask(new("search", "counter")));
            Settle();
        }

        string InThePack() => scene is "street" or "island" ? "bread" : scene == "gate" ? "coat" : (scene is "wagon" or "flour" || OnTheCauseway(scene)) ? "beans" : "bandage";

        // Beside each thing of the gate scene by which it can be done.
        string? AtTheGate(string verb)
        {
            GateGame game = ((GateScene)stage.Scene).Game;
            switch (verb)
            {
                case "use" or "talk":
                    return GateGame.Guard1Name;
                case "search" or "take" or "put":
                    stage.Player.Place(new(-9.2f, .05f, 8.0f), 0);
                    stage.Player.LookAt(GateMap.ChestBox.Centre);
                    stage.Sight.Look(stage.Player.Gaze, stage.Played);
                    if (verb == "put")
                    {
                        Assert.True(game.Contents.Change(game.Player, (edit, pack) => { edit.Empty(pack); game.Goods.Put(edit, pack, GateGoods.WatchCoat, 1); }));
                        Assert.Null(stage.Ask(new("search", GateGame.ChestName)));
                        Settle();
                    }
                    else if (verb == "take")
                    {
                        Assert.Null(stage.Ask(new("search", GateGame.ChestName)));
                        Settle();
                    }
                    return GateGame.ChestName;
                case "wear" or "take-off" or "move" or "sort" or PackPlaces.Name:
                    Assert.True(game.Contents.Change(game.Player, (edit, pack) =>
                    {
                        edit.Empty(pack);
                        game.Goods.Put(edit, pack, GateGoods.WatchCoat, 1);
                        if (verb == "sort") game.Goods.Put(edit, pack, GateGoods.WatchCap, 1);
                    }));
                    if (verb == "take-off") { Assert.Null(stage.Ask(new("wear", "coat"))); Settle(); }
                    if (verb == "sort") { Assert.Null(stage.Ask(new("move", "coat", 4))); Settle(); }
                    return null;
                default:
                    return null;
            }
        }

        // Where each thing of the street can be done, with its people standing still and out of the way.
        string? InTheStreet(string verb)
        {
            Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
            foreach (ActorId who in street.Roster.Here) if (street.Roster.TryGet(who, out Actor? actor) && actor.Has<IMind>()) actor.Remove<IMind>();
            street.Roster.Walk(street.Of("neighbour"), new(9, 0, 8), 0);
            string? by = verb switch { "knock" or "pick" or "break" or "lock" or "unlock" or "bar" or "unbar" => "house-door", "use" or "pull" => "lever", "open" or "shut" or "kick" => "barrel", "draw" or "ask-ring" or "ask-key" => "well", "read" => "board", "lie" or "sleep" => "bed", "take" => "bag", "lift" => Crossroads.Street.Street.CrateUpperId, "put" or "search" => "barrel", "talk" => "keeper", "ask" or "give" => "neighbour", "feed" => "fox", _ => null };
            // They come to each from where they began.
            if (by is not null) stage.Player.Place(StreetMap.PlayerStart with { Y = .05f }, 0);
            switch (verb)
            {
                case "place" or "release" or "throw":
                    stage.Player.Place(new(-1.8f, .05f, 7.6f), 0);
                    stage.Player.LookAt(StreetMap.CrateUpper.Centre);
                    stage.Look();
                    Assert.Null(stage.Ask(new("wait", Much: .2)));
                    Settle();
                    Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateUpperId)));
                    Settle();
                    stage.Player.LookAt(verb == "place" ? new(0.2f, 0, 6.4f) : new(-1.8f, 1.4f, 4.0f));
                    stage.Look();
                    break;
                case "open": Lid(false); break;
                case "shut" or "search": Lid(true); break;
                // The keeper is behind the counter, and the neighbour comes by.
                case "buy" or "sell":
                    street.Roster.Walk(street.Of("keeper"), StreetMap.Counter, 0);
                    Has(verb == "buy" ? Crossroads.Containers.Goods.Coin : StreetGoods.Ring);
                    stage.Player.Place(StreetMap.AtCounter with { Y = .05f }, 0);
                    stage.Player.LookAt(StreetMap.Counter + Vector3.UnitY);
                    Assert.Null(stage.Ask(new("wait", Much: .5)));
                    Settle();
                    stage.Sight.Look(stage.Player.Gaze, stage.Played);
                    break;
                case "ask" or "give":
                    street.Roster.Walk(street.Of("neighbour"), new(1.5f, 0, 6), 0);
                    if (verb == "ask") break;
                    // They have just been in the house.
                    street.Roster.Walk(street.Player, StreetMap.Ring.Centre with { X = 7.6f, Y = 0 }, 0);
                    Assert.Null(street.Uses.Begin(street.Player, "ring"));
                    break;
                // Hungry, and near enough to be fed.
                case "feed": Bread(); street.Roster.Walk(street.Of("fox"), new(3, 0, 6), 0); stage.Player.Place(new(3, .05f, 8), 0); break;
                // From their own pack, or into the barrel. Nothing else lies in the first place.
                case "move" or "split" or "sort":
                    Assert.True(street.Contents.Change(street.Player, (edit, pack) => { edit.Empty(pack); street.Goods.Put(edit, pack, StreetGoods.Bread, 2); }));
                    // Out of its place, and not on the hotbar, so that there is something to sort.
                    if (verb == "sort") Assert.Null(stage.Ask(new("move", "bread", 7)));
                    break;
                case "drop" or "eat" or "put" or PackPlaces.Name:
                    if (verb == PackPlaces.Name) Assert.True(street.Contents.Change(street.Player, (edit, pack) => edit.Empty(pack)));
                    Bread();
                    if (verb == "put") Lid(true);
                    break;
                case "knock" or "pick" or "break" or "unlock": AtTheHouse(4.6f, locked: true); break;
                case "lock": AtTheHouse(4.6f, locked: false); break;
                // The bar is on the inside.
                case "bar" or "unbar": AtTheHouse(6.6f, locked: false, barred: verb == "unbar"); break;
            }
            return by;

            void Bread() => Has(StreetGoods.Bread);
            void Has(Rusty.Engine.Mechanics.ItemDefinition item) => Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, item, 1)));

            void Lid(bool open)
            {
                if (street.Things.TryGet("barrel", out Actor? barrel)) barrel.Get<Openable>().Restore(open ? "open" : "shut");
            }

            void AtTheHouse(float x, bool locked, bool barred = false)
            {
                street.Things.TryGet("house-door", out Actor? door);
                door!.Get<KeyLock>().Turn(locked);
                door.Get<Bar>().Restore(barred ? "up" : "");
                // Nobody breaks down a door that opens for them.
                Assert.True(street.Contents.Change(street.Player, (edit, pack) =>
                {
                    edit.Empty(pack);
                    if (verb is "lock" or "unlock") street.Goods.Put(edit, pack, StreetGoods.HouseKey, 1);
                }));
                stage.Player.Place(new(x, .05f, -1.35f), x < 5.6f ? 90 : -90);
            }
        }

        // Beside each thing of the road by which it can be done.
        string? OnTheRoad(string verb)
        {
            // By then the wagon would have arrived, and nobody shoves it any more.
            // On the causeway the gunner may have knocked them down.
            if (verb == "shove" || OnTheCauseway(scene))
            {
                Assert.Null(stage.Ask(new("restart")));
                Settle();
            }
            WagonGame game = ((WagonScene)stage.Scene).Game;
            game.SetGate(shut: verb == "open");
            // They may have put theirs down before.
            if (verb is "put" or "drop")
            {
                ulong more = 0;
                Assert.True(game.Contents.Change(game.Player, (edit, pack) => more = edit.Add(pack, WagonGoods.Beans.Id, 1, WhenFull.RefuseAll).Added));
                Assert.Equal(1ul, more);
            }
            // As in the street, and out of its place, so that there is something to sort.
            if (verb is "move" or "split" or "sort")
            {
                Assert.True(game.Contents.Change(game.Player, (edit, pack) => { edit.Empty(pack); edit.Add(pack, WagonGoods.Beans.Id, 2, WhenFull.RefuseAll); }));
                if (verb == "sort") Assert.Null(stage.Ask(new("move", "beans", 3)));
            }
            (string? by, Vector3 near) = verb switch
            {
                "use" => ("log-1", WagonMap.PlayerStart),
                "take" => ("log-2", WagonMap.PlayerStart),
                "search" or "put" or "deal" => ("store", new(57, 0, -26)),
                "shut" or "open" => ("lever", new(28, 0, -26)),
                "shove" => ("wagon", WagonMap.PlayerStart),
                "disable" => (CausewayMap.Gun, CausewayMap.Hill),
                "ask" => ("factor", CausewayMap.Depot.Feet with { Z = 4 }),
                "cut" => (NoteMap.Bell, new(58.9f, 0, -23.25f)),
                "read" => scene == "wagon" ? (WagonSightings.Dispatch, WagonSightings.DispatchNear) : (CausewayMap.Board, CausewayMap.Depot.Feet with { Z = 4 }),
                _ => ((string?)null, default),
            };
            if (by is not null) stage.Player.Place(near with { Y = near.Y + .05f }, 0);
            return by;
        }

        // Before the door at which it can be done, on whichever ground that is. It is found by itself, being the nearest.
        string? InTheParish(string verb)
        {
            if (verb is "open" or "shut" or "take" or "put-down") return InTheRuin(verb);
            DoorSide? door = verb switch { "use" or "deal" or "go-down" => ParishMap.CellarDoor, "go-up" => ParishMap.Ladder, "go-in" => ParishMap.RuinDoor, "go-out" or "bolt" or "unbolt" => ParishMap.WayOut, _ => null };
            if (door is null) return null;
            Assert.Null(stage.Ask(Asked.Read($"visit {(door == ParishMap.CellarDoor || door == ParishMap.RuinDoor ? ParishMap.Cottage : door.At.Place)}")!.Value));
            Settle();
            ParishScene parish = (ParishScene)stage.Scene;
            Vector3 foot = parish.Roster.InScene(door.At.Place, door.At.Feet);
            stage.Player.Place(foot + Facing.Forward(door.At.Yaw), 0, onFloor: true);
            stage.Player.LookAt(foot + new Vector3(0, 1, 0));
            Assert.Null(stage.Ask(new("wait", Much: .5)));
            Settle();
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
            Assert.True(stage.Sight.Knows(door.Name, out _), $"They never saw the {door.Name}.");
            return null;
        }

        // By the closet, or in it with a hammer to take or to put down.
        string? InTheRuin(string verb)
        {
            Assert.Null(stage.Ask(new("visit", ParishMap.Ruin)));
            Settle();
            ParishScene parish = (ParishScene)stage.Scene;
            Assert.True(parish.Things.TryGet(ParishMap.ClosetDoor, out Actor? door));
            door.Get<Openable>().Restore(verb == "open" ? "shut" : "open");
            bool closet = verb is "open" or "shut";
            Vector3 there = parish.Roster.InScene(ParishMap.Ruin, closet ? ParishMap.ClosetAt.Feet with { Y = 0 } : ParishMap.HammerAt.Feet);
            stage.Player.Place(there + (closet ? new Vector3(-1, 0, 0) : new(-.4f, 0, .2f)), 90, onFloor: true);
            Assert.Null(stage.Ask(new("wait", Much: .5)));
            Settle();
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
            if (verb != "put-down") return null;
            Assert.Null(stage.Ask(new("take")));
            Settle();
            return null;
        }

        Crossroads.Village.Village Village() => ((VillageScene)stage.Scene).Village;

        // A deer that they have shot, by the name they have for it.
        string Hunted()
        {
            ActorId deer = Village().Called("deer-4")!.Value;
            Village().Harm.Hurt(deer, Blow.Everything("bow", Village().Player));
            stage.Player.Place(Village().Roster.StandingOf(deer).Feet + new Vector3(0, .05f, 3), 0);
            stage.Sight.Look(stage.Player.Gaze, 0);
            return stage.Sight.Known.Single(one => one.Thing.Id == "deer-4").Thing.Name;
        }

        int Settle()
        {
            int steps = 0;
            // While the world is held for something that loads, no step is made.
            while (stage.Step(default, Step) ? ++steps < 5000 : stage.Scene.Loads) { }
            Assert.True(steps < 5000, "The world never waits again.");
            return steps;
        }

        // A step's length from it, on the side from which the player came.
        void StandBy(string name)
        {
            stage.Sight.Look(stage.Player.Gaze, 0);
            Assert.True(stage.Sight.Knows(name, out Sighting there), $"They never saw the {name}.");
            Beside(.05f);
            Assert.Null(stage.Ask(new("wait", Much: .5)));
            Settle();
            // Whoever is in a fight has gone on meanwhile.
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
            if (!stage.Sight.Knows(name, out there) || Vector3.Distance(stage.Player.Feet, there.Thing.Feet) < 1.3f) return;
            Beside(0);
            Assert.Null(stage.Ask(new("wait", "step")));
            Settle();
            stage.Sight.Look(stage.Player.Gaze, stage.Played);

            void Beside(float high)
            {
                Vector3 way = stage.Player.Feet - there.Thing.Feet with { Y = 0 };
                stage.Player.Place(there.Thing.Feet with { Y = high } + Vector3.Normalize(way) * (there.Thing.Body.Radius + .8f), 0, onFloor: high == 0);
            }
        }
    });

    /// <summary>
    /// Two wolves as far off as each other, one straight ahead and one at the side of it. A blow meets the one that was named, or
    /// with the key the one the view points at, and both ways end the same.
    /// </summary>
    [Theory]
    [InlineData("wolf-1")]
    [InlineData("wolf-2")]
    public void Of_two_wolves_the_one_that_is_meant_is_hit(string meant)
    {
        (string Ends, float Yaw, float Pitch) named = Strike(null);
        Assert.Equal(named, Strike(named));

        // By name, or with the key once the view points as it did then.
        (string Ends, float Yaw, float Pitch) Strike((string Ends, float Yaw, float Pitch)? view)
        {
            (string, float, float) end = default;
            Play("village", stage =>
            {
                Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
                Vector3 feet = VillagePlay.FarMoor + Vector3.UnitY * .02f;
                stage.Player.Place(feet, 0);
                for (int i = 0; i < 30; i++) stage.Step(default, Step);
                (string Id, Vector3 Way)[] wolves = [("wolf-1", new(-.35f, 0, -.94f)), ("wolf-2", new(.35f, 0, -.94f))];
                foreach ((string id, Vector3 way) in wolves) village.Roster.Walk(village.Of(id), feet with { Y = 0 } + Vector3.Normalize(way) * 1.4f, MathF.PI);
                village.Roster.Step(village.Hours.Now);
                stage.Sight.Look(stage.Player.Gaze, 0);
                string name = stage.Sight.Known.Single(one => one.Thing.Id == meant).Thing.Name;
                if (view is { } seen) stage.Player.LookBy(seen.Yaw - stage.Player.YawDegrees, seen.Pitch - stage.Player.PitchDegrees);
                Assert.Null(stage.Ask(view is null ? new("strike", name) : Assert.Single(stage.Keys, key => key.Action == Keys.Strike).Asks()!.Value));
                for (int i = 0; i < 40 && village.HealthOf(village.Of("wolf-1")) + village.HealthOf(village.Of("wolf-2")) == 2; i++) stage.Step(default, Step);
                Assert.True(village.HealthOf(village.Of(meant)) < 1, $"{meant} is not hurt.");
                Assert.Equal(1, village.HealthOf(village.Of(meant == "wolf-1" ? "wolf-2" : "wolf-1")));
                end = (string.Join('\n', village.Now()), stage.Player.YawDegrees, stage.Player.PitchDegrees);
            });
            return end;
        }
    }

    /// <summary>An animal that lives, one that wolves have beaten, and what is left when the player strikes it again.</summary>
    [Fact]
    public void Why_an_animal_cannot_be_dealt_with_is_said() => Play("village", stage =>
    {
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        stage.Player.Place(VillageMap.Herd + new Vector3(0, .02f, 5), 0);
        for (int i = 0; i < 30; i++) stage.Step(default, Step);
        ActorId deer = village.Called("deer-4")!.Value;
        Beside();
        Assert.Equal("It is an animal, and it lives. Once it is dead, you can search it.", stage.Ask(new("deal", Name()))?.Why);
        village.Harm.Hurt(deer, Blow.Everything("teeth", village.Of("wolf-1")));
        Assert.Equal(Fate.Down, village.Ledger.FateOf(deer));
        Beside();
        Assert.Equal("It lies beaten, but it isn't dead, and an animal can't be helped up. Once you have killed it, you can search it.", stage.Ask(new("deal", Name()))?.Why);
        Assert.Contains($"strike {Name()}", stage.Refused!.Meant);
        for (int blow = 0; blow < 20 && village.Ledger.FateOf(deer) == Fate.Down; blow++)
        {
            Assert.Null(stage.Ask(new("strike", Name())));
            for (int i = 0; i < 60; i++) stage.Step(default, Step);
        }
        Assert.Equal(Fate.Dead, village.Ledger.FateOf(deer));
        Beside();
        Assert.Equal($"{Name()} is dead already.", stage.Ask(new("strike", Name()))?.Why);
        Assert.Null(stage.Ask(new("search", Name())));
        Assert.Null(stage.Ask(new("take", "all")));
        Assert.Contains("venison", $"{village.PackOf(village.Player)}");

        string Name() => stage.Sight.Known.Single(one => one.Thing.Id == "deer-4").Thing.Name;

        void Beside()
        {
            stage.Player.Place(village.Roster.StandingOf(deer).Feet + new Vector3(0, .02f, 1.2f), 0);
            stage.Step(default, Step);
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
        }
    });

    /// <summary>The keeper stands an arm's length away behind the solid back of her stall, and then the player goes round to her.</summary>
    [Fact]
    public void Nobody_is_dealt_with_through_a_wall_by_key_or_word() => Play("village", stage =>
    {
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        stage.Play.Waits = true;
        Key e = Assert.Single(stage.Keys, key => key.Action == Keys.Use);
        StandAt(new(6, 0, 11.2f));
        Assert.InRange(Vector3.Distance(stage.Player.Feet, village.Roster.StandingOf(village.Keeper).Feet), 1, 2.1f);
        foreach (Asked asked in (Asked[])[e.Asks()!.Value, new("use"), new("use", "keeper"), new("invite", "keeper"), new("deal", "keeper")])
        {
            string stood = All(stage);
            Assert.NotNull(stage.Ask(asked));
            Assert.Equal(stood, All(stage));
        }
        StandAt(new(6, 0, 14.5f));
        Assert.Null(stage.Ask(e.Asks()!.Value));
        Assert.Equal(village.Player, village.Ledger.WhereaboutsOf(village.Keeper)?.With);

        void StandAt(Vector3 feet)
        {
            stage.Player.Place(feet, 0);
            stage.Ask(new("wait", Much: .2));
            while (stage.Step(default, Step)) { }
        }
    });

    /// <summary>Lying beaten in a world that waits, they press every key for something they could do if they stood.</summary>
    [Fact]
    public void Whoever_is_down_can_do_nothing_by_key_either_and_no_time_passes() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        window.Update(90);
        village.Harm.Hurt(village.Player, RustyWorlds.Actors.Blow.Everything("a fall"));
        window.Update(120);
        string stood = All(stage);
        foreach (KeyboardControl key in (KeyboardControl[])[KeyboardControl.Space, KeyboardControl.KeyJ, KeyboardControl.KeyK, KeyboardControl.KeyE, KeyboardControl.KeyW, KeyboardControl.KeyA])
        {
            window.Tap(key);
            window.Update(30);
            Assert.True(stood == All(stage), $"{key} does something to somebody who is down:\n{stood}\n{All(stage)}");
            if (key is KeyboardControl.Space) Assert.Equal(RefusalKind.AgainstTheRules, stage.Refused?.Kind);
        }
    });

    /// <summary>In a scene without a clock of its own the time is how long it has been played.</summary>
    [Theory]
    [InlineData("containers", 2)]
    [InlineData("walking-pushed", 3)]
    public void What_happens_is_written_down_with_the_time_at_which_it_did(string scene, int many) => Play(scene, stage =>
    {
        List<double> when = [];
        // Out of the den, the pack comes and strikes.
        if (scene != "containers") Assert.Null(stage.Ask(new("door")));
        for (int i = 0; i < 3000 && when.Count < many; i++)
        {
            if (scene == "containers" && i is 100 or 400)
            {
                stage.Player.Place(new(-2, 0, .5f), 0);
                stage.Step(default, Step);
            }
            long before = stage.Scene.Happened;
            if (scene == "containers" && i is 101 or 401) Assert.Null(stage.Ask(new(i == 101 ? "take" : "stow")));
            else stage.Step(default, Step);
            if (stage.Scene.Happened > before) when.Add(stage.Played);
        }
        List<Happening> told = [];
        stage.Scene.HappenedSince(0, told);
        Assert.Equal(when.Count, many);
        Assert.Equal(when, told.Select(one => one.At).Distinct().Take(many));
    });

    [Theory]
    [InlineData("containers", "stow", 2)]
    [InlineData("containers", "take", 5)]
    public void What_would_move_nothing_is_refused_and_does_not_turn_the_player(string scene, string deed, int atMost) => Play(scene, stage =>
    {
        stage.Player.Place(new(-2, 0, .5f), 90);
        for (int i = 0; i < 30; i++) stage.Step(default, Step);
        int went = 0;
        string stood;
        long happened;
        do (stood, happened) = (All(stage), stage.Scene.Happened);
        while (stage.Ask(new(deed, "chest")) is null && stage.Scene.Happened == happened + 1 && ++went < atMost);
        Assert.InRange(went, 1, atMost - 1);
        Assert.Equal((RefusalKind.AgainstTheRules, happened, stood), (stage.Refused?.Kind, stage.Scene.Happened, All(stage)));
        Assert.NotNull(stage.Actions.WouldRefuse(new(deed)));
    });

    [Theory]
    [InlineData("village", "use", RefusalKind.TooFar)]
    [InlineData("village", "use keeper", RefusalKind.TooFar)]
    [InlineData("village", "invite keeper", RefusalKind.TooFar)]
    [InlineData("village", "part keeper", RefusalKind.TooFar)]
    [InlineData("village", "deal", RefusalKind.NoSuchCommand)]
    [InlineData("village", "room", RefusalKind.NoSuchCommand)]
    [InlineData("village", "travel", RefusalKind.TooFar)]
    [InlineData("village", "strike gateway", RefusalKind.AgainstTheRules)]
    [InlineData("village", "strike wolf", RefusalKind.NothingByThatName)]
    [InlineData("containers", "take", RefusalKind.TooFar)]
    [InlineData("containers", "take corpse", RefusalKind.TooFar)]
    [InlineData("containers", "strike", RefusalKind.NoSuchCommand)]
    [InlineData("room", "wait", RefusalKind.NoSuchCommand)]
    [InlineData("room", "hold forward 31", RefusalKind.NoSuchCommand)]
    [InlineData("room", "start moon", RefusalKind.NothingByThatName)]
    [InlineData("room", "start walking-pushed 3", RefusalKind.NoSuchCommand)]
    public void A_refusal_costs_no_time_and_changes_nothing(string scene, string line, RefusalKind kind) => Play(scene, stage =>
    {
        stage.Play.Waits = true;
        while (stage.Step(default, Step)) { }
        string stood = All(stage);
        Assert.Equal(kind, stage.Ask(Asked.Read(line)!.Value)?.Kind);
        Assert.Equal(kind, stage.Refused!.Kind);
        Assert.False(stage.Step(default, Step));
        Assert.Equal(stood, All(stage));
    });

    private static ProductInputEvent Stick(ControllerAxis axis, float by) => new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = axis, X = by };

    internal static PlayerActionEntry One(Stage stage, string action) => Assert.Single(stage.Controls.All.ToArray(), one => one.Name == action);

    private static ProductInputEvent Edge(ActionControl control, InputEdge edge) => Window.Edge(control, edge);

    /// <summary>The same as the button on the developer menu does.</summary>
    [Fact]
    public void A_shot_in_the_village_can_be_typed_and_its_people_do_something_about_it() => Play("island", goes: stage => Assert.True(((IslandScene)stage.Scene).GoToVillage()), play: stage =>
    {
        stage.Play.Waits = true;
        Crossroads.Towns.TownAnswers answers = ((IslandScene)stage.Scene).Life.Answers;
        Assert.Null(stage.Ask(new("shot")));
        Assert.StartsWith("There is a shot in the old village", stage.Scene.CameOf("shot"));
        Assert.Empty(answers.Tells());
        Assert.Null(stage.Ask(new("wait", Much: 40)));
        for (int i = 0; i < 5000 && stage.Step(default, Step); i++) { }
        // Everybody but the one who was hit, whom nobody helped or somebody did, and also whoever has come from the farms.
        int people = ((IslandScene)stage.Scene).Life.People.Count;
        Assert.Equal(answers.Shots[^1].Hit is null ? people : people - 1, answers.Tells().Count());
    });

    /// <summary>
    /// Everything a key could change: the scene and the player in it, which scene it is, how its time goes, and the view.
    /// </summary>
    internal static string All(Stage stage) => $"{stage.Name}: {stage.TimeInWords} {stage.Play.Waits} {stage.Paused} {stage.Played:R} {stage.Player.YawDegrees:R} {stage.Player.PitchDegrees:R} {stage.Hands?.Key.Showing} {Window.All(stage)}";

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play) => Loaded.InTheWindow(scene, play);
    private static void Play(string scene, Action<Stage> play, Action<Stage>? goes = null) => Loaded.Play(scene, play, goes);
}
