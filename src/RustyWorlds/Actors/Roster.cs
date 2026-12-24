using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// Who is here: everyone in the places around the player, living or dead, and the only answer to where someone is. A game
/// may ask for comings and goings at any time. They happen in <see cref="Step"/>, between one step of the game and the next,
/// so nobody appears or vanishes while others are being gone through.
/// </summary>
public sealed class Roster
{
    private readonly EntityStore store;
    private readonly Ledger ledger;
    private readonly IRosterRules rules;
    private readonly Dictionary<ActorId, Stay> here = [], visited = [];
    private readonly Dictionary<ActorId, Coming> asked = [];
    private readonly List<Coming> comings = [];
    private readonly Queue<Going> goings = [];
    private readonly List<ActorId> awake = [];

    /// <param name="store">The game's store, with the Engine's transform registered in it.</param>
    /// <param name="ledger">Who everyone is. One roster uses it.</param>
    /// <param name="rules">What the game decides about comings and goings.</param>
    /// <param name="now">The time by the game's clock.</param>
    public Roster(EntityStore store, Ledger ledger, IRosterRules rules, double now = 0)
    {
        if (ledger.Roster is not null) throw new ArgumentException("This ledger has a roster already.", nameof(ledger));
        (this.store, this.ledger, this.rules, Now) = (store, ledger, rules, now);
        ledger.Roster = this;
    }

    public double Now { get; private set; }

    /// <summary>Everyone who takes part in this step, in the order they came. It holds until the next <see cref="Step"/>.</summary>
    public ReadOnlySpan<ActorId> Awake => CollectionsMarshal.AsSpan(awake);

    /// <summary>Everyone here, awake, asleep or dead.</summary>
    public IReadOnlyCollection<ActorId> Here => here.Keys;

    internal bool Empty => here.Count == 0 && visited.Count == 0;

    public Presence PresenceOf(ActorId who) => here.TryGetValue(who, out Stay? stay) ? stay.Presence : Presence.Away;

    /// <summary>The parts of someone here, as they are now. Don't keep them past the step: look them up again.</summary>
    public bool TryGet(ActorId who, [NotNullWhen(true)] out Actor? actor)
    {
        actor = here.TryGetValue(who, out Stay? stay) ? stay.Actor : null;
        return actor is not null;
    }

    /// <summary>
    /// Where someone is. The first of these that applies: whoever they keep company with, whatever directs them, their own
    /// body, the ledger. Null when they are at home and not here, which the game works out, or nowhere at all.
    /// </summary>
    public Spot? Where(ActorId who)
    {
        Whereabouts? written = ledger.Line(who).Where;
        Spot? body = here.TryGetValue(who, out Stay? stay) ? SpotOf(stay) : null;
        switch (written?.Kind)
        {
            case WhereKind.Company:
                Spot? leader = Where(written.With!.Value);
                return leader is null || body?.Place == leader.Value.Place ? body ?? leader : leader;
            case WhereKind.Directed: return rules.Directed(who, written.Why!);
            case WhereKind.Nowhere: return null;
            default: return body ?? written?.Spot;
        }
    }

    /// <summary>Someone here as walking knows them, in the scene's coordinates.</summary>
    public Walker WalkerOf(ActorId who)
    {
        Stay stay = here[who];
        Spot spot = SpotOf(stay);
        return new Walker(who.Value, spot.Feet + rules.SceneOffset(spot.Place), spot.Yaw, SizeOf(stay), stay.Line.Fate != Fate.Alive);
    }

