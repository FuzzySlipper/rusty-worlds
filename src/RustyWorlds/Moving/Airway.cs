using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Living;

namespace RustyWorlds.Moving;

/// <summary>How a game responds when an actor runs out of air under water.</summary>
public enum AirConsequenceKind
{
    /// <summary>No harm when air runs out (gentle/easy mode or water breathing).</summary>
    None,

    /// <summary>Gives a repeating drowning <see cref="EffectKind"/> while depleted and ends it when air returns.</summary>
    Gradual,

    /// <summary>Deals <see cref="Blow.Everything(string, ActorId?)"/> through <see cref="Harm"/> once at depletion (protected actors go down and live).</summary>
    Immediate,
}

/// <summary>Consequence policy when an actor's air gauge reaches depletion.</summary>
public sealed record AirConsequence
{
    public AirConsequenceKind Kind { get; init; }
    public EffectKind? DrowningEffect { get; init; }
    public string Cause { get; init; } = "drowning";

    public static AirConsequence None { get; } = new() { Kind = AirConsequenceKind.None };

    public static AirConsequence Gradual(EffectKind drowning) => new()
    {
        Kind = AirConsequenceKind.Gradual,
        DrowningEffect = drowning ?? throw new ArgumentNullException(nameof(drowning)),
        Cause = drowning.Name,
    };

    public static AirConsequence Immediate(string cause = "drowning") => new()
    {
        Kind = AirConsequenceKind.Immediate,
        Cause = !string.IsNullOrWhiteSpace(cause) ? cause : throw new ArgumentException("A drowning cause is required.", nameof(cause)),
    };
}

/// <summary>
/// Game-supplied rules connecting submerged airways to an existing <see cref="Bodies"/> gauge and <see cref="Harm"/>.
/// The game names its own oxygen <see cref="GaugeKind"/> (never assumed to be called "breath", which another game may
/// use for exertion).
/// </summary>
public sealed record AirRules
{
    /// <summary>Default message shown when unseen time advance is refused under water.</summary>
    public const string DefaultUnseenRefusal = "You can't pass time while under water.";

    /// <summary>The game's oxygen/air gauge on <see cref="Condition"/>.</summary>
    public required GaugeKind Air { get; init; }

    /// <summary>The depleted mark on <see cref="Air"/> (reached at zero air, recovered above it).</summary>
    public required GaugeMark Depleted { get; init; }

    /// <summary>Air drained per unit of clock time while airways are submerged (0 grants unlimited air).</summary>
    public double DrainRate { get; init; } = 1d;

    /// <summary>Air regained per unit of clock time while airways are above water (or while air is not needed).</summary>
    public double RecoverRate { get; init; } = 4d;

    /// <summary>When true, surfacing refills the air track immediately; when false, air recovers at <see cref="RecoverRate"/>.</summary>
    public bool InstantRefill { get; init; }

    /// <summary>Optional dynamic check: return false for actors who do not need air (water-breathing spell, amphibious species, ghosts).</summary>
    public Func<ActorId, Actor, bool>? NeedsAir { get; init; }

    /// <summary>Optional per-actor drain rate override (positive magnitude per unit of clock time; 0 = unlimited).</summary>
    public Func<ActorId, Actor, double>? DrainRateOf { get; init; }

    /// <summary>Optional per-actor recovery rate override (positive magnitude per unit of clock time).</summary>
    public Func<ActorId, Actor, double>? RecoverRateOf { get; init; }

    /// <summary>Default consequence at air depletion.</summary>
    public AirConsequence Consequence { get; init; } = AirConsequence.None;

    /// <summary>Optional dynamic/runtime-switchable consequence policy (switches without changing the mover).</summary>
    public Func<ActorId, Actor, AirConsequence>? ConsequenceOf { get; init; }

    /// <summary>
    /// Whether time may advance unseen (fast-forward, wait or rest) while this actor's airways are submerged.
    /// Null refuses with <see cref="DefaultUnseenRefusal"/> while submerged; return null to allow or a plain-words reason to refuse.
    /// </summary>
    public Func<ActorId, bool, string?>? MayAdvanceUnseen { get; init; }

