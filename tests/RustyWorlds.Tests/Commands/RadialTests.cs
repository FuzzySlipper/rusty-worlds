using System.Numerics;
using System.Text;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Containers;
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

    private sealed class SimpleOwners(Dictionary<ActorId, string> names) : IOwnerRules
    {
        public Owner Around(string thing, in Spot began) => Owner.Nobody;
        public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.No;
        public bool IsOf(ActorId who, string group) => false;
        public Owner? After(in Owner gone) => Owner.Nobody;
        public string Says(in Owner owner) => owner.Person is ActorId who && names.TryGetValue(who, out string? name) ? $"{name}'s" : owner.ToString();
    }

    [Fact]
    public void Radial_take_merges_only_when_owner_marks_and_condition_all_match()
    {
        Dictionary<ActorId, string> ownerNames = [];
        Cottage cottage = new(owners: new SimpleOwners(ownerNames));
        cottage.Larder.PackFor(cottage.Player, carries: 100);
        ActorId mara = cottage.Put("keeper", new(4, 0, 0), "Mara");
        ownerNames[mara] = "Mara";
        Dictionary<string, int> places = new() { ["search"] = 1, ["take"] = 3 };

        CommandRing OpenTake(string targetId, Vector3 lookAt)
        {
            cottage.Key.Close();
            cottage.Key.Update(false, 0.05f);
            Assert.Equal(targetId, cottage.At(lookAt));
            cottage.Key.Update(true, 0.05f);
            cottage.Key.Update(true, 0.5f);
            Ring usesRing = Radial.OfUses("Target", cottage.Key, out _, places, search: cottage.Search);
            CommandRing radial = new(usesRing, a => cottage.Ask(a), a => cottage.Actions.WouldRefuse(a));
            radial.Open(usesRing);
            Assert.Equal("Take", radial.Shown()[3]?.Words);
            Assert.True(radial.Point(3, "Take"));
            Assert.Null(radial.Choose());
            return radial;
        }

        // 1. Chest with 10+10 identical free apples AND 10 of Mara's apples:
        //    only the two identical free stacks merge (20); Mara's 10 stay separate with Minded=true.
        HoldsThings mixed = new(cottage.Contents)
        {
            Look = Larder.Look,
            IsList = true,
            Fills = filling =>
            {
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 10);
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 10);
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 10, mark: new Mark(Owner.Of(mara)));
            },
        };
        cottage.Add("mixed-chest", new(0, 0, -1.5f), mixed);
        cottage.Step();
        CommandRing ring = OpenTake("mixed-chest", new(0, 0.5f, -1.5f));

        Assert.Equal(["Apple", "Apple (Mara's)", "All"], ring.Shown().Select(one => one?.Words));
        Assert.True(ring.Shown()[2]!.Value.Minded); // "All" includes Mara's apples -> minded!

        // Mara's apples (slot 1): every amount slice (and Number…) requires a hold (Minded=true).
        Assert.True(ring.Point(1, "Apple (Mara's)"));
        Assert.Null(ring.Choose());
        Assert.Equal("Take apple (Mara's)", ring.Title);
        Assert.Equal(["1", "Half (5)", "All (10)", "Number…"], ring.Shown().Select(one => one?.Words));
        Assert.True(ring.Shown()[0]!.Value.Minded);
        Assert.True(ring.Shown()[1]!.Value.Minded);
        Assert.True(ring.Shown()[2]!.Value.Minded);
        // Unheld confirm on Mara's All (10) is refused and moves nothing!
        Assert.True(ring.Point(2, "All (10)"));
        Assert.Equal(ring.HoldForIt, ring.Choose(held: false)?.Why);
        Assert.Equal(30ul, mixed.Lots.Aggregate(0ul, (sum, lot) => sum + lot.Count));
        // Unheld confirm on Mara's Number… picker is also refused!
        Assert.True(ring.Point(3, "Number…"));
        Assert.Null(ring.Choose());
        Assert.Equal(ring.HoldForIt, ring.ConfirmNumber(held: false)?.Why);
        Assert.Equal(30ul, mixed.Lots.Aggregate(0ul, (sum, lot) => sum + lot.Count));
        ring.Back(); // Leave Number… back to Take apple (Mara's)

        // Step back to Take › and open the free merged Apple (slot 0 -> All 20, Minded=false).
        ring.Back();
        Assert.True(ring.Point(0, "Apple"));
        Assert.Null(ring.Choose());
        Assert.Equal(["1", "Half (10)", "All (20)", "Number…"], ring.Shown().Select(one => one?.Words));
        Assert.False(ring.Shown()[2]!.Value.Minded);
        Assert.True(ring.Point(2, "All (20)"));
        Assert.Null(ring.Choose()); // Takes ONLY the 20 free apples without hold!
        Assert.Equal(10ul, mixed.Lots.Aggregate(0ul, (sum, lot) => sum + lot.Count));
        Assert.Equal(Owner.Of(mara), cottage.Ownership!.Of(mixed.Lots[0])); // Mara's 10 untouched!

        // 2. Same owner (Mara), different marks (Mara's unmarked vs Mara's lent to player) stay separate:
        //    in an unowned chest, taking Mara's unmarked stack is minded while retrieving the player's lent stack is not.
        HoldsThings marksChest = new(cottage.Contents)
        {
            Look = Larder.Look,
            IsList = true,
            Fills = filling =>
            {
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 10, mark: new Mark(Owner.Of(mara)));
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 10, mark: new Mark(Owner.Of(mara), Leave.Lent, cottage.Player));
            },
        };
        cottage.Add("marks-chest", new(1.5f, 0, 0), marksChest);
        cottage.Step();
        CommandRing marksRing = OpenTake("marks-chest", new(1.5f, 0.5f, 0));
        Assert.Equal(["Apple (Mara's)", "Apple (Mara's) 2", "All"], marksRing.Shown().Select(one => one?.Words));
        Assert.True(marksRing.Shown()[2]!.Value.Minded);
        // First stack (unmarked Mara's) is minded (10); second stack (lent to player) is not minded (10).
        Assert.True(marksRing.Point(0, "Apple (Mara's)"));
        Assert.Null(marksRing.Choose());
        Assert.Equal(["1", "Half (5)", "All (10)", "Number…"], marksRing.Shown().Select(one => one?.Words));
        Assert.True(marksRing.Shown()[2]!.Value.Minded);
        marksRing.Back();
        Assert.True(marksRing.Point(1, "Apple (Mara's) 2"));
        Assert.Null(marksRing.Choose());
        Assert.Equal(["1", "Half (5)", "All (10)", "Number…"], marksRing.Shown().Select(one => one?.Words));
        Assert.False(marksRing.Shown()[2]!.Value.Minded);

        // 3. Same owner/marks, different condition/details (ItemDetails<string> Makers) stay separate.
        HoldsThings condChest = new(cottage.Contents)
        {
            Look = Larder.Look,
            IsList = true,
            Fills = filling =>
            {
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 10, by: "fresh");
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 10, by: "bruised");
            },
        };
        cottage.Add("cond-chest", new(-1.5f, 0, 0), condChest);
        cottage.Step();
        CommandRing condRing = OpenTake("cond-chest", new(-1.5f, 0.5f, 0));
        Assert.Equal(["Apple", "Apple 2", "All"], condRing.Shown().Select(one => one?.Words));
        Assert.True(condRing.Point(0, "Apple"));
        Assert.Null(condRing.Choose());
        Assert.Equal(["1", "Half (5)", "All (10)", "Number…"], condRing.Shown().Select(one => one?.Words));
        Assert.True(condRing.Point(2, "All (10)"));
        Assert.Null(condRing.Choose()); // Takes only the 10 fresh apples, leaving the 10 bruised apples behind!
        Assert.Equal(10ul, condChest.Lots.Aggregate(0ul, (sum, lot) => sum + lot.Count));

        // 4. Dead person's pack with 10+10 own free apples + 10 stolen from Mara:
        //    Merged keeps Mara's separate, and TryFind uses Merged (not Lines) so taking All (20) never takes Mara's!
        ActorId bandit = cottage.Put("keeper", new(0, 0, 1.5f), "Bandit");
        Larder.Pack banditPack = cottage.Larder.PackFor(bandit, carries: 100);
        cottage.Larder.Put(banditPack, Larder.Apple, 10);
        cottage.Larder.Put(banditPack, Larder.Apple, 10);
        cottage.Larder.Put(banditPack, Larder.Apple, 10, mark: new Mark(Owner.Of(mara), Leave.No));
        cottage.Village.Harm.Hurt(bandit, Blow.Everything("a fall"));
        cottage.Step();
        CommandRing bodyRing = OpenTake("Bandit", new(0, 0.2f, 1.5f));
        Assert.Equal(["Apple", "Apple (Mara's)", "All"], bodyRing.Shown().Select(one => one?.Words));
        Assert.True(bodyRing.Shown()[2]!.Value.Minded);
        Assert.True(bodyRing.Point(0, "Apple"));
        Assert.Null(bodyRing.Choose());
        Assert.Equal(["1", "Half (10)", "All (20)", "Number…"], bodyRing.Shown().Select(one => one?.Words));
        Assert.False(bodyRing.Shown()[2]!.Value.Minded);
        Assert.True(bodyRing.Point(2, "All (20)"));
        Assert.Null(bodyRing.Choose()); // Takes ONLY the 20 free apples -> Mara's 10 stay behind untouched!
        Assert.Equal(10ul, banditPack.Its!.Lots.Aggregate(0ul, (sum, lot) => sum + lot.Count));
        Assert.Equal(Owner.Of(mara), cottage.Ownership!.Of(banditPack.Its!.Lots[0]));

        // 5. Rule 9: if the free stack vanishes while its amount ring is open, it does NOT shift onto Mara's stack.
        HoldsThings shiftChest = new(cottage.Contents)
        {
            Look = Larder.Look,
            IsList = true,
            Fills = filling =>
            {
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 5);
                cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 5, mark: new Mark(Owner.Of(mara)));
            },
        };
        cottage.Add("shift-chest", new(0, 0, -2.5f), shiftChest);
        cottage.Step();
        cottage.Walk(cottage.Player, new(0, 0, -1.0f));
        CommandRing shiftRing = OpenTake("shift-chest", new(0, 0.5f, -2.5f));
        Assert.Equal(["Apple", "Apple (Mara's)", "All"], shiftRing.Shown().Select(one => one?.Words));
        Assert.True(shiftRing.Point(0, "Apple"));
        Assert.Null(shiftRing.Choose()); // Open amount ring on FREE Apple
        Assert.Equal(["1", "Half (2)", "All (5)", "Number…"], shiftRing.Shown().Select(one => one?.Words));
        // Free stack disappears, leaving only Mara's 5 apples!
        Lot freeLot = shiftChest.Lots.First(lot => cottage.Ownership!.Of(lot).IsNobody);
        Assert.True(cottage.Contents.Change("shift-chest", (edit, container) => edit.UseStack(container, freeLot.Stack!, 5)));
        Assert.All(shiftRing.Shown(), line => Assert.Null(line)); // Empty — never shifts to Mara's!
    }

    [Fact]
    public void Number_picker_rejects_empty_and_out_of_range_edits_and_confirms_exact_displayed_amount()
    {
        List<Asked> did = [];
        Cottage cottage = new();
        Actions actions = cottage.Actions;
        actions.Add(new("take", "Take apples.", a => did.Add(a))
        {
            On = ActsOn.AChoice,
            NeedsOne = true,
            Choices = () => ["apple"],
            Much = new("how many", 1) { Available = _ => 20 },
            Radial = new("Cargo"),
        });

        Ring root = Radial.OfActions("Commands", actions);
        CommandRing ring = new(root, a => actions.Ask(a), a => actions.WouldRefuse(a));
        CommandsPage page = new();
        ring.Open();

        // Commands -> Cargo (slot 0) -> Apple (slot 0) -> Number… (slot 3).
        Assert.True(page.Do(ring, null, Asks(new { act = "choose", line = 0, words = "Cargo" }), out Refusal? refused));
        Assert.Null(refused);
        Assert.True(page.Do(ring, null, Asks(new { act = "choose", line = 0, words = "Apple" }), out refused));
        Assert.Null(refused);
        Assert.True(page.Do(ring, null, Asks(new { act = "choose", line = 3, words = "Number…" }), out refused));
        Assert.Null(refused);
        Assert.Equal(10, ring.Picking!.Value);
        Assert.Null(ring.Picking.Typed);

        // 1. Type 7, then clear to blank ("") and press Enter: refused, nothing taken, displayed stays blank!
        Assert.True(page.Do(ring, null, Asks(new { act = "number-set", value = 7, typed = "7" }), out refused));
        Assert.Null(refused);
        Assert.Equal(7, ring.Picking!.Value);
        Assert.Equal("7", ring.Picking.Typed);

        Assert.True(page.Do(ring, null, Asks(new { act = "number-set", value = (double?)null, typed = "" }), out refused));
        Assert.Null(refused);
        Assert.Null(ring.Picking!.Value);
        Assert.Equal("", ring.Picking.Typed);

        Assert.True(page.Do(ring, null, Asks(new { act = "number-confirm", value = (double?)null, typed = "", held = false }), out refused));
        Assert.NotNull(refused);
        Assert.Equal(RefusalKind.NoSuchCommand, refused!.Kind);
        Assert.Empty(did);
        Assert.NotNull(ring.Picking);
        Assert.Null(ring.Picking!.Value);
        Assert.Equal("", ring.Picking.Typed);

        // 2. Typing 0 does NOT clamp to 1: displays 0, refuses confirmation, takes nothing!
        Assert.True(page.Do(ring, null, Asks(new { act = "number-set", value = 0, typed = "0" }), out refused));
        Assert.Null(refused);
        Assert.Equal(0, ring.Picking!.Value);
        Assert.Equal("0", ring.Picking.Typed);

        Assert.True(page.Do(ring, null, Asks(new { act = "number-confirm", value = 0, typed = "0", held = false }), out refused));
        Assert.NotNull(refused);
        Assert.Equal(RefusalKind.AgainstTheRules, refused!.Kind);
        Assert.Empty(did);
        Assert.NotNull(ring.Picking);
        Assert.Equal(0, ring.Picking!.Value);

        // 3. Typing 25 (above 20) does NOT clamp to 20: refuses confirmation, takes nothing!
        Assert.True(page.Do(ring, null, Asks(new { act = "number-confirm", value = 25, typed = "25", held = false }), out refused));
        Assert.NotNull(refused);
        Assert.Equal(RefusalKind.AgainstTheRules, refused!.Kind);
        Assert.Empty(did);
        Assert.Equal(25, ring.Picking!.Value);

        // 4. Typing a fractional number (2.5) on a whole-number pile is refused!
        Assert.True(page.Do(ring, null, Asks(new { act = "number-confirm", value = 2.5, typed = "2.5", held = false }), out refused));
        Assert.NotNull(refused);
        Assert.Equal(RefusalKind.NoSuchCommand, refused!.Kind);
        Assert.Empty(did);

        // 5. Stepping after blank recovers cleanly to Start (10) with Typed = null.
        ring.SetNumber(null, "");
        Assert.True(page.Do(ring, null, Asks(new { act = "number-step", step = 1 }), out refused));
        Assert.Null(refused);
        Assert.Equal(10, ring.Picking!.Value);
        Assert.Null(ring.Picking.Typed);

        // 6. Valid typed amount (6) confirms and executes exact amount 6!
        Assert.True(page.Do(ring, null, Asks(new { act = "number-set", value = 6, typed = "6" }), out refused));
        Assert.Null(refused);
        Assert.True(page.Do(ring, null, Asks(new { act = "number-confirm", value = 6, typed = "6", held = false }), out refused));
        Assert.Null(refused);
        Assert.Equal([new Asked("take", "apple", 6)], did);
        Assert.False(ring.IsOpen);
    }

    [Fact]
    public void Container_shut_while_take_or_number_open_steps_back_and_says_why()
    {
        Cottage cottage = new();
        cottage.Larder.PackFor(cottage.Player, carries: 100);
        ActorId keeper = cottage.Put("keeper", new(0, 0, -2.5f), "keeper");
        // Use a fresh Contents with ShutBy to verify custom "who shut it" wording propagates cleanly.
        Use toOpen = new(new("open", "Opens it."), "Open"), toShut = new(new("shut", "Shuts it."), "Shut");
        Openable lid = new(cottage.Doorways, toOpen, toShut) { Begins = true };
        HoldsThings barrel = new(cottage.Contents)
        {
            Look = Larder.Look,
            IsList = true,
            Fills = filling => cottage.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 10),
        };
        cottage.Add("barrel", new(0, 0, -1.5f), barrel, lid);
        cottage.Step();
        Assert.Equal("barrel", cottage.At(new(0, 0.5f, -1.5f)));

        cottage.Key.Update(true, 0.05f);
        cottage.Key.Update(true, 0.5f);
        Dictionary<string, int> places = new() { ["search"] = 1, ["open"] = 2, ["shut"] = 2, ["take"] = 3 };
        Ring usesRing = Radial.OfUses("Barrel", cottage.Key, out _, places, search: cottage.Search);
        CommandRing ring = new(usesRing, a => cottage.Ask(a), a => cottage.Actions.WouldRefuse(a));
        ring.Open(usesRing);

        // Open Take › -> Apple -> Number… and verify NumberPick.Verb + CommandsPage "verb":"Take".
        Assert.True(ring.Point(3, "Take"));
        Assert.Null(ring.Choose());
        Assert.Equal("Take", ring.Title);
        Assert.True(ring.Point(0, "Apple"));
        Assert.Null(ring.Choose());
        Assert.True(ring.Point(3, "Number…"));
        Assert.Null(ring.Choose());
        Assert.Equal("Take", ring.Picking!.Verb);

        CommandsPage page = new();
        UiValueBuilder values = new();
        page.Write(values, ring);
        string text = Encoding.UTF8.GetString(values.Utf8);
        Assert.Contains("verb", text);
        Assert.Contains("Take", text);

        // Keeper shuts the barrel while Number… is open: Update() clears Picking, steps all the way back to Barrel, and says why!
        Assert.Null(cottage.Uses.Begin(keeper, "barrel", "shut"));
        Assert.Equal(keeper, lid.ClosedBy);
        Refusal? gone = ring.Update();
        Assert.NotNull(gone);
        Assert.Equal(RefusalKind.Changed, gone!.Kind);
        Assert.Equal("It is shut.", gone.Why);
        Assert.Null(ring.Picking);
        Assert.Equal("Barrel", ring.Title);

        // Re-open, enter Take › only, then keeper shuts it again -> Update() steps back one step to Barrel!
        Assert.Null(cottage.Uses.Begin(cottage.Player, "barrel", "open"));
        Assert.Null(lid.ClosedBy);
        Assert.True(ring.Point(3, "Take"));
        Assert.Null(ring.Choose());
        Assert.Equal("Take", ring.Title);
        Assert.Null(cottage.Uses.Begin(keeper, "barrel", "shut"));
        gone = ring.Update();
        Assert.Equal("It is shut.", gone?.Why);
        Assert.Equal("Barrel", ring.Title);
    }
}
