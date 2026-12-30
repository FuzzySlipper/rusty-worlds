using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using Asked = RustyWorlds.Playing.Asked;

namespace RustyWorlds.Tests.Handling;

/// <summary>
/// The smallest game with things in it: someone who plays and others who don't, all of them using what stands about in the
/// same way. The test puts the things there and gives them their parts.
/// </summary>
internal sealed class Cottage : IUseRules, ISightRules
{
    internal const float Seconds = .05f;
    internal static readonly Shape Bag = new(new Extent(new(-.15f, 0, -.15f), new(.15f, .3f, .15f)));
    internal static readonly Shape Box = new(new Extent(new(-.4f, 0, -.3f), new(.4f, .8f, .3f)));

    internal Cottage(Barriers? barriers = null, ClosedWays? ways = null, IOwnerRules? owners = null, bool drops = true, bool counts = false, bool told = true, Func<Cottage, Gear>? gear = null, IReadOnlyList<PackFilter>? filters = null, bool keepsFilter = false, IReadOnlyList<History>? histories = null, bool follows = true)
    {
        Ways = ways ?? new ClosedWays();
        Barriers = barriers ?? Village.Barriers;
        Things = new Things(Village.Store, Village, Warned.Add) { Floor = new WalkGround(Barriers), Makes = (kind, thing) => Made(kind, thing) };
        People = new People(Village.Roster, new BodySize(.9f, .3f), who => Names.GetValueOrDefault(who, $"{who}"));
        Larder = new Larder(this, counts, told, histories, follows);
        if (owners is not null) Ownership = new Ownership(Things, Village.Ledger, Larder.Marks, owners);
        Contents = new Contents(Things, Village.Ledger, Village.Roster, Larder.Containers, Larder) { JoinsWithin = .5f, Ownership = Ownership };
        if (!drops) Contents = new Contents(Things, Village.Ledger, Village.Roster, Larder.Containers, Larder) { Drop = null };
        Doorways = new Doorways(Ways, Things, People, Barriers, Hamlet.Gate);
        Uses = new Uses(Village.Ledger, Village.Roster, Barriers, this, Things, People) { Ownership = Ownership, Play = Play };
        Player = Put("player", default);
        Play.Holds("a screen", () => Held);
        Play.Takes(Verb.AtIt, () => Uses.Busy(Player));
        Pointing = new Pointing(Uses, Player);
        Sight = new Sight(this, new WalkGround(Barriers));
        Actions = new Actions(Sight, LookAt, () => Sight.Look(Gaze, 0));
        Search = new Search(Uses, Contents, Player, Ask) { Gear = gear?.Invoke(this), Filters = filters ?? [], KeepsFilter = keepsFilter };
        Key = new UseKey(Uses, Pointing, Player, Ask) { Search = Search };
        Typed = new UseActions(Actions, Sight, Uses, Key, Player, Search);
    }

    internal Hamlet Village { get; } = new()
    {
        Kinds = new()
        {
            ["player"] = (10, new Body(Hamlet.Person)), ["keeper"] = (10, new Body(Hamlet.Person)), ["wolf"] = (10, new Body(new BodySize(.35f, .8f))), ["bat"] = (2, new Body(new BodySize(.6f, .5f))),
        },
    };

    internal Dictionary<ActorId, string> Names { get; } = [];
    internal Barriers Barriers { get; }
    internal ClosedWays Ways { get; }
    internal Doorways Doorways { get; }
    internal Things Things { get; }
    internal People People { get; }
    internal Uses Uses { get; }

    /// <summary>Whether time passes here, and a screen that holds it as long as it is open.</summary>
    internal PlayTime Play { get; } = new();
    internal bool Held { get; set; }
    internal Larder Larder { get; }
    internal Contents Contents { get; }

    /// <summary>Whose things are, in a cottage where they belong to anyone.</summary>
    internal Ownership? Ownership { get; }

    /// <summary>Whoever looks on when somebody does what is minded.</summary>
    internal Action<Asking, Use, List<ActorId>> LooksOn { get; set; } = (_, _, _) => { };
    internal Search Search { get; }
    internal Gathers? Gathers { get; set; }
    internal ActorId Player { get; }
    internal Pointing Pointing { get; }
    internal UseKey Key { get; }
    internal Sight Sight { get; }
    internal Actions Actions { get; }
    internal UseActions Typed { get; }

    internal Vector3 Eyes => Village.Roster.StandingOf(Player).Feet + Vector3.UnitY * (Hamlet.Person.Height * .92f);
    internal Vector3 Forward { get; set; } = -Vector3.UnitZ;
    internal Gaze Gaze => new(Eyes, Forward);

