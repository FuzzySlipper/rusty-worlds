using System.Numerics;
using System.Text;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Commands;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Tests.Handling;
using Asked = RustyWorlds.Playing.Asked;

namespace RustyWorlds.Tests.Commands;

/// <summary>
/// Unified radial (<see cref="Radial"/>, <see cref="CommandRing"/>, <see cref="CommandsPage"/>):
/// declared-order fixed places, single-entry heading promotion, More at slot 7, verb-table uses,
/// hold-point-let-go with minded protection, Choices + Much amount rings, inline Number… picker, and open-question prompts.
/// </summary>
public sealed class RadialTests
{
    private static readonly Vector2 Up = new(0, 1), Right = new(1, 0), Down = new(0, -1), Left = new(-1, 0);

    private static ProductInputEvent Asks(object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes("worlds.commands"),
        PayloadContract = Encoding.UTF8.GetBytes("worlds.commands.v1"),
        PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
    };

    [Fact]
    public void Places_depend_only_on_declaration_and_inapplicable_entries_stay_empty_without_shifting_neighbours()
    {
        Cottage cottage = new();
        Actions actions = cottage.Actions;
        bool canHalt = false, canGo = true;
        actions.Add(new("watch", "Watch.", _ => { }) { Radial = new("Wagon", Place: 0, Words: "Watch") });
        actions.Add(new("halt", "Halt.", _ => { }) { Radial = new("Wagon", Place: 1, Words: "Halt") { When = _ => canHalt } });
        actions.Add(new("go", "Go.", _ => { }) { Radial = new("Wagon", Place: 2, Words: "Go") { When = _ => canGo } });
        // Heading with a single declared entry promotes the entry itself, even when its When flips false!
        bool canWave = false;
        actions.Add(new("wave", "Wave.", _ => { }) { Radial = new("Solo", Words: "Wave") { When = _ => canWave } });

        Ring root = Radial.OfActions("Commands", actions);
        // "Wagon" (slot 0) has 3 declared actions -> sub-ring; "Solo" (slot 1) has 1 declared action whose When is false -> empty slot 1!
        Assert.Equal(["Wagon", null], root.Lines.Select(one => one?.Words));
        Ring wagon = root.Lines[0]!.Opens!;

        // Inside "Wagon": Halt (slot 1) is empty, Go stays at slot 2!
        Assert.Equal(["Watch", null, "Go"], wagon.Lines.Select(one => one?.Words));

        // Flip Halt on and Go off: Watch stays at 0, Halt fills 1, Go leaves 2 empty.
        canHalt = true;
        canGo = false;
        Assert.Equal(["Watch", "Halt", null], wagon.Lines.Select(one => one?.Words));

        // Flip Solo on: promoted directly into its reserved slot 1 without shifting Wagon at slot 0!
        canWave = true;
        Assert.Equal(["Wagon", "Wave"], root.Lines.Select(one => one?.Words));
        Assert.Null(root.Lines[1]!.Opens);
        Assert.Equal(new Asked("wave"), root.Lines[1]!.Asks);
    }

    [Fact]
    public void More_stands_at_the_eighth_place_when_more_than_eight_entries_are_declared()
    {
        bool nineVisible = false;
        RadialSlot[] declared =
        [
            .. Enumerable.Range(0, 9).Select(i => new RadialSlot(null, () => i == 8 && !nineVisible ? null : new RingLine($"Item {i + 1}", new($"act-{i + 1}")))),
        ];
        Ring ring = Radial.Paged("Many", declared);

        // Even while item 9 is currently inactive, 9 were declared -> More stands at slot 7 (8th place) from the start!
        Assert.Equal(8, ring.Lines.Count);
        Assert.Equal(["Item 1", "Item 2", "Item 3", "Item 4", "Item 5", "Item 6", "Item 7", "More"], ring.Lines.Select(one => one?.Words));
        Ring more = ring.Lines[7]!.Opens!;
        Assert.Equal(["Item 8", null], more.Lines.Select(one => one?.Words));

        // When item 9 becomes active, it fills slot 1 of More without shifting anything on page 1 or page 2.
        nineVisible = true;
        Assert.Equal(["Item 8", "Item 9"], more.Lines.Select(one => one?.Words));

        // Exactly eight declared entries fit on one ring with no More.
        Ring exactEight = Radial.Paged("Eight", declared[..8]);
        Assert.Equal(8, exactEight.Lines.Count);
        Assert.Equal("Item 8", exactEight.Lines[7]!.Words);
        Assert.Null(exactEight.Lines[7]!.Opens);
    }

