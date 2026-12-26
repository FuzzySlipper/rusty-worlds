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
        Assert.Null(Do(new { act = "put", own = true, place = 4, key = (string?)null }));
        Assert.Equal((null, "apple", 4), (Search.Carried, Search.Mine.Places[4]?.Name, Search.Chosen));
        Assert.Null(Do(new { act = "pick", own = true, place = 4, key = Key(true, 4), half = true }));
        // Beside everything nothing comes of it.
        Assert.Null(Do(new { act = "let-go" }));
        Assert.Equal((null, "apple 6, coin 7"), (Search.Carried, Pack));
        Assert.Null(Do(new { act = "pick", own = true, place = 4, key = Key(true, 4), half = true }));
        Assert.Null(Do(new { act = "put", own = false, place = 0, key = Key(false, 0) }));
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

    [Fact]
    public void Other_input_is_left_to_the_game_and_a_request_nobody_knows_is_an_error()
    {
        Assert.False(page.Do(Search, Asks(new { act = "close" }, "something.else"), out _));
        Open();
        Assert.Throws<JsonException>(() => Do(new { act = "juggle", own = false, place = 0, key = Key(false, 0) }));
    }

    private string Key(bool own, int place) => (own ? Search.Mine : Search.Open).Places[place]!.Value.Lot.Key;
}
