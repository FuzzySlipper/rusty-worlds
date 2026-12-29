using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace RustyWorlds.Living;

/// <summary>
/// What time does to bodies: effects begin, act and wear off, wounds heal, and whatever else a body has rises and falls, such as
/// hunger and stamina. A step of play, a night's sleep and ten days away all go through here, so the same hours do the same
/// however they pass.
/// <para>The game calls it from four places. A steady line of its clock has everyone awake live through each stretch
/// (<see cref="Live"/>), and <see cref="IRosterRules.CatchUp"/> hands on whoever is caught up (<see cref="CatchUp"/>). A line of
/// what is due asks for <see cref="Next"/> and lets it <see cref="Happen"/>. And <see cref="IHarmRules.FateChanged"/> hands on
/// who fell, got up or died (<see cref="FateChanged"/>).</para>
/// <para>Harm that comes in many small times is worked out in one go for each stretch. The clock stops only where something
/// comes of it: someone falls or can get up, an effect begins, ends or does more than harm, or a mark on a gauge is reached.</para>
/// </summary>
public sealed class Bodies(Ledger ledger, Roster roster, Harm harm, IBodyRules rules) : IExplains
{
    private static readonly Part timedAs = new("effects");

    /// <summary>The cause that is given when someone gets up because time has mended them.</summary>
    public const string Time = "time";

    // After so many times of harm it is enough to know that nobody has fallen yet. The clock stops there and asks again.
    private const int LooksAhead = 2048, MostAnswers = 64;
    private const int MostAtOnce = 10_000;

    // How little health is none, as a share of all there can be. Fractions added up differently differ by less.
    internal const double Sliver = 1e-9;

    private readonly List<(double At, ActorId Who)> due = [];

    /// <summary>What comes of a body next: of which effect or which gauge, or of neither.</summary>
    private readonly record struct Found(double At, Effect.Phase What, Effect? Effect = null, Gauge? Gauge = null)
    {
        internal static Found None => new(double.PositiveInfinity, Living.Effect.Phase.Nothing);
        internal bool Before(in Found other) => At < other.At || At == other.At && What < other.What;
    }

    private enum Deals
    {
        /// <summary>Whatever something comes of has to wait for the clock to stop.</summary>
        No,

        /// <summary>It happens now.</summary>
        Now,

        /// <summary>It happens on its own day, to someone who is being caught up.</summary>
        OnItsDay,
    }

    /// <summary>When the clock has to stop next for anyone awake, or null.</summary>
    public double? Next
    {
        get
        {
            double next = double.PositiveInfinity;
            foreach (ActorId who in roster.Awake)
                if (roster.TryGet(who, out Actor? actor) && actor.TryGet(out Condition? condition)) next = Math.Min(next, NextOf(who, actor, condition));
            return double.IsInfinity(next) ? null : next;
        }
    }

    /// <summary>
    /// When something next comes of <paramref name="who"/> — here or away — or null when nothing will or they are dead or removed.
    /// Visits them first (catching them up to now), then looks ahead for a fall, getting up, an effect beginning, ending, or
    /// acting beyond harm, or a gauge mark. For someone away, effects that wait or end while away are reckoned accordingly.
    /// <para>The answer holds until something else happens to them: ask again after harm, healing, a new or changed effect, a
    /// gauge change, a change in what they do or their rules, or when they come into or leave play. Look-ahead is bounded
    /// (<c>LooksAhead</c> beats), so the returned moment may be an intermediate check-in at which nothing happens yet and the game
    /// asks again.</para>
    /// </summary>
    public double? NextFor(ActorId who)
    {
        if (ledger.FateOf(who) is Fate.Dead or Fate.Removed) return null;
        using Visit visit = roster.Visit(who);
        if (ledger.FateOf(who) is Fate.Dead or Fate.Removed || !visit.Actor.TryGet(out Condition? condition)) return null;
        Presence presence = roster.PresenceOf(who);
        bool away = presence == Presence.Away;
        if (presence != Presence.Awake)
        {
            double now = roster.TimeOf(who);
            condition.Reached ??= now;
            if (away) EndLeftBehind(who, visit.Actor, condition, now);
            Work(who, visit.Actor, condition, now, Deals.Now, away: away);
            if (ledger.FateOf(who) is Fate.Dead or Fate.Removed) return null;
            if (condition.Next <= now) condition.Reckoned = null;
            presence = roster.PresenceOf(who);
            away = presence == Presence.Away;
        }
        double next = NextOf(who, visit.Actor, condition, away);
        if (away) roster.KeepTime(who, double.IsFinite(next));
        return double.IsInfinity(next) ? null : next;
    }