    [Fact]
    public void Choices_and_Much_build_amount_rings_omitting_duplicates_starting_Number_at_half_and_stepping_back()
    {
        List<Asked> asked = [];
        double available = 14;
        bool minded = false;
        Cottage cottage = new();
        Actions actions = cottage.Actions;
        actions.Add(new("take", "Take sacks.", a => asked.Add(a))
        {
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = () => ["grain", "all"],
            Much = new("how many", 1) { Available = c => c == "grain" ? available : null },
            Minded = _ => minded,
            Radial = new("Cargo"),
        });

        Ring root = Radial.OfActions("Commands", actions);
        CommandRing ring = new(root, a => actions.Ask(a), a => actions.WouldRefuse(a));

        // Single declared entry under "Cargo" promotes directly to "Cargo" opening choices ("Grain", "All").
        ring.Open();
        Assert.Equal("Cargo", ring.Shown()[0]!.Value.Words);
        Assert.Null(ring.StartConfirm(0));
        Assert.Equal("Cargo", ring.Title);
        Assert.Equal(["Grain", "All"], ring.Shown().Select(one => one?.Words));
        // "Grain" opens Amounts; "All" runs directly.
        Assert.True(ring.Shown()[0]!.Value.Opens);
        Assert.False(ring.Shown()[1]!.Value.Opens);

        // With 14 available: 1, Half (7), All (14), Number… (starts at 7).
        Assert.Null(ring.StartConfirm(0));
        Assert.Equal("Take grain", ring.Title);
        Assert.Equal(["1", "Half (7)", "All (14)", "Number…"], ring.Shown().Select(one => one?.Words));

        // With 2 available: half of 2 is 1 (duplicates slot 0) -> slot 1 stays null/empty!
        available = 2;
        Assert.Equal(["1", null, "All (2)", "Number…"], ring.Shown().Select(one => one?.Words));

        // With 3 available: floor(3/2) is 1 -> slot 1 stays empty, All (3) at slot 2!
        available = 3;
        Assert.Equal(["1", null, "All (3)", "Number…"], ring.Shown().Select(one => one?.Words));

        // Back to 14 -> open Number… (slot 3): starts at half (7), steps, and Back returns to Amounts first!
        available = 14;
        Assert.Null(ring.StartConfirm(3));
        Assert.NotNull(ring.Picking);
        Assert.Equal(7, ring.Picking!.Value);
        ring.StepNumber(-1);
        Assert.Equal(6, ring.Picking!.Value);
        // Escape / B steps back to the Amounts ring first (not closing the radial).
        ring.Back();
        Assert.Null(ring.Picking);
        Assert.True(ring.IsOpen);
        Assert.Equal("Take grain", ring.Title);
        Assert.Equal(["1", "Half (7)", "All (14)", "Number…"], ring.Shown().Select(one => one?.Words));

        // Re-open Number… with minded = true: tap refuses with HoldForIt; holding executes!
        minded = true;
        Assert.Null(ring.StartConfirm(3));
        ring.StepNumber(-1); // 6
        Assert.Equal(ring.HoldForIt, ring.ConfirmNumber(held: false)?.Why);
        Assert.Empty(asked);
        Assert.Null(ring.StartConfirm());
        Assert.Null(ring.StepConfirm(.2f));
        Assert.Equal(ring.HoldForIt, ring.EndConfirm()?.Why);
        Assert.Empty(asked);
        Assert.Null(ring.StartConfirm());
        Assert.Null(ring.StepConfirm(.4f));
        Assert.Equal([new Asked("take", "grain", 6)], asked);
        Assert.False(ring.IsOpen);

        // When only 1 is available, picking Grain executes take grain 1 directly without an Amount sub-ring.
        asked.Clear();
        available = 1;
        minded = false;
        ring.Open();
        Assert.Null(ring.StartConfirm(0)); // Cargo
        Assert.False(ring.Shown()[0]!.Value.Opens);
        Assert.Null(ring.StartConfirm(0)); // Grain -> take grain 1 directly
        Assert.Equal([new Asked("take", "grain", 1)], asked);
    }

