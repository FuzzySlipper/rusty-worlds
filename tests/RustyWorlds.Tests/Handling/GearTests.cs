using System.Text;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using Body = RustyWorlds.Tests.Handling.WearingTests.Body;

namespace RustyWorlds.Tests.Handling;

/// <summary>The places for what the player wears, beside their pack: what is put there goes on, and what is taken from there comes off.</summary>
public sealed class GearTests
{
    private const float Buttons = 1;
    private readonly Body body = new();
    private readonly Clothes clothes = new();
    private Cottage game = null!;
    private bool apart = true;
    private Larder.Pack pack = null!;

    /// <summary>What a game with such places says: a list of them, and with which uses things go on and come off.</summary>
    internal sealed class Clothes : IGearRules, IPackUseRules
    {
        internal static readonly Verb Wears = Of("wear"), Sheds = Of("take-off"), Lights = Of("light");
        private static Verb Of(string name) => new(name, "") { Portions = true, OneAtATime = name == "light", Takes = Verb.AtIt };
        internal Wearing Wearing = null!;
        internal Contents Contents = null!;
        internal float Takes { get; set; }

        public IReadOnlyList<GearPlace> Places { get; } = [new(Body.Trunk, "Body", 0, 0), new(Body.Finger, "Finger", 1, 0), new(Body.Right, "Right hand", 0, 1), new(Body.Left, "Left hand", 1, 1)];
        public Verb? PutsOn(in Lot lot) => lot.Item == Larder.Torch.Id ? Lights : Wears;
        public Verb TakesOff => Sheds;

        public IReadOnlyList<Verb> Verbs => [Wears, Sheds, Lights];
        public bool UsesUp(Verb verb, in Lot lot) => false;

        public void Offer(in Asking asking, in Lot lot, List<Use> uses)
        {
            EquipmentSlotId? place = asking.What?.Worn;
            if (Wearing.IsWorn(lot)) uses.Add(new(Sheds, "Take off") { WhyNot = Say(asking, Wearing.WhyNotOff(lot)) });
            else if (lot.Item == Larder.Torch.Id) uses.Add(new(Lights, "Light") { WhyNot = Say(asking, Wearing.WhyNotLight(lot, place)) });
            else if (lot.Unique is not null) uses.Add(new(Wears, "Put on") { Takes = Takes, WhyNot = Say(asking, Wearing.WhyNot(lot, place)) });
        }

        public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many) =>
            Say(asking, verb == Sheds ? Wearing.TakeOff(lot) : verb == Lights ? Wearing.Light(lot, asking.What?.Worn) : Wearing.PutOn(lot, asking.What?.Worn));

