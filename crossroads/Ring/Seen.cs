using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>What became of a blow.</summary>
internal enum Came { UnderWay, Blade, Smear, Missed, WallBetween, BrokenOff, Stopped, Broke, Shot, AnotherOne, Lowered }

/// <summary>One moment of a blow, seen from above.</summary>
/// <param name="At">When, in seconds from the start of the warning.</param>
/// <param name="Foe">Where he stands.</param>
/// <param name="Yaw">Which way he faces.</param>
/// <param name="Reaches">How far the blow counts at that moment.</param>
/// <param name="Hand">Where his hand is.</param>
/// <param name="Tip">Where the tip of the weapon is.</param>
/// <param name="You">Where you stand.</param>
/// <param name="Looks">Which way you look.</param>
/// <param name="Far">For a swing from the side, how far the blade's own line counts, and for any other his hand.</param>
/// <param name="Front">And how far the front counts that runs ahead of the blade.</param>
/// <param name="Guard">How far up your guard is, from 0 to 1.</param>
/// <param name="Counts">Whether it would stop a blow then.</param>
/// <param name="Tired">How tired it is, from 0, fresh, to 1, or null if it is one that doesn't tire.</param>
internal readonly record struct Moment(double At, Vector2 Foe, float Yaw, float Reaches, Vector2 Hand, Vector2 Tip, Vector2 You, float Looks, Vector2 Far, Vector2 Front, float Guard, bool Counts, float? Tired)
{
    /// <summary>The others at that moment.</summary>
    internal IReadOnlyList<Other> Around { get; init; } = [];

    /// <summary>Whether you know about him, and how long no shot may hit you yet, in seconds.</summary>
    internal bool Knows { get; init; }
    internal float Pause { get; init; }
}

/// <summary>Another of them, as he is seen from above.</summary>
/// <param name="Knows">Whether you know about him.</param>
/// <param name="Strikes">Whether he has a blow or a shot under way.</param>
internal readonly record struct Other(Vector2 At, bool Knows, bool Strikes);

/// <summary>Which condition kept a blow from meeting you, and by how much.</summary>
/// <param name="Beside">Whether you were too far to one side, and not too far off.</param>
/// <param name="Metres">By how much, unless it goes by the angle.</param>
/// <param name="Degrees">By how much of an angle.</param>
/// <param name="Aside">How far to his right you were.</param>
/// <param name="Off">How far from straight ahead of him you were, in degrees, where the angle decided.</param>
internal readonly record struct Short(bool Beside, float? Metres, float? Degrees, float Aside, float? Off);

/// <summary>One blow of an enemy from its warning to its hit point, with all that decided it. It is what the look from above shows.</summary>
internal sealed class Seen(int number, Blow blow, FoeValues foe, int by, JsonObject values)
{
    /// <summary>In the way of Dark Messiah, how far from where he faces you may be to either side, in radians.</summary>
    internal const float ToEitherSide = 72 * MathF.PI / 180;

    internal int Number => number;
    internal Blow Blow => blow;

    /// <summary>His values as they were when it began. A slider that is moved meanwhile counts from the next blow on.</summary>
    internal FoeValues Foe => foe;
    /// <summary>
    /// And all the values as they were then, for whoever says later that this blow was wrong. Only your own are those from its end, with
    /// what is in your hands: your guard goes by them at once, and here have to be the ones that decided.
    /// </summary>
    internal JsonObject Values => values;

    /// <summary>How far to either side your guard covered you, in degrees, and whether it was only a chance.</summary>
    internal float Covers => (float)(double)values[RingValues.You]!["guard.covers"]!;
    internal bool Diced => (bool)values[RingValues.You]!["dagger.dice"]!;
    internal BlowCurve Curve { get; } = foe.Curves[blow];

    /// <summary>Which of them struck it.</summary>
    internal int By => by;
    internal List<Moment> Moments { get; } = [];

    /// <summary>When he committed himself, or null before that.</summary>
    internal double? Committed { get; set; }

    // What only the log of blows wants. It is null while that is off.

    /// <summary>Where you stood when he committed himself, and whether it would have met you there.</summary>
    internal Vector3? YouThen { get; set; }
    internal bool WouldHaveMet { get; set; }

    /// <summary>What the last check of a blow that didn't meet you found.</summary>
    internal Short? Short { get; set; }

    /// <summary>What solid thing it would have met you through, if it did at any moment.</summary>
    internal SpatialHit? Wall { get; set; }

    /// <summary>Who stood in the way when he lowered his weapon.</summary>
    internal Fighter? InTheWay { get; set; }
    internal Came Came { get; set; }

