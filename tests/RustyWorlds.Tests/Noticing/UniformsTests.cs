using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Telling;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Walking;
using NoticingSystem = RustyWorlds.Noticing.Noticing;

namespace RustyWorlds.Tests.Noticing;

public sealed class UniformsTests
{
    private static readonly JsonSerializerOptions PlainJson = new() { IncludeFields = true };

    // Real ItemDefinitions from Larder, mapped by game data to uniform pieces (including 2-slot Pike for multi-slot dedup).
    // Wearing.Of orders slots alphabetically (body, finger-1, right-hand), so Coat -> Ring -> Sword reads "coat, cap and sash".
    private static readonly Dictionary<ItemDefinitionId, UniformPiece> Pieces = new()
    {
        [Larder.Coat.Id] = new("watch", 0.5f, "coat"),
        [Larder.Ring.Id] = new("watch", 0.3f, "cap"),
        [Larder.Sword.Id] = new("watch", 0.3f, "sash"),
        [Larder.Pike.Id] = new("watch", 0.6f, "cloak"),
        [Larder.Cloak.Id] = new("raider", 0.6f, "raider coat"),
        [Larder.Lantern.Id] = new("raider", 0.5f, "raider cap"),
    };

    private sealed class Wardrobe
    {
        private readonly Cottage cottage = new();
        private readonly WearingTests.Body wearRules = new();
        private readonly Dictionary<string, Larder.Pack> packs = new(StringComparer.Ordinal);
        public Wearing Wearing { get; }

        public Wardrobe()
        {
            wearRules.Larder = cottage.Larder;
            Wearing = new Wearing(cottage.Contents, wearRules) { Wear = cottage.Larder.Wear, Lights = cottage.Larder.Lights };
            packs["player"] = cottage.Larder.PackFor(cottage.Player, carries: 80, places: 8, new PackLayout(8), apart: true);
        }

        public Larder.Pack PackOf(string who)
        {
            if (packs.TryGetValue(who, out Larder.Pack? pack)) return pack;
            ActorId actor = cottage.Put("keeper", new Vector3(packs.Count * 2f, 0, 0), who);
            pack = cottage.Larder.PackFor(actor, carries: 80, places: 8, new PackLayout(8), apart: true);
            packs[who] = pack;
            return pack;
        }

        public IReadOnlyList<Worn> WornBy(string who) =>
            packs.TryGetValue(who, out Larder.Pack? pack) ? Wearing.Of(pack.Its!) : [];

        public void Dress(string who, params ItemDefinition[] items)
        {
            Larder.Pack pack = PackOf(who);
            foreach (Worn worn in Wearing.Of(pack.Its!).ToArray())
            {
                if (Wearing.IsWorn(worn.Lot)) Assert.Null(Wearing.TakeOff(worn.Lot));
            }
            foreach (ItemDefinition item in items)
            {
                Lot? existing = pack.Its!.Lots.FirstOrDefault(lot => lot.Item == item.Id && !Wearing.IsWorn(lot));
                if (existing is null || existing.Value.Unique is null)
                {
                    cottage.Larder.Put(pack, item, 1);
                    existing = pack.Its!.Lots.First(lot => lot.Item == item.Id && !Wearing.IsWorn(lot));
                }
                Assert.Null(Wearing.PutOn(existing.Value));
            }
        }
    }

    private sealed class TestKnowingRules : IKnowingRules
    {
        public double UniformLasts { get; set; } = 300;
        public double ChangedLasts { get; set; } = 180;
        public double DeedLasts { get; set; } = 600;
        public Uniforms? Uniforms { get; set; }

        public double Lasts(string holder, Learned learned)
        {
            if (Uniforms.IsDeed(learned.Account)) return DeedLasts;
            if (Uniforms.IsChanged(learned.Account)) return ChangedLasts;
            return UniformLasts;
        }

        public string Name(string id) => id switch
        {
            "guard-1" => "Guard One",
            "guard-2" => "Guard Two",
            "guard-3" => "Guard Three",
            "player" => "the stranger",
            _ => id,
        };

        public string Say(Account account) => Uniforms?.Say(account, this) ?? $"{account.Matter}: {account.What}";
    }

    private sealed class TestUniformRules(Wardrobe wardrobe) : IUniformRules
    {
        public Dictionary<string, string?> TrueSides { get; } = new(StringComparer.Ordinal);
        public HashSet<(string Watcher, string Subject)> KnownFaces { get; } = [];
        public HashSet<string> NotJudgedByClothes { get; } = new(StringComparer.Ordinal);
        public HashSet<string> DoesNotJudgeByClothes { get; } = new(StringComparer.Ordinal);

        public double SawChangeWithin { get; set; } = Uniforms.DefaultSawChangeWithin;
        public double RemembersCloseFor { get; set; } = Uniforms.DefaultRemembersCloseFor;

        public UniformPiece? PieceOf(in Lot lot) => Pieces.TryGetValue(lot.Item, out UniformPiece piece) ? piece : null;
        public IReadOnlyList<Worn> WornBy(string subject) => wardrobe.WornBy(subject);
        public string? TrueSideOf(string subject) => TrueSides.TryGetValue(subject, out string? side) ? side : null;
        public bool JudgedByClothes(string subject) => !NotJudgedByClothes.Contains(subject);
        public bool JudgesByClothes(string watcher) => !DoesNotJudgeByClothes.Contains(watcher);
        public bool KnowsFace(string watcher, string subject) => KnownFaces.Contains((watcher, subject));

        public string SideName(string side) => side switch
        {
            "watch" => "The Watch",
            "crown" => "The Crown",
            "raider" => "Raiders",
            "town" => "Townsfolk",
            _ => side,
        };

        public Attitude Between(string side, string other) => (side, other) switch
        {
            (var a, var b) when a == b => Attitude.Friendly,
            ("watch", "crown") or ("crown", "watch") => Attitude.Friendly,
            ("watch", "raider") or ("raider", "watch") => Attitude.Hostile,
            ("crown", "raider") or ("raider", "crown") => Attitude.Hostile,
            ("watch", "wolf") or ("wolf", "watch") => Attitude.Hostile,
            ("player", "wolf") or ("wolf", "player") => Attitude.Hostile,
            _ => Attitude.Neutral,
        };
    }

    private sealed class PlainTalkRules : ITalkRules
    {
        public (double Least, double Most) Until(string speaker, string company) => (1, 1);
        public Saying Says(string teller, string to, Learned known, double at) => known.Account;
    }

