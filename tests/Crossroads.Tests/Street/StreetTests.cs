using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using Hands = Crossroads.Scenes.Hands;

namespace Crossroads.Tests.Street;

/// <summary>What docs/things.md wants to see in Crossroads of things and their uses, in the street.</summary>
public sealed partial class StreetTests
{
    private const float Step = 1f / 60;

    /// <summary>Where one stands to use each thing.</summary>
    private static readonly Dictionary<string, Vector3> Beside = new()
    {
        ["lever"] = new(1.6f, 0, -4.7f), ["gate"] = new(0, 0, -5.1f), ["board"] = StreetMap.AtBoard, ["chest"] = StreetMap.AtChest, ["barrel"] = StreetMap.AtBarrel,
        ["well"] = StreetMap.AtWell, ["bed"] = StreetMap.AtBed, ["bag"] = new(-1.6f, 0, 4.4f), ["hatch"] = new(-9.6f, 0, 7.4f),
        ["house-door"] = StreetMap.Rooms[1].Out, ["shop-door"] = StreetMap.Rooms[0].Out, ["inn-door"] = StreetMap.Rooms[2].Out, ["postern"] = new(3.5f, 0, -5.1f), ["shutter"] = StreetMap.AtCounter,
    };

    /// <summary>And where one sees it and is more than an arm's length off.</summary>
    private static readonly Dictionary<string, Vector3> Far = new()
    {
        ["lever"] = new(1.6f, 0, -3.2f), ["gate"] = new(0, 0, -3.6f), ["board"] = new(-2.1f, 0, -3.5f), ["chest"] = new(9.9f, 0, -1.2f), ["barrel"] = new(-2.3f, 0, 2.1f),
        ["well"] = new(2.2f, 0, 4.4f), ["bed"] = new(-6.3f, 0, 5.2f), ["bag"] = new(-1.6f, 0, 5.9f), ["hatch"] = new(-8.2f, 0, 7.4f),
        ["house-door"] = new(3.2f, 0, -1.35f), ["shop-door"] = new(-3.3f, 0, .7f), ["inn-door"] = new(-3.3f, 0, 6.65f), ["postern"] = new(3.5f, 0, -3.6f), ["shutter"] = new(-3.4f, 0, -1.7f),
    };

    private static readonly string[] Doors = ["house-door", "shop-door", "inn-door", "postern", "shutter"];

    /// <summary>The same thing by the key, by a controller's button, by a typed word and by one of the townspeople.</summary>
    [Theory]
    [InlineData("lever", "pull")]
    [InlineData("barrel", "open")]
    [InlineData("well", "draw")]
    [InlineData("bed", "lie")]
    [InlineData("bag", "take")]
    [InlineData("board", "read")]
    public void One_key_does_everything_and_words_and_townspeople_do_the_same(string thing, string verb) => InTheWindow((product, window) =>
    {
        Dictionary<string, string> came = [];
        foreach (string by in (string[])["key", "controller", "word", "use", "keeper"])
        {
            Stage stage = product.Stage;
            Crossroads.Street.Street street = Fresh(stage);
            ActorId who = by == "keeper" ? street.Of("keeper") : street.Player;
            if (by == "keeper") street.Roster.Walk(who, Beside[thing], 0);
            else Stand(stage, thing);
            window.Update(20);
            if (by != "keeper") stage.Player.LookAt(Middle(street, thing));
            window.Update(1);
            string stood = State(street, who);
            switch (by)
            {
                case "key": window.Tap(KeyboardControl.KeyE); break;
                case "controller": window.Send(Pad(ControllerButton.Button2, InputEdge.Pressed)); window.Send(Pad(ControllerButton.Button2, InputEdge.Released)); break;
                case "word": Assert.Null(stage.Ask(new(verb, thing))); break;
                case "use": Assert.Null(stage.Ask(new("use", thing))); break;
                default: Assert.Null(street.Uses.Begin(who, thing)); break;
            }
            window.Update(2);
            Assert.True(stage.Refused is null, $"{by}: {stage.Refused?.Why}");
            window.Update(200);
            came[by] = State(street, who);
            Assert.NotEqual((by, stood), (by, came[by]));
            Assert.Empty(street.Warned);
        }
        Assert.True(came.Values.Distinct().Count() == 1, string.Join('\n', came));

        // How everything stands, and what is told of whoever did it, by "they" since that is all that differs.
        // The player looks into what they open, and so only they have settled what is in it.
        static string State(Crossroads.Street.Street street, ActorId who)
        {
            List<Happening> all = [];
            street.HappenedSince(0, all);
            // The ring and the key are followed as soon as somebody has looked at them, and nothing else is different about them then.
            string things = string.Join(' ', street.Things.Read().Changed.Where(one => one.Id is not ("ring" or "key") || one.Gone).Select(one => $"{one.Id} {one.Found} {one.Gone} {string.Join(',', one.Parts.Where(part => part.Key is not ("writing" or "holds")))}"));
            return $"{street.Gate.Shut} {street.HasBread(who)} {things} {string.Join(' ', all.Where(one => one.With is "draw" or "lie").Select(one => $"{one.What} {one.Who}"))}";
        }
    });

