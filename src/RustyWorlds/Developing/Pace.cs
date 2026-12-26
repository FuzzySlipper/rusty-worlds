using System.Globalization;
using RustyWorlds.Time;

namespace RustyWorlds.Developing;

/// <summary>
/// How fast a developer has the world go: from standing still up to sixty times its pace, and single steps while it stands. Faster is
/// more ordinary steps in one update and never longer ones, so the same things happen as at its own pace.
/// <para>A game that went faster no longer saves itself (<see cref="Meddling"/>), because hours of it pass that nobody played. Slower, or
/// not at all, changes nothing about it.</para>
/// </summary>
/// <example><code>
/// pace.Governs(play);
///
/// // Every update:
/// for (uint i = pace.Steps(play, facts.AdmittedStepCount, facts.HostElapsedSeconds); i &gt; 0 &amp;&amp; play.Goes; i--) Step();
/// </code></example>
/// <param name="meddling">Where it is noted that this game isn't as it was played.</param>
/// <param name="stepSeconds">How long a step is.</param>
public sealed class Pace(Meddling meddling, double stepSeconds = 1.0 / 60)
{
    /// <summary>The fastest, and the most single steps at once.</summary>
    public const double Fastest = 60;
    public const int MostSteps = 3600;

    /// <summary>Its lines in the play time.</summary>
    private const string Stopped = "a developer", Changed = "a developer's speed";

    /// <summary>From which share of the speed it counts as reached. How many steps come in a second varies by one or two.</summary>
    private const double Near = .97;

    private double steps, elapsed;

    /// <summary>What was asked for. 0 is standing still.</summary>
    public double Speed { get; private set; } = 1;

    /// <summary>How many times its own pace it really went, over the last second or so that it ran. A scene with much in it can't be stepped sixty times as fast.</summary>
    public double? Reached { get; private set; }

    /// <summary>Has this decide about a play time. Said once for each one that is made.</summary>
    public void Governs(PlayTime play)
    {
        ArgumentNullException.ThrowIfNull(play);
        play.Holds(Stopped, () => Speed == 0, alsoByHand: false);
        play.Changes(Changed, () => Speed == 0 ? 1 : Speed);
    }

    /// <summary>Has the world go this fast from now on. It returns what to add to the answer (<see cref="Meddling.Did"/>).</summary>
    public string Set(double speed)
    {
        if (!(speed is >= 0 and <= Fastest)) throw new ArgumentOutOfRangeException(nameof(speed));
        if (speed != Speed) Forget();
        Speed = speed;
        return speed > 1 ? meddling.Did("time.speed") : "";
    }

    /// <summary>Has it stand still, but for so many steps. False when something holds the world that no step gets past.</summary>
    public bool Step(PlayTime play, int count)
    {
        ArgumentNullException.ThrowIfNull(play);
        if (count is < 1 or > MostSteps) throw new ArgumentOutOfRangeException(nameof(count));
        Set(0);
        return play.LetPass(count * stepSeconds);
    }

    /// <summary>How many steps to take in this update (<see cref="PlayTime.Steps"/>). Said once in each.</summary>
    /// <param name="play">The play time of the game as it is now.</param>
    /// <param name="admitted">For how many there was time.</param>
    /// <param name="seconds">How long the last update took on the clock on the wall.</param>
    public uint Steps(PlayTime play, uint admitted, double seconds)
    {
        ArgumentNullException.ThrowIfNull(play);
        uint takes = play.Steps(admitted);
        if (!play.Goes) return takes;
        (steps, elapsed) = (steps + takes, elapsed + seconds);
        if (elapsed >= 1) (Reached, steps, elapsed) = (steps * stepSeconds / elapsed, 0, 0);
        return takes;
    }

    /// <summary>Another game begins, at its own pace.</summary>
    public void Begin()
    {
        Speed = 1;
        Forget();
    }

    /// <summary>How fast it goes, and what holds it.</summary>
    public string Says(PlayTime play)
    {
        ArgumentNullException.ThrowIfNull(play);
        string goes = Speed switch
        {
            0 => "The world stands still, and goes on by single steps.",
            1 => "The world goes at its own pace.",
            _ => string.Create(CultureInfo.InvariantCulture, $"The world goes {Speed:0.##} times as fast{(Reached is double reached && reached < Speed * Near ? $", or would: it reaches {reached:0.#} times" : "")}."),
        };
        return WhatHolds(play) is string by && by != Stopped ? $"{goes} Now {by} holds it." : Speed != 0 && !play.Goes ? $"{goes} Now it waits for the player." : goes;
    }

    /// <summary>What holds a world: first whatever not even a single step gets past, such as a menu or loading ground, for a world that a developer stopped is held by them as well.</summary>
    public static string? WhatHolds(PlayTime play)
    {
        ArgumentNullException.ThrowIfNull(play);
        return play.HeldFast ?? play.HeldBy;
    }

    private void Forget() => (Reached, steps, elapsed) = (null, 0, 0);
}