    /// <summary>When it met you, or was over, and how far ahead of him and to his right you were then.</summary>
    internal double Ended { get; set; }
    internal float Ahead { get; set; }
    internal float Aside { get; set; }

    // Your guard, by the time of the blow. Something can still come within a second after it, which says how late you were.

    /// <summary>When it began, by the clock of the fight, and its hit point.</summary>
    internal double Started { get; init; }
    internal double Over => foe.HitsAt;

    /// <summary>When you asked for your guard and when it began to count, or null. Below 0 is before the blow.</summary>
    internal double? Asked { get; set; }
    internal double? Counted { get; set; }

    /// <summary>What became of the blow at your guard, how far to your right he stood of where you looked, in degrees, and what kept your guard down.</summary>
    internal Guarded Guard { get; set; }
    internal float GuardOff { get; set; }

    /// <summary>How it stopped the blow, or null if it didn't, and how tired it was at the end of it, from 0 to 1, or null if it doesn't tire.</summary>
    internal Stopped? Stopped { get; set; }
    internal float? Tired { get; set; }

    /// <summary>What share of a blow it took that it let through, and what was wrong with it, to go on from "you had your".</summary>
    internal float Took { get; set; }
    internal string? Why { get; set; }

    /// <summary>For a shot, where it is aimed and whether it is meant to hit you, from when he has settled that.</summary>
    internal Aimed? Shot { get; set; }

    /// <summary>When it ceased to count again, or null.</summary>
    internal double? Down { get; set; }
    internal bool GuardIsUp => Counted is not null && Down is null;
    internal string? HeldBack { get; set; }

    /// <summary>Everything about your guard while the blow lasted, with its moments.</summary>
    internal List<(double At, string What)> Keys { get; } = [];

    /// <summary>How far to his right you were when he committed himself. Where you went from there, you went during the blow.</summary>
    internal float Began { get; set; }

    /// <summary>How near a swing from the side came to your body, in metres, with 0 for a touch, and whether it was too short then and not beside you.</summary>
    internal float Gap { get; private set; } = float.PositiveInfinity;
    internal bool Beyond { get; private set; }

    internal void Nears(float gap, bool beyond)
    {
        if (gap < Gap) (Gap, Beyond) = (MathF.Max(0, gap), beyond);
    }

    internal void Restore(double? committed, float began, float gap, bool beyond, Aimed? shot, Came came = Came.UnderWay, double ended = 0, float ahead = 0, float aside = 0) =>
        (Committed, Began, Gap, Beyond, Shot, Came, Ended, Ahead, Aside) = (committed, began, gap, beyond, shot, came, ended, ahead, aside);

    /// <summary>Less than this to one side is no step, in metres.</summary>
    private const float AStep = .15f;

    /// <summary>What became of it, in a sentence, and what your guard had to do with it.</summary>
    internal string Says => Struck + (OfYourGuard is "" ? "" : $" {OfYourGuard}");

    /// <summary>The same on two lines, for a screen.</summary>
    internal string Lines => Struck + (OfYourGuard is "" ? "" : $"\n{OfYourGuard}");

    private static string Seconds(double much) => $"{Math.Max(.01, much):0.00} s";

    /// <summary>Why your guard didn't stop a blow that hit you, or nothing if you never asked for it.</summary>
    private string OfYourGuard
    {
        get
        {
            if (Came is not (Came.Blade or Came.Smear) && (Came != Came.Shot || Guard != Guarded.Through)) return "";
            if (Guard == Guarded.Aside) return $"Your guard was up, but he stood {MathF.Abs(GuardOff):0} degrees to your {(GuardOff < 0 ? "left" : "right")}, and it covers {Covers:0}.";
            if (Guard == Guarded.Dice) return "Your guard was up, but the dice went against it.";
            if (Guard == Guarded.Through) return $"{(Took > 0 ? $"Your guard took {Took * 100:0} percent of it." : Why is null ? "Your guard was up, but it doesn't stop that." : "")}{(Why is string wrong ? $"{(Took > 0 ? " " : "")}You had your {wrong}." : "")}";
            if (Asked is not double asked) return "";
            if (Down is double down && down >= asked && down <= Over) return $"Your guard was down again {Seconds(Over - down)} before the hit point{(HeldBack is string back ? $": {back}" : "")}.";
            string why = HeldBack is string held ? held
                : asked > Over ? $"you asked for it {Seconds(asked - Over)} after the hit point"
                : $"you asked for it only {Seconds(Over - asked)} before the hit point";
            return Counted is double counted && counted > Over ? $"Your guard was {Seconds(counted - Over)} late: {why}." : $"Your guard didn't come up: {why}.";
        }
    }