    /// <summary>What the game was told and warned of, in order, and what it was asked for.</summary>
    internal List<string> Told { get; } = [];
    internal List<Used> All { get; } = [];
    internal Action<Used> Heard { get; set; } = _ => { };
    internal List<string> Warned { get; } = [];
    internal List<Asked> Asks { get; } = [];

    /// <summary>What something is made of that was put down.</summary>
    internal Func<string, Actor, Shape> Made { get; set; } = (kind, thing) =>
    {
        thing.Give(new Loose()).Give(new Called(Sort: kind));
        return Bag;
    };

    internal Func<Asking, Use, string?> FirstOf { get; set; } = (_, _) => null;
    internal Action<Asking, List<Use>> Arranged { get; set; } = (_, _) => { };
    internal Func<Asking, string?> Nothing { get; set; } = _ => null;
    internal Func<Usable, float> OrderOf { get; set; } = _ => 0;
    internal Func<ActorId, bool> AtSomething { get; set; } = _ => false;

    internal ActorId Put(string kind, Vector3 feet, string? name = null)
    {
        ActorId who = Village.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, feet));
        Village.Roster.Step(Village.Roster.Now);
        Names[who] = name ?? kind;
        return who;
    }

    internal Actor Of(ActorId who) => Village.Roster.TryGet(who, out Actor? actor) ? actor : throw new InvalidOperationException($"{who} isn't here.");
    internal Actor Of(string thing) => Things.TryGet(thing, out Actor? actor) ? actor : throw new InvalidOperationException($"'{thing}' isn't here.");

    internal void Walk(ActorId who, Vector3 to)
    {
        Village.Roster.Walk(who, to, 0);
        Village.Roster.Moved(who);
    }

    internal void Add(string id, Vector3 at, params object[] parts) => Add(id, at, Box, 0, parts);
    internal bool Add(string id, Vector3 at, Shape shape, float turn, params object[] parts) => Things.Add(id, new Spot(Hamlet.Gate, at, turn), shape, thing =>
    {
        foreach (object part in parts)
            switch (part)
            {
                case Lid lid: thing.Give(lid); break;
                case Openable one: thing.Give(one); break;
                case ClosesWay one: thing.Give(one); break;
                case KeyLock one: thing.Give(one); break;
                case OpensFrom one: thing.Give(one); break;
                case Bar one: thing.Give(one); break;
                case Breaks one: thing.Give(one); break;
                case Loose one: thing.Give(one); break;
                case Spell one: thing.Give(one); break;
                case Latch its: thing.Give(its); break;
                case Tells tells: thing.Give(tells); break;
                case HoldsThings holds: thing.Give(holds); break;
                case ComesByItself comes: thing.Add(comes); break;
                case Warning warning: thing.Give(warning); break;
                case Switch one: thing.Give(one); break;
                case Called called: thing.Give(called); break;
                case Hidden hidden: thing.Give(hidden); break;
                case Belongs belongs: thing.Give(belongs); break;
                default: throw new InvalidOperationException($"{part.GetType().Name} is no part of anything here");
            }
    });

    /// <summary>The scene's origin moves, and everything has other coordinates.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        Village.Offset += by;
        Things.OriginMoved();
        Uses.MoveOrigin(by);
    }

    internal static Spot Spot(Vector3 feet, float turn) => new(Hamlet.Gate, feet, turn);

    /// <summary>What there is to save of the things here.</summary>
    internal IReadOnlyList<ThingState> Changed => Things.Read().Changed;
    internal void Restore(params IReadOnlyList<ThingState> changed) => Things.Restore(new(0, changed));

    internal void LookAt(Vector3 point)
    {
        Forward = Vector3.Normalize(point - Eyes);
        Pointing.Look(Gaze);
    }

    /// <summary>What the player points at when they look at a point.</summary>
    internal string? At(Vector3 point)
    {
        LookAt(point);
        return Pointing.At?.Id;
    }

    internal Refusal? Ask(Asked asked)
    {
        Asks.Add(asked);
        return Actions.Ask(asked);
    }

    /// <summary>What someone can do with a thing now, in its own words.</summary>
    internal string Offers(ActorId who, string thing)
    {
        List<Use> uses = [];
        if (Uses.TryGet(thing, out Usable usable)) Uses.Of(who, usable, uses);
        return string.Join(", ", uses.Select(use => use.Words));
    }

    internal void Step(int steps = 1)
    {
        for (int i = 0; i < steps; i++)
        {
            Doorways.Step(Seconds);
            Things.Step(Seconds);
            Uses.Step(Seconds);
            Contents.Step();
        }
    }

    public float Reach(ActorId who, Actor actor) => 1.5f;
    public bool IsBusy(ActorId who) => AtSomething(who);
    public string? Unable(in Asking asking, in Use use) => asking.By.Get<Trade>().Name == "wolf" && use.Verb.Name is not "sniff" ? "It takes hands." : null;
    public void Arrange(in Asking asking, List<Use> uses) => Arranged(asking, uses);
    public string? Before(in Asking asking, in Use use) => FirstOf(asking, use);
    public void Notice(in Asking asking, in Use use, List<ActorId> by) => LooksOn(asking, use, by);
    public string? WhyNothing(in Asking asking) => Nothing(asking);
    public float Order(in Usable thing) => OrderOf(thing);
    public void Warn(string what) => Warned.Add(what);

    void IUseRules.Told(in Used used)
    {
        All.Add(used);
        Heard(used);
        Search?.Told(used);
        Gathers?.Told(used);
        Told.Add($"{Names[used.Who]} {used.Verb.Name} {used.Thing}: {used.How}{(used.Why is string why ? $", {why}" : "")}");
    }

    public string Self => "player";
    public void Describe(string id, List<Fact> facts) => Things.Describe(id, facts);
    public void About(List<Thing> things)
    {
        Things.About(things);
        foreach (ActorId who in Village.Roster.Here)
            if (who != Player)
            {
                Standing one = Village.Roster.StandingOf(who);
                things.Add(new Thing(Names[who], ThingKind.Someone, one.Feet, one.Body));
            }
    }
}

