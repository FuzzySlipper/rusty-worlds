using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace RustyWorlds.Places;

/// <summary>
/// The one way for the player to get from one place to another without walking there: a door, a spell, a journey, a defeat, a
/// loaded game. It asks whether they may go, has the place made ready, finds everyone a clear spot, moves them all at once and
/// tells the same list that hears of those who walk (<see cref="Edges"/>). Those close behind may come through a door after them.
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
    private static readonly Part timedAs = new("places");

    /// <summary>How long it is before someone who had no room is asked in again, in seconds of play.</summary>
    private const double Again = 1;

    private readonly SceneOrigin[] origins = [.. origins];
    private readonly List<(ActorId Who, double At)> unseen = [];
    private readonly List<ActorId> company = [];
    private readonly List<Traveller> along = [];
    private readonly List<Arrival> taken = [];
    private readonly List<ReturnEntry> returns = [];
    private Going? under;

    // Those who come through the last door after the player, by when they first and next try to.
    private readonly List<Follower> after = [];

    private sealed record Going(Trip Trip, IGetsReady Place);
    private readonly record struct Follower(ActorId Who, Spot To, double First, double Next);

    /// <summary>Whose trips these are.</summary>
    public ActorId Player => player;

    internal Spot? CurrentSpot => roster.Where(player);

    /// <summary>
    /// How far from the origin of its session a spot may lie without the origin moving there, in metres: the distance the game gives
    /// <see cref="SceneOrigin.Follow"/>. By default it moves on every trip.
    /// </summary>
    public float OriginWithin { get; init; }

    /// <summary>The trip that is being made ready, or null.</summary>
    public Trip? UnderWay => under?.Trip;

    /// <summary>
    /// Recorded apart-place return stack from outermost to innermost. Updated atomically only when a crossing commits,
    /// cleared when arriving on an outermost ground, and preserved untouched on every failed crossing.
    /// </summary>
    public IReadOnlyList<ReturnEntry> Returns => returns;

    /// <summary>The recorded return spot out of the current apart place, or null when none is recorded.</summary>
    public Spot? ReturnSpot => returns.Count > 0 ? returns[^1].ReturnSpot : null;

    /// <summary>The outermost continuation spot resolved outward from the current apart place's return spot, or the player's current spot otherwise.</summary>
    public Spot? ContinuationSpot
    {
        get
        {
            if (returns.Count == 0) return roster.Where(player);
            Spot current = returns[^1].ReturnSpot;
            for (int depth = 0; depth < 32; depth++)
            {
                Place? place = atlas.TryFind(current.Place);
                if (place is null || place.Ground.Around is null) return current;
                if (TryReturnSpot(place.Ground.Name, out Spot next) && !atlas.Within(next.Place, place.Ground.Name))
                    current = next;
                else
                    current = atlas.TrySnap(new Spot(place.Ground.Around.Name, place.Ground.At));
            }
            return current;
        }
    }

    /// <summary>Reads the recorded apart-place return stack for saving alongside the ledger.</summary>
    public IReadOnlyList<ReturnEntry> ReadReturns() => returns.Count == 0 ? [] : [.. returns];

    /// <summary>Restores a saved apart-place return stack before completing a cold-landing save load.</summary>
    public void RestoreReturns(IReadOnlyList<ReturnEntry>? saved)
    {
        returns.Clear();
        if (saved is null) return;
        for (int i = 0; i < saved.Count; i++)
        {
            ReturnEntry entry = saved[i];
            if (string.IsNullOrWhiteSpace(entry.ApartPlace))
                throw new ArgumentException("Saved return entry has an empty ApartPlace.", nameof(saved));
            if (string.IsNullOrWhiteSpace(entry.ReturnSpot.Place))
                throw new ArgumentException("Saved return entry has an empty ReturnSpot.Place.", nameof(saved));
            returns.Add(entry);
        }
    }

    internal bool TryReturnSpot(string apartGroundName, out Spot spot)
    {
        for (int i = returns.Count - 1; i >= 0; i--)
        {
            if (string.Equals(returns[i].ApartPlace, apartGroundName, StringComparison.Ordinal))
            {
                spot = returns[i].ReturnSpot;
                return true;
            }
        }
        spot = default;
        return false;
    }

    /// <summary>
    /// Whether the world has to be held now: while a trip that asks for it is made ready, and whenever the player doesn't stand on
    /// ground that is ready, whatever went wrong. Nothing falls, and nobody attacks, until they do.
    /// </summary>
    public bool HoldsWorld => under is { Trip.HoldsWorld: true } || roster.PresenceOf(player) == Presence.Away || roster.Where(player) is not Spot at || !roster.IsReady(at);

    /// <summary>
    /// Asks for a trip. It returns why it can't be, in the game's words, and then nothing has changed, a trip under way goes on, and
    /// <see cref="Trip.Then"/> is never told. Or it returns null, and the trip begins, instead of any other that wasn't ready yet.
    /// Nobody moves before the next <see cref="Step"/>.
    /// </summary>
    public string? Ask(Trip trip)
    {
        ArgumentNullException.ThrowIfNull(trip);
        if (rules.Refuses(trip) is string why) return why;
        IGetsReady place = rules.MakeReady(trip) ?? throw new InvalidOperationException($"ICrossingRules.MakeReady returned null for trip '{trip.Why}' to '{trip.Place}'.");
        Going? before = under;
        under = new Going(trip, place);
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
        using Timing timing = timedAs.Time();
        for (int i = unseen.Count - 1; i >= 0; i--)
        {
            if (unseen[i].At > roster.Now) continue;
            if (roster.GoAfter(unseen[i].Who)) unseen[i] = (unseen[i].Who, roster.Now + Again);
            else unseen.RemoveAt(i);
        }
        if (after.Count > 0 && !HoldsWorld) LetIn();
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
        if (under != going) return;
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

        Spot? fromPlayerSpot = roster.PresenceOf(player) == Presence.Away ? null : roster.Where(player);
        SeeWhoFollows(going.Trip, to);
        (ActorId Who, Place? From, Place To)[] went = Move();
        UpdateReturns(going.Trip, fromPlayerSpot, taken[0].At);
        LeaveOut();
        under = null;
        try
        {
            rules.Moved(going.Trip, taken);
            Tell(went);
        }
        finally
        {
            taken.Clear();
            along.Clear();
            // They have arrived, also when a line on the list has thrown.
            End(going, new TripEnd(TripOutcome.Arrived));
        }
    }

    private void UpdateReturns(Trip trip, Spot? fromSpot, in Spot toSpot)
    {
        Place toGround = atlas.At(toSpot).Ground;
        if (toGround.Around is null)
        {
            returns.Clear();
            return;
        }

        for (int i = returns.Count - 1; i >= 0; i--)
        {
            if (!string.Equals(returns[i].ApartPlace, toGround.Name, StringComparison.Ordinal)) continue;
            if (i + 1 < returns.Count) returns.RemoveRange(i + 1, returns.Count - i - 1);
            if (trip.ReturnTo is Spot explicitOverride)
                returns[i] = new ReturnEntry(toGround.Name, Innermost(explicitOverride));
            return;
        }

        Place? fromGround = fromSpot is Spot departed && atlas.TryFind(departed.Place) is Place fromPlace ? fromPlace.Ground : null;
        if (fromGround == toGround)
        {
            // Stayed on the same apart ground (e.g. unstick or internal move): keep structural fallback unless explicitly overridden.
            if (trip.ReturnTo is Spot sameGroundReturn)
                returns.Add(new ReturnEntry(toGround.Name, Innermost(sameGroundReturn)));
            return;
        }

        if (fromGround is not null && atlas.Within(fromGround.Name, toGround.Name))
        {
            // Ascending from a nested apart place into an ancestor with no recorded entry: discard child entries and keep structural fallback unless explicitly overridden.
            for (int i = returns.Count - 1; i >= 0; i--)
                if (atlas.Within(returns[i].ApartPlace, toGround.Name)) returns.RemoveAt(i);
            if (trip.ReturnTo is Spot explicitAncestorReturn)
                returns.Add(new ReturnEntry(toGround.Name, Innermost(explicitAncestorReturn)));
            return;
        }

        if (fromGround is not null && !atlas.Within(toGround.Name, fromGround.Name))
            returns.Clear();

        if (trip.ReturnTo is Spot explicitReturn)
            returns.Add(new ReturnEntry(toGround.Name, Innermost(explicitReturn)));
        else if (trip.Through is Spot door && !atlas.Within(door.Place, toGround.Name))
            returns.Add(new ReturnEntry(toGround.Name, Innermost(door)));
        else if (fromSpot is Spot from && fromGround is not null && atlas.Within(toGround.Name, fromGround.Name))
            returns.Add(new ReturnEntry(toGround.Name, Innermost(from)));
    }

    /// <summary>Moves everyone who has a spot, before anyone is told. It answers who has crossed an edge by that, and from where.</summary>
    /// <param name="follow">Whether they come through a door behind the player. Then they come from where they were, though that may be gone by now.</param>
    private (ActorId Who, Place? From, Place To)[] Move(bool follow = false)
    {
        (ActorId Who, Place? From, Place To)[] went = [.. taken.Select(one =>
            (one.Who.Who, (!follow && roster.PresenceOf(one.Who.Who) == Presence.Away) || roster.Where(one.Who.Who) is not Spot from ? null : atlas[from.Place], atlas[one.At.Place]))];
        roster.SetDown([.. taken.Select(one => (one.Who.Who, one.At))]);
        return went;
    }

    private void Tell((ActorId Who, Place? From, Place To)[] went)
    {
        foreach ((ActorId who, Place? from, Place to) in went)
            if (from != to) edges.Tell(who, from, to);
    }

    /// <summary>
    /// Asks the game who comes after the player, while everyone still stands where they stood. Whoever hasn't come through the last
    /// door by now stays where they are. None of it is saved: in a game saved within that moment they are still on their side.
    /// </summary>
    private void SeeWhoFollows(Trip trip, in Spot to)
    {
        after.Clear();
        if (trip.Through is not Spot door) return;
        foreach (ActorId who in roster.Awake)
        {
            if (who == player || along.Exists(one => one.Who == who) || roster.KeepsCompany(who) || roster.Where(who) is not Spot at || !atlas.Together(at.Place, door.Place)) continue;
            if (rules.Follows(trip, who, Vector3.Distance(atlas.In(door.Place, at).Feet, door.Feet)) is not double later) continue;
            double when = roster.Now + Math.Max(later, 0);
            after.Add(new Follower(who, to, when, when));
        }
    }

    /// <summary>Lets those through the door whose time has come, one after the other, if there is room for them.</summary>
    private void LetIn()
    {
        for (int i = 0; i < after.Count;)
        {
            Follower one = after[i];
            if (one.Next > roster.Now)
            {
                i++;
                continue;
            }
            if (!roster.IsAbout(one.Who) || rules.GivesUp(one.Who, roster.Now - one.First))
            {
                after.RemoveAt(i);
                continue;
            }
            taken.Clear();
            along.Clear();
            Traveller first = new(one.Who, roster.SizeOf(one.Who));
            if (RoomFor(first, one.To) is not Spot at)
            {
                after[i++] = one with { Next = roster.Now + Again };
                continue;
            }
            after.RemoveAt(i);
            taken.Add(new Arrival(first, at));
            AndCompany(one.Who);
            foreach (Traveller other in along)
                if (RoomFor(other, at) is Spot by) taken.Add(new Arrival(other, by));
            (ActorId Who, Place? From, Place To)[] went = Move(follow: true);
            LeaveOut();
            Tell(went);
        }
    }

    private void AndCompany(ActorId leader)
    {
        company.Clear();
        roster.CompanyOf(leader, company);
        foreach (ActorId who in company) along.Add(new Traveller(who, roster.SizeOf(who)));
    }

    /// <summary>Company for whom there was no room comes later.</summary>
    private void LeaveOut()
    {
        foreach (Traveller one in along)
            if (!taken.Exists(other => other.Who == one) && roster.LeaveOut(one.Who)) NoRoom(one.Who);
    }

    /// <summary>Finds everyone who goes a spot, the player first. It answers who must have one and has none.</summary>
    private ActorId? FindRoom(Trip trip, in Spot to)
    {
        along.Clear();
        taken.Clear();
        Traveller first = new(player, roster.SizeOf(player), MustFit: true);
        if (RoomFor(first, to) is not Spot stands) return player;
        taken.Add(new Arrival(first, stands));
        // Company goes along with whoever is carried off, and stays by someone who is only moved a little.
        if (roster.IsElsewhere(player, stands)) AndCompany(player);
        rules.Party(trip, along);
        foreach (Traveller one in along)
            if (RoomFor(one, stands) is Spot at) taken.Add(new Arrival(one, at));
            else if (one.MustFit) return one.Who;
        return rules.AlsoFits(trip, taken);
    }

    /// <summary>Where the game has someone stand, as the innermost place there has it. Ground that isn't ready is no room.</summary>
    private Spot? RoomFor(in Traveller who, in Spot near)
    {
        if (rules.Room(who, near, taken) is not Spot at) return null;
        at = Innermost(at);
        return roster.IsReady(at) ? at : null;
    }

    /// <summary>The same spot by the place it is really in, whose coordinates are as exact far out as they are at home.</summary>
    internal Spot Innermost(in Spot at) => atlas.Innermost(at);

    private void Fail(Going going, in TripEnd end)
    {
        if (under != going) return;
        under = null;
        taken.Clear();
        along.Clear();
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
