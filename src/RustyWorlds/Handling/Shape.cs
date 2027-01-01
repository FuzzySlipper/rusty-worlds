using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>A box, by its lowest and its highest corner.</summary>
public readonly record struct Extent(Vector3 Min, Vector3 Max)
{
    public Vector3 Middle => (Min + Max) / 2;
    internal bool Sound => float.IsFinite(Min.LengthSquared()) && float.IsFinite(Max.LengthSquared()) && Min.X <= Max.X && Min.Y <= Max.Y && Min.Z <= Max.Z;
}

/// <summary>
/// What a thing or a person is pointed at, seen and reached by: one box or several, about the point where it stands and
/// before it is turned. A bat with its wings spread takes one for the body and a thin one for each wing, so that a look goes
/// between them. One shape does for every thing of a kind.
/// </summary>
/// <param name="boxes">The boxes. What sits in a wall reaches out of it a little, on each side that it can be used from.</param>
public sealed class Shape(params Extent[] boxes)
{
    public IReadOnlyList<Extent> Boxes => boxes;

    /// <summary>
    /// Which way it faces, for what can be seen and used from one side alone, such as a board on a wall or a door that is only
    /// painted on one. The wall it hangs on doesn't hide it. Left out, it can be used from all sides.
    /// </summary>
    public Vector3 Facing { get; init; }

    /// <summary>How near someone has to be to use it, in metres from the outside of their body. Left out, as near as the game says.</summary>
    public float? Reach { get; init; }

    /// <summary>The upright box round a body that stands or lies at a point.</summary>
    public static Shape Of(BodySize body) => new(new Extent(new(-body.Radius, 0, -body.Radius), new(body.Radius, body.Height, body.Radius)));

    internal ReadOnlySpan<Extent> All => boxes;

    /// <summary>The same shape somewhere else about the point it stands at, such as a gate that was raised.</summary>
    public Shape Moved(Vector3 by) => new([.. boxes.Select(box => new Extent(box.Min + by, box.Max + by))]) { Facing = Facing, Reach = Reach };

    /// <summary>The same shape swung a quarter of the way round, such as a door that stands open.</summary>
    /// <param name="hinge">What it turns about, from the point it stands at. Its height doesn't matter.</param>
    /// <param name="right">Which way it goes as seen from above: to the right as a clock's hand does, or to the left.</param>
    public Shape Swung(Vector3 hinge, bool right) => new([.. boxes.Select(box =>
    {
        (Vector3 one, Vector3 other) = (Round(box.Min), Round(box.Max));
        return new Extent(Vector3.Min(one, other), Vector3.Max(one, other));

        Vector3 Round(Vector3 point) => right ? new(hinge.X - (point.Z - hinge.Z), point.Y, hinge.Z + point.X - hinge.X) : new(hinge.X + point.Z - hinge.Z, point.Y, hinge.Z - (point.X - hinge.X));
    })]) { Reach = Reach };
}

