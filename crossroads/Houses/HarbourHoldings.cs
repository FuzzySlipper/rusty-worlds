using System.Numerics;
using Crossroads.Containers;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Time;
using RustyWorlds.Trading;
using RustyWorlds.Walking;

namespace Crossroads.Houses;

/// <summary>What a save has of a harbour holding: clock, sites, stashes, directives, chronicle, quests, people, things, and item histories.</summary>
internal sealed record HarbourHoldingsSave(
    ClockState Clock,
    SitesState Sites,
    StashesState Stashes,
    DirectivesState Directives,
    ChronicleState Chronicle,
    QuestsState Quests,
    LedgerState<string, string> People,
    ThingsState Things,
    IReadOnlyList<History> Histories,
    bool ShopLoaded,
    bool CharterDelivered);

/// <summary>
/// Crossroads reference composition connecting <see cref="Ledger"/>/<see cref="Harm"/>, <see cref="Sites"/>,
/// <see cref="Stashes"/>, <see cref="Contents"/>/<see cref="Deal"/>, <see cref="Directives"/>, <see cref="Quests"/>,
/// and <see cref="Chronicle"/> on the single <see cref="Clock"/> using only public <c>RustyWorlds</c> APIs.
/// <para>Every <see cref="Chronicle"/> entry comes from live domain callbacks (site changes, stash impacts, real trades,
/// standing-directive lifecycle events, <see cref="IHarmRules.FateChanged"/> deaths/political milestones, and
/// <see cref="Quests"/> milestones) — games keep full control over what counts as significant.</para>
/// </summary>
internal sealed class HarbourHoldings : IActorMaker<string, string>, IRosterRules, IHistoryRules, IOwnerRules, IHarmRules, ISiteRules, IStashRules, IDirectiveRules, ITimeRules
{
    internal const string District = "harbour";
    internal const string ShopSite = "harbour-shop", CellarSite = "stone-cellar";
    internal const string GroundPart = "ground", AtticPart = "attic", VaultPart = "vault";
    internal const string ShopChest = "shop-chest", AtticTrunk = "attic-trunk", SafeVault = "safe-vault", WholesaleDepot = "wholesale-depot";
    internal const string DeedName = "harbour-deed";
    internal const string CharterQuest = "harbour-charter";
    internal const double Day = 24;

    private static readonly BodySize Person = new(.3f, 1.75f);
    private static readonly Shape Box = new(new Extent(new(-.35f, 0, -.35f), new(.35f, .5f, .35f)));
    private static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");

    internal static readonly ItemDefinition Grain = new(ItemDefinitionId.Parse("grain"), ItemKind.Fungible, 50, capacityCosts: [new(Weight, 1)]);
    internal static readonly ItemDefinition Coin = new(ItemDefinitionId.Parse("coin"), ItemKind.Fungible, 200);
    internal static readonly ItemDefinition Deed = new(ItemDefinitionId.Parse("deed"), ItemKind.Unique, 1, capacityCosts: [new(Weight, 1)]);
    internal static readonly ItemDefinition IronBox = new(ItemDefinitionId.Parse("iron-box"), ItemKind.Unique, 1, capacityCosts: [new(Weight, 2)]);

    private static readonly Dictionary<ItemDefinitionId, ItemDefinition> Kinds = new[] { Grain, Coin, Deed, IronBox }.ToDictionary(item => item.Id);

    private readonly EntityStore store = new();
    private readonly Ledger<string, string> ledger;
    private readonly Roster roster;
    private readonly Things things;
    private readonly Belongings goods;
    private readonly Harm harm;
    private readonly OngoingKind burns;
    private bool shopLoaded;
    private bool charterDelivered;

