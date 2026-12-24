using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Walking;

namespace RustyWorlds.Places;

/// <summary>
/// The part of a thing that leads to another place: the door of a house that is a place apart, a trapdoor, the mouth of a ruin. It
/// knows both of its sides. So whoever goes through comes out at the other one with their back to it, and nobody has to remember
/// the way back: the thing on the other side has one of these too, with the two sides the other way round.
/// <para>The world is held while the other side is made ready, so nothing about the door changes between asking and going. Whatever
/// holds a door shut holds this too (<see cref="Giving.WhyShut"/>), and one lock can be on both sides
/// (<see cref="Locks.Of"/>). A door between two places that are joined leads nowhere, it only opens.</para>
/// </summary>
/// <example><code>
/// Spot cottage = new("cottage", new(9, 0, 4), yaw: MathF.PI), cellar = new("cellar", new(0, 0, 2));
/// Use down = new(new("go-down", "Goes down there."), "Go down to the cellar"), up = new(new("go-up", "Goes up there."), "Go up");
/// cellarDoor.Give(new LeadsTo(crossings, down, here: cottage, there: cellar)).Give(locks.Of("cellar-door"));
/// ladder.Give(new LeadsTo(crossings, up, here: cellar, there: cottage)).Give(locks.Of("cellar-door"));
/// </code></example>
/// <param name="crossings">The one way from place to place. Only its player goes through by their own doing.</param>
/// <param name="use">What is done to go through, and in what words.</param>
/// <param name="here">This side of it: the middle of its foot on the floor, facing away from it into its place.</param>
/// <param name="there">The other side, in the same way.</param>
public sealed class LeadsTo(Crossings crossings, Use use, Spot here, Spot there) : IOffersUses
{
    /// <summary>How far from the door someone comes out, in metres from the outside of their body.</summary>
    private const float Clear = .3f;

    public Spot Here => here;
    public Spot There => there;

    /// <summary>Told how each trip through it ended (<see cref="Trip.Then"/>).</summary>
    public Action<TripEnd>? Then { get; init; }

    public IReadOnlyList<Verb> Verbs { get; } = [use.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        if (asking.Who != crossings.Player) return;
        uses.Add(asking.WhyShut() is string why ? use with { WhyNot = why } : use);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        float ahead = (asking.By.TryGet(out Body? body) ? body.Size.Radius : 0) + Clear;
        Spot foot = crossings.Innermost(there);
        return crossings.Ask(new Trip(use.Verb.Name, foot with { Feet = foot.Feet + Facing.Forward(foot.Yaw) * ahead })
        {
            Through = here, HoldsWorld = true, Then = Then,
        });
    }
}
