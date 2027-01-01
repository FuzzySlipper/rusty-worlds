using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Places;

/// <summary>
/// Somebody wants the player to be somewhere else: a door, a spell, a journey's end, a court that lets them go, a defeat, a
/// saved game, a developer. All of them ask with one of these (<see cref="Crossings.Ask"/>) and differ in nothing else.
/// <para>A trip under way isn't saved. The save has the player where they still are, so whoever asked keeps in its own state
/// what it still has to do, such as "beaten, and not yet home", and asks again when a game is loaded.</para>
/// </summary>
public sealed class Trip
{
    /// <param name="why">The game's word for whoever asks, for its rules, messages and tests.</param>
    /// <param name="to">The spot to go to, or as near to it as there is room.</param>
    public Trip(string why, Spot to) : this(why, to.Place) => To = to;

    /// <summary>A trip to a place of which nobody knows yet where one stands in it, such as a town that has yet to be built.</summary>
    /// <param name="why">The game's word for whoever asks.</param>
    /// <param name="place">The place. Whatever makes it ready says where to stand (<see cref="Readiness.ReadyAt"/>).</param>
    public Trip(string why, string place)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
        ArgumentException.ThrowIfNullOrWhiteSpace(place);
        (Why, Place) = (why, place);
    }

    public string Why { get; }
    public string Place { get; }
    public Spot? To { get; }

    /// <summary>
    /// Whether the world is held while the place is made ready, as behind a loading screen. Otherwise play goes on where the
    /// player is, and whatever happens to them there happens.
    /// </summary>
    public bool HoldsWorld { get; init; }

    /// <summary>
    /// The side of the door they leave by, for a trip through one (<see cref="LeadsTo"/>). Those close behind may come through it
    /// after them (<see cref="ICrossingRules.Follows"/>). Null for a trip that nobody can follow, such as a spell.
    /// </summary>
    public Spot? Through { get; init; }

    /// <summary>
    /// Optional explicit return spot recorded when entering an apart place (for example a dungeon, ship cabin, or scripted room
    /// entered without a door). When omitted, <see cref="Crossings"/> records <see cref="Through"/> or the actor's pre-crossing
    /// spot when entering a nested apart place, and clears recorded return spots upon arriving on an outermost ground.
    /// </summary>
    public Spot? ReturnTo { get; init; }

    /// <summary>
    /// Told once how it ended. Whatever depends on having gone is done here and not before: the spell is spent, the court closes
    /// the case.
    /// </summary>
    public Action<TripEnd>? Then { get; init; }
}

/// <summary>One apart-place entry on a traveller's return stack, as plain values for a save.</summary>
/// <param name="ApartPlace">The ground name of the apart place entered (<see cref="Place.Ground"/>).</param>
/// <param name="ReturnSpot">Where the traveller returns upon leaving that apart place.</param>
public readonly record struct ReturnEntry(string ApartPlace, Spot ReturnSpot);

public enum TripOutcome
{
    Arrived,

    /// <summary>The game no longer let them leave or come in when all was ready.</summary>
    Refused,

    /// <summary>The place can't be made ready.</summary>
    NeverReady,

    /// <summary>Somebody who had to come along has nowhere to stand there.</summary>
    NoRoom,

    /// <summary>The Engine refused to move the scene's origin.</summary>
    OriginRefused,

    /// <summary>The game called it off, for instance because the player was beaten meanwhile.</summary>
    CalledOff,

    /// <summary>Another trip was asked for before this one was ready.</summary>
    Replaced,
}

/// <summary>How a trip ended. Unless they arrived, everyone is where they were and nothing has changed.</summary>
/// <param name="How">What came of it.</param>
/// <param name="Why">Why they didn't arrive, in the words of whoever refused it, if there are any.</param>
/// <param name="Who">Who had no room.</param>
public readonly record struct TripEnd(TripOutcome How, string? Why = null, ActorId? Who = null)
{
    public bool Arrived => How == TripOutcome.Arrived;
}

/// <summary>Someone who goes along.</summary>
/// <param name="Who">Who it is: company, a mount, whoever pulls the cart.</param>
/// <param name="Body">The room they take as they are now, so someone who crouches is looked for room to crouch in.</param>
/// <param name="MustFit">
/// Whether there is no trip without room for them. Otherwise company without room comes after, unseen until there is some
/// (<see cref="Crossings.NoRoom"/>), and anybody else stays behind.
/// </param>
public readonly record struct Traveller(ActorId Who, BodySize Body, bool MustFit = false);

/// <summary>Someone for whom a spot has been found.</summary>
public readonly record struct Arrival(Traveller Who, Spot At);

