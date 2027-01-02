using RustyWorlds.Residents;

namespace RustyWorlds.Tests.Residents;

public sealed class PieceAssemblyPlannerTests
{
    [Fact]
    public void ChooseLod_applies_hysteresis_and_culling_without_flicker()
    {
        PersonLodTuning tuning = new(FarEnterMetres: 22f, FarLeaveMetres: 19f, CullMetres: 115f, MaxOpensPerFrame: 2);

        Assert.Equal(PersonLod.Near, PieceAssemblyPlanner.ChooseLod(null, 15f * 15f, tuning));
        Assert.Equal(PersonLod.Near, PieceAssemblyPlanner.ChooseLod(PersonLod.Near, 20.5f * 20.5f, tuning));
        Assert.Equal(PersonLod.Far, PieceAssemblyPlanner.ChooseLod(PersonLod.Near, 23f * 23f, tuning));
        Assert.Equal(PersonLod.Far, PieceAssemblyPlanner.ChooseLod(PersonLod.Far, 20.5f * 20.5f, tuning));
        Assert.Equal(PersonLod.Near, PieceAssemblyPlanner.ChooseLod(PersonLod.Far, 18.5f * 18.5f, tuning));
        Assert.Null(PieceAssemblyPlanner.ChooseLod(PersonLod.Far, 120f * 120f, tuning));
        Assert.Null(PieceAssemblyPlanner.ChooseLod(null, 120f * 120f, tuning));
    }