    /// <summary>Lets everything happen that is due by now to anyone awake, in the order of its moments.</summary>
    public void Happen(double at)
    {
        using Timing timing = timedAs.Time();
        double now = Math.Max(at, roster.Now);
        for (int many = 0; ; many++)
        {
            due.Clear();
            foreach (ActorId who in roster.Awake)
                if (roster.TryGet(who, out Actor? actor) && actor.TryGet(out Condition? condition) && NextOf(who, actor, condition) is double next && next <= now) due.Add((next, who));
            if (due.Count == 0) return;
            if (many > MostAtOnce) throw new InvalidOperationException($"Something goes on happening to {due[0].Who} at {due[0].At}.");
            due.Sort(static (one, other) => one.At != other.At ? one.At.CompareTo(other.At) : one.Who.Value.CompareTo(other.Who.Value));
            // One of them may have sent away or hurt the next, who is asked again then.
            foreach ((double moment, ActorId who) in CollectionsMarshal.AsSpan(due))
                if (roster.PresenceOf(who) == Presence.Awake && roster.TryGet(who, out Actor? actor) && actor.TryGet(out Condition? condition))
                {
                    Work(who, actor, condition, moment, Deals.Now);
                    condition.Reckoned = null;
                }
        }
    }

    /// <summary>Someone awake lives through a stretch of play, up to this moment.</summary>
    public void Live(ActorId who, Actor actor, double to)
    {
        using Timing timing = timedAs.Time();
        if (!actor.TryGet(out Condition? condition)) return;
        condition.Reached ??= roster.Now;
        Work(who, actor, condition, to, Deals.No);
    }

