using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Living;

/// <summary>What is on someone's body as plain values, for a save.</summary>
/// <param name="Count">How many effects they have ever had, so that a new one's dice aren't those of one already at work.</param>
/// <param name="Effects">Those that are on them.</param>
/// <param name="Gauges">What isn't as it is when all is well.</param>
public sealed record ConditionState(long Count, IReadOnlyList<EffectState> Effects, IReadOnlyList<GaugeState>? Gauges = null);

/// <summary>
/// The part of an actor that holds what is on their body, and what a body has that rises and falls. Someone without it carries
/// no effects and doesn't tire or hunger. It is only read here: <see cref="Bodies"/> changes it.
/// <para>The Engine has a list of effects too, which knows who may stack with whom but neither time nor a strength that
/// changes. Beside this one it would be a second list of the same.</para>
/// </summary>
public sealed class Condition
{
    private readonly List<Effect> effects = [];
    private Gauge[] gauges = [];

    /// <summary>Everything on them, in the order it came.</summary>
    public ReadOnlySpan<Effect> Effects => CollectionsMarshal.AsSpan(effects);

    /// <summary>The first effect that counts as this one, or null.</summary>
    public Effect? Find(string same)
    {
        foreach (Effect effect in effects) if (effect.Kind.Same == same) return effect;
        return null;
    }

    /// <summary>Whether an effect that counts as this one is at work. One that is still to begin isn't.</summary>
    public bool Has(string same)
    {
        foreach (Effect effect in effects) if (effect.Begun && effect.Kind.Same == same) return true;
        return false;
    }

    /// <summary>Every gauge they have.</summary>
    public ReadOnlySpan<Gauge> Gauges => gauges;

    /// <summary>What there is to know about a gauge of theirs, or null when they don't have it.</summary>
    public Gauge? Of(GaugeKind kind)
    {
        foreach (Gauge gauge in gauges) if (gauge.Kind == kind) return gauge;
        return null;
    }

    /// <summary>Whether they have reached this mark, on whichever gauge it is, and haven't got better since.</summary>
    public bool Is(GaugeMark mark)
    {
        foreach (Gauge gauge in gauges) if (gauge.Is(mark)) return true;
        return false;
    }

    /// <summary>What to save of someone's body, or null when nothing is on them and all is well. It has the amounts of their gauges, and not their health.</summary>
    public static ConditionState? Read(Actor actor)
    {
        if (!actor.TryGet(out Condition? condition)) return null;
        List<GaugeState> amounts = [];
        foreach (Gauge gauge in condition.gauges)
            if (TrackOf(actor, gauge.Kind) is Track track && gauge.Read(track) is GaugeState state) amounts.Add(state);
        return condition.effects.Count == 0 && amounts.Count == 0 ? null
            : new(condition.Count, [.. condition.effects.Select(static effect => effect.Read())], amounts.Count == 0 ? null : amounts);
    }

    /// <summary>
    /// Gives an actor this part, as the game makes them, with what was saved. They need their numbers first, and their health
    /// afterwards, since an effect may have changed how much they can have.
    /// </summary>
    /// <param name="actor">Who is being made.</param>
    /// <param name="saved">What <see cref="Read"/> said, or null.</param>
    /// <param name="kinds">The game's kinds of effects by name.</param>
    /// <param name="has">Every gauge that there is in the game. They have those whose track is among their numbers.</param>
    public static void Give(Actor actor, ConditionState? saved, Func<string, EffectKind> kinds, IReadOnlyList<GaugeKind>? has = null)
    {
        Condition condition = new() { Count = saved?.Count ?? 0 };
        foreach (EffectState each in saved?.Effects ?? [])
        {
            Effect effect = Effect.Restored(each, kinds(each.Kind));
            condition.effects.Add(effect);
            if (effect.Begun && actor.TryGet(out StatsComponent? numbers)) effect.PutOn(numbers);
        }
        condition.Kinds = has ?? [];
        condition.gauges = [.. condition.Kinds.Where(kind => TrackOf(actor, kind) is not null).Select(kind => Gauge.Restored(saved?.Gauges?.FirstOrDefault(each => each.Kind == kind.Name), kind))];
        foreach (Gauge gauge in condition.gauges)
        {
            Track track = TrackOf(actor, gauge.Kind)!;
            double amount = saved?.Gauges?.FirstOrDefault(each => each.Kind == gauge.Kind.Name)?.Amount ?? gauge.Fresh(track);
            track.SetCurrent(Math.Clamp(amount, track.Minimum, track.MaximumValue));
        }
        actor.Add(condition);
    }

    internal static Track? TrackOf(Actor actor, GaugeKind kind) => actor.TryGet(out StatsComponent? numbers) && numbers.TryGetTrack(kind.Track, out Track? track) ? track : null;

    /// <summary>
    /// They have other numbers now, and so they have the gauges whose tracks are among those. What was known of one that stays is
    /// still true, unless all is to be fresh.
    /// </summary>
    internal void Fit(Actor actor, bool fresh) =>
        gauges = [.. Kinds.Where(kind => TrackOf(actor, kind) is not null).Select(kind => !fresh && Of(kind) is Gauge had ? had : new Gauge(kind))];

    /// <summary>Every kind of gauge that there is in the game.</summary>
    internal IReadOnlyList<GaugeKind> Kinds { get; private set; } = [];

    internal List<Effect> List => effects;
    internal long Count { get; set; }

    /// <summary>The time up to which this body has been worked out, if it has been since it was made.</summary>
    internal double? Reached { get; set; }

    /// <summary>When the clock has to stop for them next, and what that was reckoned from.</summary>
    internal double Next { get; set; }
    internal Standing? Reckoned { get; set; }

    /// <summary>Whether each harm that was met on the way there may touch them, as the game said then.</summary>
    internal List<(Effect Effect, double Harm, bool May)> Answers { get; } = [];
    internal bool Working { get; set; }
}

/// <summary>How someone stands at a moment, as far as it decides what becomes of them.</summary>
/// <param name="Fate">Whether they are up or down.</param>
/// <param name="Mends">How fast their wounds heal.</param>
/// <param name="Health">What health they have.</param>
/// <param name="Most">The most they can have.</param>
/// <param name="Up">With how much they get up, when they are down and healing.</param>
/// <param name="Away">Whether they are away from the player (so effects with <see cref="EffectKind.WhenAway"/> rules apply).</param>
internal readonly record struct Standing(Fate Fate, double Mends, double Health, double Most, double? Up, bool Away = false);
