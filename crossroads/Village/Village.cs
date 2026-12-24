using System.Numerics;
using Crossroads.Player;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Walking;

namespace Crossroads.Village;

/// <summary>What the village keeps of someone: only what isn't as it was to begin with.</summary>
internal sealed record Changes(double? Health = null, Held? Pack = null, string? Side = null);

/// <summary>Everything a save has of the village, as plain values.</summary>
internal sealed record VillageSave(double Now, LedgerState<Changes, string> Ledger, IReadOnlyList<PostEntry> Posts);

/// <summary>The part that says what someone is, by the village's word, and which of them.</summary>
internal sealed record Trade(string Kind, string Who);

/// <summary>The part that remembers how someone's walk is going.</summary>
internal sealed class Stride
{
    internal PursuitMemory Memory;
}

/// <summary>
/// A small game made of actors and nothing else: the player, a village with a guard, a shopkeeper and a few others, a herd
/// and two wolves on the moor, and raiders. Whoever they are, they come through one roster, are hurt one way, want things
/// through a mind and strike through one door.
/// </summary>
internal sealed class Village : IActorMaker<Changes, string>, IRosterRules, IHarmRules, IMindRules, IStrikeRules, IPostRules
{
    /// <summary>How many seconds of the village's time pass in one of the player's.</summary>
    internal const double Pace = 60;
    internal const string StallPost = "stall", Deer = "deer";
    private const ulong Grid = 1;
    private const int HerdSize = 6, BodiesKept = 6;
    private const double RecoversIn = 4 * VillageMap.Day;
    private static readonly ulong[] Grids = [Grid];
    private static readonly BodySize Person = new(.3f, 1.75f), Low = new(.35f, .9f), Tall = new(.4f, 1.3f);
    private static readonly ActorOrigin PlayerOrigin = ActorOrigin.Named("player"), Cousin = ActorOrigin.Seeded(VillageMap.Village, "cousin");
    private static readonly string[] People = ["guard", "keeper", "folk-1", "folk-2", "folk-3", "folk-4"], Wolves = ["wolf-1", "wolf-2"];

    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly IRuleset ruleset;
    private readonly WalkGrid grid;
    private readonly WalkGround ground;
    private readonly Wayfinder ways;
    private readonly Pursuit pursuit;
    private readonly Packs packs = new();
    private readonly HerdSense herd = new(VillageMap.Herd);
    private readonly Nearby seen = new(), about = new();
    private readonly HashSet<string> near = [];
    private readonly HashSet<ActorId> raiders = [];
    private ulong step;
    private bool review = true;
    private ActorId driven;