    [Fact]
    public void ChooseLod_allocates_zero_bytes_in_steady_state()
    {
        PersonLodTuning tuning = new(FarEnterMetres: 22f, FarLeaveMetres: 19f, CullMetres: 115f, MaxOpensPerFrame: 2);
        PersonLod? state = null;

        // Warm up JIT.
        for (int i = 0; i < 64; i++)
            state = PieceAssemblyPlanner.ChooseLod(state, (i % 40) * (i % 40), tuning);

        Memory.None(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            PersonLod? lod = state;
            for (int i = 0; i < 10_000; i++)
            {
                float d = (i % 130);
                lod = PieceAssemblyPlanner.ChooseLod(lod, d * d, tuning);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }

    [Fact]
    public void Plan_preserves_hatless_hair_at_far_drops_beard_and_runs_fit_pieces_hook()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog();
        WardrobeAssetLayout layout = TestWardrobeFixture.CreateLayout(
            fitPieces: (person, cut, lod, pieces) =>
            {
                if (person.Trait("crest") is { } crest)
                {
                    pieces.Add(new PieceSpec(PersonPieceSlot.Crest, $"people/crests/{crest}-{person.Frame}.glb", $"crest:{crest}", []));
                }
                if (lod == PersonLod.Near && person.Trait("eyewear") is { } eyewear)
                {
                    pieces.Add(new PieceSpec(PersonPieceSlot.Ornament, $"people/eyewear/{eyewear}.glb", $"eyewear:{eyewear}", [person.Face]));
                }
                if (cut.Shoes is not null)
                {
                    pieces.Add(new PieceSpec(PersonPieceSlot.Footwear, $"people/shoes/{cut.Shoes}-{person.Frame}.glb", $"shoes:{cut.Shoes}", [person.Build]));
                }
            });

        PlacePeopleSpec place = new("assembly", 11, "harbour", Guard: new PlaceGuardSpec("harbour_watch", "navy"));

        // Bearded hatted male with BoundLegs coat + block hat + eyewear ornament.
        DrawnPerson bearded = PlacePeopleGenerator.DrawOne(catalog, place, new PlaceResidentSpec(
            Id: "m-1",
            Trade: "clerk",
            Frame: "m",
            Face: "m_young",
            Hair: "short",
            Cut: "coat_m",
            Hat: "brim_m",
            Beard: "full",
            Ancestry: "common",
            Traits: new Dictionary<string, string> { ["eyewear"] = "round", ["mark"] = "plain" }));

        PersonAssemblyPlan near = PieceAssemblyPlanner.Plan(catalog, layout, bearded, PersonLod.Near);
        PersonAssemblyPlan far = PieceAssemblyPlanner.Plan(catalog, layout, bearded, PersonLod.Far);

        Assert.Equal(bearded.Scale, near.Scale);
        Assert.Contains(near.Pieces, p => p.Slot == PersonPieceSlot.Coat);
        Assert.Contains(near.Pieces, p => p.Slot == PersonPieceSlot.Head);
        Assert.Contains(near.Pieces, p => p.Slot == PersonPieceSlot.Hair);
        Assert.Contains(near.Pieces, p => p.Slot == PersonPieceSlot.Beard);
        Assert.Contains(near.Pieces, p => p.Slot == PersonPieceSlot.Hat);
        Assert.Contains(near.Pieces, p => p.Slot == PersonPieceSlot.Ornament);
        Assert.Contains(near.Pieces, p => p.Slot == PersonPieceSlot.Footwear);

        // Hair morphs include build + hat-seat (block hat) + jacket (BoundLegs).
        PieceSpec nearHair = near.Pieces.Single(p => p.Slot == PersonPieceSlot.Hair);
        Assert.Contains(bearded.Build, nearHair.MorphTargets);
        Assert.Contains("hat-seat", nearHair.MorphTargets);
        Assert.Contains("jacket", nearHair.MorphTargets);

        // Far drops Beard, covered Hair, and Near-only eyewear ornament, while keeping Coat, Head, Hat, Footwear.
        Assert.Contains(far.Pieces, p => p.Slot == PersonPieceSlot.Coat);
        Assert.Contains(far.Pieces, p => p.Slot == PersonPieceSlot.Head);
        Assert.Contains(far.Pieces, p => p.Slot == PersonPieceSlot.Hat);
        Assert.Contains(far.Pieces, p => p.Slot == PersonPieceSlot.Footwear);
        Assert.DoesNotContain(far.Pieces, p => p.Slot == PersonPieceSlot.Hair);
        Assert.DoesNotContain(far.Pieces, p => p.Slot == PersonPieceSlot.Beard);
        Assert.DoesNotContain(far.Pieces, p => p.Slot == PersonPieceSlot.Ornament);

        // Hatless wearer retains Hair even at Far LOD so they never turn bald.
        DrawnPerson hatless = bearded with { Hat = "none" };
        PersonAssemblyPlan farHatless = PieceAssemblyPlanner.Plan(catalog, layout, hatless, PersonLod.Far);
        Assert.Contains(farHatless.Pieces, p => p.Slot == PersonPieceSlot.Hair);
        Assert.DoesNotContain(farHatless.Pieces, p => p.Slot == PersonPieceSlot.Beard);

        // Uniform hat embeds colour in appearance key; sewn hat uses "{face}-{hair}" morph.
        DrawnPerson guard = PlacePeopleGenerator.DrawOne(catalog, place, new PlaceResidentSpec("g-1", "gate_watch", Frame: "m"));
        PieceSpec guardHat = PieceAssemblyPlanner.Plan(catalog, layout, guard, PersonLod.Near)
            .Pieces.Single(p => p.Slot == PersonPieceSlot.Hat);
        Assert.Equal($"hat-u:{guard.Hat}|{guard.Colour}", guardHat.AppearanceKey);

        DrawnPerson sewnHat = PlacePeopleGenerator.DrawOne(catalog, place, new PlaceResidentSpec(
            "f-1", "porter", Frame: "f", Face: "f_young", Hair: "bob", Hat: "kerchief_f"));
        PieceSpec kerchief = PieceAssemblyPlanner.Plan(catalog, layout, sewnHat, PersonLod.Near)
            .Pieces.Single(p => p.Slot == PersonPieceSlot.Hat);
        Assert.Equal(["f_young-bob"], kerchief.MorphTargets);

        // Preload list deduplicates and puts Far meshes strictly before Near-only beards and eyewear.
        string[] preload = PieceAssemblyPlanner.CollectPreloadMeshes(catalog, layout, [bearded, guard]);
        Assert.Equal(preload.Length, preload.Distinct(StringComparer.Ordinal).Count());
        int lastHatIdx = Array.FindLastIndex(preload, p => p.Contains("/hats/", StringComparison.Ordinal));
        int firstBeardIdx = Array.FindIndex(preload, p => p.Contains("/groom/", StringComparison.Ordinal));
        int firstEyewearIdx = Array.FindIndex(preload, p => p.Contains("/eyewear/", StringComparison.Ordinal));
        Assert.True(lastHatIdx >= 0 && firstBeardIdx > lastHatIdx, "Far hats must preload before near-only beards.");
        Assert.True(firstEyewearIdx > lastHatIdx, "Far hats must preload before near-only eyewear ornaments.");
    }

    [Fact]
    public void CollectPreloadMeshes_never_duplicates_shared_hair_regardless_of_wearer_order()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        WardrobeAssetLayout layout = TestWardrobeFixture.CreateLayout();
        PlacePeopleSpec place = new("preload-order", 15, "harbour");

        DrawnPerson hatted = PlacePeopleGenerator.DrawOne(catalog, place, new PlaceResidentSpec(
            "m-hat", "clerk", Frame: "m", Face: "m_young", Hair: "short", Cut: "coat_m", Hat: "brim_m", Beard: "full"));
        DrawnPerson hatless = hatted with { Id = "m-bare", Hat = "none" };

        string[] hattedFirst = PieceAssemblyPlanner.CollectPreloadMeshes(catalog, layout, [hatted, hatless]);
        string[] hatlessFirst = PieceAssemblyPlanner.CollectPreloadMeshes(catalog, layout, [hatless, hatted]);

        Assert.Equal(hattedFirst.Length, hattedFirst.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(hattedFirst, hatlessFirst);

        string sharedHair = layout.HairModel!(hatted.Face, hatted.Hair);
        Assert.Single(hattedFirst, path => string.Equals(path, sharedHair, StringComparison.Ordinal));
        int hairIdx = Array.IndexOf(hattedFirst, sharedHair);
        int beardIdx = Array.IndexOf(hattedFirst, layout.BeardModel!(hatted.Beard));
        Assert.True(hairIdx >= 0 && beardIdx > hairIdx, "Far-visible shared hair must preload before near-only beard.");
    }

    [Fact]
    public void Plan_whole_body_layout_skips_null_sub_pieces_and_uses_far_cut_model_at_far_lod()
    {
        WardrobeCatalog catalog = TestWardrobeFixture.CreateCatalog(includeAncestriesAndTraits: false);
        PlacePeopleSpec place = new("whole-body", 21, "harbour");
        DrawnPerson beardedHatted = PlacePeopleGenerator.DrawOne(catalog, place, new PlaceResidentSpec(
            "wb-1", "clerk", Frame: "m", Face: "m_young", Hair: "short", Cut: "coat_m", Hat: "brim_m", Beard: "full"));

        // WholeBody factory: only CutModel and FarCutModel supplied; all sub-piece delegates are null.
        WardrobeAssetLayout wholeBody = WardrobeAssetLayout.WholeBody(
            cutModel: cut => $"people/{cut}.glb",
            farCutModel: cut => $"people/{cut}-far.glb");

        PersonAssemblyPlan nearPlan = PieceAssemblyPlanner.Plan(catalog, wholeBody, beardedHatted, PersonLod.Near);
        PieceSpec nearPiece = Assert.Single(nearPlan.Pieces);
        Assert.Equal(PersonPieceSlot.Coat, nearPiece.Slot);
        Assert.Equal("people/coat_m.glb", nearPiece.MeshPath);

        PersonAssemblyPlan farPlan = PieceAssemblyPlanner.Plan(catalog, wholeBody, beardedHatted, PersonLod.Far);
        PieceSpec farPiece = Assert.Single(farPlan.Pieces);
        Assert.Equal(PersonPieceSlot.Coat, farPiece.Slot);
        Assert.Equal("people/coat_m-far.glb", farPiece.MeshPath);

        // Preload puts far cut mesh strictly before near cut mesh with no duplicates.
        string[] preload = PieceAssemblyPlanner.CollectPreloadMeshes(catalog, wholeBody, [beardedHatted]);
        Assert.Equal(["people/coat_m-far.glb", "people/coat_m.glb"], preload);

        // When FarCutModel is omitted, Far LOD falls back to CutModel.
        WardrobeAssetLayout singleLodWholeBody = new(
            FaceModel: null,
            FaceTexture: null,
            FaceDryTexture: null,
            HairModel: null,
            CutModel: cut => $"people/{cut}.glb");
        PieceSpec fallbackFar = Assert.Single(PieceAssemblyPlanner.Plan(catalog, singleLodWholeBody, beardedHatted, PersonLod.Far).Pieces);
        Assert.Equal("people/coat_m.glb", fallbackFar.MeshPath);

        // Hybrid layout with FaceModel + CutModel + FarCutModel and null Hair/Hat/Beard models emits Coat + Head cleanly.
        WardrobeAssetLayout headAndBody = new(
            FaceModel: face => $"people/faces/{face}.glb",
            FaceTexture: null,
            FaceDryTexture: null,
            HairModel: null,
            CutModel: cut => $"people/{cut}.glb",
            FarCutModel: cut => $"people/{cut}-far.glb");
        PersonAssemblyPlan hybridNear = PieceAssemblyPlanner.Plan(catalog, headAndBody, beardedHatted, PersonLod.Near);
        Assert.Equal([PersonPieceSlot.Coat, PersonPieceSlot.Head], hybridNear.Pieces.Select(p => p.Slot).ToArray());
        Assert.Equal("people/coat_m.glb", hybridNear.Pieces[0].MeshPath);
        PersonAssemblyPlan hybridFar = PieceAssemblyPlanner.Plan(catalog, headAndBody, beardedHatted, PersonLod.Far);
        Assert.Equal([PersonPieceSlot.Coat, PersonPieceSlot.Head], hybridFar.Pieces.Select(p => p.Slot).ToArray());
        Assert.Equal("people/coat_m-far.glb", hybridFar.Pieces[0].MeshPath);

        // Legacy 11-argument positional construction continues to compile and behave identically.
        WardrobeAssetLayout positional = new(
            face => $"people/faces/{face}.glb",
            face => $"people/faces/{face}.png",
            null,
            (face, hair) => $"people/hair/{face}-{hair}.glb",
            cut => $"people/cuts/{cut}.glb",
            fabric => $"people/fabrics/{fabric}.png",
            null,
            hat => $"people/hats/{hat}.glb",
            hat => $"people/hats/{hat}.png",
            beard => $"people/groom/{beard}.glb",
            eye => $"people/eyes/{eye}.png");
        Assert.Equal(5, PieceAssemblyPlanner.Plan(catalog, positional, beardedHatted, PersonLod.Near).Pieces.Length);
    }
}
