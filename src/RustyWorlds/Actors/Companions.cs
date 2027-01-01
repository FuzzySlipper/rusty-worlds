using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// Shared companion and hireling coordinator over <see cref="Ledger"/>, <see cref="Roster"/>, <see cref="Sides"/>,
/// optional <see cref="Locations"/>, <see cref="ClearSpots"/>, <see cref="Contents"/>, and <see cref="Yields"/>.
/// <para>Keeps a leader's small party on the same <see cref="ActorId"/> identities without creating a second actor list:
/// <see cref="CompanionOrder.Follow"/>, <see cref="CompanionOrder.Stay"/>, <see cref="CompanionOrder.Guard"/>,
/// dismissal / voluntary departure / friendly-fire betrayal, atomic pack/gear exchange via <see cref="Contents"/> + <see cref="Deal"/>,
/// atomic crossing &amp; holdback coordination with <see cref="Crossings"/>, safe same-ground regrouping, mortal vs. protected
/// lifecycle, and companion-assisted extraction into <see cref="DefeatRecovery"/>.</para>
/// <para>Steady-state <see cref="Step"/> and <see cref="Evaluate(ActorId, Knowing)"/> make zero heap allocations.</para>
/// </summary>
public sealed class Companions : IExplains
{
    private readonly ActorId leader;
    private readonly Ledger ledger;
    private readonly Roster roster;
    private readonly Sides sides;
    private readonly ICompanionRules rules;
    private readonly Locations? locations;
    private readonly ClearSpots? clearSpots;
    private readonly Contents? contents;
    private readonly Yields? yields;
    private CompanionTuning tuning;

    private readonly List<Member> members = [];
    private readonly List<ActorId> activeIds = [];
    private readonly List<(ActorId Who, Spot WaitSpot, ActorId? DependentAnchor)> pendingHoldbacks = [];
    private readonly (ActorId Who, Spot At)[] singlePlace = new (ActorId, Spot)[1];
    private Trip? pendingTrip;

    public Companions(
        ActorId leader,
        Ledger ledger,
        Roster roster,
        Sides sides,
        ICompanionRules? rules = null,
        Locations? locations = null,
        ClearSpots? clearSpots = null,
        Contents? contents = null,
        Yields? yields = null,
        CompanionTuning? tuning = null)
    {
        this.leader = leader;
        this.ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        this.roster = roster ?? throw new ArgumentNullException(nameof(roster));
        this.sides = sides ?? throw new ArgumentNullException(nameof(sides));
        this.rules = rules ?? DefaultCompanionRules.Instance;
        this.locations = locations;
        this.clearSpots = clearSpots;
        this.contents = contents;
        this.yields = yields;
        this.tuning = (tuning ?? new CompanionTuning()).Validate();
    }

    /// <summary>The leader whom these companions serve.</summary>
    public ActorId Leader => leader;

    /// <summary>Number of active companions currently in service.</summary>
    public int Count => members.Count;

    /// <summary>Read-only list of active companion IDs in party order (zero allocations to inspect).</summary>
    public IReadOnlyList<ActorId> Active => activeIds;

