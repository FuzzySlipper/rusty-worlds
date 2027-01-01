using System.Numerics;
using System.Text;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Maps;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Maps;

/// <summary>What the pages of the compass and the map are told, and what comes of what the player does there.</summary>
public sealed class PagesTests
{
    private readonly Atlas atlas = new();
    private readonly MapBook book;
    private readonly MapView map;
    private readonly MapPage page = new() { TilesAtOnce = 2 };
    private readonly UiValueBuilder values = new();

    public PagesTests() => map = new(book = new(atlas));

    [Fact]
    public void What_is_drawn_is_sent_until_the_page_has_it_and_again_when_it_asks()
    {
        map.Open();
        Assert.Contains("meadow", Write());
        Assert.False(Do(new { act = "have", map = Atlas.Field, revision = 1 }));
        Assert.DoesNotContain("meadow", Write());
        // Another map has other shapes, and so has this one when it is changed.
        map.Other(1);
        Write();
        map.Other(1);
        Assert.Contains("meadow", Write());
        Do(new { act = "have", map = Atlas.Field, revision = 3 });
        Assert.DoesNotContain("meadow", Write());
        Do(new { act = "want", map = Atlas.Field });
        Assert.Contains("meadow", Write());
        map.Close();
        Assert.DoesNotContain("meadow", Write());
    }

    [Fact]
    public void Only_so_many_new_pieces_go_out_at_once()
    {
        SeenTile[] was = [.. Enumerable.Range(0, 3).Select(i => new SeenTile(new(i, 0, 0), new string("abc"[i], SeenMap.Side * SeenMap.Side)))];
        MapBook saved = new(atlas, new([], 0, new Dictionary<string, IReadOnlyList<SeenTile>> { [Atlas.Cellar] = was }));
        MapView view = new(saved);
        view.Open(Atlas.Cellar);
        string first = Write(view);
        Assert.True(first.Contains("aaa") && first.Contains("bbb") && !first.Contains("ccc"));
        Do(new { act = "have", map = Atlas.Cellar, revision = 1, seen = 2 }, view);
        string second = Write(view);
        Assert.True(!second.Contains("aaa") && second.Contains("ccc"));
        Do(new { act = "have", map = Atlas.Cellar, revision = 1, seen = 3 }, view);
        Assert.DoesNotContain("ccc", Write(view));
        // What a page says of another map is about nothing here.
        Do(new { act = "want", map = Atlas.Field }, view);
        Assert.DoesNotContain("ccc", Write(view));
    }

    [Fact]
    public void The_pointer_does_what_the_keys_do()
    {
        map.Open();
        Assert.True(Do(new { act = "point", map = Atlas.Field, id = "mill" }));
        Assert.Equal(("mill", Vector2.Zero), (map.Chosen?.Id, map.Centre));
        Do(new { act = "drag", map = Atlas.Field });
        Do(new { act = "dropped", map = Atlas.Field, x = 5.5, y = -3 });
        Assert.Equal(new Vector2(5.5f, -3), map.Centre);
        float across = map.Across;
        Do(new { act = "zoom", map = Atlas.Field, steps = 1, about = true, x = 5.5, y = -3 });
        Assert.True(map.Across < across);
        Assert.Equal(new Vector2(5.5f, -3), map.Centre);
        Do(new { act = "spot", map = Atlas.Field, x = 1, y = 2 });
        Do(new { act = "mark", map = Atlas.Field });
        Do(new { act = "mark", map = Atlas.Field, words = "Here" });
        Assert.Equal(new Vector3(1, 0, 2), Assert.Single(book.Marks).At);
        // It was meant for a map that isn't open any more.
        Do(new { act = "spot", map = Atlas.Cellar, x = 9, y = 9 });
        Assert.Equal(new Vector2(1, 2), map.Cross);
        Do(new { act = "close", map = Atlas.Field });
        Assert.False(map.IsOpen);
        Assert.Throws<JsonException>(() => { map.Open(); Do(new { act = "burn", map = Atlas.Field }); });
    }

    /// <summary>A fix that must not be lost, up to the page.</summary>
    [Fact]
    public void Turning_the_head_uses_no_new_memory_on_the_page_either() => Memory.None(() =>
    {
        Atlas freshAtlas = new();
        MapBook freshBook = new(freshAtlas);
        freshBook.Add(Atlas.Field, new(5, 0, 5), "Mushrooms");
        Compass compass = new(freshBook);
        CompassPage compassPage = new();
        UiValueBuilder freshValues = new();
        for (int i = 0; i < 8; i++) Turn(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 300; i++) Turn(i);
        long used = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Contains("Mushrooms, 7 m, south-east", Encoding.UTF8.GetString(freshValues.Utf8));
        return used;

        void Turn(int i)
        {
            freshAtlas.Here = freshAtlas.Here with { Yaw = i * .02f };
            compass.Look();
            freshValues.Clear();
            compassPage.Write(freshValues, compass);
        }
    });

    private string Write(MapView? view = null)
    {
        values.Clear();
        (view ?? map).Look();
        page.Write(values, view ?? map);
        return Encoding.UTF8.GetString(values.Utf8);
    }

    private bool Do(object data, MapView? view = null) => page.Do(view ?? map, new ProductInputEvent
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes("worlds.map"),
        PayloadContract = Encoding.UTF8.GetBytes("worlds.map.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
    }, out Refusal? _);
}
