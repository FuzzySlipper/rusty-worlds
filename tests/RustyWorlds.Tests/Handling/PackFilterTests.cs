using System.Text;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Handling;

/// <summary>Looking for one kind of things in the pack, how full it is, and opening it from a game's own menu.</summary>
public sealed class PackFilterTests : IPackWords
{
    private static readonly PackFilter[] kinds = [new("Food", static lot => lot.Item == Larder.Apple.Id), new("Lights", static lot => lot.Item == Larder.Torch.Id)];
    private Cottage game = null!;
    private readonly PackPage page;
    private (double, double)? load;

    public PackFilterTests()
    {
        page = new(this);
        Begin(keeps: false, kinds);
    }

    private void Begin(bool keeps, IReadOnlyList<PackFilter> filters)
    {
        game = new Cottage(filters: filters, keepsFilter: keeps);
        Larder.Pack pack = game.Larder.PackFor(game.Player, 100, 6, new PackLayout(3));
        game.Larder.Put(pack, Larder.Apple, 3);
        game.Larder.Put(pack, Larder.Torch, 2);
    }

    string IPackWords.Title(Search search, bool own) => "You carry";
    (double Has, double Most)? IPackWords.Load(Search search, bool own) => load;

    private Search Search => game.Search;
    private string Faded => string.Join(", ", Search.Mine.Places.Where(line => line is SearchLine there && Search.Fades(there.Lot)).Select(line => line!.Value.Name));

    private Refusal? Do(object data, Search? search = null)
    {
        Assert.True(page.Do(search ?? Search, new ProductInputEvent
        {
            Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes("worlds.pack"),
            PayloadContract = Encoding.UTF8.GetBytes("worlds.pack.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
        }, out Refusal? refused));
        return refused;
    }

    [Fact]
    public void One_kind_after_the_other_is_looked_for_and_nothing_moves()
    {
        Assert.Null(Search.ShowPack());
        Assert.Equal((-1, ""), (Search.Filter, Faded));
        string?[] lay = [.. Search.Mine.Places.Select(line => line?.Name)];
        Search.NextFilter();
        Assert.Equal((0, "torch"), (Search.Filter, Faded));
        Search.NextFilter();
        Assert.Equal((1, "apple"), (Search.Filter, Faded));
        Assert.Equal(lay, Search.Mine.Places.Select(line => line?.Name));
        // What has faded can be picked up and put down as before.
        Search.Choose(ofOwn: true, 0);
        Assert.Null(Search.PickUp());
        Search.Choose(ofOwn: true, 4);
        Assert.Null(Search.PutDown());
        Assert.Equal("apple", Search.Mine.Places[4]?.Name);
        Search.NextFilter();
        Assert.Equal((-1, ""), (Search.Filter, Faded));
        Search.NextFilter(-1);
        Assert.Equal(1, Search.Filter);
        Assert.Throws<ArgumentOutOfRangeException>(() => Search.Filter = 2);
    }

    [Theory]
    [InlineData(false, -1)]
    [InlineData(true, 1)]
    public void It_is_off_when_the_pack_is_opened_unless_the_game_keeps_it(bool keeps, int then)
    {
        Begin(keeps, kinds);
        Assert.Null(Search.ShowPack());
        Search.Filter = 1;
        Search.Close();
        Assert.Null(Search.ShowPack());
        Assert.Equal(then, Search.Filter);
    }

    [Fact]
    public void Without_kinds_there_is_nothing_to_look_for()
    {
        Begin(keeps: false, []);
        Assert.Null(Search.ShowPack());
        Search.NextFilter();
        Assert.Equal((-1, ""), (Search.Filter, Faded));
        Assert.Null(Do(new { act = "filter", filter = 0 }));
        Assert.Equal(-1, Search.Filter);
    }

    [Fact]
    public void The_page_is_told_of_them_and_a_menu_opens_it_with_its_tab()
    {
        // Before anything is open the only thing it hears is to open it. In a scene without anything to carry there is nothing to open.
        Assert.Null(Do(new { act = "filter", filter = 0 }));
        Assert.False(Search.IsOpen);
        Assert.True(page.Do(null, default(ProductInputEvent) with { Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = "worlds.pack"u8.ToArray(), PayloadContract = "worlds.pack.v1"u8.ToArray(), PayloadData = "{\"act\":\"open\"}"u8.ToArray() }, out Refusal? none));
        Assert.Null(none);
        Assert.Null(Do(new { act = "open" }));
        Assert.True(Search.IsOpen);
        // Opened a second time it stays as it is.
        Search.Choose(ofOwn: true, 1);
        Assert.Null(Do(new { act = "open" }));
        Assert.Equal(1, Search.Chosen);
        Assert.Null(Do(new { act = "filter", filter = 1 }));
        Assert.Equal(1, Search.Filter);
        load = (7, 24);
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using UiStream stream = engine.Ui.OpenStream(new UiStreamRequest("test", "test.pack"));
            UiValueBuilder values = new();
            Assert.True(new UiProjectionPublisher(engine.Ui, stream).Publish(values, page.Write(values, Search)));
            string told = Encoding.UTF8.GetString(values.Utf8);
            foreach (string word in (string[])["Food", "Lights", "faded", "most"]) Assert.Contains(word, told);
        });
        Assert.Null(Do(new { act = "close" }));
        Assert.False(Search.IsOpen);
    }
}
