using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace RustyWorlds.Places;

/// <summary>
/// Which ground is loaded, and where it lies in the scene. Nothing else knows that: a game's <see cref="IRosterRules"/> hands on
/// <see cref="GroundAt"/> and <see cref="SceneOffset"/> from here.
/// <para>A place has coordinates of its own, which never change. What the Engine is given is in the scene's, which begin
/// wherever its origin is now, and <see cref="SceneOrigin"/> moves that. Several grounds can be loaded at once, and so can several
/// stretches of one, such as the land around the player and that at the end of a journey.</para>
/// </summary>
/// <param name="atlas">The game's places.</param>
/// <param name="origins">The Engine's service for a session's origin. Nobody but a <see cref="SceneOrigin"/> moves one.</param>
public sealed class Grounds(Atlas atlas, IWorldOriginService origins)
{
    private readonly Dictionary<Place, Lying> loaded = [];
    private readonly Dictionary<SpatialSession, Beginning> beginnings = [];
    private uint given;

    /// <summary>Where the coordinates of a session begin now, in whole metres of its world.</summary>
    private sealed class Beginning
    {
        internal long X, Y, Z;
        internal int Grounds;
    }

    /// <summary>Where a loaded ground begins in its session's world, in whole metres, and what of it is loaded.</summary>
    private sealed class Lying(SpatialSession session, Beginning beginning, Vector3 at)
    {
        internal readonly SpatialSession Session = session;
        internal readonly Beginning Beginning = beginning;
        internal readonly Vector3 At = at;
        internal readonly List<Stretch> Stretches = [];
    }

    internal IWorldOriginService Origins => origins;

    /// <summary>
    /// Begins to load a stretch of ground. Until it is told otherwise that is all of it (<see cref="Stretch.Around"/>), and it
    /// isn't ready yet (<see cref="Stretch.Ready"/>). From now on it lies somewhere, so the game can hand the Engine what is there.
    /// </summary>
    /// <param name="ground">The land, or a place apart. A place joined to another comes with the ground it is part of.</param>
    /// <param name="session">The Engine's session it is loaded in. A place apart may have one of its own.</param>
    /// <param name="at">
    /// Where its coordinates begin in that session's world, in whole metres. Grounds that share a session have to lie clear of each
    /// other. None is where it lies already, or else the middle of the world.
    /// </param>
    public Stretch Load(Place ground, SpatialSession session, Vector3? at = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (atlas.Known(ground).Ground != ground) throw new ArgumentException($"'{ground}' is part of the ground of '{ground.Ground}'. Load that.", nameof(ground));
        if (at is Vector3 there && there != Vector3.Round(there)) throw new ArgumentException($"'{ground}' has to lie at whole metres and not at {there}, or whatever stands in it is rounded.", nameof(at));
        if (!loaded.TryGetValue(ground, out Lying? lying))
        {
            if (!beginnings.TryGetValue(session, out Beginning? beginning))
            {
                WorldOriginReadout now = origins.Read(new WorldOriginReadRequest(session));
                beginnings.Add(session, beginning = new Beginning { X = now.CellX, Y = now.CellY, Z = now.CellZ });
            }
            beginning.Grounds++;
            loaded.Add(ground, lying = new Lying(session, beginning, at ?? Vector3.Zero));
        }
        else if (lying.Session != session || at is Vector3 other && other != lying.At)
            throw new ArgumentException($"'{ground}' is loaded already, and lies at {lying.At}. Every stretch of it lies in the same session and at the same point.", nameof(ground));
        Stretch stretch = new(atlas, this, ground);
        lying.Stretches.Add(stretch);
        return stretch;
    }

    /// <summary>
    /// For whatever the game makes in a place and lets go before the ground does, such as the water and furnishings of a cave you
    /// come near. A stretch has some of its own (<see cref="Stretch.Belongings"/>).
    /// </summary>
    public Belongings Furnish() => new(checked(++given));