    /// <summary>
    /// These belong in this place, so each of them comes once, along with whoever moved there, was left there or keeps
    /// company with someone there. Anyone the ledger has elsewhere stays there. Asking again does no harm.
    /// <para>Someone last seen away from their usual spot, but in the place they belong to, is there again only if no time has
    /// passed or they can't get up. Otherwise they have gone about their day, and are where it says.</para>
    /// </summary>
    public void Belong(string place, IEnumerable<Placing> people)
    {
        foreach (Placing placing in people)
        {
            Line line = ledger.Line(ledger.Know(placing.Who));
            line.Home = placing.At.Place;
            if (here.ContainsKey(line.Id)) continue;
            bool later = line.WorkedOut < Now;
            // Someone left lying may have got up since, wherever that was.
            if (later && line.Fate == Fate.Down) Visit(line.Id).Dispose();
            if (line.Where is null || later && line.Fate == Fate.Alive && line.Where is { Kind: WhereKind.At, Spot: Spot last } && last.Place == line.Home)
                Ask(line, placing.At, usual: true);
        }
        foreach (Line line in ledger.Lines)
            if (line.Where is { Kind: WhereKind.At, Spot: Spot at } && at.Place == place) Ask(line, at);
        foreach (Line line in ledger.Lines)
            if (line.Where is { Kind: WhereKind.Company, With: ActorId leader } && Expected(leader) is Spot by && by.Place == place) Ask(line, by);
    }

    /// <summary>
    /// Makes someone now, near here, and gives their number at once. They come at the next step after the ground there is
    /// ready, or wait in the ledger if that is nowhere near.
    /// </summary>
    public ActorId Make(ActorOrigin origin, Spot near)
    {
        ActorId id = ledger.MakeNew(origin);
        Line line = ledger.Line(id);
        line.Where = Whereabouts.At(near);
        Ask(line, near);
        return id;
    }

    public void Leave(ActorId who) => Go(who, GoingKind.Leave);

    /// <summary>Everyone in a place leaves it. Those who keep company with someone come again wherever that one is.</summary>
    public void LeaveAll(string place)
    {
        foreach (Coming coming in comings)
            if (coming.At.Place == place) Cancel(coming.Line.Id);
        foreach ((ActorId who, Stay stay) in here)
            if (stay.Place == place) Leave(who);
    }

    public void Sleep(ActorId who) => Go(who, GoingKind.Sleep);

    /// <summary>Has someone here take part again, once the ground beneath them is ready.</summary>
    public void Wake(ActorId who) => Go(who, GoingKind.Wake);

    /// <summary>
    /// Says where someone is from now on: at a spot anywhere, in someone's company, directed by something, out of the story,
    /// or at home again (null). Someone who joins company here stays where they stand.
    /// </summary>
    public void Send(ActorId who, Whereabouts? to)
    {
        Line line = ledger.Line(who);
        Cancel(who);
        if (here.ContainsKey(who) && to?.Kind != WhereKind.Company)
        {
            goings.Enqueue(new Going(who, GoingKind.Send, to));
            return;
        }
        line.Where = to;
        if (to?.Spot is Spot spot) Ask(line, spot);
    }

    /// <summary>
    /// Clears a dead body away. Someone made on the spot is forgotten with it, and someone in particular stays dead.
    /// </summary>
    public void ClearBody(ActorId who)
    {
        if (ledger.FateOf(who) != Fate.Dead) throw new InvalidOperationException($"{who} isn't dead.");
        End(who, GoingKind.Clear);
    }

    /// <summary>Takes someone out of the world for good. It is no death, and nothing that follows a death follows it.</summary>
    public void Remove(ActorId who)
    {
        ledger.Line(who);
        End(who, GoingKind.Remove);
    }

    /// <summary>Gives someone here another body, with their feet where they were.</summary>
    public void Reshape(ActorId who, Body body)
    {
        Stay stay = here[who];
        Spot spot = SpotOf(stay);
        if (stay.Actor.Has<Body>()) stay.Actor.Replace(body);
        else stay.Actor.Add(body);
        Stand(stay, spot);
    }

    /// <summary>
    /// Between two steps of the game: whoever was asked to go goes, and whoever was asked to come and has ground to stand on
    /// comes. The time since the last step is time that everyone awake has lived through.
    /// </summary>
    public void Step(double now)
    {
        Pass(now);
        for (int waiting = goings.Count; waiting > 0; waiting--) Carry(goings.Dequeue());
        for (int i = 0, count = comings.Count; i < count; i++)
            if (!comings[i].Over && Come(comings[i])) Cancel(comings[i].Line.Id);
        comings.RemoveAll(static coming => coming.Over);
    }