    internal AirRules Validate()
    {
        ArgumentNullException.ThrowIfNull(Air);
        ArgumentNullException.ThrowIfNull(Depleted);
        if (!Air.Marks.Contains(Depleted))
            throw new ArgumentException("Depleted mark must belong to the Air gauge.", nameof(Depleted));
        if (!double.IsFinite(DrainRate) || DrainRate < 0d) throw new ArgumentOutOfRangeException(nameof(DrainRate));
        if (!double.IsFinite(RecoverRate) || RecoverRate < 0d) throw new ArgumentOutOfRangeException(nameof(RecoverRate));
        if (Consequence.Kind == AirConsequenceKind.Gradual && Consequence.DrowningEffect is null)
            throw new ArgumentException("Gradual drowning requires a DrowningEffect.", nameof(Consequence));
        return this;
    }
}

/// <summary>Readout of an actor's air supply. <see cref="Showing"/> is true only while air is draining or recovering.</summary>
public readonly record struct AirRead(
    double Current,
    double Maximum,
    double Share,
    bool Submerged,
    bool Depleted,
    bool Showing);

/// <summary>Plain saveable state of <see cref="Airway"/>: which actors are currently submerged and any applied gradual drowning effect.</summary>
public sealed record AirwayState(
    IReadOnlyList<ActorId> Submerged,
    IReadOnlyList<DrowningOf>? ActiveDrowning = null);

/// <summary>Who is slowly drowning in an <see cref="AirwayState"/>, and by which effect: its <see cref="EffectKind.Same"/>.</summary>
/// <remarks>A type of its own and no key-value pair, for a build for the browser strips from those what JSON needs to read them.</remarks>
public readonly record struct DrowningOf(ActorId Who, string Effect);

/// <summary>
/// Connects physical airway submersion (<see cref="SwimStep.AirwaysSubmerged"/>) to existing
/// <see cref="Bodies"/>, <see cref="Condition"/>, <see cref="Harm"/> and <see cref="RustyWorlds.Time.Clock"/> paths.
/// <para>Holds no separate air timer: all draining, recovery, mark notifications and drowning harm run through
/// <see cref="Bodies"/> and <see cref="Harm"/> so saving, reloading, pausing, loading ground, and advancing time in
/// one long stretch or many short steps produce identical remaining air, harm timestamps and fate.</para>
/// </summary>
public sealed class Airway
{
    private readonly AirRules rules;
    private readonly Dictionary<ActorId, bool> submerged = [];
    private readonly Dictionary<ActorId, string> activeDrowning = [];

    public Airway(AirRules rules) => this.rules = (rules ?? throw new ArgumentNullException(nameof(rules))).Validate();

    public AirRules Rules => rules;

    /// <summary>Whether <paramref name="who"/> currently has submerged airways.</summary>
    public bool IsSubmerged(ActorId who) => submerged.TryGetValue(who, out bool under) && under;

    /// <summary>
    /// Updates whether <paramref name="who"/>'s airways are submerged at a real water boundary.
    /// Do not call while colliders are pending or paused so loading ground and pauses never refill air.
    /// Surfacing immediately ends any gradual drowning effect independently of gauge recovery; re-entering water
    /// while still depleted resumes the active drowning policy.
    /// </summary>
    public void SetSubmerged(ActorId who, bool isSubmerged, Bodies bodies, Roster roster, Harm harm)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(roster);
        ArgumentNullException.ThrowIfNull(harm);

        bool was = IsSubmerged(who);
        if (was == isSubmerged) return;
        if (isSubmerged) submerged[who] = true;
        else submerged.Remove(who);

