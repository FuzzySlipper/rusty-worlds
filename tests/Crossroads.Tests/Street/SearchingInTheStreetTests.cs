using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using Wares = Crossroads.Containers.Goods;
using Hands = Crossroads.Scenes.Hands;

namespace Crossroads.Tests.Street;

/// <summary>What docs/things.md wants to see in Crossroads of searching and taking.</summary>
public sealed partial class StreetTests
{
    private static readonly Vector3 AtTraveller = StreetMap.Lies + new Vector3(0, 0, 1.2f);

    /// <summary>The chest, a body and a bag are opened, gone through, taken from, put into and closed with each of the three alone.</summary>
    [Theory]
    [InlineData("keys")]
    [InlineData("mouse")]
    [InlineData("controller")]
    public void What_is_open_can_be_answered_by_keys_by_mouse_and_by_controller(string with) => InTheWindow((product, window) =>
    {
        Crossroads.Street.Street street = Fresh(product.Stage);
        Search search = product.Stage.Hands!.Search!;
        Look(StreetMap.AtChest, StreetMap.Chest.Centre);
        // The first press shows that the neighbour would mind. A tap in the list leaves it untouched; holding reads what is painted on it, and holding again opens it.
        Use();
        Use();
        Assert.Equal(product.Stage.Hands!.Key.HoldForIt, product.Stage.Refused?.Why);
        Assert.Equal("chest", product.Stage.Hands.Key.Showing);
        Use(held: true);
        Assert.DoesNotContain("Hands off", product.Stage.Notice);
        Assert.Contains(product.TextLog.Read(), one => one.Text.Contains("Hands off", StringComparison.Ordinal));
        Assert.Null(product.Stage.Hands!.Key.Showing);
        Use();
        Assert.StartsWith("> Open (the neighbour's), which somebody would mind\n", product.Stage.Hands!.Shown);
        Assert.Null(search.Showing);
        Use(held: true);
        Assert.Equal(("chest", "apple 6, bread 2, coin 8"), (search.Showing, Lines(search.Inside)));
        // The words name what they have in their hands.
        (string does, string another) = with == "controller" ? ("X", "Y") : ("E or Left mouse", "F");
        Assert.StartsWith($"In the chest:\n> apple 6 (the neighbour's)\n   bread 2 (the neighbour's)\n   coin 8 (the neighbour's)\nYou carry: nothing\nHold {does}: Steal 6 (the neighbour's)\n{another}: Steal everything (the neighbour's) instead.", product.Stage.Hands.Shown);
        Next();
        // A tap takes nothing that somebody would mind.
        Do(held: false);
        Assert.Equal(("nothing", "Somebody would mind that. Hold the key if you mean it."), (street.Carries(street.Player), product.Stage.Refused?.Why));
        Do();
        Assert.Equal("2 bread", street.Carries(street.Player));
        if (with != "mouse")
        {
            // Back at the apples, and four of them.
            // They have gone on to the coins, and between the two the bread's place is free.
            for (int i = 0; i < 2; i++) Press(with == "keys" ? Key(KeyboardControl.ArrowLeft, default) : Pad(ControllerButton.Button14, default));
            for (int i = 0; i < 2; i++) Press(with == "keys" ? Key(KeyboardControl.Minus, default) : Pad(ControllerButton.Button6, default));
            Assert.Contains($"{does}: Steal 4 (the neighbour's)\n", product.Stage.Hands.Shown);
            Do();
            Assert.Equal("4 apple, 2 bread", street.Carries(street.Player));
        }
        // Everything that is left, with one press more.
        Press(with switch { "keys" => Key(KeyboardControl.KeyF, default), "mouse" => Mouse(PointerButton.Middle, default), _ => Pad(ControllerButton.Button3, default) });
        Assert.Contains($"{does}: Steal everything (the neighbour's)\n", product.Stage.Hands.Shown);
        Do();
        Assert.Equal(("6 apple, 2 bread, 8 coin", ""), (street.Carries(street.Player), Lines(search.Inside)));
        // Once too often puts nothing back, and does nothing.
        Do();
        Assert.Equal("6 apple, 2 bread, 8 coin", street.Carries(street.Player));
        if (with != "mouse")
        {
            Press(with == "keys" ? Key(KeyboardControl.KeyX, default) : Pad(ControllerButton.Button5, default));
            Do();
            // The bread was the first thing they took, so it lies in the first place.
            Assert.Equal("bread 2", Lines(search.Inside));
        }
        Press(with == "controller" ? Pad(ControllerButton.Button1, default) : Key(KeyboardControl.Backspace, default));
        Assert.False(search.IsOpen);

        // Their own pack, anywhere.
        ProductInputEvent pack = with == "controller" ? Pad(ControllerButton.Button8, default) : Key(KeyboardControl.KeyI, default);
        Press(pack);
        Assert.Equal((true, null, true), (search.IsOpen, search.Showing, product.Stage.Hands.Shown.StartsWith("You carry:\n> ", StringComparison.Ordinal)));
        Press(pack);
        Assert.False(search.IsOpen);
        Assert.Empty(street.Warned);

        void Look(Vector3 stand, Vector3 at)
        {
            product.Stage.Player.Place(stand with { Y = .02f }, 0);
            window.Update(20);
            product.Stage.Player.LookAt(at);
            window.Update(1);
        }

        void Use(bool held = false) => Press(with == "controller" ? Pad(ControllerButton.Button2, default) : Key(KeyboardControl.KeyE, default), held ? 30 : 0);
        void Do(bool held = true) => Press(with switch { "keys" => Key(KeyboardControl.KeyE, default), "mouse" => Mouse(PointerButton.Primary, default), _ => Pad(ControllerButton.Button2, default) }, held ? 30 : 0);
        void Next() => Press(with switch { "keys" => Key(KeyboardControl.ArrowRight, default), "mouse" => Page(new { act = "choose", own = false, place = 1, key = search.Inside[1].Lot.Key }), _ => Pad(ControllerButton.Button15, default) });

        void Press(ProductInputEvent key, int updates = 0)
        {
            window.Send(key with { Edge = InputEdge.Pressed });
            window.Update(updates);
            window.Send(key with { Edge = InputEdge.Released });
            window.Update(1);
        }
    });

