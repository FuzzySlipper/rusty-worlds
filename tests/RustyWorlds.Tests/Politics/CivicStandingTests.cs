using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Politics;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Tests.Saving;
using TestMemory = RustyWorlds.Tests.Memory;

namespace RustyWorlds.Tests.Politics;

public sealed class CivicStandingTests
{
    private static readonly Dictionary<ItemDefinitionId, UniformPiece> Pieces = new()
    {
        [Larder.Coat.Id] = new("north", 0.6f, "north coat"),
        [Larder.Ring.Id] = new("north", 0.5f, "north badge"),
        [Larder.Cloak.Id] = new("south", 0.6f, "south cloak"),
        [Larder.Lantern.Id] = new("south", 0.5f, "south crest"),
        [Larder.Sword.Id] = new("merchants", 1.0f, "merchant sash"),
    };

    private sealed class TestKnowing : IKnowingRules
    {
        public double NotorietyLasts { get; set; } = 3600;
        public double UniformLasts { get; set; } = 300;
        public double DeedLasts { get; set; } = 600;

        public double Lasts(string holder, Learned learned)
        {
            if (CivicStanding.IsNotorietyMatter(learned.Account)) return NotorietyLasts;
            if (Uniforms.IsDeed(learned.Account)) return DeedLasts;
            return UniformLasts;
        }

        public string Name(string id) => id switch
        {
            "player" => "the stranger",
            "north" => "North Crown",
            "south" => "South Crown",
            _ => id,
        };

        public string Say(Account account) => CivicStanding.Say(account, this) ?? $"{account.Matter}: {account.What}";
    }

    private sealed class TestWardrobe
    {
        private readonly Cottage cottage = new();
        private readonly WearingTests.Body wearRules = new();
        private readonly Dictionary<string, Larder.Pack> packs = new(StringComparer.Ordinal);
        public Wearing Wearing { get; }

        public TestWardrobe()
        {
            wearRules.Larder = cottage.Larder;
            Wearing = new Wearing(cottage.Contents, wearRules) { Wear = cottage.Larder.Wear, Lights = cottage.Larder.Lights };
            packs["player"] = cottage.Larder.PackFor(cottage.Player, carries: 80, places: 8, new PackLayout(8), apart: true);
        }

        public IReadOnlyList<Worn> WornBy(string who) =>
            packs.TryGetValue(who, out Larder.Pack? pack) ? Wearing.Of(pack.Its!) : [];