    [Fact]
    public void Thing_uses_follow_the_verb_table_and_hold_point_let_go_never_executes_minded()
    {
        Cottage game = new();
        game.Add("crate", new Vector3(0, 0, -1), new Tells(Tells.One("talk"), Tells.One("search"), Tells.One("pilfer"), Tells.One("kick")));
        game.Arranged = (_, uses) =>
        {
            for (int i = 0; i < uses.Count; i++)
                if (uses[i].Verb.Name == "pilfer") uses[i] = uses[i] with { Words = "Pilfer", Minded = true };
        };
        game.At(new Vector3(0, .5f, -1));
        for (int i = 0; i < 30; i++) game.Key.Update(true, Cottage.Seconds);
        Assert.Equal("crate", game.Key.Showing);

        Dictionary<string, int> table = new(StringComparer.Ordinal) { ["talk"] = 0, ["search"] = 1, ["pilfer"] = 6 };
        Ring useRing = Radial.OfUses("Crate", game.Key, out int? defaultSlot, table, (about, verb) => game.Actions.WouldRefuse(new(verb, about)));
        Assert.Equal(0, defaultSlot);
        // Talk at 0, Search at 1, unlisted "kick" takes first free slot (2), Pilfer at 6!
        IReadOnlyList<RingLine?> lines = useRing.Lines;
        Assert.Equal(8, lines.Count);
        Assert.Equal("talk", lines[0]?.Words);
        Assert.Equal("search", lines[1]?.Words);
        Assert.Equal("kick", lines[2]?.Words);
        Assert.Null(lines[3]);
        Assert.Equal("Pilfer", lines[6]?.Words);
        Assert.True(lines[6]?.Minded);

        CommandRing ring = new(new Ring("Commands", new RingLine("Pack", new("pack"))), a => game.Ask(a), a => game.Actions.WouldRefuse(a));

        // Hold E -> open transient ring -> point at minded Pilfer (slot 6) -> let go: NEVER executes on release!
        ring.Open(useRing, held: true, defaultSlot: defaultSlot, onClose: game.Key.Close);
        Assert.True(ring.Point(6, "Pilfer"));
        Assert.Equal(ring.HoldForIt, ring.LetGo()?.Why);
        Assert.True(ring.IsOpen);
        Assert.Equal("crate", game.Key.Showing);
        Assert.Empty(game.Told);

        // Hold on Pilfer completes it!
        Assert.Null(ring.StartConfirm(6));
        Assert.Equal(6, ring.HoldingLine);
        Assert.Null(ring.StepConfirm(.4f));
        Assert.False(ring.IsOpen);
        Assert.Null(game.Key.Showing);
        Assert.Equal(["player pilfer crate: Done"], game.Told);

        // Hold E -> point at non-minded Search (slot 1) -> let go: executes in one movement!
        game.Told.Clear();
        game.Key.LetGo();
        game.At(new Vector3(0, .5f, -1));
        for (int i = 0; i < 30; i++) game.Key.Update(true, Cottage.Seconds);
        useRing = Radial.OfUses("Crate", game.Key, out defaultSlot, table, (about, verb) => game.Actions.WouldRefuse(new(verb, about)));
        ring.Open(useRing, held: true, defaultSlot: defaultSlot, onClose: game.Key.Close);
        Assert.True(ring.Point(1, "search"));
        Assert.Null(ring.LetGo());
        Assert.False(ring.IsOpen);
        Assert.Equal(["player search crate: Done"], game.Told);

        // Hold E -> let go WITHOUT pointing -> stays open on defaultSlot (0)!
        game.Told.Clear();
        game.Key.LetGo();
        game.At(new Vector3(0, .5f, -1));
        for (int i = 0; i < 30; i++) game.Key.Update(true, Cottage.Seconds);
        useRing = Radial.OfUses("Crate", game.Key, out defaultSlot, table, (about, verb) => game.Actions.WouldRefuse(new(verb, about)));
        ring.Open(useRing, held: true, defaultSlot: defaultSlot, onClose: game.Key.Close);
        Assert.Null(ring.LetGo());
        Assert.True(ring.IsOpen);
        Assert.Equal(0, ring.Pointed);
        ring.Close();
        Assert.Null(game.Key.Showing);
    }