    /// <summary>
    /// Someone is caught up with a stretch of time they took no part in. Whatever comes of it for someone away or asleep is on
    /// its own day. For someone awake, beside whom the player slept, the clock stops.
    /// </summary>
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse)
    {
        using Timing timing = timedAs.Time();
        if (!actor.TryGet(out Condition? condition)) return;
        double from = roster.CaughtUpFrom(who);
        condition.Reached ??= from;
        if (!lapse.Here) EndLeftBehind(who, actor, condition, from);
        Work(who, actor, condition, lapse.Now, roster.PresenceOf(who) == Presence.Awake ? Deals.No : Deals.OnItsDay, away: !lapse.Here);
    }

    private void EndLeftBehind(ActorId who, Actor actor, Condition condition, double at)
    {
        for (int i = condition.List.Count - 1; i >= 0; i--)
            if (condition.List[i].Kind.WhenAway == Then.Ends)
            {
                if (roster.PresenceOf(who) == Presence.Away && roster.TimeOf(who) != at) roster.Reach(who, at);
                Remove(who, actor, condition, condition.List[i], Ending.LeftBehind);
            }
    }

    /// <summary>
    /// Gives someone an effect. If they carry the same one already, its kind says what a second dose does. Whether they may
    /// resist it is the game's to ask first, and it can ask what they carry before that.
    /// </summary>
    /// <param name="who">Who is to carry it.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="strength">How strong it is.</param>
    /// <param name="lasts">How long, or null until something ends it.</param>
    /// <param name="after">How long before it begins.</param>
    /// <param name="by">Who does it, if anyone.</param>
    /// <param name="from">What it comes from, by the game's word for it, to end it by.</param>
    /// <returns>The effect on them that this went into, or null when it did nothing.</returns>
    public Effect? Give(ActorId who, EffectKind kind, double strength = 1, double? lasts = null, double after = 0, ActorId? by = null, string? from = null)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (!(strength > 0)) throw new ArgumentOutOfRangeException(nameof(strength));
        if (lasts is double length && !(length > 0)) throw new ArgumentOutOfRangeException(nameof(lasts));
        if (!(after >= 0)) throw new ArgumentOutOfRangeException(nameof(after));
        if (ledger.FateOf(who) is Fate.Dead or Fate.Removed) return null;
        using Visit visit = roster.Visit(who);
        // Asked again, because catching up with someone away may have changed it.
        if (ledger.FateOf(who) == Fate.Dead || !visit.Actor.TryGet(out Condition? condition)) return null;
        double now = roster.TimeOf(who);
        condition.Reached ??= now;
        if (kind.Second.AsAWhole != SecondDose.Whole.Beside && condition.Find(kind.Same) is Effect had)
        {
            if (kind.Second.AsAWhole == SecondDose.Whole.No) return Add(who, visit.Actor, condition, had, kind.Second, strength, lasts, now) ? had : null;
            if (kind.Second.AsAWhole == SecondDose.Whole.Longer && !(after + (lasts ?? double.PositiveInfinity) > (had.Left(now) ?? double.PositiveInfinity))) return null;
            Remove(who, visit.Actor, condition, had, Ending.Replaced);
        }
        return Put(who, visit.Actor, condition, new Effect(kind, condition.Count++) { Strength = strength, First = strength, By = by, From = from, Begins = now + after, Lasts = lasts }, now);
    }

    private Effect Put(ActorId who, Actor actor, Condition condition, Effect effect, double now)
    {
        condition.List.Add(effect);
        condition.Reckoned = null;
        // It begins at once, unless something is happening to them right now. Then it is next.
        if (effect.Begins <= now) Work(who, actor, condition, now, Deals.Now);
        return effect;
    }

    /// <summary>
    /// Puts an effect on somebody again that a zone gave them before: it began when it did, and has acted so often. Whoever asks has seen that they carry none like it.
    /// </summary>
    internal Effect? PutBack(ActorId who, EffectKind kind, double strength, double begins, long times, double? lasts, ActorId? by, string from)
    {
        using Visit visit = roster.Visit(who);
        if (ledger.FateOf(who) is Fate.Dead or Fate.Removed || !visit.Actor.TryGet(out Condition? condition)) return null;
        double now = roster.TimeOf(who);
        condition.Reached ??= now;
        return Put(who, visit.Actor, condition, new Effect(kind, condition.Count++) { Strength = strength, First = strength, By = by, From = from, Begins = begins, Lasts = lasts, Times = times }, now);
    }

    /// <summary>An effect lasts so long in all from now on, or until something ends it, and whatever it does from now on is somebody's. Its beat stays as it is.</summary>
    internal static void GoesOn(Condition condition, Effect effect, double? lasts, ActorId? by)
    {
        (effect.Lasts, effect.By) = (lasts, by);
        // What was worked out ahead went by whose it was: whether they may be hurt as well.
        (effect.May, condition.Reckoned) = (null, null);
    }

    /// <summary>Ends an effect. Returns whether they carried it.</summary>
    public bool End(ActorId who, Effect effect, Ending why)
    {
        using Visit visit = roster.Visit(who);
        return visit.Actor.TryGet(out Condition? condition) && Remove(who, visit.Actor, condition, effect, why);
    }

    /// <summary>Ends every effect on someone that this is true of, and says how many there were.</summary>
    public int EndAll(ActorId who, Func<Effect, bool> which, Ending why)
    {
        ArgumentNullException.ThrowIfNull(which);
        using Visit visit = roster.Visit(who);
        if (!visit.Actor.TryGet(out Condition? condition)) return 0;
        int many = 0;
        foreach (Effect effect in condition.List.ToArray()) if (which(effect) && Remove(who, visit.Actor, condition, effect, why)) many++;
        return many;
    }

    /// <summary>
    /// Takes this much strength from the effects on someone that count as this one, the oldest first. One with none left is
    /// over. Returns how much was not needed, so that what is left of a healing can go on to something else.
    /// </summary>
    public double Weaken(ActorId who, string same, double by)
    {
        if (!(by >= 0)) throw new ArgumentOutOfRangeException(nameof(by));
        using Visit visit = roster.Visit(who);
        if (!visit.Actor.TryGet(out Condition? condition)) return by;
        while (by > 0 && condition.Find(same) is Effect effect)
        {
            if (effect.Strength > by)
            {
                SetStrength(who, visit.Actor, condition, effect, effect.Strength - by);
                return 0;
            }
            by -= effect.Strength;
            Remove(who, visit.Actor, condition, effect, Ending.UsedUp);
        }
        return by;
    }

    /// <summary>Gives an effect another strength, by a rule of the game's. With none left it is over.</summary>
    public void Strengthen(ActorId who, Effect effect, double strength)
    {
        using Visit visit = roster.Visit(who);
        if (!visit.Actor.TryGet(out Condition? condition) || !condition.List.Contains(effect)) return;
        if (strength > 0) SetStrength(who, visit.Actor, condition, effect, strength);
        else Remove(who, visit.Actor, condition, effect, Ending.UsedUp);
    }

    /// <summary>
    /// Gives someone more or less of what a gauge holds: a blow or a stretch of climbing costs stamina, and a meal fills them.
    /// What a body spends on its own motion is counted together with that motion, by the second of play, so how far a full bar
    /// carries them doesn't depend on how long the game's day is. A mark that they come to by it is told at once.
    /// </summary>
    /// <returns>How much it really changed, which is less where there was no more to take or to fill.</returns>
    public double Change(ActorId who, GaugeKind kind, double by)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (!double.IsFinite(by)) throw new ArgumentOutOfRangeException(nameof(by));
        if (by == 0 || ledger.FateOf(who) is Fate.Dead or Fate.Removed) return 0;
        using Visit visit = roster.Visit(who);
        if (ledger.FateOf(who) == Fate.Dead || !visit.Actor.TryGet(out Condition? condition) || condition.Of(kind) is not Gauge gauge || Condition.TrackOf(visit.Actor, kind) is not Track track) return 0;
        double now = roster.TimeOf(who), before = track.Current;
        condition.Reached ??= now;
        Move(track, by);
        if (kind.Quiet > 0 && by > 0 == kind.Empty) gauge.QuietUntil = now + kind.Quiet;
        condition.Reckoned = null;
        Work(who, visit.Actor, condition, now, Deals.Now);
        return track.Current - before;
    }

    /// <summary>
    /// Adds everything that is on someone to a list: the effects at work in them, and the marks they have reached. One that is
    /// still to begin isn't in it, because nobody feels it yet.
    /// </summary>
    public void List(ActorId who, List<Sign> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        using Visit visit = roster.Visit(who);
        if (!visit.Actor.TryGet(out Condition? condition)) return;
        double now = roster.TimeOf(who);
        bool dead = ledger.FateOf(who) == Fate.Dead;
        foreach (Effect effect in condition.List) if (effect.Begun) into.Add(new(effect.Kind.Name, effect.Strength, effect.Left(now), effect));
        foreach (Gauge gauge in condition.Gauges)
        {
            if (Condition.TrackOf(visit.Actor, gauge.Kind) is not Track track) continue;
            double range = track.MaximumValue - track.Minimum, share = range > 0 ? (track.Current - track.Minimum) / range : 0;
            // As the game has it now, and not as of the last step. One that goes by another amount keeps its rate until its next time.
            double rate = dead ? 0 : gauge.Kind.Every is null || gauge.Asked is null ? RateOf(who, visit.Actor, gauge, now) : gauge.Rate;
            double quiet = gauge.IsQuiet(now, rate) ? gauge.QuietUntil!.Value - now : 0;
            foreach (GaugeMark mark in gauge.Kind.Marks)
                if (gauge.Is(mark)) into.Add(new(mark.Name, share, (mark.Until - share) * range / rate is double left and > 0 && double.IsFinite(left) ? quiet + left : null, Gauge: gauge));
        }
    }

    /// <summary>Everything at work in somebody here, by whom, and for how much longer, and how full their gauges are.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (of.Actor is not Actor actor || !actor.TryGet(out Condition? condition)) return;
        foreach (Effect effect in condition.List)
        {
            string from = effect.By is ActorId by ? $", by {of.Name(by)}" : effect.From is string source ? $", from {source}" : "";
            of.Add(About.Is, $"{effect.Kind.Name}, {effect.Strength:0.##} strong{from}{(effect.Begun ? "" : $", from {of.Time(effect.Begins)} on")}");
            if (effect.Left(of.Now) is double left && effect.WaitsSince is null) of.Add(About.Next, $"{effect.Kind.Name} is over at {of.Time(of.Now + left)}");
        }
        foreach (Gauge gauge in condition.Gauges)
        {
            if (Condition.TrackOf(actor, gauge.Kind) is not Track track) continue;
            string marks = string.Concat(gauge.Kind.Marks.Where(gauge.Is).Select(mark => $", {mark.Name}"));
            of.Add(About.Is, $"{gauge.Kind.Name} {track.Current:0.##} of {track.MaximumValue:0.##}{marks}");
        }
    }

    /// <summary>Someone went down, got up or died. What ends with it is over.</summary>
    public void FateChanged(in FateChange change, Actor actor)
    {
        if (!actor.TryGet(out Condition? condition)) return;
        condition.Reckoned = null;
        if (change.Is is not (Fate.Down or Fate.Dead)) return;
        bool dead = change.Is == Fate.Dead;
        foreach (Effect effect in condition.List.ToArray())
            if ((dead ? effect.Kind.WhenDead : effect.Kind.WhenDown) == Then.Ends) Remove(change.Who, actor, condition, effect, dead ? Ending.CarrierDied : Ending.CarrierFell);
            else if (dead) effect.WaitsSince ??= roster.TimeOf(change.Who);
    }

    /// <summary>
    /// Someone has been given new numbers. What stays on them changes the new ones, and what doesn't is over
    /// (<see cref="IHarmRules.Renewed"/>). They are as hungry, wet and tired as they were, as a share of all there can be, unless
    /// their effects are to be fresh. Then all is well with them. They have the gauges whose tracks are among the new numbers: a
    /// ghost stops breathing, and begins with full lungs when it is a person again. A mark that goes with that is told as over,
    /// so that the game can end what it brought about.
    /// </summary>
    public void Renewed(ActorId who, Actor actor, StatsComponent before, in Renewal how)
    {
        ArgumentNullException.ThrowIfNull(before);
        if (!actor.TryGet(out Condition? condition)) return;
        condition.Reckoned = null;
        bool fresh = how.Effects == Carried.Fresh;
        // Read first: an effect that is taken off the old numbers can change how much they could have.
        (GaugeKind Kind, double? Share)[] had = [.. condition.Kinds.Select(kind => (kind, fresh ? null : ShareOf(before, kind)))];
        foreach (Effect effect in condition.List.ToArray())
        {
            if (fresh || effect.Kind.WhenRenewed == Then.Ends)
            {
                Remove(who, actor, condition, effect, Ending.CarrierChanged);
                continue;
            }
            effect.TakeOff();
            if (effect.Begun && actor.TryGet(out StatsComponent? numbers)) effect.PutOn(numbers);
        }
        Gauge[] were = condition.Gauges.ToArray();
        condition.Fit(actor, fresh);
        foreach ((GaugeKind kind, double? share) in had)
            if (condition.Of(kind) is Gauge gauge && Condition.TrackOf(actor, kind) is Track track)
                track.SetCurrent(share is double part ? track.Minimum + part * (track.MaximumValue - track.Minimum) : gauge.Fresh(track), clamp: true);
        foreach (Gauge gauge in were)
            if (condition.Of(gauge.Kind) != gauge)
                foreach (GaugeMark mark in gauge.Kind.Marks)
                    if (gauge.Is(mark)) rules.Recovered(who, actor, gauge.Kind, mark);
    }

    private static double? ShareOf(StatsComponent numbers, GaugeKind kind) =>
        numbers.TryGetTrack(kind.Track, out Track? track) && track.MaximumValue > track.Minimum ? (track.Current - track.Minimum) / (track.MaximumValue - track.Minimum) : null;

    private double NextOf(ActorId who, Actor actor, Condition condition, bool away = false)
    {
        condition.Reached ??= roster.TimeOf(who);
        Fate fate = ledger.FateOf(who);
        // They are among the living until the roster's next step.
        if (fate is Fate.Dead or Fate.Removed) return double.PositiveInfinity;
        Track? health = harm.HealthOf(actor);
        Standing stands = StandingOf(who, actor, fate, health, away);
        if (Ask(who, actor, condition) & StillHolds(who, actor, condition, stands)) return condition.Next;
        Settle(condition, fate, away);
        condition.Next = Run(who, actor, condition, health, stands, double.PositiveInfinity, ahead: true).At;
        condition.Reckoned = stands;
        Note(actor, condition);
        return condition.Next;
    }

    private Standing StandingOf(ActorId who, Actor actor, Fate fate, Track? health, bool away = false)
    {
        double mends = Mends(who, actor, fate, health);
        return new Standing(fate, mends, health?.Current ?? 0, health?.MaximumValue ?? 0, fate == Fate.Down && mends > 0 ? rules.UpWith(who, actor, health!) : null, away);
    }

    /// <summary>
    /// Whether what was found out about the time ahead of someone is still true. Nobody tells it that they took off their armour
    /// or drank something against poison, so the game is asked again about each harm that is on its way.
    /// </summary>
    private bool StillHolds(ActorId who, Actor actor, Condition condition, in Standing stands)
    {
        if (condition.Reckoned != stands) return false;
        foreach ((Effect effect, double takes, bool may) in condition.Answers)
            if (harm.May(who, actor, new Blow(takes, effect.Kind.Name, effect.By)) != may) return false;
        return true;
    }

    /// <summary>
    /// Asks the game how fast each gauge changes from here on. Returns whether all of them are and go on as they were when the
    /// time ahead was looked at last.
    /// </summary>
    private bool Ask(ActorId who, Actor actor, Condition condition)
    {
        bool same = true;
        foreach (Gauge gauge in condition.Gauges)
        {
            if (Condition.TrackOf(actor, gauge.Kind) is not Track track) continue;
            same &= gauge.Reckoned == (track.Current, track.MaximumValue);
            if (gauge.Kind.Every is not null) continue;
            double rate = RateOf(who, actor, gauge, condition.Reached!.Value);
            same &= gauge.Rate == rate;
            gauge.Rate = rate;
        }
        return same;
    }

    private double RateOf(ActorId who, Actor actor, Gauge gauge, double at) =>
        rules.Rate(who, actor, gauge.Kind, at) is double rate && double.IsFinite(rate) ? rate : throw new InvalidOperationException($"Nobody can say how fast the {gauge} of {who} changes.");

    private static void Note(Actor actor, Condition condition)
    {
        foreach (Gauge gauge in condition.Gauges) if (Condition.TrackOf(actor, gauge.Kind) is Track track) gauge.Reckoned = (track.Current, track.MaximumValue);
    }

    /// <summary>Works someone out up to a moment, in the order in which things happen to them.</summary>
    /// <param name="who">Whom.</param>
    /// <param name="actor">Their parts.</param>
    /// <param name="condition">What is on them.</param>
    /// <param name="to">Up to when. What happens at that very moment is part of it.</param>
    /// <param name="deals">What to do about whatever something comes of.</param>
    /// <param name="away">Whether they are nowhere near the player.</param>
    private void Work(ActorId who, Actor actor, Condition condition, double to, Deals deals, bool away = false)
    {
        // Something is happening to them, and whoever let it happen goes on from there.
        if (condition.Working) return;
        condition.Working = true;
        try
        {
            for (int many = 0; ;)
            {
                Fate fate = ledger.FateOf(who);
                // No time passes for a body that is dead.
                if (fate is Fate.Dead or Fate.Removed) return;
                Track? health = harm.HealthOf(actor);
                Standing stands = StandingOf(who, actor, fate, health, away);
                double before = condition.Reached!.Value;
                bool holds = Ask(who, actor, condition) & StillHolds(who, actor, condition, stands);
                Settle(condition, fate, away);
                Found found = Run(who, actor, condition, health, stands, to, ahead: false);
                if (found.What == Effect.Phase.Nothing || deals == Deals.No)
                {
                    // What was found out for the time ahead is still true: they only got as far as it said.
                    condition.Reckoned = holds ? stands with { Health = health?.Current ?? 0 } : null;
                    if (holds) Note(actor, condition);
                    return;
                }
                many = condition.Reached == before ? many + 1 : 0;
                if (many > MostAtOnce) throw new InvalidOperationException($"{found.Effect ?? (object?)found.Gauge} on {who} goes on happening at {found.At}.");
                if (deals == Deals.OnItsDay) roster.Reach(who, Math.Max(condition.Reached.Value, roster.CaughtUpFrom(who)));
                condition.Reckoned = null;
                Let(who, actor, condition, health, found);
            }
        }
        finally
        {
            condition.Working = false;
        }
    }

    /// <summary>Lets something happen that something comes of.</summary>
    private void Let(ActorId who, Actor actor, Condition condition, Track? health, in Found found)
    {
        Effect? effect = found.Effect;
        switch (found.What)
        {
            case Effect.Phase.Begins:
                effect!.Begun = true;
                if (actor.TryGet(out StatsComponent? numbers)) effect.PutOn(numbers);
                rules.Began(who, actor, effect);
                CheckHealth(who, actor, effect);
                break;
            case Effect.Phase.Acts:
                long time = effect!.Times++;
                double takes = health is null ? 0 : Takes(who, actor, health, effect, time, health.Current);
                effect.Taken += Math.Max(0, takes);
                if (takes > 0) harm.Hurt(who, new Blow(takes, effect.Kind.Name, effect.By), may: true);
                else if (takes < 0) harm.Heal(who, -takes, effect.Kind.Name, effect.By);
                // The harm may have ended it.
                if (effect.Kind.Acts is Action<Acting> acts && condition.List.Contains(effect)) acts(new Acting(who, actor, effect, time, condition.Reached!.Value));
                break;
            case Effect.Phase.Ends:
                Remove(who, actor, condition, effect!, Ending.RanOut);
                break;
            case Effect.Phase.GetsUp:
                harm.Heal(who, Math.Max(0, rules.UpWith(who, actor, health!)!.Value - health!.Current), Time);
                if (ledger.FateOf(who) == Fate.Down) throw new InvalidOperationException($"{who} has all the health they need to get up, and the game's rules for harm say that they don't.");
                break;
            case Effect.Phase.Marks:
                GaugeMark mark = found.Gauge!.Kind.Marks[found.Gauge.NextMark];
                if (found.Gauge.Cross(found.Gauge.NextMark)) rules.Reached(who, actor, found.Gauge.Kind, mark);
                else rules.Recovered(who, actor, found.Gauge.Kind, mark);
                break;
            case Effect.Phase.Asks:
                double now = condition.Reached!.Value;
                if (found.Gauge!.QuietUntil <= now) found.Gauge.QuietUntil = null;
                if (!(found.Gauge.NextAsked(now) <= now)) break;
                (found.Gauge.Rate, found.Gauge.Asked) = (RateOf(who, actor, found.Gauge, now), now);
                break;
        }
    }

    /// <summary>
    /// Goes through the time ahead of someone until something comes of it, or up to a moment. Between two things that happen
    /// their wounds heal. Looking ahead writes nothing down.
    /// </summary>
    private Found Run(ActorId who, Actor actor, Condition condition, Track? health, in Standing stands, double to, bool ahead)
    {
        (Fate fate, double mends, double now, double most, double? up, _) = stands;
        double time = condition.Reached!.Value, least = health?.Minimum ?? 0;
        double begins = time;
        if (ahead) condition.Answers.Clear();
        foreach (Effect each in condition.List)
        {
            (each.Ahead, each.May, each.Lost) = (each.Times, null, 0);
            each.Look(each.Times);
        }
        // Nothing in here changes how the gauges go on, so what comes of them first is known beforehand.
        Found gauges = Found.None, found = Found.None;
        foreach (Gauge each in condition.Gauges)
        {
            if (Condition.TrackOf(actor, each.Kind) is not Track track) continue;
            each.Look(track, time);
            if (new Found(each.NextAt, each.NextIs, Gauge: each) is Found first && first.Before(gauges)) gauges = first;
        }
        for (int acted = 0; ;)
        {
            double others = double.PositiveInfinity;
            Found next = gauges;
            foreach (Effect each in condition.List)
            {
                if (new Found(each.NextAt, each.NextIs, each) is Found one && one.Before(next))
                {
                    others = next.At;
                    next = one;
                }
                else others = Math.Min(others, each.NextAt);
            }
            if (up is double enough)
            {
                Found gets = new(time + Math.Max(0, enough - now) / mends, Effect.Phase.GetsUp);
                if (gets.Before(next)) next = gets;
                // Every harm puts it off.
                others = double.NegativeInfinity;
            }
            bool within = next.What != Effect.Phase.Nothing && next.At <= to;
            if (!within && double.IsInfinity(to)) break;
            double until = Math.Max(within ? next.At : to, time);
            if (now < most) now = Math.Min(most, now + mends * (until - time));
            time = until;
            if (!within) break;
            if (next.What != Effect.Phase.Acts || next.Effect!.Kind.Acts is not null)
            {
                found = next;
                break;
            }
            // As long as nothing else comes between, one that acts every minute goes on by itself.
            Effect acts = next.Effect;
            bool turns;
            for (;;)
            {
                double takes = health is null ? 0 : Takes(who, actor, health, acts, acts.Ahead, now);
                // They fall by it, or it heals someone who is down, and the game is asked whether they get up.
                turns = fate == Fate.Alive ? takes > 0 && now - takes <= least : takes < 0;
                if (ahead)
                {
                    if (acts.May is { } said && !condition.Answers.Contains((acts, said.Harm, said.Is))) condition.Answers.Add((acts, said.Harm, said.Is));
                    // Every step asks about these again, so only so many of them are worth knowing.
                    acted = condition.Answers.Count > MostAnswers ? LooksAhead + 1 : acted + 1;
                }
                if (turns || acted > LooksAhead) break;
                now = Math.Clamp(now - takes, least, most);
                if (takes > 0) acts.Lost += takes;
                acts.Look(++acts.Ahead);
                double at = acts.NextAt;
                if (acts.NextIs != Effect.Phase.Acts || !(at < others) || at > to) break;
                if (at <= time) continue;
                if (now < most) now = Math.Min(most, now + mends * (at - time));
                time = at;
            }
            if (turns)
            {
                found = new(time, Effect.Phase.Acts, acts);
                break;
            }
            if (acted > LooksAhead) return Found.None with { At = time };
        }
        if (ahead) return found;
        condition.Reached = time;
        if (health is not null && now != health.Current) health.SetCurrent(now);
        if (time > begins)
            foreach (Gauge each in condition.Gauges)
                if (Condition.TrackOf(actor, each.Kind) is Track track && each.RateAt(begins) * (time - begins) is double by and not 0) Move(track, by);
        // Told once for the whole stretch.
        foreach (Effect each in condition.List) each.Times = each.Ahead;
        for (int i = 0; i < condition.List.Count; i++)
        {
            Effect each = condition.List[i];
            if (each.Lost <= 0) continue;
            double lost = each.Lost;
            each.Lost = 0;
            each.Taken += lost;
            harm.Wore(who, actor, new Blow(lost, each.Kind.Name, each.By));
        }
        return found;
    }

    /// <summary>Adds to an amount or takes from it. What only rounding would leave to nothing or to all of it goes with it.</summary>
    private static void Move(Track track, double by)
    {
        double amount = track.Current + by, sliver = (track.MaximumValue - track.Minimum) * Sliver;
        track.SetCurrent(by < 0 && amount <= track.Minimum + sliver ? track.Minimum : by > 0 && amount >= track.MaximumValue - sliver ? track.MaximumValue : amount);
    }

    /// <summary>How much health one of an effect's times really takes. Someone who is down has nothing left for it to take, so it can't kill them there.</summary>
    private double Takes(ActorId who, Actor actor, Track health, Effect effect, long time, double now)
    {
        if (effect.Kind.Takes?.Invoke(effect, time) is not double takes) return 0;
        if (takes <= 0) return Math.Max(takes, now - health.MaximumValue);
        if (effect.May?.Harm != takes) effect.May = (takes, harm.May(who, actor, new Blow(takes, effect.Kind.Name, effect.By)));
        if (!effect.May.Value.Is) return 0;
        double left = Math.Max(0, now - Math.Max(health.Minimum, effect.Kind.Leaves));
        // What only rounding would leave them goes with it, or they would fall one time too late.
        return takes >= left - (health.MaximumValue - health.Minimum) * Sliver ? left : takes;
    }

    private double Mends(ActorId who, Actor actor, Fate fate, Track? health)
    {
        if (health is null || fate is not (Fate.Alive or Fate.Down)) return 0;
        double mends = rules.Mends(who, actor);
        return mends >= 0 ? mends : throw new InvalidOperationException($"Mending gives {who} health or nothing, and not {mends}. What takes it is an effect.");
    }

    /// <summary>Has effects stand still or go on, by what holds from here on.</summary>
    private static void Settle(Condition condition, Fate fate, bool away)
    {
        foreach (Effect effect in condition.List)
        {
            bool waits = away && effect.Kind.WhenAway == Then.Waits || fate == Fate.Down && effect.Kind.WhenDown == Then.Waits;
            if (waits) effect.WaitsSince ??= condition.Reached;
            else if (effect.WaitsSince is double since) (effect.Begins, effect.WaitsSince) = (effect.Begins + (condition.Reached!.Value - since), null);
        }
    }

    /// <summary>What a second dose does to the time and the strength of the one that is there. Returns whether it did anything.</summary>
    private bool Add(ActorId who, Actor actor, Condition condition, Effect had, SecondDose second, double strength, double? lasts, double now)
    {
        double gone = Math.Max(0, (had.WaitsSince ?? now) - had.Begins);
        double? time = second.Time switch
        {
            Keeps.Had => had.Lasts,
            Keeps.Greater => had.Lasts is double all && gone + lasts is double both ? Math.Max(all, both) : null,
            Keeps.Sum => had.Lasts + lasts,
            _ => gone + lasts,
        };
        double strong = second.Strength switch
        {
            Keeps.Had => had.Strength,
            Keeps.Greater => Math.Max(had.Strength, strength),
            Keeps.Sum => Math.Max(had.Strength, Math.Min(had.Strength + strength, had.Kind.Most?.Invoke(had) ?? double.PositiveInfinity)),
            _ => strength,
        };
        if (time == had.Lasts && strong == had.Strength) return false;
        had.Lasts = time;
        SetStrength(who, actor, condition, had, strong);
        return true;
    }

    private void SetStrength(ActorId who, Actor actor, Condition condition, Effect effect, double strength)
    {
        condition.Reckoned = null;
        if (strength == effect.Strength) return;
        effect.Strength = strength;
        if (!effect.Begun || effect.Kind.Changes.Count == 0) return;
        effect.TakeOff();
        if (actor.TryGet(out StatsComponent? numbers)) effect.PutOn(numbers);
        CheckHealth(who, actor, effect);
    }

    private bool Remove(ActorId who, Actor actor, Condition condition, Effect effect, Ending why)
    {
        if (!condition.List.Remove(effect)) return false;
        condition.Reckoned = null;
        effect.TakeOff();
        if (effect.Begun) rules.Ended(who, actor, effect, why);
        CheckHealth(who, actor, effect);
        return true;
    }

    /// <summary>Someone may have no health left because an effect changed how much they can have.</summary>
    private void CheckHealth(ActorId who, Actor actor, Effect effect)
    {
        if (effect.Kind.Changes.Count > 0 && ledger.FateOf(who) == Fate.Alive && harm.HealthOf(actor) is Track health && health.Current <= health.Minimum) harm.Check(who, effect.Kind.Name, effect.By);
    }
}
