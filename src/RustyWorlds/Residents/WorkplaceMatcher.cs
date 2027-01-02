using RustyWorlds.Towns;

namespace RustyWorlds.Residents;

/// <summary>Record of a generated worker assigned to a concrete town building workplace.</summary>
/// <param name="PersonId">Stable resident ID.</param>
/// <param name="PersonName">Resident display name.</param>
/// <param name="Trade">Resident trade key.</param>
/// <param name="BuildingNumber">Assigned building's stable town number.</param>
/// <param name="BuildingName">Assigned building's display name.</param>
/// <param name="BuildingKind">Assigned building's game-supplied kind.</param>
/// <param name="WorkplaceGood">Workplace good key matched by the trade.</param>
/// <param name="SharedSlot"><see langword="true"/> when the building's free capacity was already full and this worker shares a shift slot.</param>
public sealed record WorkplaceAssignment(
    string PersonId,
    string PersonName,
    string Trade,
    int BuildingNumber,
    string BuildingName,
    string BuildingKind,
    string WorkplaceGood,
    bool SharedSlot);

/// <summary>Record of a worker whose trade required a workplace that could not be matched.</summary>
/// <param name="PersonId">Stable resident ID.</param>
/// <param name="PersonName">Resident display name.</param>
/// <param name="Trade">Resident trade key.</param>
/// <param name="WorkplaceGood">Requested workplace good key, if any.</param>
/// <param name="Reason">Human-readable diagnostic explaining why placement failed.</param>
public sealed record UnplacedWorker(
    string PersonId,
    string PersonName,
    string Trade,
    string? WorkplaceGood,
    string Reason);

/// <summary>Result of matching residents to town workplaces, reporting both placed and unplaced workers explicitly.</summary>
/// <param name="Assigned">Successfully bound workers.</param>
/// <param name="Unplaced">Workers who needed a workplace but found no suitable match.</param>
public sealed record WorkplaceReport(
    IReadOnlyList<WorkplaceAssignment> Assigned,
    IReadOnlyList<UnplacedWorker> Unplaced)
{
    /// <summary><see langword="true"/> when every worker requiring a workplace was placed.</summary>
    public bool AllPlaced => Unplaced.Count == 0;
}

