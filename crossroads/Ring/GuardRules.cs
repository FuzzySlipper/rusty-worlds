using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>What somebody has in their hands, and strikes and guards with.</summary>
internal enum Held { Sword, Axe, Club, Teeth, Nothing, Bow, Gun, Magic }

/// <summary>
/// The first question about a guard: somebody raises it. It comes with the usual answer already in it, and a game changes what it wants.
/// It is asked before anybody strikes, so it knows nothing of who will. It is asked again when a value has changed.
/// </summary>
internal struct RaisedGuard
{
    /// <summary>The number of the one who guards, and 0 is you.</summary>
    internal required int Who { get; init; }
    internal required Held Holds { get; init; }

    /// <summary>Why they can't guard at all, as the end of a sentence, or null if they can.</summary>
    internal string? Forbids { get; set; }

    /// <summary>Its values.</summary>
    internal required GuardValues Values { get; set; }

    /// <summary>How their arms are while it is up, and how else they are for the first moments, if a guard is another one then.</summary>
    internal required WeaponArm Pose { get; set; }
    internal WeaponArm AtFirst { get; set; }
    internal float AtFirstFor { get; set; }

    /// <summary>The arms of a guard that has been up for so long.</summary>
    internal readonly WeaponArm Posed(float up) => AtFirstFor <= 0 ? Pose : Swing.Between(AtFirst, Pose, Swing.Eased((up - AtFirstFor) / Comes));

    /// <summary>How long the arms take from the first into the other, in seconds. Only what is drawn takes it, and the rule doesn't.</summary>
    private const float Comes = .08f;
}

/// <summary>
/// The second question: a blow meets a guard that is up. This is who and with what, which Worlds doesn't know, and what follows from it besides what
/// the guard does.
/// </summary>
internal struct Exchange
{
    /// <summary>Who strikes, by their number, and 0 is you. With what, which blow, and whether it is a heavy one.</summary>
    internal required int By { get; init; }
    internal required Held With { get; init; }
    internal required Blow Blow { get; init; }
    internal required bool Hard { get; init; }

    /// <summary>Who guards, and what they hold.</summary>
    internal required int At { get; init; }
    internal required Held Holds { get; init; }

    // And the answer, beside the one in the blow.

    /// <summary>If the weapon is turned aside, how long whoever struck can neither strike nor guard from now on, in seconds. Else 0.</summary>
    internal float OpensFor { get; set; }

    /// <summary>What was wrong with a guard that let something through, to go on from "you had your" and "he had his".</summary>
    internal string? Why { get; set; }
}

internal delegate void RaisesGuard(ref RaisedGuard guard);

/// <param name="blow">What the guard does to the blow. It comes with the usual answer already in it, and a game changes what it wants.</param>
/// <param name="of">Who strikes whom, and with what.</param>
internal delegate void MeetsGuard(ref GuardedBlow blow, ref Exchange of);

/// <summary>What a game has to say about guards, by who guards and who strikes. Where it says nothing, a guard is as Worlds has it.</summary>
internal sealed class GuardRules
{
    /// <summary>A guard as it usually is.</summary>
    internal static readonly GuardRules Usual = new();

    internal RaisesGuard? Raises { get; init; }
    internal MeetsGuard? Meets { get; init; }

    internal RaisedGuard Raised(int who, Held holds, in GuardValues values)
    {
        RaisedGuard guard = new() { Who = who, Holds = holds, Values = values, Pose = Form.OnGuard };
        Raises?.Invoke(ref guard);
        return guard;
    }

    /// <summary>What a guard that is up does to a blow, and what it costs.</summary>
    /// <param name="guard">The guard.</param>
    /// <param name="now">How things are with whoever guards.</param>
    /// <param name="blow">The blow, which gets the answer.</param>
    /// <param name="of">Who strikes whom.</param>
    /// <param name="own">The breath of whoever guards, which pays.</param>
    /// <param name="breath">And its values.</param>
    internal Guarded Settles(Guard guard, in GuardNow now, ref GuardedBlow blow, ref Exchange of, Breath own, BreathValues breath)
    {
        Meets?.Invoke(ref blow, ref of);
        GuardMet met = guard.Takes(now, ref blow);
        if (blow.Breaks || blow.Spends > 0) own.Spend(blow.Spends, breath);
        return met switch { GuardMet.Down => Guarded.Down, GuardMet.Aside => Guarded.Aside, GuardMet.Stopped => Guarded.Stopped, GuardMet.Broke => Guarded.Broke, _ => Guarded.Through };
    }
}