        public void Dress(string who, params ItemDefinition[] items)
        {
            if (!packs.TryGetValue(who, out Larder.Pack? pack))
            {
                ActorId actor = cottage.Put("keeper", new Vector3(packs.Count * 2f, 0, 0), who);
                pack = cottage.Larder.PackFor(actor, carries: 80, places: 8, new PackLayout(8), apart: true);
                packs[who] = pack;
            }
            foreach (Worn worn in Wearing.Of(pack.Its!).ToArray())
                if (Wearing.IsWorn(worn.Lot)) Assert.Null(Wearing.TakeOff(worn.Lot));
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

    private sealed class TestUniformRules(TestWardrobe wardrobe) : IUniformRules
    {
        public Dictionary<string, string?> TrueSides { get; } = new(StringComparer.Ordinal);
        public HashSet<(string Watcher, string Subject)> KnownFaces { get; } = [];
        public Func<string, string, Attitude>? BetweenSides { get; set; }

        public UniformPiece? PieceOf(in Lot lot) => Pieces.TryGetValue(lot.Item, out UniformPiece piece) ? piece : null;
        public IReadOnlyList<Worn> WornBy(string subject) => wardrobe.WornBy(subject);
        public string? TrueSideOf(string subject) => TrueSides.TryGetValue(subject, out string? side) ? side : null;
        public bool KnowsFace(string watcher, string subject) => KnownFaces.Contains((watcher, subject));
        public Attitude Between(string side, string other) =>
            BetweenSides is not null ? BetweenSides(side, other)
            : string.Equals(side, other, StringComparison.Ordinal) ? Attitude.Friendly : Attitude.Neutral;
    }

    private sealed class TestStandingRules : IStandingRules
    {
        public HashSet<string> ProMagicSeats { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string?> TrueSides { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> AcceptedPatron { get; } = new(StringComparer.Ordinal);
        public AccessLevel? CustomBrokenOath { get; set; } = AccessLevel.Barred;
        public Func<string, string, int, AccessLevel>? CustomRelationAccess { get; set; }

        public AccessLevel OnNotoriety(string seat, string subject, string mark, string? againstSeat, double? severity, Sure sure)
        {
            if (mark == "high-magic") return ProMagicSeats.Contains(seat) ? AccessLevel.Tolerated : AccessLevel.LoyaltyRequired;
            if (mark == "arson") return AccessLevel.Barred;
            if (mark == "bounty" && string.Equals(againstSeat, seat, StringComparison.Ordinal)) return AccessLevel.Barred;
            return AccessLevel.Tolerated;
        }

        public string NotorietyReason(string seat, string mark, AccessLevel level) => (mark, level) switch
        {
            ("high-magic", AccessLevel.LoyaltyRequired) => "known high-tier caster: sworn loyalty required",
            ("arson", AccessLevel.Barred) => "persona non grata: arson",
            ("bounty", AccessLevel.Barred) => "persona non grata: regional bounty",
            _ => "tolerated",
        };

        public string? TrueSideOf(string subject) => TrueSides.TryGetValue(subject, out string? side) ? side : null;

        public bool AcceptsOathTo(string seat, string swornSeat) =>
            string.Equals(seat, swornSeat, StringComparison.Ordinal)
            || (AcceptedPatron.TryGetValue(seat, out string? patron) && string.Equals(patron, swornSeat, StringComparison.Ordinal));

        public AccessLevel? BrokenOathLevel(string seat, string subject, LoyaltyOath oath) => CustomBrokenOath;

        public AccessLevel RelationAccess(string seat, string otherSide, int relation) =>
            CustomRelationAccess is not null ? CustomRelationAccess(seat, otherSide, relation)
            : relation <= Supply.Hostile ? AccessLevel.Barred : AccessLevel.Tolerated;
    }

    private sealed class Harness
    {
        public TestKnowing Knowing { get; } = new();
        public Knowledge Knowledge { get; }
        public TestWardrobe Wardrobe { get; } = new();
        public TestUniformRules UniformRules { get; }
        public Uniforms Uniforms { get; }
        public TestStandingRules StandingRules { get; } = new();
        public Board Board { get; }
        public CivicStanding Standing { get; }

        public Harness(Board? board = null)
        {
            Knowledge = new Knowledge(Knowing);
            UniformRules = new TestUniformRules(Wardrobe);
            Uniforms = new Uniforms(Knowledge, UniformRules);
            Board = board ?? Board.Create(TestBoards.ValleyTable(), TestBoards.ValleyCards());
            Standing = new CivicStanding(Knowledge, StandingRules, Uniforms, Board);
            UniformRules.TrueSides["guard-north"] = "north";
            UniformRules.TrueSides["guard-south"] = "south";
            UniformRules.TrueSides["player"] = null;
            StandingRules.ProMagicSeats.Add("coven");
        }
    }

    [Fact]
    public void Notoriety_propagates_through_Knowledge_and_gates_non_permissive_seats_while_pro_magic_seats_tolerate_it()
    {
        Harness h = new();

        // Unknown stranger is tolerated everywhere.
        AccessVerdict before = h.Standing.Evaluate("north", "player", at: 10, watcher: "guard-north");
        Assert.True(before.Allowed);
        Assert.Equal(AccessBasis.Default, before.Basis);

        // Firsthand witness sees high-tier magic; only that witness knows until reported.
        Learned witnessed = h.Standing.RecordNotoriety("witness-1", "player", "high-magic", at: 20, severity: 3);
        Assert.True(CivicStanding.IsNotorietyMatter(witnessed.Account));
        Assert.Contains("known for high-magic", CivicStanding.Say(witnessed.Account, h.Knowing));
        Assert.True(h.Standing.Evaluate("north", "player", at: 25, watcher: "guard-north").Allowed);

        // Spread to North's institutional memory (Certain -> Fairly via IKnowingRules.Trusts).
        Learned? spread = h.Standing.SpreadNotoriety("north", "witness-1", witnessed.Account, at: 30);
        Assert.NotNull(spread);
        Assert.Equal(Sure.Fairly, spread!.Account.Sure);

        // North refuses neutrality (LoyaltyRequired) with explicit reason, while pro-magic Coven still tolerates.
        AccessVerdict north = h.Standing.Evaluate("north", "player", at: 35, watcher: "guard-north");
        Assert.False(north.Allowed);
        Assert.Equal(AccessLevel.LoyaltyRequired, north.Level);
        Assert.Equal(AccessBasis.Notoriety, north.Basis);
        Assert.Equal("high-magic", north.Mark);
        Assert.Equal("known high-tier caster: sworn loyalty required", north.Reason);
        Assert.Equal(Sure.Fairly, north.Sure);

        // Spreading the same report to Coven still tolerates high-magic.
        h.Standing.SpreadNotoriety("coven", "witness-1", witnessed.Account, at: 32);
        Assert.True(h.Standing.Evaluate("coven", "player", at: 35).Allowed);

        // Second-hop hearsay degrades to Sure.Hardly, below MinimumNotorietySure (Fairly), so South does not gate on rumor alone.
        Learned? hearsay = h.Standing.SpreadNotoriety("south", "north", spread.Account, at: 40);
        Assert.NotNull(hearsay);
        Assert.Equal(Sure.Hardly, hearsay!.Account.Sure);
        Assert.True(h.Standing.Evaluate("south", "player", at: 45).Allowed);

        // Once North's memory fades near expiry (90%+ of Lasts -> Sure.Hardly), the gate lifts automatically.
        Assert.True(h.Standing.Evaluate("north", "player", at: 30 + h.Knowing.NotorietyLasts * 0.92, watcher: "guard-north").Allowed);
    }

    [Fact]
    public void Sworn_and_maintained_loyalty_restores_access_where_required_and_stops_on_expiry_renunciation_or_breach()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "high-magic", at: 10);

        Assert.Equal(AccessLevel.LoyaltyRequired, h.Standing.Evaluate("north", "player", at: 15).Level);

        // Swear time-bounded loyalty: restores access while maintained.
        h.Standing.SwearLoyalty("player", "north", at: 20, expiresAt: 200, terms: "service");
        AccessVerdict sworn = h.Standing.Evaluate("north", "player", at: 50);
        Assert.True(sworn.Allowed);
        Assert.Equal(AccessBasis.LoyaltyOath, sworn.Basis);
        Assert.True(sworn.OathHeld);
        Assert.Equal("high-magic", sworn.Mark);

        // Renewing extends the maintained window.
        Assert.True(h.Standing.RenewLoyalty("player", "north", at: 150, expiresAt: 350));
        Assert.True(h.Standing.Evaluate("north", "player", at: 250).Allowed);

        // Past expiry, oath lapses and LoyaltyRequired applies again; RenewLoyalty at or after expiry fails and leaves access restricted until SwearLoyalty.
        AccessVerdict expired = h.Standing.Evaluate("north", "player", at: 350);
        Assert.Equal(AccessLevel.LoyaltyRequired, expired.Level);
        Assert.False(expired.OathHeld);
        Assert.False(h.Standing.RenewLoyalty("player", "north", at: 350, expiresAt: 500));
        Assert.False(h.Standing.RenewLoyalty("player", "north", at: 351, expiresAt: 500));
        AccessVerdict stillRestricted = h.Standing.Evaluate("north", "player", at: 351);
        Assert.Equal(AccessLevel.LoyaltyRequired, stillRestricted.Level);
        Assert.False(stillRestricted.OathHeld);

        // Re-swear, then renounce: lapses cleanly back to LoyaltyRequired (not Barred).
        h.Standing.SwearLoyalty("player", "north", at: 360);
        Assert.True(h.Standing.Evaluate("north", "player", at: 370).Allowed);
        Assert.True(h.Standing.RenounceLoyalty("player", "north", at: 380, reason: "released"));
        AccessVerdict renounced = h.Standing.Evaluate("north", "player", at: 390);
        Assert.Equal(AccessLevel.LoyaltyRequired, renounced.Level);
        Assert.Equal(AccessBasis.Notoriety, renounced.Basis);

        // Re-swear, then break oath: escalates to Barred (OathBroken) by default.
        h.Standing.SwearLoyalty("player", "north", at: 400);
        Assert.True(h.Standing.BreakLoyalty("player", "north", at: 410, reason: "defied edict"));
        AccessVerdict broken = h.Standing.Evaluate("north", "player", at: 420);
        Assert.Equal(AccessLevel.Barred, broken.Level);
        Assert.Equal(AccessBasis.OathBroken, broken.Basis);

        // A game can opt out of the oathbreaker bar via BrokenOathLevel returning null.
        h.StandingRules.CustomBrokenOath = null;
        AccessVerdict softened = h.Standing.Evaluate("north", "player", at: 420);
        Assert.Equal(AccessLevel.LoyaltyRequired, softened.Level);
        Assert.Equal(AccessBasis.Notoriety, softened.Basis);
    }

    [Fact]
    public void Loyalty_oath_never_overrides_persona_non_grata_and_supports_patron_oath_acceptance()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "high-magic", at: 10);
        h.Standing.RecordNotoriety("north", "player", "arson", at: 12);
        h.Standing.SwearLoyalty("player", "north", at: 15);

