using System.Globalization;

namespace RustyWorlds.Residents;

/// <summary>
/// Deterministically generates stable <see cref="DrawnPerson"/> rosters from a <see cref="PlacePeopleSpec"/>
/// and a <see cref="WardrobeCatalog"/>.
/// <list type="bullet">
/// <item><description><see cref="PlacePeopleSpec.Named"/> residents always come first with their explicit IDs; <see cref="PlacePeopleSpec.Trades"/> counts generate additional residents with stable opaque birth IDs from <see cref="CountedResidentId"/>.</description></item>
/// <item><description>Every physical, wardrobe, ancestry, and custom trait attribute is drawn via <see cref="KeyedDraw"/> from <c>(seed, id, part, candidateKey)</c>.</description></item>
/// <item><description>Saved looks passed in <c>keptById</c> are preserved verbatim so recipe edits never re-dress a resident mid-game.</description></item>
/// <item><description>Names are guaranteed unique within a place: saved and pinned names are reserved first, then freshly drawn unnamed residents resolve ties in ordinal <see cref="DrawnPerson.Id"/> order (independent of roster list position), taking their next-best ranked name pair on collision.</description></item>
/// </list>
/// </summary>
public static class PlacePeopleGenerator
{
    private static readonly (string Key, double Weight)[] DefaultAgeWeights =
    [
        ("young", 25.0),
        ("adult", 50.0),
        ("older", 25.0),
    ];

    private static readonly (string Key, double Weight)[] DefaultMeansWeights =
    [
        ("humble", 20.0),
        ("modest", 45.0),
        ("comfortable", 28.0),
        ("wealthy", 7.0),
    ];

    /// <summary>
    /// Builds the stable opaque birth ID for counted trade slot <paramref name="ordinal"/> (1-based).
    /// Encodes only where the person was first drawn (<paramref name="placeId"/>) plus a deterministic 48-bit token
    /// hashed from <c>(placeId, tradeKey, ordinal)</c>, so it never embeds their job and survives later trade changes,
    /// while adding another trade or increasing counts never shifts anyone else's ID.
    /// </summary>
    /// <param name="placeId">Place identifier where the resident is generated.</param>
    /// <param name="tradeKey">Trade key of the counted slot.</param>
    /// <param name="ordinal">1-based ordinal within the trade count.</param>
    /// <returns>An opaque, deterministic resident identifier.</returns>
    public static string CountedResidentId(string placeId, string tradeKey, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(placeId);
        ArgumentNullException.ThrowIfNull(tradeKey);
        ulong token = KeyedDraw.Hash(0x50454F504C455F31UL, placeId, tradeKey, ordinal.ToString(CultureInfo.InvariantCulture));
        return string.Create(CultureInfo.InvariantCulture, $"{placeId}/p-{(token & 0xFFFF_FFFF_FFFFUL):x12}");
    }

