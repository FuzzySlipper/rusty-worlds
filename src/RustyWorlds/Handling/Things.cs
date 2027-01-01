using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>What has become of one thing since its place began, for a save.</summary>
/// <param name="Id">Which one.</param>
/// <param name="Found">Whether it was hidden and has been found.</param>
/// <param name="Gone">Whether it is gone for good.</param>
/// <param name="Parts">Its parts that aren't as they were, by <see cref="IKeeps.Part"/>.</param>
public sealed record ThingState(string Id, bool Found, bool Gone, IReadOnlyDictionary<string, string> Parts)
{
    /// <summary>Where it is, or null while it is where its place has it.</summary>
    public Spot? At { get; init; }

    /// <summary>What it is, for a thing that no place has and that somebody put down (<see cref="Things.Put"/>).</summary>
    public string? Kind { get; init; }

    /// <summary>
    /// The place that has it, wherever it is now, so that it can be forgotten with that place (<see cref="Things.Forget"/>). Null for
    /// what was put down, and while it was only changed from afar and has never been here.
    /// </summary>
    public string? BeganIn { get; init; }

    /// <summary>Whether it was still on its way down, or what it lay on has gone since.</summary>
    public bool Falls { get; init; }

    /// <summary>The thing it lies on, or null when that is the floor.</summary>
    public string? On { get; init; }
}

/// <summary>What has become of all things, for a save.</summary>
/// <param name="PutDown">How many things were ever put down. None gets the name of one before it.</param>
/// <param name="Changed">Those that aren't as they were when their place began, and whatever was put down.</param>
public sealed record ThingsState(ulong PutDown, IReadOnlyList<ThingState> Changed);

/// <summary>
/// Everything in a scene that somebody could use and is nobody: a door, a chest, a lever, a bag on the floor. Each has an
/// identity that stays the same all game, stands somewhere, and is made of parts. Whoever wants to know what is near asks by
/// place, so a thousand things far away cost nothing.
/// <para>A thing that is broken, such as one that stands nowhere, is left out with a warning, and the game goes on.</para>
/// <para>What its place doesn't have, because somebody put it down there, comes and goes by itself with the ground it lies on.</para>
/// <para>A thing belongs to the innermost place it is in (<see cref="IRosterRules.Innermost"/>). When its ground goes it leaves
/// (<see cref="LeaveAll"/>), and what became of it is remembered until the game has that place forgotten (<see cref="Forget"/>).</para>
/// </summary>
/// <param name="store">Where the things and their parts are kept. The game's actors may be in it too.</param>
/// <param name="places">Where every place lies in the scene, and whether its ground is there.</param>
/// <param name="warn">Told once of each thing that is left out, and why.</param>
public sealed class Things(EntityStore store, IRosterRules places, Action<string> warn) : IUsables
{
    private static readonly Part timedAs = new("things");

    /// <summary>The side of a square of ground, in metres. A look for what is near goes through a few of them.</summary>
    private const float Side = 8;

    /// <summary>How many of the things that were put down are asked about at each step, whether their ground has come or gone.</summary>
    private const int AtAStep = 64;

    private readonly Dictionary<string, One> here = new(StringComparer.Ordinal);
    private readonly Dictionary<(int X, int Z), List<One>> squares = [];
    // What became of things that aren't here now: their place isn't, or they are gone.
    private readonly Dictionary<string, ThingState> kept = new(StringComparer.Ordinal);
    // Whatever was put down, here or not, in that order.
    private readonly List<string> lying = [];
    private readonly HashSet<string> broken = new(StringComparer.Ordinal);
    private ulong putDown;
    private int next;
    private bool askAll;

    internal sealed class One(string id, Actor actor)
    {
        internal string Id => id;
        internal Actor Actor => actor;
        internal string? Kind { get; init; }
        internal string? BeganIn { get; init; }
        internal bool Found { get; set; }

        /// <summary>Where it is, and where its place has it. That is known once it has come to rest there.</summary>
        internal Spot At { get; set; }
        internal Spot Begins { get; set; }
        internal bool Settles { get; set; }

        /// <summary>Whether it looks for something to rest on, and how fast it falls.</summary>
        internal bool Falls { get; set; }
        internal float Speed { get; set; }

        /// <summary>Whether it has left where it lay, and with it whatever lay on it.</summary>
        internal bool Left { get; set; }

        /// <summary>The thing it lies on, if that isn't the floor.</summary>
        internal string? On { get; set; }

        internal Placed Placed { get; set; }
        internal (int X, int Z) From { get; set; }
        internal (int X, int Z) To { get; set; }
        internal Usable Usable => new(id, actor, Placed);
    }

    /// <summary>Changes whenever it may be otherwise what is kept of things that aren't here, but for <see cref="Keep"/>.</summary>
    internal ulong KeptChanges { get; private set; }