/// <summary>A shape where it stands now, in the scene's coordinates.</summary>
/// <param name="At">The point it stands at.</param>
/// <param name="Turn">How far it is turned, in radians (<see cref="Facing"/>).</param>
/// <param name="Shape">Its boxes.</param>
public readonly record struct Placed(Vector3 At, float Turn, Shape Shape)
{
    /// <summary>How far before a thing a line to it ends, so that what is solid itself doesn't hide itself, and how far before one that hangs on a wall.</summary>
    private const float Before = .02f, OffTheWall = .1f;

    /// <summary>What the collision calls it, for a thing that closes a way (<see cref="Door.Key"/>). It doesn't stand in its own way.</summary>
    internal ulong Own { get; init; }

    /// <summary>The upright box round all of it.</summary>
    public Extent Bounds
    {
        get
        {
            (Vector3 min, Vector3 max) = (new(float.PositiveInfinity), new(float.NegativeInfinity));
            foreach (ref readonly Extent box in Shape.All)
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector3 point = Out(new((corner & 1) == 0 ? box.Min.X : box.Max.X, box.Min.Y, (corner & 2) == 0 ? box.Min.Z : box.Max.Z));
                    (min, max) = (Vector3.Min(min, point), Vector3.Max(max, point with { Y = At.Y + box.Max.Y }));
                }
            return new Extent(min, max);
        }
    }

    internal bool Sound
    {
        get
        {
            foreach (ref readonly Extent box in Shape.All) if (!box.Sound) return false;
            return Shape.All.Length > 0 && float.IsFinite(At.LengthSquared()) && float.IsFinite(Turn);
        }
    }

    /// <summary>Whether it can be used from here as far as its sides go.</summary>
    public bool Faces(Vector3 from) => Shape.Facing == Vector3.Zero || Vector3.Dot(Way(Shape.Facing), from - Bounds.Middle) > 0;

    /// <summary>Whether somewhere is on this side of the point it stands at, with the side as the thing itself has it before it is turned.</summary>
    public bool IsOn(Vector3 side, Vector3 from) => Vector3.Dot(Way(side), (from - At) with { Y = 0 }) > 0;

    /// <summary>The point of it nearest to another.</summary>
    public Vector3 Nearest(Vector3 to)
    {
        Vector3 inside = In(to), nearest = default;
        float least = float.PositiveInfinity;
        foreach (ref readonly Extent box in Shape.All)
        {
            Vector3 point = Vector3.Clamp(inside, box.Min, box.Max);
            if (Vector3.DistanceSquared(point, inside) is float far && far < least) (nearest, least) = (point, far);
        }
        return Out(nearest);
    }

    /// <summary>How far it is from the outside of a body that stands at a point, whatever the height of either: a hand reaches the floor as well as a shelf.</summary>
    public float From(Vector3 feet, BodySize body)
    {
        Vector3 inside = In(feet);
        float least = float.PositiveInfinity;
        foreach (ref readonly Extent box in Shape.All)
        {
            Vector3 way = Vector3.Clamp(inside, box.Min, box.Max) - inside;
            float across = MathF.Max(0, new Vector2(way.X, way.Z).Length() - body.Radius), above = MathF.Max(0, MathF.Max(box.Min.Y - inside.Y - body.Height, inside.Y - box.Max.Y));
            least = MathF.Min(least, MathF.Sqrt(across * across + above * above));
        }
        return least;
    }

    /// <summary>How far along a line it goes into the first of the boxes, in metres, or null when it goes by.</summary>
    /// <param name="from">Where the line starts.</param>
    /// <param name="way">Which way it goes, one metre long.</param>
    /// <param name="far">How long it is.</param>
    public float? Meets(Vector3 from, Vector3 way, float far)
    {
        (from, way) = (In(from), Turned(way, -Turn));
        float? first = null;
        foreach (ref readonly Extent box in Shape.All)
        {
            float enters = 0, leaves = first ?? far;
            for (int axis = 0; axis < 3 && enters <= leaves; axis++)
            {
                if (MathF.Abs(way[axis]) < .000001f)
                {
                    if (from[axis] < box.Min[axis] || from[axis] > box.Max[axis]) leaves = -1;
                    continue;
                }
                float one = (box.Min[axis] - from[axis]) / way[axis], other = (box.Max[axis] - from[axis]) / way[axis];
                (enters, leaves) = (MathF.Max(enters, MathF.Min(one, other)), MathF.Min(leaves, MathF.Max(one, other)));
            }
            if (enters <= leaves) first = enters;
        }
        return first;
    }

    /// <summary>The point of it nearest to a line that goes by.</summary>
    /// <inheritdoc cref="Meets" path="/param"/>
    public Vector3 NearestTo(Vector3 from, Vector3 way, float far)
    {
        (from, way) = (In(from), Turned(way, -Turn));
        Vector3 nearest = default;
        float least = float.PositiveInfinity;
        foreach (ref readonly Extent box in Shape.All)
        {
            // How far the line is from a box only ever falls and then rises along it.
            (float one, float other) = (0, far);
            for (int i = 0; i < 24; i++)
            {
                (float first, float second) = (one + (other - one) / 3, other - (other - one) / 3);
                if (Off(from + way * first, box) <= Off(from + way * second, box)) other = second;
                else one = first;
            }
            Vector3 point = Vector3.Clamp(from + way * one, box.Min, box.Max);
            if (Off(from + way * one, box) is float off && off < least) (nearest, least) = (point, off);
        }
        return Out(nearest);

        static float Off(Vector3 point, in Extent box) => Vector3.DistanceSquared(point, Vector3.Clamp(point, box.Min, box.Max));
    }

    /// <summary>
    /// Whether anything gets to it from a point: to the nearest point of one of its boxes, to the middle or to the top. A hand
    /// also finds its way to a corner, since only what is near is asked for that. It doesn't stand in its own way, and neither
    /// does the wall it hangs on.
    /// </summary>
    public bool OpenTo(Barriers barriers, Reaching what, Vector3 from) =>
        OpenTo(barriers, what, from, default, default);

    /// <summary>
    /// Whether anything gets to it from a point, ignoring only the specified endpoint collider(s) (such as the
    /// reacher's or target actor's own walking box) while still respecting real walls, shut doors, and other solids.
    /// </summary>
    public bool OpenTo(Barriers barriers, Reaching what, Vector3 from, in EndpointCollider ignoreFrom, in EndpointCollider ignoreTo = default)
    {
        ArgumentNullException.ThrowIfNull(barriers);
        if (!Faces(from)) return false;
        foreach (ref readonly Extent box in Shape.All)
        {
            Vector3 middle = box.Middle;
            if (OpenAt(barriers, what, from, Out(Vector3.Clamp(In(from), box.Min, box.Max)), ignoreFrom, ignoreTo)
                || OpenAt(barriers, what, from, Entered(from, box, middle), ignoreFrom, ignoreTo)
                || OpenAt(barriers, what, from, Entered(from, box, middle with { Y = box.Max.Y - (box.Max.Y - box.Min.Y) * .05f }), ignoreFrom, ignoreTo)) return true;
            if (what != Reaching.Hand) continue;
            Vector3 aside = (box.Max - box.Min) * .45f;
            for (int corner = 0; corner < 4; corner++)
                if (OpenAt(barriers, what, from, Entered(from, box, middle + new Vector3((corner & 1) == 0 ? aside.X : -aside.X, 0, (corner & 2) == 0 ? aside.Z : -aside.Z)), ignoreFrom, ignoreTo)) return true;
        }
        return false;
    }

    /// <summary>Whether anything gets from somewhere to this one point of it.</summary>
    internal bool OpenAt(Barriers barriers, Reaching what, Vector3 from, Vector3 point) =>
        OpenAt(barriers, what, from, point, default, default);

    internal bool OpenAt(Barriers barriers, Reaching what, Vector3 from, Vector3 point, in EndpointCollider ignoreFrom, in EndpointCollider ignoreTo)
    {
        if (Shape.Facing != Vector3.Zero) point += Way(Shape.Facing) * OffTheWall;
        Vector3 way = point - from;
        float far = way.Length();
        if (far <= Before) return true;
        barriers.Clear(what, from, from + way * ((far - Before) / far), ignoreFrom, ignoreTo, out SpatialHit met);
        return !met.Present || Is(met) || ignoreTo.Matches(met);
    }

    /// <summary>Whether what a line has met is this thing itself.</summary>
    internal bool Is(in SpatialHit met) => met.Present && met.Kind == SpatialHitKind.Entity && met.Entity == Own;

    /// <summary>How far before the thing a wall that it hangs on may begin.</summary>
    internal float Slack => Shape.Facing == Vector3.Zero ? Before : OffTheWall;

    /// <summary>Where a line toward a point in a box goes into the box.</summary>
    private Vector3 Entered(Vector3 from, in Extent box, Vector3 toward)
    {
        Vector3 start = In(from), way = toward - start;
        float enters = 0;
        for (int axis = 0; axis < 3; axis++)
            if (MathF.Abs(way[axis]) > .000001f) enters = MathF.Max(enters, ((way[axis] > 0 ? box.Min : box.Max)[axis] - start[axis]) / way[axis]);
        return Out(start + way * MathF.Min(enters, 1));
    }

    internal Vector3 In(Vector3 point) => Turned(point - At, -Turn);
    private Vector3 Out(Vector3 point) => At + Turned(point, Turn);
    internal Vector3 Way(Vector3 way) => Turned(way, Turn);

    /// <summary>A way turned about the upright, as <see cref="Facing"/> counts it: a quarter turn takes -Z to +X.</summary>
    private static Vector3 Turned(Vector3 way, float turn)
    {
        if (turn == 0) return way;
        (float sin, float cos) = MathF.SinCos(turn);
        return new(way.X * cos - way.Z * sin, way.Y, way.X * sin + way.Z * cos);
    }
}
