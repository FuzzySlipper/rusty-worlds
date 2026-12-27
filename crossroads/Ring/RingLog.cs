using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>What came of your blow at one of them, or how near it came.</summary>
/// <param name="By">By how much it passed him, in metres.</param>
/// <param name="Short">Whether it ended before him.</param>
/// <param name="Wall">What stood between, if anything did.</param>
internal readonly record struct Passed(Fighter Foe, float By, bool Short, SpatialHit Wall);

/// <summary>
/// Puts every blow and shot of the ring into the log of blows, with the figures that decided it. The ring decides its blows itself, by lanes and
/// smears and guards, so this is also how a game does that whose fighting isn't that of Worlds. It is only asked while the log is on.
/// </summary>
internal static class RingLog
{
    /// <summary>The ring's own reasons, beside those of Worlds.</summary>
    internal const string Guarded = "guarded", LetOff = "let off", Lowered = "lowered";

    internal const string You = "you";

    /// <summary>How high above the floor the outline of a blow is drawn, in metres.</summary>
    private const float High = 1;

    /// <summary>His blow, which is over.</summary>
    internal static LoggedStrike Of(Fighter foe, Seen seen, Vector3 you)
    {
        Vector3 from = foe.Middle;
        bool falls = seen.Came is not (Came.BrokenOff or Came.Lowered), aimed = seen.Foe.Counts == Counts.AimedAtYou;
        LoggedStrike one = Begun(foe, seen, you) with
        {
            From = from, To = from + foe.Ahead * (falls ? seen.Curve.Climax : seen.Curve.Drawn), HalfArc = falls && aimed ? Seen.ToEitherSide : 0, Outline = falls && !aimed ? Outline(foe, seen) : null,
        };
        return seen.Came switch
        {
            Came.BrokenOff => one with { Why = WhyMissed.BrokenOff, Also = "because you struck him" },
            Came.Lowered => one with { Why = Lowered, Also = "because somebody stood in the way" },
            Came.Stopped or Came.Broke => one with { Why = Guarded, Also = seen.Came == Came.Broke ? "and that broke the guard" : null },
            Came.Blade or Came.Smear => one with { Struck = [new(You, seen.Foe.Takes * 100)] },
            // At some moment it would have met you, had that not been there.
            _ when seen.Wall is SpatialHit wall => one with { Why = WhyMissed.Between, Between = RingScene.Solid(wall.Point), StoppedAt = wall.Point },
            _ => Missed(one, seen),
        };
    }

    /// <summary>His shot, which has come to its end.</summary>
    internal static LoggedStrike Of(Shot shot, Vector3 you, Fighter? another)
    {
        Seen seen = shot.Seen;
        LoggedStrike one = Begun(shot.By, seen, you) with { IsShot = true, From = shot.From, To = shot.At };
        string? spared = seen.Shot!.Spared;
        return seen.Came switch
        {
            Came.Stopped or Came.Broke => one with { Why = Guarded },
            Came.Shot => one with { Struck = [new(You, seen.Foe.Takes * 100)] },
            // It was never meant to hit you, whatever it met then.
            _ when spared is not null => one with { Why = LetOff, Also = $"because {spared}", Metres = Near(seen), Struck = another is null ? [] : [new(RingScene.NameOf(another.Number), 0)] },
            Came.AnotherOne => one with { Struck = [new(RingScene.NameOf(another!.Number), 0)], Why = WhyMissed.Between, Between = RingScene.NameOf(another.Number), StoppedAt = shot.At },
            Came.WallBetween => one with { Why = WhyMissed.Between, Between = RingScene.Solid(shot.At), StoppedAt = shot.At },
            _ => Stepped(one with { Why = WhyMissed.Beside, Metres = Near(seen), Side = Side(Vector3.Dot(you - shot.From, new(-shot.Way.Z, 0, shot.Way.X))) }),
        };
    }