    internal HarbourHoldings(HarbourHoldingsSave? saved = null)
    {
        store.Register(EngineComponentTypes.Transform);
        things = new Things(store, this, Warn);
        ledger = new Ledger<string, string>(this);
        if (saved is not null)
        {
            ledger.Restore(saved.People);
            things.Restore(saved.Things);
        }

        ItemMarks marks = new();
        Histories = new Histories(this, saved?.Histories);
        Ownership = new Ownership(things, ledger, marks, this);
        goods = new Belongings(store, Ownership, marks, id => Kinds[id], carries: 40, Warn, histories: Histories);
        double startAt = saved?.Clock.Now ?? 0;
        roster = new Roster(store, ledger, this, startAt);
        Contents = new Contents(things, ledger, roster, goods.Containers, goods) { Ownership = Ownership };
        harm = new Harm(ledger, roster, this);

        Player = ledger.Know(ActorOrigin.Named("player"));
        HarbourMaster = ledger.Know(ActorOrigin.Named("harbour-master"));
        Clerk = ledger.Know(ActorOrigin.Named("shop-clerk"));
        foreach (ActorId who in (ActorId[])[Player, HarbourMaster, Clerk])
            roster.Send(who, ledger.WhereaboutsOf(who) ?? Whereabouts.At(new Spot(District, default)));

        Chronicle = new Chronicle();
        if (saved is not null) Chronicle.Restore(saved.Chronicle);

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
        Sites.Add(new SitePlan(ShopSite, new PartPlan(GroundPart), new PartPlan(AtticPart) { RestsOn = [GroundPart] }));
        Sites.Add(new SitePlan(CellarSite, new PartPlan(VaultPart)));
        if (saved is not null) Sites.Restore(saved.Sites);

        Stashes = new Stashes(Sites, Contents, this, Ownership);
        if (saved is not null) Stashes.Restore(saved.Stashes);

        Directives = new Directives(this, Ownership) { Sites = Sites, Stashes = Stashes };
        if (saved is not null) Directives.Restore(saved.Directives);

        charterDelivered = saved?.CharterDelivered == true;
        Quests = new Quests([Charter()], Warn);
        if (saved is not null) Quests.Restore(saved.Quests);

        Clock = new Clock(this,
        [
            new Steady("roster", stretch => { roster.Step(stretch.To); Contents.Step(); }),
            new Due("sites", () => Sites.NextAt, Sites.SettleAt),
            new Due("directives", () => Directives.NextAt, Directives.SettleAt),
            new Due("quests", () => Quests.NextAt, Quests.SettleAt),
            new LooksAgain("directives-look", Directives.Look),
            new LooksAgain("quests-look", Quests.Look),
        ], saved?.Clock ?? new ClockState(0));

        // Always keep vault and wholesale depot present; load shop when player is in the shop district.
        AddContainer(SafeVault, new Vector3(4, 0, -1));
        AddContainer(WholesaleDepot, new Vector3(8, 0, -1));
        shopLoaded = saved?.ShopLoaded ?? true;
        if (shopLoaded) LoadShopContainers(saved is null);
        roster.Step(Clock.Now);
        Contents.Step();

        if (saved is not null) return;

        // Seed wholesale supply & initial shop chest stock with burnables, metal, and a followed deed.
        AssertPut(WholesaleDepot, Grain, 40);
        AssertPut(ShopChest, Grain, 6);
        AssertPut(ShopChest, Coin, 15);
        PutUnique(ShopChest, Deed, followAs: DeedName);
        PutUnique(ShopChest, IronBox);
        AssertPut(AtticTrunk, Grain, 4);

        Stashes.Bind(ShopChest, Site(ShopSite).Part(GroundPart), Owner.Of(Player), "chest");
        Stashes.Bind(AtticTrunk, Site(ShopSite).Part(AtticPart), Owner.Of(Player), "trunk");
        Stashes.Bind(SafeVault, Site(CellarSite).Part(VaultPart), Owner.Of(Player), "vault");
    }

    internal ActorId Player { get; }
    internal ActorId HarbourMaster { get; }
    internal ActorId Clerk { get; }
    internal Ownership Ownership { get; }
    internal Histories Histories { get; }
    internal Contents Contents { get; }
    internal Sites Sites { get; }
    internal Stashes Stashes { get; }
    internal Directives Directives { get; }
    internal Quests Quests { get; }
    internal Chronicle Chronicle { get; }
    internal Clock Clock { get; }
    internal List<string> Warned { get; } = [];

    internal Site Site(string name) => Sites.TryGet(name, out Site? site) ? site : throw new ArgumentException(name);

