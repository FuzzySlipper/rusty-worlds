using System.Text.Json;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Tests.Handling;

namespace RustyWorlds.Tests.Hotbars;

/// <summary>What docs/actions.md says of the hotbar.</summary>
public sealed class HotbarTests
{
    private readonly Cottage game = new();
    private readonly Larder.Pack pack;
    private readonly Presses presses;
    private readonly PackPlaces places;
    private readonly List<string> did = [], used = [];
    private int reasons;

    public HotbarTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        pack = game.Larder.PackFor(game.Player, carries: 90, places: 12);
        game.Of(game.Player).Give(new PackUses(game.Contents, new Meals(this)));
        game.Actions.Add(new("rest", "Rests.", asked => did.Add($"rest {asked.Much}")) { Much = new("hours", 1, 24), Refuses = _ => Tired ? null : new(RefusalKind.AgainstTheRules, "You aren't tired.") });
        game.Actions.Add(new("strike-hard", "Strikes hard.", _ => did.Add("strike-hard")));
        places = new PackPlaces(game.Actions, game.Typed, game.Uses, game.Player);
        presses = new(asked => Swinging ? new(RefusalKind.NotReady, "You are still at your last blow.") : game.Ask(asked), game.Actions.WouldRefuse) { KeepsFor = (_, why) => why.Kind == RefusalKind.NotReady ? 1 : 0 };
    }

    private bool Tired { get; set; } = true;
    private bool Swinging { get; set; }
    private bool Hurt { get; set; } = true;

    private Hotbar Bar(params string?[] lines) => Bar(new HotbarState([.. lines.Select(Read)]));
    private Hotbar Bar(HotbarState saved, int own = 0, int count = 9) => new(count, presses.Press, asked => { reasons++; return game.Actions.WouldRefuse(asked); }, saved)
    {
        Pack = places, OfThePack = own, GoesInHand = (_, lot) => lot is Lot one && (one.Item == Larder.Torch.Id || one.Item == Larder.Hammer.Id),
    };

    private Asked? Read(string? line) => line is null ? null : game.Actions.Read(line);
    private void Has(ItemDefinition item, ulong count) => game.Larder.Put(pack, item, count);

    /// <summary>What lies in each place of the pack that has something, such as "1 apple 3".</summary>
    private string In => string.Join(", ", Enumerable.Range(1, 12).Where(place => places.At(place) is not null).Select(place => $"{place} {places.At(place)!.Value.Item.Value} {places.At(place)!.Value.Count}"));

    private void Move(int from, int to)
    {
        using ContainerEdit edit = game.Larder.Containers.Edit();
        Lot lot = places.At(from)!.Value;
        edit.Inventory.Consume(pack.Owner, lot.Stack!, lot.Count);
        edit.Inventory.Grant(pack.Owner, new[] { Larder.Apple, Larder.Torch }.Single(item => item.Id == lot.Item), pack.Slots![to - 1], lot.Count);
        Assert.True(edit.Publish());
    }

    /// <summary>A thing by its name, a place of the pack, an action and nothing: each asks for just what would be typed.</summary>
    [Fact]
    public void A_place_asks_for_what_would_be_typed()
    {
        Has(Larder.Apple, 3);
        Has(Larder.Coin, 5);
        Hotbar bar = Bar("eat apple", "use place 1", "rest 6", null, "strike hard", "use place 2");
        Assert.Null(bar.Press(1));
        Assert.Equal(("1 apple 2, 2 coin 5", new Asked("eat", "apple")), (In, game.Asks[^1]));
        Assert.Null(bar.Press(2));
        Assert.Equal(("1 apple 1, 2 coin 5", "use-place", 1d), (In, game.Asks[^1].Do, game.Asks[^1].Much));
        Assert.Null(bar.Press(3));
        Assert.Null(bar.Press(5));
        Assert.Equal(["rest 6", "strike-hard"], did);
        Assert.Equal(["eat apple from place 1", "eat apple from place 1"], used);
        // Of an empty place there is something to say, and nothing is asked for.
        int asked = game.Asks.Count;
        Assert.Equal((RefusalKind.NothingByThatName, "Nothing lies on place 4."), (bar.Press(4)!.Kind, bar.Press(4)!.Why));
        Assert.Equal("There is no place 10.", bar.Press(10)!.Why);
        Assert.Equal(asked, game.Asks.Count);
        // A coin can only be put down, and that isn't what they meant.
        Assert.Null(bar.Press(6));
        Assert.Equal(("You can't use that.", "1 apple 1, 2 coin 5"), (presses.Last!.Value.Why.Why, In));
    }

    /// <summary>In words it is the same, with a number that the pack has.</summary>
    [Fact]
    public void A_place_of_the_pack_can_be_typed()
    {
        Has(Larder.Apple, 2);
        Assert.Null(game.Ask(Read("use place 1")!.Value));
        Assert.Equal("1 apple 1", In);
        Assert.Equal("Nothing lies in place 3 of your pack.", game.Ask(new("use-place", Much: 3))!.Why);
        Assert.Equal("Your pack has the places 1 to 12.", game.Ask(new("use-place", Much: 13))!.Why);
        Assert.Equal("Your pack has the places 1 to 12.", game.Ask(new("use-place", Much: 1.5))!.Why);
        Assert.Equal("Say how many which place: use-place <which place>.", game.Ask(new("use-place"))!.Why);
    }

    /// <summary>Wandering #8605 and #12503: there is more of the same in another place, and it stays as it is.</summary>
    [Fact]
    public void What_is_used_comes_from_the_place_that_was_chosen()
    {
        Has(Larder.Apple, 10);
        Has(Larder.Apple, 4);
        Hotbar bar = Bar("use place 2");
        Assert.Null(bar.Press(1));
        Assert.Equal(("1 apple 10, 2 apple 3", "eat apple from place 2"), (In, used.Single()));
    }

    /// <summary>What has run out stays and says so, and works again when there is more.</summary>
    [Fact]
    public void A_place_says_why_it_can_not_be_used_now()
    {
        Has(Larder.Apple, 1);
        Hotbar bar = Bar("eat apple", "use place 1", "rest 6", null);
        Assert.Equal([null, null, null, null], Whys());
        Assert.Equal("apple", bar.Look(2).Lot!.Value.Item.Value);
        Hurt = Tired = false;
        Assert.Equal(["You aren't hurt.", "You aren't hurt.", "You aren't tired.", null], Whys());
        Hurt = Tired = true;
        bar.Press(1);
        Assert.Equal(["There is no 'apple' here to eat.", "Nothing lies in place 1 of your pack.", null, null], Whys());
        Assert.Equal((new Asked("eat", "apple"), null), (bar.Look(1).Asks, bar.Look(4).Asks));
        bar.Press(1);
        Assert.Equal("There is no 'apple' here to eat.", presses.Last!.Value.Why.Why);
        Has(Larder.Apple, 2);
        Assert.Equal([null, null, null, null], Whys());

        IEnumerable<string?> Whys() => Enumerable.Range(1, 4).Select(place => bar.Look(place).WhyNot?.Why);
    }

    /// <summary>The reasons are worked out only while somebody looks. A key alone needs none.</summary>
    [Fact]
    public void Nobody_looks_and_nothing_is_worked_out()
    {
        Has(Larder.Apple, 3);
        Hotbar bar = Bar("eat apple", "rest 6");
        bar.Press(1);
        bar.Go(1);
        bar.Use();
        _ = (bar.InHand, bar.Chosen, bar.Save(), bar[2]);
        Assert.Equal(0, reasons);
        bar.Look(2);
        Assert.Equal(1, reasons);
    }

    /// <summary>It begins by the kind of thing: what is used up or done happens at once and leaves the hand alone, and what is held goes there.</summary>
    [Fact]
    public void What_is_held_goes_into_the_hand_and_the_rest_happens_at_once()
    {
        Has(Larder.Torch, 2);
        Has(Larder.Apple, 3);
        Hotbar bar = Bar("use place 1", "use place 2", "rest 6", null);
        Assert.Null(bar.InHand);
        Assert.Null(bar.Press(1));
        Assert.Equal((1, "torch"), (bar.Chosen, bar.InHand!.Value.Lot!.Value.Item.Value));
        Assert.Empty(used);
        bar.Press(2);
        bar.Press(3);
        Assert.Equal((1, "torch", "eat apple from place 2", "rest 6"), (bar.Chosen, bar.InHand!.Value.Lot!.Value.Item.Value, used.Single(), did.Single()));
        // With the key for what is in the hand it is used from there, down to the last.
        Assert.Null(bar.Use());
        Assert.Equal(["eat apple from place 2", "light torch from place 1"], used);
        Assert.Null(bar.Use());
        Assert.Null(bar.InHand);
        Assert.Equal("Nothing lies on place 1.", bar.Use()!.Why);
        // An empty place empties the hand.
        Has(Larder.Torch, 1);
        Assert.NotNull(bar.InHand);
        bar.Press(4);
        Assert.Equal((4, null), (bar.Chosen, bar.InHand));
    }

    /// <summary>Each game sets it, for all places alike or by what lies there.</summary>
    [Theory]
    [InlineData("all at once", "light torch from place 1, eat apple from place 2", 1)]
    [InlineData("only chosen", "", 2)]
    [InlineData("food only chosen", "light torch from place 1", 2)]
    public void A_game_can_have_it_otherwise(string set, string expected, int chosen)
    {
        Has(Larder.Torch, 2);
        Has(Larder.Apple, 3);
        Hotbar bar = new(9, presses.Press, game.Actions.WouldRefuse, new([Read("use place 1"), Read("use place 2")]))
        {
            Pack = places, GoesInHand = (_, lot) => lot?.Item == Larder.Torch.Id,
            DoesAtOnce = (_, lot) => set switch { "all at once" => true, "only chosen" => false, _ => lot?.Item != Larder.Apple.Id },
        };
        bar.Press(1);
        bar.Press(2);
        Assert.Equal((expected, chosen), (string.Join(", ", used), bar.Chosen));
    }

    /// <summary>Along the row nothing is done, whatever lies there, and it goes round at both ends.</summary>
    [Fact]
    public void Going_along_only_chooses()
    {
        Has(Larder.Apple, 3);
        Hotbar bar = Bar(new([Read("eat apple"), null, Read("rest 6")]), count: 3);
        Assert.Equal("You have chosen no place.", bar.Use()!.Why);
        int?[] went = [.. ((int[])[1, 1, 1, 1, -1, -1, -5, 7, 0]).Select(by => { bar.Go(by); return bar.Chosen; })];
        Assert.Equal([1, 2, 3, 1, 3, 2, 3, 1, 1], went);
        Assert.Equal((0, 0, null), (used.Count, did.Count, bar.InHand));
        Assert.Null(bar.Use());
        Assert.Equal("eat apple from place 1", used.Single());
        bar.Go(1);
        Assert.Equal("Nothing lies on place 2.", bar.Use()!.Why);
        Hotbar other = Bar();
        other.Go(-1);
        Assert.Equal(9, other.Chosen);
    }

    /// <summary>A bandage during a swing goes on when that is over. If something else lies there by then, it isn't that which is used.</summary>
    [Theory]
    [InlineData("nothing", "eat apple from place 1", null)]
    [InlineData("moved away", "", "It isn't there any more.")]
    [InlineData("something else", "", "Something else lies there now.")]
    [InlineData("eaten by another", "", "It isn't there any more.")]
    [InlineData("some of it gone", "eat apple from place 1", null)]
    public void A_press_that_waits_means_what_lay_there_then(string between, string expected, string? why)
    {
        Has(Larder.Apple, 3);
        Has(Larder.Torch, 1);
        Hotbar bar = Bar("use place 1");
        Swinging = true;
        bar.Press(1);
        Assert.Equal(("use-place", ""), (presses.Kept?.Do, string.Join(", ", used)));
        if (between is "moved away" or "something else") Move(1, 5);
        if (between == "something else") Move(2, 1);
        if (between == "eaten by another") Use(3);
        if (between == "some of it gone") Use(2);
        Swinging = false;
        presses.Stepped(.05);
        Assert.Equal((expected, why), (string.Join(", ", used), presses.Last?.Why.Why));

        void Use(ulong many)
        {
            using ContainerEdit edit = game.Larder.Containers.Edit();
            Assert.True(edit.Use(pack, Larder.Apple.Id, many) && edit.Publish());
        }
    }

    /// <summary>A save keeps all of it: a thing, a place of the pack, an action, an empty place and which is chosen, by way of its text.</summary>
    [Fact]
    public void A_save_keeps_every_place()
    {
        Has(Larder.Apple, 1);
        Hotbar bar = Bar("eat apple", "use place 1", "rest 6", null, "strike hard");
        Assert.Null(bar.Put(7, new Asked("eat", "apple", 2)));
        Assert.Null(bar.Put(5, null));
        bar.Go(3);
        string text = JsonSerializer.Serialize(bar.Save());
        Hotbar again = Bar(JsonSerializer.Deserialize<HotbarState>(text)!);
        Assert.Equal(text, JsonSerializer.Serialize(again.Save()));
        Assert.Equal((3, 9), (again.Chosen, again.Count));
        Assert.Equal(["eat apple", "use-place 1", "rest 6", null, null, null, "eat apple 2", null, null], Enumerable.Range(1, 9).Select(place => again[place]?.ToString()));
        // One with fewer places has the first of them.
        Hotbar small = Bar(again.Save(), count: 2);
        Assert.Equal((2, null, "use-place 1"), (small.Count, small.Chosen, small[2]?.ToString()));
    }

    /// <summary>
    /// A pack as Wandering's: the nine places of the hotbar are its first nine. Its fixes #11784 and #11804: a thing never hides
    /// behind an action. It goes to a place that is free, or takes the action's.
    /// </summary>
    [Fact]
    public void A_thing_never_hides_behind_an_action()
    {
        Hotbar bar = Bar(new([]), own: 9);
        Assert.Equal("use-place 3", bar[3]?.ToString());
        Assert.Null(bar.Put(1, Read("rest 6")));
        Assert.Null(bar.Put(2, Read("strike hard")));
        Assert.Equal([true, true, false], Enumerable.Range(1, 3).Select(bar.IsTaken));
        // The pack asks which of its places are taken, and fills those last.
        pack.Last = stack => bar.IsTaken(pack.Slots!.ToList().IndexOf(stack) + 1);
        Has(Larder.Apple, 3);
        Assert.Equal(("3 apple 3", "rest 6"), (In, bar[1]?.ToString()));
        for (int i = 0; i < 9; i++) Has(Larder.Coin, 100);
        Assert.Equal((12, "rest 6"), (Enumerable.Range(1, 12).Count(place => places.At(place) is not null) + 2, bar[1]?.ToString()));
        Has(Larder.Torch, 1);
        Assert.Equal(("use-place 1", "torch", "strike-hard"), (bar[1]?.ToString(), bar.Look(1).Lot!.Value.Item.Value, bar[2]?.ToString()));
        // And there it stays, also when that thing has gone. Nobody rests who reached for a torch.
        Assert.Null(bar.Press(1));
        Assert.Equal((1, "torch"), (bar.Chosen, bar.InHand!.Value.Lot!.Value.Item.Value));
        bar.Use();
        Assert.Equal("Nothing lies on place 1.", bar.Press(1)!.Why);
        Assert.Empty(did);
        Assert.Equal(["strike-hard"], bar.Save().Places.Where(place => place is not null).Select(place => place.ToString()));
    }

    /// <summary>
    /// The case of docs/screens.md. In a full pack a request on a place where something lies changes nothing and says why. With one free
    /// place that thing goes there, and after a save and a load it is there once and the place still does what was put on it.
    /// </summary>
    [Fact]
    public void What_lies_there_makes_room_or_stays_with_a_reason()
    {
        Hotbar bar = Bar(new([]), own: 4);
        for (int i = 0; i < 2; i++) Has(Larder.Coin, 100);
        Has(Larder.Apple, 3);
        for (int i = 0; i < 9; i++) Has(Larder.Coin, 100);
        string full = In;
        Assert.Equal(12, full.Split(", ").Length);
        Assert.Equal(bar.IsFull, bar.WhyNotPut(3, Read("rest 6"))?.Why);
        Assert.Equal(bar.IsFull, bar.Put(3, Read("rest 6"))?.Why);
        Assert.Equal((full, "use-place 3", null), (In, bar[3]?.ToString(), bar.MovesTo(3, Read("rest 6"))));
        // What it is anyway changes nothing, however full the pack is.
        Assert.Null(bar.Put(3, Read("use place 3")));
        Assert.Equal(full, In);

        using (ContainerEdit edit = game.Larder.Containers.Edit())
        {
            edit.Inventory.Consume(pack.Owner, places.At(7)!.Value.Stack!, 100);
            Assert.True(edit.Publish());
        }
        Assert.Equal((null, 7), (bar.WhyNotPut(3, Read("rest 6")), bar.MovesTo(3, Read("rest 6"))));
        Assert.Null(bar.Put(3, Read("rest 6")));
        Hotbar again = Bar(JsonSerializer.Deserialize<HotbarState>(JsonSerializer.Serialize(bar.Save()))!, own: 4);
        Assert.Equal(("rest 6", "apple", 1), (again[3]?.ToString(), places.At(7)!.Value.Item.Value, In.Split("apple").Length - 1));
        Assert.Null(again.Press(3));
        Assert.Equal((0, "rest 6"), (used.Count, did.Single()));
    }

    /// <summary>The free place is never one that asks for something else, for the thing would take that request's place.</summary>
    [Fact]
    public void Making_room_never_costs_another_request()
    {
        Hotbar bar = Bar(new([]), own: 12, count: 12);
        Has(Larder.Apple, 3);
        for (int place = 2; place <= 11; place++) Assert.Null(bar.Put(place, Read("rest 6")));
        Assert.Equal(12, bar.MovesTo(1, Read("strike hard")));
        Assert.Null(bar.Put(12, Read("rest 6")));
        Assert.Equal(bar.IsFull, bar.Put(1, Read("strike hard"))?.Why);
        Assert.Equal(("1 apple 3", 11), (In, Enumerable.Range(1, 12).Count(bar.IsTaken)));
    }

    /// <summary>Two places change with each other: requests, piles, and one of each, on the pack's own places and beyond them.</summary>
    [Theory]
    [InlineData(5, 6, "1 apple 3, 2 torch 1", "use-place 1, use-place 2, rest 6, use-place 4, , strike-hard")]
    [InlineData(1, 2, "1 torch 1, 2 apple 3", "use-place 1, use-place 2, rest 6, use-place 4, strike-hard, ")]
    [InlineData(1, 4, "2 torch 1, 4 apple 3", "use-place 1, use-place 2, rest 6, use-place 4, strike-hard, ")]
    [InlineData(1, 3, "2 torch 1, 3 apple 3", "rest 6, use-place 2, use-place 3, use-place 4, strike-hard, ")]
    [InlineData(3, 1, "2 torch 1, 3 apple 3", "rest 6, use-place 2, use-place 3, use-place 4, strike-hard, ")]
    [InlineData(1, 5, "2 torch 1, 5 apple 3", "strike-hard, use-place 2, rest 6, use-place 4, use-place 5, ")]
    [InlineData(5, 1, "2 torch 1, 5 apple 3", "strike-hard, use-place 2, rest 6, use-place 4, use-place 5, ")]
    [InlineData(1, 6, "2 torch 1, 5 apple 3", "use-place 1, use-place 2, rest 6, use-place 4, strike-hard, use-place 5")]
    [InlineData(3, 5, "1 apple 3, 2 torch 1", "use-place 1, use-place 2, strike-hard, use-place 4, rest 6, ")]
    [InlineData(2, 2, "1 apple 3, 2 torch 1", "use-place 1, use-place 2, rest 6, use-place 4, strike-hard, ")]
    public void Two_places_change_with_each_other(int one, int other, string lies, string asks)
    {
        Has(Larder.Apple, 3);
        Has(Larder.Torch, 1);
        Hotbar bar = Bar(new([null, null, Read("rest 6"), null, Read("strike hard")]), own: 4, count: 6);
        Assert.Null(bar.WhyNotSwap(one, other));
        Assert.Null(bar.Swap(one, other));
        Assert.Equal((lies, asks), (In, string.Join(", ", Enumerable.Range(1, 6).Select(place => bar[place]?.ToString()))));
        Assert.Empty(used);
        Assert.Empty(did);
    }

    /// <summary>Two piles of the same change places as well, and don't become one. Only putting one onto the other in the pack does that.</summary>
    [Fact]
    public void Two_piles_of_the_same_change_places_too()
    {
        Has(Larder.Apple, 5);
        Lay(3);
        Assert.Equal("1 apple 2, 2 apple 3", In);
        Hotbar bar = Bar(new([]), own: 4);
        Assert.Null(bar.Swap(1, 2));
        Assert.Equal("1 apple 3, 2 apple 2", In);
        // Picked up and put down on the rows it is the same, and it says so beforehand.
        Arranging arranging = new(new ArrangedRow("the hotbar", bar));
        arranging.Open();
        Assert.Null(arranging.Point(0, 1, arranging.KeyOf(0, 1)));
        Assert.Null(arranging.PickUp());
        Assert.Null(arranging.Point(0, 2, arranging.KeyOf(0, 2)));
        Assert.Contains("changes places", arranging.Said);
        Assert.Null(arranging.PutDown());
        Assert.Equal("1 apple 2, 2 apple 3", In);
        Lay(2);
        Assert.Equal("2 apple 5", In);

        void Lay(ulong many)
        {
            using ContainerEdit edit = game.Larder.Containers.Edit();
            edit.Rearrange(pack, pack.Slots![0], pack.Slots[1], many);
            Assert.True(edit.Publish());
        }
    }

    /// <summary>What the pack's own places hold isn't said twice in a save, and what lies on another's is right after a load.</summary>
    [Fact]
    public void After_a_load_it_shows_what_is_there_now()
    {
        Has(Larder.Apple, 3);
        Hotbar bar = Bar(new([]), own: 9);
        Assert.All(bar.Save().Places, Assert.Null);
        Hotbar again = Bar(bar.Save(), own: 9);
        Assert.Equal("apple", again.Look(1).Lot!.Value.Item.Value);
        Move(1, 4);
        Assert.Equal((null, "apple"), (again.Look(1).Lot, again.Look(4).Lot!.Value.Item.Value));
    }

    /// <summary>A place of the hotbar that is the pack's own can ask for another place of the pack, and a save keeps that.</summary>
    [Fact]
    public void A_place_of_the_packs_own_can_ask_for_another()
    {
        Hotbar bar = Bar(new([]), own: 9);
        pack.Last = stack => bar.IsTaken(pack.Slots!.ToList().IndexOf(stack) + 1);
        Assert.Null(bar.Put(1, Read("use place 3")));
        // Its own is what it asks for anyway, and there is nothing to keep.
        Assert.Null(bar.Put(2, Read("use place 2")));
        Assert.Equal([true, false, false], Enumerable.Range(1, 3).Select(bar.IsTaken));
        Has(Larder.Apple, 3);
        Has(Larder.Torch, 1);
        Assert.Equal("2 apple 3, 3 torch 1", In);
        Hotbar again = Bar(JsonSerializer.Deserialize<HotbarState>(JsonSerializer.Serialize(bar.Save()))!, own: 9);
        Assert.Equal(["use-place 3", null, null], again.Save().Places.Take(3).Select(place => place?.ToString()));
        Assert.Equal("torch", again.Look(1).Lot!.Value.Item.Value);
        // Something lies in the third, but not in the first, so that can ask for something else.
        Assert.Null(again.Put(1, Read("rest 6")));
        Assert.Equal("rest 6", again[1]?.ToString());
    }

    /// <summary>The pack asks which of its places the hotbar asks for, and gives those up last.</summary>
    [Fact]
    public void A_pack_can_ask_what_is_laid_ready()
    {
        Hotbar bar = Bar("eat apple", "use place 4", null, "use place 11");
        Assert.Equal([4, 11], Enumerable.Range(1, 12).Where(bar.AsksFor));
        // Its own second place asks for the first here, so nothing asks for the second.
        Assert.Equal([1, 3, 11], Enumerable.Range(1, 12).Where(Bar(new([Read("use place 11"), Read("use place 1")]), own: 3, count: 3).AsksFor));
    }

    /// <summary>
    /// Nothing has an owner here, and the apples lie in two places. By name they eat of all of them, first those that aren't laid
    /// ready, and are told that there are none only when that is so.
    /// </summary>
    [Fact]
    public void Eating_by_name_goes_on_with_the_next_place_and_takes_what_is_laid_ready_last()
    {
        Has(Larder.Apple, 10);
        Has(Larder.Apple, 2);
        Hotbar bar = Bar("eat apple", "use place 1");
        pack.Ready = stack => bar.AsksFor(pack.Slots!.ToList().IndexOf(stack) + 1);
        Assert.Equal("1 apple 10, 2 apple 1", Eats());
        Assert.Equal("1 apple 10", Eats());
        for (int left = 9; left > 0; left--) Assert.Equal($"1 apple {left}", Eats());
        Assert.Null(bar.Look(1).WhyNot);
        Assert.Equal("", Eats());
        Assert.Equal("There is no 'apple' here to eat.", bar.Look(1).WhyNot?.Why);

        string Eats()
        {
            Assert.Null(bar.Press(1));
            return In;
        }
    }

    private sealed class Meals(HotbarTests test) : IPackUseRules
    {
        private static readonly Verb Eats = Of("eat"), Lighting = Of("light");
        private static Verb Of(string name) => new(name, "") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
        public IReadOnlyList<Verb> Verbs { get; } = [Eats, Lighting];

        public void Offer(in Asking asking, in Lot lot, List<Use> uses)
        {
            if (lot.Item == Larder.Apple.Id) uses.Add(new(Eats, "Eat") { WhyNot = test.Hurt ? null : "You aren't hurt." });
            else if (lot.Item == Larder.Torch.Id) uses.Add(new(Lighting, "Light"));
        }

        public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
        {
            test.used.Add($"{verb.Name} {lot.Item.Value} from {lot.Stack!.Value.Replace('.', ' ')}");
            return null;
        }
    }
}
