namespace RustyWorlds.Residents;

/// <summary>Distance level-of-detail tier for a piece-assembled person.</summary>
public enum PersonLod
{
    /// <summary>Full close-range assembly including beard and fine detail pieces.</summary>
    Near,

    /// <summary>Reduced long-range silhouette preserving coat, head, hat, and hatless hair.</summary>
    Far,
}

/// <summary>Named skinned piece slot on a multi-part person assembly.</summary>
public enum PersonPieceSlot
{
    /// <summary>Primary coat / body mesh below the collar.</summary>
    Coat = 0,

    /// <summary>Head and eyes mesh.</summary>
    Head = 1,

    /// <summary>Skull-fitted hair mesh.</summary>
    Hair = 2,

    /// <summary>Facial hair mesh (near LOD only).</summary>
    Beard = 3,

    /// <summary>Headwear mesh.</summary>
    Hat = 4,

    /// <summary>Game-supplied head/cranial crest or ear/horn attachment.</summary>
    Crest = 5,

    /// <summary>Game-supplied footwear attachment.</summary>
    Footwear = 6,

    /// <summary>Game-supplied ornament, accessory, or badge attachment.</summary>
    Ornament = 7,
}

/// <summary>
/// Tuning for near/far LOD hysteresis, draw culling, and on-demand piece opening budget.
/// </summary>
/// <param name="FarEnterMetres">Distance in metres beyond which a <see cref="PersonLod.Near"/> wearer switches to <see cref="PersonLod.Far"/>.</param>
/// <param name="FarLeaveMetres">Distance in metres within which a <see cref="PersonLod.Far"/> wearer switches back to <see cref="PersonLod.Near"/>.</param>
/// <param name="CullMetres">Distance in metres beyond which wearers are culled.</param>
/// <param name="MaxOpensPerFrame">Maximum number of new meshes opened per frame by a streaming renderer.</param>
public sealed record PersonLodTuning(
    float FarEnterMetres = 22.0f,
    float FarLeaveMetres = 19.0f,
    float CullMetres = 115.0f,
    int MaxOpensPerFrame = 2);

/// <summary>One shared skinned piece required to draw a person at a given <see cref="PersonLod"/>.</summary>
/// <param name="Slot">Piece slot on the assembled person.</param>
/// <param name="MeshPath">Content asset path of the piece mesh.</param>
/// <param name="AppearanceKey">Deduplicated material/appearance cache key.</param>
/// <param name="MorphTargets">Morph target names active on this piece.</param>
public sealed record PieceSpec(
    PersonPieceSlot Slot,
    string MeshPath,
    string AppearanceKey,
    string[] MorphTargets);

/// <summary>Complete, Engine-free piece plan for one <see cref="DrawnPerson"/> at one <see cref="PersonLod"/>.</summary>
/// <param name="Lod">LOD tier this plan was computed for.</param>
/// <param name="Scale">Uniform stature scale for the wearer.</param>
/// <param name="Pieces">Ordered pieces to attach for this wearer at <paramref name="Lod"/>.</param>
public sealed record PersonAssemblyPlan(
    PersonLod Lod,
    float Scale,
    PieceSpec[] Pieces);

/// <summary>Live sharing, streaming, and LOD metrics reported by a piece-based person renderer.</summary>
/// <param name="ActiveWearers">Number of currently drawn wearers.</param>
/// <param name="NearWearers">Number of wearers drawn at <see cref="PersonLod.Near"/>.</param>
/// <param name="FarWearers">Number of wearers drawn at <see cref="PersonLod.Far"/>.</param>
/// <param name="DrawnParts">Total skinned piece instances drawn across active wearers.</param>
/// <param name="DistinctMeshesLoaded">Unique mesh assets currently resident.</param>
/// <param name="DistinctTexturesLoaded">Unique texture assets currently resident.</param>
/// <param name="DistinctMaterialsCreated">Unique materials created and shared.</param>
/// <param name="DistinctAppearancesCreated">Unique appearances created and shared.</param>
/// <param name="LoadedAssetBytes">Total bytes of loaded resident assets.</param>
/// <param name="FirstPublishedMs">Milliseconds until the first wearer published.</param>
/// <param name="AllPublishedMs">Milliseconds until all queued wearers published.</param>
/// <param name="FirstPublishedStep">Simulation step at which the first wearer published.</param>
/// <param name="AllPublishedStep">Simulation step at which all queued wearers published.</param>
/// <param name="PendingWearers">Number of wearers still waiting on streaming opens.</param>
public readonly record struct PersonRenderStats(
    int ActiveWearers,
    int NearWearers,
    int FarWearers,
    int DrawnParts,
    int DistinctMeshesLoaded,
    int DistinctTexturesLoaded,
    int DistinctMaterialsCreated,
    int DistinctAppearancesCreated,
    long LoadedAssetBytes,
    double FirstPublishedMs,
    double AllPublishedMs,
    ulong FirstPublishedStep,
    ulong AllPublishedStep,
    int PendingWearers);

