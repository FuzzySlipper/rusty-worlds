using System.Numerics;

namespace RustyWorlds.Actors;

/// <summary>
/// How much may come at once at somebody who is seen from inside. All of it is the game's to choose, and a difficulty setting can go from one of these to another.
/// </summary>
public sealed record PressureValues
{
    /// <summary>For how long after a hit no shot is meant to hit them, in seconds for each tenth of their health that it took.</summary>
    public required float Pause { get; init; }

    /// <summary>How many blows at them may be under way together. Shots aren't among them.</summary>
    public required int AtOnce { get; init; }

    /// <summary>For how long they know about somebody whom they have seen or heard, in seconds.</summary>
    public required float Knows { get; init; }

    /// <summary>Whether somebody whom they don't know about lets the others go first.</summary>
    public bool UnknownLast { get; init; }

    /// <summary>Whether the first shot of each of them at this person misses.</summary>
    public bool FirstMisses { get; init; }

    /// <summary>From how near nobody misses on purpose, in metres, because it would look silly.</summary>
    public float Near { get; init; } = 5;

    /// <summary>How far apart two hit points on them are at least, in seconds.</summary>
    public float Apart { get; init; } = .3f;

    /// <summary>For how long somebody whom they don't know about lets the others go first at most, in seconds. That is for a <see cref="Roster"/>. A game without one says it of each.</summary>
    public float Patience { get; init; } = 2;

    /// <summary>How many times as long an arm stays back that they can't see.</summary>
    public float FromBehind { get; init; } = 1.5f;
}

/// <summary>Why a shot isn't meant to hit.</summary>
public enum Spared
{
    /// <summary>It may hit.</summary>
    No,

    /// <summary>They have just been hit, and the pause isn't over.</summary>
    JustHit,

    /// <summary>Another shot is on its way to hit them. Shots that are loosed together are one attack, and one of them may hit.</summary>
    AnotherShot,

    /// <summary>A blow is about to hit them.</summary>
    ABlow,

    /// <summary>It is the first of this enemy at them.</summary>
    First,
}

/// <summary>What was settled about a shot.</summary>
/// <param name="Why">Why it isn't meant to hit, or <see cref="Spared.No"/>.</param>
/// <param name="AimsOn">Whether nothing is settled yet, because they are too near to miss. They go on aiming and ask again.</param>
public readonly record struct ShotSettled(Spared Why, bool AimsOn);

/// <summary>One blow or shot that is under way and would hit, as things stand.</summary>
/// <param name="By">Whose it is, or null for a shot whose shooter is gone.</param>
/// <param name="HitsIn">In how long, in seconds.</param>
/// <param name="IsShot">Whether it is a shot, whether it has left yet or not. One that isn't meant to hit is none of these.</param>
public readonly record struct Coming(Threat? By, float HitsIn, bool IsShot);

/// <summary>What a save keeps of a <see cref="Threat"/>.</summary>
public readonly record struct ThreatState()
{
    public float SinceKnown { get; init; } = Doing.Long;
    public bool HasShot { get; init; }

    /// <summary>Whether they wait for their turn, for how long already, and how long ago they last asked for it, in seconds. An older save has none of it, and then nobody waits yet.</summary>
    public bool WantsTurn { get; init; }
    public float Waited { get; init; }
    public float SinceAsked { get; init; }
}

/// <summary>One who is after somebody, as that somebody's <see cref="Pressure"/> has them. Whoever is after two people is one of these for each.</summary>
public sealed class Threat
{
    internal Threat() { }

    /// <summary>How long ago they were last seen or heard, or struck, in seconds. To begin with nobody knows about them.</summary>
    public float SinceKnown { get; internal set; } = Doing.Long;

    /// <summary>Whether they have shot at this person before in this fight, so that the first shot is used up.</summary>
    public bool HasShot { get; private set; }

    /// <summary>Whether they could strike, and only wait for their turn.</summary>
    public bool WantsTurn { get; internal set; }

    /// <summary>For how long they have been waiting for it, in seconds, and how long ago they last asked for it.</summary>
    public float Waited { get; internal set; }
    internal float SinceAsked { get; set; }