    /// <summary>Whether you could stand at a spot: its ground is ready, is being loaded, or isn't loaded.</summary>
    public Ground GroundAt(in Spot spot)
    {
        Ground best = Ground.Elsewhere;
        if (!loaded.TryGetValue(atlas.GroundOf(spot.Place, out Vector3 lies), out Lying? lying)) return best;
        foreach (Stretch stretch in lying.Stretches)
        {
            if (!stretch.Covers(spot.Feet, lies)) continue;
            if (stretch.Ready) return Ground.Ready;
            best = Ground.Loading;
        }
        return best;
    }

    /// <summary>What to add to a place's own coordinates to get the scene's. Its ground has to be loaded, ready or not.</summary>
    public Vector3 SceneOffset(string place)
    {
        Lying lying = LyingOf(place, out Vector3 lies);
        return new((float)((double)lying.At.X + lies.X - lying.Beginning.X), (float)((double)lying.At.Y + lies.Y - lying.Beginning.Y), (float)((double)lying.At.Z + lies.Z - lying.Beginning.Z));
    }

    /// <summary>A spot in the scene's coordinates, until its origin moves.</summary>
    public Vector3 InScene(in Spot spot) => spot.Feet + SceneOffset(spot.Place);

    /// <summary>
    /// A spot in the coordinates of its session's world, which stay the same when the origin moves. What the Engine keeps by such
    /// a point, such as land, sea and marks on the ground, follows the origin by itself.
    /// </summary>
    public WorldOriginGlobalPosition InWorld(in Spot spot)
    {
        Vector3 at = LyingOf(spot.Place, out Vector3 lies).At, feet = spot.Feet;
        (float x, float y, float z) = (MathF.Floor(feet.X), MathF.Floor(feet.Y), MathF.Floor(feet.Z));
        return new((long)at.X + (long)lies.X + (long)x, (long)at.Y + (long)lies.Y + (long)y, (long)at.Z + (long)lies.Z + (long)z, feet.X - x, feet.Y - y, feet.Z - z);
    }

    /// <summary>Whether a place is loaded in this session.</summary>
    internal bool LiesIn(string place, SpatialSession session) => loaded.TryGetValue(atlas.GroundOf(place, out _), out Lying? lying) && lying.Session == session;

    internal (long X, long Y, long Z) BeginningOf(SpatialSession session) =>
        beginnings.TryGetValue(session, out Beginning? now) ? (now.X, now.Y, now.Z) : throw new InvalidOperationException("No ground is loaded in this session.");

    internal void Moved(SpatialSession session, in WorldOriginCommitReceipt receipt)
    {
        Beginning beginning = beginnings[session];
        (beginning.X, beginning.Y, beginning.Z) = (receipt.OriginAfterCellX, receipt.OriginAfterCellY, receipt.OriginAfterCellZ);
    }

    /// <summary>Whether a spot is on this stretch of ground, and on no other that is loaded.</summary>
    internal bool OnlyOn(Stretch stretch, in Spot spot)
    {
        if (atlas.GroundOf(spot.Place, out Vector3 lies) != stretch.Ground || !stretch.Covers(spot.Feet, lies)) return false;
        foreach (Stretch other in loaded[stretch.Ground].Stretches)
            if (other != stretch && other.Covers(spot.Feet, lies)) return false;
        return true;
    }

    internal void LetGo(Stretch stretch)
    {
        if (!loaded.TryGetValue(stretch.Ground, out Lying? lying) || !lying.Stretches.Remove(stretch) || lying.Stretches.Count > 0) return;
        loaded.Remove(stretch.Ground);
        // The next one loaded in the session may find it with another origin, or the session itself may be gone.
        if (--lying.Beginning.Grounds == 0) beginnings.Remove(lying.Session);
    }

    private Lying LyingOf(string place, out Vector3 lies) =>
        loaded.TryGetValue(atlas.GroundOf(place, out lies), out Lying? lying) ? lying : throw new InvalidOperationException($"The ground of '{place}' isn't loaded, so it lies nowhere in the scene.");
}
