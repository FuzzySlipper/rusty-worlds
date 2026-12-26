using System.Numerics;

namespace Crossroads.Ring;

/// <summary>How much may come at you at once, which each game chooses.</summary>
/// <param name="Pause">For how long after a hit no shot is meant to hit you, in seconds for each tenth of your health that it took.</param>
/// <param name="AtOnce">How many blows at you may be under way together.</param>
/// <param name="Knows">For how long you know about somebody whom you have seen or heard, in seconds.</param>
/// <param name="UnknownLast">Whether somebody whom you don't know about lets the others go first.</param>
/// <param name="FirstMisses">Whether the first shot of each of them misses.</param>
/// <param name="Near">From how near nobody misses on purpose, in metres, because it would look silly.</param>
internal readonly record struct PressureValues(float Pause, int AtOnce, float Knows, bool UnknownLast, bool FirstMisses, float Near);

/// <summary>
/// The one place that decides who may hurt you next, for blows and for shots (docs/fighting.md, "Whose turn it is"). Where you look decides
/// who comes first, and never how much comes.
/// </summary>
internal sealed class Pressure(RingFight fight)
{
    /// <summary>What is in the picture: as far as this to either side of where you face across the floor, as a cosine.</summary>
    private static readonly float InPicture = MathF.Cos(45 * MathF.PI / 180);

    private PressureValues Values => fight.Values.Pressure;

    /// <summary>How long it is until a shot may hit you again, in seconds.</summary>
    internal float Left { get; private set; }

    /// <summary>Whether you know about him.</summary>
    internal bool Knows(Fighter foe) => foe.SinceKnown < Values.Knows;

    internal void Step(float seconds)
    {
        Left = MathF.Max(0, Left - seconds);
        foreach (Fighter foe in fight.Foes) foe.SinceKnown += seconds;
    }

    /// <summary>Whoever is in the picture, with nothing in between, you know about. Up and down don't count. It takes no time, so it goes for a world that waits as well.</summary>
    internal void Looks(Vector3 way)
    {
        way = way with { Y = 0 };
        // Straight up or down one still faces as before.
        way = way.LengthSquared() < 1e-6f ? fight.Looks : Vector3.Normalize(way);
        foreach (Fighter foe in fight.Foes) if (!Unseen(foe, way) && fight.Free(fight.YourMiddle, foe.Middle)) foe.SinceKnown = 0;
    }

    internal bool Unseen(Fighter foe, Vector3 way) =>
        (foe.Feet - fight.You) with { Y = 0 } is var to && to.LengthSquared() > 1e-4f && Vector3.Dot(Vector3.Normalize(to), way) < InPicture;

    /// <summary>Something has hurt you, and the pause begins. A bigger hit gives a longer one.</summary>
    /// <param name="takes">What share of your health it took.</param>
    internal void Hurt(float takes) => Left = MathF.Max(Left, takes * 10 * Values.Pause);

    /// <summary>
    /// Whether he may begin a blow that would hit so long from now. Two hit points are never too close together, only so many are under way at
    /// once, and somebody whom you don't know about lets the others go first. But he doesn't wait for ever, and if nobody else wants the turn he has it.
    /// </summary>
    /// <param name="foe">Who wants to.</param>
    /// <param name="hitsIn">When it would hit, in seconds.</param>
    /// <param name="late">How long he has been waiting for his turn, in seconds.</param>
    internal bool HasTurn(Fighter foe, float hitsIn, float late)
    {
        int underWay = 0;
        bool goesLast = Values.UnknownLast && !Knows(foe) && late < foe.Values.Waits + foe.Values.WaitsLonger / 2;
        foreach (Fighter other in fight.Foes)
        {
            if (other == foe) continue;
            if (goesLast && other.WantsTurn && Knows(other)) return false;
            if (other.HurtsIn is not float his) continue;
            if (MathF.Abs(his - hitsIn) < fight.Values.Apart) return false;
            if (!other.Kind.Shoots) underWay++;
        }
        foreach (Shot shot in fight.Shots) if (shot.HurtsIn is float comes && MathF.Abs(comes - hitsIn) < fight.Values.Apart) return false;
        return underWay < Values.AtOnce;
    }

    /// <summary>Why a shot that he settles now can't be meant to hit you, or null if it may.</summary>
    /// <param name="foe">Who shoots.</param>
    /// <param name="hitsIn">When it would hit, in seconds.</param>
    internal string? Spares(Fighter foe, float hitsIn)
    {
        if (Left > 0) return "you had just been hit";
        // Shots that are loosed together are one attack, and one of them may hit.
        foreach (Shot shot in fight.Shots) if (shot.HurtsIn is not null) return Another;
        foreach (Fighter other in fight.Foes)
        {
            if (other == foe || other.HurtsIn is not float his) continue;
            if (other.Kind.Shoots) return Another;
            if (MathF.Abs(his - hitsIn) < fight.Values.Apart) return "a blow was about to hit you";
        }
        return Values.FirstMisses && !foe.HasShot ? First : null;
    }

    internal const string First = "it was his first at you";
    private const string Another = "another shot was meant to hit you";

    internal string Everything => $"{Left:R}";
}
