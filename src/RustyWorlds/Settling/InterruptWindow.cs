namespace RustyWorlds.Settling;

/// <summary>
/// A time in a motion, and what whoever makes it says about breaking it off there. The names are those of <c>interruptWindows</c> in the <c>.marks.json</c> that comes with a file of motions, so a
/// game that reads one gets them as they are.
/// </summary>
/// <param name="StartSec">When it begins, in seconds,</param>
/// <param name="EndSec">and when it ends.</param>
/// <param name="Policy">With <see cref="Finishes"/> it has to be gone through to its end. With anything else it can be broken off.</param>
public readonly record struct InterruptWindow(float StartSec, float EndSec, string Policy)
{
    /// <summary>What a motion says of a time in which nobody stops, such as that of a hammer on its way down.</summary>
    public const string Finishes = "commit_then_ack";

    /// <summary>The parts of a motion in which it may be broken off, for <see cref="Piece.Stops"/>: all but those that have to be gone through. Null if there are none of those.</summary>
    /// <param name="windows">What the marks say of this motion.</param>
    /// <param name="lasts">How long it takes once, in seconds.</param>
    public static Part[]? StopsOf(IEnumerable<InterruptWindow> windows, float lasts)
    {
        List<Part> stops = [];
        float free = 0;
        bool finishes = false;
        foreach (InterruptWindow window in windows.Where(one => one.Policy == Finishes && one.EndSec > one.StartSec).OrderBy(one => one.StartSec))
        {
            finishes = true;
            if (window.StartSec > free) stops.Add(new(free / lasts, window.StartSec / lasts));
            free = MathF.Max(free, window.EndSec);
        }
        if (!finishes) return null;
        if (free < lasts) stops.Add(new(free / lasts, 1));
        return [.. stops];
    }
}
