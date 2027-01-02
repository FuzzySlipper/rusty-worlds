using RustyWorlds.Residents;
using RustyWorlds.Towns;

namespace RustyWorlds.Tests.Residents;

public sealed class WorkplaceMatcherTests
{
    private static readonly GoodFor DockWork = new("work", "dock");
    private static readonly GoodFor LedgerWork = new("work", "ledger");
    private static readonly GoodFor WatchWork = new("watch");
    private static readonly GoodFor StudyWork = new("work", "study");

    private static readonly IReadOnlyDictionary<string, GoodFor> Goods = new Dictionary<string, GoodFor>(StringComparer.Ordinal)
    {
        ["dock_work"] = DockWork,
        ["ledger_work"] = LedgerWork,
        ["watch"] = WatchWork,
        ["study"] = StudyWork,
    };

    [Fact]
    public void Assigns_free_capacity_first_prefers_home_kind_and_shares_shifts_when_full()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        PlacePeopleSpec place = new(
            Place: "work-town",
            Seed: 10,
            People: "harbour",
            Guard: new PlaceGuardSpec("harbour_watch", "navy"),
            Named:
            [
                new PlaceResidentSpec("clerk-home", "clerk", Name: "Alden Hale", HomeKind: "counting_house"),
                new PlaceResidentSpec("clerk-pref", "clerk", Name: "Clara Reed"),
                new PlaceResidentSpec("guard-day", "gate_watch", Name: "Bram Cove", Shift: "day"),
                new PlaceResidentSpec("guard-night", "gate_watch", Name: "Della Marsh", Shift: "night"),
                new PlaceResidentSpec("drifter-1", "drifter", Name: "Felix Vale"),
            ]);

        IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(catalog, place);

        Building[] buildings =
        [
            new Building(1, "Customs House", "customs", [new RoomFor(LedgerWork, 1)]),
            new Building(2, "Counting House", "counting_house", [new RoomFor(LedgerWork, 1)]),
            new Building(3, "North Gate", "gatehouse", [new RoomFor(WatchWork, 1)]),
        ];

        WorkplaceReport report = WorkplaceMatcher.Match(people, catalog, buildings, Goods);
        Assert.True(report.AllPlaced);
        Assert.Empty(report.Unplaced);
        // Drifter (NeedsWorkplace == false) is skipped cleanly.
        Assert.Equal(4, report.Assigned.Count);
        Assert.DoesNotContain(report.Assigned, a => a.PersonId == "drifter-1");

        // clerk-home prefers HomeKind ("counting_house") ahead of Trade.PreferredBuildingKinds[0] ("customs").
        WorkplaceAssignment homeClerk = report.Assigned.Single(a => a.PersonId == "clerk-home");
        Assert.Equal((2, "counting_house", false), (homeClerk.BuildingNumber, homeClerk.BuildingKind, homeClerk.SharedSlot));

        // clerk-pref takes the remaining free customs building.
        WorkplaceAssignment prefClerk = report.Assigned.Single(a => a.PersonId == "clerk-pref");
        Assert.Equal((1, "customs", false), (prefClerk.BuildingNumber, prefClerk.BuildingKind, prefClerk.SharedSlot));

