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

    /// <summary>
    /// What has it go on after it has left the hand, for as long as they keep it up, or null for one that is over then: a beam, a stream of healing, a shield held before one.
    /// It goes to <see cref="CastTo.Oneself"/>, to <see cref="CastTo.Somebody"/>, or along a <see cref="CastTo.Line"/>. That one is a beam and has no
    /// <see cref="Attack.Speed"/>: it meets at once whoever is first in it, and one can step out of it.
    /// </summary>
    public Keeping? Keeps { get; init; }

    /// <summary>For a <see cref="CastTo.Spot"/>, how far down from the end of its reach there may be ground, in metres.</summary>
    public float Drops { get; init; } = 3;
}

/// <summary>
/// How a cast is kept up. It acts as it leaves the hand and then at every beat, and each beat is paid for (<see cref="IStrikeRules.Pays"/>). It is over when they let go
/// (<see cref="Strikes.LetsGo"/>), can't pay, or lose it, when whoever it goes to is gone, out of reach or behind something, and at the end of its time. After it comes the
/// recovery. All of it is one thing: whoever it meets flinches or staggers from it once and not at every beat, and the pause after a hit counts from all that it has taken.
/// </summary>
/// <param name="Every">How long it is from one beat to the next, in seconds.</param>
public sealed record Keeping(float Every)
{
    public float Every { get; init => field = Checked(value); } = Checked(Every);

    /// <summary>For how long it can be kept up, in seconds. Whoever has done that has held it to the last, which is when something may come of it (<see cref="IStrikeRules.Kept"/>).</summary>
    public float Longest { get; init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), "A cast can only be kept up for more than no time."); } = float.PositiveInfinity;

    /// <summary>How fast a beam turns after where they look, or after whoever it is meant for, in radians a second. Slowly, or there is no way of getting out of it.</summary>
    public float Turns { get; init; } = MathF.PI / 4;

    private static float Checked(float every) =>
        every > 0 && float.IsFinite(every) ? every : throw new ArgumentOutOfRangeException(nameof(every), "The time between two beats has to be more than nothing, and finite.");
}

/// <summary>A cast that somebody keeps up, as it is now, for whoever draws it and hears it.</summary>
/// <param name="By">Whose it is.</param>
/// <param name="With">What it is.</param>
/// <param name="Place">The place it is in, whose coordinates the rest is in.</param>
/// <param name="From">Where it leaves them.</param>
/// <param name="Way">Which way a beam goes, or the way to whoever it goes to, one metre long.</param>
/// <param name="Far">How far it goes until it meets something, in metres. One that goes to oneself goes nowhere.</param>
public readonly record struct KeptUp(ActorId By, Attack With, string Place, Vector3 From, Vector3 Way, float Far)
{
    /// <summary>Whom it is at now, or null.</summary>
    public ActorId? Who { get; init; }

    /// <summary>For how long they have kept it up, in seconds, and how often it has acted.</summary>
    public float For { get; init; }
    public int Beats { get; init; }
}

/// <summary>A cast that has left the hand.</summary>
/// <param name="By">Whose it is.</param>
/// <param name="With">What it is.</param>
/// <param name="At">Where it goes, in the place's own coordinates: the feet of whomever it goes to, a spot on the ground, or the caster's own.</param>
/// <param name="Who">To whom it goes, or null for a spot and for one that goes off about its caster.</param>
public readonly record struct CastAt(ActorId By, Attack With, Spot At, ActorId? Who = null)
{
    /// <summary>Which beat it is of one that is kept up. The first, as it leaves the hand, is 0, as it is for every other cast.</summary>
    public int Beat { get; init; }
}
