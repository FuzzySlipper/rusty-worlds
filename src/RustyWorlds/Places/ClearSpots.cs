using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Places;

/// <summary>
/// Finds where someone can be set down: with their feet on the floor, in nothing solid, clear of everyone else, and in the place
/// that was meant. A spot that is good already is given back as it is, to the last digit, so whoever was saved stands where they
/// stood.
/// <para>A game answers <see cref="ICrossingRules.Room"/> and <see cref="IRosterRules.Room"/> with it, so that people met on the
/// road, and enemies in a cellar, stand as safely as the player who arrives. It can answer either with something of its own.</para>
/// </summary>
/// <param name="atlas">The game's places.</param>
/// <param name="roster">Who is here already.</param>
/// <param name="ground">What is solid. A place with a session of its own has one of these of its own.</param>
public sealed class ClearSpots(Atlas atlas, Roster roster, WalkGround ground)
{
    /// <summary>How far over a spot its floor may turn out to be: a step, and no more, so that nobody is put on a roof or a table.</summary>
    private const float StepUp = .45f;

    /// <summary>How much further above its floor than this a spot isn't on it, in metres. A body at rest hangs a little over the floor.</summary>
    private const float OverFloor = .05f;

    /// <summary>How far apart the spots are that are tried, in metres, and how many there are in the first ring round the one asked about.</summary>
    private const float Apart = .5f;
    private const int FirstRing = 6;

    /// <summary>How much room is left between two bodies, in metres.</summary>
    private const float Between = .05f;

    private readonly Nearby about = new();

    /// <summary>How far to either side of a spot there may be room for it, in metres.</summary>
    public float Within { get; init; } = 4;

    /// <summary>How far under a spot its floor may lie, in metres. Where there is none so near, nobody is set down.</summary>
    public float Down { get; init; } = 3;

    /// <summary>The steepest floor somebody stands on, in radians.</summary>
    public float Steepest { get; init; } = MathF.PI / 4;

    /// <summary>
    /// How high the open ground lies at a spot, in the spot's own coordinates, or null for a spot that doesn't lie on open ground,
    /// such as one in a cave. The spot is given in the innermost place around it. A spot under a hillside is raised onto it. The Engine can't tell a hillside from beneath from a
    /// ceiling, and only the game knows its land.
    /// </summary>
    public Func<Spot, float?>? OpenGround { get; init; }

    /// <summary>
    /// What else the game wants of a spot, given in the innermost place around it, such as that its paths lead away from it. That also rules out the inside of anything
    /// hollow, which the Engine can't tell from a room.
    /// </summary>
    public Func<ActorId, Spot, bool>? Accepts { get; init; }

    /// <summary>Whether a body on shared ground has a traversable connection from <paramref name="from"/> to <paramref name="to"/> (clear line or published nav-grid route, never through a sealed wall or shut door).</summary>
    internal bool CanReach(BodySize body, in Spot from, in Spot to, uint visited = 8192) =>
        atlas.Together(from.Place, to.Place)
        && ground.CanReach(body, roster.InScene(from.Place, from.Feet), roster.InScene(to.Place, to.Feet), visited);

    /// <summary>The nearest such spot to this one, facing the same way, or null when there is none within reach.</summary>
    /// <param name="who">For whom.</param>
    /// <param name="near">Where they are to stand if they can.</param>
    /// <param name="body">The room they take.</param>
    /// <param name="taken">Who else is about to arrive, and where.</param>
    public Spot? Near(ActorId who, in Spot near, BodySize body, IReadOnlyList<Arrival>? taken = null) => Nearest(who, near, body, Within, Down, at => IsFree(who, at, body, taken));

    /// <summary>
    /// The nearest spot where a body could stand if nobody else did, for a place that is somebody's though they aren't there now. Whoever happens to be about makes no difference.
    /// </summary>
    /// <param name="near">Where it is meant to be.</param>
    /// <param name="body">The room it takes.</param>
    /// <param name="within">How far from it one may look to either side and down, in metres.</param>
    /// <param name="takes">What else is wanted of it.</param>
    public Spot? ForAnyone(in Spot near, BodySize body, float within, Func<Spot, bool> takes) => Nearest(default, near, body, within, MathF.Min(within, Down), takes);

