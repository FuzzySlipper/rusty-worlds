using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>
/// The part of a thing (or downed actor) that lets somebody pick it up and carry it without putting it in their pack,
/// through the standard use key (<see cref="Uses"/>, <see cref="UseKey"/>, radial and typing).
/// </summary>
public sealed class Carryable : IOffersUses, IStands, IShows
{
    /// <summary>The default verb for lifting a loose object.</summary>
    public static readonly Verb LiftVerb = new("lift", "Lifts it and carries it in front of you.");

    private readonly Carrying carrying;
    private readonly Func<ActorId, CarryHand> handOf;
    private readonly Use lift;
    private string? id;

    /// <param name="carrying">The scene's shared carry system.</param>
    /// <param name="handOf">Supplies the current <see cref="CarryHand"/> for whoever lifts this object.</param>
    /// <param name="words">Prompt wording shown to the player (default "Lift").</param>
    /// <param name="verb">Optional custom verb (default <see cref="LiftVerb"/>).</param>
    /// <param name="forTheDead">True when attached to a downed/dead person so they can be lifted.</param>
    public Carryable(Carrying carrying, Func<ActorId, CarryHand> handOf, string words = "Lift", Verb? verb = null, bool forTheDead = false)
    {
        this.carrying = carrying ?? throw new ArgumentNullException(nameof(carrying));
        this.handOf = handOf ?? throw new ArgumentNullException(nameof(handOf));
        lift = new Use(verb ?? LiftVerb, words);
        ForTheDead = forTheDead;
        Verbs = [lift.Verb];
    }

    public IReadOnlyList<Verb> Verbs { get; }
    public bool ForTheDead { get; }

    /// <summary>Whether this object is currently held by a carrier.</summary>
    public bool IsHeld => id is not null && carrying.IsHeld(id);

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        string thingId = asking.Of.Id;
        if (carrying.IsHeld(thingId)) return;
        CarryHand hand = handOf(asking.Who);
        string? whyNot = carrying.WouldRefuseLift(asking.Who, thingId, hand);
        uses.Add(lift with { WhyNot = whyNot });
    }

    public string? Do(in Asking asking, Verb verb)
    {
        CarryHand hand = handOf(asking.Who);
        CarryResult res = carrying.Lift(asking.Of.Id, hand);
        return res.Succeeded ? null : res.WhyNot;
    }

    public void Show(List<Fact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (id is not null && carrying.TryGetPose(id, out CarryPose pose))
        {
            string state = pose.Phase switch
            {
                CarryPhase.Held => "carried",
                CarryPhase.Airborne => "in the air",
                CarryPhase.Settling => "moving",
                _ => "loose",
            };
            facts.Add(new Fact("carry", state, state == "loose" ? "" : state));
        }
    }

    void IStands.Stood(in Usable thing)
    {
        if (id is not null) return;
        id = thing.Id;
        carrying.TrackFromThing(thing);
    }

    void IStands.Gone()
    {
        // Only unregister if the thing was actually removed rather than temporarily unloaded with its place.
        if (id is not null && !carrying.IsHeld(id))
            id = null;
    }
}

/// <summary>
/// Registers shared player actions (<c>place</c>, <c>release</c> and <c>throw</c>) for a carried object onto
/// <see cref="Actions"/> so keyboard, controller, radial and typed commands go through one path.
/// </summary>
public sealed class CarryActions
{
    private readonly Carrying carrying;
    private readonly ActorId player;
    private readonly Func<CarryHand> handOf;
    private readonly Action<string>? tell;

    public CarryActions(
        Actions actions,
        Carrying carrying,
        ActorId player,
        Func<CarryHand> handOf,
        string placeName = "place",
        string releaseName = "release",
        string throwName = "throw",
        Action<string>? tell = null,
        bool includeRelease = true,
        bool includeThrow = true,
        Func<string?>? held = null,
        RadialPlace? placeRadial = null,
        RadialPlace? releaseRadial = null,
        RadialPlace? throwRadial = null)
    {
        ArgumentNullException.ThrowIfNull(actions);
        this.carrying = carrying ?? throw new ArgumentNullException(nameof(carrying));
        this.player = player;
        this.handOf = handOf ?? throw new ArgumentNullException(nameof(handOf));
        this.tell = tell;

        actions.Add(new PlayerAction(placeName, "Sets down what you are carrying where you look.", _ => Run(CarryAction.PutDown))
        {
            Plain = true,
            Refuses = _ => Check(CarryAction.PutDown, held),
            Radial = placeRadial,
        });

        if (includeRelease)
        {
            actions.Add(new PlayerAction(releaseName, "Lets go of what you are carrying.", _ => Run(CarryAction.Release))
            {
                Plain = true,
                Refuses = _ => Check(CarryAction.Release, held),
                Radial = releaseRadial,
            });
        }

        if (includeThrow)
        {
            actions.Add(new PlayerAction(throwName, "Throws what you are carrying.", _ => Run(CarryAction.Throw))
            {
                Plain = true,
                Refuses = _ => Check(CarryAction.Throw, held),
                Radial = throwRadial,
            });
        }
    }

    private Refusal? Check(CarryAction action, Func<string?>? held)
    {
        if (held?.Invoke() is string whyHeld) return new Refusal(RefusalKind.QuestionWaiting, whyHeld);
        CarryHand hand = handOf();
        if (carrying.WouldRefuseAct(hand, action) is string why)
            return new Refusal(RefusalKind.AgainstTheRules, why);
        return null;
    }

    private void Run(CarryAction action)
    {
        CarryHand hand = handOf();
        CarryResult res = action switch
        {
            CarryAction.PutDown => carrying.PutDown(hand),
            CarryAction.Release => carrying.Release(hand),
            CarryAction.Throw => carrying.Throw(hand),
            _ => CarryResult.Refused("Nothing comes of it."),
        };
        if (!res.Succeeded && res.WhyNot is string why) tell?.Invoke(why);
    }
}
