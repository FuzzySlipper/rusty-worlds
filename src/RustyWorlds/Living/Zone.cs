using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Living;

/// <summary>What a zone covers: a circle or a box on the floor, and how high it goes, in metres.</summary>
public readonly record struct ZoneShape
{
    /// <summary>How far from its middle a circle goes, or nothing for a box.</summary>
    public float Radius { get; private init; }

    /// <summary>How far a box goes from its middle to each side, and forward and back.</summary>
    public Vector2 Half { get; private init; }
    public float Height { get; private init; }

    public static ZoneShape Round(float radius, float height) => new() { Radius = Positive(radius), Height = Positive(height) };

    /// <param name="half">How far it goes from its middle to each side, and forward and back.</param>
    /// <param name="height">How high.</param>
    public static ZoneShape Box(Vector2 half, float height) => new() { Half = new(Positive(half.X), Positive(half.Y)), Height = Positive(height) };

    /// <summary>How far the furthest of it is from its middle, along the floor.</summary>
    public float Reach => Radius > 0 ? Radius : Half.Length();

    /// <summary>Whether a point is over it on the floor, however high.</summary>
    /// <param name="from">Where the point is, seen from its middle.</param>
    /// <param name="yaw">How a box is turned.</param>
    /// <param name="wider">By how much more it goes to every side.</param>
    internal bool Covers(Vector3 from, float yaw, float wider = 0)
    {
        if (Radius > 0) return new Vector2(from.X, from.Z).Length() <= Radius + wider;
        (float side, float ahead) = Turned(from, yaw);
        return MathF.Abs(side) <= Half.X + wider && MathF.Abs(ahead) <= Half.Y + wider;
    }

    /// <summary>How far to its side and how far ahead of a box's middle something is.</summary>
    internal static (float Side, float Ahead) Turned(Vector3 from, float yaw)
    {
        Vector3 forward = Facing.Forward(yaw);
        return (from.X * -forward.Z + from.Z * forward.X, from.X * forward.X + from.Z * forward.Z);
    }

    private static float Positive(float metres) => metres > 0 && float.IsFinite(metres) ? metres : throw new ArgumentOutOfRangeException(nameof(metres), "A zone goes some way to every side, and up.");
}

/// <summary>
/// A kind of zone: burning oil, ice, a cloud of gas, a blessed circle. The game writes one for each. All times are in the units of the game's clock.
/// </summary>
/// <param name="name">The game's word for it. A save goes by this, and two zones with one name count as one where they overlap.</param>
/// <param name="does">
/// What it does to whoever is in it, for as long as they are. How often that acts is the zone's beat, and whoever steps out and in again within one is neither hurt twice nor
/// saved by it. It needn't hurt.
/// </param>
/// <param name="shape">What it covers.</param>
public sealed class ZoneKind(string name, EffectKind does, ZoneShape shape)
{
    /// <summary>How far under a zone's own floor feet are still in it, in metres, where the ground isn't level.</summary>
    internal const float Under = .3f;

    public string Name { get; } = !string.IsNullOrWhiteSpace(name) ? name : throw new ArgumentException("A zone needs a name.", nameof(name));
    public EffectKind Does { get; } = does ?? throw new ArgumentNullException(nameof(does));
    public ZoneShape Shape { get; } = shape.Height > 0 ? shape : throw new ArgumentException("A zone needs a shape.", nameof(shape));

    /// <summary>How strong its effect is.</summary>
    public double Strength { get; init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); } = 1;

    /// <summary>How long the effect goes on after they have stepped out, or after the zone is over.</summary>
    public double Lingers { get; init => field = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); }

    /// <summary>Whether whoever knows of it stays out of it. Nobody goes round one that helps.</summary>
    public bool Shunned { get; init; } = true;

    /// <summary>
    /// What a metre through it is worth, in metres of way round it, or null for what the grid takes (<see cref="ZoneCells"/>). One that lets nobody in
    /// (<see cref="IZoneRules.KeepsOut"/>) needs far more than any way round is long, or people stand before it who could have gone round.
    /// </summary>
    public uint? Costs { get; init => field = value != 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); }

    /// <summary>Whether it is over when its owner dies. Otherwise it goes on without them.</summary>
    public bool WithOwner { get; init; }

    /// <summary>Whether it is part of a place, as a campfire is. The game lays it again whenever it makes the place, and a save doesn't have it.</summary>
    public bool OfPlace { get; init; }

    /// <summary>What an effect comes from that a zone of this kind has given (<see cref="Effect.From"/>).</summary>
    public string From { get; } = $"zone: {name}";

    public override string ToString() => Name;
}

/// <summary>One zone, for as long as it is there.</summary>
public sealed class Zone
{
    internal Zone(ZoneKind kind, uint number) => (Kind, Number) = (kind, number);

    public ZoneKind Kind { get; }