    internal void LeaveShop()
    {
        if (!shopLoaded) return;
        shopLoaded = false;
        if (things.TryGet(ShopChest, out Actor? _)) things.Leave(ShopChest);
        if (things.TryGet(AtticTrunk, out Actor? _)) things.Leave(AtticTrunk);
    }

    internal void ReturnToShop()
    {
        if (shopLoaded) return;
        shopLoaded = true;
        LoadShopContainers(initial: false);
        Contents.Step();
    }

    internal void LightShop(double damagedAt, double goneAt) =>
        Sites.Begin(burns, Site(ShopSite).Part(GroundPart), Clock.Now, damagedAt, goneAt);

    internal void RebuildShop()
    {
        Sites.Set(Site(ShopSite).Part(GroundPart), Left.Whole, Clock.Now);
        Clock.Look();
    }

    internal void Sleep(double hours)
    {
        Clock.Begin("sleep", hours);
        Clock.Pass();
        Contents.Step();
    }

    internal void StepHours(double hours, double step = 0.5)
    {
        double target = Clock.Now + hours;
        while (Clock.Now < target)
        {
            double slice = Math.Min(step, target - Clock.Now);
            Clock.Step(slice);
            Contents.Step();
        }
    }

    /// <summary>Executes a real player trade via <see cref="Contents.Do"/> and feeds significant deals into <see cref="Chronicle"/>.</summary>
    internal Handover? BuyGrainFromDepot(ulong sacks, ulong coinsPaid)
    {
        Deal deal = new(
            new Goes(WholesaleDepot, ShopChest, Grain.Id, sacks),
            new Goes(ShopChest, WholesaleDepot, Coin.Id, coinsPaid))
        {
            Cause = new Cause("bought", Player),
        };
        if (Contents.Do(deal, out _) is not Handover done) return null;
        Chronicle.RecordDeal(
            Clock.Now,
            subject: $"grain:{sacks}",
            place: ShopSite,
            actors: ["player", "wholesale-depot"],
            cause: "bought",
            playerInvolved: true,
            summary: $"Bought {sacks} grain for {coinsPaid} coins.",
            facts: new Dictionary<string, string> { ["grain"] = sacks.ToString(), ["coins"] = coinsPaid.ToString() });
        return done;
    }

    /// <summary>Kills an actor through <see cref="Harm"/>; <see cref="IHarmRules.FateChanged"/> feeds <see cref="Chronicle"/>.</summary>
    internal void Kill(ActorId who, string cause)
    {
        roster.Step(Clock.Now);
        harm.KillOnPurpose(who, cause);
        Clock.Look();
    }

    /// <summary>Starts the harbour charter quest and accepts it.</summary>
    internal Quest TakeCharterQuest()
    {
        Quest quest = Quests.Take(CharterQuest, Clock.Now);
        Quests.Answers(quest, QuestAnswer.Yes, Clock.Now);
        Chronicle.RecordQuestMilestone(Clock.Now, CharterQuest, "accepted", place: District, actors: ["player", "harbour-master"], playerInvolved: true);
        Clock.Look();
        return quest;
    }

    /// <summary>Completes the charter delivery condition so <see cref="Quests"/> settles and feeds <see cref="Chronicle"/>.</summary>
    internal void DeliverCharter()
    {
        charterDelivered = true;
        Quests.Tell("charter-delivered");
        Clock.Look();
    }

    internal HarbourHoldingsSave Save() => new(
        Clock.Read(),
        Sites.Read(),
        Stashes.Read(),
        Directives.Read(),
        Chronicle.Read(),
        Quests.Read(),
        ledger.Read(),
        things.Read(),
        Histories.Read(),
        shopLoaded,
        charterDelivered);

    internal string ContentsOf(string thing)
    {
        if (Contents.TryGet(thing, out HoldsThings? here)) return Format(here.Container);
        string text = "";
        Contents.Change(thing, (_, container) => text = Format(container));
        return text;
    }

    private string Format(Container container)
    {
        ContainerContents read = goods.Containers.Read(container);
        return string.Join(", ", read.Stacks.Select(s => $"{s.Definition.Value} {s.Quantity}")
            .Concat(read.UniqueItems.Select(u => u.Definition.Id.Value)));
    }