    /// <summary>Everything in every state: what is shown under the mark is what the key then does, or why it doesn't.</summary>
    [Theory]
    [InlineData("as it was")]
    [InlineData("gate up")]
    [InlineData("someone under the gate")]
    [InlineData("everything open")]
    [InlineData("everything done")]
    [InlineData("locked")]
    [InlineData("barred")]
    [InlineData("broken in")]
    [InlineData("something heavy in every door")]
    [InlineData("from too far")]
    [InlineData("paused")]
    [InlineData("hands full")]
    public void The_words_say_what_the_key_does(string state) => Play(stage =>
    {
        int refused = 0, done = 0;
        foreach (string thing in Beside.Keys)
        {
            Crossroads.Street.Street street = Fresh(stage);
            ActorId keeper = street.Of("keeper");
            street.Things.Find("hatch");
            switch (state)
            {
                case "gate up":
                    street.Raise(true);
                    Wait(stage, 1.1f);
                    break;
                case "someone under the gate":
                    Assert.Null(Do(street, "lever", "pull"));
                    street.Roster.Walk(keeper, new(0, 0, StreetMap.WallZ), 0);
                    Wait(stage, 1.1f);
                    break;
                case "locked":
                    foreach (string door in (string[])["house-door", "shop-door"]) Part<KeyLock>(street, door).Turn(locked: true);
                    street.Opening("shutter").Close();
                    Wait(stage, 1.6f);
                    break;
                case "barred": Part<Bar>(street, "house-door").Restore("up"); break;
                case "broken in":
                    foreach (string door in (string[])["house-door", "shop-door"]) Assert.True(Part<Breaks>(street, door).Hit(1));
                    Wait(stage, 1);
                    break;
                case "something heavy in every door":
                    foreach (string door in Doors)
                    {
                        street.Opening(door).Open();
                        Assert.True(street.Things.TryGet(door, out Usable its));
                        Assert.True(street.Things.Add($"stone at the {door}", new Spot(StreetMap.Street, its.Placed.At), Cube(.3f), stone => stone.Give(new Loose(TooHeavy: true))));
                    }
                    Wait(stage, 1.6f);
                    break;
                case "everything open":
                    foreach (string lid in (string[])["chest", "barrel", "hatch"]) Assert.Null(Do(street, lid, "open"));
                    foreach (string door in Doors) street.Opening(door).Open();
                    Wait(stage, 1.6f);
                    break;
                case "everything done":
                    foreach ((string one, string verb) in ((string, string)[])[("chest", "open"), ("chest", "shut"), ("board", "read"), ("board", "read"), ("bag", "take")]) Assert.Null(Do(street, one, verb));
                    break;
            }
            // Taken, it is nowhere to be pointed at.
            if (state == "everything done" && thing == "bag" || state == "hands full" && Doors.Contains(thing)) continue;
            Stand(stage, thing, state == "from too far" ? Far[thing] : default);
            stage.Paused = state == "paused";
            if (state == "hands full")
            {
                // They are at the well, and turn to the other things there at once, which are put beside it.
                Stand(stage, "well");
                Assert.Null(street.Uses.Begin(street.Player, "well"));
                if (thing is not ("well" or "gate")) street.Things.Move(thing, new Spot(StreetMap.Street, new(3, .6f, 3)));
                if (street.Things.TryGet(thing, out Usable _)) stage.Player.LookAt(Middle(street, thing));
            }
            Hands hands = stage.Hands!;
            hands.Pointing.Look(stage.Player.Gaze);
            string shown = hands.Shown;
            if (hands.Pointing.At is not Usable at || at.Id != thing)
            {
                // Nothing is said of what they can't point at, and the key doesn't do it.
                Assert.True(state == "hands full" || state == "someone under the gate" && thing == "gate", $"{thing}: {state}, {hands.Pointing.At?.Id}");
                continue;
            }
            string words = hands.Pointing.Offered.Count > 0 ? hands.Pointing.Offered[0].Words : "";
            string before = stage.Scene.Everything();
            Refusal? why = Tap(hands);
            if (state == "hands full")
            {
                // It says how far they are at the well, and turning to something else ends that.
                Assert.StartsWith("Draw water: ", shown);
                continue;
            }
            if (why is null && hands.Key.Showing == thing)
            {
                // Somebody would mind the first thing there is to do, so a tap only shows what there is.
                Assert.Equal((thing, true, before), (thing, hands.Pointing.Offered[0].Minded, stage.Scene.Everything()));
                hands.Key.Close();
                done++;
                continue;
            }
            if (why is null)
            {
                done++;
                Assert.StartsWith($"E: {words}", shown);
                Assert.NotEqual((thing, before), (thing, stage.Scene.Everything()));
                continue;
            }
            refused++;
            Assert.Equal((thing, before), (thing, stage.Scene.Everything()));
            Assert.True(shown == (words.Length == 0 ? "" : $"{words}: {why.Why}"), $"{thing} said '{shown}' and then '{why.Why}'.");
        }
        Assert.True(state is "hands full" || (state is "from too far" or "paused" ? (done, refused) == (0, Beside.Count) : done >= 6), $"{state}: {done} done, {refused} refused");
    });

