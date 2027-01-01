using System.Diagnostics;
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
/// Identifies a single solid collider in the spatial session that belongs to an endpoint actor or thing
/// (such as a shopkeeper's walking box) so <see cref="Barriers"/> can exclude only that endpoint during
/// <see cref="Reaching.Look"/> or <see cref="Reaching.Hand"/> while still stopping on real walls, shut doors,
/// and other solids.
/// </summary>
public readonly record struct EndpointCollider(SpatialHitKind Kind, ulong Id)
{
    /// <summary>An entity collider (<see cref="SpatialHitKind.Entity"/>) with the given entity id.</summary>
    public static EndpointCollider Entity(ulong entity) => new(SpatialHitKind.Entity, entity);

    /// <summary>A static-mesh collider (<see cref="SpatialHitKind.StaticMesh"/>) with the given instance id.</summary>
    public static EndpointCollider StaticMesh(ulong instance) => new(SpatialHitKind.StaticMesh, instance);

    /// <summary>Whether this reference identifies a collider (non-zero id and entity or static-mesh kind).</summary>
    public bool IsSet => Id != 0 && Kind is SpatialHitKind.Entity or SpatialHitKind.StaticMesh;

    /// <summary>Whether <paramref name="hit"/> belongs to this endpoint collider.</summary>
    public bool Matches(in SpatialHit hit) =>
        hit.Present && IsSet && hit.Kind == Kind && (Kind == SpatialHitKind.Entity ? hit.Entity == Id : hit.Instance == Id);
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
/// <param name="audio">The Engine's sound, which knows the way round corners; none, a sound only goes straight here.</param>
public sealed class Barriers(ISpatialService spatial, SpatialSession session, ShutDoors? doors = null, IBarrierRules? rules = null, IAudioService? audio = null)
{
    private static readonly Part timedAs = new("what stands between"), light = new("light on a place");

    /// <summary>What is nearer than this to the start is no line, in metres.</summary>
    private const float Nothing = .0001f;

    /// <summary>How far past a surface that lets something by the line goes on, in metres: past a face, and further into what is solid all through.</summary>
    private const float PastFace = .005f, PastSolid = .1f, PastSolidExit = .04f;

    /// <summary>How many surfaces one line goes through before the last one stops it, and how many steps a ray may take to exit an ignored solid endpoint box.</summary>
    private const int Most = 32, MostSolidExit = 64;

    private static readonly SpatialQueryFilter Anything = new(uint.MaxValue, uint.MaxValue);

    /// <summary>How far past a door one has to go to be in the air on that side of it, in metres.</summary>
    private const float PastLeaf = .3f;

    /// <summary>How far toward the sun or the moon something can stand in their light, in metres.</summary>
    private const float TowardSun = 60;

    /// <summary>How far the Engine is sure to have the whole air for a sound, in metres.</summary>
    private const float MostAir = 55;

    /// <summary>How long the game stands still for the Engine at most, for one sound.</summary>
    private static readonly TimeSpan LongestStill = TimeSpan.FromSeconds(2);

    // The shut doors that the Engine has been told of, for the way a sound takes.
    private readonly Dictionary<ulong, SpatialBox> told = [];
    private readonly HashSet<ulong> still = [];
    private readonly AudioArrival[] arrivals = new AudioArrival[AudioAcousticsConvenience.MaxArrivalPoints];
    private readonly Vector3[] ready = new Vector3[1];
    private ulong? toldAt;

    internal ISpatialService Spatial => spatial;
    internal SpatialSession Session => session;
    internal ShutDoors? Doors => doors;

    /// <summary>Whether <see cref="Around"/> can find a way.</summary>
    internal bool KnowsWays => audio is not null;

    /// <summary>How long the game has stood still in all, because the Engine didn't have the air for a sound yet (<see cref="Around"/>). It is for whoever works on the game.</summary>
    public TimeSpan StoodStill { get; private set; }

    /// <summary>How often the Engine still didn't have it after two seconds. From then on the same game can come out differently on another machine, so it should stay at none.</summary>
    public int GaveUp { get; private set; }

    /// <summary>Changes when a door does.</summary>
    public ulong Revision => doors?.Revision ?? 0;

    /// <summary>Whether something stands in its way on the line between two points.</summary>
    public bool Stops(Reaching what, Vector3 from, Vector3 to)
    {
        Clear(what, from, to, out SpatialHit met);
        return met.Present;
    }

    /// <summary>
    /// Whether something stands in its way on the line between two points, ignoring only the specified endpoint collider(s)
    /// (for example a keeper's own walking box) for non-<see cref="Reaching.Body"/> queries while still respecting real walls,
    /// shut doors, and any other solid.
    /// </summary>
    public bool Stops(Reaching what, Vector3 from, Vector3 to, in EndpointCollider ignoreFrom, in EndpointCollider ignoreTo = default)
    {
        Clear(what, from, to, ignoreFrom, ignoreTo, out SpatialHit met);
        return met.Present;
    }

    /// <summary>How far from one point toward another it gets, in metres: all the way when nothing stops it.</summary>
    public float Clear(Reaching what, Vector3 from, Vector3 to) => Clear(what, from, to, out _);

    /// <summary>
    /// How far from one point toward another it gets, in metres, ignoring only the specified endpoint collider(s)
    /// for non-<see cref="Reaching.Body"/> queries while still stopping on real walls, shut doors, and other solids.
    /// </summary>
    public float Clear(Reaching what, Vector3 from, Vector3 to, in EndpointCollider ignoreFrom, in EndpointCollider ignoreTo = default) =>
        Clear(what, from, to, ignoreFrom, ignoreTo, out _);

    /// <param name="what">What tries to get there.</param>
    /// <param name="from">Where it starts.</param>
    /// <param name="to">Where it would end.</param>
    /// <param name="met">What stopped it. Not present when nothing did.</param>
    /// <inheritdoc cref="Clear(Reaching, Vector3, Vector3)"/>
    public float Clear(Reaching what, Vector3 from, Vector3 to, out SpatialHit met) =>
        Clear(what, from, to, default, default, out met);

    /// <summary>
    /// How far from one point toward another it gets, in metres, ignoring only the specified endpoint collider(s)
    /// for non-<see cref="Reaching.Body"/> queries while still stopping on real walls, shut doors, and other solids.
    /// </summary>
    /// <param name="what">What tries to get there.</param>
    /// <param name="from">Where it starts.</param>
    /// <param name="to">Where it would end.</param>
    /// <param name="ignoreFrom">Optional collider belonging to the starting endpoint (such as a watcher's own walking box) to exclude for non-body queries.</param>
    /// <param name="ignoreTo">Optional collider belonging to the target endpoint (such as the actor being looked at or reached) to exclude for non-body queries.</param>
    /// <param name="met">What stopped it. Not present when nothing did.</param>
    public float Clear(Reaching what, Vector3 from, Vector3 to, in EndpointCollider ignoreFrom, in EndpointCollider ignoreTo, out SpatialHit met)
    {
        using Timing timing = timedAs.Time();
        Vector3 way = to - from;
        float length = way.Length(), gone = 0;
        met = default;
        if (length <= Nothing) return length;
        way /= length;
        int solidSteps = 0;
        for (int surface = 1; ; )
        {
            met = Cast(from + way * gone, way, length - gone);
            if (!met.Present) return length;
            float at = gone + (met.StartSolid ? 0 : (float)met.Distance);
            bool ignoredEndpoint = what != Reaching.Body && (ignoreFrom.Matches(met) || ignoreTo.Matches(met));
            if (what == Reaching.Body || (!ignoredEndpoint && (rules is null || !rules.Lets(what, met)))) return at;
            if (met.StartSolid && ignoredEndpoint)
            {
                if (++solidSteps > MostSolidExit) return at;
                gone = at + PastSolidExit;
            }
            else
            {
                if (surface >= Most) return at;
                surface++;
                gone = met.Kind switch
                {
                    SpatialHitKind.Entity => MathF.Max(at, Leaves(met.Entity, from, way, from + way * at)) + PastFace,
                    SpatialHitKind.StaticMesh => at + PastFace,
                    _ => at + PastSolid,
                };
            }
            if (length - gone <= Nothing)
            {
                met = default;
                return length;
            }
        }
    }

    /// <summary>
    /// How much of a sound made at one point is left at another, from 0 to 1. Walls and shut doors deaden it, and
    /// never silence it unless the game says so. The line is straight. <see cref="Around"/> goes round corners.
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
    /// How many metres a sound has to go from one point to each of these, round walls and through open doors, as the Engine finds it
    /// (<c>Audio.QueryArrival</c>). Endlessly many when there is no way, or it is further than that, or this has no <c>audio</c>. It is for points that the
    /// sound doesn't reach straight.
    /// <para>The Engine keeps the open air of a scene on a thread of its own, and works it out again where a door has moved. If it isn't done with that, this
    /// waits for it, so that the answer never depends on how fast the machine is. To keep that rare, say ahead where something will sound
    /// (<see cref="Readies"/>) and ask about a third of a second later.</para>
    /// <para>Four points take about half a millisecond among houses, and up to two if somebody can only be reached by a winding way. So ask for a few at a time.
    /// A way of up to 16 m comes out at most 1.6 m too long, a longer one now and then by 5 m or more. One of more than 27 m
    /// only counts where it is louder than through the wall, and none is longer than 55 m.</para>
    /// </summary>
    /// <param name="from">Where the sound is made.</param>
    /// <param name="to">Where it is asked, at any number of points.</param>
    /// <param name="within">How far it may be at most, in metres.</param>
    /// <param name="metres">The answers, one for each point.</param>
    public void Around(Vector3 from, ReadOnlyMemory<Vector3> to, float within, Span<float> metres)
    {
        metres = metres[..to.Length];
        metres.Fill(float.PositiveInfinity);
        if (audio is null || !(within > 0)) return;
        TellDoors();
        if (InALeaf(from) is not Vector3 beside)
        {
            Ask(audio, from, to, within, metres);
            return;
        }
        // A knock at a shut door, or its bolt, sounds on both sides of it.
        Ask(audio, from + beside, to, within, metres);
        Ask(audio, from - beside, to, within, metres);
    }

    /// <summary>Asks how far it is to each point, and notes it where that is less than what is there.</summary>
    private void Ask(IAudioService audio, Vector3 from, ReadOnlyMemory<Vector3> to, float within, Span<float> metres)
    {
        for (int done = 0; done < to.Length; done += AudioAcousticsConvenience.MaxArrivalPoints)
        {
            ReadOnlyMemory<Vector3> some = to[done..Math.Min(to.Length, done + AudioAcousticsConvenience.MaxArrivalPoints)];
            // The Engine names the way round only where it is louder than through the wall. A wall takes half at least, so asked like this every way that is short enough is louder.
            float range = MathF.Min(within * 2, MostAir);
            AudioArrivalResult answer = audio.QueryArrival(session, from, range, some, AudioRolloff.Linear, arrivals.AsMemory(0, some.Length));
            if (answer.Truncated) answer = Await(audio, from, range, some);
            ReadOnlySpan<AudioArrival> found = answer.Arrivals.Span;
            for (int i = 0; i < found.Length; i++)
                if (found[i].Path is AudioArrivalPath.Around or AudioArrivalPath.Open && found[i].PathMetres <= within) metres[done + i] = MathF.Min(metres[done + i], found[i].PathMetres);
        }
    }

    /// <summary>Asks again until the Engine has all of the air that the answer goes by. The game stands still meanwhile: which step it is answered in may not depend on the machine.</summary>
    private AudioArrivalResult Await(IAudioService audio, Vector3 from, float range, ReadOnlyMemory<Vector3> to)
    {
        long began = Stopwatch.GetTimestamp();
        AudioArrivalResult answer;
        do
        {
            Thread.Sleep(1);
            answer = audio.QueryArrival(session, from, range, to, AudioRolloff.Linear, arrivals.AsMemory(0, to.Length));
        }
        while (answer.Truncated && Stopwatch.GetElapsedTime(began) < LongestStill);
        StoodStill += Stopwatch.GetElapsedTime(began);
        if (answer.Truncated) GaveUp++;
        return answer;
    }

    /// <summary>Has the Engine begin with the air round a point, and with the doors that have moved, so that <see cref="Around"/> has nothing to wait for a little later.</summary>
    public void Readies(Vector3 from)
    {
        if (audio is null) return;
        TellDoors();
        ready[0] = from;
        audio.QueryArrival(session, from, MostAir, ready, AudioRolloff.Linear, arrivals.AsMemory(0, 1));
    }

    /// <summary>How far one has to go from a point inside a shut door to be out of it, to one side and as far to the other. Null for a point that is in none.</summary>
    private Vector3? InALeaf(Vector3 at)
    {
        if (doors is null) return null;
        foreach (ref readonly SpatialBox leaf in doors.Leaves.Span)
        {
            Vector3 half = (leaf.Max - leaf.Min) / 2, off = at - (leaf.Min + leaf.Max) / 2;
            (float sin, float cos) = MathF.SinCos(-leaf.Turn);
            if (MathF.Abs(off.Y) > half.Y || MathF.Abs(off.X * cos + off.Z * sin) > half.X || MathF.Abs(off.Z * cos - off.X * sin) > half.Z) continue;
            float thin = 2 * MathF.Min(half.X, MathF.Min(half.Y, half.Z)) + PastLeaf;
            return half.Y <= half.X && half.Y <= half.Z ? new(0, thin, 0) : half.X <= half.Z ? new(cos * thin, 0, sin * thin) : new(-sin * thin, 0, cos * thin);
        }
        return null;
    }

    /// <summary>
    /// Tells the Engine which doors are shut now, for the way a sound takes. <see cref="Around"/> does it by itself. A game that plays its sounds through the
    /// Engine's acoustic space does it once a step as well, so that a door is heard to shut. It costs nothing while none has moved.
    /// </summary>
    public void TellDoors()
    {
        if (doors is null || toldAt == doors.Revision) return;
        toldAt = doors.Revision;
        List<SpatialBox> set = [];
        still.Clear();
        foreach (ref readonly SpatialBox leaf in doors.Leaves.Span)
        {
            still.Add(leaf.Id);
            if (told.TryGetValue(leaf.Id, out SpatialBox was) && was == leaf) continue;
            set.Add(told[leaf.Id] = leaf);
        }
        ulong[] gone = [.. told.Keys.Where(id => !still.Contains(id))];
        foreach (ulong id in gone) told.Remove(id);
        if (set.Count > 0 || gone.Length > 0) spatial.SetSoundSolids(new SoundSolidsRequest(session, set.ToArray(), gone));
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

    /// <summary>
    /// The same, answered into <paramref name="into"/> without new memory while it has room for <paramref name="at"/>.
    /// </summary>
    public ReadOnlyMemory<SpatialLightSample> Lit(ReadOnlyMemory<SpatialLightPoint> at, ReadOnlyMemory<LightDescriptor> lights, Memory<SpatialLightSample> into)
    {
        using Timing timing = light.Time();
        return spatial.SampleLight(new SpatialLightRequest(session, at, lights, doors?.Leaves ?? default, TowardSun), into);
    }

    private SpatialHit Cast(Vector3 from, Vector3 along, float length) =>
        spatial.CastRay(new SpatialRaycastRequest(session, from, along, length, Anything, doors?.Near(from, from + along * length) ?? default, default, default));

    /// <summary>How far along a line it comes out of a shut door.</summary>
    private float Leaves(ulong door, Vector3 from, Vector3 way, Vector3 met)
    {
        if (doors is null) return 0;
        foreach (ref readonly SpatialEntityCollider leaf in doors.Colliders.Span)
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
