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

    /// <summary>When what he lets go of leaves his hand as he kneels, how long it falls, and how long his arms take to go over into a run, in seconds.</summary>
    private const float LetsGoAt = .28f, FallsFor = .22f, Pumps = .25f;

    /// <summary>He looks back over his shoulder once in so long, and for so long, in seconds.</summary>
    private const float LooksBackEvery = 1.7f, LooksBackFor = .6f;

    // One name for each kind, made once.
    private static readonly Dictionary<string, string> Names = Kind.All.Keys.ToDictionary(kind => kind, kind => $"enemy-{kind}");

    /// <summary>Shows him with his body, and says where he stands and what he holds, for his weapon to be drawn there. Null for a kind without a body.</summary>
    internal static (RingLook.Frame Stands, RingLook.Holds Holds)? Show(Bodies bodies, Fighter fight, float large, double now, string? who = null)
    {
        who ??= Names[fight.Kind.Name];
        (Move move, float? into) = Does(fight);
        float reach = bodies.ReachScaleOf(who);
        if (fight.Is == DoingIs.Free && fight.Bout != Bout.Fights) return Away(bodies, fight, who, move, into, large, reach, now);
        float down = fight.Is == DoingIs.Down ? Swing.Eased(fight.Into / GoesDown) * (1 - Swing.Eased((fight.Into - (Fighter.Lies - GetsUp)) / GetsUp)) : 0;
        float lasts = fight.Is switch { DoingIs.Down => Fighter.Lies, DoingIs.Stagger => Fighter.Staggered, _ => 0 };
        float loose = lasts > 0 ? MathF.Min(Swing.Eased(fight.Into / Loosens), Swing.Eased((lasts - fight.Into) / Catches)) : 0;
        bool bow = fight.Kind.Holds == Held.Bow, casts = fight.Kind.Casts;
        WeaponArm drawn = Scaled(fight.ArmDrawn(), reach);
        // Whoever casts has nothing in his hands that could meet you, so they are where the motion has them, and so is the light in them.
        RingLook.Holds holds = casts
            ? into is float at ? new(bodies.Loosely(who, move, at, drawn, 1, large), bodies.Loosely(who, move, at, drawn, 1, large, right: false).Hand, default, 0) : default
            : RingLook.Holds.Of(fight, bodies.Loosely(who, move, into ?? 0, move == Move.Shies ? Shakes(drawn, now) : drawn, loose, large, right: !bow), large, reach);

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
        (Grip right, Grip left) = casts ? default : Grips(fight, holds, 1 - loose, reach);
        Fighting does = new(move, into) { Right = right, Left = left, Tips = tips, Large = large, Jolt = Jolt(fight) };
        if (!bodies.Show(FirstBody + (ulong)fight.Number, who, does, feet, yaw, now)) return null;
        return (new(feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw), tips, 0), holds);
    }

    /// <summary>
    /// One who runs, kneels or goes. His arms are his own then and no longer the fight's, and whatever he holds goes along with his hand. When he kneels he lets go of
    /// it, and it lies there until he takes it up again.
    /// </summary>
    private static (RingLook.Frame, RingLook.Holds)? Away(Bodies bodies, Fighter fight, string who, Move move, float? into, float large, float reach, double now)
    {
        ulong id = FirstBody + (ulong)fight.Number;
        bool bow = fight.Kind.Holds == Held.Bow, falls = fight.Laid is not null && (fight.Bout != Bout.Kneels || fight.BoutFor > LetsGoAt);
        float loose = fight.Bout == Bout.Leaves ? 1 : Swing.Eased(fight.BoutFor / (fight.Bout == Bout.Kneels ? Loosens : Pumps));
        WeaponArm drawn = Scaled(fight.ArmDrawn(), reach);
        WeaponArm arm = bodies.Loosely(who, move, into ?? bodies.AlongOf(id, move), drawn, loose, large, right: !bow);
        RingLook.Holds holds = fight.Kind.Casts ? default : RingLook.Holds.Of(fight, arm, large, reach);
        (Grip right, Grip left) = fight.Kind.Casts || falls || loose >= 1 ? default : Grips(fight, holds, 1 - loose, reach);
        if (!bodies.Show(id, who, new Fighting(move, into) { Right = right, Left = left, Large = large }, fight.Feet, fight.Yaw, now)) return null;
        if (!falls) return (new(fight.Feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -fight.Yaw), Quaternion.Identity, 0), holds);
        // It falls beside him, and comes to lie flat.
        (Vector3 feet, float yaw) = fight.Laid!.Value;
        float down = fight.Bout == Bout.Kneels ? Math.Clamp((fight.BoutFor - LetsGoAt) / FallsFor, 0, 1) : 1;
        WeaponArm from = down < 1 ? bodies.Loosely(who, move, Fighting.Part(0, LetsGoAt / Fighter.KneelsDown), drawn, 1, large, right: !bow) : default, flat = Flat(fight.Kind.Holds);
        WeaponArm lies = new(Vector3.Lerp(from.Hand, flat.Hand, down * down), Vector3.Normalize(Vector3.Lerp(from.Blade, flat.Blade, down)));
        return (new(feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw), Quaternion.Identity, 0), RingLook.Holds.Of(fight, lies, large, reach));
    }

    private static WeaponArm Scaled(in WeaponArm arm, float reach) => reach == 1f ? arm : new(arm.Hand * reach, arm.Blade);

    /// <summary>How what he held lies on the floor, to his right and before him. A bow lies on its side.</summary>
    internal static WeaponArm Flat(Held held) => held == Held.Bow ? new(new(.3f, .16f, .6f), Vector3.Normalize(new(.02f, 1, .05f))) : new(new(.28f, .04f, .5f), Vector3.Normalize(new(-.5f, 0, 1)));

    /// <summary>Whoever wavers has a hand that shakes.</summary>
    private static WeaponArm Shakes(in WeaponArm arm, double now) =>
        new(arm.Hand, Vector3.Normalize(arm.Blade + new Vector3(.045f * (float)Math.Sin(now * 43), .035f * (float)Math.Sin(now * 57 + 1), 0)));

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
            case DoingIs.Warning or DoingIs.Committed or DoingIs.Keeping or DoingIs.Recovery when SpellLook.KeptMove(fight.Doing) is { } kept:
                return kept;
            case DoingIs.Warning or DoingIs.Committed or DoingIs.Strike when fight.Spell is { } spell:
                return (Of(spell.Name), Fighting.Part(0, spell.Share));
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
            case DoingIs.Free when fight.Bout == Bout.Runs:
                float back = fight.BoutFor % LooksBackEvery;
                return (back > LooksBackEvery - LooksBackFor ? Move.RunsLooking : Move.Run, null);
            // Down on his knees in the first of three parts. The second goes round for as long as he kneels, and in the last he gets up.
            case DoingIs.Free when fight.Bout == Bout.Kneels:
                return (Move.Kneel, fight.BoutFor < Fighter.KneelsDown ? Fighting.Part(0, fight.BoutFor / Fighter.KneelsDown) : Fighting.Part(1, (fight.BoutFor - Fighter.KneelsDown) / 2.4f % 1));
            case DoingIs.Free when fight.Bout == Bout.Leaves:
                return fight.BoutFor < Fighter.RisesFor ? (Move.Kneel, Fighting.Part(2, fight.BoutFor / Fighter.RisesFor)) : (Move.Walk, null);
            default:
                return (fight.GuardUp > 0 ? Move.Guards : fight.Wavers ? Move.Shies : Move.Ready, null);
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
    internal static (Grip Right, Grip Left) Grips(Fighter fight, in RingLook.Holds holds, float firm, float reach = 1f)
    {
        (Vector3 hand, Vector3 blade) = (holds.Arm.Hand, holds.Arm.Blade);
        // Straight up, seen from the way the weapon points.
        Vector3 up = Vector3.Cross(Vector3.Cross(blade, Vector3.UnitY), blade);
        up = up.LengthSquared() < .01f ? -Vector3.UnitZ : Vector3.Normalize(up);
        float left = LeftFist(fight);
        Vector3 waitsRight = reach == 1f ? WaitsRight : WaitsRight * reach;
        return fight.Kind.Holds switch
        {
            // Past the hit point a fist would be further out than any arm, and there is no weapon that would be left in the air.
            Held.Nothing => (new(Vector3.Lerp(hand, waitsRight, left), up, firm, TooFar.Stretches), new(Vector3.Lerp(holds.Left, hand, left), up, firm, TooFar.Stretches)),
            Held.Bow => (new(holds.String, up, firm, TooFar.LetsGo, ElbowUp: true), new(hand, up)),
            Held.Gun => (new(hand, Vector3.Normalize(blade * .7f + up)), new(holds.Left, blade, firm, TooFar.LetsGo)),
            Held.Axe => (new(hand, blade), new(holds.Left, blade, firm, TooFar.LetsGo)),
            _ => (new(hand, blade), default),
        };
    }
}