    [Fact]
    public void A_gate_that_only_a_lever_moves_says_so_from_both_sides_and_nobody_lowers_it_on_anybody() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        foreach (Vector3 side in (Vector3[])[Beside["gate"], new(0, 0, -6.9f)])
        {
            Stand(stage, "gate", side);
            stage.Hands!.Pointing.Look(stage.Player.Gaze);
            Assert.Equal("Shut fast: Only the lever inside the wall moves it.", stage.Hands.Shown);
            Assert.Equal("Only the lever inside the wall moves it.", stage.Ask(new("open", "gate"))?.Why);
            street.Roster.Walk(street.Of("keeper"), side, 0);
            Assert.Equal("Only the lever inside the wall moves it.", street.Uses.Begin(street.Of("keeper"), "gate")?.Why);
            street.Roster.Walk(street.Of("keeper"), StreetMap.Counter, 0);
        }
        Assert.True(street.Gate.Shut);

        Assert.Null(Do(street, "lever", "pull"));
        Wait(stage, 1.1f);
        Assert.Equal(Opened.Open, street.Gate.State);
        street.Roster.Walk(street.Of("keeper"), new(.4f, 0, StreetMap.WallZ), 0);
        Assert.Null(Do(street, "lever", "pull"));
        Wait(stage, 2);
        Assert.Equal((Opened.Shutting, true), (street.Gate.State, street.Gate.Waits));
        street.Roster.Walk(street.Of("keeper"), StreetMap.Counter, 0);
        Wait(stage, 1.1f);
        Assert.True(street.Gate.Shut);
    });

    /// <summary>Nobody finds out from the key, the mark, a list, a typed word or somebody else that there is anything.</summary>
    [Fact]
    public void What_is_hidden_stays_hidden_until_it_is_found() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Stand(stage, "hatch");
        Hidden();
        // Not after going on from a save either.
        stage.Reload();
        street = Still(stage);
        Stand(stage, "hatch");
        Hidden();

        Stand(stage, "bed");
        Assert.Null(stage.Ask(new("search", "bed")));
        Found();
        stage.Reload();
        street = Still(stage);
        Found();
        Stand(stage, "bed");
        Assert.NotNull(stage.Ask(new("search", "bed")));

        void Hidden()
        {
            Assert.Null(stage.Hands!.At(stage.Player.Gaze));
            Assert.Equal("", stage.Hands.Shown);
            Assert.NotNull(Tap(stage.Hands));
            foreach (string verb in (string[])["use", "deal", "open", "go"])
            {
                Refusal? refused = stage.Ask(new(verb, "hatch")), unknown = stage.Ask(new(verb, "moonbeam"));
                Assert.NotNull(refused);
                Assert.Equal((unknown!.Kind, unknown.Why.Replace("moonbeam", "hatch", StringComparison.Ordinal)), (refused.Kind, refused.Why));
                Assert.DoesNotContain("hatch", string.Join(' ', refused.Meant));
            }
            Assert.DoesNotContain(stage.Sight.Known, one => one.Thing.Id == "hatch");
            street.Roster.Walk(street.Of("keeper"), Beside["hatch"], 0);
            Assert.Equal(street.Uses.WouldRefuse(street.Of("keeper"), "moonbeam"), street.Uses.WouldRefuse(street.Of("keeper"), "hatch"), (one, other) => one?.Kind == other?.Kind && one?.Why == other?.Why);
            street.Roster.Walk(street.Of("keeper"), StreetMap.Counter, 0);
        }

        void Found()
        {
            Stand(stage, "hatch");
            Assert.Equal("hatch", stage.Hands!.At(stage.Player.Gaze));
            Assert.Equal("E: Open", stage.Hands.Shown);
            Assert.Null(stage.Actions.WouldRefuse(new("open", "hatch")));
        }
    });

    [Fact]
    public void It_changes_under_your_hand_and_nothing_goes_wrong() => Play(stage =>
    {
        // The lid is opened by somebody else between the key going down and coming up: it isn't shut again.
        Crossroads.Street.Street street = Fresh(stage);
        Stand(stage, "barrel");
        Hands hands = Point(stage);
        Assert.Equal("E: Open (hold for more)", hands.Shown);
        Assert.Null(hands.Key.Update(true, Step));
        Assert.Null(Do(street, "barrel", "open"));
        Assert.Equal(RefusalKind.Changed, hands.Key.Update(false, Step)?.Kind);
        Assert.True(IsOpen(street, "barrel"));

        // The bag is gone from under the list.
        Stand(stage, "bag");
        Assert.Null(stage.Ask(new("deal", "bag")));
        Assert.Equal("bag", hands.Key.Showing);
        Assert.Null(Do(street, "bag", "take"));
        long happened = street.Happened;
        Assert.NotNull(Tap(hands));
        Assert.Equal((happened, false, null), (street.Happened, street.HasBread(street.Player), hands.Key.Showing));

        // The well dries up while they draw from it.
        Stand(stage, "well");
        Assert.Null(stage.Ask(new("draw", "well")));
        for (int i = 0; i < 30; i++) stage.Step(default, Step);
        street.Things.Remove("well");
        for (int i = 0; i < 150; i++) stage.Step(default, Step);
        Assert.False(street.Uses.Busy(street.Player));
        Assert.StartsWith("You meant to draw water at the well, and nothing has come of it.", street.Outcome);
    });

    [Fact]
    public void Nothing_goes_through_the_shut_gate_and_everything_through_the_open_one() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        ActorId neighbour = street.Of("neighbour");
        Vector3 inside = new(0, 0, -5.3f), outside = new(0, 0, -6.8f);
        Assert.True(street.Things.Add("loaf", new Spot(StreetMap.Street, inside + Vector3.UnitY * .2f), Cube(.2f), thing => thing.Give(new OneUse(new(new("nibble", "Eats a little of it."), "Nibble"), _ => null))));
        street.Roster.Walk(neighbour, outside, MathF.PI);
        foreach (bool up in (bool[])[false, true, false])
        {
            if (street.Gate.Shut == up) Assert.Null(Do(street, "lever", "pull"));
            Wait(stage, 1.1f);
            street.Grid.Update();
            street.Grid.PublishCells();
            Vector3 high = Vector3.UnitY * 1.2f;
            foreach (Reaching what in Enum.GetValues<Reaching>()) Assert.Equal((what, !up), (what, street.Ground.Barriers.Stops(what, inside + high, outside + high)));
            Assert.Equal((up, up), (up, street.Grid.Joined(inside, outside, 8192)));
            // A townsperson's hand, and the player's, who sees the loaf as well and walks in.
            Assert.Equal((up, up), (up, street.Uses.WouldRefuse(neighbour, "loaf") is null));
            stage.Player.Place(outside with { X = .5f, Y = .02f }, 180);
            for (int i = 0; i < 20; i++) stage.Step(default, Step);
            stage.Player.LookAt(inside + Vector3.UnitY * .2f);
            Hands hands = Point(stage);
            Assert.Equal((up, up), (up, hands.Pointing.At?.Id == "loaf"));
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
            Assert.Equal((up, up), (up, stage.Sight.Known.Any(one => one.Thing.Id == "loaf" && one.InView)));
            Assert.Null(stage.Ask(new("hold", "forward", 1)));
            for (int i = 0; i < 60; i++) stage.Step(default, Step);
            Assert.Equal((up, up), (up, stage.Player.Feet.Z > StreetMap.WallZ));
            // Out of the gateway again, so that the gate can come down.
            stage.Player.Place(new(6, .02f, -9), 0);
            stage.Step(default, Step);
        }
    });

    /// <summary>The fox is out there and hungry, and there is no way in for it, until there is.</summary>
    [Fact]
    public void A_creature_goes_the_same_way_with_what_it_can_do_without_hands() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        ActorId fox = street.Of("fox");
        stage.Player.Place(new(6, .02f, 8), 0);
        for (int i = 0; i < 300; i++) stage.Step(default, Step);
        Assert.True(Vector3.Distance(street.Roster.StandingOf(fox).Feet, StreetMap.Den) < 1);
        street.Raise(true);
        for (int i = 0; i < 1200 && street.Things.TryGet("bag", out Usable _); i++) stage.Step(default, Step);
        Assert.False(street.Things.TryGet("bag", out Usable _));
        List<Happening> all = [];
        street.HappenedSince(0, all);
        Assert.Contains(all, one => one is { What: "done", With: "eat", Who: "bag", By: "fox" });
        for (int i = 0; i < 1200; i++) stage.Step(default, Step);
        Assert.True(Vector3.Distance(street.Roster.StandingOf(fox).Feet, StreetMap.Den) < 1);

        street.Roster.Walk(fox, Beside["barrel"], 0);
        Assert.Equal("That takes hands.", street.Uses.Begin(fox, "barrel")?.Why);
        Assert.Empty(street.Warned);
    });

    /// <summary>A thing of this test's own, with a part that is nowhere else known, is used by everybody like the others.</summary>
    [Fact]
    public void A_game_adds_a_thing_of_its_own_in_one_place() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Bell bell = new();
        Assert.True(street.Things.Add("bell", new Spot(StreetMap.Street, new(3, 1.2f, 6)), Cube(.3f), thing => thing.Give(bell)));
        stage.Player.Place(new(3, .02f, 7), 0);
        for (int i = 0; i < 20; i++) stage.Step(default, Step);
        stage.Player.LookAt(new(3, 1.2f, 6));
        Hands hands = Point(stage);
        Assert.Equal("E: Ring the bell", hands.Shown);
        Assert.Null(Tap(hands));
        Assert.Null(stage.Ask(new("ring", "bell")));
        Assert.Null(stage.Ask(new("ring")));
        Assert.Equal("You ring the bell.", street.Outcome);
        street.Roster.Walk(street.Of("keeper"), new(3, 0, 5), 0);
        Assert.Null(street.Uses.Begin(street.Of("keeper"), "bell", "ring"));
        Assert.Equal("The keeper rings the bell.", street.Outcome);
        Assert.Contains("You ring the bell.", street.ForThePlayer);
        Assert.DoesNotContain("You ring the bell.", stage.Notice);
        Assert.Equal(4, bell.Rang);
    });

    /// <summary>The list is gone through and answered with each of the three alone, and closed without doing anything.</summary>
    [Theory]
    [InlineData("keys")]
    [InlineData("mouse")]
    [InlineData("controller")]
    public void The_list_can_be_answered_by_keys_by_mouse_and_by_controller(string with) => InTheWindow((product, window) =>
    {
        Crossroads.Street.Street street = Fresh(product.Stage);
        Stand(product.Stage, "barrel");
        window.Update(20);
        product.Stage.Player.LookAt(Middle(street, "barrel"));
        window.Update(1);
        ProductInputEvent use = with == "controller" ? Pad(ControllerButton.Button2, InputEdge.Pressed) : Key(KeyboardControl.KeyE, InputEdge.Pressed);
        long before = street.Happened;
        Open();
        Press(with switch { "controller" => Pad(ControllerButton.Button1, InputEdge.Pressed), _ => Key(KeyboardControl.Backspace, InputEdge.Pressed) });
        Assert.Null(product.Stage.Hands!.Key.Showing);
        Assert.Equal(before, street.Happened);

        Open();
        Press(with switch { "keys" => Key(KeyboardControl.ArrowDown, InputEdge.Pressed), "mouse" => Mouse(PointerButton.Secondary, InputEdge.Pressed), _ => Pad(ControllerButton.Button13, InputEdge.Pressed) });
        Assert.StartsWith("   Open\n> Kick it (the shop's), which somebody would mind\n", product.Stage.Hands.Shown);
        // Kick it is minded: a single tap refuses with HoldForIt and leaves the barrel untouched; holding executes it.
        ProductInputEvent confirm = with == "mouse" ? Mouse(PointerButton.Primary, InputEdge.Pressed) : with == "controller" ? Pad(ControllerButton.Button0, InputEdge.Pressed) : use;
        Press(confirm);
        Assert.Equal("barrel", product.Stage.Hands.Key.Showing);
        Assert.Equal(product.Stage.Hands.Key.HoldForIt, product.Stage.Refused?.Why);
        Press(confirm, hold: 30);
        Assert.Null(product.Stage.Hands.Key.Showing);
        Assert.Equal("You kick the barrel.", street.Outcome);
        Assert.False(IsOpen(street, "barrel"));

        void Open()
        {
            window.Send(use);
            window.Update(40);
            window.Send(use with { Edge = InputEdge.Released });
            Assert.Equal("barrel", product.Stage.Hands!.Key.Showing);
        }

        void Press(ProductInputEvent key, int hold = 0)
        {
            window.Send(key);
            if (hold > 0) window.Update(hold);
            window.Send(key with { Edge = InputEdge.Released });
        }
    });

    /// <summary>The key is down on a thing with several uses, somebody opens the line to type in, and it comes up.</summary>
    [Fact]
    public void The_key_does_nothing_while_somebody_types_and_words_typed_there_do() => InTheWindow((product, window) =>
    {
        Crossroads.Street.Street street = Fresh(product.Stage);
        Stand(product.Stage, "barrel");
        window.Update(20);
        product.Stage.Player.LookAt(Middle(street, "barrel"));
        window.Update(1);
        window.Send(Key(KeyboardControl.KeyE, InputEdge.Pressed));
        product.Console.Open();
        product.Console.AtTheLine = true;
        window.Update(2);
        window.Send(Key(KeyboardControl.KeyE, InputEdge.Released));
        window.Tap(KeyboardControl.KeyE);
        window.Update(2);
        Assert.Equal((false, null), (IsOpen(street, "barrel"), product.Stage.Hands!.Key.Showing));
        product.Console.Type("use barrel");
        window.Update(5);
        Assert.True(IsOpen(street, "barrel"));
        product.Console.Close();
        window.Update(2);
        Assert.True(IsOpen(street, "barrel"));
        // With the keys back, E takes what is chosen in it. The shop would mind, so not by a tap.
        window.Tap(KeyboardControl.KeyE);
        window.Update(1);
        Assert.Equal(("nothing", "Somebody would mind that. Hold the key if you mean it."), (street.Carries(street.Player), product.Stage.Refused?.Why));
        window.Send(Key(KeyboardControl.KeyE, InputEdge.Pressed));
        window.Update(30);
        window.Send(Key(KeyboardControl.KeyE, InputEdge.Released));
        Assert.Equal("10 apple", street.Carries(street.Player));
    });

    /// <summary>A list is asked for by name, from afar as well. It comes as lines that can be typed, and does nothing.</summary>
    [Fact]
    public void A_list_is_handed_over_as_lines_that_can_be_typed() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        stage.Play.Waits = true;
        ITypedGame game = stage;
        Stand(stage, "barrel");
        string stood = stage.Scene.Everything();
        Assert.Null(stage.Ask(new("deal", "barrel")));
        Assert.Equal([new("open barrel", "Open"), new("kick barrel", "Kick it (the shop's)")], game.Offered!);
        Assert.Null(stage.Ask(new("deal", "bag")));
        Offer far = game.Offered![0];
        Assert.Equal(["take bag", "search bag"], game.Offered.Select(offer => offer.Line));
        Assert.StartsWith("It is ", far.Refused);
        Assert.Equal(stood, stage.Scene.Everything());
        Assert.Null(stage.Ask(Asked.Read("kick barrel")!.Value));
        Assert.Null(game.Offered);
        Assert.Equal("You kick the barrel.", street.Outcome);
    });

    [Fact]
    public void Why_a_thing_could_not_be_used_is_shown_until_they_turn_away_from_it() => InTheWindow((product, window) =>
    {
        Stand(product.Stage, "gate");
        window.Update(20);
        window.Tap(KeyboardControl.KeyE);
        window.Update(20);
        Assert.Equal("Only the lever inside the wall moves it.", product.Stage.Refused?.Why);
        product.Stage.Player.LookBy(180, 0);
        window.Update(2);
        Assert.Null(product.Stage.Refused);
    });

    [Fact]
    public void In_a_paused_world_the_key_and_the_words_say_why_nothing_happens() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Stand(stage, "lever");
        Hands hands = Point(stage);
        Assert.Null(stage.Ask(new("pause")));
        string stood = stage.Scene.Everything();
        foreach (Refusal? refused in (Refusal?[])[Tap(hands), stage.Ask(new("pull", "lever")), stage.Ask(new("use"))]) Assert.Equal("The world is held by the pause key.", refused?.Why);
        Assert.Equal("Raise the gate: The world is held by the pause key.", hands.Shown);
        // What there is to do can be read all the same.
        Assert.Null(stage.Ask(new("deal", "lever")));
        hands.Key.Close();
        Assert.Equal(stood, stage.Scene.Everything());
        Assert.Null(stage.Ask(new("pause")));
        Assert.Null(Tap(hands));
        Assert.False(street.Gate.Shut);
    });

    /// <summary>What was found, how the lever stands, what is open, gone and read. Of the rest a save says nothing.</summary>
    [Fact]
    public void A_save_keeps_what_has_changed_and_only_that() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Assert.Empty(street.Save().Things.Changed);
        Assert.Null(Do(street, "lever", "pull"));
        Assert.Null(Do(street, "chest", "open"));
        Assert.Null(Do(street, "board", "read"));
        Stand(stage, "bag");
        Assert.Null(stage.Ask(new("take", "bag")));
        street.Things.Find("hatch");
        Wait(stage, 1.1f);
        string kept = Things(street);
        Assert.Equal(["bag", "board", "chest", "gate", "hatch", "lever"], street.Save().Things.Changed.Select(one => one.Id).Order());

        stage.Reload();
        Crossroads.Street.Street again = Still(stage);
        Assert.NotSame(street, again);
        Assert.Equal(kept, Things(again));
        Assert.Equal((false, true, true), (again.Gate.Shut, IsOpen(again, "chest"), again.HasBread(again.Player)));
        Assert.True(again.Uses.TryGet("hatch", out _));
        Assert.False(again.Uses.TryGet("bag", out _));
        Stand(stage, "board");
        Assert.Null(stage.Ask(new("read", "board")));
        Assert.StartsWith("The board says: \"Whoever left a bag", again.Outcome);
        // The lever goes on from where it stood.
        Assert.Null(Do(again, "lever", "pull"));
        Wait(stage, 1.1f);
        Assert.True(again.Gate.Shut);

        static string Things(Crossroads.Street.Street street) => string.Join('\n', street.Things.Read().Changed.Select(one => $"{one.Id} {one.Found} {one.Gone} {string.Join(',', one.Parts.OrderBy(part => part.Key))}"));
    });

    private sealed class Bell : IOffersUses
    {
        internal int Rang { get; private set; }
        public IReadOnlyList<Verb> Verbs { get; } = [new("ring", "Rings it.")];
        public void Offer(in Asking asking, List<Use> uses) => uses.Add(new(Verbs[0], "Ring the bell") { Carries = 30 });

        public string? Do(in Asking asking, Verb verb)
        {
            Rang++;
            return null;
        }
    }

    // Helpers.

    /// <summary>The street from its beginning, with everybody in it standing where they are.</summary>
    private static Crossroads.Street.Street Fresh(Stage stage)
    {
        stage.Start("street");
        return Still(stage);
    }

    private static Crossroads.Street.Street Still(Stage stage)
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        foreach (ActorId who in street.Roster.Here) if (street.Roster.TryGet(who, out Actor? actor) && actor.Has<IMind>()) actor.Remove<IMind>();
        // Out of the way of everything that the tests use.
        street.Roster.Walk(street.Of("neighbour"), new(9, 0, 8), 0);
        return street;
    }

    /// <summary>Has the neighbour do something from beside the thing, and go back.</summary>
    private static Refusal? Do(Crossroads.Street.Street street, string thing, string verb)
    {
        ActorId neighbour = street.Of("neighbour");
        Standing was = street.Roster.StandingOf(neighbour);
        street.Roster.Walk(neighbour, Beside[thing], 0);
        Refusal? refused = street.Uses.Begin(neighbour, thing, verb);
        street.Roster.Walk(neighbour, was.Feet, was.Yaw);
        return refused;
    }

    private static Vector3 Middle(Crossroads.Street.Street street, string thing)
    {
        Assert.True(street.Things.TryGet(thing, out Usable usable), $"There is no {thing}.");
        return usable.Placed.Bounds.Middle;
    }

    /// <summary>Puts the player beside a thing, looking at it.</summary>
    private static void Stand(Stage stage, string thing, Vector3 at = default)
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        stage.Player.Place((at == default ? Beside[thing] : at) with { Y = .02f }, 0);
        stage.Step(default, Step);
        stage.Player.LookAt(thing switch
        {
            "hatch" => StreetMap.Hatch.Centre, "bag" => StreetMap.Bag.Centre,
            // Up, only its lower edge shows under the stone.
            "gate" when !street.Gate.Shut => new(0, StreetMap.GateHigh - .15f, StreetMap.WallZ),
            _ => Middle(street, thing),
        });
        stage.Sight.Look(stage.Player.Gaze, stage.Played);
    }

    private static Crossroads.Scenes.Hands Point(Stage stage)
    {
        stage.Hands!.Pointing.Look(stage.Player.Gaze);
        return stage.Hands;
    }

    private static Shape Cube(float size) => new Box(default, new(size, size, size), default).Shape();
    private static Refusal? Tap(Crossroads.Scenes.Hands hands)
    {
        Refusal? down = hands.Key.Update(true, Step), up = hands.Key.Update(false, Step);
        return down ?? up;
    }

    /// <summary>Holds the key down for as long as it takes to mean it.</summary>
    private static Refusal? Hold(Crossroads.Scenes.Hands hands)
    {
        Refusal? down = hands.Key.Update(true, Step), held = hands.Key.Update(true, hands.Key.HoldFor), up = hands.Key.Update(false, Step);
        return down ?? held ?? up;
    }

    private static bool IsOpen(Crossroads.Street.Street street, string thing) => street.Things.TryGet(thing, out Actor? its) && !its.Get<Openable>().Shut;

    private static T Part<T>(Crossroads.Street.Street street, string thing) where T : class => street.Things.TryGet(thing, out Actor? its) ? its.Get<T>() : throw new InvalidOperationException($"There is no {thing}.");

    private static void Wait(Stage stage, float seconds)
    {
        for (float gone = 0; gone < seconds; gone += Step) stage.Step(default, Step);
    }

    private static ProductInputEvent Pad(ControllerButton button, InputEdge edge) => new() { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = edge };
    private static ProductInputEvent Key(KeyboardControl key, InputEdge edge) => new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };
    private static ProductInputEvent Mouse(PointerButton button, InputEdge edge) => new() { Kind = InputEventKind.PointerButton, PointerButton = button, Edge = edge };

    private static void Play(Action<Stage> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "street");
            play(stage);
        });
    }

    private static void InTheWindow(Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            product.Stage.Start("street");
            window.Send();
            play(product, window);
        });
    }
}
