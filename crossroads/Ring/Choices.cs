using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>What has happened that an enemy chooses after.</summary>
internal enum After
{
    /// <summary>He is over with a blow or a spell, or has got up, and his wait begins.</summary>
    ADeed,

    /// <summary>You have begun a blow that could reach him.</summary>
    YourBlow,

    /// <summary>He has waited long enough and faces you, and may begin.</summary>
    HisWait,

    /// <summary>A spell of yours comes at him.</summary>
    YourSpell,
}

/// <summary>What an enemy in the ring goes by when he chooses.</summary>
/// <param name="He">Who he is, with his values as the sliders have them.</param>
/// <param name="After">What has happened.</param>
/// <param name="Only">The one kind of blow that they strike here, or null for all they can.</param>
internal readonly record struct Situation(FoeValues He, After After, Blow? Only);

/// <summary>One thing an enemy in the ring can do.</summary>
/// <param name="Blow">Which blow it is, or null.</param>
/// <param name="Spell">Which spell it is, or null.</param>
internal sealed record Deed(string Name, Weighs<Situation> Weighs, Blow? Blow = null, string? Spell = null) : Choice<Situation>(Name, Weighs);

/// <summary>
/// What the enemies in the ring choose from. Here it goes by the dice alone, as often as the sliders say, and nothing that you do has any weight. All blows are worth the same.
/// </summary>
internal static class ByTheDice
{
    internal const string Guard = "raise the guard", Wait = "keep the distance", Shield = "raise the shield";

    /// <summary>He takes whatever the dice say, and looks only when something has happened.</summary>
    internal static readonly ChooserValues Values = new() { Nearly = 0, Every = float.PositiveInfinity, Answers = 0 };

    private const string SoOften = "he does so in that share of the times";
    private static readonly Worth OnlyBeforeABlow = Worth.Cannot("his wait isn't over"), OnlyInAWait = Worth.Cannot("his wait is over"), NotAgainstABlow = Worth.Cannot("it stops no blow");

    private static readonly Dictionary<string, Deed[]> all = Kind.All.Values.ToDictionary(kind => kind.Name, kind => Of(kind).ToArray());
    private static readonly Deed[] leftHand = [new(Casting.Bolt, static (in Situation now) => now.After == After.HisWait ? Worth.Of(1, "it is all this hand does") : OnlyBeforeABlow, Spell: Casting.Bolt), TheShield, Waits];

    /// <summary>What somebody of that kind can do, and what the left hand of one who has a spell in it can.</summary>
    internal static Deed[] For(Kind kind) => all[kind.Name];
    internal static Deed[] LeftHand => leftHand;

    private static IEnumerable<Deed> Of(Kind kind)
    {
        foreach (Blow blow in kind.Blows)
            yield return new(blow switch { Blow.Bite => "bite", Blow.Shot => "shoot", Blow.Thrust => "thrust", _ => $"strike {Words.Of(blow).Says.ToLowerInvariant()}" },
                (in Situation now) => now.After != After.HisWait ? OnlyBeforeABlow : now.Only is Blow only && only != blow ? Worth.Cannot("he is held to another blow") : Worth.Of(1, "one blow is as good as another"), blow);
        if (kind.Casts)
        {
            yield return Casts(Casting.Fireball, static he => he.LongOften);
            // Never more than is left of all the times, and the bolt is the rest.
            yield return Casts(Casting.Beam, static he => MathF.Min(he.BeamOften, 1 - he.LongOften));
            yield return Casts(Casting.Bolt, static he => 1 - MathF.Min(1, he.LongOften + he.BeamOften));
            yield return TheShield;
        }
        if (kind.Guards)
            yield return new(Guard, static (in Situation now) => now.After switch
            {
                After.ADeed => Worth.Of(now.He.Guard.Often, SoOften),
                After.YourBlow => Worth.Of(now.He.Guard.Against, SoOften),
                _ => OnlyInAWait,
            });
        yield return Waits;
    }

    private static Deed Casts(string spell, Func<FoeValues, float> often) => new($"cast the {spell}", (in Situation now) => now.After == After.HisWait ? Worth.Of(often(now.He), SoOften) : OnlyBeforeABlow, Spell: spell);

    private static Deed TheShield => new(Shield, static (in Situation now) => now.After == After.YourSpell ? Worth.Of(now.He.ShieldOften, SoOften) : NotAgainstABlow, Spell: Casting.Shield);

    // The rest of the times.
    private static Deed Waits => new(Wait, static (in Situation now) => now.After switch
    {
        After.ADeed => Worth.Of(now.He.Kind.Guards ? 1 - now.He.Guard.Often : 1, "that is the rest of the times"),
        After.YourBlow => Worth.Of(1 - now.He.Guard.Against, "that is the rest of the times"),
        After.YourSpell => Worth.Of(1 - now.He.ShieldOften, "that is the rest of the times"),
        _ => OnlyInAWait,
    });
}
