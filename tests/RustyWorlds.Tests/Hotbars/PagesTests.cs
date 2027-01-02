using System.Text;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Commands;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Hotbars;

/// <summary>What the pages of the hotbar and of the ring are told, and what comes of what the player does there with the pointer.</summary>
public sealed class PagesTests
{
    private static readonly Asked Rest = new("rest", Much: 6), Pack = new("pack");
    private readonly List<string> did = [];
    private readonly Hotbar bar, own;
    private readonly Arranging arranging;
    private readonly CommandRing ring;
    private readonly HotbarPage hotbars = new();
    private readonly CommandsPage commands = new();

    public PagesTests()
    {
        bar = new(4, Do, WouldRefuse);
        own = new(3, Do, WouldRefuse);
        arranging = new(new("the hotbar", bar), new("your own commands", own));
        ring = new(new("Commands", new RingLine("Your pack", Pack), new RingLine("Rest six hours", Rest), null), Do, WouldRefuse);

        void Do(Asked asked) => did.Add($"{asked}");
        static Refusal? WouldRefuse(Asked asked) => asked.Do == "rest" ? new(RefusalKind.AgainstTheRules, "Not here.") : null;
    }

    private static ProductInputEvent Asks(string page, object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes($"worlds.{page}"),
        PayloadContract = Encoding.UTF8.GetBytes($"worlds.{page}.v1"), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
    };

    private string? OnHotbar(object data)
    {
        Assert.True(hotbars.Do(arranging, Asks("hotbar", data), out Refusal? refused));
        return refused?.Why;
    }

    private string? OnRing(object data)
    {
        Assert.True(commands.Do(ring, arranging, Asks("commands", data), out Refusal? refused));
        return refused?.Why;
    }

    [Fact]
    public void The_Engine_takes_what_both_pages_are_told()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using UiStream stream = engine.Ui.OpenStream(new UiStreamRequest("test", "test.quick"));
            UiProjectionPublisher publisher = new(engine.Ui, stream);
            Assert.DoesNotContain("Commands", Publish(shows: false));
            Assert.Contains("your own commands", Publish(shows: true));
            ring.Open();
            ring.Point(1, "Rest six hours");
            bar.Put(1, Pack);
            string text = Publish(shows: true);
            foreach (string told in (string[])["Commands", "Your pack", "Not here.", "place 4 of row 1", "pack", "KeyQ"]) Assert.Contains(told, text);

