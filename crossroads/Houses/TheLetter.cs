using System.Numerics;
using Crossroads.Containers;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Crossroads.Houses;

/// <summary>What a save has of the letter: who has what, which drawers there still are and what lies in them, and what became of it.</summary>
/// <param name="Walks">Who is on the way somewhere, where anybody walks.</param>
internal sealed record LetterSave(LedgerState<string, string> People, ThingsState Things, IReadOnlyList<History> Histories, IReadOnlyList<JourneyState>? Walks = null);

/// <summary>Who else there is where the letter has a story: they can have it, walk about with it and die, and it can lie on the ground.</summary>
/// <param name="Places">Everybody but you and the weaver, and where they stand.</param>
/// <param name="From">Who has the letter to begin with.</param>
/// <param name="Walks">What becomes of those who walk.</param>
/// <param name="Roads">A way by its name.</param>
/// <param name="Dies">Told that somebody has died.</param>
/// <param name="Moved">Told whenever the letter has gone from one to another, or is gone altogether.</param>
internal sealed record LetterPeople(IReadOnlyDictionary<string, Spot> Places, string From, IJourneyRules Walks, Func<string, Road> Roads, Action<string> Dies, Action Moved);

/// <summary>
/// The letter, the drawer in each house that it can lie in, and the people who can have it: you and the weaver, and where it has a story whoever else is in that.
/// Where it is and what became of it is in its history and nowhere else, so whoever asks later, a quest perhaps, learns which drawer it burned in and when.
/// </summary>
internal sealed class TheLetter : IActorMaker<string, string>, IRosterRules, IHistoryRules, IOwnerRules, IHarmRules
{
    internal const string Name = "letter";
    internal const string You = "you", Street = "street", Lies = "lies", TheGround = "ground";
    private static readonly string[] Drawers = [.. HouseMap.Houses.Select(house => $"{house.Name} drawer")];
    private static readonly ItemDefinition Paper = new(ItemDefinitionId.Parse(Name), ItemKind.Unique, 1);
    private static readonly BodySize Person = new(.3f, 1.75f);
    private static readonly Shape Box = new(new Extent(new(-.25f, 0, -.25f), new(.25f, .25f, .25f)));

    private readonly EntityStore store = new();
    private readonly Ledger<string, string> ledger;
    private readonly Roster roster;
    private readonly Things things;
    private readonly Belongings goods;
    private readonly Histories histories;
    private readonly Dictionary<string, ActorId> called = [];
    private readonly ActorId you, weaver;
    private readonly LetterPeople? people;
    private readonly Harm harm;

    internal TheLetter(LetterSave? saved = null, double now = 0, LetterPeople? people = null)
    {
        this.people = people;
        store.Register(EngineComponentTypes.Transform);
        things = new Things(store, this, Warn);
        ledger = new Ledger<string, string>(this);
        if (saved is not null)
        {
            ledger.Restore(saved.People);
            things.Restore(saved.Things);
        }
        ItemMarks marks = new();
        histories = new Histories(this, saved?.Histories);
        goods = new Belongings(store, new Ownership(things, ledger, marks, this), marks, _ => Paper, 10, Warn, histories: histories);
        roster = new Roster(store, ledger, this, now);
        Contents = new Contents(things, ledger, roster, goods.Containers, goods);
        (you, weaver) = (ledger.Know(ActorOrigin.Named(You)), ledger.Know(ActorOrigin.Named(Helper.Weaver.Name)));
        foreach (ActorId who in (ActorId[])[you, weaver]) roster.Send(who, Whereabouts.At(new(Street, default)));
        harm = new Harm(ledger, roster, this);
        if (people is not null)
        {
            Walks = new Journeys(ledger, roster, people.Walks);
            foreach ((string name, Spot at) in people.Places)
            {
                ActorId who = ledger.Know(ActorOrigin.Named(name));
                if (ledger.WhereaboutsOf(who)?.Kind != WhereKind.Directed) roster.Send(who, ledger.WhereaboutsOf(who) ?? Whereabouts.At(at));
            }
            Walks.Restore(saved?.Walks ?? [], people.Roads);
            things.Add(TheGround, new(Street, default), Box, lies => lies.Give(new HoldsThings(Contents)));
        }
        for (int i = 0; i < Drawers.Length; i++)
            things.Add(Drawers[i], new(Street, DrawerOf(i)), Box, drawer => drawer.Give(new HoldsThings(Contents)));
        GoOn(now);
        if (saved is not null) return;
        if (people is not null)
        {
            Write(people.From, now);
            return;
        }
        if (!Contents.TryGet(Drawers[0], out HoldsThings? first)) return;
        // It is only there once somebody has asked for it, and that can't be in the middle of a change.
        Container empty = first.Container;
        using (ContainerEdit edit = goods.Containers.Edit())
        {
            goods.Put(edit, empty, Paper, 1);
            edit.Publish();
        }
        Contents.Follow(Name, first.Lots.Single(), new(Lies));
    }

