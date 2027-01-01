using System.Text.Json;
using System.Text.Json.Nodes;
using RustyWorlds.Residents;

namespace RustyWorlds.Tests.Residents;

public sealed class PlacePeopleGeneratorTests
{
    [Fact]
    public void Generation_is_deterministic_and_insertions_or_count_growth_change_nobody_else()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog();
        PlacePeopleSpec baseline = new(
            Place: "port-alpha",
            Seed: 42,
            People: "harbour",
            Allegiance: "harbour",
            Guard: new PlaceGuardSpec("harbour_watch", "navy"),
            Outsiders: new PlaceOutsidersSpec(0.25, new Dictionary<string, double> { ["highland"] = 2, ["steppe"] = 3 }),
            Trades: new Dictionary<string, int> { ["porter"] = 3, ["clerk"] = 2, ["gate_watch"] = 2 },
            Named:
            [
                new PlaceResidentSpec("lead-1", "clerk", Name: "Alden Hale", Frame: "m"),
                new PlaceResidentSpec("lead-2", "gate_watch", Name: "Clara Reed", Shift: "day", Frame: "f"),
            ]);

        IReadOnlyList<DrawnPerson> first = PlacePeopleGenerator.Generate(catalog, baseline);
        IReadOnlyList<DrawnPerson> repeat = PlacePeopleGenerator.Generate(catalog, baseline);
        Assert.Equal(first, repeat);

        // Prepend a newcomer, grow porter 3 -> 5, and add townsfolk: 2.
        PlacePeopleSpec expanded = baseline with
        {
            Trades = new Dictionary<string, int> { ["porter"] = 5, ["clerk"] = 2, ["gate_watch"] = 2, ["townsfolk"] = 2 },
            Named =
            [
                new PlaceResidentSpec("newcomer-0", "porter", Name: "Felix Grove", Frame: "m"),
                .. baseline.Named!,
            ],
        };

        IReadOnlyList<DrawnPerson> after = PlacePeopleGenerator.Generate(catalog, expanded);
        Assert.Equal(first.Count + 5, after.Count);