/// <summary>
/// Binds generated residents to concrete workplaces offered by a <see cref="Building"/> list
/// (such as <see cref="Town.Buildings"/>). Any worker whose trade finds no matching workplace is
/// reported in <see cref="WorkplaceReport.Unplaced"/> rather than dropped in silence.
/// </summary>
public static class WorkplaceMatcher
{
    /// <summary>
    /// Matches every resident in <paramref name="people"/> whose trade requires a workplace against
    /// <paramref name="buildings"/> using <paramref name="goodsByKey"/>.
    /// </summary>
    /// <param name="people">Generated residents to place.</param>
    /// <param name="catalog">Wardrobe catalog containing trade definitions.</param>
    /// <param name="buildings">Buildings available in the town.</param>
    /// <param name="goodsByKey">Mapping from trade <see cref="TradeRecipe.WorkplaceGood"/> keys to town <see cref="GoodFor"/> values.</param>
    /// <param name="requirePreferredBuildingKind">
    /// When <see langword="true"/>, any trade specifying non-empty <see cref="TradeRecipe.PreferredBuildingKinds"/>
    /// only matches buildings whose <see cref="Building.Kind"/> is listed in <see cref="TradeRecipe.PreferredBuildingKinds"/>,
    /// reporting <see cref="UnplacedWorker"/> rather than falling back to other building kinds that offer the same good.
    /// Trades with empty or <see langword="null"/> <see cref="TradeRecipe.PreferredBuildingKinds"/> continue matching any building
    /// offering <see cref="TradeRecipe.WorkplaceGood"/>.
    /// </param>
    /// <returns>A <see cref="WorkplaceReport"/> listing all assigned and unplaced workers.</returns>
    public static WorkplaceReport Match(
        IReadOnlyList<DrawnPerson> people,
        WardrobeCatalog catalog,
        IReadOnlyList<Building> buildings,
        IReadOnlyDictionary<string, GoodFor> goodsByKey,
        bool requirePreferredBuildingKind = false)
    {
        ArgumentNullException.ThrowIfNull(people);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(buildings);
        ArgumentNullException.ThrowIfNull(goodsByKey);

        List<WorkplaceAssignment> assigned = [];
        List<UnplacedWorker> unplaced = [];
        Dictionary<(int BuildingNumber, GoodFor Good), int> occupancy = [];

        foreach (DrawnPerson person in people)
        {
            if (!catalog.Trades.TryGetValue(person.Trade, out TradeRecipe? trade))
            {
                unplaced.Add(new UnplacedWorker(person.Id, person.Name, person.Trade, null,
                    $"Trade '{person.Trade}' is not defined in the trade catalogue."));
                continue;
            }

            if (!trade.NeedsWorkplace)
                continue;

            if (string.IsNullOrWhiteSpace(trade.WorkplaceGood) || !goodsByKey.TryGetValue(trade.WorkplaceGood, out GoodFor good))
            {
                unplaced.Add(new UnplacedWorker(person.Id, person.Name, person.Trade, trade.WorkplaceGood,
                    $"Trade '{person.Trade}' references unknown workplace good '{trade.WorkplaceGood ?? "(none)"}'."));
                continue;
            }

            bool restrictToPreferredKinds = requirePreferredBuildingKind && trade.PreferredBuildingKinds is { Length: > 0 };
            bool anyOfferingGood = false;
            List<Building> matching = [];
            for (int i = 0; i < buildings.Count; i++)
            {
                Building b = buildings[i];
                if (b.RoomFor(good) <= 0)
                    continue;
                anyOfferingGood = true;
                if (restrictToPreferredKinds && !IsPreferredKind(b.Kind, trade.PreferredBuildingKinds!))
                    continue;
                matching.Add(b);
            }

            if (matching.Count == 0)
            {
                string reason = restrictToPreferredKinds && anyOfferingGood
                    ? $"Town has no building of preferred kind ({string.Join(", ", trade.PreferredBuildingKinds!)}) offering '{trade.WorkplaceGood}' ({good})."
                    : $"Town has no building or open-air post offering '{trade.WorkplaceGood}' ({good}).";
                unplaced.Add(new UnplacedWorker(person.Id, person.Name, person.Trade, trade.WorkplaceGood, reason));
                continue;
            }

            Building? chosen = ChooseBuilding(matching, trade, person, good, occupancy);
            if (chosen is null)
            {
                unplaced.Add(new UnplacedWorker(person.Id, person.Name, person.Trade, trade.WorkplaceGood,
                    $"No suitable workplace offering '{trade.WorkplaceGood}' was available."));
                continue;
            }

            (int, GoodFor) key = (chosen.Number, good);
            int usedBefore = occupancy.GetValueOrDefault(key, 0);
            occupancy[key] = usedBefore + 1;
            bool shared = usedBefore >= chosen.RoomFor(good);

            assigned.Add(new WorkplaceAssignment(
                PersonId: person.Id,
                PersonName: person.Name,
                Trade: person.Trade,
                BuildingNumber: chosen.Number,
                BuildingName: chosen.Name,
                BuildingKind: chosen.Kind,
                WorkplaceGood: trade.WorkplaceGood,
                SharedSlot: shared));
        }

        return new WorkplaceReport(assigned, unplaced);
    }

    private static Building? ChooseBuilding(
        List<Building> matching,
        TradeRecipe trade,
        DrawnPerson person,
        GoodFor good,
        Dictionary<(int BuildingNumber, GoodFor Good), int> occupancy)
    {
        // Score each matching building:
        // 1. Free capacity first (used < RoomFor(good)) so every open post fills before shifts share a workplace.
        // 2. Person's HomeKind matches building kind (shopkeeper works at their own shop).
        // 3. Trade's PreferredBuildingKinds order.
        // 4. Least occupied building (balances workers across multiple stalls/counters).
        // 5. Building number tie-break for total determinism.
        Building? best = null;
        (int Overflow, int KindRank, int Load, int Number) bestScore = (int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue);

        for (int i = 0; i < matching.Count; i++)
        {
            Building b = matching[i];
            int capacity = b.RoomFor(good);
            int used = occupancy.GetValueOrDefault((b.Number, good), 0);
            int overflow = used < capacity ? 0 : (used - capacity) + 1;
            int kindRank = RankBuildingKind(b.Kind, person.HomeKind, trade.PreferredBuildingKinds);
            var score = (overflow, kindRank, used, b.Number);
            if (best is null || score.CompareTo(bestScore) < 0)
            {
                best = b;
                bestScore = score;
            }
        }

        return best;
    }

    private static bool IsPreferredKind(string buildingKind, string[] preferredKinds)
    {
        for (int i = 0; i < preferredKinds.Length; i++)
        {
            if (buildingKind.Equals(preferredKinds[i], StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static int RankBuildingKind(string buildingKind, string? homeKind, string[]? preferredKinds)
    {
        if (!string.IsNullOrWhiteSpace(homeKind) && buildingKind.Equals(homeKind, StringComparison.Ordinal))
            return 0;
        if (preferredKinds is { Length: > 0 })
        {
            for (int i = 0; i < preferredKinds.Length; i++)
                if (buildingKind.Equals(preferredKinds[i], StringComparison.Ordinal))
                    return 1 + i;
            return 100;
        }
        return 10;
    }
}