    /// <summary>The same by key and by word, for the player, and by the neighbour, who takes it by the same check.</summary>
    [Fact]
    public void An_apple_out_of_the_chest_is_the_same_apple_by_key_by_word_and_for_the_neighbour() => Play(stage =>
    {
        List<string> left = [];
        foreach (string by in (string[])["key", "word", "neighbour"])
        {
            Crossroads.Street.Street street = Fresh(stage);
            ActorId who = by == "neighbour" ? street.Of("neighbour") : street.Player;
            Assert.Null(Do(street, "chest", "open"));
            if (by == "neighbour")
            {
                street.Roster.Walk(who, StreetMap.AtChest, 0);
                Assert.Null(street.Uses.Begin(who, "chest", "take", new Portion(LotIn(street, "chest", "apple"), 1)));
            }
            else
            {
                Stand(stage, "chest");
                Assert.Null(stage.Ask(new("search", "chest")));
                // What is painted on the lid came first.
                Assert.False(stage.Hands!.Search!.IsOpen);
                Assert.Null(stage.Ask(new("search", "chest")));
                stage.Hands.Search.More(-5);
                Assert.Null(by == "key" ? Hold(stage.Hands) : stage.Ask(Asked.Read("take apple 1")!.Value));
            }
            Assert.StartsWith("1 apple", street.Carries(who));
            left.Add(InIt(street, "chest"));
        }
        Assert.Equal(["apple 5, bread 2, coin 8"], left.Distinct());
    });

