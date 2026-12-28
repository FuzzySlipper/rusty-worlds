using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Living;

/// <summary>
/// The zones here: their shape on the floor and how high they go, their name and how much time they have left. One that people keep out of is orange, and one that they don't is
/// green. Whoever is in one is red with how long they have been, and whoever waits before one orange with how long they have waited.
/// </summary>
/// <param name="zones">The zones.</param>
/// <param name="roster">Who knows how places lie in the scene, and where everybody stands now.</param>
/// <param name="says">How the game says a stretch of its own time, such as "4 s" or "2 hours".</param>
/// <param name="reach">How far off anything is drawn, in metres.</param>
public sealed class ZonesOverlay(Zones zones, Roster roster, Func<double, string> says, float reach = 40) : IOverlay
{
    /// <summary>How high above a head or a zone the words stand, in metres.</summary>
    private const float Above = .35f;

    public string Name => "zones";
    public string Shows => "Places that do something to whoever is in them, how long those last, who is in one or waits before it, and since when.";

    public void Draw(Drawing on)
    {
        foreach (Zone zone in zones.All)
        {
            if (!roster.SameGround(on.Place, zone.Place)) continue;
            Vector3 at = roster.InScene(zone.Place, zone.At);
            if (!on.IsNear(at, reach + zone.Kind.Shape.Reach)) continue;
            Color ink = zone.Kind.Shunned ? Ink.Coming : Ink.Fine;
            Vector3 up = Vector3.UnitY * zone.Kind.Shape.Height;
            Edge(on, zone, at + Vector3.UnitY * .03f, ink);
            Edge(on, zone, at + up, ink);
            on.Words(at + up + Vector3.UnitY * Above, zone.Left(roster.Now) is double left ? $"{zone.Kind.Name}, {says(left)}" : zone.Kind.Name, ink);
        }
        foreach (ActorId who in roster.Here)
        {
            Actors.Standing now = roster.StandingOf(who);
            if (!roster.SameGround(on.Place, now.Place) || !on.IsNear(now.Feet, reach)) continue;
            string text;
            Color ink;
            if (Inside(who) is (string kind, double since)) (text, ink) = ($"in {kind}, {says(roster.Now - since)}", Ink.Refused);
            else if (zones.HeldSince(who) is double held) (text, ink) = ($"waits, {says(roster.Now - held)}", Ink.Coming);
            else continue;
            if (on.IsOwn(now.Feet, now.Body))
            {
                on.Note($"You: {text}", ink);
                continue;
            }
            on.Body(now.Feet, now.Body, ink);
            on.Words(now.Feet + Vector3.UnitY * (now.Body.Height + Above), text, ink);
        }
    }

    /// <summary>The one that somebody has been in for the longest.</summary>
    private (string Kind, double Since)? Inside(ActorId who)
    {
        (string, double)? longest = null;
        double first = double.PositiveInfinity;
        foreach (Zone zone in zones.All)
            if (zones.Since(who, zone.Kind) is double since && since < first) longest = (zone.Kind.Name, first = since);
        return longest;
    }

    private static void Edge(Drawing on, Zone zone, Vector3 middle, Color ink)
    {
        ZoneShape shape = zone.Kind.Shape;
        if (shape.Radius > 0)
        {
            on.Circle(middle, shape.Radius, ink);
            return;
        }
        Vector3 ahead = Facing.Forward(zone.Yaw), side = new(-ahead.Z, 0, ahead.X);
        (ahead, side) = (ahead * shape.Half.Y, side * shape.Half.X);
        on.Line(middle + ahead + side, middle + ahead - side, ink);
        on.Line(middle + ahead - side, middle - ahead - side, ink);
        on.Line(middle - ahead - side, middle - ahead + side, ink);
        on.Line(middle - ahead + side, middle + ahead + side, ink);
    }
}
