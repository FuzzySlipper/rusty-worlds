using System.Text.Json;
using System.Text.Json.Serialization;
using RustyWorlds.Footwork;
using RustyWorlds.Settling;

namespace Crossroads.Bodily;

/// <summary>What Studio wrote down beside a file of motions (<c>.marks.json</c>).</summary>
internal sealed record WrittenMarks(ClipMarks[] Clips)
{
    /// <summary>
    /// A stride with the times at which the motion's own marks have each foot on the ground, instead of those one can only guess from how its ankles and balls go. Where there are
    /// no marks for the clip, or none that a walk could have, it stays as it is.
    /// </summary>
    internal Stride Times(string clip, Stride seen)
    {
        if (Array.Find(Clips, one => one.Name == clip)?.FootContacts is not { } feet) return seen;
        (float Lands, float Lifts) left = Stands(feet.Left, seen, 0), right = Stands(feet.Right, seen, 1);
        return seen with { Lands = new(left.Lands, right.Lands), Lifts = new(left.Lifts, right.Lifts) };
    }

    /// <summary>What lies closer together than this is one time on the ground, as a part of the clip: the flat foot and then its toes.</summary>
    private const float Together = .2f;
    /// <summary>A shorter time than this says nothing. And nobody walks whose feet are down for less than half of it: then the marks have the flat foot only, and not how it leaves the ground.</summary>
    private const float Least = .2f, Walks = .5f;

    /// <summary>A foot that still slides faster than this, in millimetres a second, is not on the ground yet, though it is as low.</summary>
    private const float Slides = 300;

    private static (float Lands, float Lifts) Stands(Contact[] marked, Stride seen, int side)
    {
        Contact[] inOrder = [.. marked.Where(one => one.MaxSlideMmPerSec <= Slides).OrderBy(one => one.StartNorm)];
        (float from, float to) = (0, 0);
        // It begins at each of them in turn and goes round once, because a clip may begin while a foot is down.
        for (int first = 0; first < inOrder.Length; first++)
        {
            (float begins, float ends) = (inOrder[first].StartNorm, inOrder[first].EndNorm);
            for (int next = 1; next < inOrder.Length; next++)
            {
                (Contact other, int round) = (inOrder[(first + next) % inOrder.Length], first + next >= inOrder.Length ? 1 : 0);
                if (other.StartNorm + round - ends > Together) break;
                ends = other.EndNorm + round;
            }
            if (ends - begins > to - from) (from, to) = (begins, ends);
        }
        return to - from is < Least or >= 1 ? (seen.Lands[side], seen.Lifts[side]) : (from % 1, to - from < Walks ? seen.Lifts[side] : to % 1);
    }
}

/// <param name="Duration">How long the motion takes, in seconds.</param>
/// <param name="InterruptWindows">What it says of breaking it off, if anything.</param>
internal sealed record ClipMarks(string Name, FeetMarks? FootContacts, float Duration = 0, InterruptWindow[]? InterruptWindows = null)
{
    /// <summary>The parts of it in which it may be broken off, or null if that is at any moment.</summary>
    internal Part[]? Stops => InterruptWindows is null || Duration <= 0 ? null : InterruptWindow.StopsOf(InterruptWindows, Duration);
}

internal sealed record FeetMarks(Contact[] Left, Contact[] Right);

/// <summary>A time in which a foot is on the ground, as parts of the clip from 0 to 1, and how fast it slides in it at the most.</summary>
internal sealed record Contact(float StartNorm, float EndNorm, float MaxSlideMmPerSec = 0);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(WrittenMarks))]
internal sealed partial class WrittenMarksContext : JsonSerializerContext;