/// <summary>
/// Game-agnostic planner for piece-assembled people: selects near/far LOD with hysteresis,
/// builds deduplicated piece and appearance keys so wearers share meshes, textures, materials,
/// and appearances, and collects unique on-demand asset paths for trickle preloading.
/// </summary>
public static class PieceAssemblyPlanner
{
    /// <summary>Maximum number of piece slots in <see cref="PersonPieceSlot"/>.</summary>
    public const int MaxPartsPerPerson = 8;

    /// <summary>
    /// Selects <see cref="PersonLod.Near"/>, <see cref="PersonLod.Far"/>, or <see langword="null"/> (culled)
    /// using hysteresis so wearers never flicker across the near/far boundary. Allocates zero bytes.
    /// </summary>
    /// <param name="current">Current LOD of the wearer, or <see langword="null"/> if not previously visible.</param>
    /// <param name="distanceSquared">Squared distance from the viewer to the wearer in metres squared.</param>
    /// <param name="tuning">Distance hysteresis and culling thresholds.</param>
    /// <returns>The chosen <see cref="PersonLod"/>, or <see langword="null"/> if culled.</returns>
    public static PersonLod? ChooseLod(PersonLod? current, float distanceSquared, PersonLodTuning tuning)
    {
        ArgumentNullException.ThrowIfNull(tuning);

        if (distanceSquared > tuning.CullMetres * tuning.CullMetres)
            return null;

        float threshold = current == PersonLod.Far ? tuning.FarLeaveMetres : tuning.FarEnterMetres;
        return distanceSquared <= threshold * threshold ? PersonLod.Near : PersonLod.Far;
    }

    /// <summary>
    /// Computes the exact shared pieces and morph targets for <paramref name="person"/> at <paramref name="lod"/>.
    /// Near draws full face, hair, coat, beard, and hat (when those delegates are supplied on <paramref name="layout"/>).
    /// Far uses <see cref="WardrobeAssetLayout.FarCutModel"/> for the coat/body when supplied and preserves the coat
    /// outline and colours, head silhouette, and hat (dropping beard and dropping hair whenever covered by a hat).
    /// Sub-piece delegates left <see langword="null"/> on whole-body layouts are cleanly skipped.
    /// Invokes <see cref="WardrobeAssetLayout.FitPieces"/> when supplied so games can customize appearance keys
    /// or attach game-specific slots.
    /// </summary>
    /// <param name="catalog">Wardrobe catalog defining cuts, faces, and hats.</param>
    /// <param name="layout">Asset path mapping and optional game piece-fitting hook.</param>
    /// <param name="person">Resolved person to assemble.</param>
    /// <param name="lod">Target distance LOD.</param>
    /// <returns>The complete assembly plan for <paramref name="person"/> at <paramref name="lod"/>.</returns>
    public static PersonAssemblyPlan Plan(
        WardrobeCatalog catalog,
        WardrobeAssetLayout layout,
        DrawnPerson person,
        PersonLod lod)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(person);

        CutSpec cut = catalog.Cuts[person.Cut];
        FaceSpec face = catalog.Faces[person.Face];
        HatSpec? hat = string.Equals(person.Hat, "none", StringComparison.Ordinal) ? null : catalog.Hats[person.Hat];

        List<PieceSpec> pieces = new(MaxPartsPerPerson);

        // 1. Coat + body below collar (always present, near and far; uses FarCutModel at Far LOD when supplied).
        string coatMesh = lod == PersonLod.Far && layout.FarCutModel is not null
            ? layout.FarCutModel(person.Cut)
            : layout.CutModel(person.Cut);
        string coatKey = $"coat:{person.Cut}|{person.Colour}|{face.Skin}";
        pieces.Add(new PieceSpec(PersonPieceSlot.Coat, coatMesh, coatKey, [person.Build]));

