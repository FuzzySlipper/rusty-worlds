using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace RustyWorlds.Living;

/// <summary>
/// Places that do something to whoever is in them. The game lays them and says what each does, which is an effect. This says who is in one and for how long, gives them the
/// effect and takes it away again. How often it acts and what hours in one come to is then worked out by <see cref="Bodies"/>, as for any other effect.
/// <para>The game calls it from three places: <see cref="Step"/> once a step, after everybody has moved and <see cref="Roster.Step"/> has let go of whoever left. A line of
/// what is due on its clock asks for <see cref="Next"/> and lets it <see cref="Happen"/>. And <see cref="IHarmRules.FateChanged"/> hands on who died
/// (<see cref="FateChanged"/>).</para>
/// </summary>
public sealed class Zones
{
    private static readonly Part timedAs = new("zones");

    /// <summary>How many steps somebody may do something else and still be held up by the same zone: they are shoved, or try another way.</summary>
    private const int Shuffles = 60;

    /// <summary>
    /// For how many looks everybody leaves out a zone that is over. The Engine's crowd takes up what has changed on a grid some six to twelve steps later, and whoever never knew of
    /// a fire would shy away from it for those steps, just as it had gone out.
    /// </summary>
    private const int Heard = 40;

    /// <summary>How far a zone moves before the grids hear of it, in metres. Each time everybody looks for their way anew.</summary>
    private const float Moves = .25f;

    private readonly List<Zone> zones = [];
    private readonly List<Stood> stood = [];
    private readonly Dictionary<(ActorId Who, string Kind), Stood> known = [];
    private readonly Dictionary<ActorId, (double Since, long Last)> held = [];
    private readonly Nearby near = new();
    private readonly ZoneExits exits;
    private readonly Ledger ledger;
    private readonly Roster roster;
    private readonly Bodies bodies;
    private readonly IZoneRules rules;
    private ulong[] left = [];
    private readonly List<(Zone Zone, long Ended)> gone = [];
    private uint numbers;
    private long look;
    private bool looking, again;

    public Zones(Ledger ledger, Roster roster, Bodies bodies, IZoneRules rules)
    {
        (this.ledger, this.roster, this.bodies, this.rules) = (ledger, roster, bodies, rules);
        exits = new(this, roster);
    }

    /// <summary>Somebody who is in zones of one kind, or was until a moment ago.</summary>
    private sealed class Stood(ActorId who, ZoneKind kind)
    {
        internal ActorId Who { get; } = who;
        internal ZoneKind Kind { get; } = kind;

        /// <summary>Since when they have been in one, whatever has become of the effect meanwhile. They may have the same from somewhere else.</summary>
        internal double Since { get; set; }

        /// <summary>When they were last found in one, by the count of looks, whose that is, and until when they can be in it if they stay.</summary>
        internal long Seen { get; set; }
        internal ActorId? By { get; set; }
        internal double? Until { get; set; }

        /// <summary>When they stepped out, or null while they are in one.</summary>
        internal double? Out { get; set; }

        /// <summary>The effect that they have or had from it. It is another object once their body has been made anew.</summary>
        internal Effect? Effect { get; set; }
        internal double Begins { get; set; } = double.NaN;
        internal long Times { get; set; }

        /// <summary>Writes down how far the effect has got.</summary>
        internal void Note()
        {
            if (Effect is not null) (Begins, Times) = (Effect.Begins, Effect.Times);
        }

        /// <summary>They step into one, and what was before is too long ago to count.</summary>
        internal void Anew(double now) => (Since, Out, Effect, Begins, Times) = (now, null, null, double.NaN, 0);
    }

    /// <summary>Every zone there is, in the order in which they were laid.</summary>
    public ReadOnlySpan<Zone> All => CollectionsMarshal.AsSpan(zones);

    /// <summary>When the next one is over, or null.</summary>
    public double? Next
    {
        get
        {
            double? next = null;
            foreach (Zone zone in zones) if (zone.Until is double until && !(next <= until)) next = until;
            return next;
        }
    }

