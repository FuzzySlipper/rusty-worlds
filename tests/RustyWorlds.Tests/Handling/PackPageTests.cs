using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Handling;

/// <summary>What the page of the pack is told, and what comes of what the player does on it with the pointer.</summary>
public sealed class PackPageTests : IPackWords
{
    private readonly Cottage game = new();
    private readonly Larder.Pack pack;
    private readonly PackPage page;

    public PackPageTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        pack = game.Larder.PackFor(game.Player, 100, 6, new PackLayout(3));
        page = new(this);
        game.Larder.Put(pack, Larder.Coin, 7);
        game.Add("chest", new Vector3(0, 0, -1), game.Larder.Chest((Larder.Apple, 6), (Larder.Torch, 2)));
    }

    public string Title(Search search, bool own) => own ? "You carry" : $"In the {search.Showing}";
    public string About(in SearchLine line) => $"weighs {line.Lot.Count}";

    public string? Picture(in SearchLine line) => pictured && line.Name != "torch" ? $"pictures/{line.Name}.png" : null;
    private bool pictured;

    private Search Search => game.Search;
    private string Pack => game.Larder.In(pack);

    private static ProductInputEvent Asks(object data, string name = "worlds.pack") => new()
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes(name),
        PayloadContract = Encoding.UTF8.GetBytes("worlds.pack.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
    };

    private string? Do(object data)
    {
        Assert.True(page.Do(Search, Asks(data), out Refusal? refused));
        return refused?.Why;
    }

    private void Open() => Assert.Null(game.Uses.Begin(game.Player, "chest", "search"));

    [Fact]
    public void The_Engine_takes_what_the_page_is_told()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using UiStream stream = engine.Ui.OpenStream(new UiStreamRequest("test", "test.pack"));
            UiProjectionPublisher publisher = new(engine.Ui, stream);
            string text = Publish();
            Assert.DoesNotContain("apple", text);
            Open();
            text = Publish();
            foreach (string told in (string[])["In the chest", "You carry", "apple", "weighs 6", "Said", "Keys"]) Assert.Contains(told, text);
            // Why a place won't take it is told only while they carry something.
            Assert.DoesNotContain("lies there", text);
            Assert.Null(Search.PickUp(half: true));
            Assert.Contains("lies there", Publish());

            string Publish()
            {
                UiValueBuilder values = new();
                Assert.True(publisher.Publish(values, page.Write(values, Search, "Said", "Keys")));
                return Encoding.UTF8.GetString(values.Utf8);
            }
        });
    }

    [Fact]
    public void A_drag_takes_it_to_the_place_and_back()
    {
        Open();
        Assert.Null(Do(new { act = "pick", own = false, place = 0, key = Key(false, 0) }));
        Assert.Equal(6ul, Search.Many);
        string apple = Search.Carried!.Value.Key;
        // The page names what they carried, and nothing else is put down for it.
        Assert.NotNull(Do(new { act = "put", own = true, place = 4, key = (string?)null, carries = "something else" }));
        Assert.Null(Do(new { act = "put", own = true, place = 4, key = (string?)null, carries = apple }));
        Assert.Equal((null, "apple", 4), (Search.Carried, Search.Mine.Places[4]?.Name, Search.Chosen));
        Assert.Null(Do(new { act = "pick", own = true, place = 4, key = Key(true, 4), half = true }));
        // Beside everything nothing comes of it.
        Assert.Null(Do(new { act = "let-go" }));
        Assert.Equal((null, "apple 6, coin 7"), (Search.Carried, Pack));
        Assert.Null(Do(new { act = "pick", own = true, place = 4, key = Key(true, 4), half = true }));
        Assert.Null(Do(new { act = "put", own = false, place = 0, key = Key(false, 0), carries = Key(true, 4) }));
        Assert.Equal(("apple 3, coin 7", "apple 3, torch 2"), (Pack, game.Larder.In("chest")));
        Assert.Null(Do(new { act = "sort", own = true }));
        Assert.Equal(["apple", "coin"], Search.Mine.Places.Take(2).Select(there => there?.Name));
        Assert.Null(Do(new { act = "close" }));
        Assert.False(Search.IsOpen);
    }

    /// <summary>The page is a moment behind, and somebody else may have taken it.</summary>
    [Fact]
    public void Nothing_is_done_to_something_that_has_gone_by_now()
    {
        Open();
        string apple = Key(false, 0);
        Assert.True(game.Contents.TryGet("chest", out HoldsThings? chest));
        using (ContainerEdit edit = game.Larder.Containers.Edit())
        {
            edit.Empty(chest.Container);
            Assert.True(edit.Publish());
        }
        string before = Pack;
        foreach (string act in (string[])["choose", "pick", "put", "use"])
            Assert.NotNull(Do(new { act, own = false, place = 0, key = apple, verb = "take", words = "Take 6", held = true }));
        Assert.Equal((null, before), (Search.Carried, Pack));
        // Nor when all of it has closed.
        Search.Close();
        Assert.Null(Do(new { act = "pick", own = true, place = 0, key = "anything" }));
        Assert.False(Search.IsOpen);
    }

    /// <summary>Whoever goes through a full pack has the page told of the line and not of the pack, until something in it changes.</summary>
    [Fact]
    public void A_step_sends_only_the_line()
    {
        game.Larder.Put(pack, Larder.Apple, 3);
        Open();
        UiValueBuilder values = new();
        (string all, _) = Write();
        Assert.Contains("weighs 7", all);
        // Until the page has said that it has it, it is sent again.
        Assert.Contains("weighs 7", Write().Text);
        Assert.False(page.Do(Search, Asks(new { act = "have", revision = 1 }), out _));
        (_, int nodes) = Write();
        Search.Choose(ofOwn: true, 0);
        for (int place = 0; place < 6; place++)
        {
            (string line, int now) = Write();
            Assert.DoesNotContain("weighs", line);
            Assert.DoesNotContain("You carry", line);
            Assert.InRange(now, 1, nodes + 10);
            Search.Go(place == 2 ? -1 : 1, place == 2 ? 1 : 0);
        }
        // Something new has a new number, and what the page had before doesn't count for it.
        game.Larder.Put(pack, Larder.Torch, 1);
        Search.Update();
        Assert.Contains("weighs 7", Write().Text);
        page.Do(Search, Asks(new { act = "have", revision = 1 }), out _);
        Assert.Contains("weighs 7", Write().Text);
        page.Do(Search, Asks(new { act = "have", revision = 2 }), out _);
        Assert.DoesNotContain("weighs 7", Write().Text);
        // Another page has come, or this one was loaded again.
        page.Do(Search, Asks(new { act = "want" }), out _);
        Assert.Contains("weighs 7", Write().Text);
        page.Do(Search, Asks(new { act = "have", revision = 2 }), out _);
        Search.Close();
        Write();
        Open();
        Assert.Contains("weighs 7", Write().Text);

        (string Text, int Nodes) Write()
        {
            values.Clear();
            page.Write(values, Search);
            return (Encoding.UTF8.GetString(values.Utf8), values.Nodes.Length);
        }
    }

    /// <summary>The button of the mouse is up, so what can't lie there goes back. With a click or a key it stays in their hand.</summary>
    [Fact]
    public void A_drag_that_is_refused_leaves_nothing_in_the_hand()
    {
        Open();
        string apple = Key(false, 0), coin = Key(true, 0);
        foreach (bool dragged in (bool[])[false, true])
        {
            Assert.Null(Do(new { act = "pick", own = false, place = 0, key = apple }));
            Assert.Equal("Something else lies there.", Do(new { act = "put", own = true, place = 0, key = coin, carries = apple, dragged }));
            Assert.Equal(dragged, Search.Carried is null);
            Search.LetGo();
        }
        // Nor when something else lies there by now.
        Assert.Null(Do(new { act = "pick", own = false, place = 0, key = apple }));
        Assert.NotNull(Do(new { act = "put", own = true, place = 0, key = "gone", carries = apple, dragged = true }));
        Assert.Null(Search.Carried);
    }

    /// <summary>What stands in the corner of a place is told whatever lies there, and what the button for sorting leaves alone.</summary>
    [Fact]
    public void The_places_have_their_marks_and_the_button_its_words()
    {
        marks = true;
        Search.ShowPack();
        UiValueBuilder values = new();
        page.Write(values, Search);
        string text = Encoding.UTF8.GetString(values.Utf8);
        foreach (string told in (string[])["no. 1", "no. 2", "Sort from 3 on"]) Assert.Contains(told, text);
        Assert.DoesNotContain("no. 3", text);
    }

    /// <summary>A thing without a picture is only named, and one with a picture is named as well. A step tells of none of it again.</summary>
    [Fact]
    public void Things_have_the_pictures_that_the_game_names()
    {
        UiValueBuilder values = new();
        Open();
        Assert.DoesNotContain("product-content", Write());
        pictured = true;
        string all = Write();
        foreach (string told in (string[])["product-content/pictures/apple.png", "product-content/pictures/coin.png", "torch", "weighs 6"]) Assert.Contains(told, all);
        Assert.DoesNotContain("torch.png", all);
        page.Do(Search, Asks(new { act = "have", revision = 2 }), out _);
        Assert.Null(Search.PickUp());
        // It says now why each place won't take it, so the two sides are new once more.
        Assert.Contains("apple.png", Write());
        page.Do(Search, Asks(new { act = "have", revision = 3 }), out _);
        for (int step = 0; step < 4; step++)
        {
            Search.Go(1, 0);
            Assert.DoesNotContain("pictures", Write());
        }

        string Write()
        {
            values.Clear();
            page.Write(values, Search);
            return Encoding.UTF8.GetString(values.Utf8);
        }
    }

    [Theory]
    [InlineData("pictures/apple.png", "product-content/pictures/apple.png")]
    [InlineData("a_b-c@2x+~.svg", "product-content/a_b-c@2x+~.svg")]
    [InlineData("/__rusty/product/runtime/ui-images/17", "/__rusty/product/runtime/ui-images/17")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void A_picture_is_a_file_of_the_games_content(string? picture, string address) => Assert.Equal(address, Pictures.AddressOf(picture));

    [Theory]
    [InlineData("https://example.org/apple.png")]
    [InlineData("//example.org/apple.png")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("/pictures/apple.png")]
    [InlineData("pictures/../../secrets.png")]
    [InlineData("./apple.png")]
    [InlineData("pictures//apple.png")]
    [InlineData("pictures\\apple.png")]
    [InlineData("pictures/apple.png?x=1")]
    [InlineData("pictures/red apple.png")]
    [InlineData("/__rusty/product/runtime/ui-images/")]
    [InlineData("/__rusty/product/runtime/ui-images/../stop")]
    public void Nothing_else_is_shown(string picture) => Assert.Contains(picture, Assert.Throws<ArgumentException>(() => Pictures.AddressOf(picture)).Message);

    private bool marks;
    public string Mark(Search search, bool own, int place) => marks && own && place < 2 ? $"no. {place + 1}" : "";
    public string Sort(Search search, bool own) => marks && own ? "Sort from 3 on" : "";

    /// <summary>However hastily it is dropped: they go on carrying it, and the button for it has to be held.</summary>
    [Fact]
    public void A_drop_is_never_a_theft()
    {
        game.Arranged = (_, uses) =>
        {
            for (int i = 0; i < uses.Count; i++) if (uses[i].Verb.Name == "take") uses[i] = uses[i] with { Minded = true };
        };
        Open();
        string apple = Key(false, 0);
        Assert.Null(Do(new { act = "pick", own = false, place = 0, key = apple }));
        Assert.Equal(page.HoldForIt, Do(new { act = "put", own = true, place = 4, key = (string?)null, carries = apple }));
        Assert.Equal(("coin 7", "apple 6, torch 2", 4), (Pack, game.Larder.In("chest"), Search.Chosen));
        string verb = Search.Offered[0].Verb.Name, words = Search.Says(0);
        Assert.Equal(page.HoldForIt, Do(new { act = "use", own = true, place = 4, key = (string?)null, carries = apple, verb, words }));
        Assert.Equal("coin 7", Pack);
        Assert.Null(Do(new { act = "use", own = true, place = 4, key = (string?)null, carries = apple, verb, words, held = true }));
        Assert.Equal((null, "apple 6, coin 7"), (Search.Carried, Pack));
    }

    [Fact]
    public void A_button_does_what_it_said()
    {
        Open();
        Do(new { act = "choose", own = false, place = 0, key = Key(false, 0) });
        Do(new { act = "more", many = -2 });
        string words = Search.Says(0), verb = Search.Offered[0].Verb.Name;
        // The page had another number on it.
        Assert.NotNull(Do(new { act = "use", own = false, place = 0, key = Key(false, 0), verb, words = words.Replace('4', '6') }));
        Assert.Equal("coin 7", Pack);
        Assert.Null(Do(new { act = "use", own = false, place = 0, key = Key(false, 0), verb, words }));
        Assert.Equal("apple 4, coin 7", Pack);
    }

    /// <summary>There is enough for a second time, so only the press can tell.</summary>
    [Fact]
    public void One_press_that_arrives_twice_is_done_once()
    {
        Open();
        Do(new { act = "choose", own = false, place = 0, key = Key(false, 0) });
        Do(new { act = "more", many = -4 });
        Assert.Null(Do(Take(7)));
        Assert.Equal("apple 2, coin 7", Pack);
        Do(new { act = "choose", own = false, place = 0, key = Key(false, 0) });
        Do(new { act = "more", many = -2 });
        Assert.Null(Do(Take(7)));
        Assert.Equal("apple 2, coin 7", Pack);
        Assert.Null(Do(Take(8)));
        Assert.Equal("apple 4, coin 7", Pack);

        object Take(long press) => new { act = "use", own = false, place = 0, key = Key(false, 0), verb = Search.Offered[0].Verb.Name, words = Search.Says(0), press };
    }

    [Fact]
    public void Other_input_is_left_to_the_game_and_a_request_nobody_knows_is_an_error()
    {
        Assert.False(page.Do(Search, Asks(new { act = "close" }, "something.else"), out _));
        Open();
        Assert.Throws<JsonException>(() => Do(new { act = "juggle", own = false, place = 0, key = Key(false, 0) }));
    }

    [Fact]
    public void Back_puts_down_what_is_carried_first_and_closes_on_the_next_press()
    {
        Open();
        Assert.Null(Search.PickUp(half: true));
        Assert.NotNull(Search.Carried);
        Assert.Null(Do(new { act = "back" }));
        Assert.Null(Search.Carried);
        Assert.True(Search.IsOpen);
        Assert.Null(Do(new { act = "back" }));
        Assert.False(Search.IsOpen);
    }

    private string Key(bool own, int place) => (own ? Search.Mine : Search.Open).Places[place]!.Value.Lot.Key;
}
