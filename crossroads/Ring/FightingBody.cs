using System.Numerics;
using Crossroads.Bodily;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>
/// Says of an enemy what his body does: which move, how far along it is, and what his hands hold. All of it is read from the fight, and nothing goes back
/// into it. Which motion plays a move stands in moves.json.
/// </summary>
internal static class FightingBody
{
    private const ulong FirstBody = 100_000;

    /// <summary>How long the fight's own arm takes to go over to that of a body which staggers or falls, and back at the end, in seconds.</summary>
    private const float Loosens = .1f, Catches = .3f;

    /// <summary>How long he takes to go down, and to get up, in seconds.</summary>
    private const float GoesDown = .45f, GetsUp = .5f;

    /// <summary>How far the middle of a body that lies on its back is above the floor, in metres.</summary>
    private const float Thick = .11f;

    /// <summary>Where his right fist waits while the left one strikes.</summary>
    private static readonly Vector3 WaitsRight = new(.2f, 1.25f, .34f);

    // One name for each kind, made once.
    private static readonly Dictionary<string, string> Names = Kind.All.Keys.ToDictionary(kind => kind, kind => $"enemy-{kind}");

    /// <summary>Shows him with his body, and says where he stands and what he holds, for his weapon to be drawn there. Null for a kind without a body.</summary>
    internal static (RingLook.Frame Stands, RingLook.Holds Holds)? Show(Bodies bodies, Fighter fight, float large, double now)
    {
        string who = Names[fight.Kind.Name];
        (Move move, float? into) = Does(fight);
        float down = fight.Is == DoingIs.Down ? Swing.Eased(fight.Into / GoesDown) * (1 - Swing.Eased((fight.Into - (Fighter.Lies - GetsUp)) / GetsUp)) : 0;
        float lasts = fight.Is switch { DoingIs.Down => Fighter.Lies, DoingIs.Stagger => Fighter.Staggered, _ => 0 };
        float loose = lasts > 0 ? MathF.Min(Swing.Eased(fight.Into / Loosens), Swing.Eased((lasts - fight.Into) / Catches)) : 0;
        bool bow = fight.Kind.Holds == Held.Bow, casts = fight.Kind.Casts;
        // Whoever casts has nothing in his hands that could meet you, so they are where the motion has them, and so is the light in them.
        RingLook.Holds holds = casts
            ? into is float at ? new(bodies.Loosely(who, move, at, fight.ArmDrawn(), 1, large), bodies.Loosely(who, move, at, fight.ArmDrawn(), 1, large, right: false).Hand, default, 0) : default
            : RingLook.Holds.Of(fight, bodies.Loosely(who, move, into ?? 0, fight.ArmDrawn(), loose, large, right: !bow), large);

        // He falls the way he was thrown, and turns as he does, so that he comes to lie on his back.
        float yaw = fight.Yaw;
        Quaternion tips = Quaternion.Identity;
        if (down > 0)
        {
            Vector3 way = fight.Thrown with { Y = 0 };
            way = way.Length() < .2f ? -fight.Ahead : Vector3.Normalize(way);
            yaw += MathF.IEEERemainder(Facing.Yaw(-way) - yaw, MathF.Tau) * down;
            tips = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way)), down * MathF.PI / 2);
        }
        Vector3 feet = fight.Feet + Vector3.UnitY * (Thick * large * down);
        (Grip right, Grip left) = casts ? default : Grips(fight, holds, 1 - loose);
        Fighting does = new(move, into) { Right = right, Left = left, Tips = tips, Large = large, Jolt = Jolt(fight) };
        if (!bodies.Show(FirstBody + (ulong)fight.Number, who, does, feet, yaw, now)) return null;
        return (new(feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw), tips, 0), holds);
    }

    /// <summary>Which move it is that he is at, and how far along it is.</summary>
    private static (Move, float?) Does(Fighter fight)
    {
        switch (fight.Is)
        {
            case DoingIs.Warning or DoingIs.Committed when fight.UnderWay is { } now:
                return (Of(fight, now.Blow), Fighting.Part(0, fight.Holds ? 1 : fight.Into / MathF.Max(.01f, fight.Values.Warning)));
            case DoingIs.Strike when fight.UnderWay is { } now:
                return (Of(fight, now.Blow), Fighting.Part(1, fight.Into / MathF.Max(.01f, fight.Values.Strike)));
            case DoingIs.Recovery when fight.Opened is float open:
                // His weapon was turned aside, and his arm is out where it is before a cut from there.
                return (Move.FromRight, Fighting.Part(0, 1 - open));
            case DoingIs.Recovery when fight.Last is { Came: not Came.BrokenOff } done && done.Foe.Kind == fight.Kind:
                return (Of(fight, done.Blow), Fighting.Part(2, fight.Into / MathF.Max(.01f, done.Foe.Recovery)));
            case DoingIs.Warning or DoingIs.Committed or DoingIs.Strike when fight.Spell is { } spell:
                return (Of(spell.Name), Fighting.Part(0, spell.Share));
            // The arm stays where it was when it left his hand, and trembles a little under a beam. A shield he holds before him.
            case DoingIs.Keeping when Casting.KeepsUp(fight.Doing) is { } kept:
                return kept == Casting.Shield ? (Move.HoldsSpell, fight.Doing.Into / SpellLook.Lasts % 1) : (Move.Bolt, Fighting.Part(0, .97f + .03f * MathF.Sin(fight.Doing.Into * 21)));
            // It has left his hand, and there is nothing between that and the recovery.
            case DoingIs.Recovery when fight is { IsMage: true, Doing.Attack: { } cast }:
                return (Of(cast.Name), Fighting.Part(2, fight.Doing.Over));
            case DoingIs.Flinch:
                return (Move.Flinch, fight.Into / Fighter.Flinches);
            case DoingIs.Stagger:
                Vector3 ahead = fight.Ahead;
                float right = Vector3.Dot(fight.Thrown, new(-ahead.Z, 0, ahead.X));
                return (right > .5f ? Move.StaggerRight : right < -.5f ? Move.StaggerLeft : Move.Stagger, fight.Into / Fighter.Staggered);
            case DoingIs.Down:
                float up = Fighter.Lies - GetsUp;
                return (Move.Fall, fight.Into < GoesDown ? Fighting.Part(0, fight.Into / GoesDown) : fight.Into < up ? Fighting.Part(1, (fight.Into - GoesDown) / (up - GoesDown)) : Fighting.Part(2, (fight.Into - up) / GetsUp));
            default:
                return (fight.GuardUp > 0 ? Move.Guards : Move.Ready, null);
        }
    }

    private static Move Of(string spell) => spell == Casting.Fireball ? Move.Fireball : Move.Bolt;

    private static Move Of(Fighter fight, Blow blow) => (blow, fight.Kind.Holds) switch
    {
        (Blow.Shot, _) => Move.Aim,
        (Blow.FromRight, Held.Nothing) => Move.HookRight,
        (Blow.FromLeft, _) => Move.HookLeft,
        (Blow.Thrust, Held.Nothing) => Move.Punch,
        (Blow.Above, Held.Club) => Move.Slam,
        (Blow.Above, _) => Move.Above,
        (Blow.FromRight, _) => Move.FromRight,
        _ => Move.Thrust,
    };

    /// <summary>One who doesn't flinch goes on with what he is at, and all of it is seen.</summary>
    private static (float, float) Jolt(Fighter fight) =>
        fight.Is is DoingIs.Flinch or DoingIs.Stagger or DoingIs.Down || fight.SinceStruck >= Fighter.Jolts ? default : (.4f * MathF.Sin(MathF.PI * fight.SinceStruck / Fighter.Jolts), .35f);

    /// <summary>
    /// How much of a bare-handed blow is his left fist's, from 0 to 1. The fight knows only one hand of his. In a blow from the left that is his left one, which comes
    /// there early while he draws back, and goes back to its place late.
    /// </summary>
    private static float LeftFist(Fighter fight)
    {
        if (fight.Kind.Holds != Held.Nothing) return 0;
        if (fight.UnderWay is { Blow: Blow.FromLeft }) return fight.Is == DoingIs.Strike || fight.Holds ? 1 : Swing.Eased(fight.Into / (fight.Values.Warning * .5f));
        return fight.Is == DoingIs.Recovery && fight.Opened is null && fight.Last is { Blow: Blow.FromLeft, Came: not Came.BrokenOff } done ? 1 - Swing.Eased((fight.Into / MathF.Max(.01f, done.Foe.Recovery) - .4f) / .6f) : 0;
    }

    /// <summary>How his hands lie on what he holds.</summary>
    /// <param name="firm">How much of it his other hand keeps, when he staggers or falls.</param>
    internal static (Grip Right, Grip Left) Grips(Fighter fight, in RingLook.Holds holds, float firm)
    {
        (Vector3 hand, Vector3 blade) = (holds.Arm.Hand, holds.Arm.Blade);
        // Straight up, seen from the way the weapon points.
        Vector3 up = Vector3.Cross(Vector3.Cross(blade, Vector3.UnitY), blade);
        up = up.LengthSquared() < .01f ? -Vector3.UnitZ : Vector3.Normalize(up);
        float left = LeftFist(fight);
        return fight.Kind.Holds switch
        {
            // Past the hit point a fist would be further out than any arm, and there is no weapon that would be left in the air.
            Held.Nothing => (new(Vector3.Lerp(hand, WaitsRight, left), up, firm, TooFar.Stretches), new(Vector3.Lerp(holds.Left, hand, left), up, firm, TooFar.Stretches)),
            Held.Bow => (new(holds.String, up, firm, TooFar.LetsGo, ElbowUp: true), new(hand, up)),
            Held.Gun => (new(hand, Vector3.Normalize(blade * .7f + up)), new(holds.Left, blade, firm, TooFar.LetsGo)),
            Held.Axe => (new(hand, blade), new(holds.Left, blade, firm, TooFar.LetsGo)),
            _ => (new(hand, blade), default),
        };
    }
}