        private string? Say(in Asking asking, Refused? why) => why is Refused no ? Contents.Say(asking, no) : null;
    }

    private void Has(int places, params ItemDefinition[] items) => Has(places, new PackLayout(places == 0 ? 3 : 2), items);

    private void Has(int places, PackLayout? layout, params ItemDefinition[] items)
    {
        game = new Cottage(counts: true, gear: game =>
        {
            body.Larder = game.Larder;
            (clothes.Wearing, clothes.Contents) = (new Wearing(game.Contents, body) { Wear = game.Larder.Wear, Lights = game.Larder.Lights }, game.Contents);
            return new Gear(clothes.Wearing, clothes);
        });
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        pack = game.Larder.PackFor(game.Player, carries: 40, places, layout, apart: apart);
        game.Of(game.Player).Give(new PackUses(game.Contents, clothes));
        foreach (ItemDefinition item in items) game.Larder.PutNew(pack, item);
        Assert.Null(Search.ShowPack());
    }

    private Search Search => game.Search;
    private string Lies => string.Join(", ", Search.Mine.Places.Select(place => place?.Lot.Item.Value ?? "-"));
    private string Worn => string.Join(", ", Search.Mine.Worn.Select(place => place.Line?.Lot.Item.Value ?? "-"));

    private void PickUp(int place)
    {
        Search.Choose(ofOwn: true, place);
        Assert.Null(Search.PickUp());
    }

    private void PickUpWorn(int place)
    {
        Search.ChooseWorn(place);
        Assert.Null(Search.PickUp());
    }

    private string? PutOn(int worn)
    {
        Search.ChooseWorn(worn);
        return Search.PutDown()?.Why;
    }

    private string? PutIn(int place)
    {
        Search.Choose(ofOwn: true, place);
        return Search.PutDown()?.Why;
    }

    [Fact]
    public void What_is_put_on_its_place_goes_on_and_back_in_the_pack_it_comes_off()
    {
        Has(4, Larder.Coat, Larder.Sword);
        Assert.Equal(("coat, sword, -, -", "-, -, -, -"), (Lies, Worn));
        PickUp(0);
        Assert.Equal([null, "That doesn't go there.", "That doesn't go there.", "That doesn't go there."], Enumerable.Range(0, 4).Select(Search.WhyNotThere));
        Assert.Equal("That doesn't go there.", PutOn(2));
        Assert.NotNull(Search.Carried);
        Assert.Null(PutOn(0));
        Assert.Null(Search.Carried);
        // It is in one place and not in two.
        Assert.Equal(("-, sword, -, -", "coat, -, -, -"), (Lies, Worn));

        PickUpWorn(0);
        Assert.Equal("You are wearing it already.", PutOn(1));
        // It lies where they put it, and not in the first free place.
        Assert.Null(PutIn(3));
        Assert.Equal(("-, sword, -, coat", "-, -, -, -"), (Lies, Worn));
        Assert.Empty(game.Warned);
    }

    [Fact]
    public void Two_change_places_from_either_side_also_in_a_full_pack()
    {
        Has(3, Larder.Coat, Larder.Cloak, Larder.Sword);
        PickUp(1);
        Assert.Null(PutOn(0));
        game.Larder.PutNew(pack, Larder.Book);
        Search.Update();
        Assert.Equal(("coat, book, sword", "cloak, -, -, -"), (Lies, Worn));
        // From the pack onto what is worn.
        PickUp(0);
        Assert.Null(Search.WhyNotThere(0));
        Assert.Null(PutOn(0));
        Assert.Equal(("cloak, book, sword", "coat, -, -, -"), (Lies, Worn));
        // And what is worn onto what goes on instead of it. Onto anything else it isn't put.
        PickUpWorn(0);
        Assert.Equal([null, "Something else lies there.", "Something else lies there."], Enumerable.Range(0, 3).Select(place => Search.WhyNotThere(true, place)));
        Assert.Equal("Something else lies there.", PutIn(1));
        Assert.Equal(("cloak, book, sword", "coat, -, -, -"), (Lies, Worn));
        Assert.Null(PutIn(0));
        Assert.Null(Search.Carried);
        Assert.Equal(("coat, book, sword", "cloak, -, -, -"), (Lies, Worn));
    }

    [Fact]
    public void Without_room_or_against_the_games_word_nothing_moves_and_they_are_told()
    {
        Has(2, Larder.Coat, Larder.Sword);
        PickUp(0);
        Assert.Null(PutOn(0));
        game.Larder.PutNew(pack, Larder.Book);
        Search.ChooseWorn(0);
        Assert.Equal("take-off", Search.Offered[Search.Doing].Verb.Name);
        string no = Search.Do()!.Why;
        Assert.Contains("no room", no, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(("book, sword", "coat, -, -, -"), (Lies, Worn));
        body.Stuck = "coat";
        PickUpWorn(0);
        Search.LetGo();
        Assert.Equal("It doesn't come off.", Search.Do()!.Why);
        Assert.Equal(("book, sword", "coat, -, -, -"), (Lies, Worn));
    }

    [Fact]
    public void What_takes_both_hands_makes_room_in_both_and_goes_nowhere_else()
    {
        Has(4, Larder.Pike, Larder.Sword, Larder.Lantern);
        PickUp(1);
        Assert.Null(PutOn(2));
        PickUp(2);
        Assert.Null(PutOn(3));
        Assert.Equal(("pike, -, -, -", "-, -, sword, lantern"), (Lies, Worn));
        PickUp(0);
        Assert.Equal("That doesn't go there.", PutOn(0));
        // What was in the hand they put it in takes its place, and the other the next free one.
        Assert.Null(PutOn(3));
        Assert.Equal(("lantern, sword, -, -", "-, -, pike, pike"), (Lies, Worn));
        PickUpWorn(2);
        Assert.Null(PutOn(3));
        Assert.Null(Search.Carried);
        Assert.Equal("-, -, pike, pike", Worn);
        // Either gives way to what goes in one of the hands it is in.
        PickUpWorn(2);
        Assert.Null(PutIn(1));
        Assert.Equal(("lantern, pike, -, -", "-, -, sword, -"), (Lies, Worn));
    }

    [Fact]
    public void A_torch_out_of_a_pile_goes_in_the_hand_and_burns()
    {
        Has(4, Larder.Torch, Larder.Torch, Larder.Lantern);
        Assert.Equal("torch, lantern, -, -", Lies);
        PickUp(1);
        Assert.Null(PutOn(3));
        PickUp(0);
        Assert.Null(PutOn(3));
        // There is another torch where it lay, so the lantern goes in the next free place.
        Assert.Equal(("torch, lantern, -, -", "-, -, -, brand"), (Lies, Worn));
        PickUpWorn(3);
        Assert.Null(PutIn(3));
        Assert.Equal("torch, lantern, -, brand", Lies);
        // The last one leaves its place free.
        PickUp(1);
        Assert.Null(PutOn(3));
        PickUp(0);
        Assert.Null(PutOn(3));
        Assert.Equal(("lantern, -, -, brand", "-, -, -, brand"), (Lies, Worn));
    }

    [Fact]
    public void The_keys_go_from_the_pack_to_what_is_worn_and_back()
    {
        Has(4, Larder.Coat, Larder.Sword);
        Search.Choose(ofOwn: true, 3);
        Search.Go(1, 0, goesOn: true);
        Assert.Equal((3, -1), (Search.Chosen, Search.ChosenWorn));
        Search.Go(1, 0);
        // As far down as they were.
        Assert.Equal((-1, 2), (Search.Chosen, Search.ChosenWorn));
        Search.Go(1, 0);
        Assert.Equal(3, Search.ChosenWorn);
        Search.Go(1, 0);
        Assert.Equal(3, Search.ChosenWorn);
        Search.Go(0, -1);
        Assert.Equal(1, Search.ChosenWorn);
        Search.Go(0, -1);
        Assert.Equal(3, Search.ChosenWorn);
        Search.Go(-1, 0);
        Search.Go(-1, 0);
        Assert.Equal((3, -1), (Search.Chosen, Search.ChosenWorn));
        // The other side is what they wear, as long as nothing else is open, and with something in the hand it is where that goes.
        PickUp(1);
        Search.Turn();
        Assert.Equal(2, Search.ChosenWorn);
        Assert.Null(Search.PutDown());
        Assert.Equal("-, -, sword, -", Worn);
        Search.Turn();
        Assert.Equal(0, Search.Chosen);
    }

    [Fact]
    public void Out_of_a_chest_nothing_goes_straight_on_and_what_is_worn_goes_in()
    {
        Has(4, Larder.Coat);
        game.Add("chest", new(0, 0, -1), game.Larder.Placed((Larder.Cloak, 1)));
        PickUp(0);
        Assert.Null(PutOn(0));
        Assert.Null(game.Uses.Begin(game.Player, "chest", "search"));
        Search.Choose(ofOwn: false, 0);
        Assert.Null(Search.PickUp());
        Assert.Equal("Take it first.", Search.WhyNotThere(0));
        Assert.Equal("Take it first.", PutOn(0));
        Search.LetGo();
        PickUpWorn(0);
        Search.Choose(ofOwn: false, 1);
        Assert.Null(Search.PutDown());
        Assert.Equal(("-, -, -, -", "-, -, -, -", "coat, cloak"), (Lies, Worn, game.Larder.In("chest")));
    }

    [Fact]
    public void It_takes_the_time_the_game_says_and_may_come_to_nothing()
    {
        Has(4, Larder.Coat);
        clothes.Takes = Buttons;
        PickUp(0);
        Assert.Null(PutOn(0));
        Assert.Equal("-, -, -, -", Worn);
        game.Step((int)(Buttons / Cottage.Seconds) + 1);
        Search.Update();
        Assert.Equal(("-, -, -, -", "coat, -, -, -"), (Lies, Worn));
        Assert.Null(Search.Carried);
    }

    [Fact]
    public void A_pack_without_slots_leaves_out_what_is_worn_too()
    {
        Has(0, Larder.Coat, Larder.Sword);
        Assert.Equal("coat, sword, -", Lies);
        PickUp(0);
        Assert.Null(PutOn(0));
        Assert.Equal(("-, sword, -", "coat, -, -, -"), (Lies, Worn));
        PickUpWorn(0);
        Assert.Null(PutIn(2));
        Assert.Equal(("-, sword, coat", "-, -, -, -"), (Lies, Worn));
    }

    /// <summary>A list has an order of its own, and with nothing in it there is no line to put anything on.</summary>
    [Fact]
    public void Back_into_a_pack_that_is_a_list_it_comes_off_also_with_nothing_else_in_there()
    {
        Has(0, layout: null, Larder.Coat);
        Assert.False(Search.Mine.HasPlaces);
        PickUp(0);
        Assert.Null(PutOn(0));
        Assert.Equal(("", "coat, -, -, -"), (Lies, Worn));
        PickUpWorn(0);
        Search.Turn();
        Assert.Equal((-1, -1), (Search.Chosen, Search.ChosenWorn));
        Assert.Null(Search.WhyNotThere(true, -1));
        // The game's word on it holds there too.
        body.Stuck = "coat";
        Assert.Equal("It doesn't come off.", Search.WhyNotThere(true, -1));
        Assert.Equal("It doesn't come off.", Search.PutDown()?.Why);
        Assert.Equal(("", "coat, -, -, -"), (Lies, Worn));
        body.Stuck = null;
        Assert.Null(Search.PutDown());
        Assert.Null(Search.Carried);
        Assert.Equal(("coat", "-, -, -, -"), (Lies, Worn));

        // The same as the page asks for it when it is dragged there.
        PackPage page = new(new Words());
        PickUp(0);
        Assert.Null(PutOn(0));
        string coat = Search.Mine.Worn[0].Line!.Value.Lot.Key;
        Assert.Null(Ask(page, new { act = "pick", own = true, place = -1, worn = "body", key = coat }));
        Assert.Null(Ask(page, new { act = "put", own = true, place = -1, key = (string?)null, carries = coat, dragged = true }));
        Assert.Equal(("coat", "-, -, -, -"), (Lies, Worn));

        // Onto a line of the list it comes off as well, and nothing changes places with it.
        PickUp(0);
        Assert.Null(PutOn(0));
        game.Larder.PutNew(pack, Larder.Cloak);
        Search.Update();
        PickUpWorn(0);
        Assert.Null(PutIn(0));
        Assert.Equal(("cloak, coat", "-, -, -, -"), (string.Join(", ", Search.Mine.Places.Select(line => line!.Value.Lot.Item.Value).Order()), Worn));
    }

    private string? Ask(PackPage page, object data)
    {
        Assert.True(page.Do(Search, new ProductInputEvent
        {
            Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes("worlds.pack"),
            PayloadContract = Encoding.UTF8.GetBytes("worlds.pack.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
        }, out Refusal? refused));
        return refused?.Why;
    }

    private sealed class Words : IPackWords
    {
        public string Title(Search search, bool own) => own ? "You carry" : "There";
        public IReadOnlyList<string> Wears(Search search) => ["Armour 12", "Warmth 3"];
    }

    [Fact]
    public void The_page_shows_the_places_and_drags_to_them_and_back()
    {
        Has(4, Larder.Coat, Larder.Sword);
        PackPage page = new(new Words());
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using UiStream stream = engine.Ui.OpenStream(new UiStreamRequest("test", "test.pack"));
            UiProjectionPublisher publisher = new(engine.Ui, stream);
            string first = Publish();
            foreach (string told in (string[])["Right hand", "Armour 12", "Warmth 3"]) Assert.Contains(told, first);
            Assert.DoesNotContain("go there", first);
            string coat = Search.Mine.Places[0]!.Value.Lot.Key;
            Assert.Null(Do(new { act = "pick", own = true, place = 0, key = coat }));
            Assert.Contains("go there", Publish());
            // The end of a drag leaves nothing in the hand, wherever it was.
            Assert.Equal("That doesn't go there.", Do(new { act = "put", own = true, place = -1, worn = "left-hand", key = (string?)null, carries = coat, dragged = true }));
            Assert.Null(Search.Carried);
            Assert.Null(Do(new { act = "pick", own = true, place = 0, key = coat }));
            Assert.Null(Do(new { act = "put", own = true, place = -1, worn = "body", key = (string?)null, carries = coat, dragged = true }));
            Assert.Equal(("-, sword, -, -", "coat, -, -, -"), (Lies, Worn));
            // The page is a moment behind, and names what it saw.
            Assert.Equal("It isn't there any more.", Do(new { act = "choose", own = true, place = -1, worn = "body", key = (string?)null }));
            Assert.Equal("It isn't there any more.", Do(new { act = "choose", own = true, place = -1, worn = "tail", key = coat }));
            Assert.Null(Do(new { act = "choose", own = true, place = -1, worn = "body", key = coat }));
            Assert.Equal(0, Search.ChosenWorn);
            Assert.Null(Do(new { act = "use", own = true, place = -1, worn = "body", key = coat, verb = "take-off", words = "Take off", carries = (string?)null, held = false, press = 1 }));
            Assert.Equal(("coat, sword, -, -", "-, -, -, -"), (Lies, Worn));

            string Publish()
            {
                UiValueBuilder values = new();
                Assert.True(publisher.Publish(values, page.Write(values, Search, "Said", "Keys")));
                return Encoding.UTF8.GetString(values.Utf8);
            }
        });

        string? Do(object data) => Ask(page, data);
    }

    /// <summary>What is plainest is what the key does, and a second click.</summary>
    [Fact]
    public void The_key_puts_it_on_and_takes_it_off()
    {
        Has(4, Larder.Coat, Larder.Book);
        Search.Choose(ofOwn: true, 0);
        Assert.Equal("wear", Search.Offered[Search.Doing].Verb.Name);
        Assert.Null(Search.Do());
        Assert.Equal("coat, -, -, -", Worn);
        Search.ChooseWorn(0);
        Assert.Null(Search.Do());
        Assert.Equal("-, -, -, -", Worn);
        Assert.Equal(0, Search.ChosenWorn);
    }

    /// <summary>A pack in which what is worn has a place like everything else would show it twice.</summary>
    [Fact]
    public void A_pack_where_worn_things_have_places_is_refused()
    {
        apart = false;
        Assert.Contains("WearsApart", Assert.Throws<InvalidOperationException>(() => Has(4, Larder.Coat)).Message);
    }

    [Fact]
    public void Looking_at_it_again_allocates_nothing()
    {
        Has(4, Larder.Coat, Larder.Sword);
        PickUp(0);
        Assert.Null(PutOn(0));
        // On a free place, since what can be done with a thing is asked for anew, wherever that is.
        Search.ChooseWorn(1);
        Search.Update();
        Assert.Equal(0, Memory.Least(5, () => Search.Update()));
    }
}
