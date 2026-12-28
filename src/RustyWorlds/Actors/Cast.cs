using System.Numerics;

namespace RustyWorlds.Actors;

/// <summary>Where a cast goes when it leaves the hand.</summary>
public enum CastTo
{
    /// <summary>To whoever casts it.</summary>
    Oneself,

    /// <summary>To somebody within reach: the one it is meant for, or whoever they point at.</summary>
    Somebody,

    /// <summary>To a spot on the ground within reach: where the one it is meant for stood when it was settled, or where they point.</summary>
    Spot,

    /// <summary>Along a line until it meets something, as a shot does. <see cref="Attack.Speed"/> says how fast.</summary>
    Line,

    /// <summary>It goes off about whoever casts it (<see cref="Cast.Bursts"/>).</summary>
    Around,
}

/// <summary>
/// What makes an attack a cast: a spell, a horn, a prayer, a drawn bow. It has the clock of a blow, its warning, the moment when it leaves the hand, and its recovery. It
/// needn't hurt anybody. It is paid for as it leaves the hand (<see cref="IStrikeRules.LetsGo"/>), so whoever loses it before has lost only the time.
/// </summary>
/// <param name="To">Where it goes.</param>
public sealed record Cast(CastTo To)
{
    /// <summary>
    /// Whether it is meant to hurt. Then it waits for its turn at whoever is under <see cref="Pressure"/>, as a blow does, and one that goes to <see cref="CastTo.Somebody"/>
    /// strikes them (<see cref="IStrikeRules.BlowOf"/>). Of any other the game is only told (<see cref="IStrikeRules.Casts"/>).
    /// </summary>
    public bool Harms { get; init; }

    /// <summary>For how long it may be held ready, in seconds, for ever with <see cref="float.PositiveInfinity"/>. With nothing it goes as soon as it is ready, whatever anybody asks.</summary>
    public float Holds { get; init; }

    /// <summary>How long after they let go of one that was held ready it leaves the hand, in seconds. That is all the warning there is then.</summary>
    public float Release { get; init; } = .15f;

    /// <summary>Whether they can strike, shoot and cast something else while they hold it ready. A drawn bow takes both hands, and a spell in the mind takes none.</summary>
    public bool HandsFree { get; init; }

    /// <summary>
    /// Whether a flinch breaks it. A stagger and a fall always do, and so does whatever the game says (<see cref="IStrikeRules.Breaks"/>). One whom a hard hit isn't to stop
    /// doesn't stagger from it, which is for the ninth step to say (<see cref="HitSteps{TOf}.Push"/>).
    /// </summary>
    public bool FlinchBreaks { get; init; }

    /// <summary>Whether they can only walk until it has left the hand, and neither run nor jump (<see cref="Doing.MayRun"/>). A short one needn't slow anybody.</summary>
    public bool Slows { get; init; } = true;

    /// <summary>What goes off where it ends, about its caster, at the spot, or where a line met something, or null. It needs <see cref="Blasts"/>.</summary>
    public Charge? Bursts { get; init; }

    /// <summary>For a <see cref="CastTo.Spot"/>, how far down from the end of its reach there may be ground, in metres.</summary>
    public float Drops { get; init; } = 3;
}

/// <summary>A cast that has left the hand.</summary>
/// <param name="By">Whose it is.</param>
/// <param name="With">What it is.</param>
/// <param name="At">Where it goes, in the place's own coordinates: the feet of whomever it goes to, a spot on the ground, or the caster's own.</param>
/// <param name="Who">To whom it goes, or null for a spot and for one that goes off about its caster.</param>
public readonly record struct CastAt(ActorId By, Attack With, Spot At, ActorId? Who = null);
