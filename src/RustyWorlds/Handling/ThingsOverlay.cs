using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace RustyWorlds.Handling;

/// <summary>
/// Everything near by that somebody could use, with its shape: green with what they could do with it within their reach, red when it is near
/// enough and something else is against it, and grey further off. What nobody has found yet isn't among it.
/// </summary>
/// <param name="uses">What there is to use.</param>
/// <param name="who">For whom, which is mostly the player.</param>
/// <param name="reach">How far off a thing is drawn, in metres.</param>
public sealed class ThingsOverlay(Uses uses, Func<ActorId> who, float reach = 15) : IOverlay
{
    private readonly List<Usable> near = [];
    private readonly List<Use> can = [];

    public string Name => "things";
    public string Shows => "Everything you could use near by, its shape, and what you could do with it from where you are.";

    public void Draw(Drawing on)
    {
        ActorId one = who();
        uses.Near(one, on.At, reach, near);
        foreach (Usable thing in near)
        {
            // Bodies have an overlay of their own.
            if (thing.Person is not null) continue;
            InHand hand = uses.Reaches(one, thing);
            Color ink = hand switch { InHand.Yes => Ink.Fine, InHand.TooFar => Ink.Quiet, _ => Ink.Refused };
            foreach (Extent box in thing.Placed.Shape.Boxes)
            {
                Vector3 middle = thing.Placed.At + thing.Placed.Way(box.Middle), half = (box.Max - box.Min) / 2;
                on.Box(middle - half, middle + half, ink, thing.Placed.Turn);
            }
            // Those further off have only their names, or there would be no reading them.
            can.Clear();
            if (hand != InHand.TooFar) uses.Of(one, thing, can);
            string does = string.Join("; ", can.Select(use => use.WhyNot is null ? use.Words : $"{use.Words} ({use.WhyNot})"));
            string far = hand switch { InHand.WrongSide => ", from the wrong side", InHand.InTheWay => ", with something in the way", _ => "" };
            Extent bounds = thing.Placed.Bounds;
            on.Words(bounds.Middle with { Y = bounds.Max.Y + .15f }, $"{thing.Id}{far}{(does.Length == 0 ? "" : $": {does}")}", ink);
        }
    }
}
