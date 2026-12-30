namespace Crossroads.Battles;

/// <summary>How two companies fight just then.</summary>
internal enum Fight
{
    /// <summary>One of them fires, all at once.</summary>
    Volley,

    /// <summary>Man against man, for <see cref="Wear.Round"/> seconds. Both have their turn in it.</summary>
    Close,
}

/// <summary>What lies between two companies at that moment.</summary>
/// <param name="Fight">How they fight.</param>
/// <param name="Metres">How far they are from each other.</param>
/// <param name="Cover">What share of the shots something stops that the others stand behind, from 0 to 1. It helps them in close fighting too.</param>
/// <param name="Sight">How much whoever strikes can see of the others, from 0 in the thickest smoke to 1.</param>
/// <param name="Abreast">How many of each can fight at once, for the ground is only so wide.</param>
/// <param name="Ragged">What share of those who could fire don't do it in time, from 0 to 1: nobody leads them, or they are losing heart.</param>
internal readonly record struct Between(Fight Fight, float Metres = 0, float Cover = 0, float Sight = 1, int Abreast = int.MaxValue, float Ragged = 0);

/// <summary>Somebody of the other company whom it hits, and how badly.</summary>
internal readonly record struct Hit(int Number, Gone How);

/// <summary>
/// How two companies wear each other down while nobody looks. It only says who falls, and changes nothing. What it says depends on nothing but what it
/// is given and the battle's number, so it is the same whoever is asked first, however the time is cut and after loading a save.
/// </summary>
internal static class Wear
{
    /// <summary>How long a round of close fighting lasts, in seconds.</summary>
    internal const double Round = 3;

    /// <summary>
    /// How likely one of them brings somebody down in one round. Among ten against ten people who really fight, a dozen fall in the half minute in which it is at its worst
    /// (#13235), and that is this many for each and round. Since they have hearts, it still fits: where eight of each get at one another, whoever loses a clash has lost five and the other two or
    /// three, and so it is with ten single soldiers against ten.
    /// </summary>
    internal const float InClose = .055f;

    /// <summary>Who of the others falls in this company's turn.</summary>
    /// <param name="seed">The battle's number.</param>
    /// <param name="by">Whose turn it is, and who of them takes part.</param>
    /// <param name="on">Whom it is against, and who of them takes part. Nobody else can fall.</param>
    /// <param name="turn">How many turns this company has had before. A round that was cut counts as one.</param>
    /// <param name="into">Gets who falls. Nobody is in it twice.</param>
    /// <param name="share">How much of a round is fought, from 0 to 1. A volley is always whole.</param>
    /// <param name="wornBy">How worn those are who strike, from 0 for fresh to 1, and those who are struck at.</param>
    internal static void WhoFalls(ulong seed, (Company Company, IReadOnlyList<int> Who) by, (Company Company, IReadOnlyList<int> Who) on, in Between between, int turn, List<Hit> into,
        float share = 1, float wornBy = 0, float wornOn = 0)
    {
        into.Clear();
        if (on.Who.Count == 0) return;
        int strike = Math.Min(by.Who.Count, between.Abreast);
        if (between.Fight is Fight.Close) strike = Math.Min(strike, Math.Max(1, on.Who.Count) * 2);
        float once = Chance(between, wornBy, wornOn);
        if (between.Fight is Fight.Close) once = 1 - MathF.Pow(1 - once, Math.Clamp(share, 0, 1));
        ulong dice = Mix(seed ^ Mix(Of(by.Company.Name) + (ulong)(uint)turn));
        for (int i = 0; i < strike; i++)
        {
            if (Next(ref dice) >= once) continue;
            int whom = on.Who[Math.Min((int)(Next(ref dice) * on.Who.Count), on.Who.Count - 1)];
            float how = Next(ref dice);
            // Two who aim at the same one bring down one.
            if (!into.Exists(hit => hit.Number == whom)) into.Add(new(whom, how < .3f ? Gone.Dead : how < .6f ? Gone.BadlyHurt : Gone.LightlyHurt));
        }
    }

    /// <summary>How likely one of them brings somebody down in this turn.</summary>
    internal static float Chance(in Between between, float wornBy = 0, float wornOn = 0)
    {
        float once = between.Fight is Fight.Close
            ? InClose * (1 - .9f * Math.Clamp(between.Cover, 0, 1))
            // A musket hits a row well enough at thirty metres and hardly ever past two hundred.
            : .09f * MathF.Exp(-between.Metres / 55) * (1 - Math.Clamp(between.Cover, 0, 1)) * (.35f + .65f * Math.Clamp(between.Sight, 0, 1)) * (1 - Math.Clamp(between.Ragged, 0, 1));
        return Math.Clamp(once * (1 - .4f * Math.Clamp(wornBy, 0, 1)) * (1 + Math.Clamp(wornOn, 0, 1)), 0, 1);
    }

    private static float Next(ref ulong dice)
    {
        dice = Mix(dice);
        return (dice >> 40) / (float)(1 << 24);
    }

    /// <summary>Another number, far from what numbers close to this one become.</summary>
    internal static ulong Mix(ulong x)
    {
        unchecked
        {
            x += 0x9E3779B97F4A7C15;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EB;
            return x ^ (x >> 31);
        }
    }

    /// <summary>A number for a name, the same in every run.</summary>
    internal static ulong Of(string name)
    {
        ulong number = 14695981039346656037;
        foreach (char letter in name) number = unchecked((number ^ letter) * 1099511628211);
        return number;
    }
}
