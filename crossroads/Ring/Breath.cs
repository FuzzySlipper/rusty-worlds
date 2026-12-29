namespace Crossroads.Ring;

/// <summary>Somebody's breath, which a guard costs.</summary>
/// <param name="Most">How much there is.</param>
/// <param name="Back">How much comes back in a second.</param>
/// <param name="Pause">How long after the last of it was spent it begins to come back, in seconds.</param>
internal readonly record struct BreathValues(float Most, float Back, float Pause);

/// <summary>A blow that a guard stopped, for whoever makes something of that: a parry, a stagger or an answer, with a window of their own.</summary>
/// <param name="By">Whose blow it was: the number of an enemy, or 0 for yours.</param>
/// <param name="At">And who stopped it.</param>
/// <param name="Tired">What share of its whole cost the guard had come to, from 0, fresh, to 1.</param>
/// <param name="Up">How long it had been up since it was raised, in seconds.</param>
/// <param name="Cost">What it cost, in breath.</param>
/// <param name="Broke">Whether that was the last of it.</param>
/// <param name="Opens">How long whoever struck is open for it, because the weapon was turned aside, in seconds, or 0.</param>
internal readonly record struct Stopped(int By, int At, Blow Blow, bool Hard, float Tired, float Up, float Cost, bool Broke, float Opens)
{
    /// <summary>What it cost, as the end of a sentence.</summary>
    internal string Says => Tired <= 0 ? " fresh, for nothing" : Cost <= 0 ? "" : Cost < .5f ? ", for next to nothing" : $", for {Cost:0} breath";
}

/// <summary>The breath of one who can guard. It is the ring's own, and Worlds' guard only says what it costs. You have the same as everybody else.</summary>
internal sealed class Breath
{
    private float spent, spared = 100;

    internal float Left(BreathValues breath) => MathF.Max(0, breath.Most - spent);

    /// <summary>How soon there is so much of it, in seconds, if nothing is spent.</summary>
    internal float Back(float to, BreathValues breath) => MathF.Max(0, breath.Pause - spared) + MathF.Max(0, to - Left(breath)) / MathF.Max(.001f, breath.Back);

    /// <summary>A piece of time in which nothing costs any.</summary>
    internal void Rests(float seconds, BreathValues breath)
    {
        if ((spared += seconds) >= breath.Pause) spent = MathF.Max(0, spent - breath.Back * seconds);
    }

    /// <summary>Something costs breath. It takes a while from then until it begins to come back.</summary>
    internal void Spend(float much, BreathValues breath) => (spent, spared) = (much >= Left(breath) ? breath.Most : spent + much, 0);

    internal BreathSave Save() => new(spent, spared);
    internal void Restore(BreathSave saved) => (spent, spared) = (saved.Spent, saved.Spared);

    internal string Everything => $"{spent:R} {MathF.Min(spared, 100):R}";
}

/// <summary>What a save keeps of somebody's breath.</summary>
internal readonly record struct BreathSave(float Spent, float Spared);