    /// <summary>"The chest is emptied, or the body is cleared away" between the words and the key.</summary>
    [Fact]
    public void What_is_gone_between_the_words_and_the_key_is_told_and_nothing_else_is_taken() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        ActorId neighbour = street.Of("neighbour");
        Assert.Null(Do(street, "chest", "open"));
        Stand(stage, "chest");
        for (int i = 0; i < 2; i++) Assert.Null(stage.Ask(new("search", "chest")));
        Hands hands = stage.Hands!;
        stage.Look();
        Assert.Contains("> apple 6 (the neighbour's)\n", hands.Shown);
        street.Roster.Walk(neighbour, StreetMap.AtChest + new Vector3(.6f, 0, 0), 0);
        Assert.Null(street.Uses.Begin(neighbour, "chest", "take", new Portion(LotIn(street, "chest", "apple"))));
        Assert.Equal("It isn't there any more.", Hold(hands)?.Why);
        Assert.Equal("nothing", street.Carries(street.Player));
        Assert.Null(street.Uses.Begin(neighbour, "chest", "take", Portion.Everything));
        stage.Look();
        Assert.Contains("In the chest: nothing\n", hands.Shown);
        // Whoever looks again reads that before they press.
        hands.Search!.Close();
        Assert.Equal("E: Look inside (empty) (the neighbour's) (hold for more)", Point(stage).Shown);

