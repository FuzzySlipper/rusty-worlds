using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace RustyWorlds.Roads;

/// <summary>
/// Everyone who is on the way somewhere, whether or not anybody watches. How far each has come is worked out from the time, and so
/// is the one moment at which it comes to its next stop. Near the player it is also a body on real ground, which goes where the
/// journey has it. So being seen changes nothing, and only what really stands in the way does.
/// <para>Whoever holds the reins is directed by the journey while it is far away, and is here while it is in play. The others keep
/// them company. The time is the roster's: it has to have been told of any stretch before something happens at the end of it.</para>
/// </summary>
/// <example><code>
/// // In the game's roster rules:
/// public Spot? Directed(ActorId who, string director, double moment) => journeys.Where(who, moment);
///
/// // On the clock's list, after the gates:
/// new Due("journeys", () => journeys.NextAt, journeys.SettleAt),
///
/// // In each step of play that isn't held:
/// journeys.Step(seconds, clock.Pace);
/// clock.Step(seconds);
///
/// // Before hours pass at once:
/// journeys.BackToTheRoad();
/// </code></example>
public sealed class Journeys(Ledger ledger, Roster roster, IJourneyRules rules) : IExplains
{
    private static readonly Part timedAs = new("journeys");

    /// <summary>What <see cref="IRosterRules.Directed"/> is given for whoever holds the reins of a journey.</summary>
    public const string Director = "journeys";

    /// <summary>How long it is before someone who had no room is asked in again, in seconds of play.</summary>
    private const double Again = 1;

    private readonly List<Journey> all = [], round = [], coming = [];
    private readonly Dictionary<ActorId, Journey> drivers = [];
    private (Journey One, double At)? inRule;
    private double played;
    private double? next;
    private bool named = true;

    /// <summary>All that are under way, in the order in which they set out. What happens at one moment happens in that order.</summary>
    public IReadOnlyList<Journey> All => all;

    /// <summary>The next moment at which any of them comes to a stop.</summary>
    public double? NextAt
    {
        get
        {
            if (named) return next;
            next = null;
            foreach (Journey one in all)
                if (one.Next is double at && !(at >= next)) next = at;
            named = true;
            return next;
        }
    }

