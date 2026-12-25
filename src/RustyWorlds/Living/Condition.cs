using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Living;

/// <summary>What is on someone's body as plain values, for a save.</summary>
/// <param name="Count">How many effects they have ever had, so that a new one's dice aren't those of one already at work.</param>
/// <param name="Effects">Those that are on them.</param>
public sealed record ConditionState(long Count, IReadOnlyList<EffectState> Effects);

/// <summary>
/// The part of an actor that holds what is on their body. Someone without it carries no effects. It is only read here:
/// <see cref="Bodies"/> gives, changes and ends them.
/// <para>The Engine has a list of effects too, which knows who may stack with whom but neither time nor a strength that
/// changes. Beside this one it would be a second list of the same.</para>
/// </summary>
public sealed class Condition
{
    private readonly List<Effect> effects = [];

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

    /// <summary>What to save, or null when nothing is on them.</summary>
    public ConditionState? Read() => effects.Count == 0 ? null : new(Count, [.. effects.Select(static effect => effect.Read())]);

    /// <summary>
    /// Gives an actor this part, as the game makes them, with what was saved. They need their numbers first, and their health
    /// afterwards, since an effect may have changed how much they can have.
    /// </summary>
    /// <param name="actor">Who is being made.</param>
    /// <param name="saved">What <see cref="Read"/> said, or null.</param>
    /// <param name="kinds">The game's kinds by name.</param>
    public static void Give(Actor actor, ConditionState? saved, Func<string, EffectKind> kinds)
    {
        Condition condition = new() { Count = saved?.Count ?? 0 };
        foreach (EffectState each in saved?.Effects ?? [])
        {
            Effect effect = Effect.Restored(each, kinds(each.Kind));
            condition.effects.Add(effect);
            if (effect.Begun && actor.TryGet(out StatsComponent? numbers)) effect.PutOn(numbers);
        }
        actor.Add(condition);
    }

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
internal readonly record struct Standing(Fate Fate, double Mends, double Health, double Most, double? Up);
