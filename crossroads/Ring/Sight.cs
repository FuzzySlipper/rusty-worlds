using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>What your arm is at, as somebody across from you sees it.</summary>
internal enum YourArm { Still, Back, BackHard, ComesBack }

/// <summary>What your feet are at.</summary>
internal enum YourFeet { Still, ComeNearer, GoBack, GoRound }

/// <summary>What your body shows. Which keys you hold is nowhere in it.</summary>
/// <param name="Guards">Whether your guard is up or on its way there.</param>
/// <param name="Arm">What your arm is at.</param>
/// <param name="Feet">Where you are going.</param>
/// <param name="Away">Whether you are turned away from him.</param>
/// <param name="Casts">Whether you gather a spell or keep one up.</param>
internal readonly record struct YourBody(bool Guards, YourArm Arm, YourFeet Feet, bool Away, bool Casts);

/// <summary>
/// What an enemy has seen of you so far. Everything that changes about you he sees only when it has been so for as long as his kind needs, and whatever is over sooner he never saw.
/// While he can't see you, nothing changes in it.
/// </summary>
internal sealed class Sight
{
    // For each of the five, since when it has been other than he knows, in seconds, and what it is.
    private YourBody now;
    private double guards, arm, feet, away, casts;

    /// <summary>What he knows.</summary>
    internal YourBody Seen { get; private set; }

    /// <summary>In how long he will have seen the next of it, if it stays so.</summary>
    internal float Until(float needs)
    {
        double most = double.NegativeInfinity;
        if (now.Guards != Seen.Guards) most = Math.Max(most, guards);
        if (now.Arm != Seen.Arm) most = Math.Max(most, arm);
        if (now.Feet != Seen.Feet) most = Math.Max(most, feet);
        if (now.Away != Seen.Away) most = Math.Max(most, away);
        if (now.Casts != Seen.Casts) most = Math.Max(most, casts);
        return (float)Math.Max(0, needs - most);
    }

    /// <summary>Time goes by while he looks at you. Returns whether he has seen something new.</summary>
    /// <param name="shows">What your body shows now.</param>
    /// <param name="needs">How long he needs to see something, in seconds.</param>
    internal bool Looks(in YourBody shows, float seconds, float needs)
    {
        guards = shows.Guards == now.Guards ? guards + seconds : 0;
        arm = shows.Arm == now.Arm ? arm + seconds : 0;
        feet = shows.Feet == now.Feet ? feet + seconds : 0;
        away = shows.Away == now.Away ? away + seconds : 0;
        casts = shows.Casts == now.Casts ? casts + seconds : 0;
        now = shows;
        double due = needs - 1e-6;
        YourBody seen = new(guards >= due ? now.Guards : Seen.Guards, arm >= due ? now.Arm : Seen.Arm, feet >= due ? now.Feet : Seen.Feet, away >= due ? now.Away : Seen.Away, casts >= due ? now.Casts : Seen.Casts);
        if (seen == Seen) return false;
        Seen = seen;
        return true;
    }

    internal SightSave Save() => new(now, Seen, guards, arm, feet, away, casts);
    internal void Restore(SightSave saved) => (now, Seen, guards, arm, feet, away, casts) = (saved.Now, saved.Seen, saved.Guards, saved.Arm, saved.Feet, saved.Away, saved.Casts);
}

/// <summary>What a save keeps of what one enemy has seen.</summary>
internal sealed record SightSave(YourBody Now, YourBody Seen, double Guards, double Arm, double Feet, double Away, double Casts);