    /// <summary>Its own number, for whatever a game draws of it. A save doesn't have it.</summary>
    public uint Number { get; }

    /// <summary>The place it is in, and in its coordinates the middle of its floor.</summary>
    public string Place { get; internal set; } = "";
    public Vector3 At { get; internal set; }

    /// <summary>Which way a box is turned.</summary>
    public float Yaw { get; internal set; }

    /// <summary>Whose it is, or null for nobody's.</summary>
    public ActorId? By { get; internal init; }

    /// <summary>Whom it goes with, or null when it stays where it is.</summary>
    public ActorId? With { get; internal init; }

    /// <summary>When it is over, by the game's clock, or null when something has to end it.</summary>
    public double? Until { get; internal init; }
    public bool Over { get; internal set; }

    /// <summary>Where it was when the grids last heard of it.</summary>
    internal Vector3 Laid { get; set; }

    /// <summary>How often the game has said that it is at other spots of its shape.</summary>
    internal ulong Changes { get; set; }

    /// <summary>Into how many boxes the grids have it at the most, and the number of the first of them.</summary>
    internal int Boxes { get; set; }
    internal ulong FirstBox => ((ulong)Number + 1) * Walking.GridCells.FirstNumber;

    /// <summary>How much time it has left.</summary>
    public double? Left(double now) => Over ? 0 : Until is double until ? Math.Max(0, until - now) : null;

    /// <summary>Whether somebody whose feet are at a point is in it. The floor above and the cellar aren't.</summary>
    /// <param name="feet">In the coordinates of its place.</param>
    /// <param name="beside">How far outside its edge still counts, in metres.</param>
    public bool Holds(Vector3 feet, float beside = 0)
    {
        Vector3 from = feet - At;
        return from.Y >= -ZoneKind.Under && from.Y < Kind.Shape.Height && Kind.Shape.Covers(from, Yaw, beside);
    }

    public override string ToString() => $"{Kind} {Number}";
}

/// <summary>What a save keeps of a zone, as plain values. The end is a moment on the game's clock, which is saved as well.</summary>
public sealed record ZoneState(string Kind, string Place, Vector3 At, float Yaw = 0, double? Until = null, ActorId? By = null, ActorId? With = null);

/// <summary>
/// What a save keeps of somebody who is in a zone, or was a moment ago: since when, when its effect on them began if it has, how often that has acted, and when they
/// stepped out.
/// </summary>
public sealed record StoodState(ActorId Who, string Kind, double Since, double? Begins = null, long Times = 0, double? Out = null);

/// <summary>Everything a save keeps of zones.</summary>
public sealed record ZonesState(IReadOnlyList<ZoneState> Zones, IReadOnlyList<StoodState> Stood);

/// <summary>What the game decides about zones.</summary>
public interface IZoneRules
{
    /// <summary>Whether it does nothing to somebody: its owner, whoever is on their side, somebody whom fire doesn't hurt. It is asked every step for each who is in it.</summary>
    bool Spares(Zone zone, ActorId who) => false;

    /// <summary>
    /// Whether somebody whom it does something to knows of it and keeps out of it. Answer no for whoever hasn't seen it, and for one who has waited long enough
    /// (<see cref="Zones.HeldSince"/>) and goes through. It is asked only of zones that are shunned, and may be asked several times a step.
    /// </summary>
    bool Avoids(Zone zone, ActorId who) => true;

    /// <summary>
    /// Whether somebody's way goes as if it weren't there (<see cref="Zones.LeavesOut"/>): they haven't seen it, or don't mind it. By itself that is everybody
    /// who doesn't keep out of it. Answer no for one who knows of it and dares to go through, and they still go round where they can, and otherwise by the
    /// shortest way through it. Whom it spares isn't asked about.
    /// </summary>
    bool Ignores(Zone zone, ActorId who) => !Avoids(zone, who);

    /// <summary>
    /// Whether it lets somebody in at all: a mage's ward for whoever isn't one of their own. It counts for more than the other answers. Nobody goes in, is pressed in, or flees into
    /// it, however long they have waited and whatever they stand in. Whoever is within when it is laid may stay or leave, and not come back.
    /// </summary>
    bool KeepsOut(Zone zone, ActorId who) => false;

    /// <summary>
    /// Whether it really is at a point within its shape. A game whose fire spreads by itself lays a zone over all it could reach and answers here by how hot it is there. Where
    /// the answer changes it says so (<see cref="Zones.Changed"/>), so that people look for their way anew. It says so of each zone whose answers have changed: the grids go on with
    /// what they have of the others.
    /// </summary>
    /// <param name="zone">The zone.</param>
    /// <param name="feet">Where somebody's feet are, in the coordinates of the zone's place.</param>
    bool IsAt(Zone zone, Vector3 feet) => true;

    /// <summary>It is over. What the game draws of it goes.</summary>
    void Ended(Zone zone) { }
}
