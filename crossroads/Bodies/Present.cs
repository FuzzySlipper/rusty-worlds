using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace Crossroads.Bodily;

/// <summary>What somebody does with a thing that goes into one hand.</summary>
/// <param name="Does">The move they do for it, or null for whoever only carries it.</param>
/// <param name="Into">How far along that is, from 0 to 1. In the middle of it their hand is where the thing is.</param>
/// <param name="Has">Whether they have it.</param>
/// <param name="FromCounter">Whether they take it from where it lies, and not from somebody.</param>
internal readonly record struct Handles(Move? Does, float Into, bool Has, bool FromCounter = false);

/// <summary>Something that goes into one hand, and that one brings to somebody: how it is given, and where the hand is that has it or reaches for it.</summary>
/// <param name="Size">How large it is. X goes along it, from the one who gives it to the other.</param>
/// <param name="Gift">How it is given.</param>
internal sealed record Present(Vector3 Size, Gift Gift)
{
    /// <summary>How long it takes to take it from where it lies, in seconds, and the part of that after which it is in their hand.</summary>
    internal const float TakesUp = 3.2f, Holds = .5f;

    // How far it is from its end to the middle of the fist that holds it there, and how high it is when it goes over.
    private const float Held = .05f, Meets = 1.1f;

    // Where one carries it, and where the near end of it lies on a counter, as whoever has it or stands there sees it.
    private static readonly Vector3 carried = new(.14f, 1.1f, .3f), across = Vector3.Normalize(new(-.8f, .15f, .6f)), lies = new(.1f, 1.065f, .6f);

    private static readonly Color Crust = Color.FromSrgb(.70f, .46f, .22f), LinenWrap = Color.FromSrgb(.78f, .68f, .52f);

    /// <summary>A loaf of bread. Both motions are 3.2 seconds long.</summary>
    internal static Present Loaf { get; } = new(new(.32f, .09f, .11f), new(1.6f, 1.6f, 20, 1.16f));

    /// <summary>A wrapped parcel handed across a shop counter (1.36 m between keeper behind and buyer before a 0.60 m counter).</summary>
    internal static Present Parcel { get; } = new(new(.24f, .11f, .16f), new(1.6f, 1.6f, 45, 1.36f)) { Shade = LinenWrap, OverCounterHeight = 1.13f };

    /// <summary>The colour of the item.</summary>
    internal Color Shade { get; init; } = Crust;

    /// <summary>Optional higher handoff height when passing an item over a 1.0 m counter.</summary>
    internal float? OverCounterHeight { get; init; }

    /// <summary>Where the right hand is. Both hold it alike, each by the end that is theirs, and so it stays where it is when it goes over.</summary>
    /// <param name="handles">What they do with it.</param>
    /// <param name="up">How high their hands get.</param>
    internal Grip Hand(in Handles handles, float up)
    {
        Vector3 rests = carried with { Y = carried.Y * up / Task.Tall };
        if (handles.Does is null) return new(rests, across, handles.Has ? 1 : 0);
        // The nearer to the middle of the move, the nearer the hand is to where the thing is then.
        float near = 1 - MathF.Abs(2 * handles.Into - 1);
        Vector3 there = handles.FromCounter ? lies + new Vector3(0, 0, Held) : new(0, OverCounterHeight ?? Meets, Gift.Apart / 2 - Size.X / 2 + Held);
        // Who holds it out does so well before the other comes for it, and an empty hand goes there and back as the motion has it, but for the last bit.
        float far = handles.Has ? Task.Eased(near / (handles.Does == Move.Gives ? .5f : .6f)) : 1;
        return new(Vector3.Lerp(rests, there, far), Vector3.Normalize(Vector3.Lerp(across, Vector3.UnitZ, far)), handles.Has ? 1 : Task.Eased((near - .6f) / .4f));
    }

    /// <summary>What it is made of as the fist has it that holds it by one end.</summary>
    internal Box Part => new(new(Size.X / 2 - Held, 0, 0), Size, Shade);

    /// <summary>What lies on the counter before somebody who stands there, turned as they are.</summary>
    internal Box Lies(Vector3 feet, float yaw)
    {
        Vector3 ahead = Facing.Forward(yaw), right = new(-ahead.Z, 0, ahead.X);
        return new(feet + right * lies.X + Vector3.UnitY * lies.Y + ahead * (lies.Z + Size.X / 2), new(Size.Z, Size.Y, Size.X), Shade);
    }
}
