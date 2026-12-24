using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>A thing or a person that is here now and could be used.</summary>
/// <param name="Id">Which one it is, as <see cref="Thing.Id"/> has it.</param>
/// <param name="Actor">Its parts. Something made again under the same name has another.</param>
/// <param name="Placed">Where it is.</param>
public readonly record struct Usable(string Id, Actor Actor, Placed Placed)
{
    /// <summary>Who it is, for somebody, and null for a thing.</summary>
    public ActorId? Person { get; init; }
}

/// <summary>Where usable things or people are found. A game has one for its things, and one for its people.</summary>
public interface IUsables
{
    /// <summary>Adds every one within so many metres of a point. Something hidden isn't among them.</summary>
    /// <param name="who">For whom.</param>
    /// <param name="at">About where.</param>
    /// <param name="reach">How far from there, in metres.</param>
    /// <param name="into">What they are added to.</param>
    void Near(ActorId who, Vector3 at, float reach, List<Usable> into);

    /// <summary>One of them as it is now. False when it isn't here or is hidden.</summary>
    bool TryGet(string id, out Usable usable);
}

/// <summary>
/// Everyone a roster has here, as others can use them: talk to them, help them up, search them. Someone down or dead is
/// used where they lie. Whoever is out of sight can't be used.
/// </summary>
/// <param name="roster">Who is here, and where.</param>
/// <param name="lying">The room somebody takes who is down or dead.</param>
/// <param name="idOf">Which one someone is, as the scene's <see cref="Thing.Id"/> has it. It is asked once for each.</param>
public sealed class People(Roster roster, BodySize lying, Func<ActorId, string> idOf) : IUsables
{
    private readonly Nearby near = new();
    private readonly Dictionary<ActorId, string> ids = [];
    private readonly Dictionary<string, ActorId> whos = new(StringComparer.Ordinal);
    private readonly Dictionary<BodySize, Shape> shapes = [];

    public void Near(ActorId who, Vector3 at, float reach, List<Usable> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        Near(roster.StandingOf(who).Place, who, at, reach, into);
    }

    /// <summary>The same for everybody near a point of a place, but for one if it is given.</summary>
    internal void Near(string place, ActorId? but, Vector3 at, float reach, List<Usable> into)
    {
        roster.Near(place, at, reach, near);
        foreach (ref readonly Standing one in near.All)
            if (one.Who != but && roster.TryGet(one.Who, out Actor? actor)) into.Add(Of(one, actor));
    }

    internal Roster Roster => roster;

    public bool TryGet(string id, out Usable usable)
    {
        usable = default;
        if (!TryFind(id, out ActorId who) || !roster.TryGet(who, out Actor? actor) || actor.Has<OutOfSight>()) return false;
        usable = Of(roster.StandingOf(who), actor);
        return true;
    }

    /// <summary>Who goes by this identity, if they are here.</summary>
    public bool TryFind(string id, out ActorId who)
    {
        if (whos.TryGetValue(id, out who)) return true;
        foreach (ActorId one in roster.Here)
            if (IdOf(one) == id)
            {
                who = one;
                return true;
            }
        return false;
    }

    public string IdOf(ActorId who)
    {
        if (ids.TryGetValue(who, out string? id)) return id;
        whos[id = ids[who] = idOf(who)] = who;
        return id;
    }

    /// <summary>A game may give someone a shape as a part, such as one that leaves room between a bat's wings.</summary>
    private Usable Of(in Standing one, Actor actor)
    {
        bool up = one.Fate == Fate.Alive;
        if (!up || !actor.TryGet(out Shape? shape))
        {
            BodySize body = up ? one.Body : lying;
            if (!shapes.TryGetValue(body, out shape)) shapes[body] = shape = Shape.Of(body);
        }
        return new Usable(IdOf(one.Who), actor, new Placed(one.Feet, one.Yaw, shape)) { Person = one.Who };
    }
}