    /// <summary>
    /// Time jumps, as when the player sleeps or travels. Everyone here is told, awake or asleep: each is caught up, and then
    /// their mind may say where they would be by now.
    /// </summary>
    public void Jump(double now)
    {
        foreach (ActorId who in awake) here[who].Line.WorkedOut = Now;
        Pass(now);
        foreach (Stay stay in here.Values) CatchUp(stay);
    }

    /// <summary>
    /// Someone's parts for a moment, wherever they are, caught up to now. For someone away they are made without a position,
    /// so no ground has to be loaded, and what changed is kept when the visit ends.
    /// </summary>
    public Visit Visit(ActorId who)
    {
        if (!here.TryGetValue(who, out Stay? stay) && !visited.TryGetValue(who, out stay)) stay = Open(ledger.Line(who));
        stay.Visits++;
        if (stay.Presence != Presence.Awake) WorkOut(stay);
        return new Visit(this, stay);
    }

    internal void End(Stay stay)
    {
        if (--stay.Visits > 0 || !visited.Remove(stay.Line.Id)) return;
        Keep(stay);
        Unmake(stay);
    }

    /// <summary>Someone here has died: they lie where they are, and take no more part.</summary>
    internal void Lie(ActorId who)
    {
        if (here.ContainsKey(who)) goings.Enqueue(new Going(who, GoingKind.Lie));
    }

    internal void KeepEveryone()
    {
        foreach (Stay stay in here.Values) Keep(stay);
    }

    private void Pass(double now)
    {
        if (!(now >= Now)) throw new ArgumentOutOfRangeException(nameof(now), $"Time doesn't run back from {Now} to {now}.");
        Now = now;
    }

    private void Ask(Line line, Spot at, bool usual = false)
    {
        if (line.Fate == Fate.Removed || here.ContainsKey(line.Id) || asked.ContainsKey(line.Id)) return;
        Coming coming = new(line, at, usual);
        asked.Add(line.Id, coming);
        comings.Add(coming);
    }

    private void Cancel(ActorId who)
    {
        if (asked.Remove(who, out Coming? coming)) coming.Over = true;
    }

    private void Go(ActorId who, GoingKind kind)
    {
        Cancel(who);
        if (here.ContainsKey(who)) goings.Enqueue(new Going(who, kind));
    }

    private void End(ActorId who, GoingKind kind)
    {
        Cancel(who);
        if (here.ContainsKey(who)) goings.Enqueue(new Going(who, kind));
        else Finish(ledger.Line(who), kind);
    }

    private void Finish(Line line, GoingKind kind)
    {
        if (line.Origin.Kind == OriginKind.Made)
        {
            ledger.Forget(line.Id);
            return;
        }
        ledger.DropKept(line);
        if (kind == GoingKind.Remove) line.Become(Fate.Removed, Now);
        line.Where = kind == GoingKind.Clear ? Whereabouts.Nowhere("cleared") : null;
        line.WorkedOut = null;
    }