            string Publish(bool shows)
            {
                UiValueBuilder values = new();
                uint both = values.Object(("commands", commands.Write(values, ring, opens: [PointerButton.Back, PointerButton.None], openKeys: ["KeyQ"])), ("filling", hotbars.Write(values, arranging, shows, (row, place) => $"place {place} of row {row + 1}")));
                Assert.True(publisher.Publish(values, both));
                return Encoding.UTF8.GetString(values.Utf8);
            }
        });
    }

    /// <summary>The same request lies on both rows, and only the one they have picked up is said to be in their hand.</summary>
    [Fact]
    public void Of_two_places_with_the_same_request_one_is_carried()
    {
        bar.Put(1, Pack);
        own.Put(2, Pack);
        Assert.Equal(0, Yes());
        Assert.Null(OnHotbar(new { act = "pick", row = 1, place = 2, key = arranging.KeyOf(1, 2) }));
        // That it is open, and the one place.
        Assert.Equal(2, Yes());

        int Yes()
        {
            UiValueBuilder values = new();
            hotbars.Write(values, arranging, true, (_, _) => "");
            // Each field stands there twice, as a value and under its name.
            return values.Nodes.ToArray().Count(node => node.Kind == StructuredValueKind.Bool && node.BoolValue == 1) / 2;
        }
    }

    /// <summary>A request has the picture that the game names for it, and it goes along in their hand, whichever row it came from.</summary>
    [Fact]
    public void What_lies_on_a_place_has_its_picture_and_so_has_what_they_carry()
    {
        Arranging pictured = new(new("the hotbar", bar), new("your own commands", own)) { Picture = static (asked, _) => asked == Rest ? "pictures/bed.svg" : null };
        bar.Put(1, Pack);
        Assert.Equal(0, Pictures());
        own.Put(2, Rest);
        Assert.Equal(1, Pictures());
        pictured.Open();
        pictured.Go(0, 1);
        pictured.Go(1, 0);
        Assert.Null(pictured.PickUp());
        // On its place and in their hand.
        Assert.Equal(2, Pictures());
        pictured.LetGo();
        pictured.Take(Pack);
        Assert.Equal(1, Pictures());

        int Pictures()
        {
            UiValueBuilder values = new();
            hotbars.Write(values, pictured, true, (_, _) => "");
            return Encoding.UTF8.GetString(values.Utf8).Split("product-content/pictures/bed.svg").Length - 1;
        }
    }

    /// <summary>Whoever goes along the rows, or through a pack over which they stand, has the page told of the place and not of what lies there, until that changes.</summary>
    [Fact]
    public void A_step_along_the_rows_sends_none_of_what_lies_there()
    {
        Arranging pictured = new(new("the hotbar", bar), new("your own commands", own)) { Picture = static (asked, _) => asked == Rest ? "pictures/bed.svg" : null };
        bar.Put(1, Rest);
        pictured.Open();
        // Until the page has said that it has it, it is sent again.
        Assert.Contains("bed.svg", Write());
        Assert.Contains("bed.svg", Write());
        Has(1);
        for (int step = 0; step < 5; step++)
        {
            pictured.Go(1, 0);
            string line = Write();
            Assert.DoesNotContain("bed.svg", line);
            Assert.DoesNotContain("your own commands", line);
        }
        pictured.Go(-1, 0);
        // Picked up it is in their hand too, and that is sent once.
        Assert.Null(pictured.PickUp());
        Assert.Contains("bed.svg", Write());
        Has(2);
        pictured.Go(1, 0);
        Assert.DoesNotContain("bed.svg", Write());
        Assert.Null(pictured.PutDown());
        Assert.Contains("bed.svg", Write());
        // What it had before doesn't count for that.
        Has(2);
        Assert.Contains("bed.svg", Write());
        Has(3);
        Assert.DoesNotContain("bed.svg", Write());
        // Another page has come, or this one was loaded again, or it was closed in between.
        Assert.False(hotbars.Do(pictured, Asks("hotbar", new { act = "want" }), out _));
        Assert.Contains("bed.svg", Write());
        Has(3);
        Assert.DoesNotContain("bed.svg", Write());
        pictured.Close();
        Assert.DoesNotContain("bed.svg", Write(shows: false));
        Assert.Contains("bed.svg", Write());

        void Has(int revision) => Assert.False(hotbars.Do(pictured, Asks("hotbar", new { act = "have", revision }), out _));
        string Write(bool shows = true)
        {
            UiValueBuilder values = new();
            hotbars.Write(values, pictured, shows, (_, _) => "");
            return Encoding.UTF8.GetString(values.Utf8);
        }
    }

    /// <summary>The page says what it showed. When something else lies there by now nothing is done, and it says so.</summary>
    [Fact]
    public void A_click_on_what_has_changed_since_does_nothing()
    {
        bar.Put(1, Pack);
        string saw = arranging.KeyOf(0, 1)!;
        bar.Put(1, Rest);
        foreach (string act in (string[])["choose", "pick", "empty"]) Assert.NotNull(OnHotbar(new { act, row = 0, place = 1, key = saw }));
        Assert.NotNull(OnHotbar(new { act = "choose", row = 0, place = 9, key = (string?)null }));
        Assert.Equal((Rest, null), (bar[1], arranging.Carried));
        ring.Open();
        Assert.Equal("It isn't there any more.", OnRing(new { act = "choose", line = 0, words = "Something else" }));
        Assert.Equal("It isn't there any more.", OnRing(new { act = "point", line = 7, words = (string?)null }));
        Assert.Empty(did);
    }

    [Fact]
    public void A_place_is_picked_up_put_down_and_emptied()
    {
        bar.Put(1, Pack);
        string pack = arranging.KeyOf(0, 1)!;
        Assert.Null(OnHotbar(new { act = "pick", row = 0, place = 1, key = pack }));
        Assert.Null(OnHotbar(new { act = "put", row = 1, place = 2, key = (string?)null, carries = pack }));
        Assert.Equal((null, Pack), (bar[1], own[2]));
        Assert.Null(OnHotbar(new { act = "empty", row = 1, place = 2, key = arranging.KeyOf(1, 2) }));
        Assert.Null(own[2]);
        Assert.Null(OnHotbar(new { act = "close" }));
        Assert.False(arranging.IsOpen);
    }

    /// <summary>What nothing is asked of any more is heard all the same, so that it isn't taken for a key of the game.</summary>
    [Fact]
    public void A_click_after_the_ring_has_closed_is_heard_and_does_nothing()
    {
        Assert.Null(OnRing(new { act = "choose", line = 0, words = "Your pack" }));
        Assert.True(commands.Do(null, null, Asks("commands", new { act = "back" }), out _));
        Assert.True(hotbars.Do(null, Asks("hotbar", new { act = "close" }), out _));
        Assert.False(commands.Do(ring, arranging, Asks("hotbar", new { act = "close" }), out _));
        Assert.Empty(did);
        // Held open, pointed at with the mouse, and let go: that is the page's to say.
        ring.Open(held: true);
        Assert.Null(OnRing(new { act = "point", line = 0, words = "Your pack" }));
        Assert.Null(OnRing(new { act = "let-go" }));
        Assert.Equal((false, "pack"), (ring.IsOpen, did.Single()));
        ring.Open();
        Assert.Null(OnRing(new { act = "take", line = 1, words = "Rest six hours" }));
        Assert.Equal((true, Rest), (arranging.IsOpen, arranging.Carried!.Asks));
        // Brought from the ring, back closes right away; opened on its own with a carried item, back puts it down first.
        Assert.Null(OnHotbar(new { act = "back" }));
        Assert.Equal((false, null), (arranging.IsOpen, arranging.Carried));
        bar.Put(1, Pack);
        arranging.Open();
        Assert.Null(arranging.PickUp());
        Assert.NotNull(arranging.Carried);
        Assert.Null(OnHotbar(new { act = "back" }));
        Assert.Equal((true, null), (arranging.IsOpen, arranging.Carried));
        Assert.Null(OnHotbar(new { act = "back" }));
        Assert.False(arranging.IsOpen);
    }
}