        // The traveller is searched where he lies, and somebody carries him away.
        stage.Player.Place(AtTraveller with { Y = .02f }, 0);
        stage.Step(default, Step);
        stage.Player.LookAt(StreetMap.Lies + Vector3.UnitY * .15f);
        Assert.Equal("E: Search (hold for more)", Point(stage).Shown);
        Assert.Equal(RefusalKind.AgainstTheRules, street.Uses.Begin(street.Player, "traveller", "talk")?.Kind);
        Assert.Null(Tap(hands));
        Assert.Equal("coin 14, ring 1", Lines(hands.Search.Inside));
        street.Roster.ClearBody(street.Of("traveller"));
        stage.Step(default, Step);
        Assert.NotNull(Tap(hands));
        stage.Look();
        // The three coins that lay beside him came by themselves, and none of his.
        Assert.Equal((false, "3 coin"), (hands.Search.IsOpen, street.Carries(street.Player)));
        Assert.Empty(street.Warned);
    });

    /// <summary>Dagger #11350: they turn, and it stays open. They go, and it closes.</summary>
    [Fact]
    public void A_body_stays_open_while_they_turn_about() => InTheWindow((product, window) =>
    {
        Crossroads.Street.Street street = Fresh(product.Stage);
        product.Stage.Player.Place(AtTraveller with { Y = .02f }, 0);
        window.Update(20);
        product.Stage.Player.LookAt(StreetMap.Lies + Vector3.UnitY * .15f);
        window.Update(1);
        window.Tap(KeyboardControl.KeyE);
        Search search = product.Stage.Hands!.Search!;
        Assert.Equal("traveller", search.Showing);
        Assert.StartsWith("On the traveller:\n> coin 14 (the traveller's)\n   ring (the traveller's)\n", product.Stage.Hands.Shown);
        product.Stage.Player.LookBy(170, 20);
        window.Update(30);
        Assert.Equal("traveller", search.Showing);
        window.Tap(KeyboardControl.KeyE);
        // One line is left, and it still says how many.
        Assert.Null(product.Stage.Ask(new("drop", "coin", 5)));
        search.Turn();
        search.Choose(ofOwn: true, 0);
        window.Update(1);
        Assert.Contains("E or Left mouse: Put in 12\n", product.Stage.Hands.Shown);
        Assert.Null(product.Stage.Ask(new("take", "bag")));
        // Fourteen of his, and the three that lay beside him and came by themselves.
        Assert.Equal("17 coin", street.Carries(street.Player));
        product.Stage.Player.Place(new(6, .02f, -9), 0);
        window.Update(2);
        Assert.Equal((false, "You are too far away from it now."), (search.IsOpen, product.Stage.Refused?.Why));
    });

    /// <summary>Wandering #11783: what comes by itself is told like anything else, also when it doesn't fit.</summary>
    [Fact]
    public void Coins_come_by_themselves_and_are_told_of() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        stage.Player.Place(new(-2.5f, .02f, -11.5f), 0);
        Wait(stage, .2f);
        Assert.Equal("nothing", street.Carries(street.Player));
        stage.Player.Place(new(-2.5f, .02f, -9.2f), 0);
        Wait(stage, .2f);
        Assert.Equal(("3 coin", "You take the coins (3 coin)."), (street.Carries(street.Player), street.Outcome));
        Assert.False(street.Uses.TryGet("coins", out _));
    });

    /// <summary>
    /// What doesn't fit stays where it is, what is eaten is of the stack that was chosen, and one's own never gets mixed up with
    /// the shop's. After a load all of it is as it was, also in the other chest of the street.
    /// </summary>
    [Fact]
    public void Part_of_it_is_taken_and_the_rest_is_there_after_a_load() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, Wares.Apple, 3)));
        Assert.Null(Do(street, "barrel", "open"));
        Stand(stage, "barrel");
        Assert.Null(stage.Ask(new("search", "barrel")));
        Assert.Equal("apple 10, apple 10", InIt(street, "barrel"));
        Assert.Null(stage.Ask(Asked.Read("take apple 10")!.Value));
        Assert.Equal("You take 9 apple from the barrel. The rest stays: You can't carry any more.", street.Outcome);
        Assert.Equal(["apple 3", "apple 9 (not yours)"], Pack(street));
        Assert.Equal("You can't carry any more.", stage.Ask(Asked.Read("take all")!.Value)?.Why);
        stage.Hands!.Search!.Close();

        // They are on one line, and their own are eaten before two of the others.
        Assert.Null(stage.Ask(new("pack")));
        Assert.Equal(["apple 12 (9 not yours)"], stage.Hands.Search.Own.Select(line => street.Say(line.Lot)));
        Assert.Equal("There are only 12 left.", stage.Ask(Asked.Read("eat apple 13")!.Value)?.Why);
        Assert.Null(stage.Ask(Asked.Read("eat apple 5")!.Value));
        Assert.Equal("You eat 5 apple.", street.Outcome);
        Assert.Equal(["apple 7 (not yours)"], Pack(street));

        stage.Reload();
        street = Still(stage);
        Assert.Equal(["apple 7 (not yours)"], Pack(street));
        Assert.Equal("apple 1, apple 10", InIt(street, "barrel"));
        Assert.Equal("apple 6, bread 2, coin 8", InIt(street, "chest"));
        Assert.Empty(street.Warned);
    });

    /// <summary>What is behind the hatch depends on when somebody looks first, and after that on nothing.</summary>
    [Fact]
    public void What_is_inside_is_decided_once_and_a_shop_fills_up_every_morning() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        street.Things.Find("hatch");
        Wait(stage, 3);
        Stand(stage, "hatch");
        Assert.Null(stage.Ask(new("open", "hatch")));
        string behind = InIt(street, "hatch");
        Wait(stage, 2.5f);
        Assert.Equal(behind, InIt(street, "hatch"));
        stage.Reload();
        street = Still(stage);
        Assert.Equal(behind, InIt(street, "hatch"));

        Stand(stage, "shutter");
        stage.Player.LookAt(StreetMap.Shelf.Centre);
        Assert.Null(stage.Ask(new("search", "shelf")));
        Assert.Null(stage.Ask(new("take", "all")));
        Assert.Equal("bread 1", InIt(street, "shelf"));
        // Until the evening nothing comes back, and in the morning everything has.
        Assert.Equal("bread 1", Opened(20));
        Assert.Equal("apple 8, bread 5", Opened(33));

        string Opened(double hour)
        {
            while (StreetLocks.Begins + street.Save().Played / StreetLocks.SecondsAnHour < hour) street.Step(.25f, stage.Player.Feet, 0);
            street.Opening("shutter").Open();
            for (int i = 0; i < 10; i++) street.Step(.25f, stage.Player.Feet, 0);
            stage.Player.LookAt(StreetMap.Shelf.Centre);
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
            Assert.Null(stage.Ask(new("search", "shelf")));
            return InIt(street, "shelf");
        }
    });

    /// <summary>What is put down lies there for everybody. The fox eats the bread out of the bag and leaves the rest.</summary>
    [Fact]
    public void What_you_put_down_lies_there_and_the_fox_finds_the_bread_in_it() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Stand(stage, "bag");
        Assert.Null(stage.Ask(new("take", "bag")));
        Assert.Equal("You take the bag (1 bread).", street.Outcome);
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, Wares.Coin, 6)));
        stage.Player.Place(new(3, .02f, -8), 0);
        stage.Step(default, Step);
        Assert.Null(stage.Ask(Asked.Read("drop bread")!.Value));
        Assert.Null(stage.Ask(Asked.Read("drop coin 4")!.Value));
        Assert.Equal("You put down 4 coin.", street.Outcome);
        Wait(stage, .5f);
        string bag = Assert.Single(street.Things.Lying);
        Assert.Equal("bread 1, coin 4", InIt(street, bag));
        Assert.InRange(street.Things.WhereIs(bag)!.Value.Feet.Y, .1f, .2f);

        stage.Reload();
        street = ((StreetScene)stage.Scene).Street;
        Wait(stage, .1f);
        Assert.Equal("bread 1, coin 4", InIt(street, bag));
        // There is a way for the fox, which has been out here all along.
        street.Raise(true);
        for (int i = 0; i < 1200 && InIt(street, bag) != "coin 4"; i++) stage.Step(default, Step);
        Assert.Equal("coin 4", InIt(street, bag));
        Assert.Contains("The fox eats the bag", string.Join(' ', Told(street)));
        // Whoever takes the rest has taken the bag.
        stage.Player.Place(new(3, .02f, -8), 0);
        Wait(stage, .1f);
        stage.Player.LookAt(street.Things.TryGet(bag, out Usable lies) ? lies.Placed.At : default);
        Assert.Null(stage.Ask(new("take", "bag-1")));
        Assert.Empty(street.Things.Lying);
        Assert.Equal("6 coin", street.Carries(street.Player));
    });

    /// <summary>The goods are the shop's: when the keeper is taken away, the cousin stands there with the same.</summary>
    [Fact]
    public void Somebody_new_stands_at_the_counter_with_the_same_goods() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        Stand(stage, "shutter");
        stage.Player.LookAt(StreetMap.Shelf.Centre);
        Assert.Null(stage.Ask(new("search", "shelf")));
        Assert.Null(stage.Ask(Asked.Read("take bread 2")!.Value));
        Assert.Equal("apple 8, bread 3", InIt(street, "shelf"));
        street.Roster.Send(street.Of("keeper"), Whereabouts.Nowhere("arrested"));
        Vector3 away = new(8, 0, 9);
        for (int i = 0; i < 60 * 4; i++) street.Step(.25f, away, 0);
        Assert.Equal(street.Of("cousin"), street.ShopKeeper);
        Assert.True(StreetMap.Rooms[0].Has(street.Roster.StandingOf(street.Of("cousin")).Feet), $"The cousin is at {street.Roster.StandingOf(street.Of("cousin")).Feet}.");
        Assert.Equal("apple 8, bread 3", InIt(street, "shelf"));
        // They have the key of the shop too, and lock up for the night.
        while (street.Hours.Hour < 22) street.Step(.25f, away, 0);
        Assert.True(Part<KeyLock>(street, "shop-door").Locked);
        Assert.Empty(street.Warned);
    });

    /// <summary>The neighbour takes an apple out of their own chest now and then, by the same check as everybody.</summary>
    [Fact]
    public void The_neighbour_takes_an_apple_on_their_round() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        Vector3 away = new(8, 0, 9);
        for (int i = 0; i < 60 * 4 && !street.Carries(street.Of("neighbour")).Contains("apple"); i++) street.Step(.25f, away, 0);
        Assert.Equal(("1 apple, 5 coin", "apple 5, bread 2, coin 8"), (street.Carries(street.Of("neighbour")), InIt(street, "chest")));
        Assert.Contains("The neighbour takes 1 apple from the chest.", Told(street));
    });

    /// <summary>
    /// Behind each screen the world goes on, waits or is held, and one value is all that changes. They look, take, put in and put down
    /// alike. What takes time takes the same with the first two, and is refused with the last.
    /// </summary>
    [Fact]
    public void What_the_world_does_behind_a_screen_is_one_value() => Play(stage =>
    {
        foreach (string screen in (string[])["pack", "chest", "barrel"])
        {
            List<string> came = [];
            foreach (Behind behind in Enum.GetValues<Behind>())
            {
                Crossroads.Street.Street street = Fresh(stage);
                stage.BehindLooking = behind;
                Has(street, StreetGoods.Bread, 3);
                if (screen != "pack") Assert.Null(Do(street, screen, "open"));
                if (screen != "pack") Stand(stage, screen);
                Wait(stage, .5f);
                Open();
                int looks = Steps(30);
                Assert.Equal((behind, behind == Behind.GoesOn ? 30 : 0), (behind, looks));
                List<string> did = [];
                // What takes no time.
                Did(new("drop", "bread"), 1);
                if (screen == "chest")
                {
                    Did(new("take", "coin"), null);
                    Did(new("put", "coin"), 2);
                }
                Assert.Equal((behind, behind == Behind.GoesOn ? 30 : 0), (behind, Steps(30)));
                // What takes some.
                Has(street, StreetGoods.Bread, 2);
                Refusal? no = stage.Ask(new("eat", "bread"));
                if (behind == Behind.Held)
                {
                    Assert.Equal((RefusalKind.QuestionWaiting, $"The world is held by {Hands.Looking}."), (no?.Kind, no?.Why));
                    Assert.Equal((0, false), (Steps(30), street.Uses.Busy(street.Player)));
                    // With the screen shut it goes as it always does.
                    stage.Hands!.Search!.Close();
                    no = stage.Ask(new("eat", "bread"));
                }
                Assert.Null(no);
                did.Add($"{UntilReady(stage)} steps, {street.Carries(street.Player)}");
                Assert.Equal((behind, behind == Behind.Waits ? 0 : 30), (behind, Steps(30)));
                stage.Hands!.Search!.Close();
                Assert.Equal(30, Steps(30));
                came.Add(string.Join('\n', did));
                Assert.Empty(street.Warned);

                void Open()
                {
                    if (screen == "pack") Assert.Null(stage.Ask(new("pack")));
                    else for (int i = 0; i < 2 && !stage.Hands!.IsLooking; i++) Assert.Null(stage.Ask(new("search", screen)));
                    Assert.True(stage.Hands!.IsLooking, screen);
                }

                void Did(Asked asked, double? much)
                {
                    Assert.Equal((screen, behind, asked, null), (screen, behind, asked, stage.Ask(asked with { Much = much })?.Why));
                    did.Add($"{asked.Do}: {street.Carries(street.Player)}");
                }

                int Steps(int updates)
                {
                    int went = 0;
                    for (int i = 0; i < updates; i++) if (stage.Step(default, Step)) went++;
                    return went;
                }
            }
            Assert.True(came.Distinct().Count() == 1, $"{screen}:\n{string.Join("\n\n", came)}");
        }
    });

    private static string Lines(IReadOnlyList<SearchLine> lines) => string.Join(", ", lines.Select(line => $"{line.Name} {line.Lot.Count}"));
    private static string InIt(Crossroads.Street.Street street, string thing) => street.Contents.TryGet(thing, out HoldsThings? its) ? string.Join(", ", its.Lots.Select(lot => $"{lot.Item.Value} {lot.Count}")) : "nothing there";
    private static Lot LotIn(Crossroads.Street.Street street, string thing, string item) => street.Contents.TryGet(thing, out HoldsThings? its) ? its.Lots.First(lot => lot.Item.Value == item) : throw new InvalidOperationException($"There is no {thing}.");
    private static IEnumerable<string> Pack(Crossroads.Street.Street street) => street.Roster.TryGet(street.Player, out Actor? you) ? Contents.PackOf(you)!.Lots.Select(lot => street.Say(lot)).Order(StringComparer.Ordinal) : [];

    private static List<string> Told(Crossroads.Street.Street street)
    {
        List<Happening> all = [];
        street.HappenedSince(0, all);
        return [.. all.Select(StreetWords.Say)];
    }
}
