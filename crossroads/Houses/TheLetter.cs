using System.Numerics;
using Crossroads.Containers;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Houses;

/// <summary>What a save has of the letter: who has what, which drawers there still are and what lies in them, and what became of it.</summary>
internal sealed record LetterSave(LedgerState<string, string> People, ThingsState Things, IReadOnlyList<History> Histories);

/// <summary>
/// The letter, the drawer in each house that it can lie in, and the two people who can have it. Where it is and what became of it is in its history and nowhere else, so whoever
/// asks later, a quest perhaps, learns which drawer it burned in and when.
/// </summary>
internal sealed class TheLetter : IActorMaker<string, string>, IRosterRules, IHistoryRules, IOwnerRules
{
    internal const string Name = "letter";
    private const string You = "you", Street = "street", Lies = "lies";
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
    private readonly ActorId you, weaver;

    internal TheLetter(LetterSave? saved = null, double now = 0)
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
        histories = new Histories(this, saved?.Histories);
        goods = new Belongings(store, new Ownership(things, ledger, marks, this), marks, _ => Paper, 10, Warn, histories: histories);
        roster = new Roster(store, ledger, this, now);
        Contents = new Contents(things, ledger, roster, goods.Containers, goods);
        (you, weaver) = (ledger.Know(ActorOrigin.Named(You)), ledger.Know(ActorOrigin.Named(Neighbours.Names[1])));
        foreach (ActorId who in (ActorId[])[you, weaver]) roster.Send(who, Whereabouts.At(new(Street, default)));
        for (int i = 0; i < Drawers.Length; i++)
            things.Add(Drawers[i], new(Street, DrawerOf(i)), Box, drawer => drawer.Give(new HoldsThings(Contents)));
        GoOn(now);
        if (saved is not null || !Contents.TryGet(Drawers[0], out HoldsThings? first)) return;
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
    internal History History => histories.Of(Name)!;

    internal LetterIs Is => History.Last switch
    {
        { IsEnd: true, What: Became.Burnt } => LetterIs.Burnt,
        { IsEnd: true } => LetterIs.Broken,
        { In.Person: ActorId who } => who == you ? LetterIs.WithYou : LetterIs.WithANeighbour,
        _ => LetterIs.InItsDrawer,
    };

    /// <summary>Since when that is so.</summary>
    internal double Since => History.Last.At;

    /// <summary>In which house it lies, or lay last.</summary>
    internal int House
    {
        get
        {
            IReadOnlyList<Happened> lines = History.Lines;
            for (int i = lines.Count - 1; i >= 0; i--) if (lines[i].In?.Thing is string drawer) return Array.IndexOf(Drawers, drawer);
            return 0;
        }
    }

    /// <summary>You take it, out of its drawer or from the weaver.</summary>
    /// <param name="moment">When.</param>
    /// <param name="at">Where you are, or null beside its drawer.</param>
    internal bool Take(double moment, Vector3? at = null)
    {
        if (Is is not (LetterIs.InItsDrawer or LetterIs.WithANeighbour)) return false;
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
        return its;
    }

    internal LetterSave Read() => new(ledger.Read(), things.Read(), histories.Read());

    private bool Goes(Party to, Cause why, double moment)
    {
        GoOn(moment);
        Holder has = History.Last.In!.Value;
        return Contents.Do(new Deal(new Goes(has, to, Portion.Everything)) { Cause = why }, out _) is not null;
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

    public string Call(in Holder who) => who.Person is ActorId person ? person == you ? You : $"the {Neighbours.Names[1]}" : $"the drawer upstairs in the {who.Thing!.Split(' ')[0]} house";
    /// <summary>The drawer says it all.</summary>
    public string? Call(in Spot at) => null;
    public void Warn(string what) => throw new InvalidOperationException(what);
}