        // Two guards on one 1-slot gatehouse: first takes the open slot, second shares it cleanly.
        WorkplaceAssignment g1 = report.Assigned.Single(a => a.PersonId == "guard-day");
        WorkplaceAssignment g2 = report.Assigned.Single(a => a.PersonId == "guard-night");
        Assert.Equal(3, g1.BuildingNumber);
        Assert.False(g1.SharedSlot);
        Assert.Equal(3, g2.BuildingNumber);
        Assert.True(g2.SharedSlot);
    }

    [Fact]
    public void Reports_unplaced_workers_explicitly_for_missing_buildings_goods_and_trades()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        PlacePeopleSpec place = new(
            Place: "bare-hamlet",
            Seed: 4,
            People: "harbour",
            Guard: new PlaceGuardSpec("harbour_watch", "navy"),
            Named:
            [
                new PlaceResidentSpec("p-1", "porter", Name: "Alden Hale"),
                new PlaceResidentSpec("g-1", "gate_watch", Name: "Bram Cove"),
                new PlaceResidentSpec("s-1", "scholar", Name: "Clara Reed"),
            ]);

        List<DrawnPerson> people = [.. PlacePeopleGenerator.Generate(catalog, place)];
        // Add a resident whose trade was removed from the catalog.
        people.Add(people[0] with { Id = "unknown-trade", Trade = "alchemist" });

        // Omit "study" from goods map and provide only a cottage offering no work goods.
        Dictionary<string, GoodFor> partialGoods = new(StringComparer.Ordinal)
        {
            ["dock_work"] = DockWork,
            ["watch"] = WatchWork,
        };
        Building[] buildings =
        [
            new Building(1, "Cottage", "cottage", [new RoomFor(new GoodFor("sleep"), 2)]),
        ];

        WorkplaceReport report = WorkplaceMatcher.Match(people, catalog, buildings, partialGoods);
        Assert.False(report.AllPlaced);
        Assert.Empty(report.Assigned);
        Assert.Equal(4, report.Unplaced.Count);

        Assert.Contains(report.Unplaced, u => u.PersonId == "p-1" && u.WorkplaceGood == "dock_work");
        Assert.Contains(report.Unplaced, u => u.PersonId == "g-1" && u.WorkplaceGood == "watch");
        Assert.Contains(report.Unplaced, u => u.PersonId == "s-1" && u.Reason.Contains("unknown workplace good", StringComparison.Ordinal));
        Assert.Contains(report.Unplaced, u => u.PersonId == "unknown-trade" && u.Reason.Contains("not defined", StringComparison.Ordinal));
    }

    [Fact]
    public void Distinct_trade_workplace_keys_sharing_the_same_GoodFor_share_building_capacity()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        WardrobeCatalog catalog = baseCatalog with
        {
            Trades = new Dictionary<string, TradeRecipe>(baseCatalog.Trades, StringComparer.Ordinal)
            {
                ["stevedore"] = baseCatalog.Trades["porter"] with
                {
                    Key = "stevedore",
                    Label = "Stevedore",
                    WorkplaceGood = "quay_work",
                },
            },
        };

        Dictionary<string, GoodFor> sharedGoods = new(StringComparer.Ordinal)
        {
            ["dock_work"] = DockWork,
            ["quay_work"] = DockWork,
        };

        PlacePeopleSpec place = new(
            Place: "shared-good-town",
            Seed: 12,
            People: "harbour",
            Named:
            [
                new PlaceResidentSpec("w-1", "porter", Name: "Alden Hale"),
                new PlaceResidentSpec("w-2", "stevedore", Name: "Bram Cove"),
                new PlaceResidentSpec("w-3", "stevedore", Name: "Clara Reed"),
            ]);
        IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(catalog, place);

        Building[] buildings =
        [
            new Building(1, "North Wharf", "wharf", [new RoomFor(DockWork, 1)]),
            new Building(2, "South Wharf", "wharf", [new RoomFor(DockWork, 1)]),
        ];

        WorkplaceReport report = WorkplaceMatcher.Match(people, catalog, buildings, sharedGoods);
        Assert.True(report.AllPlaced);
        Assert.Equal(3, report.Assigned.Count);

        WorkplaceAssignment a1 = report.Assigned.Single(a => a.PersonId == "w-1");
        WorkplaceAssignment a2 = report.Assigned.Single(a => a.PersonId == "w-2");
        WorkplaceAssignment a3 = report.Assigned.Single(a => a.PersonId == "w-3");

        Assert.Equal((1, false), (a1.BuildingNumber, a1.SharedSlot));
        Assert.Equal((2, false), (a2.BuildingNumber, a2.SharedSlot));
        Assert.True(a3.SharedSlot);
    }

    [Fact]
    public void RequirePreferredBuildingKind_blocks_fallback_to_non_preferred_buildings_while_keeping_unrestricted_trades()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        WardrobeCatalog catalog = baseCatalog with
        {
            Trades = new Dictionary<string, TradeRecipe>(baseCatalog.Trades, StringComparer.Ordinal)
            {
                // Trade with explicit empty PreferredBuildingKinds array should remain unrestricted.
                ["tutor"] = baseCatalog.Trades["scholar"] with
                {
                    Key = "tutor",
                    Label = "Tutor",
                    PreferredBuildingKinds = [],
                },
            },
        };

        PlacePeopleSpec place = new(
            Place: "strict-work-town",
            Seed: 23,
            People: "harbour",
            Named:
            [
                new PlaceResidentSpec("clerk-1", "clerk", Name: "Alden Hale"),
                new PlaceResidentSpec("clerk-home-barn", "clerk", Name: "Bram Cove", HomeKind: "barn"),
                new PlaceResidentSpec("porter-1", "porter", Name: "Clara Reed"),
                new PlaceResidentSpec("scholar-1", "scholar", Name: "Della Marsh"),
                new PlaceResidentSpec("tutor-1", "tutor", Name: "Felix Vale"),
            ]);
        IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(catalog, place);

        // "barn" offers LedgerWork and StudyWork, but is NOT in clerk's PreferredBuildingKinds ("customs", "counting_house").
        // "wharf" IS in porter's PreferredBuildingKinds ("warehouse", "wharf").
        Building[] buildings =
        [
            new Building(1, "Barn", "barn", [new RoomFor(LedgerWork, 2), new RoomFor(StudyWork, 2)]),
            new Building(2, "Wharf", "wharf", [new RoomFor(DockWork, 1)]),
        ];

        // Default (requirePreferredBuildingKind: false) falls back to any building offering the good.
        WorkplaceReport relaxed = WorkplaceMatcher.Match(people, catalog, buildings, Goods);
        Assert.True(relaxed.AllPlaced);
        Assert.Equal(5, relaxed.Assigned.Count);
        Assert.All(relaxed.Assigned.Where(a => a.Trade == "clerk"), a => Assert.Equal("barn", a.BuildingKind));

        // Strict mode rejects non-preferred buildings for trades with PreferredBuildingKinds,
        // while still matching preferred kinds and trades with null/empty PreferredBuildingKinds.
        WorkplaceReport strict = WorkplaceMatcher.Match(people, catalog, buildings, Goods, requirePreferredBuildingKind: true);
        Assert.False(strict.AllPlaced);
        Assert.Equal(3, strict.Assigned.Count);
        Assert.Equal(2, strict.Unplaced.Count);

        Assert.Equal("wharf", strict.Assigned.Single(a => a.PersonId == "porter-1").BuildingKind);
        Assert.Equal("barn", strict.Assigned.Single(a => a.PersonId == "scholar-1").BuildingKind);
        Assert.Equal("barn", strict.Assigned.Single(a => a.PersonId == "tutor-1").BuildingKind);

        foreach (string unplacedId in new[] { "clerk-1", "clerk-home-barn" })
        {
            UnplacedWorker unplaced = strict.Unplaced.Single(u => u.PersonId == unplacedId);
            Assert.Equal("ledger_work", unplaced.WorkplaceGood);
            Assert.Contains("preferred kind", unplaced.Reason, StringComparison.Ordinal);
            Assert.Contains("customs", unplaced.Reason, StringComparison.Ordinal);
            Assert.Contains("counting_house", unplaced.Reason, StringComparison.Ordinal);
        }

        // Adding a preferred building kind places both clerks cleanly in strict mode.
        Building[] withCountingHouse =
        [
            .. buildings,
            new Building(3, "Counting House", "counting_house", [new RoomFor(LedgerWork, 2)]),
        ];
        WorkplaceReport strictWithPreferred = WorkplaceMatcher.Match(
            people, catalog, withCountingHouse, Goods, requirePreferredBuildingKind: true);
        Assert.True(strictWithPreferred.AllPlaced);
        Assert.All(strictWithPreferred.Assigned.Where(a => a.Trade == "clerk"),
            a => Assert.Equal("counting_house", a.BuildingKind));
    }
}
