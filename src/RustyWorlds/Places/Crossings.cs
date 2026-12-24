using Rusty.Engine;
using RustyWorlds.Actors;

namespace RustyWorlds.Places;

/// <summary>
/// The one way for the player to get from one place to another without walking there: a door, a spell, a journey, a defeat, a
/// loaded game. It asks whether they may go, has the place made ready, finds everyone a clear spot, moves them all at once and
/// tells the same list that hears of those who walk (<see cref="Edges"/>).
/// <para>Whatever can be refused comes before the first change. So a trip that fails leaves everyone where they were, there is
/// nothing to undo, and whoever asked is told why.</para>
/// </summary>
/// <example><code>
/// play.Holds("the way there", () => crossings.HoldsWorld);
///
/// // Every update, whether or not the world steps, and between two steps of it:
/// crossings.Step();
/// </code></example>
/// <param name="player">Whose trips these are. Their company goes along.</param>
/// <param name="atlas">The game's places.</param>
/// <param name="roster">Who is where. Nobody is moved but by it.</param>
/// <param name="edges">Who tells the game's one list of what follows when someone leaves a place or comes into one.</param>
/// <param name="rules">What the game answers about any trip.</param>
/// <param name="origins">The origin of each session a trip can lead to, for a game that moves it. One that isn't here stays where it is.</param>
public sealed class Crossings(ActorId player, Atlas atlas, Roster roster, Edges edges, ICrossingRules rules, params IReadOnlyList<SceneOrigin> origins)
{
    /// <summary>How long it is before someone who had no room is asked in again, in seconds of play.</summary>
    private const double Again = 1;

    private readonly SceneOrigin[] origins = [.. origins];
    private readonly List<(ActorId Who, double At)> unseen = [];
    private readonly List<ActorId> company = [];
    private readonly List<Traveller> along = [];
    private readonly List<Arrival> taken = [];
    private Going? under;

    private sealed record Going(Trip Trip, IGetsReady Place);

    /// <summary>
    /// How far from the origin of its session a spot may lie without the origin moving there, in metres: the distance the game gives
    /// <see cref="SceneOrigin.Follow"/>. By default it moves on every trip.
    /// </summary>
    public float OriginWithin { get; init; }

    /// <summary>The trip that is being made ready, or null.</summary>
    public Trip? UnderWay => under?.Trip;

    /// <summary>
    /// Whether the world has to be held now: while a trip that asks for it is made ready, and whenever the player doesn't stand on
    /// ground that is ready, whatever went wrong. Nothing falls, and nobody attacks, until they do.
    /// </summary>
    public bool HoldsWorld => under is { Trip.HoldsWorld: true } || roster.PresenceOf(player) == Presence.Away || !roster.IsReady(roster.Where(player)!.Value);

    /// <summary>
    /// Asks for a trip. It returns why it can't be, in the game's words, and then nothing has changed, a trip under way goes on, and
    /// <see cref="Trip.Then"/> is never told. Or it returns null, and the trip begins, instead of any other that wasn't ready yet.
    /// Nobody moves before the next <see cref="Step"/>.
    /// </summary>
    public string? Ask(Trip trip)
    {
        ArgumentNullException.ThrowIfNull(trip);
        if (rules.Refuses(trip) is string why) return why;
        Going? before = under;
        under = new Going(trip, rules.MakeReady(trip));
        if (before is not null) End(before, new TripEnd(TripOutcome.Replaced));
        return null;
    }

    /// <summary>Calls off the trip that is being made ready, as when the player is beaten meanwhile. False when there is none.</summary>
    public bool CallOff(string why)
    {
        if (under is not Going going) return false;
        Fail(going, new TripEnd(TripOutcome.CalledOff, why));
        return true;
    }

    /// <summary>
    /// Hand this on from <see cref="IRosterRules.NoRoom"/>, so that company without room is asked in again a second later, for as
    /// long as it takes. A saved game need not know of them: the ledger has them in company.
    /// </summary>
    public void NoRoom(ActorId who)
    {
        for (int i = 0; i < unseen.Count; i++)
            if (unseen[i].Who == who) return;
        unseen.Add((who, roster.Now + Again));
    }

