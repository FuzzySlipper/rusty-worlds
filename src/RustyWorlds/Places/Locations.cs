using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Roads;

namespace RustyWorlds.Places;

/// <summary>How an actor is situated in the world right now.</summary>
public enum LocationKind
{
    /// <summary>The actor has a live resident body in the scene on foot (awake or asleep in the roster, not travelling off-scene).</summary>
    Resident,

    /// <summary>The actor is travelling off-scene (for example on an active <see cref="RoadTravel"/> trip, or in company of a travelling leader) and has no live resident body at their departure place.</summary>
    Travelling,

    /// <summary>The actor has a known spot (loaded or unloaded), but has no live resident body in the scene right now.</summary>
    Away,

    /// <summary>The actor has no known spot right now (at home unloaded, nowhere, or gone for good).</summary>
    Nowhere,
}

/// <summary>
/// Single authoritative location answer for an actor: where they are, whether they have a live resident body there,
/// whether they are inside an apart place, and where they return/continue outside it.
/// </summary>
/// <param name="Kind">Whether the actor is resident with a live body, travelling off-scene, away, or nowhere.</param>
/// <param name="Spot">Authoritative spot (from <see cref="RoadTravel"/> while travelling, otherwise <see cref="Roster.Where"/>), or null when <see cref="LocationKind.Nowhere"/>.</param>
/// <param name="Place">The <see cref="Places.Place"/> holding <paramref name="Spot"/> (or its land for an unmade square), or null when unknown/nowhere.</param>
/// <param name="Presence">The actor's roster presence when not travelling, or <see cref="Actors.Presence.Away"/> while travelling off-scene.</param>
/// <param name="InApartPlace">Whether <paramref name="Place"/> lies in an apart place (<see cref="Place.Ground"/> has a non-null <see cref="Place.Around"/>).</param>
/// <param name="ReturnSpot">Immediate return spot outside the current apart place (recorded by <see cref="Crossings"/> or structurally derived from <see cref="Atlas"/>), or null when not in an apart place.</param>
/// <param name="ContinuationSpot">Outermost-ground spot: <paramref name="Spot"/> when on an outermost ground, or the outermost return spot when inside one or nested apart places.</param>
public readonly record struct Location(
    LocationKind Kind,
    Spot? Spot,
    Place? Place,
    Presence Presence,
    bool InApartPlace,
    Spot? ReturnSpot,
    Spot? ContinuationSpot)
{
    /// <summary>Whether the actor currently has a live resident body in the scene at <see cref="Spot"/>.</summary>
    public bool HasLiveBody => Kind == LocationKind.Resident;

    /// <summary>Whether the actor is currently travelling off-scene (for example on a map road trip).</summary>
    public bool IsTravelling => Kind == LocationKind.Travelling;

    /// <summary>The exact place name of <see cref="Spot"/>, or null when <see cref="LocationKind.Nowhere"/>.</summary>
    public string? PlaceName => Spot?.Place;
}

/// <summary>Plain saveable location authority state (recorded apart-place return stack).</summary>
public sealed record LocationState(IReadOnlyList<ReturnEntry> Returns);