    private Spot? Nearest(ActorId who, in Spot near, BodySize body, float within, float down, Func<Spot, bool> takes)
    {
        Place meant = WholeOf(atlas.At(near));
        // From a spot where one could stand if nobody else did, whatever is behind a wall is another place. The same goes for one that
        // is only too low for them, as it is seen from the floor there. From inside something solid every way is through a wall.
        Vector3? middle = null;
        BodySize looks = body;
        if (Stands(who, near, body, meant, down) is Spot good)
        {
            if (takes(good)) return good;
            middle = roster.InScene(good.Place, good.Feet);
        }
        else if (Stands(who, near, looks = body with { Height = 2 * (body.WalksIn ?? body.Radius) }, meant, down) is Spot low) middle = roster.InScene(low.Place, low.Feet);
        for (int ring = 1; ring * Apart <= within; ring++)
            for (int turn = 0, turns = ring * FirstRing; turn < turns; turn++)
            {
                (float sin, float cos) = MathF.SinCos(turn * MathF.Tau / turns);
                if (Stands(who, near with { Feet = near.Feet + new Vector3(sin, 0, -cos) * (ring * Apart) }, body, meant, down) is not Spot at) continue;
                if (middle is Vector3 from && ground.Walled(looks, from, roster.InScene(at.Place, at.Feet))) continue;
                if (takes(at)) return at;
            }
        return null;
    }

    /// <summary>
    /// A spot that was found already, with its feet exactly on the floor there: for when it was found from afar and the scene's origin
    /// has come there since. Where there is no floor within a step of it, it is given back as it is.
    /// </summary>
    public Spot OnFloor(in Spot found)
    {
        Vector3 offset = roster.InScene(found.Place, Vector3.Zero), feet = found.Feet;
        if (ground.FloorUnder(feet + offset, StepUp, StepUp) is not float floor) return found;
        floor -= offset.Y;
        return feet.Y >= floor - Rounded(offset) && feet.Y <= floor + OverFloor ? found : found with { Feet = feet with { Y = floor } };
    }

    /// <summary>The spot with its feet on the floor there, if a body could stand on that in the place that is meant.</summary>
    private Spot? Stands(ActorId who, in Spot spot, BodySize body, Place meant, float down)
    {
        Vector3 offset = roster.InScene(spot.Place, Vector3.Zero), feet = spot.Feet;
        if (OpenGround is not null)
        {
            Spot inner = atlas.Innermost(spot);
            if (OpenGround(inner) is float land && inner.Feet.Y < land) feet.Y += land - inner.Feet.Y;
        }
        if (!SpotRoom.StandableFloor(ground, feet + offset, offset, StepUp, down, Steepest, out float floorSceneY)) return null;
        feet.Y = floorSceneY - offset.Y;
        Spot at = spot with { Feet = feet };
        return SpotRoom.HasRoom(ground, body, feet + offset) && WholeOf(atlas.At(at)) == meant && Accepts?.Invoke(who, atlas.Innermost(at)) != false ? at : null;
    }

    /// <summary>How far a floor may be off, in metres: a point of the scene is rounded, by centimetres where its origin is far away.</summary>
    internal static float Rounded(Vector3 offset) => .001f + (MathF.Abs(offset.X) + MathF.Abs(offset.Z)) * 1.2e-7f;

    internal const float OverFloorDistance = OverFloor;

    /// <summary>A square of a land is no other place than the next one here.</summary>
    private static Place WholeOf(Place place) => place.Square is null ? place : place.Around!;

    private bool IsFree(ActorId who, in Spot at, BodySize body, IReadOnlyList<Arrival>? taken)
    {
        Vector3 feet = roster.InScene(at.Place, at.Feet);
        roster.Near(at.Place, feet + Vector3.UnitY * (body.Height / 2), body.Radius + body.Height, about);
        foreach (ref readonly Standing other in about.All)
            if (!other.Walker.Down && other.Who != who && Touch(feet, body, other.Feet, other.Body)) return false;
        if (taken is null) return true;
        foreach (Arrival other in taken)
            if (other.Who.Who != who && atlas.Together(other.At.Place, at.Place) && Touch(feet, body, roster.InScene(other.At.Place, other.At.Feet), other.Who.Body)) return false;
        return true;
    }

    private static bool Touch(Vector3 feet, BodySize body, Vector3 others, BodySize other)
    {
        Vector3 way = others - feet;
        return way.Y < body.Height && way.Y > -other.Height && new Vector2(way.X, way.Z).Length() < body.Radius + other.Radius + Between;
    }
}