    /// <summary>Lays a zone. Whoever is in it feels it from the next step on.</summary>
    /// <param name="kind">What it is.</param>
    /// <param name="place">The place it is in.</param>
    /// <param name="at">The middle of its floor, in the coordinates of that place.</param>
    /// <param name="lasts">How long, by the game's clock, or null when something has to end it.</param>
    /// <param name="yaw">Which way a box is turned.</param>
    /// <param name="by">Whose it is, if anyone's.</param>
    public Zone Lay(ZoneKind kind, string place, Vector3 at, double? lasts = null, float yaw = 0, ActorId? by = null) => Add(kind, place, at, yaw, UntilWhen(lasts), by, null);

    /// <summary>Lays one that goes with somebody here, and has its middle at their feet. It is over when they are nowhere near any more.</summary>
    public Zone LayWith(ActorId who, ZoneKind kind, double? lasts = null, ActorId? by = null)
    {
        Actors.Standing own = roster.StandingOf(who);
        return Add(kind, own.Place, roster.InPlace(own.Place, own.Feet), own.Yaw, UntilWhen(lasts), by, who);
    }

    /// <summary>Puts one somewhere else, such as a cloud that the wind takes along.</summary>
    public void Move(Zone zone, Vector3 at, float yaw = 0)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (zone.With is not null) throw new InvalidOperationException($"{zone} goes with {zone.With}.");
        bool turned = yaw != zone.Yaw;
        (zone.At, zone.Yaw) = (at, yaw);
        if (!turned && Vector3.Distance(at, zone.Laid) < Moves) return;
        zone.Laid = at;
        Laid++;
    }

    /// <summary>
    /// It is at other spots of its shape than before (<see cref="IZoneRules.IsAt"/>), because the game's own fire has spread or gone out somewhere. The grids ask again, about this
    /// zone and no other, and everybody looks for their way anew. So a game says it of each patch that has changed, and not at every step.
    /// </summary>
    public void Changed(Zone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (zone.Over || zone.With is not null) return;
        zone.Changes++;
        Laid++;
    }

    /// <summary>It is over now. Whoever was in it is free of it at once.</summary>
    public void End(Zone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (Remove(zone)) Look();
    }

    /// <summary>
    /// Since when somebody has been in zones of a kind, or null when they aren't. A step out and in again within a beat doesn't count, and neither does it matter whether what
    /// ails them comes from the zone or from somewhere else.
    /// </summary>
    public double? Since(ActorId who, ZoneKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return known.TryGetValue((who, kind.Name), out Stood? one) && one.Out is null ? one.Since : null;
    }

    /// <summary>Changes whenever a zone comes, goes, has moved some way or is at other spots of its shape.</summary>
    internal ulong Laid { get; private set; } = 1;

    /// <summary>Whether a zone really is where somebody's feet would be, in the coordinates of its place.</summary>
    internal bool IsAt(Zone zone, Vector3 feet) => rules.IsAt(zone, feet);

    /// <summary>The zone at a point that somebody here keeps out of, or null: one that does something to them, and that they know of.</summary>
    /// <param name="who">Who.</param>
    /// <param name="at">Where their feet would be, in the coordinates of the scene.</param>
    /// <param name="beside">
    /// How far outside its edge still counts, in metres. A walker slows down as it gets to its goal, so whoever looks for a way out of one takes a spot half a metre off:
    /// <code>grid.StandIn(feet, search, at => zones.Shunned(who, at, .5f) is null)</code>
    /// </param>
    public Zone? Shunned(ActorId who, Vector3 at, float beside = 0)
    {
        if (zones.Count == 0 || roster.PresenceOf(who) == Presence.Away) return null;
        string place = roster.StandingOf(who).Place;
        foreach (Zone zone in zones) if (Is(zone, who, place, at, beside) != Entry.Free) return zone;
        return null;
    }

    /// <summary>What a zone is to somebody at a spot. The higher counts for more.</summary>
    internal enum Entry
    {
        /// <summary>It isn't there, they don't know of it, it does nothing to them, or they go through.</summary>
        Free,
        Danger,
        KeptOut,
    }

    private Entry Is(Zone zone, ActorId who, string place, Vector3 at, float beside = 0)
    {
        if (!zone.Kind.Shunned || !roster.SameGround(place, zone.Place)) return Entry.Free;
        Vector3 feet = roster.InPlace(zone.Place, at);
        if (!zone.Holds(feet, beside) || !rules.IsAt(zone, feet)) return Entry.Free;
        return rules.KeepsOut(zone, who) ? Entry.KeptOut : !rules.Spares(zone, who) && rules.Avoids(zone, who) ? Entry.Danger : Entry.Free;
    }

    /// <summary>What somebody would come into at one spot that they aren't in at another.</summary>
    internal Entry Enters(ActorId who, Vector3 from, Vector3 to)
    {
        Entry most = Entry.Free;
        if (zones.Count == 0) return most;
        string place = roster.StandingOf(who).Place;
        foreach (Zone zone in zones)
            if (Is(zone, who, place, to) is Entry entry && entry > most && Is(zone, who, place, from) == Entry.Free) most = entry;
        return most;
    }

    /// <summary>Whether somebody would be in a danger at a spot. What only keeps them out isn't one.</summary>
    internal bool Endangers(ActorId who, Vector3 at)
    {
        if (zones.Count == 0) return false;
        string place = roster.StandingOf(who).Place;
        foreach (Zone zone in zones) if (Is(zone, who, place, at) == Entry.Danger) return true;
        return false;
    }

    /// <summary>A number for what somebody takes each zone for. It changes when they notice one, dare to go through, or are spared from now on, for which no grid changes.</summary>
    internal ulong Takes(ActorId who)
    {
        ulong all = 14695981039346656037;
        foreach (Zone zone in zones)
        {
            if (!zone.Kind.Shunned) continue;
            uint one = (rules.KeepsOut(zone, who) ? 1u : 0) | (rules.Spares(zone, who) ? 2u : 0) | (rules.Avoids(zone, who) ? 4u : 0) | (rules.Ignores(zone, who) ? 8u : 0);
            all = ((all ^ zone.Number) * 1099511628211 ^ one) * 1099511628211;
        }
        return all;
    }

    /// <summary>Whether any zone goes with somebody.</summary>
    internal bool AnyGoes => zones.Exists(static zone => zone.With is not null);

    /// <summary>How far a spot is from the middle of the nearest danger that somebody is in. None is nearer than one that keeps them out.</summary>
    internal float FromDanger(ActorId who, Vector3 at)
    {
        Actors.Standing own = roster.StandingOf(who);
        float nearest = float.PositiveInfinity;
        foreach (Zone zone in zones)
        {
            Entry here = Is(zone, who, own.Place, at);
            if (here == Entry.KeptOut) return float.NegativeInfinity;
            if (here == Entry.Danger || Is(zone, who, own.Place, own.Feet) == Entry.Danger) nearest = MathF.Min(nearest, Vector3.Distance(at, roster.InScene(zone.Place, zone.At)));
        }
        return nearest;
    }

    /// <summary>
    /// Where somebody goes who stands in a danger that they know of, or null when they don't: the nearest ground half a metre clear of everything they keep out of, by a way that
    /// leads into nothing else. Where there is no such way, it leads through another danger, but never into what keeps them out (<see cref="IZoneRules.KeepsOut"/>): then it is the
    /// spot farthest from the danger, and they stay there. Ask it at every step before they walk, and send them there. It is worked out when something has changed, also in what they know of or dare, for many people over a few steps.
    /// </summary>
    /// <param name="who">Who.</param>
    /// <param name="grid">The grid they walk by, with <see cref="ZoneCells"/>.</param>
    /// <param name="search">How far about them to look.</param>
    public Vector3? WayOut(ActorId who, Walking.WalkGrid grid, in Walking.StandInSearch search)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return exits.Of(who, grid, search, look);
    }

    /// <summary>
    /// Whether somebody may take a step: not into a zone that they keep out of. Whoever is in one already may go anywhere within it and out. From one danger they may go into
    /// another, unless they were shown a way out that leads through none (<see cref="WayOut"/>). Into what keeps them out nobody ever may. It is made to be a game's
    /// <see cref="Walking.WalkRules.MayStep"/>, or a part of it, for walkers who are actors.
    /// </summary>
    /// <param name="walker">Who, as <see cref="Actors.Standing.Walker"/> has them.</param>
    /// <param name="to">Where to, in the coordinates of the scene.</param>
    public bool MayStep(Walking.Walker walker, Vector3 to)
    {
        ActorId who = new(walker.Id);
        if (roster.PresenceOf(who) == Presence.Away) return true;
        Entry entry = Enters(who, walker.Feet, to);
        if (entry == Entry.Free || entry == Entry.Danger && Endangers(who, walker.Feet) && exits.MayCross(who)) return true;
        held[who] = (HeldSince(who) ?? roster.Now, look);
        return false;
    }

    /// <summary>
    /// Which zones somebody's way goes through as if they weren't there (<see cref="IZoneRules.Ignores"/>), and those that do nothing to them. It is made to be a game's
    /// <see cref="Walking.WalkRules.LeavesOut"/>, for walkers who are actors, on a grid that has <see cref="ZoneCells"/>. What it returns holds until it is asked again.
    /// </summary>
    public ReadOnlyMemory<ulong> LeavesOut(Walking.Walker walker)
    {
        ActorId who = new(walker.Id);
        int count = 0;
        foreach (Zone zone in zones)
            if (zone.Boxes > 0 && !rules.KeepsOut(zone, who) && (rules.Spares(zone, who) || rules.Ignores(zone, who))) Leave(zone);
        foreach ((Zone zone, _) in gone) Leave(zone);
        return left.AsMemory(0, count);

        void Leave(Zone zone)
        {
            if (left.Length < count + zone.Boxes) Array.Resize(ref left, (count + zone.Boxes) * 2);
            for (int i = 0; i < zone.Boxes; i++) left[count++] = zone.FirstBox + (ulong)i;
        }
    }

    /// <summary>
    /// Since when somebody has stood before a zone that they keep out of, and hasn't got on, or null. The game decides by this when they have waited long enough and go through
    /// (<see cref="IZoneRules.Avoids"/>), or turn back.
    /// </summary>
    public double? HeldSince(ActorId who) => held.TryGetValue(who, out (double Since, long Last) one) && look - one.Last <= Shuffles ? one.Since : null;

    /// <summary>Everybody has moved: whoever is in one now has its effect, and whoever has left loses it.</summary>
    public void Step()
    {
        using Timing timing = timedAs.Time();
        EndDue(roster.Now);
        Look();
        foreach ((ActorId who, (_, long last)) in held) if (look - last > Shuffles) held.Remove(who);
        exits.Step();
        while (gone.Count > 0 && look - gone[0].Ended > Heard) gone.RemoveAt(0);
    }

    /// <summary>Has whatever is due by now be over, also while hours pass at once.</summary>
    public void Happen(double at)
    {
        using Timing timing = timedAs.Time();
        if (EndDue(at)) Look();
    }

    /// <summary>Somebody died. A zone that is over with its owner is over.</summary>
    public void FateChanged(in FateChange change)
    {
        if (change.Is is not (Fate.Dead or Fate.Removed)) return;
        bool any = false;
        for (int i = zones.Count - 1; i >= 0; i--)
            if (i < zones.Count && zones[i] is { Kind.WithOwner: true, By: ActorId by } zone && by == change.Who) any |= Remove(zone);
        if (any) Look();
    }

    /// <summary>What a save keeps of them, and of whoever is in one.</summary>
    public ZonesState Save()
    {
        foreach (Stood one in stood) one.Note();
        return new([.. zones.Where(static zone => !zone.Kind.OfPlace).Select(static zone => new ZoneState(zone.Kind.Name, zone.Place, zone.At, zone.Yaw, zone.Until, zone.By, zone.With))],
            [.. stood.Select(static one => new StoodState(one.Who, one.Kind.Name, one.Since, double.IsNaN(one.Begins) ? null : one.Begins, one.Times, one.Out))]);
    }

    /// <summary>Has the zones of a save, into one of these that has none yet. Those that are part of a place the game lays itself, before the next step.</summary>
    /// <param name="saved">What <see cref="Save"/> gave.</param>
    /// <param name="named">What the game calls so.</param>
    public void Restore(ZonesState saved, Func<string, ZoneKind> named)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(named);
        if (stood.Count > 0) throw new InvalidOperationException("Somebody is in a zone here already.");
        foreach (ZoneState one in saved.Zones) Add(named(one.Kind), one.Place, one.At, one.Yaw, one.Until, one.By, one.With);
        foreach (StoodState one in saved.Stood) Known(one.Who, new Stood(one.Who, named(one.Kind)) { Since = one.Since, Begins = one.Begins ?? double.NaN, Times = one.Times, Out = one.Out });
    }

    private double? UntilWhen(double? lasts) => lasts is not double length ? null : length > 0 ? roster.Now + length : throw new ArgumentOutOfRangeException(nameof(lasts));

    private Zone Add(ZoneKind kind, string place, Vector3 at, float yaw, double? until, ActorId? by, ActorId? with)
    {
        ArgumentNullException.ThrowIfNull(kind);
        Zone zone = new(kind, ++numbers) { Place = place, At = at, Yaw = yaw, Until = until, By = by, With = with };
        zone.Laid = at;
        zones.Add(zone);
        if (with is null) Laid++;
        return zone;
    }

    private Stood Known(ActorId who, Stood one)
    {
        stood.Add(one);
        return known[(who, one.Kind.Name)] = one;
    }

    private bool Remove(Zone zone)
    {
        if (!zones.Remove(zone)) return false;
        zone.Over = true;
        if (zone.With is null) Laid++;
        if (zone.Boxes > 0) gone.Add((zone, look));
        rules.Ended(zone);
        return true;
    }

    private bool EndDue(double at)
    {
        bool any = false;
        // The game may end others as it hears of one.
        for (int i = 0; i < zones.Count;)
            if (zones[i].Until <= at) any |= Remove(zones[i]);
            else i++;
        return any;
    }

    private void Look()
    {
        // The game has ended one because of what another did just now. That is looked at when this is done.
        again = true;
        if (looking) return;
        looking = true;
        try
        {
            while (again)
            {
                again = false;
                look++;
                for (int i = 0; i < zones.Count;)
                    if (Goes(zones[i])) Find(zones[i++]);
                    else Remove(zones[i]);
                // Those who come to be in one meanwhile are found the next time.
                for (int i = stood.Count - 1; i >= 0; i--)
                {
                    if (stood[i].Seen == look) Stays(stood[i]);
                    else if (stood[i].Out is null) Leaves(stood[i]);
                    else if (Forgotten(stood[i]))
                    {
                        known.Remove((stood[i].Who, stood[i].Kind.Name));
                        stood.RemoveAt(i);
                    }
                }
            }
        }
        finally
        {
            looking = false;
        }
    }

    /// <summary>One that goes with somebody goes where they are. Returns whether it is still there.</summary>
    private bool Goes(Zone zone)
    {
        if (zone.With is not ActorId who) return true;
        if (roster.PresenceOf(who) == Presence.Away) return false;
        Actors.Standing own = roster.StandingOf(who);
        (zone.Place, zone.At, zone.Yaw) = (own.Place, roster.InPlace(own.Place, own.Feet), own.Yaw);
        return true;
    }

    private void Find(Zone zone)
    {
        roster.Near(zone.Place, roster.InScene(zone.Place, zone.At), zone.Kind.Shape.Reach + zone.Kind.Shape.Height, near);
        foreach (ref readonly Actors.Standing one in near.All)
        {
            // An effect that ends as they go down would begin anew every step while they lie there.
            if (one.Fate is Fate.Dead or Fate.Removed || one.Fate == Fate.Down && zone.Kind.Does.WhenDown == Then.Ends) continue;
            Vector3 feet = roster.InPlace(zone.Place, one.Feet);
            if (!zone.Holds(feet) || !rules.IsAt(zone, feet) || rules.Spares(zone, one.Who)) continue;
            if (!known.TryGetValue((one.Who, zone.Kind.Name), out Stood? there)) (there = Known(one.Who, new Stood(one.Who, zone.Kind))).Anew(roster.Now);
            else if (Forgotten(there)) there.Anew(roster.Now);
            if (there.Seen != look) (there.Seen, there.Until, there.By) = (look, zone.Until, zone.By);
            // Two on one spot count as one, for as long as the longer of them lasts.
            else there.Until = there.Until is double until && zone.Until is double other ? Math.Max(until, other) : null;
        }
    }

    private void Stays(Stood one)
    {
        if (!roster.TryGet(one.Who, out Actor? actor) || !actor.TryGet(out Condition? condition)) return;
        double now = roster.Now;
        Effect? own = Own(condition, one.Kind);
        if (own is null)
        {
            one.Note();
            // They have the same from somewhere else. When that is over, this is next. They are in it all the same.
            if (one.Kind.Does.Second.AsAWhole != SecondDose.Whole.Beside && condition.Find(one.Kind.Does.Same) is not null)
            {
                one.Out = null;
                return;
            }
            (one.Begins, one.Times) = GoesOn(one, now);
            own = bodies.PutBack(one.Who, one.Kind.Does, one.Kind.Strength, one.Begins, one.Times, Lasts(one, one.Begins), one.By, one.Kind.From);
        }
        // The one that burnt here first may be over, and another goes on that is somebody else's.
        else if (own.Lasts != Lasts(one, own.Begins) || own.By != one.By) Bodies.GoesOn(condition, own, Lasts(one, own.Begins), one.By);
        (one.Out, one.Effect) = (null, own ?? one.Effect);
    }

    /// <summary>
    /// When the effect of somebody who is in one now began, and how often it has acted. Within a beat of having stepped out it is as if they had never left, but for a time
    /// that they missed: that is now.
    /// </summary>
    private static (double Begins, long Times) GoesOn(Stood one, double now)
    {
        if (double.IsNaN(one.Begins) || one.Kind.Does.Every is not double every) return (now, 0);
        double next = one.Begins + (one.Kind.Does.AtOnce ? one.Times : one.Times + 1) * every;
        return (one.Begins + Math.Max(0, now - next), one.Times);
    }

    private bool Forgotten(Stood one) => one.Out is double left && roster.Now - left > one.Kind.Lingers + (one.Kind.Does.Every ?? 0);

    private static double? Lasts(Stood one, double begins) => one.Until is double until ? until - begins + one.Kind.Lingers : null;

    private void Leaves(Stood one)
    {
        one.Out = roster.Now;
        // Nothing goes on in the dead, and what waits in them stays.
        if (ledger.FateOf(one.Who) is Fate.Dead or Fate.Removed) return;
        using Visit visit = roster.Visit(one.Who);
        if (!visit.Actor.TryGet(out Condition? condition) || Own(condition, one.Kind) is not Effect own) return;
        one.Effect = own;
        if (one.Kind.Lingers > 0) Bodies.GoesOn(condition, own, Math.Min(own.Lasts ?? double.PositiveInfinity, one.Out.Value - own.Begins + one.Kind.Lingers), own.By);
        else bodies.End(one.Who, own, Ending.CauseGone);
        one.Note();
    }

    /// <summary>The effect that they have from zones of this kind.</summary>
    private static Effect? Own(Condition condition, ZoneKind kind)
    {
        foreach (Effect effect in condition.Effects) if (effect.From == kind.From && effect.Kind.Name == kind.Does.Name) return effect;
        return null;
    }
}
