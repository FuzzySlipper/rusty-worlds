using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Between;

/// <summary>What tries to get from one point to another. Sound isn't among them, because a wall only deadens it: <see cref="Barriers.Heard"/>.</summary>
public enum Reaching
{
    /// <summary>Someone walking, or anything as solid.</summary>
    Body,

    /// <summary>A hand that opens, takes or searches.</summary>
    Hand,

    /// <summary>A blow, or a shot.</summary>
    Blow,

    Spell,
    Look,
}

/// <summary>
/// What gets past the walls and shut doors of one game, and how much they deaden a sound. Left alone, nothing gets past and
/// half of a sound is left.
/// </summary>
public interface IBarrierRules
{
    /// <summary>
    /// Whether this goes on through what it has met, as a look does through a fence or an arrow through a grating. It is asked
    /// at every surface, so twice about a fence that has a front and a back. It isn't asked about a body: a grid has no way
    /// through what is solid, whatever is said here.
    /// </summary>
    /// <param name="what">What tries to get there.</param>
    /// <param name="met">What the Engine's ray met. For a shut door its entity is <see cref="Door.Key"/>.</param>
    bool Lets(Reaching what, in SpatialHit met) => false;

    /// <summary>How much of a sound is left behind everything that stands on the line between where it was made and who hears it, from 0 to 1.</summary>
    /// <param name="first">What it meets first.</param>
    /// <param name="last">What it leaves last, as met from the other end. The same as the first when a single wall or door stands there.</param>
    float Left(in SpatialHit first, in SpatialHit last) => .5f;
}

/// <summary>
/// The one place that says whether something gets from one point to another. Walls, floors and shut doors stand in the way
/// of a body, a hand, a blow, a spell and a look, and deaden a sound. Walking, sight, blows and hands all ask here, so that
/// a new kind of door, or a mended one, is right for all of them at once.
/// </summary>
/// <param name="spatial">The Engine's spatial service.</param>
/// <param name="session">The session whose collision is asked. Every point is in its coordinates.</param>
/// <param name="doors">The game's doors; none, only the scene's collision stands in the way.</param>
/// <param name="rules">What gets past in this game; none, nothing does.</param>
public sealed class Barriers(ISpatialService spatial, SpatialSession session, ShutDoors? doors = null, IBarrierRules? rules = null)
{
    private static readonly Part timedAs = new("what stands between"), light = new("light on a place");

    /// <summary>What is nearer than this to the start is no line, in metres.</summary>
    private const float Nothing = .0001f;

    /// <summary>How far past a surface that lets something by the line goes on, in metres: past a face, and further into what is solid all through.</summary>
    private const float PastFace = .005f, PastSolid = .1f;

    /// <summary>How many surfaces one line goes through before the last one stops it.</summary>
    private const int Most = 32;

    private static readonly SpatialQueryFilter Anything = new(uint.MaxValue, uint.MaxValue);

    /// <summary>How far toward the sun or the moon something can stand in their light, in metres.</summary>
    private const float TowardSun = 60;

    internal ISpatialService Spatial => spatial;
    internal SpatialSession Session => session;
    internal ShutDoors? Doors => doors;

    /// <summary>Changes when a door does.</summary>
    public ulong Revision => doors?.Revision ?? 0;

    /// <summary>Whether something stands in its way on the line between two points.</summary>
    public bool Stops(Reaching what, Vector3 from, Vector3 to)
    {
        Clear(what, from, to, out SpatialHit met);
        return met.Present;
    }

    /// <summary>How far from one point toward another it gets, in metres: all the way when nothing stops it.</summary>
    public float Clear(Reaching what, Vector3 from, Vector3 to) => Clear(what, from, to, out _);

    /// <param name="what">What tries to get there.</param>
    /// <param name="from">Where it starts.</param>
    /// <param name="to">Where it would end.</param>
    /// <param name="met">What stopped it. Not present when nothing did.</param>
    /// <inheritdoc cref="Clear(Reaching, Vector3, Vector3)"/>
    public float Clear(Reaching what, Vector3 from, Vector3 to, out SpatialHit met)
    {
        using Timing timing = timedAs.Time();
        Vector3 way = to - from;
        float length = way.Length(), gone = 0;
        met = default;
        if (length <= Nothing) return length;
        way /= length;
        for (int surface = 1; ; surface++)
        {
            met = Cast(from + way * gone, way, length - gone);
            if (!met.Present) return length;
            float at = gone + (met.StartSolid ? 0 : (float)met.Distance);
            if (rules is null || what == Reaching.Body || surface == Most || !rules.Lets(what, met)) return at;
            gone = met.Kind switch
            {
                SpatialHitKind.Entity => MathF.Max(at, Leaves(met.Entity, from, way, from + way * at)) + PastFace,
                SpatialHitKind.StaticMesh => at + PastFace,
                _ => at + PastSolid,
            };
            if (length - gone <= Nothing)
            {
                met = default;
                return length;
            }
        }
    }

    /// <summary>
    /// How much of a sound made at one point is left at another, from 0 to 1. Walls and shut doors deaden it, and
    /// never silence it unless the game says so. The line is straight: a sound doesn't find its way round a corner yet.
    /// </summary>
    public float Heard(Vector3 from, Vector3 to)
    {
        using Timing timing = timedAs.Time();
        Vector3 way = to - from;
        float length = way.Length();
        if (length <= Nothing) return 1;
        way /= length;
        SpatialHit first = Cast(from, way, length);
        if (!first.Present) return 1;
        SpatialHit last = Cast(to, -way, length);
        return rules?.Left(first, last.Present ? last : first) ?? .5f;
    }

    /// <summary>
    /// How much of these lights falls on each point from every side, as the Engine adds it up: walls and shut doors stop those that ask for shadows. All of
    /// it is one call. What bounces off a wall isn't in it.
    /// </summary>
    /// <param name="at">The points, in the session's coordinates.</param>
    /// <param name="lights">The lights, as they are drawn.</param>
    /// <returns>One for each point, in their order.</returns>
    public ReadOnlyMemory<SpatialLightSample> Lit(ReadOnlyMemory<SpatialLightPoint> at, ReadOnlyMemory<LightDescriptor> lights)
    {
        using Timing timing = light.Time();
        return spatial.SampleLight(new SpatialLightRequest(session, at, lights, doors?.Leaves ?? default, TowardSun));
    }

    private SpatialHit Cast(Vector3 from, Vector3 along, float length) =>
        spatial.CastRay(new SpatialRaycastRequest(session, from, along, length, Anything, doors?.Near(from, from + along * length) ?? default, default, default));

    /// <summary>How far along a line it comes out of a shut door.</summary>
    private float Leaves(ulong door, Vector3 from, Vector3 way, Vector3 met)
    {
        foreach (ref readonly SpatialEntityCollider leaf in doors!.Colliders.Span)
        {
            // One that stands askew is several boxes, and the line has met one of them.
            if (leaf.Entity != door || Vector3.DistanceSquared(met, Vector3.Clamp(met, leaf.Min, leaf.Max)) > Nothing) continue;
            float end = float.MaxValue;
            for (int axis = 0; axis < 3; axis++)
                if (MathF.Abs(way[axis]) > .000001f) end = MathF.Min(end, ((way[axis] > 0 ? leaf.Max : leaf.Min)[axis] - from[axis]) / way[axis]);
            return end;
        }
        return 0;
    }
}
