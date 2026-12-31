using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;

namespace Crossroads.Bodily;

/// <summary>A pump with a long bar on each side of it that goes up on one side while it goes down on the other: where the bar is, and where the hands are of whoever has it.</summary>
internal static class Pumping
{
    /// <summary>How long one stroke takes, down and up again, in seconds, and how far ahead of those who pump the bar is, in metres.</summary>
    internal const double Takes = 1.2;
    internal const float Ahead = .5f;

    // How high the middle of its way is, how far it goes from there, and how far each hand is from the middle of whoever pumps, in metres. And when in the motion the hands are lowest.
    private const float Middle = 1.08f, Goes = .16f, Apart = .17f, Lowest = .31f;

    /// <summary>How far along their stroke those on one side are.</summary>
    /// <param name="other">Whether it is the other side, which is up when this one is down.</param>
    internal static float Into(double now, bool other) => (float)((now / Takes + (other ? .5 : 0)) % 1);

    /// <summary>How high the bar is.</summary>
    /// <param name="much">How far it goes, from 0 while nobody pumps to 1.</param>
    internal static float High(float into, float much) => Middle - Goes * much * MathF.Cos((into - Lowest) * MathF.Tau);

    /// <summary>Where both hands are: on the bar from above, with the thumbs to each other.</summary>
    internal static (Grip Right, Grip Left) Hands(float high)
    {
        Grip right = new(new(Apart, high, Ahead), -Vector3.UnitX, Fingers: new(0, -.2f, 1));
        return (right, right with { At = right.At with { X = -Apart }, Along = Vector3.UnitX });
    }
}

/// <summary>A bucket that hangs from the right hand, and is thrown empty with both.</summary>
internal static class Pail
{
    /// <summary>How long it takes until the water leaves it, and then until it hangs there again, in seconds.</summary>
    internal const float Swings = .9f, Follows = .6f;

    // When it is furthest back and when it is highest, as parts of the whole.
    private const float Back = .37f, Flies = Swings / (Swings + Follows), Highest = .77f, Hangs = .98f;

    // The same two moments of the motion: when the arms are back and when they come ahead. There they take longer.
    private const float BackInMotion = .41f, FliesInMotion = .64f;

    // How far below the hand its rim is, how high and how wide it is, and how far it is tipped when the water leaves it, in metres and radians.
    private const float Bail = .13f, High = .25f, Wide = .25f, Tipped = 1.25f;

    private static readonly Color Wood = Color.FromSrgb(.45f, .33f, .22f), Iron = Color.FromSrgb(.27f, .28f, .31f), Water = Color.FromSrgb(.45f, .62f, .74f);

    private static readonly Grip hangs = new(new(.29f, .76f, .05f), Vector3.UnitZ, Fingers: -Vector3.UnitY);
    private static readonly Task throws = new(Move.ThrowsWater)
    {
        Swings = true,
        Goes =
        [
            new(0, hangs),
            new(Back, new(new(.5f, .92f, .02f), Vector3.Normalize(new(-.5f, 0, .85f)), Fingers: new(0, -1, .3f))),
            new(Flies, new(new(.1f, 1.18f, .6f), Vector3.Normalize(new(-1, 0, .1f)), Fingers: new(0, -.3f, 1))),
            new(Highest, new(new(.06f, 1.32f, .6f), Vector3.Normalize(new(-1, 0, .1f)), Fingers: new(0, .1f, 1))),
            new(Hangs, hangs),
        ],
    };

    /// <summary>How far along the throw is after so many seconds,</summary>
    private static float Far(float seconds) => Math.Clamp(seconds / (Swings + Follows), 0, 1);

    /// <summary>and how far along its motion.</summary>
    internal static float Into(float seconds) => Far(seconds) switch
    {
        < Back and var far => far / Back * BackInMotion,
        < Flies and var far => BackInMotion + (far - Back) / (Flies - Back) * (FliesInMotion - BackInMotion),
        var far => FliesInMotion + (far - Flies) / (1 - Flies) * (1 - FliesInMotion),
    };

    /// <summary>Where both hands are, and how far the bucket is tipped ahead.</summary>
    /// <param name="seconds">How long ago they began to throw, or null while they only carry it.</param>
    /// <param name="up">How high their hands get.</param>
    internal static (Grip Right, Grip Left, float Tips) Hands(float? seconds, float up)
    {
        if (seconds is not { } since) return (hangs, default, 0);
        float far = Far(since), tips = Tipped * Task.Eased((far - Back) / (Flies - Back)) * (1 - Task.Eased((far - Highest) / (Hangs - Highest)));
        float holds = Task.Eased(far / Back) * (1 - Task.Eased((far - Highest) / (Hangs - Highest)));
        Grip right = throws.At(far, up).Right;
        // The left hand is flat on the side of it that is nearer to them.
        (Vector3 rim, Vector3 ahead) = (new(0, MathF.Cos(tips), MathF.Sin(tips)), new(0, -MathF.Sin(tips), MathF.Cos(tips)));
        Grip left = new(right.At - rim * (Bail + .07f) - Vector3.UnitX * (Wide / 2 + .02f), Vector3.Normalize(rim + ahead), holds, Fingers: Vector3.Normalize(ahead - rim));
        return (right, left, tips);
    }

    /// <summary>What it is made of, as somebody has it before them who holds it upright, from the hand it hangs from.</summary>
    internal static Box[] Full { get; } = Made(true);

    /// <summary>The same without water.</summary>
    internal static Box[] Empty { get; } = Made(false);

    private static Box[] Made(bool full)
    {
        const float middle = -Bail - High / 2, thick = .02f, side = (Wide - thick) / 2;
        return
        [
            new(new(side, middle, 0), new(thick, High, Wide), Wood), new(new(-side, middle, 0), new(thick, High, Wide), Wood),
            new(new(0, middle, side), new(Wide, High, thick), Wood), new(new(0, middle, -side), new(Wide, High, thick), Wood),
            // Its bottom, or the water in it.
            new(new(0, full ? -Bail - .04f : -Bail - High + thick, 0), new(Wide - thick, thick, Wide - thick), full ? Water : Wood),
            // It hangs from two rods and a grip.
            new(new(0, -Bail / 2, side), new(.012f, Bail, .012f), Iron), new(new(0, -Bail / 2, -side), new(.012f, Bail, .012f), Iron), new(default, new(.02f, .02f, Wide), Iron),
        ];
    }
}
