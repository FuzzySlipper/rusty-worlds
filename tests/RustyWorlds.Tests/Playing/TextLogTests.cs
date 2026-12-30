using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rusty.Engine;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Playing;

/// <summary>The always-present lower-left text log and its presentation page without <c>--live-debug</c>.</summary>
public sealed class TextLogTests
{
    private static readonly ScriptHeading Heading = new("A yard in words", "Worlds 1", "ab12");

    private static ProductInputEvent Asks(object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes("worlds.words"),
        PayloadContract = Encoding.UTF8.GetBytes("worlds.words.v1"),
        PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
    };

    [Fact]
    public void Keeps_the_default_300_lines_and_evicts_older_ones_in_order()
    {
        TextLog log = new();
        Assert.Equal(300, log.Kept);
        for (int i = 1; i <= 350; i++)
            Assert.Equal(i, log.Add(TextKind.Happened, $"Line {i}."));

        Assert.Equal(300, log.Count);
        Assert.Equal(350, log.Last);
        IReadOnlyList<TextEntry> all = log.Read();
        Assert.Equal(51, all[0].Number);
        Assert.Equal("Line 51.", all[0].Text);
        Assert.Equal(350, all[^1].Number);

        List<TextEntry> slice = [];
        log.Since(347, slice);
        Assert.Equal([348L, 349L, 350L], slice.Select(one => one.Number));

        // Capped incremental read returns oldest unread entries first.
        slice.Clear();
        log.Since(0, slice, atMost: 2);
        Assert.Equal([51L, 52L], slice.Select(one => one.Number));
    }

    [Fact]
    public void Omits_developer_lines_by_default_and_lets_a_game_omit_or_include_any_kind()
    {
        TextLog log = new(20);
        Assert.False(log.Shows(TextKind.Developer));
        Assert.True(log.Shows(TextKind.Speech));
        Assert.Equal(0, log.Add(TextKind.Developer, "jump.to inn"));
        Assert.Equal(0, log.Count);

        log.Include(TextKind.Developer);
        Assert.True(log.Shows(TextKind.Developer));
        Assert.Equal(1, log.Add(TextKind.Developer, "jump.to inn"));

        log.Omit(TextKind.Notice);
        Assert.False(log.Shows(TextKind.Notice));
        Assert.Equal(1, log.Add(TextKind.Notice, "Hint."));
        Assert.Equal(2, log.Add(TextKind.Speech, "Good day.", speaker: "Baker"));
        Assert.Equal([(TextKind.Developer, (string?)null), (TextKind.Speech, "Baker")], log.Read().Select(one => (one.Kind, one.Speaker)));
    }

    [Fact]
    public void Clear_bumps_generation_and_Read_Restore_round_trips_for_saves()
    {
        TextLog log = new(10);
        int gen0 = log.Generation;
        log.Add(TextKind.Speech, "Hello.", speaker: "Clerk");
        log.Add(TextKind.Refusal, "Too far away.", wrong: true);
        IReadOnlyList<TextEntry> saved = log.Read();

        log.Clear();
        Assert.Equal(0, log.Count);
        Assert.True(log.Generation > gen0);

        int genAfterClear = log.Generation;
        log.Restore(saved);
        Assert.True(log.Generation > genAfterClear);
        Assert.Equal(2, log.Count);
        IReadOnlyList<TextEntry> after = log.Read();
        Assert.Equal("Clerk", after[0].Speaker);
        Assert.True(after[1].Wrong);
        Assert.Equal(3, log.Add(TextKind.Deed, "You nod."));
    }

    [Fact]
    public void WordsPage_streams_entries_and_runs_typing_and_suggestions_without_live_debug() => YardGame.Play(new(0, 0, 6), game =>
    {
        PlayConsole console = new(game, Heading, () => "start yard");
        TextLog log = new();
        WordsPage page = new();
        log.Add(TextKind.Notice, "Press ` for developer menu.");
        log.Add(TextKind.Speech, "Good day.", speaker: "Baker");

        string first = Write();
        Assert.Contains("Press ` for developer menu.", first);
        Assert.Contains("Good day.", first);
        Assert.Contains("Baker", first);

        // Acknowledging what the page has sends no entries on the next frame.
        Assert.False(page.Do(log, console, Asks(new { act = "have", generation = log.Generation, last = 2 })));
        string empty = Write();
        Assert.DoesNotContain("Good day.", empty);
        Assert.DoesNotContain("Press ` for developer menu.", empty);

        // Asking "want" replays kept entries from the beginning.
        Assert.False(page.Do(log, console, Asks(new { act = "want" })));
        Assert.Contains("Good day.", Write());
        page.Do(log, console, Asks(new { act = "have", generation = log.Generation, last = 2 }));

        // Opening, getting suggestions, typing, scrolling, and closing all work through intents alone.
        Assert.True(page.Do(log, console, Asks(new { act = "open" })));
        Assert.True(console.IsOpen);

        Assert.False(page.Do(log, console, Asks(new { act = "suggest", line = "lo", offerSeq = 5 })));
        Assert.Contains("look", Write());

        Assert.True(page.Do(log, console, Asks(new { act = "type", line = "look" })));
        console.Go(1, game.Step);
        string afterType = Write();
        Assert.Contains("typed", afterType);
        Assert.Contains("answer", afterType);

        page.Scroll(-4);
        UiValueBuilder scrollValues = new();
        page.Write(scrollValues, log, console);
        Assert.Contains(scrollValues.Nodes.ToArray(), node => node.Kind == StructuredValueKind.Number && node.NumberValue == -4);

        Assert.True(page.Do(log, console, Asks(new { act = "back" })));
        Assert.False(console.IsOpen);

        string Write()
        {
            UiValueBuilder values = new();
            page.Write(values, log, console);
            return Encoding.UTF8.GetString(values.Utf8);
        }
    });
}