    private void LoadShopContainers(bool initial)
    {
        if (!things.TryGet(ShopChest, out Actor? _)) AddContainer(ShopChest, new Vector3(-2, 0, -1));
        if (!things.TryGet(AtticTrunk, out Actor? _)) AddContainer(AtticTrunk, new Vector3(-2, 2, -1));
        _ = initial;
    }

    private void AddContainer(string id, Vector3 at)
    {
        things.Add(id, new Spot(District, at), Box, actor =>
        {
            HoldsThings holds = new(Contents) { IsList = true };
            actor.Give(holds);
        });
    }

    private void AssertPut(string thing, ItemDefinition item, ulong count)
    {
        if (Contents.Do(new Deal(new Goes(Party.Nobody, thing, item.Id, count)), out _) is null)
            throw new InvalidOperationException($"Failed to seed {count} {item.Id.Value} into {thing}.");
    }

    private void PutUnique(string thing, ItemDefinition item, string? followAs = null)
    {
        if (!Contents.TryGet(thing, out HoldsThings? its)) throw new InvalidOperationException($"'{thing}' is not loaded.");
        Container container = its.Container;
        using (ContainerEdit edit = goods.Containers.Edit())
        {
            goods.Put(edit, container, item, 1);
            if (!edit.Publish()) throw new InvalidOperationException($"Failed to add {item.Id.Value} to {thing}.");
        }
        if (followAs is not null)
        {
            Lot lot = its.Lots.First(one => one.Item == item.Id);
            if (!Contents.Follow(followAs, lot, new Cause("filed", Player)))
                throw new InvalidOperationException($"Failed to follow '{followAs}'.");
        }
    }

    private QuestKind Charter() => new(CharterQuest, ["delivered"],
    [
        new Wait("deliver", _ => charterDelivered, quest =>
        {
            Chronicle.RecordQuestMilestone(
                Clock.Now,
                quest.Kind.Name,
                "delivered",
                place: District,
                actors: ["player", "harbour-master"],
                playerInvolved: true,
                summary: "Delivered the harbour charter.");
        })
        {
            On = ["charter-delivered"],
            Ends = "delivered",
        },
    ]);

    // Domain callbacks feeding Chronicle (game-owned significance decisions, no event bus):

    bool ISiteRules.Is(SitePart part, string asked) => false;
    void ISiteRules.Answers(SitePart part, string asked, bool now, double moment) { }

    void ISiteRules.Changed(SitePart part, Left was, double moment)
    {
        string cause = part.Left < was ? "rebuilt" : "fire";
        Chronicle.RecordSiteChange(part, was, moment, cause: cause, playerInvolved: false);
        Stashes.PartChanged(part, was, moment, hazard: "fire");
        Clock.Look();
    }

