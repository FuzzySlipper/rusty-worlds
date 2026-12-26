namespace Crossroads.Ring;

/// <summary>Somebody's breath, which a guard costs.</summary>
/// <param name="Most">How much there is.</param>
/// <param name="Back">How much comes back in a second.</param>
/// <param name="Pause">How long after the last of it was spent it begins to come back, in seconds.</param>
/// <param name="Again">How much there has to be before a guard comes up again, once they were out of it. It is well above nothing, or the guard would flicker.</param>
internal readonly record struct BreathValues(float Most, float Back, float Pause, float Again);

/// <summary>
/// How a guard tires. It costs nothing at first, so that whoever raises it in time can go on for ever, and then more and more, up to its whole
/// cost. That goes for what holding it costs, and for what each blow costs that it stops.
/// </summary>
/// <param name="Grace">How long it stays fresh, in seconds.</param>
/// <param name="Grows">How long it then takes to its whole cost.</param>
/// <param name="Bends">How late most of that comes: 1 is evenly, and at 2 it begins gently and hurries towards the end.</param>
/// <param name="Rests">How many seconds of it are forgotten in each second that it is down. Were it fresh again at once, tapping would cost nothing for ever.</param>
/// <param name="Flat">It costs the whole from the first moment instead, for comparison.</param>
internal readonly record struct TiringValues(float Grace, float Grows, float Bends, float Rests, bool Flat)
{
    /// <summary>When it has come to its whole cost, in seconds that it was up.</summary>
    internal float Whole => Grace + Grows;

    /// <summary>What share of its whole cost it has after so many seconds, from 0, fresh, to 1.</summary>
    internal float After(float up) => Flat || up >= Whole ? 1 : up <= Grace ? 0 : MathF.Pow((up - Grace) / Grows, Bends);

    /// <summary>That share added up over all the time until then. By it a long step costs exactly as much as many short ones.</summary>
    internal float Until(float up) =>
        Flat ? up : up <= Grace ? 0 : up >= Whole ? Grows / (Bends + 1) + up - Whole : MathF.Pow((up - Grace) / Grows, Bends + 1) * Grows / (Bends + 1);
}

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

/// <summary>The breath of one who can guard, and how tired his guard is. You have the same as everybody else.</summary>
internal sealed class Breath
{
    private float spent, spared = 100, tiring;
    private bool wasUp;

    /// <summary>Whether they ran out of it, and have yet to get enough back for a guard.</summary>
    internal bool Out { get; private set; }

    /// <summary>How long the guard has been up since it was raised last, in seconds.</summary>
    internal float Up { get; private set; }

    internal float Left(BreathValues breath) => MathF.Max(0, breath.Most - spent);
    internal float Tired(TiringValues tires) => tires.After(tiring);

    /// <summary>How soon there is so much of it, in seconds, if nothing is spent.</summary>
    internal float Back(float to, BreathValues breath) => MathF.Max(0, breath.Pause - spared) + MathF.Max(0, to - Left(breath)) / MathF.Max(.001f, breath.Back);

    /// <summary>When a guard that is up ceases to be fresh, in seconds. From exactly then on it costs something.</summary>
    internal float FreshFor(TiringValues tires) => !tires.Flat && tires.Grace - tiring is > 1e-5f and float left ? left : float.PositiveInfinity;

    /// <summary>A piece of time passes.</summary>
    /// <param name="seconds">How long.</param>
    /// <param name="up">Whether the guard is up, or coming up.</param>
    /// <param name="holds">What holding it costs in a second at its whole cost.</param>
    /// <param name="breath">The values of the breath.</param>
    /// <param name="tires">And those of the guard.</param>
    /// <param name="outAt">For the comparison with Dagger, with how much left nobody guards, or null.</param>
    internal void Step(float seconds, bool up, float holds, BreathValues breath, TiringValues tires, float? outAt = null)
    {
        float cost = 0;
        if (up)
        {
            Up = wasUp ? Up + seconds : seconds;
            // A slider may have made the whole shorter since.
            float before = MathF.Min(tiring, tires.Whole);
            cost = holds * (tires.Until(before + seconds) - tires.Until(before));
            tiring = MathF.Min(before + seconds, tires.Whole);
        }
        else tiring = MathF.Max(0, tiring - tires.Rests * seconds);
        wasUp = up;
        // As long as it is fresh, breath goes on coming back.
        if (cost > 0 || up && tires.Flat) Spend(cost, breath);
        else if ((spared += seconds) >= breath.Pause) spent = MathF.Max(0, spent - breath.Back * seconds);
        if (outAt is float least) Out = Left(breath) <= least;
        else if (Out) Out = Left(breath) < breath.Again;
    }

    /// <summary>Something costs breath. What costs nothing doesn't keep it from coming back either.</summary>
    internal void Spend(float much, BreathValues breath)
    {
        (spent, spared) = (MathF.Min(breath.Most, spent + much), 0);
        if (spent >= breath.Most - Last) Out = true;
    }

    /// <summary>Whether the guard is still in the time in which it costs nothing, also where a comparison has it cost the whole from the start.</summary>
    internal bool Fresh(in TiringValues tires) => tiring <= tires.Grace + 1e-5f;

    /// <summary>Whether something that costs so much would take the last of it.</summary>
    internal bool WouldEmpty(float cost, in BreathValues breath) => cost > 0 && Left(breath) - cost <= Last;

    /// <summary>The guard pays for a blow. One that breaks takes all the breath there is, and one that doesn't always leaves a little.</summary>
    internal void Pays(float cost, bool breaks, in BreathValues breath)
    {
        if (breaks) Spend(breath.Most, breath);
        else if (cost > 0) Spend(MathF.Min(cost, MathF.Max(0, Left(breath) - 2 * Last)), breath);
    }

    private const float Last = 1e-4f;

    internal string Everything => $"{spent:R} {MathF.Min(spared, 100):R} {tiring:R} {Up:R} {Out}";
}
