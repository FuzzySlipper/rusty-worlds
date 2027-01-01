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
}
