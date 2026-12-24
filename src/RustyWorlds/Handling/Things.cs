using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>What has become of one thing since its place began, for a save.</summary>
/// <param name="Id">Which one.</param>
/// <param name="Found">Whether it was hidden and has been found.</param>
/// <param name="Gone">Whether it is gone for good.</param>
/// <param name="Parts">Its parts that aren't as they were, by <see cref="IKeeps.Part"/>.</param>
public sealed record ThingState(string Id, bool Found, bool Gone, IReadOnlyDictionary<string, string> Parts);

/// <summary>
/// Everything in a scene that somebody could use and is nobody: a door, a chest, a lever, a bag on the floor. Each has an
/// identity that stays the same all game, stands somewhere, and is made of parts. Whoever wants to know what is near asks by
/// place, so a thousand things far away cost nothing.
/// <para>A thing that is broken, such as one that stands nowhere, is left out with a warning, and the game goes on.</para>
/// </summary>
/// <param name="store">Where the things and their parts are kept. The game's actors may be in it too.</param>
/// <param name="warn">Told once of each thing that is left out, and why.</param>
public sealed class Things(EntityStore store, Action<string> warn) : IUsables
{
    /// <summary>The side of a square of ground, in metres. A look for what is near goes through a few of them.</summary>
    private const float Side = 8;

    private readonly Dictionary<string, One> here = new(StringComparer.Ordinal);
    private readonly Dictionary<(int X, int Z), List<One>> squares = [];
    // What became of things that aren't here now: their place isn't, or they are gone.
    private readonly Dictionary<string, ThingState> kept = new(StringComparer.Ordinal);

    private sealed class One(string id, Actor actor)
    {
        internal string Id => id;
        internal Actor Actor => actor;
        internal bool Found { get; set; }
        internal Placed Placed { get; set; }
        internal (int X, int Z) From { get; set; }
        internal (int X, int Z) To { get; set; }
        internal Usable Usable => new(id, actor, Placed);
    }

    /// <summary>How many things are here, hidden ones too.</summary>
    public int Count => here.Count;

    /// <summary>
    /// Puts a thing here as it is when its place begins. What had become of it before a save, or before its place was left,
    /// is so again. False when it isn't here after all: it was gone already, or it is broken, and then there is a warning.
    /// </summary>
    /// <param name="id">Which one it is: a name that no other thing has or ever will have.</param>
    /// <param name="at">The point it stands at.</param>
    /// <param name="shape">Its boxes about that point.</param>
    /// <param name="make">Gives it its parts (<see cref="Giving.Give"/>).</param>
    /// <param name="turn">How far it is turned, in radians (<see cref="Facing"/>).</param>
    public bool Add(string id, Vector3 at, Shape shape, Action<Actor> make, float turn = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(make);
        ThingState? was = kept.GetValueOrDefault(id);
        if (was?.Gone == true) return false;
        Placed placed = new(at, turn, shape);
        if (here.ContainsKey(id)) return LeaveOut(id, "there is one of that name here already");
        if (!placed.Sound) return LeaveOut(id, $"it stands nowhere: at {at}, turned by {turn}, with {shape.Boxes.Count} boxes");
        One one = new(id, new Actor(store, store.Create())) { Placed = placed };
        try
        {
            make(one.Actor);
            if (was is not null) Restore(one, was);
        }
        catch (Exception wrong)
        {
            store.Destroy(one.Actor.Entity);
            return LeaveOut(id, wrong.Message);
        }
        kept.Remove(id);
        here.Add(id, one);
        Enter(one);
        return true;
    }

    /// <summary>Takes a thing away for good: a bag somebody has picked up. It never comes back, also after a save.</summary>
    public void Remove(string id)
    {
        if (!here.TryGetValue(id, out One? one)) return;
        Drop(one);
        kept[id] = new ThingState(id, Found: false, Gone: true, NoParts);
    }

    /// <summary>Takes a thing away because its place isn't here any more. What became of it is kept until it is put here again.</summary>
    public void Leave(string id)
    {
        if (!here.TryGetValue(id, out One? one)) return;
        ThingState? state = StateOf(one);
        Drop(one);
        if (state is not null) kept[id] = state;
    }

    /// <summary>Puts a thing somewhere else. False, and it stays where it is, when that is nowhere.</summary>
    public bool Move(string id, Vector3 at, float turn = 0)
    {
        if (!here.TryGetValue(id, out One? one)) return false;
        Placed to = one.Placed with { At = at, Turn = turn };
        if (!to.Sound) return false;
        Exit(one);
        one.Placed = to;
        Enter(one);
        return true;
    }

    /// <summary>Everything here has other coordinates now, because the world's origin has moved.</summary>
    public void MoveOrigin(Vector3 by)
    {
        squares.Clear();
        foreach (One one in here.Values)
        {
            one.Placed = one.Placed with { At = one.Placed.At + by };
            Enter(one);
        }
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
                        && Vector3.DistanceSquared(one.Placed.Nearest(at), at) <= reach * reach && !one.Actor.Has<Hidden>()) into.Add(one.Usable);
            }
    }

    /// <summary>Adds everything here for whoever plays in words (<see cref="ISightRules.About"/>), but for what is hidden.</summary>
    public void About(List<Thing> things)
    {
        ArgumentNullException.ThrowIfNull(things);
        foreach (One one in here.Values)
        {
            if (one.Actor.Has<Hidden>()) continue;
            Called called = one.Actor.TryGet(out Called? its) ? its : Nameless;
            Extent bounds = one.Placed.Bounds;
            Vector3 size = bounds.Max - bounds.Min;
            Thing thing = new(one.Id, called.Kind, bounds.Middle with { Y = bounds.Min.Y }, new BodySize(MathF.Max(size.X, size.Z) / 2, size.Y)) { Sort = called.Sort, Stands = one.Placed };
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
    public IReadOnlyList<ThingState> Read() =>
        [.. here.Values.Select(StateOf).OfType<ThingState>().Concat(kept.Values).OrderBy(state => state.Id, StringComparer.Ordinal)];

    /// <summary>Goes on from a save. What is here already changes at once, and the rest when it is put here.</summary>
    public void Restore(IReadOnlyList<ThingState> states)
    {
        ArgumentNullException.ThrowIfNull(states);
        kept.Clear();
        foreach (ThingState state in states)
            if (!here.TryGetValue(state.Id, out One? one)) kept[state.Id] = state;
            else if (state.Gone) Remove(state.Id);
            else Restore(one, state);
    }

    private static void Restore(One one, ThingState state)
    {
        if (state.Found) one.Found = one.Actor.Remove<Hidden>() || one.Found;
        if (!one.Actor.TryGet(out Parts? parts)) return;
        foreach (IKeeps part in parts.Keeps)
            if (state.Parts.TryGetValue(part.Part, out string? was)) part.Restore(was);
    }

    private static ThingState? StateOf(One one)
    {
        Dictionary<string, string>? changed = null;
        if (one.Actor.TryGet(out Parts? parts))
            foreach (IKeeps part in parts.Keeps)
                if (part.Read() is string now) (changed ??= []).Add(part.Part, now);
        return one.Found || changed is not null ? new ThingState(one.Id, one.Found, Gone: false, changed ?? NoParts) : null;
    }

    private static Dictionary<string, string> NoParts { get; } = [];
    private static Called Nameless { get; } = new();

    private bool LeaveOut(string id, string why)
    {
        warn($"The thing '{id}' is left out: {why}.");
        return false;
    }

    private void Drop(One one)
    {
        here.Remove(one.Id);
        Exit(one);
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
