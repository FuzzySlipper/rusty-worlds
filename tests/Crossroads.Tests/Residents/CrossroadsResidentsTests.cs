using System.Numerics;
using Crossroads.Residents;
using Crossroads.Tests.Scenes;
using Crossroads.Tests.Towns;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Residents;
using RustyWorlds.Towns;
using RustyWorlds.Towns.Blocks;

namespace Crossroads.Tests.Residents;

/// <summary>
/// End-to-end proof of the public <see cref="RustyWorlds.Residents"/> API inside Crossroads against
/// Crossroads' real body frames, shipped <c>content/people/*.glb</c> assets, and real <see cref="Town.Buildings"/>.
/// </summary>
public sealed class CrossroadsResidentsTests
{
    private static string ContentRoot => Path.Combine(AppContext.BaseDirectory, "content");

    [Fact]
    public void WardrobeValidator_validates_catalog_and_places_against_shipped_people_glbs_on_disk()
    {
        ValidationReport report = CrossroadsWardrobe.ValidateOnDisk(ContentRoot);

        Assert.True(report.IsValid, string.Join('\n', report.Errors.Select(e => $"{e.Scope}: {e.Message}")));
        Assert.Empty(report.Errors);

        // Confirm all 4 frames and all 10 shipped near+far body GLBs are covered by the validated catalog.
        Assert.Equal(CrossroadsWardrobe.Frames.OrderBy(f => f, StringComparer.Ordinal), CrossroadsWardrobe.Catalog.Frames.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(CrossroadsWardrobe.ShippedBodies.OrderBy(b => b, StringComparer.Ordinal), CrossroadsWardrobe.Catalog.Cuts.Keys.OrderBy(k => k, StringComparer.Ordinal));
    }

    [Fact]
    public void WardrobeValidator_validates_shipped_assets_through_real_engine_content_service()
    {
        using EngineTestHost host = Loaded.Host();
        ValidationReport report = host.Call(engine => CrossroadsWardrobe.ValidateInContent(engine));

        Assert.True(report.IsValid, string.Join('\n', report.Errors.Select(e => $"{e.Scope}: {e.Message}")));
        Assert.Empty(report.Errors);
    }

    [Fact]
    public void WardrobeValidator_reports_error_when_companion_far_glb_is_missing()
    {
        Func<string, bool> diskExists = CrossroadsWardrobe.AssetExistsOnDisk(ContentRoot);
        bool MissingOneFar(string path) => !string.Equals(path, "people/weaver-far.glb", StringComparison.Ordinal) && diskExists(path);

        ValidationReport report = CrossroadsWardrobe.Validate([CrossroadsWardrobe.CreateOldVillageSpec()], MissingOneFar);

        Assert.False(report.IsValid);
        ValidationIssue error = Assert.Single(report.Errors);
        Assert.Equal("cut:weaver", error.Scope);
        Assert.Contains("people/weaver-far.glb", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WardrobeAssetLayout_WholeBody_validates_catalog_with_zero_warnings_and_plans_near_and_far_glbs_through_real_engine()
    {
        WardrobeAssetLayout layout = CrossroadsWardrobe.AssetLayout;

        // WholeBody layout omits every multi-part delegate and FitPieces hook while wiring Near/Far cut meshes directly.
        Assert.Null(layout.FaceModel);
        Assert.Null(layout.FaceTexture);
        Assert.Null(layout.FaceDryTexture);
        Assert.Null(layout.HairModel);
        Assert.Null(layout.FabricTexture);
        Assert.Null(layout.TrimTexture);
        Assert.Null(layout.HatModel);
        Assert.Null(layout.HatTexture);
        Assert.Null(layout.BeardModel);
        Assert.Null(layout.EyeTexture);
        Assert.Null(layout.FitPieces);
        Assert.NotNull(layout.FarCutModel);

        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            List<ValidationIssue> issues = [];
            WardrobeValidator.ValidateCatalog(
                CrossroadsWardrobe.Catalog,
                layout,
                CrossroadsWardrobe.AssetExistsInContent(engine),
                issues);

            // All four custom frames (tall-man, short-man, short-woman, tall-woman) pass with 0 errors AND 0 warnings.
            Assert.Empty(issues);

            IReadOnlyList<DrawnPerson> cast = CrossroadsWardrobe.GenerateCast(CrossroadsWardrobe.CreateOldVillageSpec());
            foreach (DrawnPerson resident in cast)
            {
                PersonAssemblyPlan nearPlan = PieceAssemblyPlanner.Plan(CrossroadsWardrobe.Catalog, layout, resident, PersonLod.Near);
                PersonAssemblyPlan farPlan = PieceAssemblyPlanner.Plan(CrossroadsWardrobe.Catalog, layout, resident, PersonLod.Far);

                PieceSpec nearPiece = Assert.Single(nearPlan.Pieces);
                Assert.Equal(PersonPieceSlot.Coat, nearPiece.Slot);
                Assert.Equal($"people/{resident.Cut}.glb", nearPiece.MeshPath);

                PieceSpec farPiece = Assert.Single(farPlan.Pieces);
                Assert.Equal(PersonPieceSlot.Coat, farPiece.Slot);
                Assert.Equal($"people/{resident.Cut}-far.glb", farPiece.MeshPath);

                using ContentReference nearRef = engine.Content.OpenReference(new(nearPiece.MeshPath));
                using ContentReference farRef = engine.Content.OpenReference(new(farPiece.MeshPath));
            }
        });
    }

    [Fact]
    public void PlacePeopleGenerator_is_deterministic_preserves_kept_saves_and_keeps_names_unique()
    {
        PlacePeopleSpec spec = CrossroadsWardrobe.CreateOldVillageSpec();

        IReadOnlyList<DrawnPerson> first = CrossroadsWardrobe.GenerateCast(spec);
        IReadOnlyList<DrawnPerson> second = CrossroadsWardrobe.GenerateCast(spec);

        Assert.Equal(12, first.Count);
        Assert.Equal(first, second);

        // Unique IDs and case-insensitive unique names across the entire cast.
        Assert.Equal(first.Count, first.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(first.Count, first.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        // Named pins, guards with livery/allegiance, female beard suppression, and outsider separation.
        DrawnPerson ada = first.Single(p => p.Id == "ada");
        Assert.Equal("Ada Kettle", ada.Name);
        Assert.Equal("tall-woman", ada.Frame);
        Assert.Equal("maid", ada.Cut);
        Assert.Equal("none", ada.Beard);
        Assert.Equal("linen_kerchief", ada.Trait("scarf"));

        DrawnPerson holm = first.Single(p => p.Id == "holm");
        Assert.True(holm.IsGuard);
        Assert.Equal("parish_watch", holm.Set);
        Assert.Equal("navy", holm.Livery);
        Assert.Equal("navy", holm.Colour);
        Assert.Equal("valley", holm.Allegiance);
        Assert.Equal("valley", PlacePeopleGenerator.PerceivedSideOf(CrossroadsWardrobe.Catalog, holm));

        DrawnPerson rafe = first.Single(p => p.Id == "rafe");
        Assert.True(rafe.IsOutsider);
        Assert.Equal("moor", rafe.People);
        Assert.Equal("valley", rafe.Allegiance);
        Assert.Equal("moor", PlacePeopleGenerator.PerceivedSideOf(CrossroadsWardrobe.Catalog, rafe));
        Assert.Equal("robber", rafe.Cut);
        Assert.False(rafe.HasTrait("scarf"));
        Assert.Equal("moor_drawl", rafe.Trait("dialect"));

        // Every female frame suppresses beards even when unpinned.
        foreach (DrawnPerson female in first.Where(p => p.Frame is "short-woman" or "tall-woman"))
            Assert.Equal("none", female.Beard);

        // keptById preserves saved looks verbatim even if the place spec changes underneath.
        DrawnPerson savedBram = first.Single(p => p.Id == "bram") with
        {
            Name = "Bram Saved",
            Colour = "crimson",
            Hat = "brim_short_m",
        };
        PlacePeopleSpec editedSpec = spec with
        {
            Seed = spec.Seed + 999UL,
            Named = spec.Named!.Select(n => n.Id == "bram" ? n with { Colour = "moss", Hat = "none" } : n).ToArray(),
        };
        IReadOnlyList<DrawnPerson> restored = CrossroadsWardrobe.GenerateCast(
            editedSpec,
            new Dictionary<string, DrawnPerson>(StringComparer.Ordinal) { ["bram"] = savedBram });

        Assert.Equal(savedBram, restored.Single(p => p.Id == "bram"));
    }

    [Fact]
    public void PlacePeopleGenerator_insertion_and_addition_stability_leaves_existing_residents_unchanged()
    {
        PlacePeopleSpec baselineSpec = CrossroadsWardrobe.CreateOldVillageSpec();
        IReadOnlyList<DrawnPerson> baseline = CrossroadsWardrobe.GenerateCast(baselineSpec);

        // Insert a new named resident at the front and add another counted farmhand + watchman.
        PlaceResidentSpec inserted = new(Id: "new_weaver", Trade: "shopkeeper", Frame: "tall-woman", Cut: "weaver");
        PlacePeopleSpec expandedSpec = baselineSpec with
        {
            Named = [inserted, .. baselineSpec.Named!],
            Trades = new Dictionary<string, int>(baselineSpec.Trades!, StringComparer.Ordinal)
            {
                ["farmhand"] = baselineSpec.Trades!["farmhand"] + 2,
                ["watch"] = baselineSpec.Trades["watch"] + 1,
            },
        };

        IReadOnlyList<DrawnPerson> expanded = CrossroadsWardrobe.GenerateCast(expandedSpec);
        Assert.Equal(baseline.Count + 4, expanded.Count);

        Dictionary<string, DrawnPerson> expandedById = expanded.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (DrawnPerson original in baseline)
        {
            Assert.True(expandedById.TryGetValue(original.Id, out DrawnPerson? after), $"Missing original resident '{original.Id}'.");
            // Every physical, wardrobe, ancestry, and trait attribute is strictly unchanged on insertion/addition.
            Assert.Equal(original with { Name = after.Name }, after);
        }

        // Addition stability on a candidate pool: adding a new scarf option only changes residents who pick the new option.
        TraitGroupSpec originalScarf = CrossroadsWardrobe.Catalog.TraitGroups!["scarf"];
        Dictionary<string, IReadOnlyDictionary<string, double>> expandedWeights = new(StringComparer.Ordinal);
        foreach ((string origin, IReadOnlyDictionary<string, double> table) in originalScarf.WeightsByOrigin)
        {
            Dictionary<string, double> copy = new(table, StringComparer.Ordinal) { ["velvet_tippet"] = 18.0 };
            expandedWeights[origin] = copy;
        }
        TraitGroupSpec expandedScarf = originalScarf with
        {
            Values = new HashSet<string>([.. originalScarf.Values, "velvet_tippet"], StringComparer.Ordinal),
            WeightsByOrigin = expandedWeights,
        };
        WardrobeCatalog expandedCatalog = CrossroadsWardrobe.Catalog with
        {
            TraitGroups = new Dictionary<string, TraitGroupSpec>(CrossroadsWardrobe.Catalog.TraitGroups, StringComparer.Ordinal)
            {
                ["scarf"] = expandedScarf,
            },
        };

        // Test over a large procedural crowd so we see both unchanged residents and newly drawn velvet_tippet wearers.
        PlacePeopleSpec crowdSpec = baselineSpec with { Trades = new Dictionary<string, int>(StringComparer.Ordinal) { ["farmhand"] = 40 } };
        IReadOnlyList<DrawnPerson> beforeCrowd = CrossroadsWardrobe.GenerateCast(crowdSpec);
        IReadOnlyList<DrawnPerson> afterCrowd = CrossroadsWardrobe.GenerateCast(crowdSpec, catalog: expandedCatalog);

        int switchedToNew = 0;
        for (int i = 0; i < beforeCrowd.Count; i++)
        {
            string? beforeTrait = beforeCrowd[i].Trait("scarf");
            string? afterTrait = afterCrowd[i].Trait("scarf");
            if (!string.Equals(beforeTrait, afterTrait, StringComparison.Ordinal))
            {
                Assert.Equal("velvet_tippet", afterTrait);
                switchedToNew++;
            }
        }
        Assert.True(switchedToNew > 0, "Expected at least one resident in a 40-person crowd to pick the added scarf option.");
    }

    [Fact]
    public void RedressForTrade_preserves_identity_body_and_custom_traits_while_issuing_new_wardrobe()
    {
        PlacePeopleSpec spec = CrossroadsWardrobe.CreateOldVillageSpec();
        IReadOnlyList<DrawnPerson> cast = CrossroadsWardrobe.GenerateCast(spec);

        // Finn is a bearded tall-man smith; enlist him into the parish watch on night shift.
        DrawnPerson finn = cast.Single(p => p.Id == "finn");
        Assert.False(finn.IsGuard);
        Assert.Equal("full", finn.Beard);

        DrawnPerson enlisted = CrossroadsWardrobe.Redress(spec, finn, newTradeKey: "watch", newShift: "night");

        Assert.Equal(finn.Id, enlisted.Id);
        Assert.Equal(finn.Name, enlisted.Name);
        Assert.Equal(finn.Frame, enlisted.Frame);
        Assert.Equal(finn.Face, enlisted.Face);
        Assert.Equal(finn.Hair, enlisted.Hair);
        Assert.Equal(finn.Ink, enlisted.Ink);
        Assert.Equal(finn.Eyes, enlisted.Eyes);
        Assert.Equal(finn.Build, enlisted.Build);
        Assert.Equal(finn.HeightCm, enlisted.HeightCm);
        Assert.Equal(finn.Beard, enlisted.Beard);
        Assert.Equal(finn.People, enlisted.People);
        Assert.Equal(finn.Traits, enlisted.Traits);

        Assert.Equal("watch", enlisted.Trade);
        Assert.Equal("night", enlisted.Shift);
        Assert.True(enlisted.IsGuard);
        Assert.Equal("parish_watch", enlisted.Set);
        Assert.Equal("guard", enlisted.Cut);
        Assert.Equal("navy", enlisted.Livery);
        Assert.Equal("navy", enlisted.Colour);

        // Rafe had scarf explicitly opted out ("plain") and dialect = "moor_drawl"; redressing him preserves absence and presence.
        DrawnPerson rafe = cast.Single(p => p.Id == "rafe");
        DrawnPerson rafeFarmhand = CrossroadsWardrobe.Redress(spec, rafe, newTradeKey: "farmhand");
        Assert.False(rafeFarmhand.HasTrait("scarf"));
        Assert.Equal("moor_drawl", rafeFarmhand.Trait("dialect"));
        Assert.Equal("farmhand", rafeFarmhand.Trade);
    }

    [Fact]
    public void Custom_trait_weight_adjuster_and_trade_affinities_work_through_public_API()
    {
        PlacePeopleSpec baseSpec = CrossroadsWardrobe.CreateOldVillageSpec() with { Outsiders = null, Trades = null };

        // Same resident IDs drawn young vs older: WeightAdjuster boosts wool_scarf monotonically for Older adults.
        PlacePeopleSpec youngSpec = baseSpec with
        {
            Named = [.. Enumerable.Range(0, 60).Select(i => new PlaceResidentSpec(Id: $"age_probe_{i}", Trade: "farmhand", Age: "young"))],
        };
        PlacePeopleSpec olderSpec = baseSpec with
        {
            Named = [.. Enumerable.Range(0, 60).Select(i => new PlaceResidentSpec(Id: $"age_probe_{i}", Trade: "farmhand", Age: "older"))],
        };

        IReadOnlyList<DrawnPerson> youngCrowd = CrossroadsWardrobe.GenerateCast(youngSpec);
        IReadOnlyList<DrawnPerson> olderCrowd = CrossroadsWardrobe.GenerateCast(olderSpec);

        int youngWool = youngCrowd.Count(p => p.Trait("scarf") == "wool_scarf");
        int olderWool = olderCrowd.Count(p => p.Trait("scarf") == "wool_scarf");
        Assert.True(olderWool > youngWool, $"Expected older residents to wear wool_scarf more often ({olderWool} vs {youngWool}).");
        for (int i = 0; i < youngCrowd.Count; i++)
        {
            if (youngCrowd[i].Trait("scarf") == "wool_scarf")
                Assert.Equal("wool_scarf", olderCrowd[i].Trait("scarf"));
        }

        // Same resident IDs drawn as farmhand (affinity 1.0) vs shopkeeper (scarf affinity 2.0):
        // shopkeepers carry a non-absent scarf strictly more often.
        PlacePeopleSpec shopSpec = baseSpec with
        {
            Named = [.. Enumerable.Range(0, 60).Select(i => new PlaceResidentSpec(Id: $"age_probe_{i}", Trade: "shopkeeper", Age: "young"))],
        };
        IReadOnlyList<DrawnPerson> shopCrowd = CrossroadsWardrobe.GenerateCast(shopSpec);
        int farmhandScarves = youngCrowd.Count(p => p.HasTrait("scarf"));
        int shopkeeperScarves = shopCrowd.Count(p => p.HasTrait("scarf"));
        Assert.True(shopkeeperScarves > farmhandScarves,
            $"Expected shopkeeper TraitAffinities to increase scarf wear ({shopkeeperScarves} vs {farmhandScarves}).");

        // All generated scarf and dialect values belong to their declared TraitGroupSpec value sets.
        TraitGroupSpec scarfGroup = CrossroadsWardrobe.Catalog.TraitGroups!["scarf"];
        TraitGroupSpec dialectGroup = CrossroadsWardrobe.Catalog.TraitGroups["dialect"];
        foreach (DrawnPerson person in youngCrowd.Concat(olderCrowd).Concat(shopCrowd))
        {
            if (person.Trait("scarf") is string scarf) Assert.Contains(scarf, scarfGroup.Values);
            if (person.Trait("dialect") is string dialect) Assert.Contains(dialect, dialectGroup.Values);
        }
    }

    [Fact]
    public void Unique_name_resolution_never_steals_pinned_or_saved_names_on_collision()
    {
        PlacePeopleSpec spec = CrossroadsWardrobe.CreateOldVillageSpec();
        IReadOnlyList<DrawnPerson> baseline = CrossroadsWardrobe.GenerateCast(spec);

        // Find the generated name of the first procedural farmhand, then hand-pin that exact name onto a new named resident.
        DrawnPerson procedural = baseline.First(p => p.Id.StartsWith($"{spec.Place}/p-", StringComparison.Ordinal));
        PlacePeopleSpec collidingSpec = spec with
        {
            Named = [.. spec.Named!, new PlaceResidentSpec(Id: "claimant", Trade: "farmhand", Name: procedural.Name)],
        };

        IReadOnlyList<DrawnPerson> resolved = CrossroadsWardrobe.GenerateCast(collidingSpec);

        Assert.Equal(procedural.Name, resolved.Single(p => p.Id == "claimant").Name);
        DrawnPerson moved = resolved.Single(p => p.Id == procedural.Id);
        Assert.NotEqual(procedural.Name, moved.Name);
        Assert.Equal(resolved.Count, resolved.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void PieceAssemblyPlanner_enforces_lod_hysteresis_whole_body_far_cut_and_far_first_preloads()
    {
        PersonLodTuning tuning = CrossroadsWardrobe.DefaultLodTuning;

        // Hysteresis band [19m, 22m]: staying Near at 21m, switching to Far past 22m, staying Far at 20m, returning to Near within 19m, culled past 115m.
        Assert.Equal(PersonLod.Near, CrossroadsWardrobe.ChooseLod(null, 15f * 15f, tuning));
        Assert.Equal(PersonLod.Near, CrossroadsWardrobe.ChooseLod(PersonLod.Near, 21f * 21f, tuning));
        Assert.Equal(PersonLod.Far, CrossroadsWardrobe.ChooseLod(PersonLod.Near, 22.5f * 22.5f, tuning));
        Assert.Equal(PersonLod.Far, CrossroadsWardrobe.ChooseLod(PersonLod.Far, 20f * 20f, tuning));
        Assert.Equal(PersonLod.Near, CrossroadsWardrobe.ChooseLod(PersonLod.Far, 18.5f * 18.5f, tuning));
        Assert.Null(CrossroadsWardrobe.ChooseLod(PersonLod.Far, 120f * 120f, tuning));

        Assert.Null(CrossroadsWardrobe.AssetLayout.FitPieces);

        PlacePeopleSpec spec = CrossroadsWardrobe.CreateOldVillageSpec();
        IReadOnlyList<DrawnPerson> cast = CrossroadsWardrobe.GenerateCast(spec);

        // WholeBody + FarCutModel emits a single whole-body Coat piece per resident at both Near and Far without FitPieces hacks.
        foreach (DrawnPerson resident in cast)
        {
            PersonAssemblyPlan nearPlan = CrossroadsWardrobe.PlanAssembly(resident, PersonLod.Near);
            PersonAssemblyPlan farPlan = CrossroadsWardrobe.PlanAssembly(resident, PersonLod.Far);

            PieceSpec nearBody = Assert.Single(nearPlan.Pieces);
            Assert.Equal(PersonPieceSlot.Coat, nearBody.Slot);
            Assert.Equal(CrossroadsWardrobe.NearModel(resident.Cut), nearBody.MeshPath);
            Assert.Equal([resident.Build], nearBody.MorphTargets);

            PieceSpec farBody = Assert.Single(farPlan.Pieces);
            Assert.Equal(PersonPieceSlot.Coat, farBody.Slot);
            Assert.Equal(CrossroadsWardrobe.FarModel(resident.Cut), farBody.MeshPath);
            Assert.Equal([resident.Build], farBody.MorphTargets);
        }

        // Verify exact asset mappings for pinned residents and confirm traits remain metadata without duplicate body meshes.
        DrawnPerson ada = cast.Single(p => p.Id == "ada");
        Assert.Equal("linen_kerchief", ada.Trait("scarf"));
        Assert.Equal("people/maid.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(ada, PersonLod.Near).Pieces).MeshPath);
        Assert.Equal("people/maid-far.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(ada, PersonLod.Far).Pieces).MeshPath);

        DrawnPerson bram = cast.Single(p => p.Id == "bram");
        Assert.Equal("people/keeper.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(bram, PersonLod.Near).Pieces).MeshPath);
        Assert.Equal("people/keeper-far.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(bram, PersonLod.Far).Pieces).MeshPath);

        DrawnPerson edda = cast.Single(p => p.Id == "edda");
        Assert.Equal("wool_scarf", edda.Trait("scarf"));
        Assert.Equal("people/grandmother.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(edda, PersonLod.Near).Pieces).MeshPath);
        Assert.Equal("people/grandmother-far.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(edda, PersonLod.Far).Pieces).MeshPath);

        DrawnPerson holm = cast.Single(p => p.Id == "holm");
        Assert.Equal("people/guard.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(holm, PersonLod.Near).Pieces).MeshPath);
        Assert.Equal("people/guard-far.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(holm, PersonLod.Far).Pieces).MeshPath);

        DrawnPerson rafe = cast.Single(p => p.Id == "rafe");
        Assert.False(rafe.HasTrait("scarf"));
        Assert.Equal("moor_drawl", rafe.Trait("dialect"));
        Assert.Equal("people/robber.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(rafe, PersonLod.Near).Pieces).MeshPath);
        Assert.Equal("people/robber-far.glb", Assert.Single(CrossroadsWardrobe.PlanAssembly(rafe, PersonLod.Far).Pieces).MeshPath);

        // CollectPreloadMeshes returns exactly the deduplicated far+near body GLBs used by the cast, far strictly before near.
        string[] preloads = CrossroadsWardrobe.CollectPreloadMeshes(cast);
        string[] expectedFar = [.. cast.Select(p => CrossroadsWardrobe.FarModel(p.Cut)).Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal)];
        string[] expectedNear = [.. cast.Select(p => CrossroadsWardrobe.NearModel(p.Cut)).Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal)];
        Assert.Equal([.. expectedFar, .. expectedNear], preloads);

        Func<string, bool> diskExists = CrossroadsWardrobe.AssetExistsOnDisk(ContentRoot);
        Assert.All(preloads, path => Assert.True(diskExists(path), $"Preload mesh '{path}' does not exist under content/."));
    }

    [Fact]
    public void WorkplaceMatcher_binds_every_generated_worker_to_real_OldVillage_buildings()
    {
        LaidTowns towns = new();
        LaidTown laid = OldVillage.Lay(Vector3.Zero);
        towns.Add(laid);
        Town town = new RustyWorlds.Towns.Towns(towns, new NoTownRules())[laid.Name];

        PlacePeopleSpec spec = CrossroadsWardrobe.CreateOldVillageSpec();
        IReadOnlyList<DrawnPerson> cast = CrossroadsWardrobe.GenerateCast(spec);

        WorkplaceReport report = CrossroadsWardrobe.MatchWorkplaces(cast, town);

        Assert.True(report.AllPlaced, string.Join('\n', report.Unplaced.Select(u => $"{u.PersonId}: {u.Reason}")));
        Assert.Empty(report.Unplaced);
        // 12 residents total minus 1 drifter (NeedsWorkplace == false) = 11 bound workers.
        Assert.Equal(11, report.Assigned.Count);
        Assert.DoesNotContain(report.Assigned, a => a.PersonId == "rafe");

        // Named specialists land in their exact Crossroads town buildings with zero slot overflow.
        Assert.Equal("inn", report.Assigned.Single(a => a.PersonId == "ada").BuildingKind);
        Assert.Equal("shop", report.Assigned.Single(a => a.PersonId == "bram").BuildingKind);
        Assert.Equal("bakery", report.Assigned.Single(a => a.PersonId == "edda").BuildingKind);
        Assert.Equal("smithy", report.Assigned.Single(a => a.PersonId == "finn").BuildingKind);
        Assert.Equal("guardhouse", report.Assigned.Single(a => a.PersonId == "holm").BuildingKind);
        Assert.All(report.Assigned, a => Assert.False(a.SharedSlot));

        // Burning The Kettle (building 1, the sole building offering Good.GuestBed) causes innkeepers to report explicitly as Unplaced.
        town.Say(towns.Burn(laid.Name, 1, burnt: true));
        WorkplaceReport afterFire = CrossroadsWardrobe.MatchWorkplaces(cast, town);

        Assert.False(afterFire.AllPlaced);
        Assert.Equal(2, afterFire.Unplaced.Count);
        Assert.All(afterFire.Unplaced, u =>
        {
            Assert.Equal("innkeeper", u.Trade);
            Assert.Equal("guest_bed", u.WorkplaceGood);
            Assert.Contains("guest_bed", u.Reason, StringComparison.Ordinal);
        });
        Assert.Equal(9, afterFire.Assigned.Count);
    }

    [Fact]
    public void WorkplaceMatcher_requirePreferredBuildingKind_reports_smith_unplaced_when_smithy_is_unavailable_while_default_falls_back()
    {
        LaidTowns towns = new();
        LaidTown laid = OldVillage.Lay(Vector3.Zero);
        towns.Add(laid);
        Town town = new RustyWorlds.Towns.Towns(towns, new NoTownRules())[laid.Name];

        IReadOnlyList<DrawnPerson> cast = CrossroadsWardrobe.GenerateCast(CrossroadsWardrobe.CreateOldVillageSpec());

        // Sanity check: while the smithy (building 2) stands, Finn the smith lands there under both modes.
        WorkplaceReport initial = WorkplaceMatcher.Match(
            cast,
            CrossroadsWardrobe.Catalog,
            town.Buildings,
            CrossroadsWardrobe.WorkplaceGoods,
            requirePreferredBuildingKind: true);
        Assert.True(initial.AllPlaced);
        Assert.Equal("smithy", initial.Assigned.Single(a => a.PersonId == "finn").BuildingKind);

        // Burn the smithy (building 2) so no "smithy" offers Good.Work, while the barn, shop, bakery, guardhouse, and open posts still do.
        town.Say(towns.Burn(laid.Name, 2, burnt: true));

        // Strict mode: Finn is reported Unplaced rather than reassigned into an unrelated building like the barn.
        WorkplaceReport strictAfterBurn = WorkplaceMatcher.Match(
            cast,
            CrossroadsWardrobe.Catalog,
            town.Buildings,
            CrossroadsWardrobe.WorkplaceGoods,
            requirePreferredBuildingKind: true);
        Assert.False(strictAfterBurn.AllPlaced);
        UnplacedWorker unplacedSmith = Assert.Single(strictAfterBurn.Unplaced);
        Assert.Equal("finn", unplacedSmith.PersonId);
        Assert.Equal("smith", unplacedSmith.Trade);
        Assert.Equal("work", unplacedSmith.WorkplaceGood);
        Assert.Contains("smithy", unplacedSmith.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain(strictAfterBurn.Assigned, a => a.PersonId == "finn");
        Assert.Equal(10, strictAfterBurn.Assigned.Count);

        // Default mode (requirePreferredBuildingKind: false): Finn still falls back to another building offering Good.Work.
        WorkplaceReport fallbackAfterBurn = WorkplaceMatcher.Match(
            cast,
            CrossroadsWardrobe.Catalog,
            town.Buildings,
            CrossroadsWardrobe.WorkplaceGoods);
        Assert.True(fallbackAfterBurn.AllPlaced, string.Join('\n', fallbackAfterBurn.Unplaced.Select(u => $"{u.PersonId}: {u.Reason}")));
        Assert.Empty(fallbackAfterBurn.Unplaced);
        WorkplaceAssignment fallbackSmith = fallbackAfterBurn.Assigned.Single(a => a.PersonId == "finn");
        Assert.NotEqual("smithy", fallbackSmith.BuildingKind);
        Assert.Equal(11, fallbackAfterBurn.Assigned.Count);

        // Same behaviour when the smithy building is removed outright from Town.Buildings.
        Building[] withoutSmithy = [.. town.Buildings.Where(b => !string.Equals(b.Kind, "smithy", StringComparison.Ordinal))];
        WorkplaceReport strictWithoutSmithy = CrossroadsWardrobe.MatchWorkplaces(cast, withoutSmithy, requirePreferredBuildingKind: true);
        Assert.Equal("finn", Assert.Single(strictWithoutSmithy.Unplaced).PersonId);

        WorkplaceReport fallbackWithoutSmithy = CrossroadsWardrobe.MatchWorkplaces(cast, withoutSmithy);
        Assert.True(fallbackWithoutSmithy.AllPlaced);
        Assert.NotEqual("smithy", fallbackWithoutSmithy.Assigned.Single(a => a.PersonId == "finn").BuildingKind);
    }

    [Fact]
    public void WorkplaceMatcher_binds_every_generated_worker_to_procedurally_generated_WalledVillage()
    {
        LaidTown? laid = WalledVillage.Lay(WalledVillageTests.Slope(), 1, out WhyNoTown? why);
        Assert.True(laid is not null, why?.Says);

        LaidTowns towns = new();
        towns.Add(laid!);
        Town town = new RustyWorlds.Towns.Towns(towns, new NoTownRules())[laid.Name];

        PlacePeopleSpec spec = CrossroadsWardrobe.CreateWalledVillageSpec(1);
        IReadOnlyList<DrawnPerson> cast = CrossroadsWardrobe.GenerateCast(spec);

        WorkplaceReport report = CrossroadsWardrobe.MatchWorkplaces(cast, town);

        Assert.True(report.AllPlaced, string.Join('\n', report.Unplaced.Select(u => $"{u.PersonId}: {u.Reason}")));
        Assert.Empty(report.Unplaced);
        Assert.Equal("town inn", report.Assigned.Single(a => a.PersonId == "walled_innkeeper").BuildingKind);
        Assert.Equal("town smithy", report.Assigned.Single(a => a.PersonId == "walled_smith").BuildingKind);
        Assert.Equal("guard post", report.Assigned.Single(a => a.PersonId == "walled_captain").BuildingKind);
        Assert.DoesNotContain(report.Assigned, a => a.PersonId == "walled_visitor");

        // When no buildings offer any workplace good (e.g., residential cottages only), every workplace trade is reported Unplaced.
        Building[] cottagesOnly = [new(100, "cottage 1", "cottage", HouseKind.Of("cottage").Rooms)];
        WorkplaceReport noWorkplaces = CrossroadsWardrobe.MatchWorkplaces(cast, cottagesOnly);

        Assert.False(noWorkplaces.AllPlaced);
        Assert.Empty(noWorkplaces.Assigned);
        Assert.Equal(cast.Count(p => CrossroadsWardrobe.Catalog.Trades[p.Trade].NeedsWorkplace), noWorkplaces.Unplaced.Count);
    }

    private sealed class NoTownRules : ITownRules;
}