        // 2. Head + eyes (present when FaceModel is supplied so face/neck silhouette stays solid from afar).
        if (layout.FaceModel is not null)
        {
            string headMesh = layout.FaceModel(person.Face);
            string headKey = $"head:{person.Face}|{person.Eyes}";
            pieces.Add(new PieceSpec(PersonPieceSlot.Head, headMesh, headKey, []));
        }

        // 3. Hair (always near; kept far only if bare-headed so hatless wearers never turn bald at far range).
        bool includeHair = lod == PersonLod.Near || hat is null;
        if (includeHair && layout.HairModel is not null)
        {
            string hairMesh = layout.HairModel(person.Face, person.Hair);
            string hairKey = $"hair:{person.Face}|{person.Hair}|{person.Ink}";
            List<string> hairMorphs = [person.Build];
            if (string.Equals(hat?.Fit, "block", StringComparison.Ordinal)) hairMorphs.Add("hat-seat");
            if (cut.BoundLegs) hairMorphs.Add("jacket");
            pieces.Add(new PieceSpec(PersonPieceSlot.Hair, hairMesh, hairKey, [.. hairMorphs]));
        }

        // 4. Beard (near only — drops cleanly at far distance).
        if (lod == PersonLod.Near && layout.BeardModel is not null && !string.Equals(person.Beard, "none", StringComparison.Ordinal))
        {
            string beardMesh = layout.BeardModel(person.Beard);
            string beardKey = $"beard:{person.Beard}|{person.Face}|{person.Ink}|{face.Skin}";
            pieces.Add(new PieceSpec(PersonPieceSlot.Beard, beardMesh, beardKey, [person.Face]));
        }

        // 5. Hat (always present near and far when HatModel is supplied so silhouette and faction headwear remain legible at distance).
        if (hat is not null && layout.HatModel is not null)
        {
            string hatMesh = layout.HatModel(person.Hat);
            string hatKey = hat.Uniform
                ? $"hat-u:{person.Hat}|{person.Colour}"
                : $"hat:{person.Hat}";
            string hatMorph = string.Equals(hat.Fit, "sewn", StringComparison.Ordinal)
                ? $"{person.Face}-{person.Hair}"
                : person.Face;
            pieces.Add(new PieceSpec(PersonPieceSlot.Hat, hatMesh, hatKey, [hatMorph]));
        }

        // Apply game-supplied fitted extras before collecting preload paths or caching appearances.
        layout.FitPieces?.Invoke(person, cut, lod, pieces);
        return new PersonAssemblyPlan(lod, person.Scale, [.. pieces]);
    }

    /// <summary>
    /// Collects the deduplicated mesh paths needed for a set of <paramref name="people"/> in deterministic preload order:
    /// far-visible pieces (coats, heads, hats, far extras) first so wearers appear quickly from afar, then near-only
    /// hair, beards, and near-only extras.
    /// </summary>
    /// <param name="catalog">Wardrobe catalog defining cuts, faces, and hats.</param>
    /// <param name="layout">Asset path mapping and optional game piece-fitting hook.</param>
    /// <param name="people">Residents to collect preload meshes for.</param>
    /// <returns>Deduplicated mesh paths ordered far-visible first, then near-only, each ordinally sorted.</returns>
    public static string[] CollectPreloadMeshes(
        WardrobeCatalog catalog,
        WardrobeAssetLayout layout,
        IEnumerable<DrawnPerson> people)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(people);

        HashSet<string> farMeshes = new(StringComparer.Ordinal);
        HashSet<string> nearOnlyMeshes = new(StringComparer.Ordinal);

        foreach (DrawnPerson person in people)
        {
            PersonAssemblyPlan farPlan = Plan(catalog, layout, person, PersonLod.Far);
            foreach (PieceSpec piece in farPlan.Pieces)
                farMeshes.Add(piece.MeshPath);

            PersonAssemblyPlan nearPlan = Plan(catalog, layout, person, PersonLod.Near);
            foreach (PieceSpec piece in nearPlan.Pieces)
                nearOnlyMeshes.Add(piece.MeshPath);
        }

        nearOnlyMeshes.ExceptWith(farMeshes);

        List<string> ordered = new(farMeshes.Count + nearOnlyMeshes.Count);
        ordered.AddRange(farMeshes.OrderBy(p => p, StringComparer.Ordinal));
        ordered.AddRange(nearOnlyMeshes.OrderBy(p => p, StringComparer.Ordinal));
        return [.. ordered];
    }
}