    private string Struck
    {
        get
        {
            if (blow == Blow.Shot && Came is not (Came.UnderWay or Came.BrokenOff or Came.Stopped or Came.Broke)) return OfAShot;
            string side = Aside < 0 ? "left" : "right";
            float beside = MathF.Abs(Aside) - Curve.ToSide, beyond = Ahead - Curve.Climax;
            if (Foe.Counts == Counts.AimedAtYou && Came is (Came.Smear or Came.Missed))
            {
                float far = MathF.Sqrt(Ahead * Ahead + Aside * Aside);
                return Came == Came.Smear ? $"Hit. It was aimed at you as you stood at the hit point, {far:0.00} m from him." : far > Curve.Climax ? $"Missed. You were {Centimetres(far - Curve.Climax)} too far away." : "Missed. You were beside or behind him.";
            }
            int from = Swing.SideOf(blow);
            if (from != 0 && Came is Came.Blade or Came.Smear or Came.Missed && Foe.Counts != Counts.AimedAtYou) return OfASwing((Aside - Began) * from);
            return Came switch
            {
                Came.UnderWay => "It is still under way.",
                Came.BrokenOff => "You broke it off before it came down.",
                Came.Stopped => $"Your guard stopped it{Stopped?.Says}.{(Counted is double since ? $" It was up {Seconds(Over - since)} before the hit point." : "")}{(Stopped?.Opens > 0 ? " His weapon was turned aside, and he is open." : "")}",
                Came.Broke => "Your guard stopped it and broke: that took the last of your breath.",
                Came.Blade => $"Hit by the blade itself{Early}. You were {Ahead:0.00} m from him.",
                Came.Smear => $"Hit by the smear{Early}. You were {Centimetres(-beside)} inside the lane, and {Ahead:0.00} m from him.",
                Came.WallBetween => "Missed. Something solid stood between him and you.",
                _ when Ahead <= 0 => "Missed. You were beside or behind him.",
                _ when beside > 0 && beyond > 0 => $"Missed. You were {Centimetres(beside)} too far to his {side}, and {Centimetres(beyond)} too far away.",
                _ when beside > 0 => $"Missed. You were {Centimetres(beside)} too far to his {side}.",
                _ => $"Missed. You were {Centimetres(beyond)} too far away.",
            };
        }
    }

    /// <summary>What became of a shot.</summary>
    private string OfAShot
    {
        get
        {
            string what = foe.Kind.Holds == Held.Gun ? "ball" : "arrow";
            return Came switch
            {
                Came.Shot when Shot!.Spared is string why => $"Hit. The {what} was meant to miss, because {why}, but you ran into it.",
                Came.Shot => $"Hit by the {what}. It was aimed where you would be.",
                Came.AnotherOne => $"The {what} hit another of them.",
                Came.Lowered => "He lowered it again, because somebody stood in the way.",
                Came.WallBetween => "Missed. Something solid stood between him and you.",
                _ when Shot!.Spared is string why => $"It was meant to miss, because {why}. It came no nearer to you than {Centimetres(Gap)}.",
                _ => $"Missed. It was meant to hit you, and you got out of its way by {Centimetres(Gap)}.",
            };
        }
    }

    /// <summary>What became of a swing from the side.</summary>
    /// <param name="into">How far you went toward where it came from, and below 0 how far you went with it.</param>
    private string OfASwing(float into)
    {
        if (Came != Came.Missed)
            return $"Hit by the {(Came == Came.Blade ? "blade itself" : "smear")}{Early}. " + (into > AStep ? $"You stepped into the swing, by {Centimetres(into)}."
                : into < -AStep ? $"You went with the swing, but only {Centimetres(-into)}." : $"You were {MathF.Sqrt(Ahead * Ahead + Aside * Aside):0.00} m from him.");
        if (Beyond) return $"Missed. {(into < -AStep ? "You went with the swing, and it" : "It")} passed {Centimetres(Gap)} in front of you.";
        return into < -AStep ? $"Missed. You went with the swing, and it ended {Centimetres(Gap)} short of you." : $"Missed. It passed {Centimetres(Gap)} beside you, to his {(Aside < 0 ? "left" : "right")}.";
    }

    private string Early => foe.HitsAt - Ended is > .005 and double early ? $", {early:0.00} s before the hit point" : "";
    private static string Centimetres(float metres) => $"{MathF.Max(0, metres) * 100:0} cm";
}
