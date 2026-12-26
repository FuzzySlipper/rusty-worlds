namespace Crossroads.Ring;

/// <summary>What somebody has in their hands, and strikes and guards with.</summary>
internal enum Held { Sword, Axe, Club, Teeth, Nothing, Bow, Gun }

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

    /// <summary>Its values, and how it tires.</summary>
    internal required GuardValues Values { get; set; }
    internal required TiringValues Tires { get; set; }

    /// <summary>How their arms are while it is up, and how else they are for the first moments, if a guard is another one then.</summary>
    internal required Swing.Arm Pose { get; set; }
    internal Swing.Arm AtFirst { get; set; }
    internal float AtFirstFor { get; set; }

    /// <summary>The arms of a guard that has been up for so long.</summary>
    internal readonly Swing.Arm Posed(float up) => AtFirstFor <= 0 ? Pose : Swing.Between(AtFirst, Pose, Swing.Eased((up - AtFirstFor) / Comes));

    /// <summary>How long the arms take from the first into the other, in seconds. Only what is drawn takes it, and the rule doesn't.</summary>
    private const float Comes = .08f;
}

/// <summary>
/// The second question: a blow meets a guard that is up. It comes with the usual answer already in it, and a game changes what it wants. Each
/// blow asks once, so two who strike at the same moment get two answers from the same guard.
/// </summary>
internal struct GuardedBlow
{
    /// <summary>Who strikes, by their number, and 0 is you. With what, which blow, and whether it is a heavy one.</summary>
    internal required int By { get; init; }
    internal required Held With { get; init; }
    internal required Blow Blow { get; init; }
    internal required bool Hard { get; init; }

    /// <summary>Who guards, and what they hold.</summary>
    internal required int At { get; init; }
    internal required Held Holds { get; init; }

    /// <summary>How far to the right the striker stands of where the other one looks, in degrees, and below 0 to the left.</summary>
    internal required float Off { get; init; }

    /// <summary>How long it has been since the guard was raised, in seconds, and how tired it is, from 0 to 1.</summary>
    internal float Up { get; set; }
    internal float Tired { get; set; }

    /// <summary>Whether it is still in the time in which it costs nothing. Whoever taps again and again has soon used that up.</summary>
    internal bool Fresh { get; set; }

    // And the answer.

    /// <summary>What share of the blow it stops: 1 is all of it, and 0 nothing.</summary>
    internal float Stops { get; set; }

    /// <summary>What that costs, in breath, and whether the guard breaks.</summary>
    internal float Costs { get; set; }
    internal bool Breaks { get; set; }

    /// <summary>If the weapon is turned aside, how long whoever struck can neither strike nor guard from now on, in seconds. Else 0.</summary>
    internal float OpensFor { get; set; }

    /// <summary>What was wrong with a guard that let something through, to go on from "you had your" and "he had his".</summary>
    internal string? Why { get; set; }
}

internal delegate void RaisesGuard(ref RaisedGuard guard);
internal delegate void MeetsGuard(ref GuardedBlow blow);

/// <summary>What a game has to say about guards, by who guards and who strikes. Where it says nothing, a guard is certain from the front and costs by how tired it is.</summary>
internal sealed class GuardRules
{
    /// <summary>A guard as it usually is.</summary>
    internal static readonly GuardRules Usual = new();

    internal RaisesGuard? Raises { get; init; }
    internal MeetsGuard? Meets { get; init; }

    internal RaisedGuard Raised(int who, Held holds, in GuardValues values, in TiringValues tires)
    {
        RaisedGuard guard = new() { Who = who, Holds = holds, Values = values, Tires = tires, Pose = Form.OnGuard };
        Raises?.Invoke(ref guard);
        return guard;
    }

    /// <summary>What becomes of a blow at a guard that is up, and what the guard pays for it.</summary>
    /// <param name="blow">The blow, which gets the answer.</param>
    /// <param name="usual">Whether the guard covers that side: stopped, or why not.</param>
    /// <param name="costs">What it costs to stop it once the guard is tired.</param>
    /// <param name="own">The breath of whoever guards.</param>
    /// <param name="breath">Its values.</param>
    /// <param name="tires">And those of the guard.</param>
    internal Guarded Answers(ref GuardedBlow blow, Guarded usual, float costs, Breath own, in BreathValues breath, in TiringValues tires)
    {
        (blow.Up, blow.Tired, blow.Fresh) = (own.Up, own.Tired(tires), own.Fresh(tires));
        if (usual == Guarded.Stopped)
        {
            (blow.Stops, blow.Costs) = (1, costs * blow.Tired);
            blow.Breaks = own.Out || own.WouldEmpty(blow.Costs, breath);
        }
        Meets?.Invoke(ref blow);
        own.Pays(blow.Costs, blow.Breaks, breath);
        return blow.Stops >= 1 ? blow.Breaks ? Guarded.Broke : Guarded.Stopped : blow.Stops <= 0 && usual != Guarded.Stopped ? usual : Guarded.Through;
    }
}
