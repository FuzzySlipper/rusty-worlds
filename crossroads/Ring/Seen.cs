using System.Numerics;

namespace Crossroads.Ring;

/// <summary>What became of a blow.</summary>
internal enum Came { UnderWay, Blade, Smear, Missed, WallBetween, BrokenOff }

/// <summary>One moment of a blow, seen from above.</summary>
/// <param name="At">When, in seconds from the start of the warning.</param>
/// <param name="Foe">Where he stands.</param>
/// <param name="Yaw">Which way he faces.</param>
/// <param name="Reaches">How far the blow counts at that moment.</param>
/// <param name="Hand">Where his hand is.</param>
/// <param name="Tip">Where the tip of the weapon is.</param>
/// <param name="You">Where you stand.</param>
/// <param name="Looks">Which way you look.</param>
internal readonly record struct Moment(double At, Vector2 Foe, float Yaw, float Reaches, Vector2 Hand, Vector2 Tip, Vector2 You, float Looks);

/// <summary>One blow of an enemy from its warning to its hit point, with all that decided it. It is what the look from above shows.</summary>
internal sealed class Seen(int number, Blow blow, FoeValues foe, int by)
{
    /// <summary>In the way of Dark Messiah, how far from where he faces you may be to either side, in radians.</summary>
    internal const float ToEitherSide = 72 * MathF.PI / 180;

    internal int Number => number;
    internal Blow Blow => blow;

    /// <summary>His values as they were when it began. A slider that is moved meanwhile counts from the next blow on.</summary>
    internal FoeValues Foe => foe;
    internal Curve Curve { get; } = foe.Curves[blow];

    /// <summary>Which of them struck it.</summary>
    internal int By => by;
    internal List<Moment> Moments { get; } = [];

    /// <summary>When he committed himself, or null before that.</summary>
    internal double? Committed { get; set; }
    internal Came Came { get; set; }

    /// <summary>When it met you, or was over, and how far ahead of him and to his right you were then.</summary>
    internal double Ended { get; set; }
    internal float Ahead { get; set; }
    internal float Aside { get; set; }

    /// <summary>What became of it, in a sentence.</summary>
    internal string Says
    {
        get
        {
            string side = Aside < 0 ? "left" : "right";
            float beside = MathF.Abs(Aside) - Curve.ToSide, beyond = Ahead - Curve.Climax;
            if (Foe.Counts == Counts.AimedAtYou && Came is (Came.Smear or Came.Missed))
            {
                float far = MathF.Sqrt(Ahead * Ahead + Aside * Aside);
                return Came == Came.Smear ? $"Hit. It was aimed at you as you stood at the hit point, {far:0.00} m from him." : far > Curve.Climax ? $"Missed. You were {Centimetres(far - Curve.Climax)} too far away." : "Missed. You were beside or behind him.";
            }
            return Came switch
            {
                Came.UnderWay => "It is still under way.",
                Came.BrokenOff => "You broke it off before it came down.",
                Came.Blade => $"Hit by the blade itself{Early}. You were {Ahead:0.00} m from him.",
                Came.Smear => $"Hit by the smear{Early}. You were {Centimetres(-beside)} inside the strip, and {Ahead:0.00} m from him.",
                Came.WallBetween => "Missed. Something solid stood between him and you.",
                _ when Ahead <= 0 => "Missed. You were beside or behind him.",
                _ when beside > 0 && beyond > 0 => $"Missed. You were {Centimetres(beside)} too far to his {side}, and {Centimetres(beyond)} too far away.",
                _ when beside > 0 => $"Missed. You were {Centimetres(beside)} too far to his {side}.",
                _ => $"Missed. You were {Centimetres(beyond)} too far away.",
            };
        }
    }

    private string Early => foe.HitsAt - Ended is > .005 and double early ? $", {early:0.00} s before the hit point" : "";
    private static string Centimetres(float metres) => $"{MathF.Max(0, metres) * 100:0} cm";
}