    /// <summary>What somebody travels with, how far it has come, and when it stops next.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        foreach (Journey one in all)
        {
            if (!one.People.Contains(of.Who)) continue;
            of.Add(About.Does, $"{(one.People[0] == of.Who ? "has the reins of" : "travels with")} {one.Name}, {one.At(of.Now):0} of {one.Road.Length:0} m along {one.Road.Name}{(one.InPlay ? "" : ", with nobody near")}");
            if (one.Held is Held held) of.Add(About.Why, $"{one.Name} is held up by {held.By}{held.Kind switch { Halt.Gate => ", a gate", Halt.NoWayBack => ", with no way back to its road", _ => "" }}");
            if (one.Next is double at) of.Add(About.Next, $"{one.Name} comes to {(one.Course.NextGate?.Name ?? one.Across?.What ?? "the end of its road")} at {of.Time(at)}");
        }
    }

    public bool TryGet(string name, [NotNullWhen(true)] out Journey? journey) => (journey = all.Find(one => one.Name == name)) is not null;

    /// <summary>Where the journey has whoever holds its reins at a moment, or null when they hold none.</summary>
    public Spot? Where(ActorId who, double moment) => drivers.TryGetValue(who, out Journey? one) ? one.SpotAt(one.At(moment)) : null;

    /// <summary>
    /// Whether this journey's driver has ready ground and room to come into play right now, by the same check
    /// <see cref="Step"/> uses when bringing a journey into play, without changing any state.
    /// </summary>
    public bool CouldCome(Journey one)
    {
        ArgumentNullException.ThrowIfNull(one);
        if (one.Over || one.People.Count == 0) return false;
        if (one.InPlay) return true;
        Spot spot = one.SpotAt(one.At(roster.Now));
        return roster.HasRoom(one.People[0], spot);
    }

    /// <summary>Somebody sets out now, from the beginning of a road.</summary>
    /// <param name="name">The game's word for it, which no other that is under way has.</param>
    /// <param name="road">The way there.</param>
    /// <param name="speed">Metres for each unit of the game's time. It is never said a second time, for a body that somebody watches.</param>
    /// <param name="people">Who travels, in the order in which they would take the reins. The first holds them.</param>
    public Journey SetOut(string name, Road road, double speed, params IReadOnlyList<ActorId> people)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        CheckSpeed(speed);
        if (TryGet(name, out _)) throw new ArgumentException($"'{name}' is under way already.", nameof(name));
        if (people.Count == 0) throw new ArgumentException($"Nobody holds the reins of '{name}'.", nameof(people));
        if (drivers.ContainsKey(people[0])) throw new ArgumentException($"{people[0]} holds the reins of '{drivers[people[0]].Name}' already.", nameof(people));
        Journey one = new(new JourneyState(name, road.Name, 0, roster.Now, speed, 0, people), road, Renamed);
        Add(one);
        roster.Send(people[0], Whereabouts.DirectedBy(Director));
        foreach (ActorId other in people.Skip(1)) roster.Send(other, Whereabouts.InCompanyOf(people[0]));
        // The ledger follows someone away from when they were last looked at.
        Look(one);
        return one;
    }

    /// <summary>
    /// Looks at everyone on it, so that whatever time has done to them has happened. It answers whether the journey is still under
    /// way: somebody may have died days ago, and it is over since then.
    /// </summary>
    public bool Look(Journey one) => Look(one, double.PositiveInfinity);

    private bool Look(Journey one, double upTo)
    {
        if (one.Over) return false;
        VisitPeople(one);
        return SeeWhoIsLeft(one, upTo);
    }

    private void VisitPeople(Journey one)
    {
        for (int i = 0; i < one.People.Count; i++)
            if (ledger.FateIfKnown(one.People[i]) is Fate.Alive or Fate.Down) roster.Visit(one.People[i]).Dispose();
    }

    /// <summary>
    /// Everything that is due by this moment happens: whoever comes to a gate passes or waits, and whoever comes to the end of the
    /// road has arrived.
    /// </summary>
    public void SettleAt(double moment)
    {
        foreach (Journey one in all.ToArray())
            while (!one.Over && one.Next is double at && at <= moment) Settle(one, at);
    }

    /// <summary>
    /// A step of play is about to pass. Whoever has come near is here from now on, whoever is near no more is only on the road
    /// again, and each body rolls to where it will be when the step is over. Say it before the clock goes on, so that whatever is in
    /// the way is known before anything is due. Say nothing while the world is held.
    /// </summary>
    /// <param name="seconds">How long the step is in seconds of play. None at all has those near come, as when the player wakes.</param>
    /// <param name="pace">How much of the game's time goes by in one of those (<see cref="Time.Clock.Pace"/>).</param>
    public void Step(double seconds, double pace = 1)
    {
        using Timing timing = timedAs.Time();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        played += seconds;
        double now = roster.Now, until = now + seconds * pace;
        round.Clear();
        round.AddRange(all);
        bool moves = false;
        foreach (Journey one in round)
        {
            if (one.Over) continue;
            if (one.InPlay)
            {
                if (!SeeWhoIsLeft(one) || roster.PresenceOf(one.People[0]) == Presence.Awake && HasGround(one, one.Body, until)) continue;
                Leave(one);
                moves = true;
            }
            else if (one.Again <= played && HasGround(one, one.At(now), until) && Look(one) && HasGround(one, one.At(now), until))
            {
                roster.Send(one.People[0], Whereabouts.At(one.SpotAt(one.At(now))));
                foreach (ActorId other in Others(one)) roster.GoAfter(other);
                coming.Add(one);
                moves = true;
            }
            else SeeWhetherItStays(one);
        }
        // Nobody is there before the roster has gone through those who come.
        if (moves) roster.Step(now);
        foreach (Journey one in coming) Come(one, now);
        coming.Clear();
        foreach (Journey one in round)
            if (one is { InPlay: true, Over: false }) Roll(one, now, until);
    }

    /// <summary>
    /// Everyone is only on their road again, because hours are about to pass at once and no body moves meanwhile. They have lost
    /// nothing by that. The next <see cref="Step"/> has those come who are near by then.
    /// </summary>
    public void BackToTheRoad()
    {
        foreach (Journey one in all.ToArray())
        {
            if (!one.InPlay)
            {
                one.Again = 0;
                SeeWhetherItStays(one);
            }
            else if (SeeWhoIsLeft(one)) Leave(one);
        }
        roster.Step(roster.Now);
    }

    /// <summary>
    /// Something lies across this journey's way from now on. It comes that far and waits there as for a gate, at the same moment whether or not
    /// anybody is near, until the game says <see cref="TryAgain"/> with what it is. There is one such thing at a time, the first on its way.
    /// <para>A body that rolls finds out by itself what is before it (<see cref="IJourneyRules.Roll"/>). This is for what somebody lays there
    /// before the journey has come so far. Say it when something was laid down or taken away, and when somebody sets out.</para>
    /// </summary>
    /// <param name="one">Whose way.</param>
    /// <param name="what">The game's name for it.</param>
    /// <param name="metres">How far along its way the journey gets with that there. If it is further already, it stops where it is.</param>
    public void LiesAcross(Journey one, string what, double metres)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        if (!(metres >= 0) || metres > one.Road.Length) throw new ArgumentOutOfRangeException(nameof(metres), metres, $"'{one.Road.Name}' goes from 0 to {one.Road.Length} m.");
        if (one.Across is { } lies && lies.What == what && lies.Metres == metres || !Look(one)) return;
        one.Lies(new(what, Math.Max(metres, one.At(roster.Now))));
    }

    /// <summary>
    /// What held somebody up may not do so any more: this gate is open, or this tree is gone. Whoever waits for it goes on from now,
    /// or is asked about the gate again.
    /// </summary>
    /// <param name="what">The gate's name, or what the game said was in the way.</param>
    public void TryAgain(string what)
    {
        foreach (Journey one in all.ToArray())
        {
            if (one.Across?.What == what) one.Lies(null);
            // Whether something is in the way of a body is seen when it rolls. What would hold it up with nobody near is up to the game.
            if (one.Held is not { } held || held.By != what || held.Kind == Halt.NoWayBack || held is { Kind: Halt.InTheWay, Stays: false } && one.InPlay || !Look(one)) continue;
            one.Stand(one.At(roster.Now), roster.Now, null);
        }
    }

    /// <summary>
    /// It was pushed, and stands here now. It has to come back to its road first, at its own speed, and comes later to every stop.
    /// Say so at once, before anything else can happen to it.
    /// </summary>
    /// <param name="one">Which.</param>
    /// <param name="feet">Where it stands, in the coordinates of its road's place.</param>
    public void Pushed(Journey one, Vector3 feet)
    {
        if (!Look(one)) return;
        double now = roster.Now;
        (Journey, double)? previous = inRule;
        inRule = (one, now);
        try
        {
            one.Push(feet, now, (from, to) => rules.WayBack(one, from, to));
        }
        finally
        {
            inRule = previous;
        }
        if (one.Over) return;
        one.Body = one.At(now);
    }

    /// <summary>It goes at another speed from now on, in metres for each unit of the game's time. At none it halts.</summary>
    public void SetSpeed(Journey one, double speed)
    {
        CheckSpeed(speed);
        if (Look(one)) one.Drive(speed, roster.Now);
    }

    /// <summary>
    /// Ends this journey where it stands at the roster's present moment. Whatever was due for it before now happens first (gates,
    /// arrival, or a loss of reins), and nothing after now does. Everyone still with it is no longer directed by it and stands
    /// where they were on the road (or where they already stood in play), and <see cref="IJourneyRules.Ended"/> hears of it.
    /// Returns whether this call ended it, or false when it was already over.
    /// </summary>
    public bool End(Journey one)
    {
        ArgumentNullException.ThrowIfNull(one);
        if (one.Over || !all.Contains(one)) return false;
        if (inRule is { One: var current, At: var moment } && current == one)
        {
            End(one, one.At(moment), moment);
            return true;
        }
        double now = roster.Now;
        VisitPeople(one);
        while (!one.Over)
        {
            double? nextStop = one.Next is double stopAt && stopAt < now ? stopAt : null;
            double? nextLoss = FirstLost(one) is (_, double lossAt) && lossAt <= now ? lossAt : null;
            if (nextStop is null && nextLoss is null) break;
            if (nextStop is double at && !(nextLoss <= at)) Settle(one, at);
            else if (nextLoss is double lostAt) SeeWhoIsLeft(one, lostAt);
        }
        if (one.Over) return false;
        End(one, one.At(now), now);
        return true;
    }

    /// <summary>Everything worth saving. Save it in one part with the ledger and the clock.</summary>
    public IReadOnlyList<JourneyState> Read() => [.. all.Select(one => one.Read())];

    /// <summary>Goes on from a save, once there is a roster. Whoever was in play is on the road, and comes at the next <see cref="Step"/>.</summary>
    /// <param name="saved">What <see cref="Read"/> gave.</param>
    /// <param name="roads">The road of each name.</param>
    public void Restore(IEnumerable<JourneyState> saved, Func<string, Road> roads)
    {
        if (all.Count > 0) throw new InvalidOperationException("Somebody is under way already. Take up a save in new journeys.");
        foreach (JourneyState state in saved)
        {
            Journey one = new(state, roads(state.Road), Renamed);
            Add(one);
            ActorId driver = one.People[0];
            if (ledger.FateIfKnown(driver) is Fate.Alive or Fate.Down && ledger.WhereaboutsOf(driver) is null or { Kind: WhereKind.At }) roster.Send(driver, Whereabouts.DirectedBy(Director));
        }
    }

    private void Settle(Journey one, double at)
    {
        // Somebody may have died on the way, so that it isn't here yet. Only losses up to this stop's moment precede it.
        if (!Look(one, at) || !(one.Next <= at)) return;
        if (one.Across is Across lies && one.Course.NextGate is null)
        {
            one.Stand(one.Course.Destination, at, new Held(Halt.InTheWay, lies.What, Stays: true));
            return;
        }
        if (one.Passed == one.Road.Gates.Count)
        {
            if (!one.InPlay) roster.Send(one.People[0], Whereabouts.At(one.SpotAt(one.Road.Length)));
            Remove(one);
            rules.Arrived(one, at);
            return;
        }
        Gate gate = one.Road.Gates[one.Passed];
        bool may;
        (Journey, double)? previous = inRule;
        inRule = (one, at);
        try
        {
            may = rules.MayPass(one, gate, at);
        }
        finally
        {
            inRule = previous;
        }
        if (one.Over) return;
        if (may) one.Pass();
        else one.Stand(gate.Metres, at, new Held(Halt.Gate, gate.Name));
    }

    private void Come(Journey one, double now)
    {
        one.Again = played + Again;
        if (one.Over) return;
        if (roster.PresenceOf(one.People[0]) == Presence.Away)
        {
            // There was no room. Nobody has seen it, so it hasn't lost anything.
            roster.Send(one.People[0], Whereabouts.DirectedBy(Director));
            SeeWhetherItStays(one);
            return;
        }
        (one.InPlay, one.Body) = (true, one.At(now));
        rules.Came(one);
    }

    private void Leave(Journey one)
    {
        roster.Send(one.People[0], Whereabouts.DirectedBy(Director));
        foreach (ActorId other in Others(one)) roster.Leave(other);
        (one.InPlay, one.Again) = (false, 0);
        SeeWhetherItStays(one);
        rules.Went(one);
    }

    /// <summary>What was in the way of its body is asked about once there is none.</summary>
    private void SeeWhetherItStays(Journey one)
    {
        if (one.Over || one.Held is not { Kind: Halt.InTheWay, Stays: false } held) return;
        bool stays = rules.StaysInTheWay(one, held.By);
        if (one.Over) return;
        one.Stand(one.At(roster.Now), roster.Now, stays ? held with { Stays = true } : null);
    }

    private void Roll(Journey one, double now, double until)
    {
        if (one.Again <= played)
        {
            one.Again = played + Again;
            foreach (ActorId other in Others(one))
                if (roster.PresenceOf(other) == Presence.Away) roster.GoAfter(other);
        }
        double to = Target(one, now, until);
        if (to <= one.Body) return;
        // Up to each bend first. Otherwise it would depend on where a step happens to end whether something beyond a bend is in its way.
        string? stops = null;
        while (stops is null && one.Body < to)
        {
            double next = Math.Min(to, one.StraightTo(one.Body));
            Rolled got = rules.Roll(one, one.Body, next);
            if (one.Over) return;
            if (got.By is null || got.Metres >= next) one.Body = next;
            else (one.Body, stops) = (Math.Max(got.Metres, one.Body), got.By);
        }
        // At a gate, or where there is no way back, the journey is where it is, though its body may still lack the last of it.
        // So it is before what lies across its way.
        if (one.Held is { } held && (held.Kind != Halt.InTheWay || held.By == one.Across?.What)) return;
        if (stops is null)
        {
            // It has rolled from where it stood since this step began.
            if (one.Held is not null) one.Stand(one.At(now), now, null);
        }
        else if (one.Held?.By != stops || one.At(now) != one.Body) one.Stand(one.Body, until, new Held(Halt.InTheWay, stops));
    }

    /// <summary>How far its body is to be when the step is over. Where it waits for a gate or a way back it stays.</summary>
    private static double Target(Journey one, double now, double until) => one.Held switch
    {
        null => one.At(until),
        { Kind: Halt.InTheWay } => one.Along(until, now),
        _ => one.At(now),
    };

    private bool HasGround(Journey one, double at, double until) => roster.IsReady(one.SpotAt(at)) && roster.IsReady(one.SpotAt(Math.Max(at, Target(one, roster.Now, until))));

    private static IEnumerable<ActorId> Others(Journey one) => one.People.Skip(1);

    /// <summary>
    /// Goes through those who were lost, in the order in which that happened, and has the next one take the reins if it was whoever
    /// held them. It answers whether the journey is still under way.
    /// </summary>
    private bool SeeWhoIsLeft(Journey one, double upTo = double.PositiveInfinity)
    {
        while (!one.Over && FirstLost(one) is (ActorId who, double moment) && moment <= upTo)
        {
            bool drove = who == one.People[0];
            double at = one.At(moment);
            one.Lose(who);
            // What the ledger wrote down goes by where the others are by now. In play they lie where they fell.
            if (!one.InPlay && roster.PresenceOf(who) == Presence.Away && ledger.FateIfKnown(who) == Fate.Dead && ledger.WhereaboutsOf(who)?.Kind != WhereKind.Nowhere)
                roster.Send(who, Whereabouts.At(one.SpotAt(at)));
            if (!drove) continue;
            drivers.Remove(who);
            Takeover? next = null;
            if (one.People.Count > 0)
            {
                (Journey, double)? previous = inRule;
                inRule = (one, moment);
                try
                {
                    next = rules.TakesOver(one, moment);
                }
                finally
                {
                    inRule = previous;
                }
            }
            if (one.Over) return false;
            if (next is Takeover takes) HandOver(one, who, takes, at, moment);
            else End(one, at, moment);
        }
        return !one.Over;
    }

    private (ActorId Who, double Moment)? FirstLost(Journey one)
    {
        (ActorId, double Moment)? first = null;
        for (int i = 0; i < one.People.Count; i++)
            if (LostAt(one, one.People[i], drives: i == 0) is double moment && !(moment >= first?.Moment)) first = (one.People[i], moment);
        return first;
    }

    /// <summary>When someone stopped travelling with it, or null while they do.</summary>
    private double? LostAt(Journey one, ActorId who, bool drives)
    {
        // One of many whose body has been cleared away is known no more, and nor is when that was.
        if (ledger.FateIfKnown(who) is not Fate fate) return roster.Now;
        if (fate is Fate.Dead or Fate.Removed) return ledger.FateSince(who);
        Whereabouts? where = ledger.WhereaboutsOf(who);
        bool along = !drives ? where?.With == one.People[0] : one.InPlay ? where is null or { Kind: WhereKind.At } : where is { Kind: WhereKind.Directed, Why: Director };
        // Otherwise the game has sent them somewhere else.
        return along ? null : roster.Now;
    }

    private void HandOver(Journey one, ActorId from, in Takeover next, double at, double moment)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(next.After);
        one.PutFirst(next.Who);
        drivers.Add(next.Who, one);
        one.ChangeHands(at, moment + next.After);
        roster.Send(next.Who, one.InPlay && roster.PresenceOf(next.Who) != Presence.Away ? Whereabouts.At(roster.Where(next.Who)!.Value) : Whereabouts.DirectedBy(Director));
        foreach (ActorId other in Others(one))
            if (ledger.FateIfKnown(other) is Fate.Alive or Fate.Down && ledger.WhereaboutsOf(other)?.With == from) roster.Send(other, Whereabouts.InCompanyOf(next.Who));
    }

    private void End(Journey one, double at, double moment)
    {
        Spot stands = one.SpotAt(at);
        foreach (ActorId left in one.People)
            if (ledger.FateIfKnown(left) is Fate.Alive or Fate.Down) roster.Send(left, Whereabouts.At(roster.PresenceOf(left) != Presence.Away ? roster.Where(left)!.Value : stands));
        Remove(one);
        rules.Ended(one, stands, moment);
    }

    private void Add(Journey one)
    {
        all.Add(one);
        drivers.Add(one.People[0], one);
        Renamed();
    }

    private void Remove(Journey one)
    {
        one.Over = true;
        all.Remove(one);
        if (one.People.Count > 0) drivers.Remove(one.People[0]);
        Renamed();
    }

    private void Renamed() => named = false;

    private static void CheckSpeed(double speed)
    {
        if (!(speed >= 0) || double.IsInfinity(speed)) throw new ArgumentOutOfRangeException(nameof(speed), $"Nobody travels at {speed} metres a second.");
    }
}