    /// <summary>Your own blow. It is meant for nobody but whoever is under the crosshair, so a miss says who was nearest to that.</summary>
    internal static LoggedStrike Yours(string with, Vector3 eyes, Vector3 end, IReadOnlyList<Hit> struck, Fighter? guarded, bool broke, Passed? nearest)
    {
        LoggedStrike one = new() { By = You, With = with, WasMeant = false, From = eyes, To = end, Struck = struck };
        if (struck.Count > 0) return one;
        if ((guarded ?? nearest?.Foe) is not { } foe) return one with { Why = WhyMissed.Nobody };
        one = one with { Whom = RingScene.NameOf(foe.Number), Stood = foe.Feet, Body = foe.Kind.Body };
        if (guarded is not null) return one with { WasMeant = true, Why = Guarded, Also = broke ? "and that broke the guard" : null };
        Passed past = nearest!.Value;
        return past.Wall.Present ? one with { Why = WhyMissed.Between, Between = RingScene.Solid(past.Wall.Point), StoppedAt = past.Wall.Point }
            : one with { Why = past.Short ? WhyMissed.TooFar : WhyMissed.Beside, Metres = past.By, Side = past.Short ? null : Side(Vector3.Dot(foe.Feet - eyes, new(eyes.Z - end.Z, 0, end.X - eyes.X))) };
    }

    internal static LoggedStrike YoursBrokenOff(string with, Vector3 eyes, Vector3 way) => new() { By = You, With = with, WasMeant = false, From = eyes, To = eyes + way * .5f, Why = WhyMissed.BrokenOff, Also = "because you guarded instead" };

    private static LoggedStrike Begun(Fighter foe, Seen seen, Vector3 you) => new()
    {
        By = RingScene.NameOf(foe.Number), With = Words.Of(seen.Blow).Says.ToLowerInvariant(), Whom = You, From = default, To = default,
        // He commits himself to where you are then, so whatever has changed since, you did.
        Stood = you, StoodFirst = seen.Committed is null ? null : seen.YouThen, Body = RingFight.Body,
    };

    /// <summary>By the figures with which it was decided: how far ahead of him and beside him you were, or how near a swing came.</summary>
    private static LoggedStrike Missed(LoggedStrike one, Seen seen)
    {
        float turned = MathF.Atan2(seen.Aside, seen.Ahead) * 180 / MathF.PI, off = MathF.Abs(turned);
        string side = Side(seen.Aside);
        if (seen.Foe.Counts == Counts.AimedAtYou)
        {
            float far = new Vector2(seen.Ahead, seen.Aside).Length() - seen.Curve.Climax;
            return Stepped(far > 0 ? TooFar(far) : Turned(Seen.ToEitherSide * 180 / MathF.PI));
        }
        if (Swing.SideOf(seen.Blow) != 0) return Stepped(seen.Beyond ? TooFar(Near(seen)) : Beside(Near(seen)));
        // It counts only ahead of him.
        if (seen.Ahead <= 0) return Stepped(Turned(90));
        float beside = MathF.Abs(seen.Aside) - seen.Curve.ToSide;
        return Stepped(beside > 0 ? Beside(beside) : TooFar(seen.Ahead - seen.Curve.Climax));

        LoggedStrike TooFar(float? by) => one with { Why = WhyMissed.TooFar, Metres = by };
        LoggedStrike Beside(float? by) => one with { Why = WhyMissed.Beside, Metres = by, Side = side };
        LoggedStrike Turned(float takesIn) => one with { Why = WhyMissed.Beside, Degrees = off - takesIn, Off = off, Side = side };
    }

    /// <summary>Whoever went less far than it missed them by would have been missed where they stood, too.</summary>
    private static LoggedStrike Stepped(LoggedStrike one) => one.Moved > .15f && one.Moved >= (one.Metres ?? 0) ? one with { Why = WhyMissed.SteppedAway } : one;
    private static float? Near(Seen seen) => float.IsFinite(seen.Gap) ? seen.Gap : null;
    private static string Side(float right) => right < 0 ? "left" : "right";

    /// <summary>The lane of a blow that goes straight at you, or everywhere a swing from the side counted.</summary>
    private static List<Vector3> Outline(Fighter foe, Seen seen)
    {
        if (Swing.SideOf(seen.Blow) == 0)
        {
            Vector3 near = foe.Feet + Vector3.UnitY * High, far = near + foe.Ahead * seen.Curve.Climax, side = Swing.Turned(Vector3.UnitX, foe.Yaw) * seen.Curve.ToSide;
            return [near - side, near + side, far + side, far - side];
        }
        List<Vector3> round = [];
        foreach (Moment one in seen.Moments)
            if (one.Reaches > 0) round.Add(Up(one.Far));
        if (seen.Moments is [.., { Reaches: > 0 } last]) round.AddRange([Up(last.Front), Up(last.Hand)]);
        return round;

        static Vector3 Up(Vector2 at) => new(at.X, High, at.Y);
    }
}