    /// <summary>
    /// Goes on with the trip under way, and once all is ready moves everyone. Say it once an update between two steps of the game,
    /// and also while the world is held, or nobody would ever arrive.
    /// </summary>
    public void Step()
    {
        for (int i = unseen.Count - 1; i >= 0; i--)
        {
            if (unseen[i].At > roster.Now) continue;
            if (roster.GoAfter(unseen[i].Who)) unseen[i] = (unseen[i].Who, roster.Now + Again);
            else unseen.RemoveAt(i);
        }
        if (under is not Going going) return;
        Readiness now = going.Place.Look();
        // Looking may have had the game call it off, or ask for another.
        if (under != going) return;
        if (now.Why is string why) Fail(going, new TripEnd(TripOutcome.NeverReady, why));
        else if (now.IsReady) Cross(going, now.At ?? going.Trip.To ?? throw new InvalidOperationException($"'{going.Trip.Place}' is ready, but neither the trip nor whatever made it ready says where to stand in it."));
    }

    private void Cross(Going going, in Spot to)
    {
        if (FindRoom(going.Trip, to) is ActorId none)
        {
            Fail(going, new TripEnd(TripOutcome.NoRoom, Who: none));
            return;
        }
        if (rules.Refuses(going.Trip) is string why)
        {
            Fail(going, new TripEnd(TripOutcome.Refused, why));
            return;
        }
        if (under != going) return;
        if (Array.Find(origins, origin => origin.IsFarFrom(taken[0].At, OriginWithin)) is SceneOrigin origin)
        {
            WorldOriginCommitReceipt moved;
            try
            {
                using OriginMove move = origin.Prepare(taken[0].At);
                moved = move.Take();
            }
            catch (EngineCallException refused)
            {
                Fail(going, new TripEnd(TripOutcome.OriginRefused, refused.Message));
                return;
            }
            // From here on nothing can be refused. If a line on the list of what moves with the origin throws, the trip is still under
            // way, for nobody has moved.
            origin.Moved(moved);
            for (int i = 0; i < taken.Count; i++) taken[i] = taken[i] with { At = Innermost(rules.Settles(taken[i].Who, taken[i].At)) };
        }

        // Everyone is moved before anyone is told.
        (ActorId Who, Place? From, Place To)[] went = [.. taken.Select(one => (one.Who.Who, roster.PresenceOf(one.Who.Who) == Presence.Away ? null : atlas[roster.Where(one.Who.Who)!.Value.Place], atlas[one.At.Place]))];
        roster.SetDown([.. taken.Select(one => (one.Who.Who, one.At))]);
        foreach (Traveller one in along)
            if (!taken.Exists(other => other.Who == one) && roster.LeaveOut(one.Who)) NoRoom(one.Who);
        under = null;
        try
        {
            foreach ((ActorId who, Place? from, Place place) in went)
                if (from != place) edges.Tell(who, from, place);
        }
        finally
        {
            // They have arrived, also when a line on the list has thrown.
            End(going, new TripEnd(TripOutcome.Arrived));
        }
    }

    /// <summary>Finds everyone who goes a spot, the player first. It answers who must have one and has none.</summary>
    private ActorId? FindRoom(Trip trip, in Spot to)
    {
        company.Clear();
        along.Clear();
        taken.Clear();
        Traveller first = new(player, roster.SizeOf(player), MustFit: true);
        if (RoomFor(first, to) is not Spot stands) return player;
        taken.Add(new Arrival(first, stands));
        // Company goes along with whoever is carried off, and stays by someone who is only moved a little.
        if (roster.IsElsewhere(player, stands)) roster.CompanyOf(player, company);
        foreach (ActorId who in company) along.Add(new Traveller(who, roster.SizeOf(who)));
        rules.Party(trip, along);
        foreach (Traveller one in along)
            if (RoomFor(one, stands) is Spot at) taken.Add(new Arrival(one, at));
            else if (one.MustFit) return one.Who;
        return null;
    }

    /// <summary>Where the game has someone stand, as the innermost place there has it. Ground that isn't ready is no room.</summary>
    private Spot? RoomFor(in Traveller who, in Spot near)
    {
        if (rules.Room(who, near, taken) is not Spot at) return null;
        at = Innermost(at);
        return roster.IsReady(at) ? at : null;
    }

    private Spot Innermost(in Spot at) => atlas.In(atlas.At(at).Name, at);

    private void Fail(Going going, in TripEnd end)
    {
        if (under != going) return;
        under = null;
        End(going, end);
    }

    /// <summary>Whoever asked is told, whatever comes of the ground.</summary>
    private static void End(Going going, in TripEnd end)
    {
        try
        {
            if (end.Arrived) going.Place.Arrived();
            else going.Place.LetGo();
        }
        finally
        {
            going.Trip.Then?.Invoke(end);
        }
    }
}