/// <summary>How far a place has come: not yet ready, ready, or never.</summary>
public readonly record struct Readiness
{
    /// <summary>Whether everyone could stand there now.</summary>
    public bool IsReady { get; private init; }

    /// <summary>Where to go, if the trip didn't say or it lies elsewhere after all.</summary>
    public Spot? At { get; private init; }

    /// <summary>Why it will never be ready.</summary>
    public string? Why { get; private init; }

    public static Readiness NotYet => default;
    public static Readiness Ready => new() { IsReady = true };
    public static Readiness ReadyAt(Spot spot) => new() { IsReady = true, At = spot };

    public static Readiness Never(string why)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
        return new() { Why = why };
    }
}

/// <summary>
/// A place being made ready for a trip while everyone is still where they were, and what happens to its ground, and to the old
/// one, when the trip ends. Each trip has one of its own, and is told of one of its two ends.
/// </summary>
public interface IGetsReady
{
    /// <summary>
    /// How far it has come. Asked once an update until it is ready or never will be. A game that shows a loading screen says it
    /// isn't ready until the scene can be shown as well.
    /// </summary>
    Readiness Look();

    /// <summary>
    /// They stand there, and everyone has been told. What was made ready is the ground they are on now, and that of the place they
    /// left can go (<see cref="Stretch.LetGo"/>), or be hidden and kept.
    /// </summary>
    void Arrived();

    /// <summary>Nobody goes. Whatever was loaded for the trip alone can go again.</summary>
    void LetGo();
}

/// <summary>What a game answers about any trip, whoever asks for it.</summary>
public interface ICrossingRules
{
    /// <summary>
    /// Why the player may not leave where they are or come in there, in the game's words, or null when they may. It is asked when
    /// the trip is asked for, and again when all is ready, just before anyone is moved.
    /// </summary>
    string? Refuses(Trip trip);

    /// <summary>
    /// Begins to make a place ready: the place, and the ground around everyone who is coming. They are still where they were, and
    /// what is loaded there stays. A trip that takes the place of another is made ready first, so that ground both need is kept.
    /// </summary>
    IGetsReady MakeReady(Trip trip);

    /// <summary>
    /// Who goes along. The player's company is in it already, and may come after; the game adds what they ride or pull, and says
    /// who must fit at once. Company isn't in it when the player is only moved a step or so, as when they get unstuck.
    /// </summary>
    void Party(Trip trip, List<Traveller> along) { }

    /// <summary>
    /// How many seconds after the player someone comes through the door behind them, or null when they don't. It is asked as the
    /// player goes, of everyone awake on the ground that is left but for those who go along. Those who keep somebody company aren't
    /// asked about, for they come when that one does. By default nobody follows.
    /// </summary>
    /// <param name="trip">A trip through a door.</param>
    /// <param name="who">Who might follow.</param>
    /// <param name="far">How far from the door they are, in metres and in a straight line. A game that wants to know of a way there asks its walking.</param>
    double? Follows(Trip trip, ActorId who, float far) => null;

    /// <summary>
    /// Whether someone who was to follow doesn't after all, because they have lost interest or had no room for too long. It is asked
    /// when they would come through, and as long as there is no room for them again every second. Then they are where they were.
    /// Nobody who is down or gone by then comes, and that needs no answer.
    /// </summary>
    /// <param name="who">Who was to follow.</param>
    /// <param name="waited">For how many seconds they have waited for room.</param>
    bool GivesUp(ActorId who, double waited) => waited >= 5;

    /// <summary>
    /// Where someone can stand by this spot, on the floor, in nothing solid and clear of those who have a spot already, or null when
    /// there is no room (<see cref="ClearSpots.Near"/> looks for it). The player is asked about first, by the spot they go to, and
    /// everyone who goes along by the player's. Those who follow are asked about by the door they come through.
    /// </summary>
    Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken);

    /// <summary>
    /// Optional extra room check run once ground is ready and spots have been found for the player and their party, before anyone
    /// is moved. Return whoever has no room (for instance a journey's driver checked via <see cref="Roads.Journeys.CouldCome"/>)
    /// to fail the trip with <see cref="TripOutcome.NoRoom"/> without moving anyone, or null when everyone fits.
    /// </summary>
    ActorId? AlsoFits(Trip trip, IReadOnlyList<Arrival> taken) => null;

    /// <summary>
    /// The spot that was found, with the feet exactly on its floor (<see cref="ClearSpots.OnFloor"/>). It is asked once the scene's
    /// origin has moved there, because a floor hundreds of kilometres off is only known to a few centimetres. Nobody can be refused
    /// any more.
    /// </summary>
    Spot Settles(in Traveller who, in Spot found) => found;

    /// <summary>
    /// Optional atomic commit hook invoked once after every check that can fail has passed and everyone has been placed at their
    /// settled spots, before <see cref="Edges"/> notifications and before <see cref="IGetsReady.Arrived"/> lets the old ground go.
    /// Use this to move loose carried goods (<see cref="Handling.Carrying.CarryAcross"/>) or commit crossing-dependent state so a
    /// failed crossing never mutates them and the old ground never unloads carried items before they move.
    /// </summary>
    void Moved(Trip trip, IReadOnlyList<Arrival> arrivals) { }
}