    /// <summary>How many things are here, hidden ones too.</summary>
    public int Count => here.Count;

    /// <summary>
    /// Gives a thing that was put down its parts, by its kind, and answers its shape. It is asked whenever such a thing comes,
    /// also after a load. A game in which nothing is put down leaves it out.
    /// </summary>
    public Func<string, Actor, Shape>? Makes { get; init; }

    /// <summary>The floor that loose things fall to (<see cref="Loose"/>). Left out, nothing falls.</summary>
    public WalkGround? Floor { get => falling?.Floor; init => falling = value is null ? null : new Falling(this, places, value, warn); }
    private readonly Falling? falling;

    /// <summary>Optional physical carry owner wired to these things.</summary>
    internal Carrying? Carrying { get; set; }

    /// <summary>Whatever was put down and isn't gone, here or in a place that isn't loaded, what has lain longest first. A game that has a limit on how many takes the first of them away.</summary>
    public IReadOnlyList<string> Lying => lying;

    internal EntityStore Store => store;

    // Who hears that something is gone for good, with whatever is in it. And what a save had that couldn't be loaded, for a game
    // reads its things before there is anybody to hear of it.
    private Histories? histories;
    private List<string>? unread;

    /// <summary>Who hears of it from now on, or null when the game follows nothing.</summary>
    internal void Belongs(Histories? to)
    {
        histories = to;
        foreach (string id in unread ?? []) Ends(id, new(Became.NotLoaded));
        unread = null;
    }

    /// <summary>Whatever takes a thing out of the world says here how that came, before it does.</summary>
    private void Ends(string id, Cause cause) => histories?.Ends(new(id, null), cause);

