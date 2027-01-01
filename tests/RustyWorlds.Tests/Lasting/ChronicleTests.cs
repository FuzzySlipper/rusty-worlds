using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Tests.Saving;
using RustyWorlds.Trading;

namespace RustyWorlds.Tests.Lasting;

/// <summary>
/// Append-only World Chronicle ledger: monotonic sequence ordering, multi-axis filtering, typed helper hooks for
/// deaths/sites/stashes/deals/directives/quests/politics, save/reload parity, and zero allocations on idle queries.
/// </summary>
public sealed class ChronicleTests
{
    [Fact]
    public void Append_only_ordering_defensive_immutability_and_binary_search_lookup()
    {
        Chronicle chronicle = new();
        List<string> actors = ["player", "bandit"];
        Dictionary<string, string> facts = new() { ["bounty"] = "50" };

        ChronicleEntry first = chronicle.Record(10.5, ChronicleKind.Death, place: "north-road", subject: "bandit", cause: "arrow", actors: actors, playerInvolved: true, summary: "Bandit felled on the north road.", facts: facts);
        // Mutating caller collections after recording must never alter the chronicle.
        actors.Add("ghost");
        facts["bounty"] = "999";

        ChronicleEntry second = chronicle.Record(22.0, ChronicleKind.Deal, place: "harbour", subject: "grain-contract", actors: ["player", "miller"], playerInvolved: true);

        Assert.Equal(1, first.Sequence);
        Assert.Equal(2, second.Sequence);
        Assert.Equal(2, chronicle.Count);
        Assert.Equal(2, chronicle.LastSequence);
        Assert.Same(second, chronicle.Last);
        Assert.Equal(["player", "bandit"], first.Actors);
        Assert.Equal("50", first.Facts!["bounty"]);

        Assert.Same(first, chronicle.BySequence(1));
        Assert.Same(second, chronicle.BySequence(2));
        Assert.Null(chronicle.BySequence(0));
        Assert.Null(chronicle.BySequence(3));

        Assert.Throws<ArgumentOutOfRangeException>(() => chronicle.Record(double.NaN, ChronicleKind.Death));
        Assert.Throws<ArgumentException>(() => chronicle.Record(1, " "));
    }

    [Fact]
    public void Filtering_by_place_actor_kind_prefix_player_involved_and_time_range()
    {
        Chronicle chronicle = new();
        chronicle.RecordDeath(10, "wolf", place: "woods", killer: "player", cause: "arrow", playerInvolved: true);
        chronicle.RecordDeal(25, "flour-sale", place: "harbour", actors: ["baker", "miller"], cause: "sold", playerInvolved: false);
        chronicle.RecordQuestMilestone(40, "deliver-letter", "completed", place: "harbour", actors: ["player", "clerk"], playerInvolved: true);
        chronicle.RecordPoliticalMilestone(60, "harbour-council", "mayor deposed", place: "harbour", actors: ["guildmaster"], playerInvolved: false);
        chronicle.RecordDeath(80, "raider", place: "harbour", killer: "guard", cause: "halberd", playerInvolved: false);

        Assert.Equal([2, 3, 4, 5], chronicle.ByPlace("harbour").Select(e => e.Sequence));
        Assert.Equal([1, 3], chronicle.ByActor("player").Select(e => e.Sequence));
        Assert.Equal([1, 5], chronicle.ByKind(ChronicleKind.Death).Select(e => e.Sequence));
        Assert.Equal([1, 3], chronicle.ForPlayer().Select(e => e.Sequence));
        Assert.Equal([2, 3, 4], chronicle.Between(20, 65).Select(e => e.Sequence));

        IReadOnlyList<ChronicleEntry> harbourPost30 = chronicle.Where(new ChronicleQuery
        {
            Place = "harbour",
            From = 30,
            PlayerInvolved = false,
            AfterSequence = 3,
        });
        Assert.Equal([4, 5], harbourPost30.Select(e => e.Sequence));

        Assert.Equal(1, chronicle.CountMatching(new ChronicleQuery { KindPrefix = "political.", Cause = "mayor deposed" }));
    }

