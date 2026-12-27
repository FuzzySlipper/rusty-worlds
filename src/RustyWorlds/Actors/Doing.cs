namespace RustyWorlds.Actors;

public enum Stance { Standing, Walking, Falling, Striking }

/// <summary>
/// The part that says what someone is doing now, for whoever draws and hears them. Whatever moves them writes how they hold
/// themselves, and <see cref="Strikes"/> writes an attack over it for as long as that lasts. It is of the moment and isn't
/// saved.
/// </summary>
public sealed class Doing
{
    /// <summary>How they hold themselves when they aren't striking.</summary>
    public Stance Rest { get; set; }

    public Stance Now => Attack is null ? Rest : Stance.Striking;

    /// <summary>The attack they are making, or null.</summary>
    public Attack? Attack { get; private set; }

    /// <summary>How long they have been at it, in seconds.</summary>
    public float Into { get; private set; }

    /// <summary>Whom it was meant for, if anyone in particular.</summary>
    public ActorId? At { get; private set; }

    /// <summary>Goes up with every attack begun, so that one begun again is drawn again.</summary>
    public uint Count { get; private set; }

    /// <summary>Goes up with every harm that costs them health. It ends whatever takes them time.</summary>
    public uint Hurts { get; internal set; }

    /// <summary>Which way it goes: where they looked when they began or have looked since.</summary>
    internal System.Numerics.Vector3 Aim { get; set; }
    internal bool Loosed { get; set; }
    internal bool Over { get; set; }
    internal ulong Step { get; private set; }
    internal List<ActorId> Struck { get; } = [];
    internal List<ulong> Broken { get; } = [];

    /// <summary>What is noted of it for the log, while that is on.</summary>
    internal Nearly? Nearly { get; set; }

    internal void Begin(Attack attack, ActorId? at, System.Numerics.Vector3 aim, ulong step)
    {
        (Attack, At, Aim, Into, Step, Loosed, Over) = (attack, at, aim, 0, step, false, false);
        Nearly = null;
        Struck.Clear();
        Broken.Clear();
        Count++;
    }

    internal void Go(float seconds, ulong step) => (Into, Step) = (Into + seconds, step);
    internal void Stop() => (Attack, At, Nearly) = (null, null, null);
}