    private void Carry(in Going going)
    {
        if (!here.TryGetValue(going.Who, out Stay? stay)) return;
        switch (going.Kind)
        {
            case GoingKind.Sleep when stay.Presence == Presence.Awake:
                rules.Going(going.Who, stay.Actor, Parting.Asleep);
                Rest(stay);
                break;
            case GoingKind.Lie when stay.Presence == Presence.Awake:
                Rest(stay);
                break;
            case GoingKind.Wake when stay.Presence == Presence.Asleep && stay.Line.Fate != Fate.Dead:
                if (rules.GroundAt(SpotOf(stay)) != Ground.Ready)
                {
                    goings.Enqueue(going);
                    break;
                }
                CatchUp(stay);
                stay.Presence = Presence.Awake;
                awake.Add(going.Who);
                break;
            case GoingKind.Leave:
                Depart(stay, Parting.Left);
                break;
            case GoingKind.Send when going.To is { Spot: Spot spot } && spot.Place == stay.Place:
                stay.Line.Where = going.To;
                if (rules.Room(going.Who, spot, SizeOf(stay)) is Spot stand) Stand(stay, stand);
                break;
            case GoingKind.Send:
                Depart(stay, Parting.Left);
                stay.Line.Where = going.To;
                if (going.To?.Spot is Spot elsewhere) Ask(stay.Line, elsewhere);
                break;
            case GoingKind.Clear or GoingKind.Remove:
                Depart(stay, going.Kind == GoingKind.Clear ? Parting.Cleared : Parting.Removed);
                Finish(stay.Line, going.Kind);
                break;
        }
    }

    /// <summary>Has someone come, or finds that they can't. False while they wait for the ground.</summary>
    private bool Come(Coming coming)
    {
        switch (rules.GroundAt(coming.At))
        {
            case Ground.Loading: return false;
            case Ground.Elsewhere: return true;
        }
        Line line = coming.Line;
        Stay stay = Open(line);
        stay.Visits++;
        double elapsed = WorkOut(stay);
        Spot at = !coming.Usual && WhereBy(stay, coming.At, elapsed) is Spot by && rules.GroundAt(by) == Ground.Ready ? by : coming.At;
        Spot? stand = line.Fate == Fate.Dead ? at : rules.Room(line.Id, at, SizeOf(stay));
        if (stand is null)
        {
            End(stay);
            if (line.Origin.Kind == OriginKind.Made && !line.Came) ledger.Forget(line.Id);
            rules.NoRoom(line.Id);
            return true;
        }
        stay.Visits--;
        visited.Remove(line.Id);
        here.Add(line.Id, stay);
        line.Came = true;
        Stand(stay, stand.Value);
        stay.Presence = line.Fate == Fate.Dead ? Presence.Asleep : Presence.Awake;
        if (stay.Presence == Presence.Awake) awake.Add(line.Id);
        rules.Came(line.Id, stay.Actor);
        return true;
    }

    private void CatchUp(Stay stay)
    {
        Spot spot = SpotOf(stay);
        if (WhereBy(stay, spot, WorkOut(stay)) is not Spot by) return;
        if (rules.GroundAt(by) == Ground.Elsewhere) Send(stay.Line.Id, Whereabouts.At(by));
        else if (by.Place == stay.Place && rules.Room(stay.Line.Id, by, SizeOf(stay)) is Spot stand) Stand(stay, stand);
    }

    /// <summary>Works someone out to now, and answers how long that was.</summary>
    private double WorkOut(Stay stay)
    {
        Line line = stay.Line;
        if (line.WorkedOut is not double since || since >= Now || line.Fate == Fate.Dead) return 0;
        // Written first, so that whatever catching up does to them doesn't catch them up again.
        line.WorkedOut = Now;
        rules.CatchUp(line.Id, stay.Actor, Now - since, Now);
        return Now - since;
    }

    private Spot? WhereBy(Stay stay, in Spot last, double elapsed) =>
        elapsed > 0 && stay.Line.Fate == Fate.Alive && stay.Actor.TryGet(out IMind? mind) ? mind.WhereBy(last, elapsed, Now) : null;

    private Stay Open(Line line)
    {
        if (line.Fate == Fate.Removed) throw new InvalidOperationException($"{line.Id} is gone for good.");
        Stay stay = new(line, new Actor(store, store.Create()));
        try
        {
            ledger.Make(line, stay.Actor);
        }
        catch
        {
            store.Destroy(stay.Actor.Entity);
            throw;
        }
        visited.Add(line.Id, stay);
        return stay;
    }

    private void Depart(Stay stay, Parting parting)
    {
        rules.Going(stay.Line.Id, stay.Actor, parting);
        Keep(stay);
        here.Remove(stay.Line.Id);
        awake.Remove(stay.Line.Id);
        Unmake(stay);
    }

