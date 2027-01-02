using RustyWorlds.Residents;

namespace RustyWorlds.Tests.Residents;

public sealed class WardrobeValidatorTests
{
    [Fact]
    public void Clean_catalog_and_places_validate_with_zero_errors()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog();
        WardrobeAssetLayout layout = TestWardrobeFixture.CreateLayout();
        PlacePeopleSpec place = new(
            Place: "clean-town",
            Seed: 12,
            People: "harbour",
            Guard: new PlaceGuardSpec("harbour_watch", "navy"),
            Outsiders: new PlaceOutsidersSpec(0.2, new Dictionary<string, double> { ["highland"] = 1 }),
            Named:
            [
                new PlaceResidentSpec("n-1", "clerk", Name: "Alden Hale", Frame: "m", Face: "m_young", Hair: "short", Cut: "coat_m"),
                new PlaceResidentSpec("n-2", "gate_watch", Name: "Clara Reed", Frame: "f", Face: "f_young", Hair: "bob", Cut: "sentry_f"),
            ]);

        ValidationReport report = WardrobeValidator.ValidateAll(catalog, [place], layout, _ => true);
        Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Errors.Select(e => $"{e.Scope}: {e.Message}")));
        Assert.Empty(report.Twins);
    }

    [Fact]
    public void Catalog_validation_catches_missing_references_bad_hex_heights_assets_and_custom_assets()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog();
        WardrobeAssetLayout layout = TestWardrobeFixture.CreateLayout(
            validateCustomAssets: (cat, exists, issues) =>
            {
                if (cat.Ancestries?.TryGetValue("ceramic", out AncestrySpec? ceramic) == true
                    && ceramic.Traits?.TryGetValue("finish", out IReadOnlyDictionary<string, double>? finishes) == true)
                {
                    foreach (string finish in finishes.Keys)
                    {
                        string path = $"people/ceramic/{finish}.png";
                        if (!exists(path))
                            issues.Add(new(ValidationSeverity.Error, "ancestry:ceramic", $"Missing custom finish asset '{path}'."));
                    }
                }
            });

        // Break multiple catalog entries at once.
        WardrobeCatalog broken = baseCatalog with
        {
            Frames = new Dictionary<string, FrameSpec>(baseCatalog.Frames, StringComparer.Ordinal)
            {
                ["m"] = baseCatalog.Frames["m"] with { MinHeightCm = 100 },
            },
            Inks = new Dictionary<string, string>(baseCatalog.Inks, StringComparer.Ordinal)
            {
                ["bad_ink"] = "not-a-hex",
            },
            Cuts = new Dictionary<string, CutSpec>(baseCatalog.Cuts, StringComparer.Ordinal)
            {
                ["bad_cut"] = new("m", "Bad Cut", "f_young"),
            },
            Names = new Dictionary<string, NamePoolSpec>(StringComparer.Ordinal)
            {
                ["highland"] = baseCatalog.Names["highland"], // missing "default"
            },
        };

        ValidationReport report = WardrobeValidator.ValidateAll(
            broken,
            [],
            layout,
            path => !path.EndsWith("helm_m.glb", StringComparison.Ordinal)
                && !path.EndsWith("celadon.png", StringComparison.Ordinal));

        Assert.False(report.IsValid);
        Assert.Contains(report.Errors, e => e.Scope == "frame:m" && e.Message.Contains("outside adult bounds", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "ink:bad_ink");
        Assert.Contains(report.Errors, e => e.Scope == "cut:bad_cut" && e.Message.Contains("does not match base face", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "names" && e.Message.Contains("'default'", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Message.Contains("helm_m.glb", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "ancestry:ceramic" && e.Message.Contains("celadon.png", StringComparison.Ordinal));
    }

    [Fact]
    public void Catalog_validation_catches_missing_cuts_hats_faces_sets_trades_and_trait_table_errors()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog();
        WardrobeAssetLayout layout = TestWardrobeFixture.CreateLayout();

        Dictionary<string, DressSetSpec> brokenSets = new(baseCatalog.Sets, StringComparer.Ordinal);
        DressSetSpec harbour = brokenSets["harbour"];
        brokenSets["harbour"] = harbour with
        {
            Roles = new Dictionary<string, RoleRecipe>(harbour.Roles, StringComparer.Ordinal)
            {
                ["labour_m"] = new("Broken", ["missing_cut"], ["missing_hat"], ["missing_colour"]),
            },
        };

        Dictionary<string, TradeRecipe> brokenTrades = new(baseCatalog.Trades, StringComparer.Ordinal)
        {
            ["broken_trade"] = new(
                Key: "broken_trade",
                Label: "Broken",
                Guard: false,
                RoleSlotsByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["m"] = ["nonexistent_slot"],
                    ["f"] = ["labour_f"],
                },
                TraitAffinities: new Dictionary<string, double>(StringComparer.Ordinal)
                {
                    ["unknown_group"] = -1.0,
                }),
        };

        Dictionary<string, AncestrySpec> brokenAncestries = new(baseCatalog.Ancestries!, StringComparer.Ordinal)
        {
            ["horned"] = baseCatalog.Ancestries!["horned"] with
            {
                FaceTraits = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
                {
                    ["coat_tone"] = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["m_young"] = "wheat", // missing other faces
                    },
                },
            },
        };

        Dictionary<string, TraitGroupSpec> brokenTraitGroups = new(baseCatalog.TraitGroups!, StringComparer.Ordinal)
        {
            ["mark"] = baseCatalog.TraitGroups!["mark"] with
            {
                WeightsByOrigin = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                {
                    ["missing_origin"] = new Dictionary<string, double>(StringComparer.Ordinal)
                    {
                        ["unlisted_value"] = 0.0,
                    },
                },
            },
        };

        WardrobeCatalog broken = baseCatalog with
        {
            Faces = new Dictionary<string, FaceSpec>(baseCatalog.Faces, StringComparer.Ordinal)
            {
                ["bad_face"] = new("missing_frame", "badhex", [], ["missing_ink"]),
            },
            Sets = brokenSets,
            Trades = brokenTrades,
            Ancestries = brokenAncestries,
            TraitGroups = brokenTraitGroups,
        };

        ValidationReport report = WardrobeValidator.ValidateAll(broken, [], layout, _ => true);
        Assert.False(report.IsValid);
        Assert.Contains(report.Errors, e => e.Scope == "face:bad_face" && e.Message.Contains("unknown frame", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "set:harbour/labour_m" && e.Message.Contains("unknown cut 'missing_cut'", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "set:harbour/labour_m" && e.Message.Contains("unknown hat 'missing_hat'", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "trade:broken_trade" && e.Message.Contains("non-negative finite multiplier", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "trade:broken_trade" && e.Message.Contains("unknown trait group 'unknown_group'", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "trade:broken_trade" && e.Message.Contains("yields no cuts", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "ancestry:horned" && e.Message.Contains("No 'coat_tone' mapping", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "traitGroup:mark/missing_origin" && e.Message.Contains("Unknown origin", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope == "traitGroup:mark/missing_origin" && e.Message.Contains("Unknown value 'unlisted_value'", StringComparison.Ordinal));

        // Direct ValidatePersonFit catches missing required ancestry trait and unknown ancestry.
        PlacePeopleSpec place = new("fit-check", 1, "harbour");
        DrawnPerson validCeramic = PlacePeopleGenerator.DrawOne(baseCatalog, place, new PlaceResidentSpec("c-1", "porter", Ancestry: "ceramic"));
        DrawnPerson missingFinish = validCeramic.WithoutTrait("finish");
        List<ValidationIssue> fitIssues = [];
        WardrobeValidator.ValidatePersonFit(baseCatalog, missingFinish, layout, _ => true, "person:c-1", fitIssues);
        Assert.Contains(fitIssues, i => i.Message.Contains("Trait 'finish' value '(none)' does not fit ancestry 'ceramic'", StringComparison.Ordinal));

        List<ValidationIssue> unknownAncestryIssues = [];
        WardrobeValidator.ValidatePersonFit(baseCatalog, validCeramic with { Ancestry = "fictional" }, layout, _ => true, "person:c-2", unknownAncestryIssues);
        Assert.Contains(unknownAncestryIssues, i => i.Message.Contains("Unknown ancestry 'fictional'", StringComparison.Ordinal));
    }

    [Fact]
    public void Place_validation_catches_duplicates_frame_mismatches_heights_liveries_and_trait_errors()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog();
        WardrobeAssetLayout layout = TestWardrobeFixture.CreateLayout();

        // 1. Duplicate IDs + cross-frame pins (female frame with male cut, male hat, and beard) + bad hair for skull.
        PlacePeopleSpec badPins = new(
            Place: "bad-pins",
            Seed: 1,
            People: "harbour",
            Guard: new PlaceGuardSpec("citadel_guard", "navy"), // navy is not in citadel_guard liveries
            Named:
            [
                new PlaceResidentSpec("dup", "clerk", Frame: "f", Cut: "coat_m", Hat: "brim_m", Beard: "full"),
                new PlaceResidentSpec("dup", "clerk", Face: "f_older", Hair: "braid"),
            ]);

        ValidationReport pinReport = WardrobeValidator.ValidateAll(catalog, [badPins], layout, _ => true);
        Assert.False(pinReport.IsValid);
        Assert.Contains(pinReport.Errors, e => e.Message.Contains("not issued by guard set", StringComparison.Ordinal));
        Assert.Contains(pinReport.Errors, e => e.Message.Contains("Duplicate resident id 'dup'", StringComparison.Ordinal));
        Assert.Contains(pinReport.Errors, e => e.Message.Contains("Cut 'coat_m'", StringComparison.Ordinal));
        Assert.Contains(pinReport.Errors, e => e.Message.Contains("Hat 'brim_m'", StringComparison.Ordinal));
        Assert.Contains(pinReport.Errors, e => e.Message.Contains("cannot wear beard 'full'", StringComparison.Ordinal));
        Assert.Contains(pinReport.Errors, e => e.Message.Contains("not fitted to skull 'f_older'", StringComparison.Ordinal));

        // 2. Out-of-bounds height + ancestry/trait mismatches + unknown trait value + beard on SuppressBeard ancestry.
        PlacePeopleSpec badTraits = new(
            Place: "bad-traits",
            Seed: 2,
            People: "harbour",
            Named:
            [
                new PlaceResidentSpec("short-1", "porter", Frame: "m", HeightCm: 120, Ancestry: "common",
                    Traits: new Dictionary<string, string>
                    {
                        ["finish"] = "celadon", // belongs to ceramic, not common
                        ["mark"] = "bogus_mark", // invalid value for trait group "mark"
                        ["ghost_trait"] = "x", // unregistered trait key
                    }),
                new PlaceResidentSpec("horned-beard", "porter", Frame: "m", Ancestry: "horned", Beard: "full"),
            ]);

        ValidationReport traitReport = WardrobeValidator.ValidateAll(catalog, [badTraits], layout, _ => true);
        Assert.False(traitReport.IsValid);
        Assert.Contains(traitReport.Errors, e => e.Message.Contains("Height 120 cm", StringComparison.Ordinal));
        Assert.Contains(traitReport.Errors, e => e.Message.Contains("Trait 'finish' value 'celadon' does not fit ancestry 'common'", StringComparison.Ordinal));
        Assert.Contains(traitReport.Errors, e => e.Message.Contains("Unknown trait 'mark' value 'bogus_mark'", StringComparison.Ordinal));
        Assert.Contains(traitReport.Errors, e => e.Message.Contains("Unknown trait 'ghost_trait'", StringComparison.Ordinal));
        Assert.Contains(traitReport.Errors, e => e.Message.Contains("Ancestry 'horned' cannot wear beard 'full'", StringComparison.Ordinal));
    }

    [Fact]
    public void Visual_twin_detection_respects_visual_and_non_visual_traits()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog();
        WardrobeAssetLayout layout = TestWardrobeFixture.CreateLayout();

        // Same face, hair, cut, ancestry, and visual traits (differing only in non-visual "guild" trait) -> flagged as twins.
        PlacePeopleSpec twinTown = new(
            Place: "twin-town",
            Seed: 5,
            People: "harbour",
            Named:
            [
                new PlaceResidentSpec("t-1", "clerk", Name: "Alden Hale", Frame: "m", Face: "m_young", Hair: "short", Cut: "coat_m",
                    Ancestry: "common", Traits: new Dictionary<string, string> { ["mark"] = "plain", ["eyewear"] = "plain", ["guild"] = "masons" }),
                new PlaceResidentSpec("t-2", "clerk", Name: "Bram Cove", Frame: "m", Face: "m_young", Hair: "short", Cut: "coat_m",
                    Ancestry: "common", Traits: new Dictionary<string, string> { ["mark"] = "plain", ["eyewear"] = "plain", ["guild"] = "mariners" }),
            ]);

        ValidationReport twinReport = WardrobeValidator.ValidateAll(catalog, [twinTown], layout, _ => true);
        Assert.True(twinReport.IsValid);
        TwinPair twin = Assert.Single(twinReport.Twins);
        Assert.Equal(("twin-town", "t-1", "t-2", "m_young", "short", "coat_m"),
            (twin.Place, twin.FirstId, twin.SecondId, twin.Face, twin.Hair, twin.Cut));
        Assert.Single(twinReport.Warnings);

        // Giving one resident a distinct visual trait ("mark": "major") clears the twin warning.
        PlacePeopleSpec distinctTown = twinTown with
        {
            Named =
            [
                twinTown.Named![0],
                twinTown.Named![1].WithTrait("mark", "major"),
            ],
        };
        ValidationReport distinctReport = WardrobeValidator.ValidateAll(catalog, [distinctTown], layout, _ => true);
        Assert.True(distinctReport.IsValid);
        Assert.Empty(distinctReport.Twins);
    }

    [Fact]
    public void Face_derived_trait_validation_matches_generation_for_none_key_and_rejects_other_face_values()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog();
        WardrobeAssetLayout layout = TestWardrobeFixture.CreateLayout();

        // 1. Map horned coat_tone for m_young to the ancestry NoneKey ("plain"): generation omits it and validation passes.
        AncestrySpec horned = baseCatalog.Ancestries!["horned"];
        Dictionary<string, string> mappedCoatTone = new(horned.FaceTraits!["coat_tone"], StringComparer.Ordinal)
        {
            ["m_young"] = horned.NoneKey,
        };
        WardrobeCatalog withPlainFace = baseCatalog with
        {
            Ancestries = new Dictionary<string, AncestrySpec>(baseCatalog.Ancestries!, StringComparer.Ordinal)
            {
                ["horned"] = horned with
                {
                    FaceTraits = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
                    {
                        ["coat_tone"] = mappedCoatTone,
                    },
                },
            },
        };

        PlacePeopleSpec plainPlace = new("face-none", 3, "highland",
            Named: [new PlaceResidentSpec("h-1", "porter", Frame: "m", Face: "m_young", Ancestry: "horned")]);
        DrawnPerson generated = Assert.Single(PlacePeopleGenerator.Generate(withPlainFace, plainPlace));
        Assert.Null(generated.Trait("coat_tone"));
        ValidationReport plainReport = WardrobeValidator.ValidateAll(withPlainFace, [plainPlace], layout, _ => true);
        Assert.True(plainReport.IsValid, string.Join("; ", plainReport.Errors.Select(e => e.Message)));

        // Pinning a non-absent coat_tone on a face mapped to NoneKey fails validation.
        PlacePeopleSpec strayOnPlainFace = plainPlace with
        {
            Named = [new PlaceResidentSpec("h-2", "porter", Frame: "m", Face: "m_young", Ancestry: "horned").WithTrait("coat_tone", "wheat")],
        };
        ValidationReport strayReport = WardrobeValidator.ValidateAll(withPlainFace, [strayOnPlainFace], layout, _ => true);
        Assert.False(strayReport.IsValid);
        Assert.Contains(strayReport.Errors, e => e.Message.Contains("does not fit face 'm_young'", StringComparison.Ordinal));

        // 2. Original fixture maps m_young -> "wheat" and m_older -> "ash": giving m_young "ash" must fail validation.
        PlacePeopleSpec wrongFaceTrait = new("wrong-face-trait", 4, "highland",
            Named: [new PlaceResidentSpec("h-3", "porter", Frame: "m", Face: "m_young", Ancestry: "horned").WithTrait("coat_tone", "ash")]);
        ValidationReport wrongReport = WardrobeValidator.ValidateAll(baseCatalog, [wrongFaceTrait], layout, _ => true);
        Assert.False(wrongReport.IsValid);
        Assert.Contains(wrongReport.Errors, e => e.Message.Contains("does not fit face 'm_young'", StringComparison.Ordinal)
            && e.Message.Contains("expected 'wheat'", StringComparison.Ordinal));
    }

    [Fact]
    public void Whole_body_layout_validates_without_sub_piece_delegates_and_checks_far_cut_model()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        WardrobeAssetLayout layout = WardrobeAssetLayout.WholeBody(
            cutModel: cut => $"people/{cut}.glb",
            farCutModel: cut => $"people/{cut}-far.glb");

        PlacePeopleSpec place = new(
            Place: "whole-body-town",
            Seed: 19,
            People: "harbour",
            Guard: new PlaceGuardSpec("harbour_watch", "navy"),
            Named:
            [
                new PlaceResidentSpec("wb-1", "clerk", Name: "Alden Hale", Frame: "m", Face: "m_young", Hair: "short", Cut: "coat_m", Hat: "brim_m", Beard: "full"),
                new PlaceResidentSpec("wb-2", "gate_watch", Name: "Clara Reed", Frame: "f", Face: "f_young", Hair: "bob", Cut: "sentry_f"),
            ]);

        HashSet<string> shippedWholeBody = new(StringComparer.Ordinal);
        foreach (string cutId in catalog.Cuts.Keys)
        {
            shippedWholeBody.Add($"people/{cutId}.glb");
            shippedWholeBody.Add($"people/{cutId}-far.glb");
        }

        // Only whole-body near/far GLBs exist; no sub-piece models or separate textures exist.
        ValidationReport clean = WardrobeValidator.ValidateAll(catalog, [place], layout, shippedWholeBody.Contains);
        Assert.True(clean.IsValid, string.Join(Environment.NewLine, clean.Errors.Select(e => $"{e.Scope}: {e.Message}")));
        Assert.Empty(clean.Warnings);

        // Missing a FarCutModel asset is caught cleanly as a cut error.
        shippedWholeBody.Remove("people/coat_m-far.glb");
        ValidationReport missingFar = WardrobeValidator.ValidateAll(catalog, [place], layout, shippedWholeBody.Contains);
        Assert.False(missingFar.IsValid);
        Assert.Contains(missingFar.Errors, e => e.Scope == "cut:coat_m" && e.Message.Contains("people/coat_m-far.glb", StringComparison.Ordinal));
    }

    [Fact]
    public void Catalog_validation_warns_when_custom_frames_lack_given_by_frame_and_clears_when_supplied()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        WardrobeAssetLayout layout = WardrobeAssetLayout.WholeBody(cut => $"people/{cut}.glb");

        // Rename standard "m"/"f" frames to custom keys "tall-man"/"tall-woman".
        static string RemapFrame(string frame) => frame == "m" ? "tall-man" : "tall-woman";

        WardrobeCatalog customFrameCatalog = baseCatalog with
        {
            Frames = baseCatalog.Frames.ToDictionary(kv => RemapFrame(kv.Key), kv => kv.Value, StringComparer.Ordinal),
            Faces = baseCatalog.Faces.ToDictionary(kv => kv.Key, kv => kv.Value with { Frame = RemapFrame(kv.Value.Frame) }, StringComparer.Ordinal),
            Cuts = baseCatalog.Cuts.ToDictionary(kv => kv.Key, kv => kv.Value with { Frame = RemapFrame(kv.Value.Frame) }, StringComparer.Ordinal),
            Hats = baseCatalog.Hats.ToDictionary(kv => kv.Key, kv => kv.Value with { Frame = RemapFrame(kv.Value.Frame) }, StringComparer.Ordinal),
            Trades = baseCatalog.Trades.ToDictionary(
                kv => kv.Key,
                kv => kv.Value with
                {
                    RoleSlotsByFrame = kv.Value.RoleSlotsByFrame.ToDictionary(
                        rf => RemapFrame(rf.Key),
                        rf => rf.Value,
                        StringComparer.Ordinal),
                    Frames = kv.Value.Frames?.Select(RemapFrame).ToArray(),
                },
                StringComparer.Ordinal),
        };

        // 1. Neither pool defines GivenByFrame -> catalog stays valid, but warnings fire for every (pool, customFrame).
        ValidationReport missingAll = WardrobeValidator.ValidateAll(customFrameCatalog, [], layout, _ => true);
        Assert.True(missingAll.IsValid, string.Join(Environment.NewLine, missingAll.Errors.Select(e => $"{e.Scope}: {e.Message}")));
        Assert.Equal(4, missingAll.Warnings.Count());
        Assert.Contains(missingAll.Warnings, w => w.Scope == "names:default" && w.Message.Contains("tall-man", StringComparison.Ordinal) && w.Message.Contains("GivenByFrame", StringComparison.Ordinal));
        Assert.Contains(missingAll.Warnings, w => w.Scope == "names:default" && w.Message.Contains("tall-woman", StringComparison.Ordinal) && w.Message.Contains("GivenByFrame", StringComparison.Ordinal));
        Assert.Contains(missingAll.Warnings, w => w.Scope == "names:highland" && w.Message.Contains("tall-man", StringComparison.Ordinal));
        Assert.Contains(missingAll.Warnings, w => w.Scope == "names:highland" && w.Message.Contains("tall-woman", StringComparison.Ordinal));

        // 2. Partial GivenByFrame (only tall-man on default, full on highland) -> warns only for missing tall-woman on default.
        WardrobeCatalog partial = customFrameCatalog with
        {
            Names = new Dictionary<string, NamePoolSpec>(StringComparer.Ordinal)
            {
                ["default"] = customFrameCatalog.Names["default"] with
                {
                    GivenByFrame = new Dictionary<string, string[]>(StringComparer.Ordinal)
                    {
                        ["tall-man"] = customFrameCatalog.Names["default"].MaleGiven,
                    },
                },
                ["highland"] = customFrameCatalog.Names["highland"] with
                {
                    GivenByFrame = new Dictionary<string, string[]>(StringComparer.Ordinal)
                    {
                        ["tall-man"] = customFrameCatalog.Names["highland"].MaleGiven,
                        ["tall-woman"] = customFrameCatalog.Names["highland"].FemaleGiven,
                    },
                },
            },
        };
        ValidationReport partialReport = WardrobeValidator.ValidateAll(partial, [], layout, _ => true);
        Assert.True(partialReport.IsValid);
        ValidationIssue onlyWarning = Assert.Single(partialReport.Warnings);
        Assert.Equal("names:default", onlyWarning.Scope);
        Assert.Contains("tall-woman", onlyWarning.Message, StringComparison.Ordinal);

        // 3. Complete GivenByFrame on every pool -> zero warnings.
        WardrobeCatalog complete = customFrameCatalog with
        {
            Names = customFrameCatalog.Names.ToDictionary(
                kv => kv.Key,
                kv => kv.Value with
                {
                    GivenByFrame = new Dictionary<string, string[]>(StringComparer.Ordinal)
                    {
                        ["tall-man"] = kv.Value.MaleGiven,
                        ["tall-woman"] = kv.Value.FemaleGiven,
                    },
                },
                StringComparer.Ordinal),
        };
        ValidationReport cleanReport = WardrobeValidator.ValidateAll(complete, [], layout, _ => true);
        Assert.True(cleanReport.IsValid);
        Assert.Empty(cleanReport.Warnings);

        // 4. Case-insensitive standard frame keys ("M"/"F") do not emit custom-frame warnings.
        static string UpperFrame(string frame) => frame.ToUpperInvariant();
        WardrobeCatalog upperStandard = baseCatalog with
        {
            Frames = baseCatalog.Frames.ToDictionary(kv => UpperFrame(kv.Key), kv => kv.Value, StringComparer.Ordinal),
            Faces = baseCatalog.Faces.ToDictionary(kv => kv.Key, kv => kv.Value with { Frame = UpperFrame(kv.Value.Frame) }, StringComparer.Ordinal),
            Cuts = baseCatalog.Cuts.ToDictionary(kv => kv.Key, kv => kv.Value with { Frame = UpperFrame(kv.Value.Frame) }, StringComparer.Ordinal),
            Hats = baseCatalog.Hats.ToDictionary(kv => kv.Key, kv => kv.Value with { Frame = UpperFrame(kv.Value.Frame) }, StringComparer.Ordinal),
            Trades = baseCatalog.Trades.ToDictionary(
                kv => kv.Key,
                kv => kv.Value with
                {
                    RoleSlotsByFrame = kv.Value.RoleSlotsByFrame.ToDictionary(
                        rf => UpperFrame(rf.Key),
                        rf => rf.Value,
                        StringComparer.Ordinal),
                    Frames = kv.Value.Frames?.Select(UpperFrame).ToArray(),
                },
                StringComparer.Ordinal),
        };
        ValidationReport upperReport = WardrobeValidator.ValidateAll(upperStandard, [], layout, _ => true);
        Assert.True(upperReport.IsValid);
        Assert.Empty(upperReport.Warnings);
    }
}
