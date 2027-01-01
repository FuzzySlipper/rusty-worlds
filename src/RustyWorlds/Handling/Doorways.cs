using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>
/// The part of a thing that lies about loose. It falls until it lies on something (<see cref="Things.Floor"/>). A door that
/// shuts pushes it aside, or is held open by it when it is too heavy for that. Given to a person, it counts once they are down:
/// without it nobody's body gives way to a door.
/// </summary>
public sealed record Loose(bool TooHeavy = false);

/// <summary>What there is where a door would be if it shut.</summary>
public enum InTheWay
{
    Nothing,

    /// <summary>Somebody who will move on.</summary>
    Somebody,

    /// <summary>A body or a thing that stays where it is until somebody takes it away.</summary>
    Something,
}

/// <summary>
/// Moves everything in a scene that opens and shuts, and sees to it that nothing closes on anyone. A scene has one, and
/// steps it once a step before anyone walks.
/// </summary>
/// <param name="ways">The ways that things here close.</param>
/// <param name="things">What may lie in the way.</param>
/// <param name="people">Who may stand or lie in it.</param>
/// <param name="barriers">What a thing that is pushed aside doesn't go through.</param>
/// <param name="place">The place whose people are asked about, with any that lies in one scene with it.</param>
public sealed class Doorways(ClosedWays ways, Things things, People people, Barriers barriers, string place)
{
    private static readonly Part timedAs = new("doors");

    /// <summary>How far from a shut door a thing lies that was pushed aside, in metres.</summary>
    private const float Clear = .02f;

    private readonly List<Openable> moving = [];
    private readonly List<ClosesWay> waiting = [];
    private readonly List<Usable> near = [];

    internal ClosedWays Ways => ways;

    /// <summary>Optional scheduled opening-hours controller stepped alongside doors so opening/closing transitions lock and shut doors automatically.</summary>
    public ScheduledDoors? Schedule { get; set; }

    /// <summary>One step of every door that moves, and of whatever waits to close until somebody has gone.</summary>
    public void Step(float seconds)
    {
        using Timing timing = timedAs.Time();
        Schedule?.Step();
        for (int i = moving.Count - 1; i >= 0; i--)
            if (!moving[i].Step(seconds)) moving.RemoveAt(i);
        for (int i = waiting.Count - 1; i >= 0; i--)
            if (TryClose(waiting[i])) waiting.RemoveAt(i);
    }

    internal void Move(Openable one)
    {
        if (!moving.Contains(one)) moving.Add(one);
    }

    internal void Leave(Openable one) => moving.Remove(one);

    /// <summary>Closes a way that nothing opens, now or as soon as nobody is in it.</summary>
    internal void Close(ClosesWay way)
    {
        if (!way.Shut && !waiting.Contains(way) && !TryClose(way)) waiting.Add(way);
    }

    internal void Forget(ClosesWay way) => waiting.Remove(way);

    internal void Reshape(string id, Shape shape) => things.Reshape(id, shape);

    /// <summary>Closes a way unless somebody or something is in it, and pushes aside what gives.</summary>
    internal bool TryClose(ClosesWay way)
    {
        if (In(way) != InTheWay.Nothing) return false;
        // The list is what was just found there: all that is left of it gives.
        foreach (Usable one in near)
            if (Aside(way.Placed, one) is Vector3 to) Push(one, to);
        way.Set(true);
        return true;
    }

    /// <summary>What there is in a way now. It is asked while somebody points at an open door, so it makes nothing new.</summary>
    internal InTheWay In(ClosesWay way)
    {
        near.Clear();
        Extent bounds = way.Placed.Bounds;
        float reach = Vector3.Distance(bounds.Min, bounds.Max) / 2;
        things.Near(bounds.Middle, reach, near);
        people.Near(place, null, bounds.Middle, reach, near);
        InTheWay found = InTheWay.Nothing;
        for (int i = near.Count - 1; i >= 0; i--)
        {
            Usable one = near[i];
            bool stands = one.Person is ActorId who && people.Roster.StandingOf(who).Fate == Fate.Alive;
            Loose? loose = null;
            if (!stands && !one.Actor.TryGet(out loose) && one.Person is null || !Fills(way.Placed, one))
            {
                near.RemoveAt(i);
                continue;
            }
            if (stands) found = found == InTheWay.Something ? found : InTheWay.Somebody;
            else if (loose is null or { TooHeavy: true } || Aside(way.Placed, one) is null) found = InTheWay.Something;
        }
        return found;
    }

    /// <summary>The round upright room that something takes up.</summary>
    private static (Vector3 Foot, float Radius, float Height) RoomOf(in Usable one)
    {
        Extent bounds = one.Placed.Bounds;
        Vector3 size = bounds.Max - bounds.Min;
        return (bounds.Middle with { Y = bounds.Min.Y }, MathF.Max(size.X, size.Z) / 2, size.Y);
    }

    private static bool Fills(in Placed way, in Usable one)
    {
        (Vector3 foot, float radius, float height) = RoomOf(one);
        Vector3 at = way.In(foot);
        foreach (Extent box in way.Shape.All)
        {
            Vector3 off = (at - Vector3.Clamp(at, box.Min, box.Max)) with { Y = 0 };
            if (off.LengthSquared() < radius * radius && at.Y < box.Max.Y && at.Y + height > box.Min.Y) return true;
        }
        return false;
    }

    /// <summary>How far something has to be moved to lie clear of a way, to the side it is on already if there is room and else to the other. Null when there is none on either.</summary>
    private Vector3? Aside(in Placed way, in Usable one)
    {
        (Vector3 foot, float radius, float height) = RoomOf(one);
        Vector3 at = way.In(foot);
        (Vector3 min, Vector3 max) = (new(float.PositiveInfinity), new(float.NegativeInfinity));
        foreach (Extent box in way.Shape.All) (min, max) = (Vector3.Min(min, box.Min), Vector3.Max(max, box.Max));
        bool alongX = max.X - min.X >= max.Z - min.Z;
        (float low, float high, float across) = alongX ? (min.Z, max.Z, at.Z) : (min.X, max.X, at.X);
        (float back, float on) = (low - radius - Clear - across, high + radius + Clear - across);
        (float first, float second) = MathF.Abs(back) < MathF.Abs(on) ? (back, on) : (on, back);
        return Room(way, first) ?? Room(way, second);

        Vector3? Room(in Placed way, float by)
        {
            Vector3 off = way.Way(alongX ? new(0, 0, by) : new(by, 0, 0)), middle = foot + Vector3.UnitY * (height / 2);
            // All of it has to fit there, and not only its middle.
            return barriers.Stops(Reaching.Body, middle, middle + off * ((MathF.Abs(by) + radius) / MathF.Abs(by))) ? null : off;
        }
    }

    private void Push(in Usable one, Vector3 by)
    {
        if (one.Person is not ActorId who)
        {
            things.MoveInScene(one.Id, one.Placed.At + by);
            return;
        }
        people.Roster.Walk(who, one.Placed.At + by, one.Placed.Turn);
        people.Roster.Moved(who);
    }
}