/// <summary>A lid that opens and shuts, with a word for each.</summary>
internal sealed class Lid : IOffersUses, IKeeps, IShows
{
    internal static readonly Verb Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it.");

    internal bool Open { get; private set; }
    internal bool Stuck { get; set; }

    /// <summary>How often it was asked what can be done with it.</summary>
    internal int Asked { get; private set; }
    internal Use ToOpen { get; init; } = new(Opens, "Open");

    public IReadOnlyList<Verb> Verbs { get; } = [Opens, Shuts];
    public string Part => "lid";

    public void Offer(in Asking asking, List<Use> uses)
    {
        Asked++;
        uses.Add(Open ? new(Shuts, "Shut") : ToOpen);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        if (Stuck) return "It is stuck.";
        Open = !Open;
        return null;
    }

    public void Show(List<Fact> facts) => facts.Add(new Fact("lid", Open ? "open" : "shut", Open ? "open" : "shut"));
    public string? Read() => Open ? "open" : null;
    public void Restore(string kept) => Open = kept == "open";
}

/// <summary>Magic that holds a thing shut until it wears off: something of a game's own beside what Worlds has.</summary>
internal sealed class Spell : IHoldsShut
{
    internal bool Gone { get; set; }
    public string? WhyShut(in Asking asking) => Gone ? null : "Something you can't see holds it.";
}

/// <summary>A lock. It offers nothing by itself: whoever carries a pick brings the use.</summary>
internal sealed class Latch
{
    internal bool Shut { get; set; } = true;
}

/// <summary>A lockpick in somebody's pocket. With it, picking comes before opening.</summary>
internal sealed class Pick : IBringsUses
{
    internal static readonly Verb Picks = new("pick", "Picks the lock.");
    public IReadOnlyList<Verb> Verbs { get; } = [Picks];

    public void Bring(in Asking asking, List<Use> uses)
    {
        if (asking.Of.Actor.TryGet(out Latch? its) && its.Shut) uses.Insert(0, new(Picks, "Pick the lock") { Takes = 1, Minded = true });
    }

    public string? Do(in Asking asking, Verb verb)
    {
        asking.Of.Actor.Get<Latch>().Shut = false;
        return null;
    }
}

/// <summary>A part that offers whatever the test gives it, and counts how often each was done.</summary>
internal sealed class Tells(params Use[] offered) : IOffersUses
{
    internal List<Use> Offered { get; } = [.. offered];
    internal List<string> Done { get; } = [];
    internal Action<Asking>? Does { get; set; }
    internal bool Fails { get; set; }

    public IReadOnlyList<Verb> Verbs => [.. Offered.Select(use => use.Verb)];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (Fails) throw new InvalidOperationException("the sign has lost its letters");
        foreach (Use use in Offered) uses.Add(use);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        Does?.Invoke(asking);
        Done.Add(verb.Name);
        return null;
    }

    internal static Use One(string verb, string? words = null) => new(new Verb(verb, ""), words ?? verb);
}

/// <summary>Something written on a thing. Whoever hasn't read it yet does so before they use the thing.</summary>
internal sealed class Warning(string words) : IComesFirst
{
    private readonly HashSet<ActorId> read = [];
    public string? Before(in Asking asking, Verb verb) => read.Add(asking.Who) ? words : null;
}
