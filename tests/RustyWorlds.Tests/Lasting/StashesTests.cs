using System.Text.Json;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Tests.Saving;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Lasting;

/// <summary>
/// Owned stashes bound to <see cref="Sites"/> parts: threats, selective destruction (metal survives in ashes while
/// burnables and followed letters burn), evacuation before collapse across leave/sleep/return, collapse cascades, and save/reload parity.
/// </summary>
public sealed class StashesTests
{
    private const string Letter = "the deed";
    private const string SafeCellar = "safe cellar";
    private const string ShopChest = "shop chest";
    private const string AtticTrunk = "attic trunk";

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Burning_site_threatens_then_burns_burnables_while_metal_survives_across_leave_sleep_and_save(bool leaveAndReturn, bool saveMidFire)
    {
        Harbour harbour = new();
        harbour.Light("shop", "ground", damagedAt: 20, goneAt: 50);

        // Fire begins: stash is threatened while goods stay intact.
        harbour.Sleep(25);
        Assert.True(harbour.Stashes.IsThreatened(ShopChest));
        Assert.Single(harbour.Stashes.Threatened());
        Assert.False(harbour.Game.Larder.Histories.Of(Letter)!.IsOver);

        if (leaveAndReturn) harbour.Leave("shop");
        if (saveMidFire) harbour = harbour.Reloaded(loadedHere: !leaveAndReturn);

        // Player sleeps across the collapse at t=50 while near or far.
        harbour.Sleep(40);

        if (leaveAndReturn) harbour.Return("shop");

        // Burnables (apple, book/letter) are gone; metal (coin, hammer) survived in the ashes!
        Assert.False(harbour.Stashes.IsThreatened(ShopChest));
        Assert.Equal("coin 12, hammer", harbour.ContentsOf(ShopChest));

        // Followed letter history ended cleanly as Burnt with exact moment and cause, zero warnings!
        History deed = harbour.Game.Larder.Histories.Of(Letter)!;
        Assert.Equal((Became.Burnt, true, ShopChest, 50d, "shop fire"), (deed.Last.What, deed.IsOver, deed.Last.InName, deed.Last.At, deed.Last.Because));
        Assert.Empty(harbour.Game.Warned);

        // Destroyed unique book entity was reported via IContentRules.Gone, and Tally balanced out.
        StashImpact burn = Assert.Single(harbour.Impacts, one => one.Stash.Thing == ShopChest && one.DestroyedCount > 0);
        Assert.Equal((4ul, 13ul, false), (burn.DestroyedCount, burn.SurvivingCount, burn.ContainerRemoved));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Evacuating_a_threatened_stash_spares_all_goods_and_followed_items_across_sleep_and_return(bool saveBeforeCollapse)
    {
        Harbour harbour = new();
        harbour.Light("shop", "ground", damagedAt: 20, goneAt: 50);

        harbour.Sleep(25);
        Assert.True(harbour.Stashes.IsThreatened(ShopChest));

        // Evacuate all goods to the safe cellar before the room collapses at t=50.
        Handover? moved = harbour.Stashes.Evacuate(ShopChest, SafeCellar, out Refused? why, new Cause("evacuated", harbour.Game.Player, "fire"));
        Assert.NotNull(moved);
        Assert.Null(why);
        Assert.Equal("", harbour.ContentsOf(ShopChest));

        harbour.Leave("shop");
        if (saveBeforeCollapse) harbour = harbour.Reloaded(loadedHere: false);

        // Shop burns down completely while player sleeps away.
        harbour.Sleep(50);
        harbour.Return("shop");

        // All evacuated goods (including burnable apples and the followed deed) are completely intact in the safe cellar!
        Assert.Equal("apple 3, coin 12, book, hammer", harbour.ContentsOf(SafeCellar));
        History deed = harbour.Game.Larder.Histories.Of(Letter)!;
        Assert.False(deed.IsOver);
        Assert.Equal(("evacuated", SafeCellar), (deed.Last.What, deed.Last.InName));
        Assert.Empty(harbour.Game.Warned);
    }

    [Fact]
    public void Collapse_cascades_via_RestsOn_to_upper_floor_stashes_and_obliteration_removes_empty_containers()
    {
        Harbour harbour = new(removeIfEmpty: true);
        // Attic rests on ground; destroying ground cascades to attic at the exact same moment.
        harbour.Light("shop", "ground", damagedAt: 10, goneAt: 30);

        harbour.Sleep(35);

        Assert.Equal(Left.Gone, harbour.Site("shop").Part("ground").Left);
        Assert.Equal(Left.Gone, harbour.Site("shop").Part("attic").Left);

        // Ground chest had surviving metal -> container stays in the ashes.
        Assert.True(harbour.Stashes.TryGet(ShopChest, out Stash? groundStash));
        Assert.False(groundStash.Destroyed);
        Assert.Equal("coin 12, hammer", harbour.ContentsOf(ShopChest));

        // Attic trunk only had burnable torches -> empty after fire -> container removed and marked destroyed!
        Assert.True(harbour.Stashes.TryGet(AtticTrunk, out Stash? atticStash));
        Assert.True(atticStash.Destroyed);
        Assert.Equal(30d, atticStash.DestroyedAt);
        Assert.True(harbour.IsGone(AtticTrunk));
    }

    [Fact]
    public void Obliterate_exposure_destroys_everything_including_metal_and_removes_container()
    {
        Harbour harbour = new();
        harbour.Clock.Step(10);
        harbour.Game.Village.Roster.Step(10);
        IReadOnlyList<StashImpact> impacts = harbour.Stashes.Strike(
            harbour.Site("shop").Part("ground"),
            StashExposure.Obliterate(new Cause(Became.BrokenToPieces, Because: "cannon blast"), "collapse"),
            10);

        StashImpact impact = Assert.Single(impacts);
        Assert.Equal((17ul, 0ul, true), (impact.DestroyedCount, impact.SurvivingCount, impact.ContainerRemoved));
        Assert.True(impact.Stash.Destroyed);
        Assert.True(harbour.IsGone(ShopChest));

        History deed = harbour.Game.Larder.Histories.Of(Letter)!;
        Assert.Equal((Became.BrokenToPieces, true, "cannon blast"), (deed.Last.What, deed.IsOver, deed.Last.Because));
        Assert.Empty(harbour.Game.Warned);
    }

    [Fact]
    public void Rebinding_transferring_and_calming_keep_indexes_consistent_and_idle_checks_allocate_nothing()
    {
        Harbour harbour = new();
        SitePart ground = harbour.Site("shop").Part("ground");
        SitePart attic = harbour.Site("shop").Part("attic");
        SitePart vault = harbour.Site("cellar").Part("vault");

        harbour.Stashes.Threaten(ground, "fire", 5);
        Assert.True(harbour.Stashes.HasThreatened(ground));
        Assert.True(harbour.Stashes.Calm(ShopChest, 8));
        Assert.False(harbour.Stashes.HasThreatened(ground));

        Stash moved = harbour.Stashes.Rebind(ShopChest, vault);
        Assert.Equal(("cellar", "vault"), (moved.Site, moved.Part));
        Assert.Empty(harbour.Stashes.At(ground));
        Assert.Equal(2, harbour.Stashes.At(vault).Count);

        Stash sold = harbour.Stashes.TransferOwner(ShopChest, Owner.Of("guild"));
        Assert.Equal(Owner.Of("guild"), sold.Owner);
        Assert.Single(harbour.Stashes.OfOwner(Owner.Of("guild")));

        // Zero allocations for idle checks and unbound parts.
        SitePart unbound = harbour.Site("cellar").Part("roof");
        bool threatened = false;
        IReadOnlyList<StashImpact> none = [];
        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int i = 0; i < 500; i++)
            {
                threatened = harbour.Stashes.IsThreatened(ShopChest);
                threatened |= harbour.Stashes.HasThreatened(attic);
                none = harbour.Stashes.PartChanged(unbound, Left.Whole, 10, "rain");
            }
        }));
        Assert.False(threatened);
        Assert.Empty(none);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unopened_fills_stash_burns_identically_when_loaded_or_left_away_before_first_open(bool leaveBeforeFire)
    {
        Cottage game = new(counts: true);
        game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));
        Sites sites = new(new SimpleSiteRules(), []);
        Site barn = sites.Add(new SitePlan("barn", new PartPlan("loft")));
        List<StashImpact> impacts = [];
        Stashes stashes = new(sites, game.Contents, new SelectiveFireRules(impacts));

        // Add chest with lazy Fills (burnable apples + metal coins) and NEVER open it before leaving.
        AddLoftChest();
        stashes.Bind("loft chest", barn.Part("loft"), Owner.Of(game.Player), "chest");

        if (leaveBeforeFire) game.Things.Leave("loft chest");

        // Fire destroys loft while player is near or away.
        sites.Set(barn.Part("loft"), Left.Gone, 40);
        stashes.PartChanged(barn.Part("loft"), Left.Whole, 40, "fire");

        if (leaveBeforeFire) AddLoftChest();

        // Opening for the first time shows ONLY surviving metal coins (never freshly spawned unburnt apples!).
        Assert.True(game.Contents.TryGet("loft chest", out HoldsThings? chest));
        Assert.Equal("coin 8", game.Larder.In(chest.Container));
        StashImpact burn = Assert.Single(impacts);
        Assert.Equal((3ul, 8ul), (burn.DestroyedCount, burn.SurvivingCount));

        void AddLoftChest() => game.Add("loft chest", new(-1, 0, -1), game.Larder.Chest((Larder.Apple, 3), (Larder.Coin, 8)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stash_bound_before_ever_loading_applies_offsite_fire_damage_before_first_access(bool saveBeforeFirstVisit)
    {
        Cottage game = new(counts: true);
        game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));
        Sites sites = new(new SimpleSiteRules(), []);
        Site barn = sites.Add(new SitePlan("barn", new PartPlan("loft")));
        List<StashImpact> impacts = [];
        Stashes stashes = new(sites, game.Contents, new SelectiveFireRules(impacts));

        // Bound before the room/chest has ever been loaded into Things.
        stashes.Bind("loft chest", barn.Part("loft"), Owner.Of(game.Player), "chest");

        // Fire destroys the loft off-site before the player ever visits.
        sites.Set(barn.Part("loft"), Left.Gone, 55);
        stashes.PartChanged(barn.Part("loft"), Left.Whole, 55, "fire");
        Assert.True(stashes.TryGet("loft chest", out Stash? pending));
        Assert.Single(pending.PendingDamages!);

        if (saveBeforeFirstVisit)
        {
            StashesState saved = StateSnapshot.RoundTrip(stashes.Read(), SavedJson.Default.StashesState);
            stashes = new Stashes(sites, game.Contents, new SelectiveFireRules(impacts));
            stashes.Restore(saved);
        }

        // Player arrives at the burnt barn for the first time and the chest loads with its Fills definition.
        game.Add("loft chest", new(-1, 0, -1), game.Larder.Chest((Larder.Apple, 3), (Larder.Coin, 8)));
        game.Contents.Step();

        Assert.True(game.Contents.TryGet("loft chest", out HoldsThings? chest));
        Assert.Equal("coin 8", game.Larder.In(chest.Container));
        Assert.True(stashes.TryGet("loft chest", out Stash? after));
        Assert.Null(after.PendingDamages);
        StashImpact impact = Assert.Single(impacts);
        Assert.Equal((55d, 3ul, 8ul), (impact.Moment, impact.DestroyedCount, impact.SurvivingCount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Multiple_offsite_hazards_before_first_load_apply_in_order_and_match_a_loaded_stash(bool saveBeforeFirstVisit)
    {
        (string loadedContents, string[] loadedHazards) = RunScenario(loadedFromStart: true, saveBeforeFirstVisit: false);
        (string deferredContents, string[] deferredHazards) = RunScenario(loadedFromStart: false, saveBeforeFirstVisit: saveBeforeFirstVisit);

        // Fire destroys paper (apple + book); collapse then destroys metal (hammer), leaving only coins — identical loaded vs never-loaded!
        Assert.Equal("coin 8", loadedContents);
        Assert.Equal(loadedContents, deferredContents);
        Assert.Equal(["fire", "collapse"], loadedHazards);
        Assert.Equal(loadedHazards, deferredHazards);

        static (string Contents, string[] Hazards) RunScenario(bool loadedFromStart, bool saveBeforeFirstVisit)
        {
            Cottage game = new(counts: true);
            game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));
            Sites sites = new(new SimpleSiteRules(), []);
            Site barn = sites.Add(new SitePlan("barn", new PartPlan("loft")));
            List<StashImpact> impacts = [];
            MultiHazardRules rules = new(impacts);
            Stashes stashes = new(sites, game.Contents, rules);

            if (loadedFromStart) AddChest();
            stashes.Bind("loft chest", barn.Part("loft"), Owner.Of(game.Player), "chest");

            // First hazard: fire burns paper/food (apple + book) while metal survives.
            stashes.Strike(barn.Part("loft"), StashExposure.Damage(new Cause(Became.Burnt, Because: "barn fire"), "fire"), 30);
            // Second hazard before first load: collapse crushes the hammer while coins survive in the rubble.
            stashes.Strike(barn.Part("loft"), StashExposure.Damage(new Cause(Became.BrokenToPieces, Because: "roof collapse"), "collapse"), 45);

            if (!loadedFromStart)
            {
                Assert.True(stashes.TryGet("loft chest", out Stash? queued));
                Assert.Equal(2, queued.PendingDamages!.Count);
                if (saveBeforeFirstVisit)
                {
                    StashesState saved = StateSnapshot.RoundTrip(stashes.Read(), SavedJson.Default.StashesState);
                    stashes = new Stashes(sites, game.Contents, rules);
                    stashes.Restore(saved);
                }
                AddChest();
                game.Contents.Step();
                Assert.True(stashes.TryGet("loft chest", out Stash? drained));
                Assert.Null(drained.PendingDamages);
            }

            Assert.True(game.Contents.TryGet("loft chest", out HoldsThings? chest));
            return (game.Larder.In(chest.Container), [.. impacts.Select(i => i.Hazard)]);

            void AddChest() => game.Add("loft chest", new(-1, 0, -1), game.Larder.Chest((Larder.Apple, 3), (Larder.Book, 1), (Larder.Hammer, 1), (Larder.Coin, 8)));
        }
    }

    private sealed class MultiHazardRules(List<StashImpact> impacts) : IStashRules
    {
        public StashExposure OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard) => StashExposure.None;

        public StashItemFate ItemFate(Stash stash, ItemDefinitionId item, bool isUnique, SitePart part, string hazard) =>
            hazard switch
            {
                "fire" => item == Larder.Apple.Id || item == Larder.Book.Id ? StashItemFate.Destroyed : StashItemFate.Survives,
                "collapse" => item == Larder.Hammer.Id ? StashItemFate.Destroyed : StashItemFate.Survives,
                _ => StashItemFate.Survives,
            };

        public void Affected(StashImpact impact) => impacts.Add(impact);
    }

    private sealed class SimpleSiteRules : ISiteRules
    {
        public bool Is(SitePart part, string asked) => false;
        public void Changed(SitePart part, Left was, double moment) { }
        public void Answers(SitePart part, string asked, bool now, double moment) { }
    }

    private sealed class SelectiveFireRules(List<StashImpact> impacts) : IStashRules
    {
        public StashExposure OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard) =>
            part.Left == Left.Gone ? StashExposure.Damage(new Cause(Became.Burnt, Because: "barn fire"), hazard ?? "fire") : StashExposure.None;

        public StashItemFate ItemFate(Stash stash, ItemDefinitionId item, bool isUnique, SitePart part, string hazard) =>
            item == Larder.Coin.Id ? StashItemFate.Survives : StashItemFate.Destroyed;

        public void Affected(StashImpact impact) => impacts.Add(impact);
    }

    private sealed class Harbour : ISiteRules, IStashRules, ITimeRules
    {
        private static readonly JsonSerializerOptions Points = new() { IncludeFields = true };
        private readonly OngoingKind burns;
        private readonly bool removeIfEmpty;

        internal Harbour(bool removeIfEmpty = false, Harbour? before = null, bool loadedHere = true)
        {
            this.removeIfEmpty = removeIfEmpty;
            Game = new Cottage(
                counts: true,
                histories: before is null ? null : JsonSerializer.Deserialize<List<History>>(JsonSerializer.Serialize(before.Game.Larder.Histories.Read(), Points), Points));
            Game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));

            burns = new OngoingKind("burns", (one, moment) =>
            {
                if (one.Times == 0)
                {
                    Sites!.Set(one.Part, Left.Damaged, moment);
                    one.GoesOn(one.Much, one.Much);
                }
                else
                {
                    Sites!.Set(one.Part, Left.Gone, moment);
                }
            });
            Sites = new Sites(this, [burns]);
            Sites.Add(new SitePlan("shop", new PartPlan("ground"), new PartPlan("attic") { RestsOn = ["ground"] }));
            Sites.Add(new SitePlan("cellar", new PartPlan("vault"), new PartPlan("roof") { RestsOn = ["vault"] }));
            Stashes = new Stashes(Sites, Game.Contents, this);

            if (before is not null)
            {
                Sites.Restore(StateSnapshot.RoundTrip(before.Sites.Read(), SavedJson.Default.SitesState));
                Stashes.Restore(StateSnapshot.RoundTrip(before.Stashes.Read(), SavedJson.Default.StashesState));
                Game.Restore([.. before.Game.Changed]);
                Game.Village.Roster.Step(before.Clock.Now);
                Clock = new Clock(this, Timed(), StateSnapshot.RoundTrip(before.Clock.Read(), SavedJson.Default.ClockState));
                AddCellar();
                if (loadedHere) Return("shop");
                Game.Contents.Step();
                return;
            }

            Clock = new Clock(this, Timed(), 0);
            AddCellar();
            Return("shop");

            Assert.True(Game.Contents.TryGet(ShopChest, out HoldsThings? chest));
            Game.Larder.Put(chest.Container, Larder.Apple, 3);
            Game.Larder.Put(chest.Container, Larder.Coin, 12);
            Game.Larder.Put(chest.Container, Larder.Book, 1);
            Game.Larder.Put(chest.Container, Larder.Hammer, 1);
            Assert.True(Game.Contents.Follow(Letter, Game.Larder.Lot(ShopChest, "book"), new Cause("filed")));

            Assert.True(Game.Contents.TryGet(AtticTrunk, out HoldsThings? trunk));
            Game.Larder.Put(trunk.Container, Larder.Torch, 4);

            Stashes.Bind(ShopChest, Site("shop").Part("ground"), Owner.Of(Game.Player), "chest");
            Stashes.Bind(AtticTrunk, Site("shop").Part("attic"), Owner.Of(Game.Player), "trunk");
            Stashes.Bind(SafeCellar, Site("cellar").Part("vault"), Owner.Of(Game.Player), "cellar");
        }

        internal Cottage Game { get; }
        internal Sites Sites { get; }
        internal Stashes Stashes { get; }
        internal Clock Clock { get; }
        internal List<StashImpact> Impacts { get; } = [];

        internal Site Site(string name) => Sites.TryGet(name, out Site? site) ? site : throw new ArgumentException(name);

        internal void Light(string site, string part, double damagedAt, double goneAt) =>
            Sites.Begin(burns, Site(site).Part(part), Clock.Now, damagedAt, goneAt);

        internal void Sleep(double duration)
        {
            Clock.Begin("sleep", duration);
            Clock.Pass();
            Game.Contents.Step();
        }

        internal bool IsHere(string id) => Game.Things.TryGet(id, out Rusty.Engine.Entities.Actor? _);
        internal bool IsGone(string id) => Game.Changed.Any(thing => thing.Id == id && thing.Gone);

        internal void Leave(string site)
        {
            if (site == "shop")
            {
                if (IsHere(ShopChest)) Game.Things.Leave(ShopChest);
                if (IsHere(AtticTrunk)) Game.Things.Leave(AtticTrunk);
            }
        }

        internal void Return(string site)
        {
            if (site == "shop")
            {
                if (!IsHere(ShopChest) && !IsGone(ShopChest)) Game.Add(ShopChest, new(-2, 0, -1), Game.Larder.Chest());
                if (!IsHere(AtticTrunk) && !IsGone(AtticTrunk)) Game.Add(AtticTrunk, new(-2, 2, -1), Game.Larder.Chest());
            }
        }

        private void AddCellar() => Game.Add(SafeCellar, new(4, 0, -1), Game.Larder.Chest());

        internal Harbour Reloaded(bool loadedHere) => new(removeIfEmpty, this, loadedHere);

        internal string ContentsOf(string thing)
        {
            if (Game.Contents.TryGet(thing, out HoldsThings? here)) return Game.Larder.In(here.Container);
            string written = "";
            Game.Contents.Change(thing, (_, container) => written = Game.Larder.In(container));
            return written;
        }

        private Timed[] Timed() =>
        [
            new Steady("roster", stretch => Game.Village.Roster.Step(stretch.To)),
            new Due("sites", () => Sites.NextAt, Sites.SettleAt),
        ];

        public bool Is(SitePart part, string asked) => false;
        public void Answers(SitePart part, string asked, bool now, double moment) { }

        public void Changed(SitePart part, Left was, double moment) =>
            Stashes.PartChanged(part, was, moment, hazard: "fire");

        public StashExposure OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard) =>
            part.Left switch
            {
                Left.Damaged => StashExposure.Threaten(hazard ?? "fire"),
                Left.Gone => StashExposure.Damage(new Cause(Became.Burnt, Because: $"{part.Site.Name} fire"), hazard ?? "fire", removeIfEmpty),
                Left.Whole => StashExposure.Calm,
                _ => StashExposure.None,
            };

        public StashItemFate ItemFate(Stash stash, ItemDefinitionId item, bool isUnique, SitePart part, string hazard) =>
            item == Larder.Coin.Id || item == Larder.Hammer.Id || item == Larder.Anvil.Id || item == Larder.Sword.Id
                ? StashItemFate.Survives
                : StashItemFate.Destroyed;

        public void Affected(StashImpact impact) => Impacts.Add(impact);
    }
}