        Dictionary<string, DrawnPerson> afterById = after.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (DrawnPerson prior in first)
        {
            Assert.True(afterById.TryGetValue(prior.Id, out DrawnPerson? next), $"Resident '{prior.Id}' disappeared.");
            Assert.Equal(prior, next);
        }
    }

    [Fact]
    public void Adding_a_new_hat_changes_only_wearers_who_win_the_new_hat()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        PlacePeopleSpec town = new(
            Place: "hat-town",
            Seed: 77,
            People: "harbour",
            Trades: new Dictionary<string, int> { ["porter"] = 60 });

        IReadOnlyList<DrawnPerson> before = PlacePeopleGenerator.Generate(catalog, town);

        DressSetSpec origSet = catalog.Sets["harbour"];
        Dictionary<string, RoleRecipe> roles = new(origSet.Roles, StringComparer.Ordinal);
        RoleRecipe labourM = roles["labour_m"];
        roles["labour_m"] = labourM with { Hats = [.. labourM.Hats, "brim_m"] };
        WardrobeCatalog withExtraHat = catalog with
        {
            Sets = new Dictionary<string, DressSetSpec>(catalog.Sets, StringComparer.Ordinal)
            {
                ["harbour"] = origSet with { Roles = roles },
            },
        };

        IReadOnlyList<DrawnPerson> after = PlacePeopleGenerator.Generate(withExtraHat, town);
        Assert.Equal(before.Count, after.Count);

        int switched = 0;
        for (int i = 0; i < before.Count; i++)
        {
            if (before[i].Hat != after[i].Hat)
            {
                Assert.Equal("brim_m", after[i].Hat);
                Assert.Equal(before[i] with { Hat = "brim_m" }, after[i]);
                switched++;
            }
            else
            {
                Assert.Equal(before[i], after[i]);
            }
        }

        Assert.True(switched > 0, "Expected at least one wearer to win the newly added hat.");
    }

    [Fact]
    public void Kept_saved_looks_resist_recipe_edits_and_round_trip_through_json()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog();
        PlacePeopleSpec place = new(
            Place: "save-town",
            Seed: 19,
            People: "harbour",
            Guard: new PlaceGuardSpec("harbour_watch", "navy"),
            Named:
            [
                new PlaceResidentSpec("g-1", "gate_watch", Name: "Bram Cove", Frame: "m"),
                new PlaceResidentSpec("c-1", "clerk", Name: "Iris Vale", Frame: "f", Ancestry: "ceramic"),
                new PlaceResidentSpec("p-1", "porter", Name: "Hugh Dale", Frame: "m", Ancestry: "common",
                    Traits: new Dictionary<string, string> { ["mark"] = "plain", ["eyewear"] = "plain" }),
            ]);

        DrawnPerson[] initial = [.. PlacePeopleGenerator.Generate(catalog, place)];

        string json = JsonSerializer.Serialize(initial);
        DrawnPerson[] restored = JsonSerializer.Deserialize<DrawnPerson[]>(json)!;
        Assert.Equal(initial, restored);

        // Older saved JSON omitting "Traits" deserializes identically for an unmarked resident.
        JsonObject oldNode = JsonSerializer.SerializeToNode(initial[2])!.AsObject();
        oldNode.Remove("Traits");
        DrawnPerson oldRestored = oldNode.Deserialize<DrawnPerson>()!;
        Assert.Equal(initial[2], oldRestored);
        Assert.Empty(oldRestored.Traits);

        // Change guard livery and seed; keptById preserves every saved resident verbatim.
        PlacePeopleSpec edited = place with
        {
            Seed = 999,
            Guard = new PlaceGuardSpec("harbour_watch", "slate"),
        };
        Dictionary<string, DrawnPerson> kept = restored.ToDictionary(p => p.Id, StringComparer.Ordinal);
        IReadOnlyList<DrawnPerson> preserved = PlacePeopleGenerator.Generate(catalog, edited, kept);
        Assert.Equal(initial, preserved);

        // Explicit redraw picks up the new livery.
        IReadOnlyList<DrawnPerson> redrawn = PlacePeopleGenerator.Generate(catalog, edited, keptById: null);
        Assert.Equal("slate", redrawn.Single(p => p.Id == "g-1").Colour);
    }

    [Fact]
    public void Unique_name_reservation_is_order_independent_and_falls_back_cleanly_when_pool_exhausted()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        WardrobeCatalog tinyNames = baseCatalog with
        {
            Names = new Dictionary<string, NamePoolSpec>(StringComparer.Ordinal)
            {
                ["default"] = new(["Alden", "Bram"], ["Clara", "Della"], ["Hale", "Reed"]),
            },
        };

        // 1. Pinned names are reserved first and never stolen; exhausted 2x2 pool falls back to numeric suffix.
        PlacePeopleSpec tight = new(
            Place: "tiny",
            Seed: 7,
            People: "harbour",
            Named:
            [
                new PlaceResidentSpec("pin-1", "clerk", Name: "Alden Hale", Frame: "m"),
                new PlaceResidentSpec("u-1", "porter", Frame: "m"),
                new PlaceResidentSpec("u-2", "porter", Frame: "m"),
                new PlaceResidentSpec("u-3", "porter", Frame: "m"),
                new PlaceResidentSpec("u-4", "porter", Frame: "m"),
                new PlaceResidentSpec("u-5", "porter", Frame: "m"),
            ]);

        IReadOnlyList<DrawnPerson> forward = PlacePeopleGenerator.Generate(tinyNames, tight);
        Assert.Equal("Alden Hale", forward.Single(p => p.Id == "pin-1").Name);
        Assert.Equal(forward.Count, forward.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(forward, p => p.Name.EndsWith(" 2", StringComparison.Ordinal));

        // 2. Reversing roster order produces identical DrawnPerson per ID (resolved by ordinal Id, not list order).
        PlacePeopleSpec reversed = tight with { Named = [.. tight.Named!.Reverse()] };
        IReadOnlyList<DrawnPerson> backward = PlacePeopleGenerator.Generate(tinyNames, reversed);
        Assert.Equal(
            forward.OrderBy(p => p.Id, StringComparer.Ordinal),
            backward.OrderBy(p => p.Id, StringComparer.Ordinal));

        // 3. Saved resident keeps their name even if a lexically earlier newcomer collides with it.
        DrawnPerson soloLater = Assert.Single(PlacePeopleGenerator.Generate(tinyNames, new PlacePeopleSpec(
            Place: "tiny",
            Seed: 7,
            People: "harbour",
            Named: [new PlaceResidentSpec("z-resident", "porter", Frame: "m")])));
        PlacePeopleSpec withEarlierNewcomer = new(
            Place: "tiny",
            Seed: 7,
            People: "harbour",
            Named:
            [
                new PlaceResidentSpec("a-newcomer", "porter", Frame: "m"),
                new PlaceResidentSpec("z-resident", "porter", Frame: "m"),
            ]);
        Dictionary<string, DrawnPerson> saved = new(StringComparer.Ordinal) { [soloLater.Id] = soloLater };
        IReadOnlyList<DrawnPerson> withSaved = PlacePeopleGenerator.Generate(tinyNames, withEarlierNewcomer, saved);
        Assert.Equal(soloLater, withSaved.Single(p => p.Id == "z-resident"));
        Assert.NotEqual(withSaved[0].Name, withSaved[1].Name);
    }

    [Fact]
    public void Guard_livery_people_allegiance_and_perceived_side_stay_separate()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        PlacePeopleSpec place = new(
            Place: "harbour-gate",
            Seed: 18,
            People: "harbour",
            Allegiance: "harbour",
            Guard: new PlaceGuardSpec("harbour_watch", "navy", Allegiance: "harbour"),
            Named:
            [
                new PlaceResidentSpec("outsider-civ", "porter", Name: "Callum Crag", Frame: "m",
                    People: "highland", Allegiance: "harbour"),
                new PlaceResidentSpec("outsider-guard", "gate_watch", Name: "Fiona Glen", Shift: "day", Frame: "f",
                    People: "highland", Allegiance: "harbour"),
                new PlaceResidentSpec("seconded-guard", "gate_watch", Name: "Ewan Moor", Shift: "night", Frame: "m",
                    People: "highland", Allegiance: "highland", Set: "citadel_guard"),
            ]);

        IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(catalog, place);

        DrawnPerson civ = people.Single(p => p.Id == "outsider-civ");
        Assert.True(civ.IsOutsider);
        Assert.False(civ.IsGuard);
        Assert.Equal(("highland", "harbour", "highland"), (civ.People, civ.Allegiance, civ.Set));
        Assert.Equal("highland", PlacePeopleGenerator.PerceivedSideOf(catalog, civ));

        DrawnPerson guard = people.Single(p => p.Id == "outsider-guard");
        Assert.True(guard.IsOutsider);
        Assert.True(guard.IsGuard);
        Assert.Equal(("highland", "harbour", "harbour_watch", "navy"), (guard.People, guard.Allegiance, guard.Set, guard.Livery));
        Assert.Equal("harbour", PlacePeopleGenerator.PerceivedSideOf(catalog, guard));

        // Overriding guard Set without Livery uses the new guard set's default livery ("crimson"), not place.Guard.Livery ("navy").
        DrawnPerson seconded = people.Single(p => p.Id == "seconded-guard");
        Assert.Equal(("citadel_guard", "crimson", "crimson"), (seconded.Set, seconded.Livery, seconded.Colour));
        Assert.Equal("highland", PlacePeopleGenerator.PerceivedSideOf(catalog, seconded));
    }

    [Fact]
    public void Outsider_share_is_monotone_and_keeps_allegiance_independent()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        PlacePeopleSpec low = new(
            Place: "cross-town",
            Seed: 55,
            People: "harbour",
            Allegiance: "harbour",
            Outsiders: new PlaceOutsidersSpec(0.15, new Dictionary<string, double> { ["highland"] = 2, ["steppe"] = 3 }),
            Trades: new Dictionary<string, int> { ["townsfolk"] = 80 });

        PlacePeopleSpec high = low with { Outsiders = low.Outsiders! with { Share = 0.45 } };

        IReadOnlyList<DrawnPerson> a = PlacePeopleGenerator.Generate(catalog, low);
        IReadOnlyList<DrawnPerson> b = PlacePeopleGenerator.Generate(catalog, high);

        int countA = a.Count(p => p.IsOutsider);
        int countB = b.Count(p => p.IsOutsider);
        Assert.True(countA > 0);
        Assert.True(countB > countA);

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].IsOutsider)
            {
                Assert.True(b[i].IsOutsider);
                Assert.Equal(a[i].People, b[i].People);
                Assert.Equal(a[i].Set, b[i].Set);
            }
            Assert.Equal("harbour", b[i].Allegiance);
        }
    }

    [Fact]
    public void Age_means_grooming_multipliers_and_hair_pins_behave_as_configured()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);

        PlacePeopleSpec youngHumble = new(
            Place: "age-means",
            Seed: 101,
            People: "harbour",
            Named: Enumerable.Range(1, 80)
                .Select(i => new PlaceResidentSpec($"p-{i}", "townsfolk", Age: "young", Means: "humble"))
                .ToArray());

        PlacePeopleSpec olderWealthy = youngHumble with
        {
            Named = Enumerable.Range(1, 80)
                .Select(i => new PlaceResidentSpec($"p-{i}", "townsfolk", Age: "older", Means: "wealthy"))
                .ToArray(),
        };

        IReadOnlyList<DrawnPerson> yh = PlacePeopleGenerator.Generate(catalog, youngHumble);
        IReadOnlyList<DrawnPerson> ow = PlacePeopleGenerator.Generate(catalog, olderWealthy);

        int yhSilver = yh.Count(p => p.Ink is "silver" or "iron");
        int owSilver = ow.Count(p => p.Ink is "silver" or "iron");
        Assert.True(owSilver > yhSilver + 15, $"Expected older adults to draw more silver hair ({owSilver} vs {yhSilver}).");

        int yhFineCut = yh.Count(p => p.Cut is "coat_m" or "coat_f");
        int owFineCut = ow.Count(p => p.Cut is "coat_m" or "coat_f");
        Assert.True(owFineCut > yhFineCut + 15, $"Expected wealthy adults to draw more fine cuts ({owFineCut} vs {yhFineCut}).");

        // Hair-only pin constrains frame & face cleanly across seeds.
        for (ulong seed = 0; seed < 32; seed++)
        {
            PlacePeopleSpec pin = new("hair-pin", seed, "harbour",
                Named: [new PlaceResidentSpec("r-1", "porter", Hair: "braid")]);
            DrawnPerson p = Assert.Single(PlacePeopleGenerator.Generate(catalog, pin));
            Assert.Equal(("f", "f_young", "braid"), (p.Frame, p.Face, p.Hair));
        }

        // Exact-slot-first stops at first matching role slot unless CombineRoleSlots is true.
        (string[] clerkCuts, _, _) = PlacePeopleGenerator.ResolveTradeWardrobe(
            catalog, catalog.Trades["clerk"], catalog.Sets["harbour"], "m");
        Assert.Equal(["coat_m"], clerkCuts);

        (string[] townsfolkCuts, _, _) = PlacePeopleGenerator.ResolveTradeWardrobe(
            catalog, catalog.Trades["townsfolk"], catalog.Sets["harbour"], "m");
        Assert.Equal(["coat_m", "tunic_m"], townsfolkCuts);
    }

    [Fact]
    public void Custom_ancestries_face_traits_beard_suppression_and_trait_groups_work_end_to_end()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: true);
        PlacePeopleSpec highland = new("high-camp", 12, "highland", Guard: new PlaceGuardSpec("citadel_guard", "crimson"));

        // 1. Ancestry inference from a pinned ancestry trait works even when People is another origin.
        PlaceResidentSpec finishPin = new PlaceResidentSpec("artisan-1", "porter", People: "highland")
            .WithTrait("finish", "celadon");
        DrawnPerson glazed = PlacePeopleGenerator.DrawOne(catalog, highland, finishPin);
        Assert.Equal("ceramic", glazed.Ancestry);
        Assert.Equal("celadon", glazed.Trait("finish"));

        // 2. Horned ancestry draws crest, derives face-based coat_tone, and suppresses beard on male frames.
        PlaceResidentSpec hornedSpec = new("horned-1", "porter", Frame: "m", Face: "m_young", Ancestry: "horned");
        DrawnPerson horned = PlacePeopleGenerator.DrawOne(catalog, highland, hornedSpec);
        Assert.Equal("horned", horned.Ancestry);
        Assert.Contains(horned.Trait("crest"), new[] { "arc", "spire" });
        Assert.Equal("wheat", horned.Trait("coat_tone"));
        Assert.Equal("none", horned.Beard);

        // 3. Explicit "plain" pin leaves a trait absent; RedressForTrade preserves both present and absent traits.
        PlacePeopleSpec harbour = new("harbour-town", 33, "harbour", Guard: new PlaceGuardSpec("harbour_watch", "navy"));
        PlaceResidentSpec plainSpec = new PlaceResidentSpec("plain-1", "scholar", Frame: "m")
            .WithTrait("mark", "plain")
            .WithTrait("eyewear", "round");
        DrawnPerson scholar = PlacePeopleGenerator.DrawOne(catalog, harbour, plainSpec);
        Assert.Null(scholar.Trait("mark"));
        Assert.Equal("round", scholar.Trait("eyewear"));

        // Counted birth ID never embeds trade key.
        string countedId = PlacePeopleGenerator.CountedResidentId("harbour-town", "porter", 1);
        Assert.StartsWith("harbour-town/p-", countedId, StringComparison.Ordinal);
        Assert.DoesNotContain("porter", countedId, StringComparison.OrdinalIgnoreCase);

        // Redressing preserves identity, body, ancestry, present traits, AND absent optional traits.
        DrawnPerson redressed = PlacePeopleGenerator.RedressForTrade(catalog, harbour, scholar, "gate_watch");
        Assert.Equal(scholar.Id, redressed.Id);
        Assert.Equal(scholar.Name, redressed.Name);
        Assert.Equal(scholar.Ancestry, redressed.Ancestry);
        Assert.Equal(scholar.Face, redressed.Face);
        Assert.Equal(scholar.Traits, redressed.Traits);
        Assert.Null(redressed.Trait("mark"));
        Assert.Equal("round", redressed.Trait("eyewear"));
        Assert.Equal("gate_watch", redressed.Trade);
        Assert.Equal("harbour_watch", redressed.Set);
        Assert.Equal("navy", redressed.Livery);

        // 4. Trade affinity boosts trait group odds, and WeightAdjuster responds to age.
        TraitGroupSpec markGroup = catalog.TraitGroups!["mark"];
        int porterMarks = 0;
        int scholarMarks = 0;
        for (ulong seed = 0; seed < 500; seed++)
        {
            if (PlacePeopleGenerator.DrawTrait(markGroup, seed, "p-1", "harbour", catalog.Trades["porter"]) is not null)
                porterMarks++;
            if (PlacePeopleGenerator.DrawTrait(markGroup, seed, "p-1", "harbour", catalog.Trades["scholar"]) is not null)
                scholarMarks++;
        }
        Assert.True(scholarMarks > porterMarks + 100,
            $"Expected scholar TradeRecipe.TraitAffinities to markedly raise mark odds ({scholarMarks} vs {porterMarks}).");

        int youngGlasses = 0;
        int olderGlasses = 0;
        for (ulong seed = 0; seed < 200; seed++)
        {
            DrawnPerson y = PlacePeopleGenerator.DrawOne(catalog, harbour with { Seed = seed }, new("w", "porter", Age: "young"));
            DrawnPerson o = PlacePeopleGenerator.DrawOne(catalog, harbour with { Seed = seed }, new("w", "porter", Age: "older"));
            if (y.HasTrait("eyewear")) youngGlasses++;
            if (o.HasTrait("eyewear")) olderGlasses++;
        }
        Assert.True(olderGlasses > youngGlasses + 40,
            $"Expected WeightAdjuster to give older adults eyewear more often ({olderGlasses} vs {youngGlasses}).");

        // 5. Optional ancestry trait allowing "plain" stays absent across RedressForTrade and passes validation.
        PlaceResidentSpec plainAquatic = new PlaceResidentSpec("aqua-1", "porter", Frame: "m", Ancestry: "aquatic")
            .WithTrait("frill", "plain");
        DrawnPerson aqua = PlacePeopleGenerator.DrawOne(catalog, harbour, plainAquatic);
        Assert.Null(aqua.Trait("frill"));
        DrawnPerson aquaRedressed = PlacePeopleGenerator.RedressForTrade(catalog, harbour, aqua, "clerk");
        Assert.Null(aquaRedressed.Trait("frill"));
        List<ValidationIssue> aquaIssues = [];
        WardrobeValidator.ValidatePersonFit(catalog, aquaRedressed, TestWardrobeFixture.CreateLayout(), _ => true, "aqua-1", aquaIssues);
        Assert.Empty(aquaIssues);
    }

    [Fact]
    public void Custom_frames_respect_explicit_beard_rules_and_per_frame_given_names()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        WardrobeCatalog customFrameCatalog = baseCatalog with
        {
            Frames = new Dictionary<string, FrameSpec>(baseCatalog.Frames, StringComparer.Ordinal)
            {
                ["tall"] = new(1.92f, [new("lithe", "Lithe")], 180, 200, AllowsBeard: false),
            },
            Faces = new Dictionary<string, FaceSpec>(baseCatalog.Faces, StringComparer.Ordinal)
            {
                ["tall_face"] = new("tall", "#D8B094", ["swept"], ["silver"]),
            },
            Cuts = new Dictionary<string, CutSpec>(baseCatalog.Cuts, StringComparer.Ordinal)
            {
                ["tall_robe"] = new("tall", "Tall Robe", "tall_face"),
            },
            Sets = new Dictionary<string, DressSetSpec>(baseCatalog.Sets, StringComparer.Ordinal)
            {
                ["harbour"] = baseCatalog.Sets["harbour"] with
                {
                    Roles = new Dictionary<string, RoleRecipe>(baseCatalog.Sets["harbour"].Roles, StringComparer.Ordinal)
                    {
                        ["tall_role"] = new("Tall", ["tall_robe"], ["none"], ["slate"]),
                    },
                },
            },
            Trades = new Dictionary<string, TradeRecipe>(baseCatalog.Trades, StringComparer.Ordinal)
            {
                ["envoy"] = new("envoy", "Envoy", false, new Dictionary<string, string[]>(StringComparer.Ordinal) { ["tall"] = ["tall_role"] }, Frames: ["tall"]),
            },
            Names = new Dictionary<string, NamePoolSpec>(baseCatalog.Names, StringComparer.Ordinal)
            {
                ["default"] = baseCatalog.Names["default"] with
                {
                    GivenByFrame = new Dictionary<string, string[]>(StringComparer.Ordinal)
                    {
                        ["tall"] = ["Vesper", "Talia"],
                    },
                },
            },
        };

        PlacePeopleSpec place = new("envoy-hall", 7, "harbour", Named: [new PlaceResidentSpec("e-1", "envoy")]);
        DrawnPerson envoy = Assert.Single(PlacePeopleGenerator.Generate(customFrameCatalog, place));
        Assert.Equal("tall", envoy.Frame);
        Assert.Equal("none", envoy.Beard);
        Assert.Contains(envoy.Name.Split(' ')[0], new[] { "Vesper", "Talia" });
    }

    [Fact]
    public void Shared_build_key_across_frames_works_in_any_frame_order_and_across_redress()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        FrameSpec fWithSharedBuild = baseCatalog.Frames["f"] with
        {
            Builds = [.. baseCatalog.Frames["f"].Builds, new FrameBuildSpec("average", "Average")],
        };

        WardrobeCatalog mFirst = baseCatalog with
        {
            Frames = new Dictionary<string, FrameSpec>(StringComparer.Ordinal)
            {
                ["m"] = baseCatalog.Frames["m"],
                ["f"] = fWithSharedBuild,
            },
        };
        WardrobeCatalog fFirst = baseCatalog with
        {
            Frames = new Dictionary<string, FrameSpec>(StringComparer.Ordinal)
            {
                ["f"] = fWithSharedBuild,
                ["m"] = baseCatalog.Frames["m"],
            },
        };

        PlacePeopleSpec place = new("shared-build", 21, "harbour");
        PlaceResidentSpec femaleAverage = new("w-1", "porter", Frame: "f", Build: "average");

        DrawnPerson drawnMFirst = PlacePeopleGenerator.DrawOne(mFirst, place, femaleAverage);
        DrawnPerson drawnFFirst = PlacePeopleGenerator.DrawOne(fFirst, place, femaleAverage);
        Assert.Equal(drawnMFirst, drawnFFirst);
        Assert.Equal(("f", "average"), (drawnMFirst.Frame, drawnMFirst.Build));

        // RedressForTrade pins both Frame and Build and must succeed regardless of frame dictionary order.
        DrawnPerson redressed = PlacePeopleGenerator.RedressForTrade(mFirst, place, drawnMFirst, "clerk");
        Assert.Equal(("f", "average", "clerk"), (redressed.Frame, redressed.Build, redressed.Trade));

        // A genuinely m-only build still fails on frame f.
        Assert.Throws<InvalidOperationException>(() =>
            PlacePeopleGenerator.DrawOne(mFirst, place, new PlaceResidentSpec("bad-b", "porter", Frame: "f", Build: "lean")));
    }

    [Fact]
    public void Combined_role_slots_keep_colours_and_hats_when_later_role_reuses_cut()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);

        // In highland, labour_m already includes coat_m, and clerk_m reuses coat_m while adding colour "ochre".
        (string[] cuts, string[] colours, string[] hats) = PlacePeopleGenerator.ResolveTradeWardrobe(
            catalog, catalog.Trades["townsfolk"], catalog.Sets["highland"], "m");

        Assert.Equal(["coat_m", "tunic_m"], cuts);
        Assert.Contains("ochre", colours);
        Assert.Contains("russet", colours);
        Assert.Contains("forest", colours);
        Assert.Contains("brim_m", hats);

        // Also verify a later role reusing an existing cut contributes a unique hat.
        DressSetSpec highland = catalog.Sets["highland"];
        Dictionary<string, RoleRecipe> customRoles = new(highland.Roles, StringComparer.Ordinal)
        {
            ["labour_m"] = new("Labourer", ["coat_m"], ["cap_m"], ["russet"]),
            ["clerk_m"] = new("Clerk", ["coat_m"], ["brim_m"], ["ochre"]),
        };
        DressSetSpec reusedCutSet = highland with { Roles = customRoles };
        (_, string[] unionColours, string[] unionHats) = PlacePeopleGenerator.ResolveTradeWardrobe(
            catalog, catalog.Trades["townsfolk"], reusedCutSet, "m");
        Assert.Equal(["ochre", "russet"], unionColours);
        Assert.Equal(["brim_m", "cap_m"], unionHats);
    }

    [Fact]
    public void Trade_frame_restrictions_reject_disallowed_explicit_frame_pins_consistently()
    {
        WardrobeCatalog baseCatalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        WardrobeCatalog restricted = baseCatalog with
        {
            Trades = new Dictionary<string, TradeRecipe>(baseCatalog.Trades, StringComparer.Ordinal)
            {
                ["porter"] = baseCatalog.Trades["porter"] with { Frames = ["m"] },
            },
        };

        PlacePeopleSpec place = new("frame-limit", 9, "harbour");

        // Both explicit Frame pin and Face-inferred Frame fail consistently for disallowed frame "f".
        Assert.Throws<InvalidOperationException>(() =>
            PlacePeopleGenerator.DrawOne(restricted, place, new PlaceResidentSpec("p-frame", "porter", Frame: "f")));
        Assert.Throws<InvalidOperationException>(() =>
            PlacePeopleGenerator.DrawOne(restricted, place, new PlaceResidentSpec("p-face", "porter", Face: "f_young")));

        // Place validation reports the disallowed frame cleanly for both Frame and Face pins.
        PlacePeopleSpec badPlace = place with
        {
            Named =
            [
                new PlaceResidentSpec("p-frame", "porter", Frame: "f"),
                new PlaceResidentSpec("p-face", "porter", Face: "f_young"),
            ],
        };
        ValidationReport report = WardrobeValidator.ValidateAll(restricted, [badPlace], TestWardrobeFixture.CreateLayout(), _ => true);
        Assert.False(report.IsValid);
        Assert.Contains(report.Errors, e => e.Scope.EndsWith("/named:p-frame", StringComparison.Ordinal)
            && e.Message.Contains("does not allow frame 'f'", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Scope.EndsWith("/named:p-face", StringComparison.Ordinal)
            && e.Message.Contains("does not allow frame 'f'", StringComparison.Ordinal));

        // Allowed frame "m" still generates and validates cleanly.
        PlacePeopleSpec okPlace = place with { Named = [new PlaceResidentSpec("p-ok", "porter", Frame: "m")] };
        ValidationReport okReport = WardrobeValidator.ValidateAll(restricted, [okPlace], TestWardrobeFixture.CreateLayout(), _ => true);
        Assert.True(okReport.IsValid);
    }
}