    /// <summary>Current distance, stuck-regroup, and party-size tuning.</summary>
    public CompanionTuning Tuning
    {
        get => tuning;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            tuning = value.Validate();
        }
    }

    /// <summary>Whether <paramref name="who"/> is currently an active companion of <see cref="Leader"/>.</summary>
    public bool Contains(ActorId who) => IndexOf(who) >= 0;

    /// <summary>Current order of <paramref name="who"/>, or null if not in active service.</summary>
    public CompanionOrder? OrderOf(ActorId who)
    {
        int index = IndexOf(who);
        return index >= 0 ? members[index].Order : null;
    }

    /// <summary>Configured mortality policy of <paramref name="who"/>, or null if not in active service.</summary>
    public CompanionMortality? MortalityOf(ActorId who)
    {
        int index = IndexOf(who);
        return index >= 0 ? members[index].Mortality : null;
    }

    /// <summary>Whether <paramref name="who"/> is an active companion protected from death in ordinary play.</summary>
    public bool IsProtected(ActorId who)
    {
        int index = IndexOf(who);
        return index >= 0 && members[index].Mortality == CompanionMortality.Protected;
    }

    /// <summary>Copies active companion IDs into <paramref name="into"/> without allocating, returning how many were written.</summary>
    public int CopyActive(Span<ActorId> into)
    {
        int count = Math.Min(members.Count, into.Length);
        for (int i = 0; i < count; i++) into[i] = members[i].Who;
        return count;
    }

    /// <summary>Reads a companion's current status without allocating.</summary>
    public bool TryGetStatus(ActorId who, out CompanionStatus status)
    {
        int index = IndexOf(who);
        if (index < 0)
        {
            status = default;
            return false;
        }
        Member m = members[index];
        Fate fate = ledger.Knows(who) ? ledger.FateOf(who) : Fate.Removed;
        status = new CompanionStatus(
            m.Who,
            m.Order,
            m.Mortality,
            fate,
            m.JoinedAt,
            m.WaitSpot,
            m.GuardSpot,
            m.GuardActor,
            m.HeldBack,
            m.HeldBackAt,
            m.FriendlyFireHits,
            m.FriendlyFireDamage,
            AccompaniesLeaderChain(m.Who));
        return true;
    }

    /// <summary>
    /// Brings an existing actor into <see cref="Leader"/>'s service under their same <see cref="ActorId"/>.
    /// Returns null on success, or a reason string when refused by capacity, fate, or <see cref="ICompanionRules.MayJoin"/>.
    /// </summary>
    public string? Join(
        ActorId companion,
        double now,
        CompanionOrder initialOrder = CompanionOrder.Follow,
        Spot? post = null,
        ActorId? guardActor = null)
    {
        if (companion == leader) throw new ArgumentException("An actor cannot join their own company.", nameof(companion));
        if (!Enum.IsDefined(initialOrder)) throw new ArgumentOutOfRangeException(nameof(initialOrder));
        if (guardActor == companion) throw new ArgumentException("A companion cannot guard themselves.", nameof(guardActor));

        Line line = ledger.Line(companion);
        if (IndexOf(companion) >= 0) return "Already in service.";
        if (line.Over || line.Fate is Fate.Dead or Fate.Removed) return "Cannot join while dead or removed.";
        if (members.Count >= tuning.MaxPartySize) return "The party is full.";
        if (rules.MayJoin(companion, members.Count) is string refused) return refused;

        Spot? staySpot = null;
        Spot? guardSpot = null;
        ActorId? resolvedGuardActor = null;
        Whereabouts whereabouts;

        switch (initialOrder)
        {
            case CompanionOrder.Follow:
                whereabouts = Whereabouts.InCompanyOf(leader);
                break;
            case CompanionOrder.Stay:
                Spot? resolvedWait = post ?? CurrentSpot(companion) ?? CurrentSpot(leader);
                if (resolvedWait is not Spot waitHere) return "No spot is known to stay at.";
                staySpot = Normalize(waitHere);
                whereabouts = Whereabouts.At(staySpot.Value);
                break;
            case CompanionOrder.Guard:
                if (post is Spot gSpot)
                {
                    guardSpot = Normalize(gSpot);
                    whereabouts = Whereabouts.At(guardSpot.Value);
                }
                else
                {
                    resolvedGuardActor = guardActor ?? leader;
                    whereabouts = Whereabouts.InCompanyOf(resolvedGuardActor.Value);
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(initialOrder));
        }

        CompanionMortality mortality = rules.Mortality(companion);
        bool? priorProtected = line.Protected;
        string? serviceSide = rules.ServiceSide(leader, companion) ?? SideNameOf(leader);
        string? priorSide = SetActorSide(companion, serviceSide, preserveWhenNull: true);

        ledger.Protect(companion, mortality == CompanionMortality.Protected);
        if (ledger.Holds(companion, leader) == Attitude.Hostile) ledger.Hold(companion, leader, null);

        roster.Send(companion, whereabouts);
        if (whereabouts.Kind == WhereKind.Company && roster.PresenceOf(companion) == Presence.Away && roster.PresenceOf(whereabouts.With!.Value) != Presence.Away)
            roster.GoAfter(companion);

        Member member = new(companion, initialOrder, mortality, now)
        {
            WaitSpot = staySpot,
            GuardSpot = guardSpot,
            GuardActor = resolvedGuardActor,
            PriorSide = priorSide,
            PriorProtected = priorProtected,
        };
        if (CurrentSpot(companion) is Spot current)
        {
            member.LastProgressFeet = current.Feet;
            member.HasProgressSample = true;
        }
        members.Add(member);
        activeIds.Add(companion);
        rules.OnJoined(companion, initialOrder, now);
        return null;
    }

    /// <summary>Applies the active service <see cref="Side"/> to an actor's parts (useful from <see cref="IActorMaker{TKept, TNotes}.Make"/> after reload).</summary>
    public void ApplyServiceSide(ActorId companion, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (IndexOf(companion) < 0) return;
        string? serviceSide = rules.ServiceSide(leader, companion) ?? SideNameOf(leader);
        if (serviceSide is null) return;
        if (actor.Has<Side>()) actor.Replace(new Side(serviceSide));
        else actor.Add(new Side(serviceSide));
    }

    /// <summary>Orders <paramref name="companion"/> to follow the leader, clearing any stay/guard post or holdback.</summary>
    public bool OrderFollow(ActorId companion, double now)
    {
        int index = IndexOf(companion);
        if (index < 0 || !IsAliveOrDown(companion)) return false;
        Member m = members[index];
        CompanionOrder was = m.Order;
        m.Order = CompanionOrder.Follow;
        m.WaitSpot = null;
        m.GuardSpot = null;
        m.GuardActor = null;
        m.HeldBack = false;
        m.HeldBackAt = null;
        m.StuckElapsed = 0f;
        m.HasProgressSample = false;

        roster.Send(companion, Whereabouts.InCompanyOf(leader));
        if (roster.PresenceOf(companion) == Presence.Away && roster.PresenceOf(leader) != Presence.Away)
            roster.GoAfter(companion);

        rules.OnOrderChanged(companion, was, CompanionOrder.Follow, now);
        return true;
    }

    /// <summary>Orders <paramref name="companion"/> to wait at <paramref name="at"/> (or their current spot) and remain there across leader crossings.</summary>
    public bool OrderStay(ActorId companion, double now, Spot? at = null)
    {
        int index = IndexOf(companion);
        if (index < 0 || !IsAliveOrDown(companion)) return false;
        Spot? resolved = at ?? CurrentSpot(companion) ?? CurrentSpot(leader);
        if (resolved is not Spot staySpot) return false;
        staySpot = Normalize(staySpot);

        Member m = members[index];
        CompanionOrder was = m.Order;
        m.Order = CompanionOrder.Stay;
        m.WaitSpot = staySpot;
        m.GuardSpot = null;
        m.GuardActor = null;
        m.HeldBack = false;
        m.HeldBackAt = null;
        m.StuckElapsed = 0f;
        m.HasProgressSample = false;

        roster.Send(companion, Whereabouts.At(staySpot));
        rules.OnOrderChanged(companion, was, CompanionOrder.Stay, now);
        return true;
    }

    /// <summary>
    /// Orders <paramref name="companion"/> to guard either a fixed <paramref name="spot"/> (stays at that post across crossings)
    /// or a specific <paramref name="actor"/> (defaults to <see cref="Leader"/>, accompanying them across crossings).
    /// </summary>
    public bool OrderGuard(ActorId companion, double now, ActorId? actor = null, Spot? spot = null)
    {
        if (actor == companion) throw new ArgumentException("A companion cannot guard themselves.", nameof(actor));
        int index = IndexOf(companion);
        if (index < 0 || !IsAliveOrDown(companion)) return false;

        Member m = members[index];
        CompanionOrder was = m.Order;
        m.Order = CompanionOrder.Guard;
        m.WaitSpot = null;
        m.HeldBack = false;
        m.HeldBackAt = null;
        m.StuckElapsed = 0f;
        m.HasProgressSample = false;

        if (spot is Spot guardSpot)
        {
            Spot normalized = Normalize(guardSpot);
            m.GuardSpot = normalized;
            m.GuardActor = null;
            roster.Send(companion, Whereabouts.At(normalized));
        }
        else
        {
            ActorId target = actor ?? leader;
            m.GuardSpot = null;
            m.GuardActor = target;
            roster.Send(companion, Whereabouts.InCompanyOf(target));
            if (roster.PresenceOf(companion) == Presence.Away && roster.PresenceOf(target) != Presence.Away)
                roster.GoAfter(companion);
        }

        rules.OnOrderChanged(companion, was, CompanionOrder.Guard, now);
        return true;
    }

    /// <summary>Explicitly dismisses <paramref name="companion"/> from service, restoring their prior side and protection state.</summary>
    public bool Dismiss(ActorId companion, double now, string? reason = null)
    {
        int index = IndexOf(companion);
        if (index < 0) return false;
        Depart(index, CompanionDepartureKind.Dismissed, now, reason);
        return true;
    }

    /// <summary>
    /// Records friendly fire dealt by the leader to <paramref name="companion"/> and applies the reaction chosen by
    /// <see cref="ICompanionRules.OnFriendlyFire"/> (warn, leave, or turn hostile).
    /// </summary>
    public FriendlyFireReaction NoteFriendlyFire(ActorId companion, double damage, double now, string? cause = null)
    {
        if (!double.IsFinite(damage) || damage < 0) throw new ArgumentOutOfRangeException(nameof(damage));
        int index = IndexOf(companion);
        if (index < 0) return FriendlyFireReaction.Tolerate;

        Member m = members[index];
        m.FriendlyFireHits++;
        m.FriendlyFireDamage += damage;
        m.LastFriendlyFireAt = now;

        FriendlyFireReaction reaction = rules.OnFriendlyFire(companion, m.FriendlyFireHits, m.FriendlyFireDamage, damage, now);
        switch (reaction)
        {
            case FriendlyFireReaction.Warn:
                rules.OnFriendlyFireWarning(companion, m.FriendlyFireHits, m.FriendlyFireDamage, now);
                break;
            case FriendlyFireReaction.Leave:
                Depart(index, CompanionDepartureKind.LeftOverHarm, now, cause ?? "friendly fire");
                break;
            case FriendlyFireReaction.TurnHostile:
                Depart(index, CompanionDepartureKind.TurnedHostile, now, cause ?? "friendly fire");
                break;
        }
        return reaction;
    }

    /// <summary>Atomically hands a chosen <see cref="Portion"/> from the leader's pack to <paramref name="companion"/> via <see cref="Contents"/> + <see cref="Deal"/>.</summary>
    public CompanionExchangeResult GiveItem(
        ActorId companion,
        Portion what,
        Cause? cause = null,
        bool asFarAsItFits = false,
        Leave with = Leave.Free,
        bool staysTheirs = false)
    {
        Deal deal = new(new Goes(leader, companion, what) { AsFarAsItFits = asFarAsItFits, With = with, StaysTheirs = staysTheirs })
        {
            Cause = cause,
        };
        return Exchange(companion, deal);
    }

    /// <summary>Atomically hands <paramref name="many"/> of <paramref name="item"/> from the leader's pack to <paramref name="companion"/> via <see cref="Contents"/> + <see cref="Deal"/>.</summary>
    public CompanionExchangeResult GiveItem(
        ActorId companion,
        ItemDefinitionId item,
        ulong many,
        Cause? cause = null,
        bool asFarAsItFits = false,
        Leave with = Leave.Free,
        bool staysTheirs = false)
    {
        Deal deal = new(new Goes(leader, companion, item, many) { AsFarAsItFits = asFarAsItFits, With = with, StaysTheirs = staysTheirs })
        {
            Cause = cause,
        };
        return Exchange(companion, deal);
    }

    /// <summary>Atomically takes a chosen <see cref="Portion"/> from <paramref name="companion"/>'s pack into the leader's pack via <see cref="Contents"/> + <see cref="Deal"/>.</summary>
    public CompanionExchangeResult TakeItem(
        ActorId companion,
        Portion what,
        Cause? cause = null,
        bool asFarAsItFits = false,
        Leave with = Leave.Free,
        bool staysTheirs = false)
    {
        Deal deal = new(new Goes(companion, leader, what) { AsFarAsItFits = asFarAsItFits, With = with, StaysTheirs = staysTheirs })
        {
            Cause = cause,
        };
        return Exchange(companion, deal);
    }

    /// <summary>Atomically takes <paramref name="many"/> of <paramref name="item"/> from <paramref name="companion"/>'s pack into the leader's pack via <see cref="Contents"/> + <see cref="Deal"/>.</summary>
    public CompanionExchangeResult TakeItem(
        ActorId companion,
        ItemDefinitionId item,
        ulong many,
        Cause? cause = null,
        bool asFarAsItFits = false,
        Leave with = Leave.Free,
        bool staysTheirs = false)
    {
        Deal deal = new(new Goes(companion, leader, item, many) { AsFarAsItFits = asFarAsItFits, With = with, StaysTheirs = staysTheirs })
        {
            Cause = cause,
        };
        return Exchange(companion, deal);
    }

    /// <summary>
    /// Runs an arbitrary atomic <see cref="Deal"/> (including simultaneous swaps between full packs) between <see cref="Leader"/>
    /// and an active, living <paramref name="companion"/> through <see cref="Contents.Do(Deal, out Refused?)"/>, respecting capacity,
    /// <see cref="ContainerStop.Kept"/>, and <see cref="Histories"/>.
    /// </summary>
    public CompanionExchangeResult Exchange(ActorId companion, Deal deal)
    {
        ArgumentNullException.ThrowIfNull(deal);
        if (contents is null) throw new InvalidOperationException("No Contents instance was provided to Companions for pack exchange.");
        int index = IndexOf(companion);
        if (index < 0) return new CompanionExchangeResult(false, WhyNot: "Not an active companion.");
        if (!ledger.Knows(companion) || ledger.FateOf(companion) != Fate.Alive)
            return new CompanionExchangeResult(false, WhyNot: "Companion cannot exchange gear right now.");
        if (rules.MayExchange(leader, companion) is string why)
            return new CompanionExchangeResult(false, WhyNot: why);

        for (int i = 0; i < deal.Parts.Count; i++)
        {
            Goes part = deal.Parts[i];
            if (!OnlyLeaderOrCompanion(part.From, companion) || !OnlyLeaderOrCompanion(part.To, companion))
                throw new ArgumentException("A companion pack exchange may only transfer between the leader and that companion.", nameof(deal));
        }

        Handover? handover = contents.Do(deal, out Refused? refused);
        return handover is not null
            ? new CompanionExchangeResult(true, Handover: handover, Refused: refused)
            : new CompanionExchangeResult(false, Refused: refused, WhyNot: refused?.Said);
    }

    /// <summary>
    /// Hook for <see cref="ICrossingRules.Party"/>: applies <see cref="ICompanionRules.MayCross"/> and
    /// <see cref="ICompanionRules.MustFitOnCrossing"/> to companions in <paramref name="along"/> without mutating state yet.
    /// Dependent guards whose guarded actor is held back are also held back together with their anchor.
    /// Any held-back companion is only committed in <see cref="OnCrossingMoved"/> so failed crossings stay 100% coherent.
    /// </summary>
    public void FilterCrossingParty(Trip trip, List<Traveller> along)
    {
        ArgumentNullException.ThrowIfNull(trip);
        ArgumentNullException.ThrowIfNull(along);

        pendingTrip = trip;
        pendingHoldbacks.Clear();

        // Pass 1: hold back companions that are incapacitated or directly refused by MayCross.
        for (int i = along.Count - 1; i >= 0; i--)
        {
            ActorId who = along[i].Who;
            int index = IndexOf(who);
            if (index < 0) continue;

            bool down = !ledger.Knows(who) || ledger.FateOf(who) != Fate.Alive;
            if (down || !rules.MayCross(who, trip))
            {
                along.RemoveAt(i);
                Spot? waitAt = trip.Through ?? trip.ReturnTo ?? CurrentSpot(who) ?? CurrentSpot(leader);
                if (waitAt is Spot spot) pendingHoldbacks.Add((who, spot, null));
            }
        }

        // Pass 2 (fixed point): hold back any guard whose guarded actor is not crossing (held back or absent from along).
        bool removedAny;
        do
        {
            removedAny = false;
            for (int i = along.Count - 1; i >= 0; i--)
            {
                ActorId who = along[i].Who;
                int index = IndexOf(who);
                if (index < 0) continue;
                Member m = members[index];
                if (m.Order != CompanionOrder.Guard || m.GuardActor is not ActorId anchor || anchor == leader) continue;

                bool anchorCrossing = ContainsTraveller(along, anchor);
                if (anchorCrossing) continue;

                along.RemoveAt(i);
                Spot? anchorWait = TryPendingHoldbackSpot(anchor) ?? trip.Through ?? trip.ReturnTo ?? CurrentSpot(anchor) ?? CurrentSpot(who) ?? CurrentSpot(leader);
                if (anchorWait is Spot spot) pendingHoldbacks.Add((who, spot, anchor));
                removedAny = true;
            }
        }
        while (removedAny);

        // Pass 3: apply MustFit policy to companions that are crossing.
        for (int i = 0; i < along.Count; i++)
        {
            ActorId who = along[i].Who;
            if (IndexOf(who) < 0) continue;
            along[i] = along[i] with { MustFit = rules.MustFitOnCrossing(who, trip) };
        }
    }

    /// <summary>
    /// Hook for <see cref="ICrossingRules.Moved"/>: atomically commits held-back companions (moving their ledger whereabouts
    /// to their outside waiting spot before the old ground unloads, keeping dependent guards with their held anchor),
    /// resets stuck timers for companions that crossed, and rejoins previously held-back companions when the leader returns
    /// to shared ground.
    /// </summary>
    public void OnCrossingMoved(Trip trip, IReadOnlyList<Arrival> arrivals)
    {
        ArgumentNullException.ThrowIfNull(trip);
        ArgumentNullException.ThrowIfNull(arrivals);

        Spot? leaderSpot = FindLeaderArrival(arrivals) ?? CurrentSpot(leader);

        // 1. Rejoin previously held-back companions (anchors before dependent guards via fixed-point loop).
        if (leaderSpot is Spot landed)
            RejoinHeldBackOnGround(landed, trip);

        // 2. Reset progress tracking for companions that arrived with the leader.
        for (int i = 0; i < arrivals.Count; i++)
        {
            int index = IndexOf(arrivals[i].Who.Who);
            if (index < 0) continue;
            Member m = members[index];
            m.HeldBack = false;
            m.HeldBackAt = null;
            m.StuckElapsed = 0f;
            m.LastProgressFeet = arrivals[i].At.Feet;
            m.HasProgressSample = true;
        }

        // 3. Commit holdbacks decided during FilterCrossingParty for this exact trip.
        if (ReferenceEquals(pendingTrip, trip))
        {
            for (int i = 0; i < pendingHoldbacks.Count; i++)
            {
                (ActorId who, Spot rawSpot, ActorId? dependentAnchor) = pendingHoldbacks[i];
                int index = IndexOf(who);
                if (index < 0) continue;
                Member m = members[index];
                Spot waitSpot = Normalize(rawSpot);
                m.HeldBack = true;
                m.HeldBackAt = waitSpot;
                m.StuckElapsed = 0f;
                m.HasProgressSample = false;

                if (dependentAnchor is ActorId anchor && ledger.Knows(anchor) && !ledger.IsOver(anchor))
                    roster.Send(who, Whereabouts.InCompanyOf(anchor));
                else
                    roster.Send(who, Whereabouts.At(waitSpot));

                rules.OnHeldBack(who, trip, waitSpot);
            }
            pendingHoldbacks.Clear();
            pendingTrip = null;
        }
    }

    /// <summary>
    /// Optional hook for failed crossings (<see cref="Trip.Then"/> when <see cref="TripEnd.Arrived"/> is false).
    /// Clears pending holdback candidates; no companion whereabouts were mutated during <see cref="FilterCrossingParty"/>.
    /// </summary>
    public void OnCrossingFailed(Trip trip)
    {
        if (ReferenceEquals(pendingTrip, trip))
        {
            pendingHoldbacks.Clear();
            pendingTrip = null;
        }
    }

    /// <summary>
    /// Hook for <see cref="IHarmRules.FateChanged"/>: removes dead or removed companions cleanly while keeping
    /// protected downed companions in service until they recover.
    /// </summary>
    public void OnFateChanged(in FateChange change)
    {
        int index = IndexOf(change.Who);
        if (index < 0) return;

        if (change.Is == Fate.Dead)
        {
            Depart(index, CompanionDepartureKind.Died, roster.TimeOf(change.Who), change.Cause);
            return;
        }
        if (change.Is == Fate.Removed)
        {
            Depart(index, CompanionDepartureKind.Removed, roster.TimeOf(change.Who), change.Cause);
            return;
        }

        Member m = members[index];
        m.StuckElapsed = 0f;
        m.HasProgressSample = false;

        if (change.Is == Fate.Alive && m.HeldBack && m.HeldBackAt is Spot waitSpot && AccompaniesOrder(m))
        {
            if (HasLiveBody(leader) && CurrentSpot(leader) is Spot leaderSpot && SameGround(leaderSpot.Place, waitSpot.Place))
                RejoinHeldBackOnGround(leaderSpot, trip: null);
        }
    }

    /// <summary>
    /// Advances companion bookkeeping once per world step: observes mortal deaths/removals, checks game-owned
    /// voluntary departure rules, rejoins held-back companions when back on shared ground, and safely regroups
    /// separated or stuck following companions. Allocates zero heap memory in steady state.
    /// </summary>
    public void Step(double now, float seconds)
    {
        if (!double.IsFinite(now)) throw new ArgumentOutOfRangeException(nameof(now));
        if (!float.IsFinite(seconds) || seconds < 0f) throw new ArgumentOutOfRangeException(nameof(seconds));

        bool leaderLive = HasLiveBody(leader);
        Spot? leaderSpot = leaderLive ? CurrentSpot(leader) : null;

        for (int i = members.Count - 1; i >= 0; i--)
        {
            Member m = members[i];
            if (!ledger.Knows(m.Who))
            {
                Depart(i, CompanionDepartureKind.Removed, now, "forgotten");
                continue;
            }

            Fate fate = ledger.FateOf(m.Who);
            if (fate == Fate.Dead)
            {
                Depart(i, CompanionDepartureKind.Died, now, "died");
                continue;
            }
            if (fate == Fate.Removed)
            {
                Depart(i, CompanionDepartureKind.Removed, now, "removed");
                continue;
            }

            if (rules.DepartureReason(m.Who, now) is string departureWhy)
            {
                Depart(i, CompanionDepartureKind.Voluntary, now, departureWhy);
                continue;
            }

            if (fate == Fate.Down)
            {
                m.StuckElapsed = 0f;
                continue;
            }

            // Rejoin if leader walked back near where a held-back companion waited on shared ground.
            if (m.HeldBack && m.HeldBackAt is Spot waitSpot && leaderLive && leaderSpot is Spot backSpot && AccompaniesOrder(m))
            {
                if (CanRejoinHeldBack(m, backSpot, trip: null, requireProximity: true))
                {
                    RejoinMember(m, backSpot);
                    // Also allow any dependent guard held back with m to rejoin immediately.
                    RejoinHeldBackOnGround(backSpot, trip: null, requireProximity: true);
                }
                continue;
            }

            if (!m.HeldBack && leaderLive && leaderSpot is Spot anchorSpot && AccompaniesOrder(m))
            {
                ActorId followTarget = m.Order == CompanionOrder.Guard && m.GuardActor is ActorId guarded ? guarded : leader;
                if (!HasLiveBody(followTarget) || CurrentSpot(followTarget) is not Spot targetSpot) continue;
                if (!ShareLiveGround(followTarget, m.Who) || CurrentSpot(m.Who) is not Spot ownSpot) continue;

                Vector3 ownScene = roster.InScene(ownSpot.Place, ownSpot.Feet);
                Vector3 targetScene = roster.InScene(targetSpot.Place, targetSpot.Feet);
                float dist = Vector3.Distance(ownScene, targetScene);

                if (dist <= tuning.FollowDistance)
                {
                    m.StuckElapsed = 0f;
                    m.LastProgressFeet = ownSpot.Feet;
                    m.HasProgressSample = true;
                    continue;
                }

                bool needsRegroup = dist > tuning.RegroupDistance;
                if (!needsRegroup && dist > tuning.StuckDistance)
                {
                    if (!m.HasProgressSample)
                    {
                        m.LastProgressFeet = ownSpot.Feet;
                        m.HasProgressSample = true;
                    }
                    else
                    {
                        float moved = Vector3.Distance(ownSpot.Feet, m.LastProgressFeet);
                        if (moved >= tuning.StuckProgressEpsilon)
                        {
                            m.LastProgressFeet = ownSpot.Feet;
                            m.StuckElapsed = 0f;
                        }
                        else
                        {
                            m.StuckElapsed += seconds;
                            if (m.StuckElapsed >= tuning.StuckSeconds) needsRegroup = true;
                        }
                    }
                }
                else
                {
                    m.StuckElapsed = 0f;
                    m.LastProgressFeet = ownSpot.Feet;
                    m.HasProgressSample = true;
                }

                if (needsRegroup && now >= m.NextRegroupAt)
                    TryRegroupMember(m, targetSpot, now, allowLeaderSpotFallback: false);
            }
        }
    }

    /// <summary>
    /// Attempts to safely regroup <paramref name="companion"/> to a valid clear walkable spot near their anchor on shared live ground.
    /// Respects crossing holdbacks and <see cref="CompanionOrder.Stay"/>/fixed-post orders, never teleports across sealed walls or
    /// shut doors without a traversable path, and reserves <paramref name="allowLeaderSpotFallback"/> for explicit crossing-arrival
    /// fallbacks onto a validated landing spot.
    /// </summary>
    public bool TryRegroup(ActorId companion, double now, bool allowLeaderSpotFallback = false)
    {
        int index = IndexOf(companion);
        if (index < 0) return false;
        Member m = members[index];
        if (!ledger.Knows(companion) || ledger.FateOf(companion) != Fate.Alive) return false;
        if (m.HeldBack || !AccompaniesOrder(m)) return false;

        ActorId anchor = m.Order == CompanionOrder.Guard && m.GuardActor is ActorId guarded ? guarded : leader;
        if (anchor != leader && IndexOf(anchor) is >= 0 and int anchorIdx && members[anchorIdx].HeldBack) return false;
        if (!HasLiveBody(anchor) || CurrentSpot(anchor) is not Spot anchorSpot) return false;

        if (!allowLeaderSpotFallback)
        {
            if (!ShareLiveGround(anchor, companion)) return false;
        }
        else if (roster.PresenceOf(companion) == Presence.Away)
        {
            if (ledger.WhereaboutsOf(companion)?.Kind != WhereKind.Company) return false;
        }
        else if (!ShareLiveGround(anchor, companion))
        {
            return false;
        }

        return TryRegroupMember(m, anchorSpot, now, allowLeaderSpotFallback);
    }

    /// <summary>
    /// Searches active companions in party order for a surviving, capable rescuer who can extract a fallen leader
    /// into <see cref="DefeatRecovery"/> via <see cref="ICompanionRules.PlanExtraction"/>.
    /// </summary>
    public bool TryPlanExtraction(double now, out CompanionExtraction extraction)
    {
        Location leaderLoc = locations is not null ? locations.Of(leader) : FallbackLocation(leader);
        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            if (!ledger.Knows(m.Who) || ledger.FateOf(m.Who) != Fate.Alive) continue;
            if (m.HeldBack) continue;
            if (!CanAssistLeaderOnGround(leaderLoc, m.Who)) continue;

            if (rules.PlanExtraction(leader, m.Who, leaderLoc, now) is DefeatPlan plan)
            {
                Trip extractionTrip = new(plan.TripWhy ?? plan.Doing, plan.Destination)
                {
                    HoldsWorld = plan.HoldsWorld,
                    ReturnTo = plan.ReturnTo,
                };
                if (!rules.MayCross(m.Who, extractionTrip)) continue;
                extraction = new CompanionExtraction(m.Who, plan);
                return true;
            }
        }
        extraction = default;
        return false;
    }

    /// <summary>
    /// Finds a capable rescuer via <see cref="TryPlanExtraction"/>, ensures they accompany the leader directly (independent of
    /// any stationary, downed, or restricted intermediate anchor) across the extraction crossing, and starts <paramref name="recovery"/>
    /// without duplicating <see cref="DefeatRecovery"/>'s clock or crossing machinery.
    /// </summary>
    public bool BeginExtraction(DefeatRecovery recovery, double now, out CompanionExtraction extraction)
    {
        ArgumentNullException.ThrowIfNull(recovery);
        if (!TryPlanExtraction(now, out extraction)) return false;

        int index = IndexOf(extraction.Rescuer);
        if (index >= 0)
        {
            Member rescuer = members[index];
            bool directlyWithLeader = (rescuer.Order == CompanionOrder.Follow
                || (rescuer.Order == CompanionOrder.Guard && rescuer.GuardSpot is null && (rescuer.GuardActor is null || rescuer.GuardActor == leader)))
                && ledger.Knows(rescuer.Who)
                && ledger.WhereaboutsOf(rescuer.Who) is { Kind: WhereKind.Company, With: ActorId with }
                && with == leader;
            if (!directlyWithLeader)
            {
                rescuer.Order = CompanionOrder.Follow;
                rescuer.WaitSpot = null;
                rescuer.GuardSpot = null;
                rescuer.GuardActor = null;
                rescuer.HeldBack = false;
                rescuer.HeldBackAt = null;
                roster.Send(rescuer.Who, Whereabouts.InCompanyOf(leader));
            }
        }

        recovery.Begin(extraction.Plan);
        return true;
    }

    /// <summary>
    /// Computes a zero-allocation per-step <see cref="CompanionDirective"/> for <paramref name="companion"/> from their current
    /// order, <see cref="Knowing"/>, <see cref="Sides"/>, and optional <see cref="Yields"/>. Designed to drive <see cref="CompanionMind"/>
    /// or compose cleanly with custom <see cref="Chooser{T}"/> / <see cref="Courage"/> / group-role minds.
    /// </summary>
    public CompanionDirective Evaluate(ActorId companion, Knowing knowing)
    {
        ArgumentNullException.ThrowIfNull(knowing);
        return Evaluate(companion, knowing.Here, knowing.Others);
    }

    /// <inheritdoc cref="Evaluate(ActorId, Knowing)"/>
    public CompanionDirective Evaluate(ActorId companion, in Spot here, IReadOnlyList<Seen> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        int index = IndexOf(companion);
        bool leaderDown = !ledger.Knows(leader) || ledger.FateOf(leader) != Fate.Alive;
        if (index < 0) return new CompanionDirective(CompanionIntent.HoldPosition, null, null, 0f, leaderDown, false);

        Member m = members[index];
        if (!ledger.Knows(companion) || ledger.FateOf(companion) != Fate.Alive)
            return new CompanionDirective(CompanionIntent.Incapacitated, null, null, 0f, leaderDown, false);

        if (m.Order == CompanionOrder.Stay)
        {
            Spot waitSpot = m.WaitSpot ?? here;
            if (!SameGround(here.Place, waitSpot.Place))
                return new CompanionDirective(CompanionIntent.HoldPosition, null, waitSpot, tuning.PostTolerance, leaderDown, false);
            Vector3 waitLocal = SpotInPlace(here.Place, waitSpot);
            float dist = Vector3.Distance(here.Feet, waitLocal);
            return dist > tuning.PostTolerance
                ? new CompanionDirective(CompanionIntent.ReturnToPost, null, waitSpot, tuning.PostTolerance, leaderDown, false)
                : new CompanionDirective(CompanionIntent.HoldPosition, null, waitSpot, tuning.PostTolerance, leaderDown, false);
        }

        if (m.Order == CompanionOrder.Guard && m.GuardSpot is Spot postSpot)
        {
            if (!SameGround(here.Place, postSpot.Place))
                return new CompanionDirective(CompanionIntent.HoldPosition, null, postSpot, tuning.PostTolerance, leaderDown, false);
            Vector3 postLocal = SpotInPlace(here.Place, postSpot);
            if (SelectThreat(companion, here, others, postLocal, tuning.GuardRadius) is ActorId threat)
                return new CompanionDirective(CompanionIntent.EngageThreat, threat, postSpot, tuning.PostTolerance, leaderDown, false);
            float dist = Vector3.Distance(here.Feet, postLocal);
            return dist > tuning.PostTolerance
                ? new CompanionDirective(CompanionIntent.ReturnToPost, null, postSpot, tuning.PostTolerance, leaderDown, false)
                : new CompanionDirective(CompanionIntent.HoldPosition, null, postSpot, tuning.PostTolerance, leaderDown, false);
        }

        // Follow or Guard(actor)
        ActorId anchorActor = m.Order == CompanionOrder.Guard && m.GuardActor is ActorId guarded ? guarded : leader;
        if (m.HeldBack && m.HeldBackAt is Spot heldSpot)
        {
            Vector3 heldLocal = SameGround(here.Place, heldSpot.Place) ? SpotInPlace(here.Place, heldSpot) : here.Feet;
            if (SelectThreat(companion, here, others, heldLocal, tuning.GuardRadius) is ActorId localThreat)
                return new CompanionDirective(CompanionIntent.EngageThreat, localThreat, heldSpot, tuning.PostTolerance, leaderDown, false);
            float distToHeld = Vector3.Distance(here.Feet, heldLocal);
            return distToHeld > tuning.PostTolerance
                ? new CompanionDirective(CompanionIntent.ReturnToPost, null, heldSpot, tuning.PostTolerance, leaderDown, false)
                : new CompanionDirective(CompanionIntent.HoldPosition, null, heldSpot, tuning.PostTolerance, leaderDown, false);
        }

        Spot? anchorSpot = HasLiveBody(anchorActor) ? CurrentSpot(anchorActor) : null;
        if (anchorSpot is not Spot targetSpot || !SameGround(here.Place, targetSpot.Place))
        {
            if (SelectThreat(companion, here, others, here.Feet, tuning.GuardRadius) is ActorId nearbyThreat)
                return new CompanionDirective(CompanionIntent.EngageThreat, nearbyThreat, here, tuning.PostTolerance, leaderDown, false);
            return new CompanionDirective(CompanionIntent.HoldPosition, null, here, tuning.PostTolerance, leaderDown, false);
        }

        Vector3 anchorLocal = SpotInPlace(here.Place, targetSpot);
        if (SelectThreat(companion, here, others, anchorLocal, tuning.GuardRadius) is ActorId foe)
            return new CompanionDirective(CompanionIntent.EngageThreat, foe, targetSpot, tuning.FollowDistance, leaderDown, false);

        float distToAnchor = Vector3.Distance(here.Feet, anchorLocal);
        bool shouldRegroup = distToAnchor > tuning.RegroupDistance || (distToAnchor > tuning.StuckDistance && m.StuckElapsed >= tuning.StuckSeconds);
        Spot slot = FormationSlot(targetSpot, index);
        Vector3 slotLocal = SpotInPlace(here.Place, slot);
        if (shouldRegroup)
            return new CompanionDirective(CompanionIntent.Regroup, null, slot, tuning.PostTolerance, leaderDown, true);

        return Vector3.Distance(here.Feet, slotLocal) > tuning.PostTolerance
            ? new CompanionDirective(CompanionIntent.FollowLeader, null, slot, tuning.PostTolerance, leaderDown, false)
            : new CompanionDirective(CompanionIntent.HoldPosition, null, slot, tuning.PostTolerance, leaderDown, false);
    }

    /// <summary>
    /// Selects the highest-priority hostile threat within <paramref name="radius"/> of <paramref name="anchorInPlace"/>
    /// (in the companion's current place coordinates), skipping the leader, active companions, downed/dead actors,
    /// and anyone who has yielded (<see cref="Yields"/>). Allocates zero heap memory.
    /// </summary>
    public ActorId? SelectThreat(ActorId companion, Knowing knowing, in Vector3 anchorInPlace, float radius)
    {
        ArgumentNullException.ThrowIfNull(knowing);
        return SelectThreat(companion, knowing.Here, knowing.Others, anchorInPlace, radius);
    }

    /// <inheritdoc cref="SelectThreat(ActorId, Knowing, in Vector3, float)"/>
    public ActorId? SelectThreat(ActorId companion, in Spot here, IReadOnlyList<Seen> others, in Vector3 anchorInPlace, float radius)
    {
        ArgumentNullException.ThrowIfNull(others);
        float maxDistSq = radius * radius;
        ActorId? best = null;
        float bestDistSq = float.PositiveInfinity;
        bool bestClear = false;

        for (int i = 0; i < others.Count; i++)
        {
            Seen seen = others[i];
            if (seen.Fate != Fate.Alive) continue;
            if (seen.Who == companion || seen.Who == leader || Contains(seen.Who)) continue;
            if (yields is not null && yields.Has(seen.Who)) continue;

            bool hostile = seen.Feeling == Attitude.Hostile
                || sides.Of(companion, seen.Who) == Attitude.Hostile
                || sides.Of(seen.Who, leader) == Attitude.Hostile;
            if (!hostile) continue;

            float distAnchorSq = Vector3.DistanceSquared(seen.Feet, anchorInPlace);
            float distSelfSq = Vector3.DistanceSquared(seen.Feet, here.Feet);
            if (distAnchorSq > maxDistSq && distSelfSq > maxDistSq) continue;

            if (best is null
                || (seen.Clear && !bestClear)
                || (seen.Clear == bestClear && (distAnchorSq < bestDistSq || (distAnchorSq == bestDistSq && seen.Who.Value < best.Value.Value))))
            {
                best = seen.Who;
                bestDistSq = distAnchorSq;
                bestClear = seen.Clear;
            }
        }
        return best;
    }

    /// <summary>Reads all active companion state as plain values for saving alongside the <see cref="Ledger"/>.</summary>
    public CompanionsState Read()
    {
        if (members.Count == 0) return new CompanionsState(leader, []);
        CompanionEntry[] entries = new CompanionEntry[members.Count];
        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            entries[i] = new CompanionEntry(m.Who, m.Order, m.Mortality, m.JoinedAt)
            {
                WaitSpot = m.WaitSpot,
                GuardSpot = m.GuardSpot,
                GuardActor = m.GuardActor,
                HeldBack = m.HeldBack,
                HeldBackAt = m.HeldBackAt,
                PriorSide = m.PriorSide,
                PriorProtected = m.PriorProtected,
                FriendlyFireHits = m.FriendlyFireHits,
                FriendlyFireDamage = m.FriendlyFireDamage,
                LastFriendlyFireAt = m.LastFriendlyFireAt,
            };
        }
        return new CompanionsState(leader, entries);
    }

    /// <summary>Restores saved companion state after restoring the <see cref="Ledger"/>.</summary>
    public void Restore(CompanionsState? state)
    {
        members.Clear();
        activeIds.Clear();
        pendingHoldbacks.Clear();
        pendingTrip = null;
        if (state is null) return;
        if (state.Leader != leader)
            throw new ArgumentException($"Saved CompanionsState belongs to leader {state.Leader}, not {leader}.", nameof(state));

        for (int i = 0; i < state.Members.Count; i++)
        {
            CompanionEntry entry = state.Members[i];
            if (entry.Who == leader) throw new ArgumentException("Saved companion cannot be the leader.", nameof(state));
            if (IndexOf(entry.Who) >= 0) throw new ArgumentException($"Duplicate saved companion {entry.Who}.", nameof(state));
            Member m = new(entry.Who, entry.Order, entry.Mortality, entry.JoinedAt)
            {
                WaitSpot = entry.WaitSpot,
                GuardSpot = entry.GuardSpot,
                GuardActor = entry.GuardActor,
                HeldBack = entry.HeldBack,
                HeldBackAt = entry.HeldBackAt,
                PriorSide = entry.PriorSide,
                PriorProtected = entry.PriorProtected,
                FriendlyFireHits = entry.FriendlyFireHits,
                FriendlyFireDamage = entry.FriendlyFireDamage,
                LastFriendlyFireAt = entry.LastFriendlyFireAt,
            };
            members.Add(m);
            activeIds.Add(entry.Who);
        }
    }

    /// <summary>Explains a companion's current service status for <see cref="Inspector"/>.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        int index = IndexOf(of.Who);
        if (index < 0) return;
        Member m = members[index];
        string orderText = m.Order switch
        {
            CompanionOrder.Follow => $"following {of.Name(leader)}",
            CompanionOrder.Stay => m.WaitSpot is Spot w ? $"waiting in {w.Place}" : "waiting",
            CompanionOrder.Guard when m.GuardSpot is Spot g => $"guarding {g.Place}",
            CompanionOrder.Guard => $"guarding {of.Name(m.GuardActor ?? leader)}",
            _ => m.Order.ToString(),
        };
        if (m.HeldBack && m.HeldBackAt is Spot h) orderText += $" (held back in {h.Place})";
        of.Add(About.Why, $"companion of {of.Name(leader)}, {orderText}, {m.Mortality.ToString().ToLowerInvariant()}");
        if (m.FriendlyFireHits > 0)
            of.Add(About.Why, $"struck by leader {m.FriendlyFireHits} time(s) for {m.FriendlyFireDamage:0.#} damage");
    }

    private bool TryRegroupMember(Member m, in Spot anchorSpot, double now, bool allowLeaderSpotFallback)
    {
        m.NextRegroupAt = now + tuning.RegroupRetrySeconds;
        Spot? current = CurrentSpot(m.Who);
        if (!allowLeaderSpotFallback && current is null) return false;
        Spot fromSpot = current ?? anchorSpot;
        BodySize body = roster.SizeOf(m.Who);

        Spot? candidate = rules.FindRegroupSpot(m.Who, anchorSpot, body, allowLeaderSpotFallback);
        if (candidate is null && clearSpots is not null)
            candidate = clearSpots.Near(m.Who, anchorSpot, body);
        if (candidate is null && allowLeaderSpotFallback && roster.IsReady(anchorSpot))
            candidate = anchorSpot;

        if (candidate is not Spot target) return false;
        target = Normalize(target);
        if (!roster.IsReady(target)) return false;
        if (!SameGround(anchorSpot.Place, target.Place)) return false;
        if (!allowLeaderSpotFallback && !HasTraversableRegroupPath(m.Who, body, fromSpot, target)) return false;
        if (!rules.AcceptsRegroupSpot(m.Who, anchorSpot, target)) return false;

        singlePlace[0] = (m.Who, target);
        roster.SetDown(singlePlace);
        m.StuckElapsed = 0f;
        m.LastProgressFeet = target.Feet;
        m.HasProgressSample = true;
        rules.OnRegrouped(m.Who, fromSpot, target);
        return true;
    }

    private bool HasTraversableRegroupPath(ActorId companion, BodySize body, in Spot from, in Spot to)
    {
        if (rules.CanTraverseForRegroup(companion, from, to) is bool gameAnswer) return gameAnswer;
        if (clearSpots is not null) return clearSpots.CanReach(body, from, to);
        return true;
    }

    private void RejoinHeldBackOnGround(in Spot landed, Trip? trip, bool requireProximity = false)
    {
        bool rejoinedAny;
        do
        {
            rejoinedAny = false;
            for (int i = 0; i < members.Count; i++)
            {
                Member m = members[i];
                if (!CanRejoinHeldBack(m, landed, trip, requireProximity)) continue;
                RejoinMember(m, landed);
                rejoinedAny = true;
            }
        }
        while (rejoinedAny);
    }

    private bool CanRejoinHeldBack(Member m, in Spot landed, Trip? trip, bool requireProximity)
    {
        if (!m.HeldBack || m.HeldBackAt is not Spot waitSpot) return false;
        if (!ledger.Knows(m.Who) || ledger.FateOf(m.Who) != Fate.Alive) return false;
        if (!AccompaniesOrder(m)) return false;
        if (!SameGround(landed.Place, waitSpot.Place)) return false;
        if (trip is not null && !rules.MayCross(m.Who, trip)) return false;

        if (m.Order == CompanionOrder.Guard && m.GuardActor is ActorId anchor && anchor != leader)
        {
            if (!ledger.Knows(anchor) || ledger.FateOf(anchor) != Fate.Alive) return false;
            int anchorIdx = IndexOf(anchor);
            if (anchorIdx >= 0 && members[anchorIdx].HeldBack) return false;
        }

        if (requireProximity)
        {
            bool returned = string.Equals(landed.Place, waitSpot.Place, StringComparison.Ordinal)
                || Vector3.Distance(roster.InScene(landed.Place, landed.Feet), roster.InScene(waitSpot.Place, waitSpot.Feet)) <= tuning.GuardRadius;
            if (!returned) return false;
        }

        return true;
    }

    private void RejoinMember(Member m, in Spot landed)
    {
        m.HeldBack = false;
        m.HeldBackAt = null;
        m.StuckElapsed = 0f;
        m.HasProgressSample = false;
        m.NextRegroupAt = 0;

        ActorId companyWith = m.Order == CompanionOrder.Guard && m.GuardActor is ActorId guarded ? guarded : leader;
        roster.Send(m.Who, Whereabouts.InCompanyOf(companyWith));
        if (roster.PresenceOf(m.Who) == Presence.Away) roster.GoAfter(m.Who);
        rules.OnRejoined(m.Who, landed);
    }

    private bool IsInCompanyChainOf(ActorId who, ActorId root)
    {
        ActorId cur = who;
        for (int depth = 0; depth < 32; depth++)
        {
            if (!ledger.Knows(cur)) return false;
            if (ledger.WhereaboutsOf(cur) is not { Kind: WhereKind.Company, With: ActorId next }) return false;
            if (next == root) return true;
            cur = next;
        }
        return false;
    }

    private bool AccompaniesLeaderChain(ActorId who)
    {
        ActorId cur = who;
        for (int depth = 0; depth < 32; depth++)
        {
            int idx = IndexOf(cur);
            if (idx < 0) return IsInCompanyChainOf(cur, leader);
            Member m = members[idx];
            if (!ledger.Knows(m.Who) || ledger.FateOf(m.Who) != Fate.Alive) return false;
            if (m.HeldBack || !AccompaniesOrder(m)) return false;
            if (m.Order == CompanionOrder.Follow || m.GuardActor is null || m.GuardActor == leader) return true;
            cur = m.GuardActor.Value;
        }
        return false;
    }

    private static bool ContainsTraveller(List<Traveller> along, ActorId who)
    {
        for (int i = 0; i < along.Count; i++)
            if (along[i].Who == who) return true;
        return false;
    }

    private Spot? TryPendingHoldbackSpot(ActorId who)
    {
        for (int i = 0; i < pendingHoldbacks.Count; i++)
            if (pendingHoldbacks[i].Who == who) return pendingHoldbacks[i].WaitSpot;
        return null;
    }

    private void Depart(int index, CompanionDepartureKind kind, double now, string? reason)
    {
        Member m = members[index];
        ActorId who = m.Who;
        Spot? currentSpot = ledger.Knows(who) ? CurrentSpot(who) : null;

        members.RemoveAt(index);
        activeIds.RemoveAt(index);
        for (int i = pendingHoldbacks.Count - 1; i >= 0; i--)
            if (pendingHoldbacks[i].Who == who) pendingHoldbacks.RemoveAt(i);
        for (int i = 0; i < members.Count; i++)
        {
            Member remaining = members[i];
            if (remaining.GuardActor == who)
            {
                remaining.GuardActor = leader;
                if (!remaining.HeldBack && ledger.Knows(remaining.Who) && !ledger.IsOver(remaining.Who))
                    roster.Send(remaining.Who, Whereabouts.InCompanyOf(leader));
            }
        }

        if (kind is not (CompanionDepartureKind.Died or CompanionDepartureKind.Removed) && ledger.Knows(who) && !ledger.IsOver(who))
        {
            ledger.Protect(who, m.PriorProtected);
            if (kind == CompanionDepartureKind.TurnedHostile)
            {
                string? hostileSide = rules.HostileSide(who) ?? m.PriorSide;
                SetActorSide(who, hostileSide, preserveWhenNull: false);
                ledger.Hold(who, leader, Attitude.Hostile);
            }
            else
            {
                SetActorSide(who, m.PriorSide, preserveWhenNull: false);
            }

            Whereabouts? where = rules.DepartureWhereabouts(who, kind, currentSpot);
            roster.Send(who, where);
        }

        rules.OnDeparted(new CompanionDeparture(who, kind, now, reason));
    }

    private Spot FormationSlot(in Spot leaderSpot, int partyIndex)
    {
        Vector3 forward = Facing.Forward(leaderSpot.Yaw);
        Vector3 right = new(-forward.Z, 0f, forward.X);
        int row = partyIndex / 2;
        float sideSign = partyIndex == 0 && members.Count == 1 ? 1f : (partyIndex % 2 == 0 ? -1f : 1f);
        float back = tuning.FollowDistance + row * tuning.FormationSpread;
        float lateral = tuning.FormationSpread * (0.65f + row * 0.35f) * sideSign;
        return leaderSpot with { Feet = leaderSpot.Feet - forward * back + right * lateral };
    }

    private Spot? FindLeaderArrival(IReadOnlyList<Arrival> arrivals)
    {
        for (int i = 0; i < arrivals.Count; i++)
            if (arrivals[i].Who.Who == leader) return arrivals[i].At;
        return null;
    }

    private bool OnlyLeaderOrCompanion(in Party party, ActorId companion)
    {
        if (party.IsNobody) return false;
        IReadOnlyList<Holder> holders = party.Holders;
        for (int i = 0; i < holders.Count; i++)
        {
            Holder h = holders[i];
            if (h.Thing is not null) return false;
            if (h.Person != leader && h.Person != companion) return false;
        }
        return true;
    }

    private bool CanAssistLeaderOnGround(in Location leaderLoc, ActorId companion)
    {
        if (locations is not null)
        {
            if (leaderLoc.IsTravelling) return false;
            if (locations.ShareLiveGround(leader, companion)) return true;
            if (leaderLoc.Spot is Spot lSpot && locations.Of(companion) is { HasLiveBody: true, Spot: Spot cSpot })
                return SameGround(lSpot.Place, cSpot.Place);
            return false;
        }
        if (roster.PresenceOf(companion) == Presence.Away) return false;
        return leaderLoc.Spot is Spot lAt && roster.Where(companion) is Spot cAt && SameGround(lAt.Place, cAt.Place);
    }

    private Location FallbackLocation(ActorId who)
    {
        Presence presence = roster.PresenceOf(who);
        Spot? spot = roster.Where(who);
        if (spot is not Spot at) return new Location(LocationKind.Nowhere, null, null, presence, false, null, null);
        LocationKind kind = presence != Presence.Away ? LocationKind.Resident : LocationKind.Away;
        return new Location(kind, at, null, presence, false, null, at);
    }

    private bool HasLiveBody(ActorId who) =>
        locations is not null ? locations.HasLiveBody(who) : roster.PresenceOf(who) != Presence.Away && roster.Where(who) is not null;

    private bool ShareLiveGround(ActorId first, ActorId second)
    {
        if (locations is not null) return locations.ShareLiveGround(first, second);
        return roster.PresenceOf(first) != Presence.Away
            && roster.PresenceOf(second) != Presence.Away
            && roster.Where(first) is Spot a
            && roster.Where(second) is Spot b
            && roster.SameGround(a.Place, b.Place);
    }

    private Spot? CurrentSpot(ActorId who) => locations is not null ? locations.SpotOf(who) : roster.Where(who);

    private bool SameGround(string first, string second) =>
        locations is not null ? locations.Atlas.Together(first, second) : roster.SameGround(first, second);

    private Spot Normalize(in Spot spot) =>
        locations is not null && locations.Atlas.TryFind(spot.Place) is not null ? locations.Atlas.Innermost(spot) : spot;

    private Vector3 SpotInPlace(string place, in Spot spot) =>
        locations is not null && locations.Atlas.TryFind(place) is not null && locations.Atlas.TryFind(spot.Place) is not null
            ? locations.Atlas.In(place, spot).Feet
            : roster.InPlace(place, roster.InScene(spot.Place, spot.Feet));

    private static bool AccompaniesOrder(Member m) =>
        m.Order == CompanionOrder.Follow || (m.Order == CompanionOrder.Guard && m.GuardSpot is null);

    private string? SideNameOf(ActorId who)
    {
        if (roster.TryGet(who, out Actor? actor))
            return actor.TryGet(out Side? side) ? side.Name : null;
        if (!ledger.Knows(who) || ledger.IsOver(who)) return null;
        using Visit visit = roster.Visit(who);
        return visit.Actor.TryGet(out Side? visitedSide) ? visitedSide.Name : null;
    }

    private string? SetActorSide(ActorId who, string? newSide, bool preserveWhenNull)
    {
        using Visit visit = roster.Visit(who);
        string? prior = visit.Actor.TryGet(out Side? existing) ? existing.Name : null;
        if (newSide is not null)
        {
            if (existing is not null) visit.Actor.Replace(new Side(newSide));
            else visit.Actor.Add(new Side(newSide));
        }
        else if (!preserveWhenNull && existing is not null)
        {
            visit.Actor.Remove<Side>();
        }
        return prior;
    }

    private int IndexOf(ActorId who)
    {
        for (int i = 0; i < members.Count; i++)
            if (members[i].Who == who) return i;
        return -1;
    }

    private bool IsAliveOrDown(ActorId who) => ledger.Knows(who) && ledger.FateOf(who) is Fate.Alive or Fate.Down;

    private sealed class Member(ActorId who, CompanionOrder order, CompanionMortality mortality, double joinedAt)
    {
        internal ActorId Who { get; } = who;
        internal CompanionOrder Order { get; set; } = order;
        internal CompanionMortality Mortality { get; } = mortality;
        internal double JoinedAt { get; } = joinedAt;
        internal Spot? WaitSpot { get; set; }
        internal Spot? GuardSpot { get; set; }
        internal ActorId? GuardActor { get; set; }
        internal bool HeldBack { get; set; }
        internal Spot? HeldBackAt { get; set; }
        internal string? PriorSide { get; set; }
        internal bool? PriorProtected { get; set; }
        internal int FriendlyFireHits { get; set; }
        internal double FriendlyFireDamage { get; set; }
        internal double? LastFriendlyFireAt { get; set; }
        internal Vector3 LastProgressFeet { get; set; }
        internal bool HasProgressSample { get; set; }
        internal float StuckElapsed { get; set; }
        internal double NextRegroupAt { get; set; }
    }
}