    /// <summary>They have been seen or heard, or have struck.</summary>
    public void Noticed() => SinceKnown = 0;

    /// <summary>Their shot has left, whether it was meant to hit or not. It is heard, too.</summary>
    public void Shoots()
    {
        HasShot = true;
        Noticed();
    }

    /// <summary>They are at something else, and don't want the turn any more.</summary>
    public void LetsGo() => (WantsTurn, Waited) = (false, 0);

    public ThreatState State
    {
        get => new() { SinceKnown = SinceKnown, HasShot = HasShot, WantsTurn = WantsTurn, Waited = Waited, SinceAsked = SinceAsked };
        set => (SinceKnown, HasShot, WantsTurn, Waited, SinceAsked) = (value.SinceKnown, value.HasShot, value.WantsTurn, value.Waited, value.SinceAsked);
    }
}

/// <summary>
/// The one place that decides who may hurt somebody next, for blows and for shots (docs/fighting.md, "Whose turn it is"). It belongs to one person who is seen from
/// inside, and nothing asks whether that is the player. Where they look decides who comes first, and never how much comes.
/// </summary>
/// <remarks>It knows nobody's place and nobody's blow. Whoever has those says what is under way.</remarks>
public sealed class Pressure(PressureValues values)
{
    /// <summary>What is in the picture: as far as this to either side of where they face across the floor, as a cosine. No setting for a wider view changes it.</summary>
    private static readonly float InPicture = MathF.Cos(45 * MathF.PI / 180);

    private readonly List<Threat> threats = [];

    /// <summary>The values. A game may give others at any time, and they count from then on.</summary>
    public PressureValues Values { get; set; } = values;

    /// <summary>How long it is until a shot may hit them again, in seconds. A save keeps it.</summary>
    public float Left { get; set; }

    /// <summary>Everybody who is after them.</summary>
    public IReadOnlyList<Threat> Threats => threats;

    /// <summary>Somebody new is after them.</summary>
    public Threat Adds()
    {
        Threat threat = new();
        threats.Add(threat);
        return threat;
    }

    /// <summary>Somebody isn't after them any more. If they come again it is a new fight, and their first shot is one again.</summary>
    public void Drops(Threat who) => threats.Remove(who);

    /// <summary>Whether they know about somebody.</summary>
    public bool Knows(Threat who) => who.SinceKnown < Values.Knows;

    /// <summary>Time goes by, and in a world that waits that is the world's.</summary>
    public void Step(float seconds)
    {
        Left = MathF.Max(0, Left - seconds);
        foreach (Threat one in threats)
        {
            one.SinceKnown += seconds;
            one.SinceAsked += seconds;
            if (one.WantsTurn) one.Waited += seconds;
        }
    }

    /// <summary>A blow or a shot has hurt them, and the pause begins. A bigger hit gives a longer one.</summary>
    /// <param name="share">What share of their health it took, from 0 to 1.</param>
    public void Hurt(float share) => Left = MathF.Max(Left, share * 10 * Values.Pause);

    /// <summary>
    /// Whether one of them may begin a blow. Two hit points are never too close together, only so many are under way at once, and somebody who isn't known about lets
    /// the others go first. But nobody waits for ever, and if nobody else wants the turn they have it. Whoever hasn't wants it from now on, until <see cref="Threat.LetsGo"/>.
    /// </summary>
    /// <param name="who">Who would like to.</param>
    /// <param name="hitsIn">When it would hit, in seconds.</param>
    /// <param name="late">How long they have been waiting for it, in seconds.</param>
    /// <param name="patience">For how long they let others go first, in seconds.</param>
    /// <param name="coming">Whatever else is under way at the same person.</param>
    public bool HasTurn(Threat who, float hitsIn, float late, float patience, ReadOnlySpan<Coming> coming)
    {
        ArgumentNullException.ThrowIfNull(who);
        who.WantsTurn = !MayBegin(who, hitsIn, late, patience, coming);
        return !who.WantsTurn;
    }