    internal Village(IEngineContext engine, SpatialSession session, IRuleset ruleset, VillageSave? saved = null)
    {
        (this.engine, this.session, this.ruleset) = (engine, session, ruleset);
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        grid = new WalkGrid(engine.Spatial, session, engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = Grid,
            CellSize = .5,
            Character = standard with { Shape = standard.Shape with { StandingHeight = Person.Height, Radius = Person.Radius } },
        });
        grid.Derive(new Vector3(VillageMap.West, -1, VillageMap.North), new Vector3(VillageMap.East, 3, VillageMap.South));
        ground = new WalkGround(engine.Spatial, session);
        ways = new Wayfinder(ground, new WalkRules { KeepApart = new BodiesApart(about, new()), Footing = new Footing(ground, [grid], new(6, 1), within: 1, againAfter: 600), Backoff = new(8, 64) });
        pursuit = new Pursuit(ways, new MeleeCircle(new(Slots: 3, Gap: .1f, WaitMargin: .6f, Approach: 2, KeepPace: .75f, PatienceSeconds: 4),
            (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, Person.Height), Grids)));

        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Changes, string>(this);
        if (saved is not null) Ledger.Restore(saved.Ledger);
        Roster = new Roster(Store, Ledger, this, saved?.Now ?? 9 * 3600);
        Harm = new Harm(Ledger, Roster, this);
        Sides = new Sides(Ledger, Roster, Between);
        Minds = new Minds(Ledger, Roster, this);
        Strikes = new Strikes(Ledger, Roster, Harm, this);
        Posts = new Posts(Ledger, this);
        Posts.Found(StallPost, ActorOrigin.Seeded(VillageMap.Village, "keeper"));
        Posts.Restore(saved?.Posts ?? []);
        Ledger.KnowHerd(Deer, HerdSize);

        // The player comes like anyone else, and before the rest, so that their company has someone to come to.
        Player = driven = Ledger.Know(PlayerOrigin);
        Spot start = Ledger.WhereaboutsOf(Player)?.Spot ?? new Spot(VillageMap.Village, VillageMap.PlayerStart);
        Around(start.Feet);
        // The player belongs nowhere, so wherever they are is worth saving.
        Roster.Send(Player, Whereabouts.At(start));
        Roster.Step(Roster.Now);
        foreach (string place in near) Arrive(place);
        Roster.Step(Roster.Now);
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<Changes, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Sides Sides { get; }
    internal Minds Minds { get; }
    internal Strikes Strikes { get; }
    internal Posts Posts { get; }
    internal IRuleset Rules => ruleset;
    internal Controls Controls { get; } = new();
    internal ActorId Player { get; }
    internal ActorId Keeper => Posts.Usual(StallPost);
    internal ActorId Guard => Of("guard");
    internal IReadOnlyCollection<ActorId> Raiders => raiders;

    /// <summary>Whoever the controls drive now: the player, unless a developer has handed them to someone else.</summary>
    internal ActorId Driven => driven;

    /// <summary>Everyone who went down, got up or died, in order, and who did it.</summary>
    internal List<FateChange> Changed { get; } = [];

    /// <summary>What came of the last thing the player did.</summary>
    internal string Outcome { get; private set; } = "";

    internal ActorId Of(string who) => Ledger.Know(ActorOrigin.Seeded(who.StartsWith("wolf") ? VillageMap.Moor : VillageMap.Village, who));
    internal string NameOf(ActorId who) => Ledger.OriginOf(who) is { Kind: OriginKind.Born or OriginKind.Made } many ? $"{many.Name} {many.Seed + 1}" : Ledger.OriginOf(who).Name;

    /// <summary>How much of their health someone has, from 0 to 1.</summary>
    internal double HealthOf(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        Track health = visit.Actor.Get<StatsComponent>().GetTrack(ruleset.Health);
        return health.Current / health.MaximumValue;
    }

    internal Held PackOf(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        return packs.Read(visit.Actor.Get<Container>());
    }

    internal VillageSave Save() => new(Roster.Now, Ledger.Read(), Posts.Read());

    /// <summary>One step of the village. The player's own body has been moved already, and stands here.</summary>
    internal void Step(float seconds, Vector3 playerFeet, float playerYaw)
    {
        step++;
        // The player's death leaves the body where it fell.
        if (Ledger.FateOf(Player) != Fate.Dead)
        {
            Roster.Enter(Player, VillageMap.PlaceAt(playerFeet));
            Roster.Walk(Player, playerFeet, playerYaw);
            Around(playerFeet);
        }
        foreach (ActorId who in Roster.Awake) Mend(who, seconds * Pace);
        Roster.Step(Roster.Now + seconds * Pace);
        if (review) Review();
        Minds.Step(seconds);
        Strikes.Step(seconds);
        EndRaid();
    }

    /// <summary>The player rests: hours pass at once for everyone here, and for everyone away when they are next looked at.</summary>
    internal void Rest(double hours)
    {
        Roster.Jump(Roster.Now + hours * 3600);
        review = true;
        Outcome = $"{hours:0} hours pass.";
    }

    /// <summary>
    /// The player deals with whoever is at hand: searches a body, or makes peace with someone, asks them along, or parts
    /// from them.
    /// </summary>
    internal void Deal()
    {
        Standing own = Roster.StandingOf(Player);
        Roster.Near(own.Place, own.Middle, 1.8f, about);
        ActorId? nearest = null;
        float least = float.MaxValue;
        foreach (Standing standing in about.All)
        {
            bool mine = standing.Who == Player || standing.Fate != Fate.Dead && !IsPerson(standing.Who);
            if (mine || standing.From(own.Middle) is float far && far >= least) continue;
            (nearest, least) = (standing.Who, standing.From(own.Middle));
        }
        if (nearest is not ActorId who) Outcome = "Nobody is at hand.";
        else if (Ledger.FateOf(who) == Fate.Dead) Outcome = $"From {NameOf(who)}: {Search(who)}.";
        else if (Ledger.FateOf(who) == Fate.Down) Outcome = Help(who);
        else if (Ledger.Holds(who, Player) == Attitude.Hostile) Outcome = MakePeace(who);
        else if (Ledger.WhereaboutsOf(who)?.With == Player) Outcome = Part(who);
        else Outcome = Join(who);
    }

    /// <summary>Takes everything a body has. What was taken is gone from it for good.</summary>
    internal Held Search(ActorId body)
    {
        using Visit from = Roster.Visit(body), to = Roster.Visit(Player);
        return packs.Empty(from.Actor.Get<Container>(), to.Actor.Get<Container>());
    }

    internal bool Take(ActorId from, string item, ulong quantity)
    {
        using Visit giver = Roster.Visit(from), taker = Roster.Visit(Player);
        return packs.Move(giver.Actor.Get<Container>(), taker.Actor.Get<Container>(), item, quantity);
    }

    internal string Help(ActorId who)
    {
        using Visit visit = Roster.Visit(who);
        Track health = visit.Actor.Get<StatsComponent>().GetTrack(ruleset.Health);
        return $"{NameOf(who)} {(Harm.Heal(who, health.MaximumValue * .3, "a hand up", Player).GotUp ? "gets up" : "still lies there")}.";
    }

    internal string MakePeace(ActorId who)
    {
        Ledger.Hold(who, Player, null);
        return $"{NameOf(who)} makes peace.";
    }

    /// <summary>The same person, with another side and another mind, and the ledger says that they are with the player.</summary>
    internal string Join(ActorId who)
    {
        Roster.TryGet(who, out Actor? actor);
        actor!.Replace(new Side("party"));
        actor.Replace<IMind>(new Follower(Player));
        Roster.Send(who, Whereabouts.InCompanyOf(Player));
        review = true;
        return $"{NameOf(who)} comes with you.";
    }

    /// <summary>They stay where they stand, and go about their day from there.</summary>
    internal string Part(ActorId who)
    {
        Roster.TryGet(who, out Actor? actor);
        Trade trade = actor!.Get<Trade>();
        actor.Replace(new Side(SideOf(trade.Kind)));
        actor.Replace(MindOf(trade, null));
        Roster.Send(who, Whereabouts.At(Roster.Where(who)!.Value));
        review = true;
        return $"{NameOf(who)} goes home.";
    }

    /// <summary>Someone is out of the story until they are let go again.</summary>
    internal void TakeAway(ActorId who, string why)
    {
        Roster.Send(who, Whereabouts.Nowhere(why));
        review = true;
    }

    internal void LetGo(ActorId who)
    {
        Roster.Send(who, null);
        review = true;
        if (near.Contains(VillageMap.Village)) Arrive(VillageMap.Village);
    }

    /// <summary>Hands the controls to someone here, and whoever had them back to a mind of their own. The player's body waits.</summary>
    internal void Drive(ActorId who)
    {
        if (driven != Player && Roster.TryGet(driven, out Actor? before)) before.Replace(MindOf(before.Get<Trade>(), Ledger.WhereaboutsOf(driven)?.With));
        if (Roster.TryGet(Player, out Actor? player)) player.Replace<IMind>(who == Player ? Controls : new Hunter(0));
        if (Roster.TryGet(who, out Actor? actor)) actor.Replace<IMind>(Controls);
        Controls.Release();
        driven = who;
    }

    /// <summary>Raiders come in by the gateway, and go through the village.</summary>
    internal void Raid(int many)
    {
        for (int i = 0; i < many; i++)
            raiders.Add(Roster.Make(ActorOrigin.Made("raider", VillageMap.Village, (ulong)i), VillageMap.SpotAt(VillageMap.Gateway + Vector3.UnitZ * (i / 3 * 1.4f), MathF.PI)));
    }

    /// <summary>The same raid with nobody there to see it: everyone at home is struck until they fall.</summary>
    internal void RaidUnseen()
    {
        foreach (string who in People)
            if (Ledger.AtHome(Of(who))) Harm.Hurt(Of(who), Blow.Everything("a raid"));
        review = true;
    }

    /// <summary>Which places are around the player, with room between coming and going so that nobody flickers at a line.</summary>
    private void Around(Vector3 feet)
    {
        Keep(VillageMap.Village, feet.Z > -VillageMap.Beyond, feet.Z > -VillageMap.Beyond - 3);
        Keep(VillageMap.Moor, feet.Z < VillageMap.Beyond, feet.Z < VillageMap.Beyond + 3);

        void Keep(string place, bool comes, bool stays)
        {
            if (comes && near.Add(place)) Arrive(place);
            else if (!stays && near.Remove(place))
            {
                Roster.ClearOldest(place, BodiesKept);
                Roster.LeaveAll(place);
            }
        }
    }

    private void Arrive(string place)
    {
        if (place == VillageMap.Moor)
        {
            Herd deer = Ledger.KnowHerd(Deer, HerdSize);
            // One is born for each that was lost, a few days apart.
            while (deer.Lost > 0 && deer.Since is double since && Roster.Now - since >= RecoversIn) deer.Bear(since + RecoversIn);
            Placing[] placed = [.. deer.Members.Select((member, i) => new Placing(member, VillageMap.SpotAt(VillageMap.Herd + new Vector3(i % 3 * 2, 0, i / 3 * 2))))];
            Roster.Belong(place, [.. placed, .. Wolves.Select((wolf, i) => new Placing(ActorOrigin.Seeded(place, wolf), VillageMap.SpotAt(VillageMap.Den + Vector3.UnitX * i * 1.5f)))]);
            return;
        }
        Review();
        // Whoever stands in at the stall is here for it, and the cousin is at home elsewhere the rest of the time.
        string[] all = Posts.Holder(StallPost) == Ledger.Know(Cousin) ? [.. People, "cousin"] : People;
        Roster.Belong(place, all.Select(who => new Placing(ActorOrigin.Seeded(place, who), VillageMap.DayOf(who, Roster.Now).Spot)));
    }

    private void Review()
    {
        review = false;
        Posts.Review();
    }

    private void Mend(ActorId who, double elapsed)
    {
        if (Ledger.FateOf(who) is Fate.Dead or Fate.Removed || !Roster.TryGet(who, out Actor? actor) || !actor.TryGet(out StatsComponent? numbers)) return;
        Track health = numbers.GetTrack(ruleset.Health);
        if (health.Current < health.MaximumValue && ruleset.Mends(health, elapsed) is double given and > 0) Harm.Heal(who, given, "time");
    }

    /// <summary>Raiders who have been round the village and found nobody left to fight go home, and that is no death.</summary>
    private void EndRaid()
    {
        if (raiders.Count == 0) return;
        foreach (ActorId raider in raiders)
        {
            if (Ledger.FateIfKnown(raider) == Fate.Alive && (!Roster.TryGet(raider, out Actor? actor) || actor.Get<IMind>() is not Hunter { Rounds: > 0 })) continue;
            if (Ledger.FateIfKnown(raider) == Fate.Alive) Roster.Remove(raider, "the raid is over");
            raiders.Remove(raider);
            return;
        }
    }

    private static string KindOf(ActorOrigin origin) => origin.Name.Split('-')[0];
    private bool IsPerson(ActorId who) => KindOf(Ledger.OriginOf(who)) is "guard" or "keeper" or "folk" or "cousin";

    private static string SideOf(string kind) => kind switch { "player" => "party", "wolf" => "wild", "deer" => "herd", "raider" => "raiders", _ => "village" };

    private static Attitude Between(string side, string other) => (side, other) switch
    {
        _ when side == other => Attitude.Friendly,
        ("herd", "village") or ("village", "herd") or ("party", "herd") or ("raiders", "herd") or ("herd", "raiders") => Attitude.Neutral,
        ("party", "village") or ("village", "party") => Attitude.Neutral,
        _ => Attitude.Hostile,
    };

    private IMind MindOf(Trade trade, ActorId? leader) => trade.Kind switch
    {
        _ when leader is ActorId with => new Follower(with),
        "player" => Controls,
        "wolf" => new Hunter(14, VillageMap.Den, VillageMap.Den + new Vector3(-9, 0, 4), VillageMap.Den + new Vector3(-4, 0, 9)),
        "raider" => new Hunter(16, VillageMap.GatePost + Vector3.UnitZ * 4, VillageMap.Stall - Vector3.UnitZ * 3, VillageMap.Beds, VillageMap.Inn),
        "deer" => new Grazer(herd, trade.Who[^1]),
        "guard" => new Townsperson(trade.Who, 12, bold: true),
        _ => new Townsperson(trade.Who, 5),
    };

    private static Held StartingPack(ActorOrigin origin) => KindOf(origin) switch
    {
        "keeper" => new Held([new("apple", 6), new("coin", 12)], [new("hammer", 1)]),
        "guard" => new Held([new("coin", 3)], []),
        "raider" => new Held([new("coin", 2)], []),
        "deer" => new Held([new("venison", 2)], []),
        _ => Held.Nothing,
    };

    // The maker: everyone from their origin, and then as they have changed.

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Changes? kept, string? notes)
    {
        Trade trade = new(KindOf(origin), origin.Kind == OriginKind.Born ? $"{origin.Name}-{origin.Seed}" : origin.Name);
        actor.Add(trade);
        actor.Add(new Body(trade.Kind switch { "wolf" => Low, "deer" => Tall, _ => Person }));
        actor.Add(new Side(kept?.Side ?? SideOf(trade.Kind)));
        actor.Add(ruleset.Numbers(trade.Kind));
        if (kept?.Health is double health) actor.Get<StatsComponent>().GetTrack(ruleset.Health).SetCurrent(health);
        actor.Add(packs.Open(actor.Entity, kept?.Pack ?? StartingPack(origin)));
        actor.Add(new Stride());
        actor.Add(new Doing());
        actor.Add(MindOf(trade, Ledger.WhereaboutsOf(who)?.With));
    }

    public Changes? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track health = actor.Get<StatsComponent>().GetTrack(ruleset.Health);
        Held pack = packs.Read(actor.Get<Container>());
        string side = actor.Get<Side>().Name;
        Changes changes = new(health.Current < health.MaximumValue ? health.Current : null, pack.Equals(StartingPack(origin)) ? null : pack, side == SideOf(KindOf(origin)) ? null : side);
        return changes == new Changes() ? null : changes;
    }

    public void Unmake(ActorId who, Actor actor)
    {
        packs.Close(actor.Get<Container>());
        pursuit.Forget(who.Value);
    }

    // Coming and going.

    public Ground GroundAt(in Spot spot) => near.Contains(spot.Place) ? Ground.Ready : Ground.Elsewhere;
    public bool Together(string place, string other) => true;

    public Spot? Room(ActorId who, in Spot nearby, BodySize body)
    {
        for (int ring = 0; ring < 6; ring++)
            for (int turn = 0; turn < Math.Max(1, ring * 6); turn++)
            {
                (float sin, float cos) = MathF.SinCos(turn * MathF.Tau / Math.Max(1, ring * 6));
                Vector3 at = nearby.Feet + new Vector3(sin, 0, cos) * (ring * .8f);
                if (!ground.Admits(Grid, at) || ring > 0 && ground.Walled(body, nearby.Feet, at)) continue;
                Roster.Near(nearby.Place, at, body.Radius, about);
                if (!about.Any(other => !other.Down && other.Id != who.Value)) return nearby with { Feet = at with { Y = ground.FloorUnder(at, .5f, 2) ?? at.Y } };
            }
        return null;
    }

    public void CatchUp(ActorId who, Actor actor, in Lapse lapse)
    {
        Track health = actor.Get<StatsComponent>().GetTrack(ruleset.Health);
        if (health.Current < health.MaximumValue && ruleset.Mends(health, lapse.Elapsed) is double given and > 0) Harm.Heal(who, given, "time");
    }

    // Harm.

    public TrackId Health => ruleset.Health;
    public bool Protects(ActorId who, ActorOrigin origin) => ruleset.Protects(origin);
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => 
        ruleset.WithoutHealth(actor.Get<Trade>().Kind, blow.By is ActorId by && Ledger.Knows(by) ? KindOf(Ledger.OriginOf(by)) : null);
    public bool GetsUp(ActorId who, Actor actor, Track health) => ruleset.GetsUp(health);

    /// <summary>People hold it against whoever hurt them. A deer only runs.</summary>
    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost)
    {
        if (blow.By is ActorId by && by != who && IsPerson(who) && Ledger.WhereaboutsOf(who)?.With != by && Ledger.FateIfKnown(by) == Fate.Alive && Sides.Of(who, by) == Attitude.Neutral)
            Ledger.Hold(who, by, Attitude.Hostile);
    }

    public void FateChanged(in FateChange change, Actor actor)
    {
        // A post is not filled again in the middle of things, but when the player comes back or time has passed.
        Changed.Add(change);
        Outcome = $"{NameOf(change.Who)} {change.Is switch { Fate.Down => "goes down", Fate.Alive => "gets up", _ => "dies" }}.";
    }

    // Minds.

    public void Sense(ActorId who, Actor actor, List<Seen> others)
    {
        Standing own = Roster.StandingOf(who);
        Roster.Near(own.Place, own.Middle, 16, seen);
        // Whoever travels with someone knows where they are, however far.
        if (Ledger.WhereaboutsOf(who)?.With is ActorId leader && Roster.PresenceOf(leader) != Presence.Away)
        {
            Standing with = Roster.StandingOf(leader);
            if (with.From(own.Middle) > 16) others.Add(new Seen(leader, Roster.InPlace(own.Place, with.Feet), false, Attitude.Friendly, with.Fate));
        }
        foreach (Standing other in seen.All)
        {
            if (other.Who == who || other.Fate == Fate.Dead) continue;
            Attitude feeling = Sides.Of(who, other.Who);
            bool clear = feeling == Attitude.Friendly || !ground.Blocked(own.Middle, other.Middle);
            // Anyone near enough is heard through a wall.
            if (clear || other.From(own.Middle) < 6) others.Add(new Seen(other.Who, Roster.InPlace(own.Place, other.Feet), clear, feeling, other.Fate));
        }
    }

    public void Carry(ActorId who, Actor actor, in Wish wish, float seconds)
    {
        if (wish.Do is "go in" && Roster.PresenceOf(who) == Presence.Awake) Roster.Hide(who, "indoors");
        else if (wish.Do is "come out") Roster.Show(who);
        else if (wish.Do is string deed) Strikes.Begin(who, deed, wish.Look, wish.At);
        // The player's own body is moved by the Engine, not here.
        if (who == Player) return;

        Doing doing = actor.Get<Doing>();
        Walker walker = Roster.WalkerOf(who);
        Roster.Near(Roster.Where(who)!.Value.Place, walker.Feet, 3, about);
        ref PursuitMemory memory = ref actor.Get<Stride>().Memory;
        Trade trade = actor.Get<Trade>();
        float stride = (trade.Kind switch { "deer" => 5.2f, "wolf" => 6.4f, "raider" => 2.8f, _ => 3.2f }) * (wish.Pace <= 0 ? 1 : wish.Pace) * seconds;
        Gait gait = new(stride, seconds, Grids, 8192, step);
        WalkStep next;
        switch (wish.Way)
        {
            case Way.After when wish.At is ActorId after && Roster.PresenceOf(after) != Presence.Away:
                Standing target = Roster.StandingOf(after);
                Quarry quarry = new(after.Value, target.Feet, target.Body.Radius, Noticed: true, InSight: wish.Do is not null, target.From(walker.Feet with { Y = target.Middle.Y }));
                next = pursuit.Step(walker, ref memory, quarry, new PursuitOrder(PursuitMove.Chase, 1.1f) { TakesTurn = true }, gait).Walk;
                break;
            case Way.From:
                next = pursuit.Step(walker, ref memory, null, new PursuitOrder(PursuitMove.Flee, null) { Refuge = Refuge(walker.Feet, wish.Toward) }, gait).Walk;
                break;
            case Way.To:
                next = pursuit.Step(walker, ref memory, null, new PursuitOrder(PursuitMove.Flee, null) { Refuge = wish.Toward }, gait).Walk;
                break;
            case Way.Along when wish.Toward != Vector3.Zero:
                Vector3 along = Vector3.Normalize(wish.Toward);
                next = ways.Step(walker, new WalkRequest(walker.Feet + along, stride, seconds, Grids, 8192, step) { NoRoute = NoRoute.Wait, Straight = walker.Feet + along * stride });
                break;
            default:
                doing.Rest = Stance.Standing;
                return;
        }
        // A step nothing has checked is only for bodies that collide, and these are put where walking says.
        Vector3 feet = next.Kind is WalkKind.Straight or WalkKind.Stay ? walker.Feet : next.Feet;
        doing.Rest = feet == walker.Feet ? Stance.Standing : Stance.Walking;
        Roster.Walk(who, feet, wish.Look is Vector3 look ? Facing.Yaw(look, next.Yaw) : next.Yaw);
        Roster.Enter(who, VillageMap.PlaceAt(feet));
    }

    /// <summary>Somewhere to run to that can be stood on, away from a threat.</summary>
    private Vector3 Refuge(Vector3 from, Vector3 threat)
    {
        for (float far = 9; far > 2; far /= 2)
            for (int way = 0; way < Fleeing.Ways; way++)
            {
                Vector3 refuge = Fleeing.Refuge(from, threat, far, way);
                // Never towards the gate, where people are.
                if (refuge.Z < -10 && ground.Admits(Grid, refuge)) return refuge;
            }
        return from;
    }

    // Swings and shots.

    // The mark is at the player's eyes, so an arrow starts there.
    private static readonly PlayerTuning Eyes = new();
    private static readonly Attack Sword = new("sword", 1.6f, .25f, .35f) { HalfArc = .8f }, Hammer = new("hammer", 1.4f, .35f, .45f), Fists = new("fists", 1.2f, .2f, .3f),
        Teeth = new("teeth", 1.2f, .25f, .75f), Bow = new("bow", 40, .4f, .6f) { Speed = 26, Starts = Eyes.EyeHeight / Eyes.Height };

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        string kind = actor.Get<Trade>().Kind;
        if (deed == "shoot" && kind is not ("player" or "guard")) refusal = "no bow";
        return (deed, kind) switch
        {
            ("shoot", "player" or "guard") => Bow,
            ("strike", "wolf") => Teeth,
            ("strike", "player" or "guard" or "raider") => Sword,
            ("strike", _) => packs.Has(actor.Get<Container>(), "hammer") ? Hammer : Fists,
            _ => null,
        };
    }

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met) => ruleset.Hurts(attack.Name, KindOf(Ledger.OriginOf(met))) is double amount ? new Blow(amount, attack.Name, who) : null;

    public float Clear(string place, Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        float length = way.Length();
        if (length < .0001f) return 1;
        SpatialHit hit = engine.Spatial.CastRay(new SpatialRaycastRequest(session, from, way / length, length, new SpatialQueryFilter(uint.MaxValue, uint.MaxValue), default, default, default));
        return hit.Present ? (float)hit.Distance / length : 1;
    }

    /// <summary>At the controls a blow meets whoever is there but one's own company. Anyone else strikes only those they mean to.</summary>
    public bool Spares(ActorId who, ActorId met) => Sides.Of(who, met) is Attitude feeling && (who == Player ? feeling == Attitude.Friendly : feeling != Attitude.Hostile);

    // Posts.

    public ActorOrigin? StandIn(string post, ActorId missing) => missing == Keeper ? Cousin : null;

    void IPostRules.Changed(string post, ActorId? was, ActorId? now)
    {
        if (!near.Contains(VillageMap.Village)) return;
        if (now == Ledger.Know(Cousin)) Roster.Belong(VillageMap.Village, [new Placing(Cousin, VillageMap.DayOf("cousin", Roster.Now).Spot)]);
        else if (was == Ledger.Know(Cousin)) Roster.Leave(Ledger.Know(Cousin));
    }
}