    [Fact]
    public void Helper_hooks_record_sites_stashes_and_directives_cleanly_without_an_event_bus()
    {
        Cottage game = new();
        game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));
        game.Add("shop-chest", new(0, 0, -1), game.Larder.Chest((Larder.Apple, 4)));
        game.Add("safe-cellar", new(2, 0, -1), game.Larder.Chest());

        Chronicle chronicle = new();
        SiteRules siteRules = new(chronicle);
        Sites sites = new(siteRules, []);
        Site shop = sites.Add(new SitePlan("harbour-shop", new PartPlan("store")));
        StashRules stashRules = new(chronicle);
        Stashes stashes = new(sites, game.Contents, stashRules);
        siteRules.Stashes = stashes;

        Stash stash = stashes.Bind("shop-chest", shop.Part("store"), Owner.Of(game.Player), "chest");
        Directives directives = new(new DirectiveRules(chronicle)) { Sites = sites, Stashes = stashes };
        Directive order = directives.Issue(new DirectiveSpec("shop-stake", "clerk", Owner.Of(game.Player), StandingPosture.Trade, 24)
        {
            Site = "harbour-shop",
            Part = "store",
            Stash = "shop-chest",
        }, 0);

        // Damage threatens stash; collapse destroys store, burns stash, and pauses directive; rebuild records rebuild.
        sites.Set(shop.Part("store"), Left.Damaged, 10);
        sites.Set(shop.Part("store"), Left.Gone, 20);
        directives.Look(20);
        sites.Set(shop.Part("store"), Left.Whole, 100);
        chronicle.RecordStashEvacuated(stash, "safe-cellar", 12, movedCount: 3, cause: "fire", playerInvolved: true);

        Assert.Equal(
        [
            ChronicleKind.DirectiveIssued,
            ChronicleKind.SiteDamaged,
            ChronicleKind.StashThreatened,
            ChronicleKind.SiteDestroyed,
            ChronicleKind.StashDestroyed,
            ChronicleKind.DirectivePaused,
            ChronicleKind.SiteRebuilt,
            ChronicleKind.StashEvacuated,
        ], chronicle.Entries.Select(e => e.Kind));

        Assert.Equal("4", chronicle.ByKind(ChronicleKind.StashDestroyed).Single().Facts!["destroyed"]);
        Assert.Equal(order.Number.ToString(), chronicle.ByKind(ChronicleKind.DirectivePaused).Single().Facts!["number"]);
    }

    [Fact]
    public void Save_and_reload_preserve_order_sequence_and_all_fields_and_reject_corrupt_state()
    {
        Chronicle before = new();
        before.RecordDeath(12.5, "scout", place: "bridge", killer: "player", cause: "sword", playerInvolved: true, summary: "Duel on the bridge.", facts: new Dictionary<string, string> { ["weapon"] = "sword" });
        before.RecordPoliticalMilestone(50.0, "northbank", "treaty signed", place: "northbank", actors: ["council", "player"], playerInvolved: true);

        ChronicleState saved = StateSnapshot.RoundTrip(before.Read(), SavedJson.Default.ChronicleState);
        Chronicle after = new();
        after.Restore(saved);

        Assert.Equal(before.Count, after.Count);
        Assert.Equal(before.LastSequence, after.LastSequence);
        Assert.Equal(
            StateSnapshot.Write(saved, SavedJson.Default.ChronicleState),
            StateSnapshot.Write(after.Read(), SavedJson.Default.ChronicleState));

        // Next appended entry continues monotonically from NextSequence + 1.
        ChronicleEntry next = after.RecordDeal(75.0, "iron-shipment", place: "northbank");
        Assert.Equal(3, next.Sequence);

        // Corrupt state guards.
        Assert.Throws<ArgumentOutOfRangeException>(() => after.Restore(new ChronicleState(-1, [])));
        Assert.Throws<ArgumentException>(() => after.Restore(new ChronicleState(1, [new ChronicleEntry(2, 10, ChronicleKind.Death)])));
        Assert.Throws<ArgumentException>(() => after.Restore(new ChronicleState(2, [new ChronicleEntry(2, 10, ChronicleKind.Death), new ChronicleEntry(2, 11, ChronicleKind.Deal)])));
    }

    [Fact]
    public void Idle_reads_and_reusable_list_queries_allocate_zero_memory()
    {
        Chronicle chronicle = new();
        for (int i = 0; i < 64; i++)
            chronicle.Record(i * 10, i % 2 == 0 ? ChronicleKind.Deal : ChronicleKind.Death, place: i % 3 == 0 ? "harbour" : "road", actors: ["player"], playerInvolved: i % 4 == 0);

        List<ChronicleEntry> buffer = new(64);
        ChronicleQuery query = new() { Place = "harbour", Actor = "player", PlayerInvolved = true, From = 50, Until = 500 };

        // Warm up.
        int found = chronicle.Query(query, buffer);
        int counted = chronicle.CountMatching(query);
        ChronicleEntry? exact = chronicle.BySequence(32);

        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int i = 0; i < 500; i++)
            {
                found = chronicle.Query(query, buffer);
                counted = chronicle.CountMatching(query);
                exact = chronicle.BySequence(32);
            }
        }));
        Assert.Equal(counted, found);
        Assert.True(found > 0);
        Assert.NotNull(exact);
    }

    private sealed class SiteRules(Chronicle chronicle) : ISiteRules
    {
        internal Stashes? Stashes { get; set; }
        public bool Is(SitePart part, string asked) => false;
        public void Answers(SitePart part, string asked, bool now, double moment) { }
        public void Changed(SitePart part, Left was, double moment)
        {
            chronicle.RecordSiteChange(part, was, moment, cause: part.Left == Left.Whole ? "rebuilt" : "fire");
            Stashes?.PartChanged(part, was, moment, "fire");
        }
    }

    private sealed class StashRules(Chronicle chronicle) : IStashRules
    {
        public StashExposure OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard) =>
            part.Left switch
            {
                Left.Damaged => StashExposure.Threaten(hazard ?? "fire"),
                Left.Gone => StashExposure.Damage(new Cause(Became.Burnt), hazard ?? "fire"),
                _ => StashExposure.None,
            };

        public void Affected(StashImpact impact) => chronicle.RecordStashImpact(impact, playerInvolved: true);
    }

    private sealed class DirectiveRules(Chronicle chronicle) : IDirectiveRules
    {
        public DirectiveOutcome Execute(Directive directive, double at) => DirectiveOutcome.Continue(at + 24);
        public void Changed(Directive directive, double at, string what) => chronicle.RecordDirective(directive, at, playerInvolved: true);
    }
}