    StashExposure IStashRules.OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard) =>
        part.Left switch
        {
            Left.Damaged => StashExposure.Threaten(hazard ?? "fire"),
            Left.Gone => StashExposure.Damage(new Cause(Became.Burnt, Because: $"{part.Site.Name} fire"), hazard ?? "fire"),
            Left.Whole => StashExposure.Calm,
            _ => StashExposure.None,
        };

    StashItemFate IStashRules.ItemFate(Stash stash, ItemDefinitionId item, bool isUnique, SitePart part, string hazard) =>
        item == Coin.Id || item == IronBox.Id ? StashItemFate.Survives : StashItemFate.Destroyed;

    void IStashRules.Affected(StashImpact impact) =>
        Chronicle.RecordStashImpact(impact, playerInvolved: impact.Stash.Owner == Owner.Of(Player));

    DirectiveOutcome IDirectiveRules.Execute(Directive directive, double at)
    {
        if (directive.Kind == "wagon")
        {
            Deal haul = new(new Goes(WholesaleDepot, directive.Stash ?? ShopChest, Grain.Id, 2))
            {
                Cause = new Cause("hauled", Clerk),
            };
            if (Contents.Do(haul, out _) is null)
                return DirectiveOutcome.Pause(DirectiveReason.Shortage, retryAt: at + Day, summary: "depot empty");
            Chronicle.RecordDeal(at, subject: "wagon-delivery:2", place: directive.Site ?? ShopSite, actors: [directive.Agent], cause: "hauled", playerInvolved: directive.Principal == Owner.Of(Player));
            return DirectiveOutcome.Continue(at + Day, "hauled 2 grain");
        }

        // Shop stake sells 1 grain for 3 coins from wholesale buyer.
        Deal sale = new(
            new Goes(directive.Stash ?? ShopChest, WholesaleDepot, Grain.Id, 1),
            new Goes(Party.Nobody, directive.Stash ?? ShopChest, Coin.Id, 3))
        {
            Cause = new Cause("sold", Clerk),
        };
        if (Contents.Do(sale, out _) is null)
            return DirectiveOutcome.Pause(DirectiveReason.Shortage, retryAt: at + Day, summary: "out of grain");
        Chronicle.RecordDeal(at, subject: "shop-sale:1", place: directive.Site ?? ShopSite, actors: [directive.Agent], cause: "sold", playerInvolved: directive.Principal == Owner.Of(Player));
        return DirectiveOutcome.Continue(at + Day, "sold 1 grain for 3 coins");
    }

    double? IDirectiveRules.CanResume(Directive directive, double now) =>
        directive.PauseReason == DirectiveReason.SiteRuined ? now + Day : null;

    void IDirectiveRules.Changed(Directive directive, double at, string what)
    {
        bool ours = directive.Principal == Owner.Of(Player);
        if (what is "evacuated" or "partially evacuated"
            && directive.Stash is string from && directive.FallbackStash is string to
            && Stashes.TryGet(from, out Stash? stash)
            && directive.LastMoved is > 0 and ulong moved)
        {
            Chronicle.RecordStashEvacuated(stash, to, at, movedCount: moved, cause: stash.Threat ?? "fire", playerInvolved: ours, actors: [directive.Agent]);
        }
        if (ChronicleKind.ForDirectiveChange(what) is string kind)
            Chronicle.RecordDirective(directive, at, kind: kind, playerInvolved: ours);
    }

    // IHarmRules — actor deaths and political consequences feed Chronicle naturally!
    TrackId IHarmRules.Health { get; } = TrackId.Parse("health");
    bool IHarmRules.Protects(ActorId who, ActorOrigin origin) => false;
    Fate IHarmRules.WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;

    void IHarmRules.FateChanged(in FateChange change, Actor actor)
    {
        if (change.Is != Fate.Dead) return;
        string name = ledger.OriginOf(change.Who).Name;
        Chronicle.RecordDeath(Clock.Now, victim: name, place: District, cause: change.Cause, playerInvolved: true);
        if (change.Who == HarbourMaster)
        {
            Chronicle.RecordPoliticalMilestone(
                Clock.Now,
                subject: "harbour-office",
                cause: "harbour-master slain",
                place: District,
                actors: [name],
                playerInvolved: true,
                summary: "The harbour master fell; the office stands vacant.");
        }
    }

    // Actor/roster/ownership/history boilerplate for Crossroads composition:
    public void Make(ActorId who, Actor actor, ActorOrigin origin, string? kept, string? notes)
    {
        actor.Add(new Body(Person));
        actor.Give(new HoldsThings(Contents, goods.Open(actor.Entity, who, kept ?? ""), who));
    }

    public string? Read(ActorId who, Actor actor, ActorOrigin origin) =>
        Contents.PackOf(actor) is HoldsThings pack && goods.Write(pack.Container) is { Length: > 0 } written ? written : null;

    public void Unmake(ActorId who, Actor actor)
    {
        if (Contents.PackOf(actor) is HoldsThings pack) goods.Close(pack.Container);
    }

    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    public Owner Around(string thing, in Spot began) => Owner.Of(Player);
    public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.Free;
    public bool IsOf(ActorId who, string group) => false;
    public Owner? After(in Owner gone) => null;
    public string Says(in Owner owner) => "";

    public string Call(in Holder who) => who.Thing ?? ledger.OriginOf(who.Person!.Value).Name;
    public string? Call(in Spot where) => where.Place;
    public void Warn(string what) => Warned.Add(what);
}