    internal Contents Contents { get; }
    /// <summary>Of the letter that was written last.</summary>
    internal History History => histories.Of(Latest)!;
    internal Journeys? Walks { get; }

    /// <summary>What the letter that was written last is called: the first has the plain name, and another has its number.</summary>
    internal string Latest => histories.All.Count < 2 ? Name : $"{Name} {histories.All.Count}";
    internal History HistoryOf(string letter) => histories.Of(letter)!;

    internal LetterIs Is => History.Last switch
    {
        { IsEnd: true, What: Became.Burnt } => LetterIs.Burnt,
        { IsEnd: true } => LetterIs.Broken,
        { In.Person: ActorId who } => who == you ? LetterIs.WithYou : who == weaver ? LetterIs.WithANeighbour : LetterIs.WithSomebody,
        { In.Thing: TheGround } => LetterIs.OnTheGround,
        _ => LetterIs.InItsDrawer,
    };

    /// <summary>Who has the letter, by name, or null while it lies somewhere or is gone.</summary>
    internal string? With => !History.IsOver && History.Last.In?.Person is ActorId who ? NameOf(who) : null;

    /// <summary>Whether somebody has ever had the letter that was written last.</summary>
    internal bool WasWith(string who) => History.Lines.Any(line => line.In?.Person is ActorId one && NameOf(one) == who);

    /// <summary>Whether it was this one who gave it to whoever has it.</summary>
    internal bool WasGivenBy(string who) => History.Last is { IsEnd: false, By: ActorId by } && NameOf(by) == who && With != who;

    /// <summary>Whether it was in a drawer when that was lost.</summary>
    internal bool WasLostInItsDrawer => History.IsOver && History.Lines.Count > 1 && History.Lines[^2].In?.Thing is not (null or TheGround);

    /// <summary>Where it lies on the ground.</summary>
    internal Vector3 Fell => things.WhereIs(TheGround)!.Value.Feet;

    /// <summary>Since when that is so.</summary>
    internal double Since => History.Last.At;

    /// <summary>In which house it lies, or lay last.</summary>
    internal int House
    {
        get
        {
            IReadOnlyList<Happened> lines = History.Lines;
            for (int i = lines.Count - 1; i >= 0; i--) if (lines[i].In?.Thing is string drawer && drawer != TheGround) return Array.IndexOf(Drawers, drawer);
            return 0;
        }
    }

    /// <summary>You take it, out of its drawer, off the ground or from the weaver.</summary>
    /// <param name="moment">When.</param>
    /// <param name="at">Where you are, or null beside its drawer.</param>
    internal bool Take(double moment, Vector3? at = null)
    {
        if (Is is not (LetterIs.InItsDrawer or LetterIs.WithANeighbour or LetterIs.OnTheGround)) return false;
        roster.Send(you, Whereabouts.At(new(Street, at ?? DrawerOf(House))));
        return Goes(you, new(Became.Taken, you), moment);
    }