    private sealed class SimpleMaker(Dictionary<ActorId, string?> sides) : IActorMaker<object, object>
    {
        public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes)
        {
            actor.Add(new Body(new BodySize(.3f, 1.8f)));
            if (sides.TryGetValue(who, out string? side) && side is not null) actor.Add(new Side(side));
        }
        public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
    }

    private sealed class SimpleRosterRules : IRosterRules
    {
        public Ground GroundAt(in Spot spot) => Ground.Ready;
        public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
        public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    }

    private static (Wardrobe Wardrobe, Knowledge Knowledge, TestKnowingRules KnowingRules, TestUniformRules Rules, Uniforms Uniforms) MakeRig()
    {
        Wardrobe wardrobe = new();
        TestKnowingRules knowing = new();
        Knowledge knowledge = new(knowing);
        TestUniformRules rules = new(wardrobe);
        Uniforms uniforms = new(knowledge, rules);
        knowing.Uniforms = uniforms;
        return (wardrobe, knowledge, knowing, rules, uniforms);
    }

    private static (Ledger<object, object> Ledger, Roster Roster, Sides Sides, Dictionary<string, ActorId> Ids, Dictionary<ActorId, string> Names) MakeSidesRig(
        Uniforms uniforms,
        TestUniformRules rules,
        Func<double> now,
        params (string Name, string? Side)[] actors)
    {
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        Dictionary<ActorId, string?> sideById = [];
        Dictionary<string, ActorId> ids = new(StringComparer.Ordinal);
        Dictionary<ActorId, string> names = [];
        Ledger<object, object> ledger = new(new SimpleMaker(sideById));
        Roster roster = new(store, ledger, new SimpleRosterRules());

        List<Placing> placings = [];
        int index = 0;
        foreach ((string name, string? side) in actors)
        {
            ActorOrigin origin = ActorOrigin.Seeded("gate", name);
            ActorId id = ledger.Know(origin);
            sideById[id] = side;
            ids[name] = id;
            names[id] = name;
            rules.TrueSides[name] = side;
            placings.Add(new(origin, new Spot("gate", new Vector3(index++ * 2f, 0, 0))));
        }
        roster.Belong("gate", placings);
        roster.Step(0);

        Sides sides = new(ledger, roster, rules.Between)
        {
            TakenFor = uniforms.ForSides(id => names.TryGetValue(id, out string? n) ? n : null, now),
        };
        return (ledger, roster, sides, ids, names);
    }

    // --- 1. Pure stateless DressOf, Clarity, ReadFromHere (no Knowledge needed) ---

    [Fact]
    public void Pure_stateless_dress_summarizes_none_partial_full_mixed_and_multislot_dedup()
    {
        Wardrobe wardrobe = new();
        Func<Lot, UniformPiece?> pieceOf = lot => Pieces.TryGetValue(lot.Item, out UniformPiece p) ? p : null;

        // Nothing worn
        DressAppearance none = Uniforms.DressOf(wardrobe.WornBy("player"), pieceOf);
        Assert.Equal(DressKind.None, none.Kind);
        Assert.Null(none.Side);
        Assert.Null(none.Describe());

        // Partial (Watch coat only = 0.5 < 1.0)
        wardrobe.Dress("player", Larder.Coat);
        DressAppearance partial = Uniforms.DressOf(wardrobe.WornBy("player"), pieceOf);
        Assert.Equal(DressKind.Partial, partial.Kind);
        Assert.Equal("watch", partial.Side);
        Assert.Equal("Partly The Watch: coat", partial.Describe(s => s == "watch" ? "The Watch" : s));

        // Full (Watch coat 0.5 + cap 0.3 + sash 0.3 = 1.1 >= 1.0)
        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        DressAppearance full = Uniforms.DressOf(wardrobe.WornBy("player"), pieceOf);
        Assert.Equal(DressKind.Uniform, full.Kind);
        Assert.Equal("watch", full.Side);
        Assert.Equal("The Watch: coat, cap and sash", full.Describe(s => s == "watch" ? "The Watch" : s));

        // Mixed sides (Watch coat + Raider cap)
        wardrobe.Dress("player", Larder.Coat, Larder.Lantern);
        DressAppearance mixed = Uniforms.DressOf(wardrobe.WornBy("player"), pieceOf);
        Assert.Equal(DressKind.Mixed, mixed.Kind);
        Assert.Null(mixed.Side);
        Assert.Equal("Mixed: coat and raider cap", mixed.Describe());

        // Multi-slot item (Larder.Pike occupies 2 slots in real Wearing, weight 0.6) is counted ONCE, not 1.2!
        wardrobe.Dress("player", Larder.Pike);
        Assert.Equal(2, wardrobe.WornBy("player").Count);
        DressAppearance multiSlot = Uniforms.DressOf(wardrobe.WornBy("player"), pieceOf);
        Assert.Equal(DressKind.Partial, multiSlot.Kind);
        Assert.Equal(0.6f, multiSlot.Total, 3);
        Assert.Single(multiSlot.Pieces);

        // Five 0.2f pieces reach Enough = 1.0f cleanly without float-sum rounding loss
        ReadOnlySpan<UniformPiece> fifths =
        [
            new("watch", 0.2f, "a"), new("watch", 0.2f, "b"), new("watch", 0.2f, "c"),
            new("watch", 0.2f, "d"), new("watch", 0.2f, "e"),
        ];
        DressAppearance exact = Uniforms.DressOf(fifths, enough: 1f);
        Assert.Equal(DressKind.Uniform, exact.Kind);
        Assert.Equal("watch", exact.Side);
    }

    [Fact]
    public void Pure_stateless_read_from_here_responds_to_distance_dark_and_smoke_without_knowledge()
    {
        UniformPiece[] companyUniform = [new("watch", 0.5f, "coat"), new("watch", 0.3f, "cap"), new("watch", 0.3f, "sash")];

        // Near in clear daylight: Certain + Detail
        PerceivedDress nearDay = Uniforms.ReadFromHere(companyUniform, metres: 8f, light: 1f, through: 1f);
        Assert.Equal((AppearanceRead.Uniform, "watch", Sure.Certain, true), (nearDay.Read, nearDay.Side, nearDay.Sure, nearDay.Detail));

        // Far in clear daylight (50 m -> clarity 20/70 = 0.286): Fairly sure, no fine detail
        PerceivedDress farDay = Uniforms.ReadFromHere(companyUniform, metres: 50f, light: 1f, through: 1f);
        Assert.Equal((AppearanceRead.Uniform, "watch", Sure.Fairly, false), (farDay.Read, farDay.Side, farDay.Sure, farDay.Detail));

        // Very far (120 m -> clarity 20/140 = 0.143 < 0.20): Unclear
        PerceivedDress tooFar = Uniforms.ReadFromHere(companyUniform, metres: 120f, light: 1f, through: 1f);
        Assert.Equal((AppearanceRead.Unclear, (string?)null, Sure.Hardly, false), (tooFar.Read, tooFar.Side, tooFar.Sure, tooFar.Detail));

        // Thick smoke at 10 m (through = 0.2 -> clarity 0.667 * 0.2 = 0.133 < 0.20): Unclear
        PerceivedDress inSmoke = Uniforms.ReadFromHere(companyUniform, metres: 10f, light: 1f, through: 0.2f);
        Assert.Equal(AppearanceRead.Unclear, inSmoke.Read);

        // Moonlight without lamp at 5 m (light = 0.1 -> clarity 0.08 < 0.20): Unclear
        PerceivedDress inDark = Uniforms.ReadFromHere(companyUniform, metres: 5f, light: 0.1f, through: 1f);
        Assert.Equal(AppearanceRead.Unclear, inDark.Read);

        // Zero allocation for company-scale stateless span query
        RustyWorlds.Tests.Memory.None(() =>
        {
            _ = Uniforms.ReadFromHere(companyUniform, 30f, 1f, 0.7f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) _ = Uniforms.ReadFromHere(companyUniform, 30f, 1f, 0.7f);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }

    // --- 2. Clothes observations in Knowledge, WearingAs, smoke & fading ---

    [Fact]
    public void Wearing_none_partial_and_full_uniform_updates_knowledge_and_does_not_false_trigger_out_of_smoke()
    {
        (Wardrobe wardrobe, Knowledge knowledge, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        rules.TrueSides["guard-1"] = "watch";
        rules.TrueSides["player"] = null;

        // First seen through smoke (Unclear) -> Unsure/Unclear
        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "player", metres: 10f, at: 1.0, light: 1f, through: 0.2f);
        TakenAs inSmoke = uniforms.TakenFor("guard-1", "player", 1.0);
        Assert.Equal((TakenKind.Unsure, TakenReason.Unclear), (inSmoke.Kind, inSmoke.Reason));

        // Walks out of smoke half a second later -> NOT a "saw change"! Cleanly taken for Watch.
        uniforms.Observe("guard-1", "player", metres: 8f, at: 1.5, light: 1f, through: 1f);
        TakenAs clearWatch = uniforms.TakenFor("guard-1", "player", 1.5);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes, Sure.Certain), (clearWatch.Kind, clearWatch.Side, clearWatch.Reason, clearWatch.Sure));
        Assert.Equal("The Watch: coat, cap and sash", uniforms.WearingAsLine("player"));

        // Steps back into thick smoke at t=2.0 -> Unclear glance does NOT wipe out the clear Watch sighting!
        uniforms.Observe("guard-1", "player", metres: 10f, at: 2.0, light: 1f, through: 0.1f);
        TakenAs stillWatch = uniforms.TakenFor("guard-1", "player", 2.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes), (stillWatch.Kind, stillWatch.Side, stillWatch.Reason));

        // Prose line via KnowledgeWords.Say
        Assert.Contains("the stranger wears The Watch: coat, cap and sash", knowledge.Say(clearWatch.Learned!));

        // Stepping closer from 50 m (Fairly) to 8 m (Certain) in the same uniform upgrades certainty without triggering SawChange
        uniforms.Observe("guard-2", "player", metres: 50f, at: 10.0);
        TakenAs far = uniforms.TakenFor("guard-2", "player", 10.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes, Sure.Fairly), (far.Kind, far.Side, far.Reason, far.Sure));
        uniforms.Observe("guard-2", "player", metres: 8f, at: 11.0);
        TakenAs near = uniforms.TakenFor("guard-2", "player", 11.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes, Sure.Certain), (near.Kind, near.Side, near.Reason, near.Sure));

        // Partial and Mixed clothes both resolve as Unsure (Unidentified to Sides)
        wardrobe.Dress("player", Larder.Coat);
        uniforms.Observe("guard-3", "player", metres: 8f, at: 20.0);
        TakenAs partial = uniforms.TakenFor("guard-3", "player", 20.0);
        Assert.Equal((TakenKind.Unsure, "watch", TakenReason.PartialClothes), (partial.Kind, partial.Side, partial.Reason));
        Assert.Equal(PerceivedSide.Unidentified, uniforms.SideFor("guard-3", "player", 20.0));

        wardrobe.Dress("player", Larder.Coat, Larder.Lantern);
        uniforms.Observe("guard-3", "player", metres: 8f, at: 30.0);
        TakenAs mixed = uniforms.TakenFor("guard-3", "player", 30.0);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.MixedClothes), (mixed.Kind, mixed.Side, mixed.Reason));
        Assert.Equal(PerceivedSide.Unidentified, uniforms.SideFor("guard-3", "player", 30.0));
    }

    // --- 3. Changing in plain sight & close-up unmasked memory (Lead Point 2) ---

    [Fact]
    public void Changing_in_plain_sight_fools_nobody_and_can_be_told_on()
    {
        (Wardrobe wardrobe, Knowledge knowledge, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        rules.TrueSides["guard-1"] = "watch";
        rules.TrueSides["guard-2"] = "watch";
        rules.TrueSides["player"] = null;

        // Guard-1 sees player in plain clothes at 8 m (outside CloseFaceMetres = 4 m)
        uniforms.Observe("guard-1", "player", metres: 8f, at: 10.0);
        Assert.Equal(TakenKind.Nobody, uniforms.TakenFor("guard-1", "player", 10.0).Kind);

        // Player equips full Watch uniform 1 second later right in front of guard-1 (<= SawChangeWithin = 2 s)
        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "player", metres: 8f, at: 11.0);

        TakenAs caught = uniforms.TakenFor("guard-1", "player", 11.0);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.SawChange), (caught.Kind, caught.Side, caught.Reason));
        Assert.Equal(PerceivedSide.Unidentified, uniforms.SideFor("guard-1", "player", 11.0));

        // Swapping pieces again in front of guard-1 does NOT erase the original "was nobody" change record
        wardrobe.Dress("player", Larder.Coat);
        uniforms.Observe("guard-1", "player", metres: 8f, at: 11.5);
        TakenAs stillCaught = uniforms.TakenFor("guard-1", "player", 11.5);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.SawChange), (stillCaught.Kind, stillCaught.Side, stillCaught.Reason));

        // Guard-1 tells guard-2 via Talk.Tell -> guard-2 also knows with source & age and isn't fooled!
        Talk talk = new(new PlainTalkRules(), knowledge, (_, _, _) => { });
        talk.Tell("guard-1", "guard-2", 15.0);
        TakenAs toldGuard = uniforms.TakenFor("guard-2", "player", 15.0);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.SawChange, Sure.Fairly), (toldGuard.Kind, toldGuard.Side, toldGuard.Reason, toldGuard.Sure));
        Assert.Equal(("guard-1", "guard-1", How.Told), (toldGuard.Learned!.From, toldGuard.Learned.Account.Began, toldGuard.Learned.How));
    }

    [Fact]
    public void Raider_putting_on_watch_coat_in_plain_sight_is_still_taken_for_raider()
    {
        (Wardrobe wardrobe, _, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        double now = 10.0;
        (_, _, Sides sides, Dictionary<string, ActorId> ids, _) = MakeSidesRig(uniforms, rules, () => now,
            ("guard-1", "watch"), ("raider-1", "raider"));

        wardrobe.Dress("raider-1", Larder.Cloak, Larder.Lantern);
        uniforms.Observe("guard-1", "raider-1", metres: 8f, at: now);
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-1"], ids["raider-1"]));

        // Swaps into full Watch uniform right in front of guard-1
        now = 11.0;
        wardrobe.Dress("raider-1", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "raider-1", metres: 8f, at: now);

        TakenAs taken = uniforms.TakenFor("guard-1", "raider-1", now);
        Assert.Equal((TakenKind.Side, "raider", TakenReason.SawChange), (taken.Kind, taken.Side, taken.Reason));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-1"], ids["raider-1"]));
    }

    [Fact]
    public void Dressing_round_a_corner_passes_when_seen_from_afar_but_fails_when_seen_close_up_recently()
    {
        (Wardrobe wardrobe, _, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        rules.TrueSides["guard-1"] = "watch";
        rules.TrueSides["guard-2"] = "watch";
        rules.TrueSides["player"] = null;

        // Guard-1 challenged player from 8 m (> CloseFaceMetres = 4 m)
        uniforms.Observe("guard-1", "player", metres: 8f, at: 10.0);
        // Guard-2 saw player face-to-face at 2.5 m (<= CloseFaceMetres, clarity >= FaceClarity)
        uniforms.Observe("guard-2", "player", metres: 2.5f, at: 10.0);

        // Player goes round a corner (out of sight for 15 s > SawChangeWithin = 2 s) and dons full Watch uniform
        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);

        // Returns at t = 25 (within RemembersCloseFor = 60 s) at 5 m (clarity 0.80 >= FaceClarity = 0.75)
        uniforms.Observe("guard-1", "player", metres: 5f, at: 25.0);
        uniforms.Observe("guard-2", "player", metres: 5f, at: 25.0);

        // Guard-1 is fooled!
        TakenAs g1 = uniforms.TakenFor("guard-1", "player", 25.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes), (g1.Kind, g1.Side, g1.Reason));

        // Guard-2 remembers seeing player's face up close without the coat!
        TakenAs g2 = uniforms.TakenFor("guard-2", "player", 25.0);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.SeenCloseBefore), (g2.Kind, g2.Side, g2.Reason));
        Assert.Equal(How.Reasoned, g2.Learned!.How);
        long changeNumber = g2.Learned.Account.Number;

        // Repeated observations after close-face recognition refresh via Keeps (same account number, 0 allocations)
        uniforms.Observe("guard-2", "player", metres: 5f, at: 25.1);
        for (int i = 0; i < 100; i++) uniforms.Observe("guard-2", "player", metres: 5f, at: 25.2 + i * 0.05);
        TakenAs g2Still = uniforms.TakenFor("guard-2", "player", 30.15);
        Assert.Equal((TakenKind.Unsure, TakenReason.SeenCloseBefore, changeNumber), (g2Still.Kind, g2Still.Reason, g2Still.Learned!.Account.Number));
        RustyWorlds.Tests.Memory.None(() =>
        {
            (Wardrobe freshWardrobe, _, _, TestUniformRules freshRules, Uniforms freshUniforms) = MakeRig();
            freshRules.TrueSides["guard-2"] = "watch";
            freshRules.TrueSides["player"] = null;
            freshUniforms.Observe("guard-2", "player", metres: 2.5f, at: 10.0);
            freshWardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
            freshUniforms.Observe("guard-2", "player", metres: 5f, at: 25.0);
            freshUniforms.Observe("guard-2", "player", metres: 5f, at: 25.1);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) freshUniforms.Observe("guard-2", "player", metres: 5f, at: 25.2 + i * 0.05);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });

        // Once RemembersCloseFor and ChangedLasts have passed, guard-2 no longer remembers and accepts the uniform
        uniforms.Observe("guard-2", "player", metres: 5f, at: 300.0);
        TakenAs g2Later = uniforms.TakenFor("guard-2", "player", 300.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes), (g2Later.Kind, g2Later.Side, g2Later.Reason));
    }

    [Fact]
    public void Completing_a_partial_uniform_in_plain_sight_does_not_fool_the_guard()
    {
        (Wardrobe wardrobe, _, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        rules.TrueSides["guard-1"] = "watch";
        wardrobe.Dress("player", Larder.Coat);
        uniforms.Observe("guard-1", "player", metres: 8f, at: 10.0);
        Assert.Equal((TakenKind.Unsure, TakenReason.PartialClothes), (uniforms.TakenFor("guard-1", "player", 10.0).Kind, uniforms.TakenFor("guard-1", "player", 10.0).Reason));

        // Puts on cap and sash right in front of the guard
        wardrobe.Dress("player", Larder.Coat, Larder.Ring, Larder.Sword);
        uniforms.Observe("guard-1", "player", metres: 8f, at: 11.0);
        TakenAs caught = uniforms.TakenFor("guard-1", "player", 11.0);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.SawChange), (caught.Kind, caught.Side, caught.Reason));
    }

    // --- 4. Known face beats any coat ---

    [Fact]
    public void Known_face_by_rule_or_knowledge_beats_any_coat_and_can_be_told_on()
    {
        (Wardrobe wardrobe, Knowledge knowledge, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        double now = 10.0;
        (_, _, Sides sides, Dictionary<string, ActorId> ids, _) = MakeSidesRig(uniforms, rules, () => now,
            ("guard-1", "watch"), ("guard-2", "watch"), ("raider-1", "raider"));

        wardrobe.Dress("raider-1", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "raider-1", metres: 8f, at: now);
        uniforms.Observe("guard-2", "raider-1", metres: 8f, at: now);
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["raider-1"]));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-2"], ids["raider-1"]));

        // Static KnowsFace beats the Watch coat
        rules.KnownFaces.Add(("guard-1", "raider-1"));
        TakenAs knownByRule = uniforms.TakenFor("guard-1", "raider-1", now);
        Assert.Equal((TakenKind.Side, "raider", TakenReason.KnownFace), (knownByRule.Kind, knownByRule.Side, knownByRule.Reason));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-1"], ids["raider-1"]));

        // RecognizeFace recorded in Knowledge beats the coat and can be told on to guard-2
        rules.KnownFaces.Clear();
        uniforms.RecognizeFace("guard-1", "raider-1", at: 12.0);
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-1"], ids["raider-1"]));

        Talk talk = new(new PlainTalkRules(), knowledge, (_, _, _) => { });
        now = 15.0;
        talk.Tell("guard-1", "guard-2", now);
        TakenAs toldFace = uniforms.TakenFor("guard-2", "raider-1", now);
        Assert.Equal((TakenKind.Side, "raider", TakenReason.KnownFace, Sure.Fairly), (toldFace.Kind, toldFace.Side, toldFace.Reason, toldFace.Sure));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-2"], ids["raider-1"]));
    }

    // --- 5. Deeds, victim side, intended, telling on, peace stays peace, fading (Lead Points 3, 4, 5) ---

    [Fact]
    public void Witnessed_deed_beats_coat_and_known_face_respects_victim_side_and_ignores_stray_blows()
    {
        (Wardrobe wardrobe, Knowledge knowledge, TestKnowingRules knowing, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        knowing.DeedLasts = 100;
        double now = 10.0;
        (Ledger<object, object> ledger, _, Sides sides, Dictionary<string, ActorId> ids, _) = MakeSidesRig(uniforms, rules, () => now,
            ("guard-1", "watch"), ("guard-2", "watch"), ("guard-3", "watch"), ("crown-1", "crown"), ("town-1", "town"), ("player", "watch"));

        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        foreach (string w in new[] { "guard-1", "guard-2", "guard-3", "crown-1", "town-1" })
            uniforms.Observe(w, "player", metres: 8f, at: now);

        // Even if guard-1 knows player's face as a Watch comrade, they are friendly before any deed
        rules.KnownFaces.Add(("guard-1", "player"));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["player"]));

        // 1. Stray blow (intended: false) does NOT make a traitor!
        Assert.Null(uniforms.WitnessedDeed("guard-1", "player", victimSide: "watch", at: 12.0, intended: false));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["player"]));

        // 2. Striking a Raider while wearing a Watch coat does NOT turn the Watch against you!
        uniforms.WitnessedDeed("guard-1", "player", victimSide: "raider", at: 13.0, intended: true);
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["player"]));

        // 3. Intentionally striking one of the Watch turns eyewitnesses (Watch + allied Crown) Hostile,
        // beating both Watch coat AND known face — while neutral townsfolk stay neutral and unseen guard-3 stays friendly!
        now = 15.0;
        uniforms.WitnessedDeed("guard-1", "player", victimSide: "watch", at: now, intended: true);
        uniforms.WitnessedDeed("guard-2", "player", victimSide: "watch", at: now, intended: true);
        uniforms.WitnessedDeed("crown-1", "player", victimSide: "watch", at: now, intended: true);
        uniforms.WitnessedDeed("town-1", "player", victimSide: "watch", at: now, intended: true);

        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-1"], ids["player"]));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-2"], ids["player"]));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["crown-1"], ids["player"]));
        Assert.Equal(Attitude.Neutral, sides.Of(ids["town-1"], ids["player"]));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-3"], ids["player"]));

        // DeedAccount records victimSide ("watch") in Who, never an invented doer side
        TakenAs g1Deed = uniforms.TakenFor("guard-1", "player", now);
        Assert.Equal((TakenKind.Deed, "watch", TakenReason.Deed, Attitude.Hostile), (g1Deed.Kind, g1Deed.Side, g1Deed.Reason, g1Deed.Attitude));
        Assert.Equal("watch", g1Deed.Learned!.Account.Who);

        // 4. Guard-2 tells guard-3 via Talk.Tell -> now guard-3 turns Hostile too, with source and age!
        Talk talk = new(new PlainTalkRules(), knowledge, (_, _, _) => { });
        now = 20.0;
        talk.Tell("guard-2", "guard-3", now);
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-3"], ids["player"]));
        TakenAs g3Deed = uniforms.TakenFor("guard-3", "player", now);
        Assert.Equal(("guard-2", "guard-2", 15.0, 20.0, Sure.Fairly),
            (g3Deed.Learned!.From, g3Deed.Learned.Account.Began, g3Deed.Learned.Account.At, g3Deed.Learned.Since, g3Deed.Sure));

        // 5. Peace stays peace: personal Ledger.Hold beats the witnessed deed!
        ledger.Hold(ids["guard-1"], ids["player"], Attitude.Friendly);
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["player"]));
        ledger.Hold(ids["guard-1"], ids["player"], null);
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-1"], ids["player"]));

        // 6. Deeds fade by IKnowingRules.Lasts (DeedLasts = 100 s -> gone by t = 115)
        now = 120.0;
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["player"]));
    }

    [Fact]
    public void Unidentified_deed_with_null_By_does_not_turn_watcher_against_subject()
    {
        (Wardrobe wardrobe, Knowledge knowledge, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        rules.TrueSides["guard-1"] = "watch";
        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "player", metres: 8f, at: 10.0);

        // Simulates INoticingRules.Saw stripping By = null when the watcher could not tell who struck in the dark
        Account unidentified = uniforms.DeedAccount("player", "watch", at: 12.0) with { By = null };
        knowledge.Learns("guard-1", unidentified, How.Saw, 12.0);

        TakenAs taken = uniforms.TakenFor("guard-1", "player", 12.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes), (taken.Kind, taken.Side, taken.Reason));
    }

    // --- 6. Holds for everybody (NPC vs NPC) and non-clothed fallback (Lead Point 1) ---

    [Fact]
    public void Holds_for_npc_vs_npc_and_falls_back_to_true_side_for_animals_and_player()
    {
        (Wardrobe wardrobe, _, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        double now = 10.0;
        (_, _, Sides sides, Dictionary<string, ActorId> ids, _) = MakeSidesRig(uniforms, rules, () => now,
            ("watch-1", "watch"), ("watch-2", "watch"), ("raider-1", "raider"), ("wolf", "wolf"), ("player", "player"));

        rules.NotJudgedByClothes.Add("wolf");
        rules.DoesNotJudgeByClothes.Add("wolf");
        rules.DoesNotJudgeByClothes.Add("player");

        // Watch soldier puts on a Raider uniform: own side treats him as Hostile, Raider treats him as Friendly!
        wardrobe.Dress("watch-1", Larder.Cloak, Larder.Lantern);
        uniforms.Observe("watch-2", "watch-1", metres: 10f, at: now);
        uniforms.Observe("raider-1", "watch-1", metres: 10f, at: now);

        Assert.Equal(Attitude.Hostile, sides.Of(ids["watch-2"], ids["watch-1"]));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["raider-1"], ids["watch-1"]));

        // Once watch-2 knows watch-1's face, watch-2 knows him as Friendly even in the Raider coat
        rules.KnownFaces.Add(("watch-2", "watch-1"));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["watch-2"], ids["watch-1"]));

        // Non-clothed actors (wolf) and player return null from SideFor and fall back to true Side in Sides.Of
        Assert.Null(uniforms.SideFor("watch-2", "wolf", now));
        Assert.Null(uniforms.SideFor("player", "wolf", now));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["watch-2"], ids["wolf"]));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["player"], ids["wolf"]));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["wolf"], ids["player"]));
    }

    // --- 7. Save & reload round-trip + IExplains ---

    [Fact]
    public void Beliefs_survive_knowledge_save_and_reload_and_explain_in_inspector()
    {
        (Wardrobe wardrobe, Knowledge knowledge, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        double now = 15.0;
        (Ledger<object, object> ledger, Roster roster, _, Dictionary<string, ActorId> ids, Dictionary<ActorId, string> names) = MakeSidesRig(uniforms, rules, () => now,
            ("guard-1", "watch"), ("guard-2", "watch"), ("player", null));

        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "player", metres: 8f, at: 10.0);
        uniforms.WitnessedDeed("guard-2", "player", "watch", at: 12.0, intended: true);

        // Save and restore into a brand new Knowledge + Uniforms instance
        string json = JsonSerializer.Serialize(knowledge.Read(15.0), PlainJson);
        TestKnowingRules reloadedKnowing = new();
        Knowledge reloadedKnowledge = new(reloadedKnowing);
        reloadedKnowledge.Restore(JsonSerializer.Deserialize<KnowledgeState>(json, PlainJson)!);
        Uniforms reloaded = new(reloadedKnowledge, rules) { IdOf = id => names.TryGetValue(id, out string? n) ? n : null };
        reloadedKnowing.Uniforms = reloaded;

        TakenAs g1 = reloaded.TakenFor("guard-1", "player", 15.0);
        TakenAs g2 = reloaded.TakenFor("guard-2", "player", 15.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes), (g1.Kind, g1.Side, g1.Reason));
        Assert.Equal((TakenKind.Deed, "watch", TakenReason.Deed, Attitude.Hostile), (g2.Kind, g2.Side, g2.Reason, g2.Attitude));

        // Knowledge.OfMatter returns only entries for that matter
        List<Learned> entries = [];
        reloadedKnowledge.OfMatter("guard-2", reloaded.MatterOf("player"), 15.0, entries);
        Assert.Single(entries);

        // IExplains reports beliefs and worn uniform through real Inspector
        roster.Step(15.0);
        Inspector inspector = new(roster, ledger, id => names[id], t => $"{t:0}s", () => ids["player"], reloaded);
        Inspected inspectedGuard = inspector.Of(ids["guard-1"]);
        Assert.Contains(inspectedGuard.Lines, line => line.About == About.Knows && line.Line.Contains("The Watch"));
        Inspected inspectedPlayer = inspector.Of(ids["player"]);
        Assert.Contains(inspectedPlayer.Lines, line => line.About == About.Is && line.Line.Contains("The Watch: coat, cap and sash"));
    }

    [Fact]
    public void Taken_for_keeps_backing_source_and_age_when_a_forgotten_account_is_told_again()
    {
        (Wardrobe wardrobe, Knowledge knowledge, TestKnowingRules knowing, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        knowing.UniformLasts = 100;
        rules.TrueSides["guard-1"] = "watch";
        rules.TrueSides["guard-2"] = "watch";
        wardrobe.Dress("player", Larder.Coat, Larder.Ring, Larder.Sword);
        Talk talk = new(new PlainTalkRules(), knowledge, (_, _, _) => { });

        // Guard-1 sees player's Watch coat at t=0 and tells guard-2 at t=10
        uniforms.Observe("guard-1", "player", metres: 8f, at: 0.0);
        talk.Tell("guard-1", "guard-2", 10.0);
        Assert.Equal("guard-1", uniforms.TakenFor("guard-2", "player", 10.0).Learned!.From);

        // Guard-1 keeps seeing the coat via Keeps (same Account.Number) while guard-2's first copy expires (> 100 s)
        uniforms.Observe("guard-1", "player", metres: 8f, at: 60.0);
        uniforms.Observe("guard-1", "player", metres: 8f, at: 130.0);
        Assert.Equal(TakenKind.Unknown, uniforms.TakenFor("guard-2", "player", 130.0).Kind);

        // Guard-1 tells guard-2 again at t=130 without any save/cleanup in between: Hears appends a live entry with the same Number
        talk.Tell("guard-1", "guard-2", 130.0);
        TakenAs retold = uniforms.TakenFor("guard-2", "player", 130.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes, Sure.Fairly), (retold.Kind, retold.Side, retold.Reason, retold.Sure));
        Assert.NotNull(retold.Learned);
        Assert.Equal(("guard-1", "guard-1", 130.0, How.Told), (retold.Learned!.From, retold.Learned.Account.Began, retold.Learned.Since, retold.Learned.How));
    }

    // --- 8. Zero per-call allocations in Sides.Of, SideFor, and steady-state Observe (Lead Point 6) ---

    [Fact]
    public void Hot_paths_allocate_zero_bytes_per_call() => RustyWorlds.Tests.Memory.None(() =>
    {
        (Wardrobe wardrobe, Knowledge knowledge, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        double now = 10.0;
        (_, _, Sides sides, Dictionary<string, ActorId> ids, _) = MakeSidesRig(uniforms, rules, () => now,
            ("guard-1", "watch"), ("guard-2", "watch"), ("guard-3", "watch"), ("player", null), ("wolf", "wolf"));
        rules.NotJudgedByClothes.Add("wolf");
        wardrobe.Dress("player", Larder.Coat, Larder.Ring, Larder.Sword);

        // Warm up caches (MatterOf, Wearing.Of, initial Observe, overlapping told sighting, initial deed)
        uniforms.Observe("guard-1", "player", metres: 8f, at: now);
        uniforms.Observe("guard-3", "player", metres: 8f, at: now);
        // Overlapping account at the same moment forces CompareQuality on both ClearPick slots every resolution
        Talk talk = new(new PlainTalkRules(), knowledge, (_, _, _) => { });
        talk.Tell("guard-3", "guard-1", now);

        uniforms.Observe("guard-2", "player", metres: 2.5f, at: now);
        uniforms.WitnessedDeed("guard-2", "player", "watch", at: now, intended: true);
        _ = sides.Of(ids["guard-1"], ids["player"]);
        _ = sides.Of(ids["guard-2"], ids["player"]);
        _ = sides.Of(ids["guard-1"], ids["wolf"]);
        _ = uniforms.SideFor("guard-1", "player", now);
        uniforms.Observe("guard-1", "player", metres: 8f, at: now + 0.1);
        uniforms.Observe("guard-2", "player", metres: 2.5f, at: now + 0.1);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            now = 10.2 + i * 0.01;
            _ = sides.Of(ids["guard-1"], ids["player"]);
            _ = sides.Of(ids["guard-2"], ids["player"]);
            _ = sides.Of(ids["guard-1"], ids["wolf"]);
            _ = uniforms.SideFor("guard-1", "player", now);
            uniforms.Observe("guard-1", "player", metres: 8f, at: now);
            uniforms.Observe("guard-2", "player", metres: 2.5f, at: now);
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    });

    // --- 9. Integration with Noticing.Shows (walls block eyewitnesses) and Noticing.Sounds (shout tells inner guard) ---

    private sealed class GateNoticingRules(List<Watcher> watchers, List<Subject> subjects) : INoticingRules
    {
        public void Watchers(List<Watcher> into) => into.AddRange(watchers);
        public void Subjects(List<Subject> into) => into.AddRange(subjects);
        public bool Minds(in Watcher watcher, in Subject subject) => true;
        public Account Knows(in Watcher watcher, in Subject subject, double at) =>
            new(subject.Thing.Id, "seen") { By = subject.Thing.Id, At = at, Where = SpotOf(subject.Thing) };
        public Spot? SpotOf(in Thing thing) => new("gate", thing.Feet);
        public Taking By(string watcher) => new() { Warns = 0, Chance = 0 };
    }

    [Fact]
    public void Noticing_shows_delivers_deed_only_to_eyewitnesses_and_sound_cry_tells_guard_behind_wall()
    {
        (Wardrobe wardrobe, Knowledge knowledge, _, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        double now = 0;
        (_, _, Sides sides, Dictionary<string, ActorId> ids, _) = MakeSidesRig(uniforms, rules, () => now,
            ("guard-1", "watch"), ("guard-2", "watch"), ("guard-3", "watch"), ("player", null));

        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);

        // Wall at Z = 5 separates outer gate (Z <= 4) from inner guard-3 (Z = 8)
        List<(Vector3 Min, Vector3 Max)> walls = [(new Vector3(-10, 0, 5), new Vector3(10, 4, 6))];
        Barriers barriers = Boxes.Between(walls);

        List<Watcher> watchers =
        [
            new("guard-1", new Gaze(new Vector3(-2, 1.6f, 2), new Vector3(0, 0, -1))),
            new("guard-2", new Gaze(new Vector3(2, 1.6f, 2), new Vector3(0, 0, -1))),
            new("guard-3", new Gaze(new Vector3(0, 1.6f, 8), new Vector3(0, 0, -1))),
        ];
        List<Subject> subjects =
        [
            new(new Thing("player", ThingKind.Someone, new Vector3(0, 0, -2), new BodySize(.35f, 1.75f))),
        ];

        NoticingSystem noticing = new(new GateNoticingRules(watchers, subjects), barriers, knowledge);

        // Step noticing so guard-1 and guard-2 see player in Watch uniform; guard-3 also saw player earlier before wall
        for (int i = 1; i <= 16; i++) noticing.Step(now = i * 0.125);
        uniforms.Observe("guard-1", "player", metres: 4.5f, at: now);
        uniforms.Observe("guard-2", "player", metres: 4.5f, at: now);
        uniforms.Observe("guard-3", "player", metres: 6f, at: now);
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["player"]));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-2"], ids["player"]));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-3"], ids["player"]));

        // Player strikes guard-1 in full Watch uniform -> Noticing.Shows delivers deed to guard-1 and guard-2, NOT guard-3 behind wall!
        now += 0.25;
        noticing.Shows("player", uniforms.DeedAccount("player", "watch", now, where: new Spot("gate", new Vector3(0, 0, -2)), happening: 42), plain: 2f, at: now);
        noticing.Step(now += 0.25);

        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-1"], ids["player"]));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-2"], ids["player"]));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-3"], ids["player"]));

        // Guard-2 shouts what he saw -> Noticing.Sounds(Tells: true) carries through the wall to guard-3!
        Account guard2Deed = uniforms.TakenFor("guard-2", "player", now).Learned!.Account;
        noticing.Sounds(new Sound("guard-2", new Vector3(2, 0, 2), Carries: 40f, Says: guard2Deed) { Tells = true }, at: now);
        noticing.Step(now += 0.5);

        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-3"], ids["player"]));
        TakenAs g3 = uniforms.TakenFor("guard-3", "player", now);
        Assert.Equal((TakenKind.Deed, How.Told, "guard-2", Sure.Fairly), (g3.Kind, g3.Learned!.How, g3.Learned.From, g3.Sure));

        // ChangeAccount via Noticing.Shows also respects walls (delivered to outer eyewitnesses, not guard-3 behind wall)
        noticing.Shows("player", uniforms.ChangeAccount("player", now + 1, wasSide: null), plain: 2f, at: now + 1);
        noticing.Step(now += 1.25);
        Assert.Contains(knowledge.Of("guard-1", now), l => Uniforms.IsChanged(l.Account));
        Assert.DoesNotContain(knowledge.Of("guard-3", now), l => Uniforms.IsChanged(l.Account));
    }

    // --- 10. Shedding a friendly uniform in plain sight (#13258) ---

    [Fact]
    public void Shedding_friendly_uniform_makes_watcher_wonder_even_if_put_back_on_until_faded_while_known_face_and_raider_behave_right()
    {
        (Wardrobe wardrobe, Knowledge knowledge, TestKnowingRules knowing, TestUniformRules rules, Uniforms uniforms) = MakeRig();
        knowing.ChangedLasts = 120;
        knowing.UniformLasts = 600;
        double now = 10.0;
        (_, _, Sides sides, Dictionary<string, ActorId> ids, _) = MakeSidesRig(uniforms, rules, () => now,
            ("guard-1", "watch"), ("guard-2", "watch"), ("guard-3", "watch"), ("player", null), ("watchman-known", "watch"), ("raider-1", "raider"));

        // 1. Player wears full Watch uniform in front of guard-1 (close up, <= CloseFaceMetres = 4 m), then takes off cap -> guard-1 wonders (SawChange, Neutral).
        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "player", metres: 2.0f, at: now);
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["player"]));

        now = 11.0;
        wardrobe.Dress("player", Larder.Coat, Larder.Ring); // cap removed -> partial Watch (0.8 < 1.0)
        uniforms.Observe("guard-1", "player", metres: 2.0f, at: now);
        TakenAs wondered = uniforms.TakenFor("guard-1", "player", now);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.SawChange, Sure.Certain), (wondered.Kind, wondered.Side, wondered.Reason, wondered.Sure));
        Assert.Equal(Attitude.Neutral, sides.Of(ids["guard-1"], ids["player"]));

        // Put the cap BACK ON right before guard-1's eyes: full uniform does NOT wash away the wondering while remembered.
        now = 12.0;
        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "player", metres: 2.0f, at: now);
        TakenAs stillWonders = uniforms.TakenFor("guard-1", "player", now);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.SawChange, Sure.Certain), (stillWonders.Kind, stillWonders.Side, stillWonders.Reason, stillWonders.Sure));
        Assert.Equal(Attitude.Neutral, sides.Of(ids["guard-1"], ids["player"]));

        // 5. Guard-1 tells guard-2 via Talk.Tell -> guard-2 wonders too, less surely (Fairly), with source & age; seeing full uniform does not erase it.
        Talk talk = new(new PlainTalkRules(), knowledge, (_, _, _) => { });
        now = 15.0;
        talk.Tell("guard-1", "guard-2", now);
        uniforms.Observe("guard-2", "player", metres: 5.0f, at: now + 1);
        TakenAs toldWonders = uniforms.TakenFor("guard-2", "player", now + 1);
        Assert.Equal((TakenKind.Unsure, (string?)null, TakenReason.SawChange, Sure.Fairly), (toldWonders.Kind, toldWonders.Side, toldWonders.Reason, toldWonders.Sure));
        Assert.Equal(("guard-1", "guard-1", How.Told), (toldWonders.Learned!.From, toldWonders.Learned.Account.Began, toldWonders.Learned.How));
        Assert.Equal((stillWonders.Learned!.Account.At, 12.0, 15.0), (toldWonders.Learned.Account.At, toldWonders.Learned.Account.At, toldWonders.Learned.Since));
        Assert.Equal(Attitude.Neutral, sides.Of(ids["guard-2"], ids["player"]));

        // 3. Somebody whose face guard-1 knows (both static KnowsFace and Knowledge.RecognizeFace) takes the cap off -> no wondering!
        rules.KnownFaces.Add(("guard-1", "watchman-known"));
        wardrobe.Dress("watchman-known", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "watchman-known", metres: 2.0f, at: 20.0);
        wardrobe.Dress("watchman-known", Larder.Coat, Larder.Ring);
        uniforms.Observe("guard-1", "watchman-known", metres: 2.0f, at: 21.0);
        TakenAs knownStatic = uniforms.TakenFor("guard-1", "watchman-known", 21.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.KnownFace), (knownStatic.Kind, knownStatic.Side, knownStatic.Reason));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["watchman-known"]));

        uniforms.RecognizeFace("guard-3", "watchman-known", at: 20.0);
        wardrobe.Dress("watchman-known", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-3", "watchman-known", metres: 2.0f, at: 20.5);
        wardrobe.Dress("watchman-known", Larder.Coat, Larder.Ring);
        uniforms.Observe("guard-3", "watchman-known", metres: 2.0f, at: 21.0);
        TakenAs knownRecorded = uniforms.TakenFor("guard-3", "watchman-known", 21.0);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.KnownFace), (knownRecorded.Kind, knownRecorded.Side, knownRecorded.Reason));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-3"], ids["watchman-known"]));

        // 4. A raider puts on the Watch coat before guard-3's eyes -> stays a raider (Hostile), as before.
        wardrobe.Dress("raider-1", Larder.Cloak, Larder.Lantern);
        uniforms.Observe("guard-3", "raider-1", metres: 5.0f, at: 25.0);
        wardrobe.Dress("raider-1", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-3", "raider-1", metres: 5.0f, at: 26.0);
        now = 26.0;
        TakenAs raider = uniforms.TakenFor("guard-3", "raider-1", now);
        Assert.Equal((TakenKind.Side, "raider", TakenReason.SawChange), (raider.Kind, raider.Side, raider.Reason));
        Assert.Equal(Attitude.Hostile, sides.Of(ids["guard-3"], ids["raider-1"]));

        // 2. After ChangeLasts (120 s) fades, guard-1's wondering expires and clothes count again!
        now = 150.0;
        wardrobe.Dress("player", Larder.Coat, Larder.Sword, Larder.Ring);
        uniforms.Observe("guard-1", "player", metres: 5.0f, at: now);
        TakenAs faded = uniforms.TakenFor("guard-1", "player", now);
        Assert.Equal((TakenKind.Side, "watch", TakenReason.Clothes, Sure.Certain), (faded.Kind, faded.Side, faded.Reason, faded.Sure));
        Assert.Equal(Attitude.Friendly, sides.Of(ids["guard-1"], ids["player"]));
    }
}
