using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>
/// Lets loose things fall until they lie on the floor or on another thing. Only what isn't settled is asked about: what has
/// just been put somewhere, and what lay on something that has gone or moved.
/// </summary>
internal sealed class Falling(Things things, IRosterRules places, WalkGround floor, Action<string> warn)
{
    /// <summary>How fast it goes, in metres a second for each second, and how fast at most.</summary>
    private const float Pull = 9.8f, Fastest = 30;

    /// <summary>How far a thing may be sunk into what it lies on and still be lifted out, how far down there may be something to lie on, and what counts as lying on it.</summary>
    private const float Sunk = .3f, Deepest = 200, Touches = .02f;

    private readonly List<Things.One> falling = [];

    internal WalkGround Floor => floor;

    internal void Begin(Things.One one)
    {
        if (one.Falls || !one.Actor.Has<Loose>() || one.Actor.Has<Carryable>()) return;
        (one.Falls, one.Speed, one.Left, one.On) = (true, 0, false, null);
        falling.Add(one);
    }

    internal void Forget(Things.One one) => falling.Remove(one);

    /// <summary>It lies still where it is, on a thing or on the floor.</summary>
    internal void Settle(Things.One one, string? on)
    {
        if (falling.IndexOf(one) is >= 0 and int which) Rest(which, on);
    }

    /// <summary>Something was here and isn't any more. A thing that may have lain on it looks for something else.</summary>
    internal void Disturb(Things.One one, in Extent where)
    {
        if (one.Falls || !one.Actor.Has<Loose>() || one.Actor.Has<Carryable>()) return;
        Extent own = one.Placed.Bounds;
        if (own.Min.Y >= where.Min.Y + Touches && own.Min.Y <= where.Max.Y + Touches && own.Max.X > where.Min.X && own.Min.X < where.Max.X && own.Max.Z > where.Min.Z && own.Min.Z < where.Max.Z) Begin(one);
    }

    internal void Step(float seconds)
    {
        for (int i = 0; i < falling.Count; i++)
        {
            Things.One one = falling[i];
            // It waits where it is until there is a floor to fall to.
            if (places.GroundAt(one.At) != Ground.Ready) continue;
            Extent own = one.Placed.Bounds;
            Vector3 foot = own.Middle with { Y = own.Min.Y };
            if (Under(one, foot, out string? on) is not float under)
            {
                warn($"The thing '{one.Id}' stays where it is: there is nothing under it to fall to.");
                Rest(i--, null);
                continue;
            }
            one.Speed = MathF.Min(Fastest, one.Speed + Pull * seconds);
            float down = foot.Y - under, by = MathF.Min(down, one.Speed * seconds);
            if (by >= down) Rest(i--, on);
            if (MathF.Abs(by) > .0005f)
            {
                things.Sink(one, by);
                // What settles where its place has it comes to where it was.
                if (!one.Left && !one.Settles) things.LeaveUnder(one.Id);
                one.Left = true;
            }
            if (one.Falls || !one.Settles) continue;
            (one.Settles, one.Begins) = (false, one.At);
            things.Settled(one);
        }
    }

    private void Rest(int which, string? on)
    {
        Things.One one = falling[which];
        (one.Falls, one.Speed, one.On) = (false, 0, on);
        falling.RemoveAt(which);
    }

    /// <summary>How high the nearest thing under a point is, or the floor, and which thing that is.</summary>
    private float? Under(Things.One one, Vector3 foot, out string? on)
    {
        on = null;
        float? highest = floor.FloorUnder(foot, Sunk, Deepest);
        if (things.About(foot) is List<Things.One> those)
            foreach (Things.One other in those)
            {
                if (ReferenceEquals(one, other)) continue;
                Vector3 inside = other.Placed.In(foot);
                foreach (ref readonly Extent box in other.Placed.Shape.All)
                    if (inside.X > box.Min.X && inside.X < box.Max.X && inside.Z > box.Min.Z && inside.Z < box.Max.Z && box.Max.Y <= inside.Y + Touches
                        && other.Placed.At.Y + box.Max.Y is float top && !(top <= highest)) (highest, on) = (top, other.Id);
            }
        return highest;
    }
}