    /// <summary>The weaver takes it out of its drawer.</summary>
    internal bool Bring(double moment)
    {
        if (Is != LetterIs.InItsDrawer) return false;
        roster.Send(weaver, Whereabouts.At(new(Street, DrawerOf(House))));
        return Goes(weaver, new(HousesGame.Brought, weaver), moment);
    }

    private static Vector3 DrawerOf(int house) => HouseMap.Middle(house, HouseMap.Drawer.X, HouseMap.Drawer.Y, HouseMap.Drawer.Z);

    /// <summary>The weaver puts it into the drawer of a house, if that is still there.</summary>
    internal bool Hide(int house, double moment) => Is == LetterIs.WithANeighbour && things.TryGet(Drawers[house], out Actor? _) && Goes(Drawers[house], new(HousesGame.Hidden, weaver), moment);

    /// <summary>The drawer of a house is gone, and with it whatever lay in it.</summary>
    /// <returns>Whether the letter did.</returns>
    internal bool Loses(int house, Cause how, double moment)
    {
        bool its = Is == LetterIs.InItsDrawer && House == house;
        GoOn(moment);
        things.Remove(Drawers[house], how);
        if (its) people?.Moved();
        return its;
    }

    // Where it has a story.

    /// <summary>Whoever has it gives it to somebody, or they take it from where it lies.</summary>
    internal bool GoesTo(string who, string how, double moment, string? by = null) => !History.IsOver && With != who && Goes(Called(who), new(how, Called(by ?? who)), moment);

    /// <summary>Somebody puts it into the drawer of a house, if that is still there.</summary>
    internal bool IntoDrawer(int house, string who, double moment) => With == who && things.TryGet(Drawers[house], out Actor? _) && Goes(Drawers[house], new(Became.PutIn, Called(who)), moment);

    /// <summary>What somebody did with the letters there have been, and when, the oldest first.</summary>
    internal IEnumerable<(double At, string What)> DoneBy(string who) => histories.All.SelectMany(static letter => letter.Lines).Where(line => line.By is ActorId by && NameOf(by) == who).Select(static line => (line.At, line.What));

    internal bool HasDrawer(int house) => things.TryGet(Drawers[house], out Actor? _);

    /// <summary>It falls to the ground, or somebody puts it there.</summary>
    internal bool OntoTheGround(Vector3 feet, double moment, string? by = null)
    {
        if (History.IsOver || !things.Move(TheGround, new(Street, feet))) return false;
        return Goes(TheGround, new(Became.PutDown, by is null ? null : Called(by)), moment);
    }

    /// <summary>It is gone for good.</summary>
    internal void Ends(string how, double moment, string? by = null, string? because = null)
    {
        if (History.IsOver) return;
        GoOn(moment);
        Cause cause = new(how, by is null ? null : Called(by), because);
        Holder has = History.Last.In!.Value;
        if (has.Person is ActorId who) Contents.Change(who, Use, cause);
        else Contents.Change(has.Thing!, Use, cause);
        people?.Moved();

        void Use(ContainerEdit edit, Container its)
        {
            foreach (UniqueInventoryItem item in edit.Inventory.View(its.Owner).UniqueItems.ToArray()) if (histories.NameOf(item.Entity) == Latest) edit.UseUnique(its, item.Entity);
        }
    }

    /// <summary>Somebody writes a letter, and has it.</summary>
    internal void Write(string who, double moment)
    {
        GoOn(moment);
        string name = histories.All.Count == 0 ? Name : $"{Name} {histories.All.Count + 1}";
        ActorId its = Called(who);
        using Visit visit = roster.Visit(its);
        HoldsThings pack = Contents.PackOf(visit.Actor)!;
        using (ContainerEdit edit = goods.Containers.Edit())
        {
            goods.Put(edit, pack.Container, Paper, 1);
            edit.Publish();
        }
        Contents.Follow(name, pack.Lots.Single(lot => lot.Unique is EntityId item && histories.NameOf(item) is null), new("written", its));
        people?.Moved();
    }