/// <summary>
/// Single authoritative location query over <see cref="Atlas"/>, <see cref="Ledger"/>, <see cref="Roster"/>,
/// optional <see cref="Crossings"/>, and optional <see cref="RoadTravel"/>.
/// <para>Answers in one zero-allocation call: what place an actor is in, whether they have a live resident body there
/// (never leaking an abandoned body while travelling on a road), and their return/continuation spot when inside an
/// apart room or dungeon.</para>
/// </summary>
public sealed class Locations(
    Atlas atlas,
    Ledger ledger,
    Roster roster,
    Crossings? crossings = null,
    RoadTravel? travel = null)
{
    private const int MaxChainDepth = 32;

    private readonly Atlas atlas = atlas ?? throw new ArgumentNullException(nameof(atlas));
    private readonly Ledger ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
    private readonly Roster roster = roster ?? throw new ArgumentNullException(nameof(roster));

    /// <summary>The place hierarchy consulted by this authority.</summary>
    public Atlas Atlas => atlas;

    /// <summary>Authoritative location of <paramref name="who"/> right now. Allocates nothing in steady state.</summary>
    public Location Of(ActorId who) => Resolve(who, moment: null);

    /// <summary>Authoritative location of <paramref name="who"/> at <paramref name="moment"/>. Allocates nothing in steady state.</summary>
    public Location Of(ActorId who, double moment) => Resolve(who, moment);

    /// <summary>Whether <paramref name="who"/> currently has a live resident body in the scene (false while travelling on a map or away).</summary>
    public bool HasLiveBody(ActorId who) => !IsTravelling(who) && roster.PresenceOf(who) != Presence.Away && roster.Where(who) is not null;

    /// <summary>Whether <paramref name="who"/> (or the leader they keep company with) is currently on an active <see cref="RoadTravel"/> trip.</summary>
    public bool IsTravelling(ActorId who)
    {
        if (travel is not { IsActive: true }) return false;
        if (who == travel.Player) return true;
        return InCompanyOf(who, travel.Player);
    }

    /// <summary>Authoritative spot of <paramref name="who"/> (convenient for wiring <see cref="Developing.Inspector.Where"/>).</summary>
    public Spot? SpotOf(ActorId who) => Resolve(who, moment: null).Spot;

    /// <summary>Authoritative spot of <paramref name="who"/> at <paramref name="moment"/>.</summary>
    public Spot? SpotOf(ActorId who, double moment) => Resolve(who, moment).Spot;

    /// <summary>Current <see cref="Place"/> of <paramref name="who"/>, or null when nowhere/unknown.</summary>
    public Place? PlaceOf(ActorId who) => Resolve(who, moment: null).Place;

    /// <summary>Immediate return spot out of <paramref name="who"/>'s current apart place, or null when not in an apart place.</summary>
    public Spot? ReturnSpotOf(ActorId who) => Resolve(who, moment: null).ReturnSpot;

    /// <summary>Outermost-ground continuation spot of <paramref name="who"/> (their current spot on outermost ground, or their outermost return spot when inside apart places).</summary>
    public Spot? ContinuationSpotOf(ActorId who) => Resolve(who, moment: null).ContinuationSpot;

    /// <summary>Whether <paramref name="who"/> has a live resident body on the same ground as <paramref name="place"/>.</summary>
    public bool IsResidentOn(ActorId who, string place)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(place);
        return HasLiveBody(who) && roster.Where(who) is Spot at && atlas.Together(at.Place, place);
    }

    /// <summary>
    /// Whether both <paramref name="first"/> and <paramref name="second"/> have live resident bodies on the same ground.
    /// Always false when either actor is travelling off-scene or away, preventing abandoned-body observation leaks.
    /// </summary>
    public bool ShareLiveGround(ActorId first, ActorId second) =>
        HasLiveBody(first) && HasLiveBody(second)
        && roster.Where(first) is Spot a && roster.Where(second) is Spot b
        && atlas.Together(a.Place, b.Place);

    /// <summary>
    /// Helper for <see cref="Playing.ISightRules.BeginningOf"/>: returns the scene offset of <paramref name="place"/> only when
    /// <paramref name="observer"/> has a live resident body on the same loaded ground as <paramref name="place"/>; returns null
    /// while travelling off-scene, away, or on different ground.
    /// </summary>
    public Vector3? SceneBeginningOf(ActorId observer, string place, Grounds grounds)
    {
        ArgumentNullException.ThrowIfNull(grounds);
        ArgumentException.ThrowIfNullOrWhiteSpace(place);
        if (!HasLiveBody(observer) || roster.Where(observer) is not Spot at || !atlas.Together(at.Place, place))
            return null;
        return grounds.GroundAt(at) != Ground.Elsewhere ? grounds.SceneOffset(place) : null;
    }

    /// <summary>Reads recorded apart-place return state for saving alongside the ledger.</summary>
    public LocationState Read() => new(crossings?.ReadReturns() ?? []);

    /// <summary>Restores saved apart-place return state before completing a cold-landing save load.</summary>
    public void Restore(LocationState? state) => crossings?.RestoreReturns(state?.Returns);

    private Location Resolve(ActorId who, double? moment)
    {
        if (IsTravelling(who))
        {
            Spot spot = moment is double at ? travel!.Where(at) : travel!.Where();
            Place? place = atlas.TryFind(spot.Place);
            ResolveReturn(who, spot, place, out bool inApart, out Spot? returnSpot, out Spot? continuationSpot);
            return new Location(LocationKind.Travelling, spot, place, Presence.Away, inApart, returnSpot, continuationSpot);
        }

        Presence presence = roster.PresenceOf(who);
        Spot? where = roster.Where(who);
        if (where is not Spot current)
            return new Location(LocationKind.Nowhere, null, null, presence, false, null, null);

        Place? currentPlace = atlas.TryFind(current.Place);
        LocationKind kind = presence != Presence.Away ? LocationKind.Resident : LocationKind.Away;
        ResolveReturn(who, current, currentPlace, out bool apart, out Spot? ret, out Spot? cont);
        return new Location(kind, current, currentPlace, presence, apart, ret, cont);
    }

    private void ResolveReturn(ActorId who, in Spot spot, Place? place, out bool inApart, out Spot? returnSpot, out Spot? continuationSpot)
    {
        if (place is null || place.Ground.Around is null)
        {
            inApart = false;
            returnSpot = null;
            continuationSpot = spot;
            return;
        }

        inApart = true;
        bool useCrossings = crossings is not null && (who == crossings.Player || InCompanyOf(who, crossings.Player));
        string apartGround = place.Ground.Name;

        if (useCrossings && crossings!.TryReturnSpot(apartGround, out Spot recorded))
        {
            returnSpot = recorded;
            Spot start = crossings.TryOutermostReturnSpot(apartGround, out Spot outermost) ? outermost : recorded;
            continuationSpot = ResolveToOutermost(start, useCrossings);
            return;
        }

        Spot structural = StructuralOutward(place.Ground);
        returnSpot = structural;
        continuationSpot = ResolveToOutermost(structural, useCrossings);
    }

    private Spot ResolveToOutermost(Spot current, bool useCrossings)
    {
        for (int depth = 0; depth < MaxChainDepth; depth++)
        {
            Place? place = atlas.TryFind(current.Place);
            if (place is null || place.Ground.Around is null) return current;
            if (useCrossings && crossings!.TryReturnSpot(place.Ground.Name, out Spot recorded))
                current = recorded;
            else
                current = StructuralOutward(place.Ground);
        }
        return current;
    }

    private Spot StructuralOutward(Place apartGround)
    {
        Place outer = apartGround.Around!;
        return atlas.TrySnap(new Spot(outer.Name, apartGround.At));
    }

    private bool InCompanyOf(ActorId who, ActorId target)
    {
        if (!ledger.Knows(who)) return false;
        ActorId current = who;
        for (int depth = 0; depth < MaxChainDepth; depth++)
        {
            if (ledger.WhereaboutsOf(current) is not { Kind: WhereKind.Company, With: ActorId leader }) return false;
            if (leader == target) return true;
            if (!ledger.Knows(leader)) return false;
            current = leader;
        }
        return false;
    }
}
