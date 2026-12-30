using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// The room that everybody takes, which is what a blow meets, and every blow and shot: how far it reaches and to either side, orange while
/// it is coming, red while it meets anyone, and grey once it is over. What else could be struck near by is a blue box.
/// </summary>
/// <param name="roster">Who is here.</param>
/// <param name="strikes">Who strikes and shoots, in a game where anyone does.</param>
/// <param name="reach">How far off anything is drawn, in metres.</param>
public sealed class BodiesOverlay(Roster roster, Strikes? strikes = null, float reach = 40) : IOverlay
{
    /// <summary>For how long a blow that falls at once is drawn as falling, in seconds, so that it can be seen.</summary>
    private const float Glimpse = .15f;

    private readonly Nearby near = new();
    private readonly List<Breakable> breakables = [];

    public string Name => "bodies";
    public string Shows => "The room everybody takes, and how far each blow and shot reaches.";

    public void Draw(Drawing on)
    {
        roster.Near(on.Place, on.At, reach, near);
        foreach (ref readonly Standing one in near.All)
        {
            // Their own blows they do see.
            if (!on.IsOwn(one.Feet, one.Body)) on.Body(one.Feet, one.Body, one.Fate == Fate.Alive ? Ink.Room : Ink.Quiet);
            if (!roster.TryGet(one.Who, out Actor? actor) || !actor.TryGet(out Doing? doing) || one.Fate != Fate.Alive) continue;
            int readyRow = 0;
            DrawLane(on, one, doing, doing.Primary, ref readyRow);
            if (doing.LeftLane is Doing.HandLane left) DrawLane(on, one, doing, left, ref readyRow);
            if (doing.NoneLane is Doing.HandLane none) DrawLane(on, one, doing, none, ref readyRow);
        }
        if (strikes is null) return;
        foreach (ref readonly Shot shot in strikes.Shots)
        {
            Vector3 at = roster.InScene(shot.Place, shot.At);
            if (!on.IsNear(at, reach) || !roster.SameGround(on.Place, shot.Place)) continue;
            on.Ball(at, MathF.Max(shot.Attack.Girth, .03f), Ink.Refused);
            on.Line(at, at + shot.Way * MathF.Min(1, shot.Attack.Reach - shot.Gone), Ink.Refused);
            on.Words(at + Vector3.UnitY * .3f, $"{shot.Attack.Name}, {shot.Gone:0} of {shot.Attack.Reach:0} m", Ink.Refused);
        }
        breakables.Clear();
        strikes.Breakables(on.Place, on.At, reach, breakables);
        foreach (Breakable thing in breakables) on.Box(thing.Min, thing.Max, Ink.Room);
    }

    private void DrawLane(Drawing on, in Standing one, Doing doing, Doing.HandLane lane, ref int readyRow)
    {
        if (lane.Making is Attack attack) Draw(on, one, doing, lane, attack);
        if (lane.InHand is Held ready)
        {
            on.Words(one.Feet + Vector3.UnitY * (one.Body.Height + .3f + readyRow * .22f), $"holds {ready.Attack.Name} ready", Ink.Coming);
            readyRow++;
        }
    }

    private void Draw(Drawing on, in Standing one, Doing doing, Doing.HandLane lane, Attack attack)
    {
        if (attack.Lunge is Lunge lunge)
        {
            Draw(on, one, doing, lane, lunge);
            return;
        }
        Vector3 from = strikes is not null ? strikes.StartOf(one.Who, attack, one) : Strikes.DefaultStartOf(attack, one), way = lane.Aim;
        Color ink = lane.IntoTotal < attack.WindUp ? Ink.Coming : lane.Is == DoingIs.Keeping || lane.IntoTotal < attack.WindUp + MathF.Max(attack.Lasts, Glimpse) ? Ink.Refused : Ink.Quiet;
        if (attack.Speed > 0)
        {
            on.Line(from, from + way * attack.Reach, ink);
            return;
        }
        if (attack.Cast is Cast cast) Draw(on, one, lane, attack, cast, from, ink);
        else Swing(on, from, Facing.Yaw(way, one.Yaw), attack.Reach, attack.HalfArc, ink);
    }

    /// <summary>How far a cast reaches, and the spot that it goes to once that is settled.</summary>
    private void Draw(Drawing on, in Standing one, Doing.HandLane lane, Attack attack, Cast cast, Vector3 from, Color ink)
    {
        if (cast.To == CastTo.Line) on.Line(from, from + lane.Aim * attack.Reach, ink);
        if (cast.To is CastTo.Somebody or CastTo.Spot) on.Circle(one.Feet, attack.Reach, ink, one.Yaw, MathF.PI);
        if (cast.To == CastTo.Around) on.Circle(one.Feet, cast.Bursts!.With.Reach, ink, one.Yaw, MathF.PI);
        if (lane.Spot is Spot spot && cast.To == CastTo.Spot) on.Circle(roster.InScene(spot.Place, spot.Feet), cast.Bursts?.With.Reach ?? .5f, ink, 0, MathF.PI);
    }

    /// <summary>Where a blow with a lunge counts for whoever sees it from inside, from where they stand now, and the weapon as it is drawn.</summary>
    private static void Draw(Drawing on, in Standing one, Doing doing, Doing.HandLane lane, Lunge lunge)
    {
        Color ink = lane.Is is DoingIs.Warning or DoingIs.Committed ? Ink.Coming : lane.Is == DoingIs.Strike ? Ink.Refused : Ink.Quiet;
        Striker by = new(one.Feet, one.Yaw, doing.Rise);
        List<Vector3> outline = lunge.Outline(by, StruckAt.SeenFromInside);
        for (int i = 0; i < outline.Count; i++) on.Line(outline[i], outline[(i + 1) % outline.Count], ink);
        if (!lane.IsUnderWay) return;
        (Vector3 hand, Vector3 tip) = lunge.WeaponAt(lane.IntoStrike, by);
        on.Line(hand, tip, ink);
    }

    /// <summary>How far and as wide as a swing reaches.</summary>
    internal static void Swing(Drawing on, Vector3 from, float yaw, float reach, float halfArc, Color ink)
    {
        on.Circle(from, reach, ink, yaw, halfArc);
        if (halfArc >= MathF.PI) return;
        on.Line(from, from + Facing.Forward(yaw - halfArc) * reach, ink);
        on.Line(from, from + Facing.Forward(yaw + halfArc) * reach, ink);
    }
}