    internal bool IsUp(string who) => ledger.FateOf(Called(who)) == Fate.Alive;

    /// <summary>Where somebody is, on the way or standing. The dead lie where they fell.</summary>
    internal Spot WhereIs(string who) => roster.Where(Called(who))!.Value;

    /// <summary>Somebody dies, on the way or where they stand.</summary>
    internal void Kill(string who, string why, double moment)
    {
        if (!IsUp(who)) return;
        GoOn(moment);
        harm.KillOnPurpose(Called(who), why);
        foreach (Journey one in Walks!.All.ToArray()) Walks.Look(one);
    }

    /// <summary>Somebody sets out from where they stand, or turns round on the way.</summary>
    internal void SetOut(string who, Road way, double speed, double moment)
    {
        GoOn(moment);
        if (Walks!.TryGet(who, out Journey? before)) Walks.End(before);
        Walks.SetOut(who, way, speed, Called(who));
    }

    internal void StandsAt(string who, in Spot at) => roster.Send(Called(who), Whereabouts.At(at));

    /// <summary>It is so late now.</summary>
    internal void GoesOn(double moment) => GoOn(moment);

    private ActorId Called(string who)
    {
        if (!called.TryGetValue(who, out ActorId id)) called.Add(who, id = ledger.Know(ActorOrigin.Named(who)));
        return id;
    }

    internal string NameOf(ActorId who) => ledger.OriginOf(who).Name;

    TrackId IHarmRules.Health { get; } = TrackId.Parse("health");
    bool IHarmRules.Protects(ActorId who, ActorOrigin origin) => false;
    Fate IHarmRules.WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    void IHarmRules.FateChanged(in FateChange change, Actor actor) => people?.Dies(NameOf(change.Who));

    public Spot? Directed(ActorId who, string director, double moment) => Walks?.Where(who, moment);

    internal LetterSave Read() => new(ledger.Read(), things.Read(), histories.Read(), Walks?.Read());

    private bool Goes(Party to, Cause why, double moment)
    {
        GoOn(moment);
        Holder has = History.Last.In!.Value;
        if (Contents.Do(new Deal(new Goes(has, to, Portion.Everything)) { Cause = why }, out _) is null) return false;
        people?.Moved();
        return true;
    }

    private void GoOn(double moment)
    {
        roster.Step(Math.Max(moment, roster.Now));
        Contents.Step();
    }

    // Who the two are.

    public void Make(ActorId who, Actor actor, ActorOrigin origin, string? kept, string? notes)
    {
        actor.Add(new Body(Person));
        actor.Give(new HoldsThings(Contents, goods.Open(actor.Entity, who, kept ?? ""), who));
    }

    public string? Read(ActorId who, Actor actor, ActorOrigin origin) => Contents.PackOf(actor) is HoldsThings pack && goods.Write(pack.Container) is { Length: > 0 } written ? written : null;

    public void Unmake(ActorId who, Actor actor)
    {
        if (Contents.PackOf(actor) is HoldsThings pack) goods.Close(pack.Container);
    }

    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    // Nobody minds who has it.

    public Owner Around(string thing, in Spot began) => Owner.Nobody;
    public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.Free;
    public bool IsOf(ActorId who, string group) => false;
    public Owner? After(in Owner gone) => null;
    public string Says(in Owner owner) => "";

    // What the history calls them.

    public string Call(in Holder who) => who.Person is ActorId person ? person == you ? You : $"the {NameOf(person)}" : who.Thing == TheGround ? "the ground" : $"the drawer upstairs in the {who.Thing!.Split(' ')[0]} house";
    /// <summary>The drawer says it all.</summary>
    public string? Call(in Spot at) => null;
    public void Warn(string what) => throw new InvalidOperationException(what);
}
