using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace Crossroads.Bodily;

/// <summary>Crates that lie in a row on one side of a place of work and belong on the other: how one is taken up and held, and where each of them lies.</summary>
/// <param name="Size">How large one is, as whoever takes it up sees it.</param>
/// <param name="Load">How long it takes to take one up and put it down.</param>
/// <param name="Many">How many there are.</param>
internal sealed record Haulage(Vector3 Size, Load Load, int Many)
{
    /// <summary>How fast one walks with it, in metres a second.</summary>
    internal const float Walks = 1.1f;

    /// <summary>For how long one stands before it until one bends down, in seconds, so that both feet are on the ground.</summary>
    internal const float Stands = 1;

    // How far each row is to the side of whoever stands at the place, how far apart two crates in it are, and how far before one somebody stands who takes it up.
    private const float Aside = 3.2f, Apart = .52f, Before = .5f;

    // The part of the motion in which the hands are on the ground, and by when it is up and before the belly.
    private const float Grips = .28f, Lifts = .4f, IsUp = .9f, ComesClose = .55f;

    private static readonly Color Wood = Color.FromSrgb(.56f, .42f, .26f), Beans = Color.FromSrgb(.36f, .5f, .24f);
    private static readonly Haulage crates = new(new(.42f, .3f, .34f), new(3.1f, 2.7f, .36f, .64f), 6);

    /// <summary>What there is to carry at a place by its name in the plan of the town, or null.</summary>
    internal static Haulage? Of(string? place) => place == "beans -20" ? crates : null;

    /// <summary>How many of them are to be on the far side at an hour of the day: one after the other goes there in the morning and comes back in the afternoon.</summary>
    internal int Due(double hour)
    {
        int By(double from) => Math.Clamp((int)Math.Floor((hour - from + 1e-6) / 4 * Many) + 1, 0, Many);
        return By(8) - By(13);
    }

    /// <summary>Where one of them lies on the ground, turned as whoever stands before it.</summary>
    /// <param name="at">Where one stands who works at the place.</param>
    /// <param name="isThere">Whether it is on the far side.</param>
    internal static Spot Lies(in Spot at, int which, bool isThere)
    {
        float yaw = MathF.IEEERemainder(at.Yaw + (isThere ? MathF.PI / 2 : -MathF.PI / 2), MathF.Tau);
        return new(at.Place, at.Feet + Facing.Forward(yaw) * Aside - Facing.Forward(at.Yaw) * (Apart * which), yaw);
    }

    /// <summary>Where one stands to take up or put down what lies there,</summary>
    internal static Spot StandsAt(in Spot lies) => lies with { Feet = lies.Feet - Facing.Forward(lies.Yaw) * Before };

    /// <summary>and where it lies if one puts it down where one stands.</summary>
    internal static Spot PutBy(in Spot stands) => stands with { Feet = stands.Feet + Facing.Forward(stands.Yaw) * Before };

    /// <summary>How far along the motion of lifting somebody is. Putting it down is the same backwards.</summary>
    internal static float Along(in Hauling hauls) => hauls.Stage switch { Hauls.TakesUp => hauls.Into, Hauls.Carries => 1, Hauls.PutsDown => 1 - hauls.Into, _ => 0 };

    /// <summary>Where the middle of it is between the hands, as whoever has it sees it.</summary>
    /// <param name="along">How far along the lifting is.</param>
    /// <param name="up">How high their hands get.</param>
    internal Vector3 Held(float along, float up)
    {
        float high = Task.Eased((along - Lifts) / (IsUp - Lifts)), close = Task.Eased((along - ComesClose) / (IsUp - ComesClose));
        return new(0, Size.Y / 2 + (.98f * up / Task.Tall - Size.Y / 2) * high, Before + (.24f + Size.Z / 2 - Before) * close);
    }

    /// <summary>Where the hands are: flat on both sides of it, with the thumbs up and ahead, so that it stays level whichever way the arms come.</summary>
    internal (Grip Right, Grip Left) Hands(in Hauling hauls, float up)
    {
        float along = Along(hauls), weight = Task.Eased(along / Grips);
        Vector3 side = new(Size.X / 2 + .02f, .07f, -.03f), at = Held(along, up);
        Grip right = new(at + side, Vector3.Normalize(new(0, 1, 1)), weight, Fingers: Vector3.Normalize(new(0, -1, 1)));
        return (right, right with { At = at + side with { X = -side.X } });
    }

    /// <summary>What it is made of, about its middle.</summary>
    internal Box[] Parts { get; } = [new(default, Size, Wood), new(Vector3.UnitY * (Size.Y / 2 + .004f), new(Size.X - .05f, .03f, Size.Z - .05f), Beans)];
}