        if (was && !isSubmerged)
        {
            roster.TryGet(who, out Actor? surfaced);
            EndGradual(who, surfaced, bodies);

            // Dagger-style instant refill on surfacing: fill the track immediately so Depleted recovers right away.
            if (rules.InstantRefill
                && surfaced is not null
                && surfaced.TryGet(out StatsComponent? numbers)
                && numbers.TryGetTrack(rules.Air.Track, out Track? track))
            {
                double missing = track.MaximumValue - track.Current;
                if (missing > 0d) bodies.Change(who, rules.Air, missing);
            }
            return;
        }

        // Re-entered water before gauge recovery cleared the Depleted mark: resume the active consequence.
        if (!was && isSubmerged
            && roster.TryGet(who, out Actor? actor)
            && actor.TryGet(out Condition? condition)
            && condition.Is(rules.Depleted)
            && NeedsAir(who, actor))
        {
            AirConsequence policy = Policy(who, actor);
            if (policy.Kind == AirConsequenceKind.Gradual
                && policy.DrowningEffect is EffectKind effect
                && !condition.Has(effect.Same))
            {
                activeDrowning[who] = effect.Same;
                bodies.Give(who, effect);
            }
            else if (policy.Kind == AirConsequenceKind.Immediate)
            {
                harm.Hurt(who, Blow.Everything(policy.Cause));
            }
        }
    }

    /// <summary>
    /// Whether unseen time advance (rest, sleep, fast-forward) is refused for <paramref name="who"/>.
    /// Returns null when permitted, or a plain-words reason for the player when refused.
    /// </summary>
    public string? RefusesUnseen(ActorId who, Actor? actor = null)
    {
        bool under = IsSubmerged(who);
        if (under && actor is not null && !NeedsAir(who, actor)) under = false;
        if (rules.MayAdvanceUnseen is { } decide) return decide(who, under);
        return under ? AirRules.DefaultUnseenRefusal : null;
    }

    /// <summary>Gauge change rate to forward from <see cref="IBodyRules.Rate"/>.</summary>
    public double Rate(ActorId who, Actor actor, GaugeKind gauge)
    {
        if (gauge != rules.Air) return 0d;
        if (!NeedsAir(who, actor)) return RecoverRate(who, actor);
        return IsSubmerged(who) ? -DrainRate(who, actor) : RecoverRate(who, actor);
    }

    /// <summary>Mark-reached handler to forward from <see cref="IBodyRules.Reached"/>.</summary>
    public void Reached(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark, Bodies bodies, Harm harm)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(harm);
        if (gauge != rules.Air || mark != rules.Depleted) return;
        if (!IsSubmerged(who) || !NeedsAir(who, actor)) return;

        AirConsequence policy = Policy(who, actor);
        switch (policy.Kind)
        {
            case AirConsequenceKind.Gradual:
                EffectKind effect = policy.DrowningEffect ?? throw new InvalidOperationException("Gradual air consequence requires a DrowningEffect.");
                activeDrowning[who] = effect.Same;
                bodies.Give(who, effect);
                break;

            case AirConsequenceKind.Immediate:
                harm.Hurt(who, Blow.Everything(policy.Cause));
                break;
        }
    }

    /// <summary>Mark-recovered handler to forward from <see cref="IBodyRules.Recovered"/>.</summary>
    public void Recovered(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark, Bodies bodies)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        if (gauge != rules.Air || mark != rules.Depleted) return;
        EndGradual(who, actor, bodies);
    }

    /// <summary>
    /// Synchronises an already-depleted actor after the game switches consequence policies at runtime
    /// (for example toggling between gradual and immediate drowning in a developer menu without changing the mover).
    /// </summary>
    public void SyncPolicy(ActorId who, Actor actor, Bodies bodies, Harm harm)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(harm);
        if (!actor.TryGet(out Condition? condition) || !condition.Is(rules.Depleted))
        {
            EndGradual(who, actor, bodies);
            return;
        }
        if (!IsSubmerged(who) || !NeedsAir(who, actor))
        {
            EndGradual(who, actor, bodies);
            return;
        }
        AirConsequence policy = Policy(who, actor);
        if (policy.Kind != AirConsequenceKind.Gradual) EndGradual(who, actor, bodies);
        if (policy.Kind == AirConsequenceKind.Gradual && policy.DrowningEffect is EffectKind effect && !condition.Has(effect.Same))
        {
            activeDrowning[who] = effect.Same;
            bodies.Give(who, effect);
        }
        else if (policy.Kind == AirConsequenceKind.Immediate)
        {
            harm.Hurt(who, Blow.Everything(policy.Cause));
        }
    }

    /// <summary>
    /// Reads the actor's air supply, or null if the actor has no air track (such as a ghost).
    /// <see cref="AirRead.Showing"/> is true only while air is draining or recovering (not when dry and full).
    /// </summary>
    public AirRead? Read(ActorId who, Actor actor)
    {
        if (!actor.TryGet(out StatsComponent? numbers) || !numbers.TryGetTrack(rules.Air.Track, out Track? track))
            return null;
        double range = track.MaximumValue - track.Minimum;
        double share = range > 0d ? Math.Clamp((track.Current - track.Minimum) / range, 0d, 1d) : 1d;
        bool under = IsSubmerged(who) && NeedsAir(who, actor);
        bool depleted = actor.TryGet(out Condition? condition) && condition.Is(rules.Depleted);
        bool showing = under || depleted || track.Current < track.MaximumValue - 1e-6d;
        return new AirRead(track.Current, track.MaximumValue, share, under, depleted, showing);
    }

    /// <summary>Clears any submerged or drowning tracking for an actor (e.g. after teleport or scene reset).</summary>
    public void Clear(ActorId who)
    {
        submerged.Remove(who);
        activeDrowning.Remove(who);
    }

    /// <summary>Captures plain saveable airway state.</summary>
    public AirwayState Capture() => new(
        [.. submerged.Where(static pair => pair.Value).Select(static pair => pair.Key)],
        activeDrowning.Count == 0 ? null : [.. activeDrowning.Select(static pair => new DrowningOf(pair.Key, pair.Value))]);

    /// <summary>Restores saved airway state without refilling air or re-triggering drowning.</summary>
    public void Restore(AirwayState? saved)
    {
        submerged.Clear();
        activeDrowning.Clear();
        if (saved is null) return;
        foreach (ActorId who in saved.Submerged) submerged[who] = true;
        if (saved.ActiveDrowning is not null)
            // One from 0.1.113-dev comes without its effect. Its harm is kept with the body, and ends when that comes up for air.
            foreach (DrowningOf one in saved.ActiveDrowning)
                if (one.Effect is not null) activeDrowning[one.Who] = one.Effect;
    }

    private void EndGradual(ActorId who, Actor? actor, Bodies bodies)
    {
        if (activeDrowning.Remove(who, out string? applied))
            bodies.EndAll(who, effect => effect.Kind.Same == applied, Ending.CauseGone);
        if (actor is not null && Policy(who, actor).DrowningEffect is EffectKind current)
            bodies.EndAll(who, effect => effect.Kind.Same == current.Same, Ending.CauseGone);
        if (rules.Consequence.DrowningEffect is EffectKind fallback)
            bodies.EndAll(who, effect => effect.Kind.Same == fallback.Same, Ending.CauseGone);
    }

    private bool NeedsAir(ActorId who, Actor actor) => rules.NeedsAir?.Invoke(who, actor) ?? true;

    private double DrainRate(ActorId who, Actor actor)
    {
        double rate = rules.DrainRateOf?.Invoke(who, actor) ?? rules.DrainRate;
        return double.IsFinite(rate) && rate > 0d ? rate : 0d;
    }

    private double RecoverRate(ActorId who, Actor actor)
    {
        double rate = rules.RecoverRateOf?.Invoke(who, actor) ?? rules.RecoverRate;
        return double.IsFinite(rate) && rate > 0d ? rate : 0d;
    }

    private AirConsequence Policy(ActorId who, Actor actor) => rules.ConsequenceOf?.Invoke(who, actor) ?? rules.Consequence;
}