    private void Rest(Stay stay)
    {
        stay.Line.WorkedOut = Now;
        stay.Presence = Presence.Asleep;
        awake.Remove(stay.Line.Id);
    }

    /// <summary>Reads out what has changed about someone, and where they are if that is worth a line.</summary>
    private void Keep(Stay stay)
    {
        Line line = stay.Line;
        ledger.Keep(line, stay.Actor);
        if (stay.Presence != Presence.Asleep) line.WorkedOut = Now;
        if (stay.Presence == Presence.Away || line.Where is { Kind: not WhereKind.At }) return;
        Spot at = SpotOf(stay);
        line.Where = line.Marked || at.Place != line.Home ? Whereabouts.At(at) : null;
    }

    private void Unmake(Stay stay)
    {
        // Someone unchanged is worked out afresh next time, in this game as after a save.
        if (!stay.Line.Changed) stay.Line.WorkedOut = null;
        ledger.Unmake(stay.Line, stay.Actor);
        store.Destroy(stay.Actor.Entity);
    }

    private Spot? Expected(ActorId who) => asked.TryGetValue(who, out Coming? coming) ? coming.At : here.TryGetValue(who, out Stay? stay) ? SpotOf(stay) : null;

    private void Stand(Stay stay, in Spot spot)
    {
        stay.Place = spot.Place;
        Vector3 middle = Vector3.Transform(Vector3.UnitY * (BodyOf(stay.Actor)?.Middle ?? 0), spot.Turn);
        store.Set(stay.Actor.Entity, EngineComponentTypes.Transform, new Transform(spot.Feet + rules.SceneOffset(spot.Place) + middle, spot.Turn, Vector3.One));
        rules.Placed(stay.Line.Id, stay.Actor);
    }

    private Spot SpotOf(Stay stay)
    {
        Transform transform = store.Get(stay.Actor.Entity, EngineComponentTypes.Transform);
        return new Spot(stay.Place, Feet(transform, BodyOf(stay.Actor)) - rules.SceneOffset(stay.Place), transform.Rotation);
    }

    private static Body? BodyOf(Actor actor) => actor.TryGet(out Body? body) ? body : null;
    private static BodySize SizeOf(Stay stay) => BodyOf(stay.Actor)?.Size ?? default;
    private static Vector3 Feet(in Transform transform, Body? body) => transform.Translation - Vector3.Transform(Vector3.UnitY * (body?.Middle ?? 0), transform.Rotation);

    /// <summary>Someone whose parts are made: here, or visited for a moment.</summary>
    internal sealed class Stay(Line line, Actor actor)
    {
        internal Line Line { get; } = line;
        internal Actor Actor { get; } = actor;
        internal Presence Presence { get; set; }
        internal string Place { get; set; } = "";
        internal int Visits { get; set; }
    }

    private sealed class Coming(Line line, Spot at, bool usual)
    {
        internal Line Line { get; } = line;
        internal Spot At { get; } = at;

        /// <summary>Whether the game has said that this is where they would be now.</summary>
        internal bool Usual { get; } = usual;
        internal bool Over { get; set; }
    }

    private enum GoingKind { Sleep, Lie, Wake, Leave, Send, Clear, Remove }

    private readonly record struct Going(ActorId Who, GoingKind Kind, Whereabouts? To = null);
}

/// <summary>Someone's parts for a moment. Dispose of it when done, so that what changed about someone away is kept.</summary>
public readonly struct Visit : IDisposable
{
    private readonly Roster roster;
    private readonly Roster.Stay stay;

    internal Visit(Roster roster, Roster.Stay stay) => (this.roster, this.stay) = (roster, stay);

    public Actor Actor => stay.Actor;

    /// <summary>Whether they are really here, with a position, and not only looked up.</summary>
    public bool Here => stay.Presence != Presence.Away;

    public void Dispose() => roster.End(stay);
}