    /// <summary>
    /// Derives the side a witness takes <paramref name="person"/> for purely from the clothes they wear
    /// (their wardrobe set's district/owner), never duplicating allegiance on the coat recipe.
    /// </summary>
    /// <param name="catalog">Wardrobe catalog containing dress sets.</param>
    /// <param name="person">Resident whose visible side is inspected.</param>
    /// <returns>The set's <see cref="DressSetSpec.District"/> when non-empty, otherwise <see cref="DrawnPerson.Set"/>.</returns>
    public static string PerceivedSideOf(WardrobeCatalog catalog, DrawnPerson person)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(person);
        if (catalog.Sets.TryGetValue(person.Set, out DressSetSpec? set) && !string.IsNullOrWhiteSpace(set.District))
            return set.District;
        return person.Set;
    }

    /// <summary>
    /// Generates all residents of <paramref name="place"/>.
    /// Entries present in <paramref name="keptById"/> are returned unchanged so an active save keeps what was drawn.
    /// </summary>
    /// <param name="catalog">Wardrobe, trade, ancestry, trait, and naming catalog.</param>
    /// <param name="place">Declarative place population specification.</param>
    /// <param name="keptById">Optional saved residents keyed by <see cref="DrawnPerson.Id"/> to preserve verbatim.</param>
    /// <returns>The generated roster with unique names across the place.</returns>
    public static IReadOnlyList<DrawnPerson> Generate(
        WardrobeCatalog catalog,
        PlacePeopleSpec place,
        IReadOnlyDictionary<string, DrawnPerson>? keptById = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(place);

        List<(PlaceResidentSpec Spec, bool FromNamed)> specs = BuildResidentSpecs(place);
        DrawnPerson[] results = new DrawnPerson[specs.Count];
        bool[] needsGeneratedName = new bool[specs.Count];
        HashSet<string> reservedNames = new(StringComparer.OrdinalIgnoreCase);

        // Pass 1: preserve kept (saved) looks and draw all non-name traits independently per person ID.
        // Reserve saved and hand-pinned names before resolving any generated names so insertions never steal them.
        for (int i = 0; i < specs.Count; i++)
        {
            PlaceResidentSpec spec = specs[i].Spec;
            if (keptById is not null && keptById.TryGetValue(spec.Id, out DrawnPerson? kept))
            {
                results[i] = kept;
                reservedNames.Add(kept.Name);
                continue;
            }

            DrawnPerson drawn = DrawOne(catalog, place, spec, resolvedName: spec.Name);
            results[i] = drawn;
            if (!string.IsNullOrWhiteSpace(spec.Name))
                reservedNames.Add(drawn.Name);
            else
                needsGeneratedName[i] = true;
        }

        // Pass 2: assign unique generated names in deterministic ordinal Id order, completely independent of roster list order.
        // Saved and pinned names were reserved in Pass 1 so they are never stolen; among fresh draws, the lexically earlier Id
        // keeps its top ranked pair and any later Id takes its next-best available pair.
        List<int> unnamedIndices = [];
        for (int i = 0; i < specs.Count; i++)
            if (needsGeneratedName[i]) unnamedIndices.Add(i);
        unnamedIndices.Sort((a, b) => string.CompareOrdinal(results[a].Id, results[b].Id));

        for (int k = 0; k < unnamedIndices.Count; k++)
        {
            int idx = unnamedIndices[k];
            DrawnPerson person = results[idx];
            string uniqueName = DrawUniqueName(catalog, place.Seed, person.Id, person.People, person.Frame, reservedNames);
            reservedNames.Add(uniqueName);
            results[idx] = person with { Name = uniqueName };
        }

        return results;
    }

    /// <summary>
    /// Draws a single person fresh from the current recipes and <paramref name="place"/> seed.
    /// Does not consult any other resident.
    /// </summary>
    /// <param name="catalog">Wardrobe, trade, ancestry, trait, and naming catalog.</param>
    /// <param name="place">Place specification providing seed, default people, guard set, and outsider mix.</param>
    /// <param name="spec">Partial resident specification (omitted fields are drawn deterministically).</param>
    /// <param name="resolvedName">Optional pre-resolved name; drawn from the name pool when omitted.</param>
    /// <returns>A fully resolved <see cref="DrawnPerson"/>.</returns>
    public static DrawnPerson DrawOne(
        WardrobeCatalog catalog,
        PlacePeopleSpec place,
        PlaceResidentSpec spec,
        string? resolvedName = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(spec);

        if (!catalog.Trades.TryGetValue(spec.Trade, out TradeRecipe? trade))
            throw new InvalidOperationException($"Unknown trade '{spec.Trade}' for resident '{spec.Id}' in '{place.Place}'.");

        string id = spec.Id;
        ulong seed = place.Seed;
        bool isGuard = trade.Guard;

        // 1. People (cultural origin) — strictly separate from allegiance.
        string people;
        bool isOutsider;
        if (!string.IsNullOrWhiteSpace(spec.People))
        {
            people = spec.People;
            isOutsider = !string.Equals(people, place.People, StringComparison.Ordinal);
        }
        else if (!isGuard
            && place.Outsiders is { Share: > 0.0, From.Count: > 0 } outsiders
            && KeyedDraw.Chance(seed, id, "outsider", outsiders.Share))
        {
            people = KeyedDraw.PickWeighted(seed, id, "people", BuildWeights(outsiders.From));
            isOutsider = !string.Equals(people, place.People, StringComparison.Ordinal);
        }
        else
        {
            people = place.People;
            isOutsider = false;
        }

        // 2. Ancestry — origin supplies a distribution, never a hard rule; a pinned ancestry trait can also infer ancestry.
        string ancestry = ResolveAncestry(catalog, seed, id, people, spec);
        AncestrySpec? ancestrySpec = catalog.Ancestries?.GetValueOrDefault(ancestry);

        // 3. Actual allegiance — independent of people and coat.
        string allegiance = !string.IsNullOrWhiteSpace(spec.Allegiance)
            ? spec.Allegiance
            : isGuard
                ? place.Guard?.Allegiance ?? place.Allegiance ?? place.People
                : place.Allegiance ?? place.People;

        // 4. Wardrobe set and issued livery.
        string setId = !string.IsNullOrWhiteSpace(spec.Set)
            ? spec.Set
            : isGuard
                ? place.Guard?.Set ?? throw new InvalidOperationException($"Place '{place.Place}' has guard trade '{spec.Trade}' but no guard set.")
                : people;

        if (!catalog.Sets.TryGetValue(setId, out DressSetSpec? dressSet))
            throw new InvalidOperationException($"Unknown wardrobe set '{setId}' for resident '{id}' in '{place.Place}'.");

        // Apply place.Guard.Livery only when wearing the place's own guard set; overriding to another guard set
        // uses that set's own default livery unless spec.Livery is explicitly given.
        bool usesPlaceGuardSet = place.Guard is not null
            && string.Equals(setId, place.Guard.Set, StringComparison.Ordinal);
        string? livery = !string.IsNullOrWhiteSpace(spec.Livery)
            ? spec.Livery
            : usesPlaceGuardSet
                ? place.Guard!.Livery ?? dressSet.Livery
                : dressSet.Livery;

        // 5. Constrain compatible faces & frames from all pinned pieces (frame, face, hair, cut, hat, build, beard)
        // so partial overrides like a hair-only pin never draw an incompatible frame or skull.
        string[] compatibleFaces = ResolveCompatibleFaces(catalog, spec, id, place.Place);
        string frame = ResolveFrame(catalog, seed, id, trade, dressSet, spec, compatibleFaces);
        FrameSpec frameSpec = catalog.Frames[frame];
        string[] frameCompatibleFaces = compatibleFaces
            .Where(faceKey => string.Equals(catalog.Faces[faceKey].Frame, frame, StringComparison.Ordinal))
            .ToArray();
        if (frameCompatibleFaces.Length == 0)
            throw new InvalidOperationException(
                $"Pinned pieces for resident '{id}' in '{place.Place}' leave no compatible face on frame '{frame}'.");

        // 6. Adult age and socio-economic means bands.
        AdultAge age = !string.IsNullOrWhiteSpace(spec.Age)
            ? ParseAge(spec.Age)
            : ParseAge(KeyedDraw.PickWeighted(seed, id, "age", ToWeightList(trade.AgeWeights, DefaultAgeWeights)));

        MeansBand means = !string.IsNullOrWhiteSpace(spec.Means)
            ? ParseMeans(spec.Means)
            : ParseMeans(KeyedDraw.PickWeighted(seed, id, "means", ToWeightList(trade.MeansWeights, DefaultMeansWeights)));

        // 7. Face, hair, ink, eyes, build, height (adult age biases face, hair, and ink weights).
        string face = !string.IsNullOrWhiteSpace(spec.Face)
            ? spec.Face
            : PickFace(catalog, seed, id, frameCompatibleFaces, age);
        FaceSpec faceSpec = catalog.Faces[face];

        string hair = !string.IsNullOrWhiteSpace(spec.Hair)
            ? spec.Hair
            : PickHair(catalog, seed, id, faceSpec, age);

        string ink = !string.IsNullOrWhiteSpace(spec.Ink)
            ? spec.Ink
            : PickInk(catalog, seed, id, faceSpec, age);

        string eyes = !string.IsNullOrWhiteSpace(spec.Eyes)
            ? spec.Eyes
            : KeyedDraw.Pick(seed, id, "eyes", catalog.Eyes);

        string build = !string.IsNullOrWhiteSpace(spec.Build)
            ? spec.Build
            : PickBuild(catalog, seed, id, frameSpec);

        int heightCm = spec.HeightCm
            ?? KeyedDraw.RangeInt(seed, id, "height", frame, frameSpec.MinHeightCm, frameSpec.MaxHeightCm);

        // 8. Garment cut, colour/livery, hat, and beard (means biases cut and hat weights within the trade's valid set).
        (string[] cuts, string[] colours, string[] hats) = ResolveTradeWardrobe(catalog, trade, dressSet, frame);

        string cut = !string.IsNullOrWhiteSpace(spec.Cut)
            ? spec.Cut
            : PickMeansWeighted(seed, id, "cut", cuts, means, catalog.CutMeans);

        string colour = !string.IsNullOrWhiteSpace(spec.Colour)
            ? spec.Colour
            : !string.IsNullOrWhiteSpace(livery)
                ? livery
                : KeyedDraw.Pick(seed, id, "colour", colours);

        string hat = !string.IsNullOrWhiteSpace(spec.Hat)
            ? spec.Hat
            : PickMeansWeighted(seed, id, "hat", hats, means, catalog.HatMeans);

        bool allowBeard = FrameAllowsBeard(catalog, frame) && ancestrySpec?.SuppressBeard != true;
        string beard = !allowBeard
            ? (!string.IsNullOrWhiteSpace(spec.Beard) ? spec.Beard : "none")
            : !string.IsNullOrWhiteSpace(spec.Beard)
                ? spec.Beard
                : PickBeard(catalog, seed, id, age);

        // 9. Game-supplied traits (ancestry-scoped weighted traits, face-derived traits, and standalone trait groups).
        TraitDrawContext traitContext = new(place, spec, trade, people, ancestry, frame, age, means, face);
        IReadOnlyDictionary<string, string>? resolvedTraits = ResolveTraits(catalog, seed, id, ancestrySpec, traitContext);

        // 10. Name (drawn if not provided).
        string name = !string.IsNullOrWhiteSpace(resolvedName)
            ? resolvedName
            : DrawSingleName(catalog, seed, id, people, frame);

        return new DrawnPerson(
            Id: id,
            Name: name,
            Trade: spec.Trade,
            Shift: spec.Shift,
            People: people,
            Allegiance: allegiance,
            Set: setId,
            Livery: livery,
            Frame: frame,
            Age: age,
            Means: means,
            Face: face,
            Hair: hair,
            Ink: ink,
            Eyes: eyes,
            Build: build,
            HeightCm: heightCm,
            StatureM: frameSpec.StatureM,
            Cut: cut,
            Colour: colour,
            Hat: hat,
            Beard: beard,
            HomeKind: spec.HomeKind,
            WorkLine: spec.WorkLine ?? trade.DefaultWorkLine,
            RestLine: spec.RestLine ?? trade.DefaultRestLine,
            IsGuard: isGuard,
            IsOutsider: isOutsider,
            Ancestry: ancestry,
            Traits: resolvedTraits);
    }

    /// <summary>
    /// Draws a single trait value from <paramref name="group"/> using origin weights, trade affinity multipliers,
    /// and the group's optional <see cref="TraitGroupSpec.WeightAdjuster"/>.
    /// Returns <see langword="null"/> when the pinned or drawn value equals <see cref="TraitGroupSpec.NoneKey"/>
    /// or no positive weights apply.
    /// </summary>
    /// <param name="group">Trait group specification.</param>
    /// <param name="seed">Place or world seed.</param>
    /// <param name="personId">Stable resident identifier.</param>
    /// <param name="people">Cultural origin key used to select the weight table.</param>
    /// <param name="trade">Trade recipe supplying optional affinity multiplier.</param>
    /// <param name="pinned">Optional explicit pinned value from a resident specification.</param>
    /// <param name="context">Optional full draw context passed to <see cref="TraitGroupSpec.WeightAdjuster"/>.</param>
    /// <returns>The resolved trait value, or <see langword="null"/> when unmarked.</returns>
    public static string? DrawTrait(
        TraitGroupSpec group,
        ulong seed,
        string personId,
        string people,
        TradeRecipe trade,
        string? pinned = null,
        TraitDrawContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(personId);
        ArgumentNullException.ThrowIfNull(people);
        ArgumentNullException.ThrowIfNull(trade);

        if (pinned is not null)
            return string.Equals(pinned, group.NoneKey, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(pinned)
                ? null
                : pinned;

        if (!(group.WeightsByOrigin.TryGetValue(people, out IReadOnlyDictionary<string, double>? weights)
            || group.WeightsByOrigin.TryGetValue("default", out weights)))
            return null;

        double affinity = trade.TraitAffinities is not null
            && trade.TraitAffinities.TryGetValue(group.Key, out double mult)
            ? mult
            : 1.0;

        List<(string Key, double Weight)> candidates = new(weights.Count);
        foreach (string key in weights.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            double baseWeight = weights[key];
            double effective = string.Equals(key, group.NoneKey, StringComparison.Ordinal)
                ? baseWeight
                : baseWeight * affinity;
            if (group.WeightAdjuster is not null && context is { } ctx)
                effective = group.WeightAdjuster(ctx, key, effective);
            if (effective > 0.0 && double.IsFinite(effective))
                candidates.Add((key, effective));
        }

        if (candidates.Count == 0)
            return null;

        string chosen = KeyedDraw.PickWeighted(seed, personId, group.Key, candidates);
        return string.Equals(chosen, group.NoneKey, StringComparison.Ordinal) ? null : chosen;
    }

    /// <summary>
    /// Re-dresses an existing person for a new trade while preserving their birth <see cref="DrawnPerson.Id"/>,
    /// name, body, face, hair, eyes, people, ancestry, age, and traits — enforcing that person, job, and clothes
    /// are three distinct things.
    /// </summary>
    /// <param name="catalog">Wardrobe catalog.</param>
    /// <param name="place">Place specification providing default guard/livery context.</param>
    /// <param name="person">Existing resident to redress.</param>
    /// <param name="newTradeKey">Target trade key.</param>
    /// <param name="newShift">Optional new shift override; preserves existing shift when <see langword="null"/>.</param>
    /// <param name="overrideSet">Optional wardrobe set override.</param>
    /// <param name="overrideLivery">Optional livery override.</param>
    /// <returns>The redressed resident with body, identity, ancestry, and traits preserved.</returns>
    public static DrawnPerson RedressForTrade(
        WardrobeCatalog catalog,
        PlacePeopleSpec place,
        DrawnPerson person,
        string newTradeKey,
        string? newShift = null,
        string? overrideSet = null,
        string? overrideLivery = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(newTradeKey);

        Dictionary<string, string>? pinnedTraits = null;
        if (person.Traits.Count > 0 || catalog.TraitGroups is { Count: > 0 } || catalog.Ancestries is { Count: > 0 })
        {
            pinnedTraits = new Dictionary<string, string>(person.Traits, StringComparer.Ordinal);

            // Preserve absence for optional standalone trait groups so redressing never rolls a new mark.
            if (catalog.TraitGroups is not null)
            {
                foreach (TraitGroupSpec group in catalog.TraitGroups.Values)
                {
                    if (!pinnedTraits.ContainsKey(group.Key))
                        pinnedTraits[group.Key] = group.NoneKey;
                }
            }

            // Preserve absence for optional ancestry traits that explicitly allow NoneKey.
            if (catalog.Ancestries is not null
                && catalog.Ancestries.TryGetValue(person.Ancestry, out AncestrySpec? family)
                && family.Traits is not null)
            {
                foreach ((string traitKey, IReadOnlyDictionary<string, double> options) in family.Traits)
                {
                    if (!pinnedTraits.ContainsKey(traitKey) && options.ContainsKey(family.NoneKey))
                        pinnedTraits[traitKey] = family.NoneKey;
                }
            }
        }

        PlaceResidentSpec pinnedBody = new(
            Id: person.Id,
            Trade: newTradeKey,
            Name: person.Name,
            Shift: newShift ?? person.Shift,
            People: person.People,
            Allegiance: person.Allegiance,
            Set: overrideSet,
            Livery: overrideLivery,
            Frame: person.Frame,
            Age: person.Age.ToString().ToLowerInvariant(),
            Means: person.Means.ToString().ToLowerInvariant(),
            Face: person.Face,
            Hair: person.Hair,
            Ink: person.Ink,
            Eyes: person.Eyes,
            Build: person.Build,
            HeightCm: person.HeightCm,
            Beard: person.Beard,
            HomeKind: person.HomeKind,
            Ancestry: person.Ancestry,
            Traits: pinnedTraits);

        return DrawOne(catalog, place, pinnedBody, resolvedName: person.Name);
    }

    /// <summary>
    /// Collects the deduplicated, ordinal-sorted lists of valid cuts, colours, and hats for <paramref name="trade"/>
    /// in <paramref name="dressSet"/> on <paramref name="frame"/>.
    /// </summary>
    /// <param name="catalog">Wardrobe catalog.</param>
    /// <param name="trade">Trade recipe specifying role slot priority.</param>
    /// <param name="dressSet">Dress set being queried.</param>
    /// <param name="frame">Body frame key.</param>
    /// <returns>Ordinal-sorted arrays of valid cuts, colours, and hats.</returns>
    public static (string[] Cuts, string[] Colours, string[] Hats) ResolveTradeWardrobe(
        WardrobeCatalog catalog,
        TradeRecipe trade,
        DressSetSpec dressSet,
        string frame)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(trade);
        ArgumentNullException.ThrowIfNull(dressSet);
        ArgumentNullException.ThrowIfNull(frame);

        HashSet<string> cuts = new(StringComparer.Ordinal);
        HashSet<string> colours = new(StringComparer.Ordinal);
        HashSet<string> hats = new(StringComparer.Ordinal);

        if (trade.RoleSlotsByFrame.TryGetValue(frame, out string[]? slots))
        {
            foreach (string slot in slots)
            {
                if (!dressSet.Roles.TryGetValue(slot, out RoleRecipe? role)) continue;
                bool hasCompatibleCut = false;
                foreach (string c in role.Cuts)
                {
                    if (catalog.Cuts.TryGetValue(c, out CutSpec? cs) && string.Equals(cs.Frame, frame, StringComparison.Ordinal))
                    {
                        cuts.Add(c);
                        hasCompatibleCut = true;
                    }
                }
                if (!hasCompatibleCut) continue;
                foreach (string h in role.Hats)
                    if (string.Equals(h, "none", StringComparison.Ordinal)
                        || (catalog.Hats.TryGetValue(h, out HatSpec? hs) && string.Equals(hs.Frame, frame, StringComparison.Ordinal)))
                        hats.Add(h);
                if (role.Colours is { Length: > 0 })
                    foreach (string col in role.Colours) colours.Add(col);
                // Specific trades prefer the first matching role slot (exact match before fallback) so
                // supplemental slots never mix uniforms or hats with fallback roles; broad trades opt into unioning.
                if (!trade.CombineRoleSlots) break;
            }
        }

        if (colours.Count == 0 && !string.IsNullOrWhiteSpace(dressSet.Livery))
            colours.Add(dressSet.Livery);

        if (hats.Count == 0)
            hats.Add("none");

        return (
            cuts.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
            colours.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
            hats.OrderBy(k => k, StringComparer.Ordinal).ToArray());
    }

    /// <summary>Parses a case-insensitive adult age label (<c>"young"</c>, <c>"adult"</c>, or <c>"older"</c>).</summary>
    public static AdultAge ParseAge(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().ToLowerInvariant() switch
        {
            "young" => AdultAge.Young,
            "adult" => AdultAge.Adult,
            "older" => AdultAge.Older,
            _ => throw new InvalidOperationException($"Unsupported adult age '{value}'. Expected 'young', 'adult', or 'older'."),
        };
    }

    /// <summary>Parses a case-insensitive means band label (<c>"humble"</c>, <c>"modest"</c>, <c>"comfortable"</c>, or <c>"wealthy"</c>).</summary>
    public static MeansBand ParseMeans(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().ToLowerInvariant() switch
        {
            "humble" => MeansBand.Humble,
            "modest" => MeansBand.Modest,
            "comfortable" => MeansBand.Comfortable,
            "wealthy" => MeansBand.Wealthy,
            _ => throw new InvalidOperationException($"Unsupported means band '{value}'. Expected 'humble', 'modest', 'comfortable', or 'wealthy'."),
        };
    }

    internal static bool FrameAllowsBeard(WardrobeCatalog catalog, string frameKey)
    {
        if (catalog.Frames.TryGetValue(frameKey, out FrameSpec? spec) && spec.AllowsBeard is { } explicitRule)
            return explicitRule;
        return !string.Equals(frameKey, "f", StringComparison.Ordinal);
    }

    internal static List<(PlaceResidentSpec Spec, bool FromNamed)> BuildResidentSpecs(PlacePeopleSpec place)
    {
        List<(PlaceResidentSpec Spec, bool FromNamed)> specs = [];
        if (place.Named is { Length: > 0 })
        {
            for (int i = 0; i < place.Named.Length; i++)
                specs.Add((place.Named[i], true));
        }

        if (place.Trades is { Count: > 0 })
        {
            foreach (string tradeKey in place.Trades.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                int count = place.Trades[tradeKey];
                for (int ordinal = 1; ordinal <= count; ordinal++)
                {
                    string id = CountedResidentId(place.Place, tradeKey, ordinal);
                    specs.Add((new PlaceResidentSpec(Id: id, Trade: tradeKey), false));
                }
            }
        }

        return specs;
    }

    private static string ResolveAncestry(
        WardrobeCatalog catalog,
        ulong seed,
        string id,
        string people,
        PlaceResidentSpec spec)
    {
        if (!string.IsNullOrWhiteSpace(spec.Ancestry))
            return spec.Ancestry;

        // A pinned ancestry-owned trait value can infer the resident's ancestry cleanly.
        if (catalog.Ancestries is { Count: > 0 } families && spec.Traits.Count > 0)
        {
            string? inferred = InferAncestryFromTraits(families, spec.Traits);
            if (inferred is not null)
                return inferred;
        }

        if (catalog.AncestryWeights is not null
            && (catalog.AncestryWeights.TryGetValue(people, out IReadOnlyDictionary<string, double>? weights)
                || catalog.AncestryWeights.TryGetValue("default", out weights))
            && weights.Count > 0)
        {
            return KeyedDraw.PickWeighted(seed, id, "ancestry", BuildWeights(weights));
        }

        return catalog.DefaultAncestry;
    }

    private static string? InferAncestryFromTraits(
        IReadOnlyDictionary<string, AncestrySpec> families,
        IReadOnlyDictionary<string, string> pinnedTraits)
    {
        string? bestMatch = null;
        int bestMatchCount = 0;

        foreach (string ancestryKey in families.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            AncestrySpec family = families[ancestryKey];
            int matches = 0;
            foreach ((string traitKey, string traitValue) in pinnedTraits)
            {
                if (string.IsNullOrWhiteSpace(traitValue)
                    || string.Equals(traitValue, family.NoneKey, StringComparison.Ordinal))
                    continue;

                if (family.Traits is not null
                    && family.Traits.TryGetValue(traitKey, out IReadOnlyDictionary<string, double>? allowed)
                    && allowed.ContainsKey(traitValue))
                {
                    matches++;
                    continue;
                }

                if (family.FaceTraits is not null
                    && family.FaceTraits.TryGetValue(traitKey, out IReadOnlyDictionary<string, string>? byFace)
                    && byFace.Values.Contains(traitValue, StringComparer.Ordinal))
                {
                    matches++;
                }
            }

            if (matches > bestMatchCount)
            {
                bestMatchCount = matches;
                bestMatch = ancestryKey;
            }
        }

        return bestMatch;
    }

    private static IReadOnlyDictionary<string, string>? ResolveTraits(
        WardrobeCatalog catalog,
        ulong seed,
        string id,
        AncestrySpec? ancestrySpec,
        TraitDrawContext context)
    {
        IReadOnlyDictionary<string, string> pinned = context.Spec.Traits;
        Dictionary<string, string>? resolved = null;
        HashSet<string>? handled = null;

        void Set(string key, string value)
        {
            resolved ??= new Dictionary<string, string>(StringComparer.Ordinal);
            resolved[key] = value;
        }

        void MarkHandled(string key)
        {
            handled ??= new HashSet<string>(StringComparer.Ordinal);
            handled.Add(key);
        }

        // 1. Ancestry-scoped weighted traits.
        if (ancestrySpec?.Traits is { Count: > 0 } ancestryTraits)
        {
            foreach (string traitKey in ancestryTraits.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                MarkHandled(traitKey);
                if (pinned.TryGetValue(traitKey, out string? pinnedVal))
                {
                    if (!string.IsNullOrWhiteSpace(pinnedVal)
                        && !string.Equals(pinnedVal, ancestrySpec.NoneKey, StringComparison.Ordinal))
                        Set(traitKey, pinnedVal);
                    continue;
                }

                IReadOnlyDictionary<string, double> options = ancestryTraits[traitKey];
                if (options.Count == 0) continue;
                string drawn = KeyedDraw.PickWeighted(seed, id, traitKey, BuildWeights(options));
                if (!string.Equals(drawn, ancestrySpec.NoneKey, StringComparison.Ordinal))
                    Set(traitKey, drawn);
            }
        }

        // 2. Ancestry-scoped face-derived traits.
        if (ancestrySpec?.FaceTraits is { Count: > 0 } faceTraits)
        {
            foreach (string traitKey in faceTraits.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                MarkHandled(traitKey);
                if (pinned.TryGetValue(traitKey, out string? pinnedVal))
                {
                    if (!string.IsNullOrWhiteSpace(pinnedVal)
                        && !string.Equals(pinnedVal, ancestrySpec.NoneKey, StringComparison.Ordinal))
                        Set(traitKey, pinnedVal);
                    continue;
                }

                if (faceTraits[traitKey].TryGetValue(context.Face, out string? derived)
                    && !string.IsNullOrWhiteSpace(derived)
                    && !string.Equals(derived, ancestrySpec.NoneKey, StringComparison.Ordinal))
                    Set(traitKey, derived);
            }
        }

        // 3. Standalone trait groups (origin-weighted, trade-affinity-scaled, adjuster-enabled).
        if (catalog.TraitGroups is { Count: > 0 } traitGroups)
        {
            foreach (string groupKey in traitGroups.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                TraitGroupSpec group = traitGroups[groupKey];
                MarkHandled(group.Key);
                string? pinnedVal = pinned.TryGetValue(group.Key, out string? found) ? found : null;
                string? drawn = DrawTrait(group, seed, id, context.People, context.Trade, pinnedVal, context);
                if (drawn is not null)
                    Set(group.Key, drawn);
            }
        }

        // 4. Carry through any remaining explicit pins (e.g. mismatched ancestry traits) so WardrobeValidator can diagnose them.
        if (pinned.Count > 0)
        {
            string noneKey = ancestrySpec?.NoneKey ?? "plain";
            foreach ((string traitKey, string pinnedVal) in pinned)
            {
                if (handled?.Contains(traitKey) == true) continue;
                if (!string.IsNullOrWhiteSpace(pinnedVal)
                    && !string.Equals(pinnedVal, noneKey, StringComparison.Ordinal))
                    Set(traitKey, pinnedVal);
            }
        }

        return resolved;
    }

    private static string[] ResolveCompatibleFaces(WardrobeCatalog catalog, PlaceResidentSpec spec, string id, string place)
    {
        IEnumerable<string> candidates = !string.IsNullOrWhiteSpace(spec.Face)
            ? (catalog.Faces.ContainsKey(spec.Face)
                ? [spec.Face]
                : throw new InvalidOperationException($"Unknown face '{spec.Face}' for resident '{id}' in '{place}'."))
            : catalog.Faces.Keys;

        string? requiredFrame = null;
        void RequireFrame(string frame, string source)
        {
            if (requiredFrame is not null && !string.Equals(requiredFrame, frame, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"Incompatible pins for resident '{id}' in '{place}': {source} requires frame '{frame}' but another pin requires '{requiredFrame}'.");
            requiredFrame = frame;
        }

        if (!string.IsNullOrWhiteSpace(spec.Frame))
            RequireFrame(spec.Frame, $"frame '{spec.Frame}'");
        if (!string.IsNullOrWhiteSpace(spec.Face))
            RequireFrame(catalog.Faces[spec.Face].Frame, $"face '{spec.Face}'");
        if (!string.IsNullOrWhiteSpace(spec.Cut) && catalog.Cuts.TryGetValue(spec.Cut, out CutSpec? cutSpec))
            RequireFrame(cutSpec.Frame, $"cut '{spec.Cut}'");
        if (!string.IsNullOrWhiteSpace(spec.Hat)
            && !string.Equals(spec.Hat, "none", StringComparison.Ordinal)
            && catalog.Hats.TryGetValue(spec.Hat, out HatSpec? hatSpec))
            RequireFrame(hatSpec.Frame, $"hat '{spec.Hat}'");
        HashSet<string>? buildFrames = null;
        if (!string.IsNullOrWhiteSpace(spec.Build))
        {
            buildFrames = new HashSet<string>(StringComparer.Ordinal);
            foreach ((string fKey, FrameSpec fSpec) in catalog.Frames)
            {
                if (fSpec.Builds.Any(b => string.Equals(b.Key, spec.Build, StringComparison.Ordinal)))
                    buildFrames.Add(fKey);
            }
            if (buildFrames.Count == 0)
                throw new InvalidOperationException(
                    $"Unknown build '{spec.Build}' for resident '{id}' in '{place}'.");
            if (requiredFrame is not null && !buildFrames.Contains(requiredFrame))
                throw new InvalidOperationException(
                    $"Incompatible pins for resident '{id}' in '{place}': build '{spec.Build}' does not belong to frame '{requiredFrame}'.");
        }

        List<string> matched = [];
        foreach (string faceKey in candidates.OrderBy(k => k, StringComparer.Ordinal))
        {
            FaceSpec face = catalog.Faces[faceKey];
            if (requiredFrame is not null && !string.Equals(face.Frame, requiredFrame, StringComparison.Ordinal)) continue;
            if (buildFrames is not null && !buildFrames.Contains(face.Frame)) continue;
            if (!string.IsNullOrWhiteSpace(spec.Beard)
                && !string.Equals(spec.Beard, "none", StringComparison.Ordinal)
                && !FrameAllowsBeard(catalog, face.Frame))
                continue;
            if (!string.IsNullOrWhiteSpace(spec.Hair) && !face.Hair.Contains(spec.Hair, StringComparer.Ordinal)) continue;
            matched.Add(faceKey);
        }

        if (matched.Count == 0)
            throw new InvalidOperationException(
                $"Pinned pieces for resident '{id}' in '{place}' match no compatible face in the catalog.");

        return [.. matched];
    }

    private static string ResolveFrame(
        WardrobeCatalog catalog,
        ulong seed,
        string id,
        TradeRecipe trade,
        DressSetSpec dressSet,
        PlaceResidentSpec spec,
        string[] compatibleFaces)
    {
        if (!string.IsNullOrWhiteSpace(spec.Frame))
        {
            if (!catalog.Frames.ContainsKey(spec.Frame))
                throw new InvalidOperationException(
                    $"Unknown frame '{spec.Frame}' for resident '{id}'.");
            if (trade.Frames is { Length: > 0 } && !Array.Exists(trade.Frames, f => string.Equals(f, spec.Frame, StringComparison.Ordinal)))
                throw new InvalidOperationException(
                    $"Frame '{spec.Frame}' is not allowed for trade '{trade.Key}' (resident '{id}').");
            return spec.Frame;
        }

        HashSet<string> faceFrames = new(compatibleFaces.Select(f => catalog.Faces[f].Frame), StringComparer.Ordinal);
        IEnumerable<string> candidates = trade.Frames is { Length: > 0 } ? trade.Frames : catalog.Frames.Keys;
        string[] supported = candidates
            .Where(fr => catalog.Frames.ContainsKey(fr)
                && faceFrames.Contains(fr)
                && (ResolveTradeWardrobe(catalog, trade, dressSet, fr).Cuts.Length > 0 || !string.IsNullOrWhiteSpace(spec.Cut)))
            .OrderBy(fr => fr, StringComparer.Ordinal)
            .ToArray();

        if (supported.Length == 0)
            throw new InvalidOperationException(
                $"Trade '{trade.Key}' has no compatible frame in wardrobe set '{dressSet.Id}' matching pinned pieces for '{id}'.");

        return KeyedDraw.Pick(seed, id, "frame", supported);
    }

    private static string PickFace(WardrobeCatalog catalog, ulong seed, string id, string[] compatibleFaces, AdultAge age)
    {
        List<(string Key, double Weight)> weighted = new(compatibleFaces.Length);
        foreach (string key in compatibleFaces)
        {
            FaceSpec face = catalog.Faces[key];
            double weight = age switch
            {
                AdultAge.Older => face.Older ? 3.5 : 1.0,
                AdultAge.Young => face.Older ? 0.35 : 3.0,
                _ => face.Older ? 0.85 : 1.5,
            };
            weighted.Add((key, weight));
        }
        return KeyedDraw.PickWeighted(seed, id, "face", weighted);
    }

    private static string PickHair(WardrobeCatalog catalog, ulong seed, string id, FaceSpec face, AdultAge age)
    {
        List<(string Key, double Weight)> weighted = new(face.Hair.Length);
        foreach (string hair in face.Hair)
        {
            bool olderHair = catalog.OlderHairs?.Contains(hair) == true;
            double weight = age switch
            {
                AdultAge.Older => olderHair ? 3.0 : 1.0,
                AdultAge.Young => olderHair ? 0.2 : 2.0,
                _ => olderHair ? 0.8 : 1.4,
            };
            weighted.Add((hair, weight));
        }
        return KeyedDraw.PickWeighted(seed, id, "hair", weighted);
    }

    private static string PickInk(WardrobeCatalog catalog, ulong seed, string id, FaceSpec face, AdultAge age)
    {
        HashSet<string> pool = new(face.Inks, StringComparer.Ordinal);
        if (age == AdultAge.Older && catalog.OlderInks is not null)
        {
            foreach (string silver in catalog.OlderInks)
                if (catalog.Inks.ContainsKey(silver)) pool.Add(silver);
        }

        List<(string Key, double Weight)> weighted = new(pool.Count);
        foreach (string ink in pool.OrderBy(k => k, StringComparer.Ordinal))
        {
            bool silver = catalog.OlderInks?.Contains(ink) == true;
            double weight = age switch
            {
                AdultAge.Older => silver ? 3.5 : 1.0,
                AdultAge.Young => silver ? 0.25 : 2.5,
                _ => silver ? 0.7 : 1.5,
            };
            weighted.Add((ink, weight));
        }
        return KeyedDraw.PickWeighted(seed, id, "ink", weighted);
    }

    private static string PickBuild(WardrobeCatalog catalog, ulong seed, string id, FrameSpec frameSpec)
    {
        List<(string Key, double Weight)> weighted = new(frameSpec.Builds.Length);
        foreach (FrameBuildSpec b in frameSpec.Builds)
        {
            double w = catalog.BodyWeights.TryGetValue(b.Key, out int raw) ? Math.Max(0, raw) : 1.0;
            weighted.Add((b.Key, w));
        }
        return KeyedDraw.PickWeighted(seed, id, "build", weighted);
    }

    private static string PickBeard(WardrobeCatalog catalog, ulong seed, string id, AdultAge age)
    {
        IReadOnlyDictionary<string, double>? ageMap = catalog.GroomingAgeMultipliers is not null
            && catalog.GroomingAgeMultipliers.TryGetValue(age, out IReadOnlyDictionary<string, double>? found)
            ? found
            : null;
        List<(string Key, double Weight)> weighted = new(catalog.Grooming.Count);
        foreach (string key in catalog.Grooming.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            double baseWeight = Math.Max(0, catalog.Grooming[key]);
            if (baseWeight <= 0.0) continue;
            double ageFactor = ageMap is not null && ageMap.TryGetValue(key, out double mult) ? mult : 1.0;
            weighted.Add((key, baseWeight * ageFactor));
        }
        return KeyedDraw.PickWeighted(seed, id, "beard", weighted);
    }

    private static string PickMeansWeighted(
        ulong seed,
        string id,
        string part,
        string[] candidates,
        MeansBand means,
        IReadOnlyDictionary<string, MeansBand>? tiers)
    {
        if (candidates.Length == 1) return candidates[0];
        List<(string Key, double Weight)> weighted = new(candidates.Length);
        foreach (string key in candidates)
        {
            double weight = 1.0;
            if (tiers is not null && tiers.TryGetValue(key, out MeansBand tier))
            {
                int gap = Math.Abs((int)tier - (int)means);
                weight = gap switch
                {
                    0 => 3.0,
                    1 => 1.5,
                    2 => 0.65,
                    _ => 0.3,
                };
            }
            weighted.Add((key, weight));
        }
        return KeyedDraw.PickWeighted(seed, id, part, weighted);
    }

    private static NamePoolSpec PoolFor(WardrobeCatalog catalog, string people)
    {
        if (catalog.Names.TryGetValue(people, out NamePoolSpec? specific)) return specific;
        if (catalog.Names.TryGetValue("default", out NamePoolSpec? fallback)) return fallback;
        throw new InvalidOperationException($"No name pool registered for '{people}' or 'default'.");
    }

    private static string[] GivenNamesFor(NamePoolSpec pool, string frame)
    {
        if (pool.GivenByFrame is not null && pool.GivenByFrame.TryGetValue(frame, out string[]? custom) && custom.Length > 0)
            return custom;
        return string.Equals(frame, "f", StringComparison.Ordinal) ? pool.FemaleGiven : pool.MaleGiven;
    }

    private static string DrawSingleName(WardrobeCatalog catalog, ulong seed, string id, string people, string frame)
    {
        NamePoolSpec pool = PoolFor(catalog, people);
        string[] given = GivenNamesFor(pool, frame);
        string first = KeyedDraw.Pick(seed, id, "given", given);
        string last = KeyedDraw.Pick(seed, id, "surname", pool.Surnames);
        return $"{first} {last}";
    }

    private static string DrawUniqueName(
        WardrobeCatalog catalog,
        ulong seed,
        string id,
        string people,
        string frame,
        HashSet<string> reservedNames)
    {
        NamePoolSpec pool = PoolFor(catalog, people);
        string[] given = KeyedDraw.RankAll(seed, id, "given", GivenNamesFor(pool, frame));
        string[] surnames = KeyedDraw.RankAll(seed, id, "surname", pool.Surnames);

        // Try top combinations in expanding rank-sum shells so the person keeps their top surname or given name whenever possible.
        int maxSum = (given.Length - 1) + (surnames.Length - 1);
        for (int sum = 0; sum <= maxSum; sum++)
        {
            int gStart = Math.Max(0, sum - (surnames.Length - 1));
            int gEnd = Math.Min(given.Length - 1, sum);
            for (int g = gStart; g <= gEnd; g++)
            {
                int s = sum - g;
                string candidate = $"{given[g]} {surnames[s]}";
                if (!reservedNames.Contains(candidate))
                    return candidate;
            }
        }

        // Exhausted every distinct given+surname pair in the pool (e.g. a huge crowd): fall back cleanly with a deterministic suffix.
        string baseName = $"{given[0]} {surnames[0]}";
        for (int n = 2; ; n++)
        {
            string fallback = string.Create(CultureInfo.InvariantCulture, $"{baseName} {n}");
            if (!reservedNames.Contains(fallback)) return fallback;
        }
    }

    private static List<(string Key, double Weight)> BuildWeights(IReadOnlyDictionary<string, double> map) =>
        map.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)).ToList();

    private static IReadOnlyList<(string Key, double Weight)> ToWeightList(
        IReadOnlyDictionary<string, int>? custom,
        (string Key, double Weight)[] fallback)
    {
        if (custom is not { Count: > 0 }) return fallback;
        return custom.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => (kv.Key, (double)kv.Value))
            .ToArray();
    }
}