        // Barred beats LoyaltyRequired and cannot be overridden by an oath.
        AccessVerdict barred = h.Standing.Evaluate("north", "player", at: 20);
        Assert.Equal(AccessLevel.Barred, barred.Level);
        Assert.Equal(AccessBasis.Notoriety, barred.Basis);
        Assert.Equal("arson", barred.Mark);
        Assert.Equal("persona non grata: arson", barred.Reason);
        Assert.True(barred.OathHeld);

        // Patron oath acceptance: West accepts oaths sworn to Warden.
        h.StandingRules.AcceptedPatron["west"] = "warden";
        h.Standing.RecordNotoriety("west", "player", "high-magic", at: 25);
        Assert.Equal(AccessLevel.LoyaltyRequired, h.Standing.Evaluate("west", "player", at: 30).Level);
        h.Standing.SwearLoyalty("player", "warden", at: 35);
        AccessVerdict viaPatron = h.Standing.Evaluate("west", "player", at: 40);
        Assert.True(viaPatron.Allowed);
        Assert.Equal(AccessBasis.LoyaltyOath, viaPatron.Basis);
    }

    [Fact]
    public void Unrecognized_disguise_bypasses_notoriety_and_follows_perceived_coat_until_face_or_change_pierces_it()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "high-magic", at: 10);
        h.Standing.RecordNotoriety("north", "player", "arson", at: 10);

        // Undisguised in plain clothes: Barred immediately.
        h.Uniforms.Observe("guard-north", "player", metres: 10, at: 20);
        AccessVerdict plain = h.Standing.Evaluate("north", "player", at: 20, watcher: "guard-north");
        Assert.Equal(AccessLevel.Barred, plain.Level);
        Assert.False(plain.Disguised);

        // Partial uniform (only 0.6 of 1.0): unsure clothes do NOT bypass notoriety.
        h.Wardrobe.Dress("player", Larder.Coat);
        h.Uniforms.Observe("guard-north", "player", metres: 10, at: 30);
        AccessVerdict partial = h.Standing.Evaluate("north", "player", at: 30, watcher: "guard-north");
        Assert.Equal(AccessLevel.Barred, partial.Level);
        Assert.False(partial.Disguised);

        // Full North uniform worn before a fresh guard who does not know their face: tolerated in disguise!
        h.Wardrobe.Dress("player", Larder.Coat, Larder.Ring);
        h.Uniforms.Observe("guard-fresh", "player", metres: 10, at: 40);
        AccessVerdict disguised = h.Standing.Evaluate("north", "player", at: 40, watcher: "guard-fresh");
        Assert.True(disguised.Allowed);
        Assert.True(disguised.Disguised);
        Assert.False(disguised.IdentityExposed);
        Assert.Equal(AccessBasis.Disguise, disguised.Basis);
        Assert.Equal("north", disguised.PerceivedSide);

        // Full hostile South uniform before a fresh guard: judged by perceived South coat (hostile -2 on ValleyTable), NOT hidden arson!
        h.Wardrobe.Dress("player", Larder.Cloak, Larder.Lantern);
        h.Uniforms.Observe("guard-southcoat", "player", metres: 10, at: 50);
        AccessVerdict enemyCoat = h.Standing.Evaluate("north", "player", at: 50, watcher: "guard-southcoat");
        Assert.Equal(AccessLevel.Barred, enemyCoat.Level);
        Assert.True(enemyCoat.Disguised);
        Assert.Equal(AccessBasis.Disguise, enemyCoat.Basis);
        Assert.Equal("south", enemyCoat.PerceivedSide);
        Assert.Null(enemyCoat.Mark);

        // Once guard-fresh recognizes the player's face, disguise is pierced and hidden notoriety applies immediately!
        h.Wardrobe.Dress("player", Larder.Coat, Larder.Ring);
        h.Uniforms.RecognizeFace("guard-fresh", "player", at: 60);
        AccessVerdict pierced = h.Standing.Evaluate("north", "player", at: 60, watcher: "guard-fresh");
        Assert.Equal(AccessLevel.Barred, pierced.Level);
        Assert.False(pierced.Disguised);
        Assert.True(pierced.IdentityExposed);
        Assert.Equal(AccessBasis.Notoriety, pierced.Basis);
        Assert.Equal("arson", pierced.Mark);

        // Guard catching the player changing clothes in plain sight also pierces disguise immediately.
        h.Wardrobe.Dress("player");
        h.Uniforms.Observe("guard-watcher", "player", metres: 8, at: 100);
        h.Wardrobe.Dress("player", Larder.Coat, Larder.Ring);
        h.Uniforms.Observe("guard-watcher", "player", metres: 8, at: 101);
        AccessVerdict sawChange = h.Standing.Evaluate("north", "player", at: 101, watcher: "guard-watcher");
        Assert.Equal(AccessLevel.Barred, sawChange.Level);
        Assert.False(sawChange.Disguised);
        Assert.True(sawChange.IdentityExposed);
        Assert.Equal(AccessBasis.Notoriety, sawChange.Basis);

        // Guard who saw the player clearly up close earlier remembers them in a new coat (SeenCloseBefore).
        h.Wardrobe.Dress("player");
        h.Uniforms.Observe("guard-close", "player", metres: 2, at: 200);
        h.Wardrobe.Dress("player", Larder.Coat, Larder.Ring);
        h.Uniforms.Observe("guard-close", "player", metres: 2, at: 220);
        AccessVerdict seenClose = h.Standing.Evaluate("north", "player", at: 220, watcher: "guard-close");
        Assert.Equal(AccessLevel.Barred, seenClose.Level);
        Assert.False(seenClose.Disguised);
        Assert.True(seenClose.IdentityExposed);
        Assert.Equal(AccessBasis.Notoriety, seenClose.Basis);

        // Static KnowsFace rule pierces disguise without needing an explicit Knowledge entry.
        h.UniformRules.KnownFaces.Add(("guard-static", "player"));
        h.Uniforms.Observe("guard-static", "player", metres: 10, at: 230);
        AccessVerdict staticFace = h.Standing.Evaluate("north", "player", at: 230, watcher: "guard-static");
        Assert.Equal(AccessLevel.Barred, staticFace.Level);
        Assert.False(staticFace.Disguised);
        Assert.True(staticFace.IdentityExposed);
    }

    [Fact]
    public void Sworn_actor_in_enemy_coat_is_barred_while_unrecognized_and_admitted_once_face_is_recognized()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "high-magic", at: 10);
        h.Standing.SwearLoyalty("player", "north", at: 15);
        h.Wardrobe.Dress("player", Larder.Cloak, Larder.Lantern); // South (hostile) coat

        h.Uniforms.Observe("guard-north", "player", metres: 10, at: 20);
        AccessVerdict unrecognized = h.Standing.Evaluate("north", "player", at: 20, watcher: "guard-north");
        Assert.Equal(AccessLevel.Barred, unrecognized.Level);
        Assert.True(unrecognized.Disguised);
        Assert.Equal("south", unrecognized.PerceivedSide);

        h.Uniforms.RecognizeFace("guard-north", "player", at: 25);
        AccessVerdict recognized = h.Standing.Evaluate("north", "player", at: 25, watcher: "guard-north");
        Assert.True(recognized.Allowed);
        Assert.False(recognized.Disguised);
        Assert.True(recognized.IdentityExposed);
        Assert.True(recognized.OathHeld);
        Assert.Equal(AccessBasis.LoyaltyOath, recognized.Basis);
    }

    [Fact]
    public void Witnessed_hostile_deed_bars_immediately_even_in_disguise_or_with_a_loyalty_oath()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "high-magic", at: 10);
        h.Standing.SwearLoyalty("player", "north", at: 12);
        h.Wardrobe.Dress("player", Larder.Coat, Larder.Ring);
        h.Uniforms.Observe("guard-north", "player", metres: 10, at: 20);
        Assert.True(h.Standing.Evaluate("north", "player", at: 20, watcher: "guard-north").Allowed);

        // Attacking a North member in front of guard-north bars immediately.
        h.Uniforms.WitnessedDeed("guard-north", "player", "north", at: 25, intended: true, deed: "struck");
        AccessVerdict afterDeed = h.Standing.Evaluate("north", "player", at: 26, watcher: "guard-north");
        Assert.Equal(AccessLevel.Barred, afterDeed.Level);
        Assert.Equal(AccessBasis.WitnessedDeed, afterDeed.Basis);
        Assert.True(afterDeed.IdentityExposed);
        Assert.False(afterDeed.Disguised);
    }

    [Fact]
    public void Two_guard_witness_and_delayed_news_disguise_scenario()
    {
        Harness h = new();
        h.UniformRules.TrueSides["guard-a"] = "north";
        h.UniformRules.TrueSides["guard-b"] = "north";

        // 1. Guard A witnesses the caster blast a North member (hostile deed + high-magic notoriety).
        Learned? deed = h.Uniforms.WitnessedDeed("guard-a", "player", "north", at: 10, intended: true, deed: "blasted");
        Assert.NotNull(deed);
        Learned notoriety = h.Standing.RecordNotoriety("guard-a", "player", "high-magic", at: 10, severity: 3);

        // Guard A bars the caster immediately, even after the caster puts on a full North uniform disguise.
        h.Wardrobe.Dress("player", Larder.Coat, Larder.Ring);
        h.Uniforms.Observe("guard-a", "player", metres: 10, at: 12);
        AccessVerdict guardAVerdict = h.Standing.Evaluate("north", "player", at: 12, watcher: "guard-a");
        Assert.Equal(AccessLevel.Barred, guardAVerdict.Level);
        Assert.Equal(AccessBasis.WitnessedDeed, guardAVerdict.Basis);
        Assert.True(guardAVerdict.IdentityExposed);
        Assert.False(guardAVerdict.Disguised);
        Assert.Equal(Sure.Certain, guardAVerdict.Sure);

        // 2. Guard B, posted elsewhere and ignorant of the news, meets the disguised caster cleanly.
        h.Uniforms.Observe("guard-b", "player", metres: 10, at: 20);
        AccessVerdict guardBIgnorant = h.Standing.Evaluate("north", "player", at: 20, watcher: "guard-b");
        Assert.True(guardBIgnorant.Allowed);
        Assert.Equal(AccessLevel.Tolerated, guardBIgnorant.Level);
        Assert.Equal(AccessBasis.Disguise, guardBIgnorant.Basis);
        Assert.True(guardBIgnorant.Disguised);
        Assert.False(guardBIgnorant.IdentityExposed);
        Assert.Equal("north", guardBIgnorant.PerceivedSide);

        // 3. Delayed notoriety news reaches North's institutional memory from Guard A:
        //    unmasked civic checks now require sworn loyalty, while Guard B still passes the unrecognized disguise.
        Learned? spreadNotoriety = h.Standing.SpreadNotoriety("north", "guard-a", notoriety.Account, at: 35);
        Assert.NotNull(spreadNotoriety);
        Assert.Equal(Sure.Fairly, spreadNotoriety!.Account.Sure);

        AccessVerdict unmaskedAfterNews = h.Standing.Evaluate("north", "player", at: 36);
        Assert.Equal(AccessLevel.LoyaltyRequired, unmaskedAfterNews.Level);
        Assert.Equal(AccessBasis.Notoriety, unmaskedAfterNews.Basis);
        Assert.Equal("high-magic", unmaskedAfterNews.Mark);
        Assert.Equal(Sure.Fairly, unmaskedAfterNews.Sure);

        AccessVerdict guardBStillDisguised = h.Standing.Evaluate("north", "player", at: 36, watcher: "guard-b");
        Assert.True(guardBStillDisguised.Allowed);
        Assert.True(guardBStillDisguised.Disguised);

        // 4. Delayed deed news finally reaches Guard B from Guard A: Guard B's standing verdict flips to Barred.
        Learned? heardDeed = h.Knowledge.Hears("guard-b", "guard-a", deed!.Account, How.Told, at: 50);
        Assert.NotNull(heardDeed);
        Assert.Equal(Sure.Fairly, heardDeed!.Account.Sure);

        AccessVerdict guardBAfterNews = h.Standing.Evaluate("north", "player", at: 51, watcher: "guard-b");
        Assert.Equal(AccessLevel.Barred, guardBAfterNews.Level);
        Assert.Equal(AccessBasis.WitnessedDeed, guardBAfterNews.Basis);
        Assert.True(guardBAfterNews.IdentityExposed);
        Assert.False(guardBAfterNews.Disguised);
        Assert.Equal(Sure.Fairly, guardBAfterNews.Sure);
    }

    [Fact]
    public void PerceivedSide_overload_integrates_directly_with_Sides_TakenFor_disguises_and_deeds()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "high-magic", at: 10);

        // Unidentified -> undisguised -> notoriety applies.
        Assert.Equal(AccessLevel.LoyaltyRequired, h.Standing.Evaluate("north", "player", at: 20, PerceivedSide.Unidentified).Level);

        // Taken for a neutral merchant coat -> tolerated in disguise.
        AccessVerdict merchant = h.Standing.Evaluate("north", "player", at: 20, PerceivedSide.OfSide("merchants"));
        Assert.True(merchant.Allowed);
        Assert.True(merchant.Disguised);
        Assert.Equal("merchants", merchant.PerceivedSide);

        // Taken for a hostile South coat -> barred by perceived coat.
        AccessVerdict south = h.Standing.Evaluate("north", "player", at: 20, PerceivedSide.OfSide("south"));
        Assert.Equal(AccessLevel.Barred, south.Level);
        Assert.True(south.Disguised);

        // Witnessed hostile deed via PerceivedSide -> barred by deed.
        AccessVerdict deed = h.Standing.Evaluate("north", "player", at: 20, PerceivedSide.ByDeed(Attitude.Hostile));
        Assert.Equal(AccessLevel.Barred, deed.Level);
        Assert.Equal(AccessBasis.WitnessedDeed, deed.Basis);
    }

    [Fact]
    public void Uniforms_SideFor_preserves_exposure_so_Sides_TakenFor_and_watcher_paths_agree_after_saw_change_close_look_and_known_face()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "arson", at: 10);

        // 1. Clean disguise in merchant uniform: both watcher and SideFor/ForSides paths grant disguise bypass.
        h.Wardrobe.Dress("player", Larder.Sword); // merchants sash (weight 1.0)
        h.Uniforms.Observe("guard-clean", "player", metres: 10, at: 15);
        PerceivedSide? cleanPerceived = h.Uniforms.SideFor("guard-clean", "player", at: 15);
        Assert.Equal(PerceivedSide.OfSide("merchants", identityExposed: false), cleanPerceived);
        AccessVerdict cleanByWatcher = h.Standing.Evaluate("north", "player", at: 15, watcher: "guard-clean");
        AccessVerdict cleanByPerceived = h.Standing.Evaluate("north", "player", at: 15, cleanPerceived);
        Assert.True(cleanByWatcher.Allowed);
        Assert.True(cleanByWatcher.Disguised);
        Assert.Equal((cleanByWatcher.Level, cleanByWatcher.Basis, cleanByWatcher.Disguised, cleanByWatcher.IdentityExposed),
            (cleanByPerceived.Level, cleanByPerceived.Basis, cleanByPerceived.Disguised, cleanByPerceived.IdentityExposed));

        // 2. Spotted clothes change (SawChange retaining previous neutral side "merchants"): both paths expose identity and apply arson bar!
        h.Uniforms.SawChange("guard-north", "player", at: 20, wasSide: "merchants");
        PerceivedSide? changedPerceived = h.Uniforms.SideFor("guard-north", "player", at: 20);
        Assert.Equal(PerceivedSide.OfSide("merchants", identityExposed: true), changedPerceived);
        AccessVerdict changedByWatcher = h.Standing.Evaluate("north", "player", at: 20, watcher: "guard-north");
        AccessVerdict changedByPerceived = h.Standing.Evaluate("north", "player", at: 20, changedPerceived);
        Assert.Equal(AccessLevel.Barred, changedByWatcher.Level);
        Assert.Equal(AccessBasis.Notoriety, changedByWatcher.Basis);
        Assert.True(changedByWatcher.IdentityExposed);
        Assert.False(changedByWatcher.Disguised);
        Assert.Equal((changedByWatcher.Level, changedByWatcher.Basis, changedByWatcher.Mark, changedByWatcher.Disguised, changedByWatcher.IdentityExposed),
            (changedByPerceived.Level, changedByPerceived.Basis, changedByPerceived.Mark, changedByPerceived.Disguised, changedByPerceived.IdentityExposed));

        // 3. Close-up unmasked memory (SeenCloseBefore retaining previous "merchants" coat after switching to North coat): both paths bar!
        h.Wardrobe.Dress("player", Larder.Sword);
        h.Uniforms.Observe("guard-close", "player", metres: 2, at: 30);
        h.Wardrobe.Dress("player", Larder.Coat, Larder.Ring);
        h.Uniforms.Observe("guard-close", "player", metres: 2, at: 40);
        PerceivedSide? closePerceived = h.Uniforms.SideFor("guard-close", "player", at: 40);
        Assert.Equal(PerceivedSide.OfSide("merchants", identityExposed: true), closePerceived);
        AccessVerdict closeByWatcher = h.Standing.Evaluate("north", "player", at: 40, watcher: "guard-close");
        AccessVerdict closeByPerceived = h.Standing.Evaluate("north", "player", at: 40, closePerceived);
        Assert.Equal(AccessLevel.Barred, closeByWatcher.Level);
        Assert.Equal((closeByWatcher.Level, closeByWatcher.Basis, closeByWatcher.Mark, closeByWatcher.Disguised, closeByWatcher.IdentityExposed),
            (closeByPerceived.Level, closeByPerceived.Basis, closeByPerceived.Mark, closeByPerceived.Disguised, closeByPerceived.IdentityExposed));

        // 4. Known face with true side ("merchants") wearing North disguise: both paths expose identity and bar!
        h.UniformRules.TrueSides["agent"] = "merchants";
        h.Standing.RecordNotoriety("north", "agent", "arson", at: 50);
        h.Wardrobe.Dress("agent", Larder.Coat, Larder.Ring);
        h.Uniforms.Observe("guard-face", "agent", metres: 10, at: 55);
        h.Uniforms.RecognizeFace("guard-face", "agent", at: 56);
        PerceivedSide? facePerceived = h.Uniforms.SideFor("guard-face", "agent", at: 56);
        Assert.Equal(PerceivedSide.OfSide("merchants", identityExposed: true), facePerceived);
        AccessVerdict faceByWatcher = h.Standing.Evaluate("north", "agent", at: 56, watcher: "guard-face");
        AccessVerdict faceByPerceived = h.Standing.Evaluate("north", "agent", at: 56, facePerceived);
        Assert.Equal(AccessLevel.Barred, faceByWatcher.Level);
        Assert.Equal((faceByWatcher.Level, faceByWatcher.Basis, faceByWatcher.Mark, faceByWatcher.Disguised, faceByWatcher.IdentityExposed),
            (faceByPerceived.Level, faceByPerceived.Basis, faceByPerceived.Mark, faceByPerceived.Disguised, faceByPerceived.IdentityExposed));
    }

    [Fact]
    public void Political_board_wars_feuds_relations_and_regional_persecution_gate_access()
    {
        Board board = TestBoards.Create(TestBoards.Frontier(relation: 0));
        Harness h = new(board);
        h.StandingRules.TrueSides["envoy"] = "east";

        // Neutral relation -> tolerated.
        Assert.True(h.Standing.Evaluate("west", "envoy", at: 10, region: "west-march").Allowed);

        // Regional persecution against East in west-march bars East there, but not in west-capital.
        board.AddCondition(board.Region("west-march"), new RegionCondition(ConditionKind.Persecution, "east", 2, "west", 1, 10));
        AccessVerdict persecuted = h.Standing.Evaluate("west", "envoy", at: 10, region: "west-march");
        Assert.Equal(AccessLevel.Barred, persecuted.Level);
        Assert.Equal(AccessBasis.PoliticalStanding, persecuted.Basis);
        Assert.Equal("persecuted in region", persecuted.Reason);
        Assert.True(h.Standing.Evaluate("west", "envoy", at: 10, region: "west-capital").Allowed);

        // Active war between West and East bars East everywhere under West.
        board.OpenWar(board.Seat("west"), board.Seat("east"), WarAim.Conquest);
        AccessVerdict atWar = h.Standing.Evaluate("west", "envoy", at: 10, region: "west-capital");
        Assert.Equal(AccessLevel.Barred, atWar.Level);
        Assert.Equal(AccessBasis.PoliticalStanding, atWar.Basis);
        Assert.Equal("at war", atWar.Reason);

        // Active feud between two crowns bars feuding crown members even without war.
        Board feudBoard = TestBoards.Create(TestBoards.Frontier(relation: -1));
        feudBoard.OpenFeud(feudBoard.Seat("west"), feudBoard.Seat("east"));
        Harness fh = new(feudBoard);
        fh.StandingRules.TrueSides["envoy"] = "east";
        AccessVerdict inFeud = fh.Standing.Evaluate("west", "envoy", at: 10);
        Assert.Equal(AccessLevel.Barred, inFeud.Level);
        Assert.Equal("in feud", inFeud.Reason);
    }

    [Fact]
    public void CivicStandingState_round_trips_through_save_and_restore()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "high-magic", at: 10);
        h.Standing.SwearLoyalty("player", "north", at: 20, expiresAt: 500, terms: "no-siege-spells");
        h.Standing.SwearLoyalty("player", "west", at: 30);
        h.Standing.BreakLoyalty("player", "west", at: 40, reason: "betrayed");

        CivicStandingState saved = StateSnapshot.RoundTrip(h.Standing.Read(), SavedJson.Default.CivicStandingState);
        KnowledgeState savedKnowledge = StateSnapshot.RoundTrip(h.Knowledge.Read(50), SavedJson.Default.KnowledgeState);

        Harness restored = new();
        restored.Knowledge.Restore(savedKnowledge);
        restored.Standing.Restore(saved);

        Assert.True(restored.Standing.Evaluate("north", "player", at: 60).Allowed);
        Assert.Equal(AccessBasis.LoyaltyOath, restored.Standing.Evaluate("north", "player", at: 60).Basis);
        Assert.Equal(AccessLevel.Barred, restored.Standing.Evaluate("west", "player", at: 60).Level);
        Assert.Equal(AccessBasis.OathBroken, restored.Standing.Evaluate("west", "player", at: 60).Basis);
        Assert.Equal(
            StateSnapshot.Write(saved, SavedJson.Default.CivicStandingState),
            StateSnapshot.Write(restored.Standing.Read(), SavedJson.Default.CivicStandingState));
    }

    [Fact]
    public void Hot_standing_disguise_and_board_queries_allocate_zero_bytes_in_steady_state()
    {
        Harness h = new();
        h.Standing.RecordNotoriety("north", "player", "high-magic", at: 10);
        h.Standing.SwearLoyalty("player", "north", at: 15, expiresAt: 1000);
        h.Wardrobe.Dress("player", Larder.Coat, Larder.Ring);
        h.Uniforms.Observe("guard-disguise", "player", metres: 10, at: 20);
        h.Uniforms.Observe("guard-pierced", "player", metres: 10, at: 20);
        h.Uniforms.RecognizeFace("guard-pierced", "player", at: 21);
        h.Board.OpenWar(h.Board.Seat("north"), h.Board.Seat("south"), WarAim.Conquest);
        h.Board.JoinWar(h.Board.Wars[0], h.Board.Seat("west"), "north");
        h.Board.JoinWar(h.Board.Wars[0], h.Board.Seat("coven"), "south");
        h.Board.AddCondition(h.Board.Region("ford"), new RegionCondition(ConditionKind.Persecution, "coven", 2, "north", 1, 20));
        h.StandingRules.TrueSides["agent"] = "coven";

        // Warm caches once before measuring steady-state allocations.
        _ = h.Standing.Evaluate("north", "player", at: 25, watcher: "guard-disguise", region: "ford");
        _ = h.Standing.Evaluate("north", "player", at: 25, watcher: "guard-pierced", region: "ford");
        _ = h.Standing.Evaluate("north", "agent", at: 25, watcher: null, region: "ford");
        _ = h.Standing.Evaluate("north", "player", at: 25, PerceivedSide.OfSide("south"), region: "ford");
        _ = h.Uniforms.TakenSummary("guard-disguise", "player", at: 25);

        Assert.Equal(0, TestMemory.Least(20, () =>
        {
            _ = h.Standing.Evaluate("north", "player", at: 25, watcher: "guard-disguise", region: "ford");
            _ = h.Standing.Evaluate("north", "player", at: 25, watcher: "guard-pierced", region: "ford");
            _ = h.Standing.Evaluate("north", "agent", at: 25, watcher: null, region: "ford");
            _ = h.Standing.Evaluate("north", "player", at: 25, PerceivedSide.OfSide("south"), region: "ford");
            _ = h.Standing.HasMaintainedOath("player", "north", at: 25);
            _ = h.Uniforms.TakenSummary("guard-disguise", "player", at: 25);
            _ = h.Board.Relation("north", "south");
            _ = h.Board.Region("ford").InfluenceOf("north");
            _ = h.Board.Wars[0].Fights("coven");
        }));
    }
}