    private bool MayBegin(Threat who, float hitsIn, float late, float patience, ReadOnlySpan<Coming> coming)
    {
        if (Values.UnknownLast && !Knows(who) && late < patience)
            foreach (Threat other in threats)
                if (other != who && other.WantsTurn && Knows(other)) return false;
        int underWay = 0;
        foreach (ref readonly Coming one in coming)
        {
            if (one.By == who && !one.IsShot) continue;
            if (MathF.Abs(one.HitsIn - hitsIn) < Values.Apart) return false;
            if (!one.IsShot) underWay++;
        }
        return underWay < Values.AtOnce;
    }

    /// <summary>
    /// Settles whether a shot is meant to hit, at the moment when whoever shoots commits themselves. From near a miss would look silly. So there they go on aiming
    /// until it may hit, and a first shot may once they have aimed for twice as long as they need.
    /// </summary>
    /// <param name="who">Who shoots.</param>
    /// <param name="hitsIn">When it would hit, in seconds.</param>
    /// <param name="away">How far away they are, in metres.</param>
    /// <param name="aimedLonger">Whether they have already aimed for twice as long as they need.</param>
    /// <param name="coming">Whatever else is under way at the same person.</param>
    public ShotSettled Settles(Threat who, float hitsIn, float away, bool aimedLonger, ReadOnlySpan<Coming> coming)
    {
        ArgumentNullException.ThrowIfNull(who);
        Spared why = Spares(who, hitsIn, coming);
        bool near = away < Values.Near;
        if (near && why == Spared.First && aimedLonger) why = Spared.No;
        return new(why, near && why != Spared.No);
    }

    private Spared Spares(Threat who, float hitsIn, ReadOnlySpan<Coming> coming)
    {
        if (Left > 0) return Spared.JustHit;
        foreach (ref readonly Coming one in coming)
        {
            if (one.IsShot) return Spared.AnotherShot;
            if (one.By != who && MathF.Abs(one.HitsIn - hitsIn) < Values.Apart) return Spared.ABlow;
        }
        return Values.FirstMisses && !who.HasShot ? Spared.First : Spared.No;
    }

    /// <summary>Whether something is out of the picture for somebody who looks that way. Up and down don't count.</summary>
    /// <param name="from">Where they are.</param>
    /// <param name="looks">Which way they look across the floor, one metre long.</param>
    /// <param name="at">Where it is.</param>
    public static bool Unseen(Vector3 from, Vector3 looks, Vector3 at) =>
        (at - from) with { Y = 0 } is var to && to.LengthSquared() > 1e-4f && Vector3.Dot(Vector3.Normalize(to), looks) < InPicture;
}

/// <summary>
/// Where a shot goes that isn't meant to hit: beside whoever it is shot at, where they notice it, and on the side that they are moving away from. Then it flies as it
/// flies, and whoever walks into it is hit.
/// </summary>
public static class WideShot
{
    /// <summary>On which side it goes past, seen from whoever shoots: 1 to the right, -1 to the left, and 0 when they stand so still that either will do.</summary>
    /// <param name="way">The way from the shooter to them across the floor, one metre long.</param>
    /// <param name="going">How fast they are going, in metres a second.</param>
    public static float Side(Vector3 way, Vector3 going) => Vector3.Dot(going, Right(way)) is var goes && goes > .3f ? -1 : goes < -.3f ? 1 : 0;

    /// <summary>Into the ground ahead of them. That is only for somebody who has the shooter in the picture.</summary>
    /// <param name="feet">Where they will be then.</param>
    /// <param name="way">The way from the shooter to them across the floor, one metre long.</param>
    /// <param name="side">On which side.</param>
    public static Vector3 IntoTheGround(Vector3 feet, Vector3 way, float side) => feet - way * 1.3f + Right(way) * (side * .4f);

    /// <summary>Close past them.</summary>
    /// <param name="feet">Where they will be then.</param>
    /// <param name="way">The way from the shooter to them across the floor, one metre long.</param>
    /// <param name="side">On which side.</param>
    /// <param name="radius">How wide they are from the middle, in metres.</param>
    /// <param name="ear">How high their ear is, in metres.</param>
    public static Vector3 PastTheEar(Vector3 feet, Vector3 way, float side, float radius, float ear) => feet + Right(way) * (side * (radius + .35f)) + Vector3.UnitY * ear;

    private static Vector3 Right(Vector3 way) => new(-way.Z, 0, way.X);
}