    [Fact]
    public void Prompt_opens_radial_straight_onto_waiting_heading_and_CommandsPage_handles_minded_and_number_picker()
    {
        List<Asked> did = [];
        bool offerOpen = true;
        Cottage cottage = new();
        Actions actions = cottage.Actions;
        actions.Add(new("meeting", "Road meeting.", a => did.Add(a))
        {
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = () => ["meet", "pass", "watch"],
            Radial = new("Meeting")
            {
                When = a => a.To is null || (offerOpen ? a.To is "meet" or "pass" : a.To == "watch"),
                ChoiceWords = c => c == "meet" ? "Meet it" : Radial.Humanize(c),
            },
        });
        actions.Add(new("take", "Take sacks.", a => did.Add(a))
        {
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = () => ["grain"],
            Much = new("how many", 1) { Available = _ => 10 },
            Minded = _ => true,
            Radial = new("Cargo"),
        });

        Ring root = Radial.OfActions("Commands", actions);
        CommandRing ring = new(root, a => actions.Ask(a), a => actions.WouldRefuse(a))
        {
            Prompt = () => offerOpen ? new RadialPrompt("Meeting", "Meet the wagon or pass") : null,
        };

        // Pressing radial key while prompt is active jumps straight onto "Meeting" with "Meet it" and "Pass".
        ring.Press();
        Assert.Equal("Meeting", ring.Title);
        Assert.True(ring.HasBack);
        Assert.Equal(["Meet it", "Pass", null], ring.Shown().Select(one => one?.Words));
        // Hold Q, point Up (slot 0 = Meet it), let go -> executes immediately!
        ring.Point(Up);
        Assert.Null(ring.LetGo());
        Assert.Equal([new Asked("meeting", "meet")], did);

        // CommandsPage: rule 9 mismatch, minded hold, and inline number picker intents.
        offerOpen = false;
        did.Clear();
        ring.Open();
        Assert.Equal("Commands", ring.Title);
        CommandsPage page = new();
        UiValueBuilder values = new();
        page.Write(values, ring);
        string text = Encoding.UTF8.GetString(values.Utf8);
        Assert.Contains("label", text);
        Assert.Contains("Cargo", text);
        Assert.Contains("minded", text);

        // Navigate Commands -> Cargo (slot 1) -> Grain (slot 0) -> Number… (slot 3).
        Assert.True(page.Do(ring, null, Asks(new { act = "choose", line = 1, words = "Cargo" }), out Refusal? refused));
        Assert.Null(refused);
        Assert.True(page.Do(ring, null, Asks(new { act = "choose", line = 0, words = "Grain" }), out refused));
        Assert.Null(refused);
        // Rule-9 mismatch refused.
        Assert.True(page.Do(ring, null, Asks(new { act = "choose", line = 1, words = "Wrong" }), out refused));
        Assert.Equal(RefusalKind.Changed, refused?.Kind);
        // Minded slice refuses held=false.
        Assert.True(page.Do(ring, null, Asks(new { act = "choose", line = 1, words = "Half (5)", held = false }), out refused));
        Assert.Equal(ring.HoldForIt, refused?.Why);
        // Open Number… (starts at half = 5), step +2 -> 7, refuse unheld confirm, succeed on held=true!
        Assert.True(page.Do(ring, null, Asks(new { act = "choose", line = 3, words = "Number…" }), out refused));
        Assert.Null(refused);
        Assert.Equal(5, ring.Picking!.Value);
        values.Clear();
        page.Write(values, ring);
        string numText = Encoding.UTF8.GetString(values.Utf8);
        Assert.Contains("how many", numText);
        Assert.Contains("Take grain", numText);
        Assert.True(page.Do(ring, null, Asks(new { act = "number-step", step = 2 }), out refused));
        Assert.Null(refused);
        Assert.Equal(7, ring.Picking!.Value);
        Assert.True(page.Do(ring, null, Asks(new { act = "number-confirm", value = 7, held = false }), out refused));
        Assert.Equal(ring.HoldForIt, refused?.Why);
        Assert.True(page.Do(ring, null, Asks(new { act = "number-confirm", value = 7, held = true }), out refused));
        Assert.Null(refused);
        Assert.Equal([new Asked("take", "grain", 7)], did);
    }
}