    /// <summary>
    /// Puts a thing here as it is when its place begins. What had become of it before a save, or before its place was left,
    /// is so again. False when it isn't here after all: it was gone already, or it is broken, and then there is a warning.
    /// </summary>
    /// <param name="id">Which one it is: a name that no other thing has or ever will have.</param>
    /// <param name="at">Where its place has it. A thing stands on its feet, turned about the upright.</param>
    /// <param name="shape">Its boxes about that point.</param>
    /// <param name="make">Gives it its parts (<see cref="Giving.Give"/>).</param>
    public bool Add(string id, in Spot at, Shape shape, Action<Actor> make)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(make);
        if (WasPutDown(id)) return LeaveOut(id, "such a name is for what somebody puts down");
        ThingState? was = kept.GetValueOrDefault(id);
        if (was?.Gone == true) return false;
        Spot begins;
        try
        {
            begins = places.Innermost(at);
        }
        catch (Exception wrong)
        {
            return LeaveOut(id, wrong.Message);
        }
        if (here.TryGetValue(id, out One? there))
            // The place it was moved to had it before the place it is from.
            return there.At.Place == begins.Place ? LeaveOut(id, "there is one of that name here already") : false;
        if (was?.At is Spot moved && moved.Place != begins.Place && places.GroundAt(moved) == Ground.Elsewhere) return false;
        return Come(id, null, begins, was, actor =>
        {
            make(actor);
            return shape;
        });
    }

    /// <summary>
    /// Puts down something that no place has, such as a bag that somebody drops or that a quest leaves for the player. It is
    /// here at once if its ground is, and else as soon as that has come. Returns the name it goes by from now on. It is a new
    /// one, also for something that lay somewhere before.
    /// </summary>
    /// <param name="kind">What it is, by which the game makes it again (<see cref="Makes"/>).</param>
    /// <param name="at">Where. If it is loose it falls from there.</param>
    public string Put(string kind, in Spot at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (Makes is null) throw new InvalidOperationException("Nothing can be put down in a game that doesn't say what it is made of.");
        Spot lies = places.Innermost(at);
        string id = $"{kind}#{++putDown}";
        kept[id] = new ThingState(id, Found: false, Gone: false, NoParts) { At = lies, Kind = kind, Falls = true };
        KeptChanges++;
        lying.Add(id);
        if (places.GroundAt(lies) == Ground.Ready) Come(id);
        return id;
    }

    internal static bool WasPutDown(string id) => id.LastIndexOf('#') is > 0 and int mark && ulong.TryParse(id.AsSpan(mark + 1), out _);

    /// <summary>What was put down is here, now that its ground is.</summary>
    private void Come(string id)
    {
        ThingState was = kept[id];
        if (!Come(id, was.Kind, was.At!.Value, was, actor => Makes!(was.Kind!, actor))) broken.Add(id);
    }

    private bool Come(string id, string? kind, in Spot begins, ThingState? was, Func<Actor, Shape> make)
    {
        // The game may have made places anew since it was put there.
        Spot at = was?.At is Spot there ? places.Innermost(there) : begins;
        Actor actor = new(store, store.Create());
        One one = new(id, actor) { Kind = kind, BeganIn = kind is null ? begins.Place : null, At = at, Begins = begins };
        try
        {
            one.Placed = InScene(at, make(actor)) with { Own = actor.Entity.Value };
            if (!one.Placed.Sound) throw new InvalidOperationException($"it stands nowhere: at {at.Feet} in {at.Place}, turned by {at.Yaw}, with {one.Placed.Shape.Boxes.Count} boxes");
            if (was is not null) Restore(one, was);
        }
        catch (Exception wrong)
        {
            store.Destroy(actor.Entity);
            return LeaveOut(id, wrong.Message);
        }
        kept.Remove(id);
        KeptChanges++;
        here.Add(id, one);
        Enter(one);
        try
        {
            Stood(one);
        }
        catch (Exception wrong)
        {
            Drop(one);
            if (was is not null) kept[id] = was;
            return LeaveOut(id, wrong.Message);
        }
        // Whatever lay still somewhere lies there again, though what it lies on may come only after it.
        if (was?.At is null || was.Falls) falling?.Begin(one);
        if (was is { Falls: true } && one.Actor.Has<Carryable>() && one.Actor.Has<Loose>()) Carrying?.BeginFall(one.Id);
        one.Settles = one.Falls && was?.At is null;
        one.On = was?.On;
        return true;
    }

    private Placed InScene(in Spot at, Shape shape) => new(places.SceneOffset(at.Place) + at.Feet, at.Yaw, shape);

    /// <summary>
    /// One step of whatever isn't settled: what was put down comes with its ground and goes with it, and loose things fall
    /// until they lie on something. Whatever lies still costs next to nothing.
    /// </summary>
    public void Step(float seconds)
    {
        using Timing timing = timedAs.Time();
        // Where one has come there are others.
        askAll = Ask(askAll ? lying.Count : AtAStep);
        falling?.Step(seconds);
    }

    /// <summary>
    /// Whatever was put down where the ground is ready is here now, and not only in the steps to come. The game says so when a
    /// place is ready and has its own things, before anybody arrives: then they find room beside all of it, and see it at once.
    /// </summary>
    public void ComeAll() => Ask(lying.Count);

    /// <summary>Asks the next so many of the things that were put down whether their ground has come or gone. True when one has come.</summary>
    private bool Ask(int many)
    {
        bool came = false;
        for (int left = Math.Min(many, lying.Count); left > 0 && lying.Count > 0; left--)
        {
            next %= lying.Count;
            string id = lying[next++];
            if (here.TryGetValue(id, out One? one))
            {
                if (places.GroundAt(one.At) == Ground.Elsewhere) Leave(id);
            }
            else if (!broken.Contains(id) && places.GroundAt(kept[id].At!.Value) == Ground.Ready)
            {
                Come(id);
                came = true;
            }
        }
        return came;
    }

    /// <summary>
    /// The ground has changed here, as when somebody has dug it away. Whatever lies loose about there looks for something to
    /// rest on. It isn't needed for a thing that goes: what lay on that falls by itself.
    /// </summary>
    /// <param name="where">Where, in the scene's coordinates.</param>
    public void Disturb(in Extent where) => Disturb(where, null);

    /// <param name="where"><inheritdoc cref="Disturb(in Extent)" path="/param[@name='where']"/></param>
    /// <param name="settling">What only settles where its place has it. Whatever lies on it waits for that (<see cref="Settled"/>).</param>
    private void Disturb(in Extent where, One? settling)
    {
        if (settling is null) Carrying?.Disturb(where);
        if (falling is null) return;
        (int X, int Z) from = SquareOf(where.Min), to = SquareOf(where.Max);
        for (int x = from.X; x <= to.X; x++)
            for (int z = from.Z; z <= to.Z; z++)
                if (squares.TryGetValue((x, z), out List<One>? those))
                    foreach (One one in those) if (settling is null || one.On != settling.Id) falling.Disturb(one, where);
    }

    /// <summary>A thing has settled where its place has it. That is where it was when something came to lie on it, unless its floor is another now.</summary>
    internal void Settled(One one)
    {
        for (int x = one.From.X; x <= one.To.X; x++)
            for (int z = one.From.Z; z <= one.To.Z; z++)
                if (squares.TryGetValue((x, z), out List<One>? those))
                    foreach (One other in those) if (other.On == one.Id) falling?.Begin(other);
    }

    /// <summary>Everything whose boxes may be in the same square of ground as a point.</summary>
    internal List<One>? About(Vector3 at) => squares.GetValueOrDefault(SquareOf(at));

    /// <summary>
    /// Takes a thing away for good: a bag somebody has picked up. It doesn't come back, also after a save, unless the place that had
    /// it is forgotten and begins anew (<see cref="Forget"/>). Its place needn't be here.
    /// </summary>
    /// <param name="id">Which.</param>
    /// <param name="cause">How it goes. The history of anything in it that is followed ends with that (<see cref="Histories"/>). Left out, it was cleared away.</param>
    public void Remove(string id, Cause? cause = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        Ends(id, cause ?? new(Became.ClearedAway));
        if (here.TryGetValue(id, out One? one))
        {
            // What it has together with other things goes on without it.
            Dictionary<string, string>? shared = Changed(one, static part => part.KeptWith is not null);
            Drop(one);
            if (one.Kind is null) kept[id] = new ThingState(id, Found: false, Gone: true, shared ?? NoParts) { BeganIn = one.BeganIn };
        }
        else if (WasPutDown(id)) kept.Remove(id);
        // What it shared with others can't be told from the rest now, so all of it is still theirs.
        else kept[id] = new ThingState(id, Found: false, Gone: true, kept.GetValueOrDefault(id)?.Parts ?? NoParts) { BeganIn = kept.GetValueOrDefault(id)?.BeganIn };
        if (WasPutDown(id)) lying.Remove(id);
        Carrying?.Remove(id);
        LeaveUnder(id);
        KeptChanges++;
    }

    /// <summary>
    /// A thing has gone from where it was, and whatever lay on it looks for something else, also what isn't here: that falls
    /// when it comes. A thing that only isn't here for a while hasn't gone from where it was.
    /// </summary>
    internal void LeaveUnder(string id)
    {
        Carrying?.SupportRemoved(id);
        foreach (One one in here.Values) if (one.On == id) falling?.Begin(one);
        List<string>? off = null;
        foreach (ThingState state in kept.Values) if (state.On == id) (off ??= []).Add(state.Id);
        if (off is null) return;
        KeptChanges++;
        foreach (string its in off) kept[its] = kept[its] with { Falls = true, On = null };
        foreach (string its in off) LeaveUnder(its);
    }

    /// <summary>Takes a thing away because its place isn't here any more. What became of it is kept until it is put here again.</summary>
    public void Leave(string id)
    {
        if (!here.TryGetValue(id, out One? one)) return;
        ThingState? state = StateOf(one);
        // What lay on it goes with the same place, and is no reason to fall.
        Drop(one, disturbs: false);
        if (state is not null) kept[id] = state;
        KeptChanges++;
    }

    /// <summary>
    /// The ground of a place is going, and with it that of every place joined to it, so everything there leaves now, whether the
    /// place had it or somebody put it down. What became of it is kept until it is here again.
    /// </summary>
    public void LeaveAll(string place)
    {
        ArgumentException.ThrowIfNullOrEmpty(place);
        LeaveNow(at => places.OnGroundOf(at.Place, place));
    }

    internal void LeaveNow(Func<Spot, bool> goes)
    {
        foreach (One one in here.Values.Where(one => goes(one.At) && !(one.Actor.TryGet(out Carryable? c) && c.IsHeld)).ToArray()) Leave(one.Id);
    }

    /// <summary>
    /// A place begins anew, as when a ruin fills up again. Its things are as they were at first the next time the game puts them
    /// here, whatever was opened, taken or broken, and what somebody put down there is gone.
    /// <para>A thing goes with the place it is from. One that lies in another place now is still that same one, so its own place
    /// goes without it, and one that was brought here from another place stays where it lies.</para>
    /// <para>What was in the bags and chests there is gone too, whoever's it was. A game that still needs any of it looks first
    /// (<see cref="Contents.Find"/>). And what somebody has carried off is there a second time, so this is for a ruin, and not for a
    /// house whose things they may still have.</para>
    /// </summary>
    /// <param name="place">
    /// The place by its very name. One that lies in it is forgotten by itself, and so is each square of a land. Nothing there may
    /// still be here (<see cref="LeaveAll"/>).
    /// </param>
    /// <param name="cause">How that came. The history of anything there that is followed ends with it (<see cref="Histories"/>). Left out, it is gone with its place.</param>
    public void Forget(string place, Cause? cause = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(place);
        foreach (One one in here.Values)
            if (one.At.Place == place) throw new InvalidOperationException($"'{place}' can't begin anew while it is here, and '{one.Id}' in it. Its ground has to go first.");
        ThingState[] forgotten = [.. kept.Values.Where(state => state.Kind is null ? state.BeganIn == place && (state.At is not Spot at || at.Place == place) : state.At!.Value.Place == place)];
        foreach (ThingState state in forgotten) Ends(state.Id, cause ?? new(Became.GoneWithItsPlace));
        foreach (ThingState state in forgotten) kept.Remove(state.Id);
        if (lying.RemoveAll(id => !here.ContainsKey(id) && !kept.ContainsKey(id)) > 0) broken.RemoveWhere(id => !kept.ContainsKey(id));
        // Over the edge of the place something may have lain on what isn't there any more.
        foreach (ThingState state in forgotten) if (state.At is not null) LeaveUnder(state.Id);
        KeptChanges++;
    }

    /// <summary>
    /// Every place that isn't as it was at first, each of them once: something in it has changed, or was put down there. Those that
    /// are here now count as well, as in a save. A game that forgets places after a time needs to know when somebody was last there
    /// only for these.
    /// </summary>
    public IEnumerable<string> Remembered => here.Values.Select(StateOf).OfType<ThingState>().Concat(kept.Values).Select(state => state.At?.Place ?? state.BeganIn).OfType<string>().Distinct();

    /// <summary>What was kept of a part can't be read, so it is as it was when its place began.</summary>
    internal void Unread(string id, string part, string why) => warn($"The {part} of '{id}' is as it was at first: {why}.");

    internal bool IsHere(string id) => here.ContainsKey(id);

    /// <summary>Every thing that is here, hidden or not, and where the place of one had it when that began.</summary>
    internal IEnumerable<string> Here => here.Keys;
    internal Spot? Began(string id) => here.TryGetValue(id, out One? one) ? one.Begins : null;

    /// <summary>Whether it is gone for good. One of a place's own that nobody has touched isn't known, and isn't gone.</summary>
    internal bool IsGone(string id) => !here.ContainsKey(id) && (kept.TryGetValue(id, out ThingState? state) ? state.Gone : WasPutDown(id));

    /// <summary>What it is, for one that was put down.</summary>
    internal string? KindOf(string id) => here.TryGetValue(id, out One? one) ? one.Kind : kept.GetValueOrDefault(id)?.Kind;

    /// <summary>A point of the scene in the coordinates of a place.</summary>
    internal Spot InPlace(string place, Vector3 at, float yaw) => places.Innermost(new(place, at - places.SceneOffset(place), yaw));

    /// <summary>How a part was left of everything that isn't here now and isn't gone.</summary>
    internal IReadOnlyList<(string Id, string State)> AllKept(string part) =>
        [.. kept.Values.Where(state => !state.Gone && state.Parts.ContainsKey(part)).Select(state => (state.Id, state.Parts[part])).OrderBy(one => one.Id, StringComparer.Ordinal)];

    /// <summary>How a part was left of a thing that isn't here now, or null while it is as it was when its place began.</summary>
    internal string? KeptOf(string id, string part) => kept.GetValueOrDefault(id)?.Parts.GetValueOrDefault(part);

    /// <summary>A part has changed that a thing has together with others, while that thing isn't here.</summary>
    internal void Keep(string id, string part, string? state)
    {
        ThingState was = kept.GetValueOrDefault(id) ?? new(id, Found: false, Gone: false, NoParts);
        Dictionary<string, string> parts = new(was.Parts);
        if (state is null) parts.Remove(part);
        else parts[part] = state;
        if (parts.Count == 0 && was is { Found: false, Gone: false, At: null }) kept.Remove(id);
        else kept[id] = was with { Parts = parts };
    }

    /// <summary>Where a thing is, here or in a place that isn't loaded. Null for one that is gone, or is where its place has it and not here.</summary>
    public Spot? WhereIs(string id) => here.TryGetValue(id, out One? one) ? one.At : kept.TryGetValue(id, out ThingState? state) && !state.Gone ? state.At : null;

    /// <summary>
    /// The things that lie on the ground of this place now, or of one joined to it, and are from somewhere else. The game adds them
    /// along with the place's own (<see cref="Add"/>), and the place each is from leaves it out.
    /// </summary>
    public IEnumerable<string> MovedTo(string place) =>
        [.. kept.Values.Where(state => state is { Kind: null, Gone: false, At: Spot at } && places.OnGroundOf(at.Place, place) && !(state.BeganIn is string own && places.OnGroundOf(own, place))).Select(state => state.Id)];

    /// <summary>
    /// Puts a thing somewhere else, wherever it is now. If the ground there isn't loaded it goes, and is there when that is.
    /// False, and it stays where it is, when that is nowhere or the thing is gone.
    /// </summary>
    public bool Move(string id, in Spot to)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!Shift(id, to)) return false;
        LeaveUnder(id);
        return true;
    }

    private bool Shift(string id, in Spot to)
    {
        if (!float.IsFinite(to.Feet.LengthSquared()) || !float.IsFinite(to.Yaw)) return false;
        Spot at = places.Innermost(to);
        if (!here.TryGetValue(id, out One? one))
        {
            ThingState? state = kept.GetValueOrDefault(id);
            if (state is null ? WasPutDown(id) : state.Gone) return false;
            kept[id] = (state ?? new(id, Found: false, Gone: false, NoParts)) with { At = at, Falls = true, On = null };
            KeptChanges++;
            return true;
        }
        // First of all this, for such ground lies nowhere in the scene.
        if (places.GroundAt(at) == Ground.Elsewhere)
        {
            Extent before = one.Placed.Bounds;
            (one.At, one.Falls, one.Settles, one.On) = (at, true, false, null);
            Leave(id);
            Disturb(before);
            return true;
        }
        Placed placed = InScene(at, one.Placed.Shape) with { Own = one.Placed.Own };
        if (!placed.Sound) return false;
        one.Settles = false;
        Set(one, at, placed);
        falling?.Begin(one);
        return true;
    }

    /// <summary>Puts a thing that is here at another point of the scene, turned as it is. It belongs to the place it is in then.</summary>
    internal bool MoveInScene(string id, Vector3 at) => here.TryGetValue(id, out One? one) && Move(id, one.At with { Feet = at - places.SceneOffset(one.At.Place) });

    /// <summary>Updates a carryable thing's pose directly from <see cref="Carrying"/> without triggering kinematic falling.</summary>
    internal void SyncCarriedPose(string id, in Spot at, bool held, bool settled = true)
    {
        if (!here.TryGetValue(id, out One? one))
        {
            if (kept.TryGetValue(id, out ThingState? state) && !state.Gone)
            {
                kept[id] = state with { At = at, Falls = !held && !settled, On = null };
                KeptChanges++;
            }
            return;
        }
        Spot normalized = places.Innermost(at);
        if (!held && places.GroundAt(normalized) == Ground.Elsewhere)
        {
            (one.At, one.Falls, one.Settles, one.On) = (normalized, !settled, false, null);
            Leave(id);
            return;
        }
        if (places.GroundAt(normalized) != Ground.Ready)
        {
            one.At = normalized;
            one.Falls = !held && !settled;
            return;
        }
        Placed placed = InScene(normalized, one.Placed.Shape) with { Own = one.Placed.Own };
        if (!placed.Sound) return;
        float minY = ShapeMinY(one.Placed.Shape);
        if (MathF.Abs(minY) > 1e-5f)
        {
            Spot adjusted = normalized with { Feet = normalized.Feet - Vector3.UnitY * minY };
            placed = InScene(adjusted, one.Placed.Shape) with { Own = one.Placed.Own };
            normalized = adjusted;
        }
        Extent before = one.Placed.Bounds;
        Exit(one);
        (one.At, one.Placed, one.Falls, one.Settles, one.On) = (normalized, placed, !held && !settled, false, null);
        Enter(one);
        if (!held && before != placed.Bounds) Disturb(before);
    }

    internal static float ShapeMinY(Shape shape)
    {
        float min = float.PositiveInfinity;
        foreach (ref readonly Extent box in shape.All) if (box.Min.Y < min) min = box.Min.Y;
        return float.IsFinite(min) ? min : 0f;
    }

    /// <summary>The place-space foot spot of a thing currently in <see cref="Things"/>, accounting for centered shapes.</summary>
    internal Spot? FootSpotOf(string id)
    {
        if (!here.TryGetValue(id, out One? one)) return WhereIs(id);
        float minY = ShapeMinY(one.Placed.Shape);
        return MathF.Abs(minY) > 1e-5f ? one.At with { Feet = one.At.Feet + Vector3.UnitY * minY } : one.At;
    }

    /// <summary>Lets a thing fall this far, or lifts it out of the floor.</summary>
    internal void Sink(One one, float by)
    {
        Vector3 down = Vector3.UnitY * by;
        Set(one, one.At with { Feet = one.At.Feet - down }, one.Placed with { At = one.Placed.At - down });
    }

    private void Set(One one, in Spot at, in Placed placed)
    {
        Extent before = one.Placed.Bounds;
        Exit(one);
        (one.At, one.Placed) = (places.Innermost(at), placed);
        Enter(one);
        Stood(one);
        Disturb(before, one.Settles ? one : null);
    }

    /// <summary>A thing has another shape where it stands, as a door has that is open.</summary>
    internal void Reshape(string id, Shape shape)
    {
        if (!here.TryGetValue(id, out One? one) || ReferenceEquals(one.Placed.Shape, shape)) return;
        Extent before = one.Placed.Bounds;
        Exit(one);
        one.Placed = one.Placed with { Shape = shape };
        Enter(one);
        Disturb(before);
    }

    /// <summary>
    /// Everything here has other coordinates in the scene now, because its origin has moved. Each is worked out again from
    /// where the thing is in its place, so nothing drifts however often that happens.
    /// </summary>
    public void OriginMoved()
    {
        // What was put down goes by itself, but a ground that has gone since the last step lies nowhere any more.
        foreach (string id in lying)
            if (here.TryGetValue(id, out One? one) && places.GroundAt(one.At) == Ground.Elsewhere) Leave(id);
        squares.Clear();
        foreach (One one in here.Values)
        {
            one.Placed = one.Placed with { At = places.SceneOffset(one.At.Place) + one.At.Feet };
            Enter(one);
        }
        foreach (One one in here.Values) Stood(one);
    }

    /// <summary>Somebody has found a hidden thing. From now on it is like any other. False when it isn't here or wasn't hidden.</summary>
    public bool Find(string id)
    {
        if (!here.TryGetValue(id, out One? one) || !one.Actor.Remove<Hidden>()) return false;
        return one.Found = true;
    }

    /// <summary>A thing's parts, also those of a hidden one, for the game itself. The player isn't told what this answers.</summary>
    public bool TryGet(string id, [NotNullWhen(true)] out Actor? thing)
    {
        thing = here.GetValueOrDefault(id)?.Actor;
        return thing is not null;
    }

    public bool TryGet(string id, out Usable usable)
    {
        usable = here.TryGetValue(id, out One? one) && !one.Actor.Has<Hidden>() ? one.Usable : default;
        return usable.Id is not null;
    }

    public void Near(ActorId who, Vector3 at, float reach, List<Usable> into) => Near(at, reach, into);

    /// <inheritdoc cref="Near(ActorId, Vector3, float, List{Usable})"/>
    public void Near(Vector3 at, float reach, List<Usable> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        (int X, int Z) from = SquareOf(at - new Vector3(reach)), to = SquareOf(at + new Vector3(reach));
        for (int x = from.X; x <= to.X; x++)
            for (int z = from.Z; z <= to.Z; z++)
            {
                if (!squares.TryGetValue((x, z), out List<One>? those)) continue;
                foreach (One one in those)
                    // One that lies in several squares is taken in the first of them that is looked at.
                    if (x == Math.Max(from.X, one.From.X) && z == Math.Max(from.Z, one.From.Z)
                        && Vector3.DistanceSquared(one.Placed.Nearest(at), at) <= reach * reach
                        && !one.Actor.Has<Hidden>()
                        && !(one.Actor.TryGet(out Carryable? carried) && carried.IsHeld)) into.Add(one.Usable);
            }
    }

    /// <summary>
    /// Adds every visible thing here on the observer's live ground. Emits nothing when <paramref name="observer"/> has no
    /// live resident body (for example while travelling on a map), preventing abandoned-body leaks.
    /// </summary>
    /// <param name="things">What it is added to.</param>
    /// <param name="observer">The authoritative location of the observing actor (<see cref="Locations.Of(ActorId)"/>).</param>
    public void About(List<Thing> things, in Location observer)
    {
        ArgumentNullException.ThrowIfNull(things);
        if (!observer.HasLiveBody || observer.Spot is not Spot at) return;
        About(things, at.Place);
    }

    /// <summary>Adds everything here for whoever plays in words (<see cref="ISightRules.About"/>), but for what is hidden.</summary>
    /// <param name="things">What it is added to.</param>
    /// <param name="from">The place the player is in. Nothing is added that is on other ground, such as in the cellar they have just come out of. Left out, all ground is one.</param>
    public void About(List<Thing> things, string? from = null)
    {
        ArgumentNullException.ThrowIfNull(things);
        foreach (One one in here.Values)
        {
            if (one.Actor.Has<Hidden>() || from is not null && one.At.Place != from && !places.Together(one.At.Place, from)) continue;
            Called called = one.Actor.TryGet(out Called? its) ? its : Nameless;
            Extent bounds = one.Placed.Bounds;
            Vector3 size = bounds.Max - bounds.Min;
            Thing thing = new(one.Id, called.Kind, bounds.Middle with { Y = bounds.Min.Y }, new BodySize(MathF.Max(size.X, size.Z) / 2, size.Y)) { Sort = called.Sort, Stands = one.Placed, Place = one.At.Place };
            things.Add(called.Name is string name ? thing with { Name = name } : thing);
        }
    }

    /// <summary>Adds what shows of one thing (<see cref="ISightRules.Describe"/>). Nothing for one that isn't here.</summary>
    public void Describe(string id, List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (!TryGet(id, out Usable usable) || !usable.Actor.TryGet(out Parts? parts)) return;
        foreach (IShows part in parts.Shows) part.Show(facts);
    }

    /// <summary>What has become of the things here and elsewhere, for a save: only of those that aren't as they were when their place began.</summary>
    public ThingsState Read() =>
        new(putDown, [.. here.Values.Select(StateOf).OfType<ThingState>().Concat(kept.Values).OrderBy(state => state.Id, StringComparer.Ordinal)]);

    /// <summary>Goes on from a save. What is here already changes at once, and the rest when it is put here.</summary>
    public void Restore(ThingsState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        foreach (string id in lying) if (here.TryGetValue(id, out One? one)) Drop(one);
        kept.Clear();
        lying.Clear();
        broken.Clear();
        unread = null;
        (putDown, askAll) = (saved.PutDown, true);
        foreach (ThingState state in saved.Changed)
        {
            string? wrong = null;
            if (state.Kind is not null)
            {
                if (state.At is not null) lying.Add(state.Id);
                else
                {
                    if (histories is null) (unread ??= []).Add(state.Id);
                    else Ends(state.Id, new(Became.NotLoaded));
                    LeaveOut(state.Id, "the save doesn't say where it lies");
                    continue;
                }
            }
            else if (here.TryGetValue(state.Id, out One? one))
            {
                if (!state.Gone && (wrong = TryRestore(one, state)) is null)
                {
                    if (state.At is Spot at && Shift(state.Id, at) && !state.Falls) falling?.Settle(one, state.On);
                    continue;
                }
                Drop(one);
            }
            // With what others still have together with it.
            kept[state.Id] = state;
            if (wrong is not null) LeaveOut(state.Id, wrong);
        }
        // In the order in which they were put down, and not by their names.
        lying.Sort(static (one, other) => Number(one).CompareTo(Number(other)));
        KeptChanges++;

        static ulong Number(string id) => WasPutDown(id) ? ulong.Parse(id.AsSpan(id.LastIndexOf('#') + 1), System.Globalization.CultureInfo.InvariantCulture) : 0;
    }

    private static string? TryRestore(One one, ThingState state)
    {
        try
        {
            Restore(one, state);
            return null;
        }
        catch (Exception wrong)
        {
            return wrong.Message;
        }
    }

    private static void Restore(One one, ThingState state)
    {
        if (state.Found) one.Found = one.Actor.Remove<Hidden>() || one.Found;
        if (!one.Actor.TryGet(out Parts? parts)) return;
        foreach (IKeeps part in parts.Keeps)
            if ((part.KeptWith ?? one.Id) == one.Id && state.Parts.TryGetValue(part.Part, out string? was)) part.Restore(was);
    }

    private static ThingState? StateOf(One one)
    {
        Dictionary<string, string>? changed = Changed(one, static _ => true);
        // While it settles where its place has it, it will do so again.
        Spot? at = one.Kind is not null || !one.Settles && one.At != one.Begins ? one.At : null;
        return one.Found || changed is not null || at is not null
            ? new ThingState(one.Id, one.Found, Gone: false, changed ?? NoParts) { At = at, Kind = one.Kind, BeganIn = one.BeganIn, Falls = at is not null && one.Falls, On = at is not null ? one.On : null } : null;
    }

    /// <summary>Its parts that aren't as they were, but for what another thing keeps for it.</summary>
    private static Dictionary<string, string>? Changed(One one, Func<IKeeps, bool> which)
    {
        Dictionary<string, string>? changed = null;
        if (one.Actor.TryGet(out Parts? parts))
            foreach (IKeeps part in parts.Keeps)
                if ((part.KeptWith ?? one.Id) == one.Id && which(part) && part.Read() is string now) (changed ??= []).Add(part.Part, now);
        return changed;
    }

    private static Dictionary<string, string> NoParts { get; } = [];
    private static Called Nameless { get; } = new();

    private bool LeaveOut(string id, string why)
    {
        if (kept.ContainsKey(id)) histories?.NotLoaded(new(id, null));
        warn($"The thing '{id}' is left out: {why}.");
        return false;
    }

    private static void Stood(One one)
    {
        if (!one.Actor.TryGet(out Parts? parts)) return;
        // One of them may give it another shape, and the rest still hear of the one it came with.
        Usable now = one.Usable;
        foreach (IStands part in parts.Stands) part.Stood(now);
    }

    private void Drop(One one, bool disturbs = true)
    {
        here.Remove(one.Id);
        Exit(one);
        falling?.Forget(one);
        if (disturbs) Disturb(one.Placed.Bounds);
        if (one.Actor.TryGet(out Parts? parts)) foreach (IStands part in parts.Stands) part.Gone();
        store.Destroy(one.Actor.Entity);
    }

    private void Enter(One one)
    {
        Extent bounds = one.Placed.Bounds;
        (one.From, one.To) = (SquareOf(bounds.Min), SquareOf(bounds.Max));
        for (int x = one.From.X; x <= one.To.X; x++)
            for (int z = one.From.Z; z <= one.To.Z; z++)
                (CollectionsMarshal.GetValueRefOrAddDefault(squares, (x, z), out _) ??= []).Add(one);
    }

    private void Exit(One one)
    {
        for (int x = one.From.X; x <= one.To.X; x++)
            for (int z = one.From.Z; z <= one.To.Z; z++)
                if (squares.TryGetValue((x, z), out List<One>? those) && those.Remove(one) && those.Count == 0) squares.Remove((x, z));
    }

    private static (int X, int Z) SquareOf(Vector3 at) => ((int)MathF.Floor(at.X / Side), (int)MathF.Floor(at.Z / Side));
}
