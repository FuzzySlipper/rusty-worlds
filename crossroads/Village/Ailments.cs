using RustyWorlds.Living;

namespace Crossroads.Village;

/// <summary>What can be on a body in the village. Worlds knows none of these, and one more is one more line here.</summary>
internal static class Ailments
{
    /// <summary>
    /// The venom of the wolves. It takes a point of health an hour for each of its strength, and no wound heals while it works.
    /// A second bite lasts its full time from then on.
    /// </summary>
    internal static readonly EffectKind Venom = new("venom") { Every = Hours.Hour, Takes = static (venom, _) => venom.Strength };

    /// <summary>Venom on somebody's weapon. It goes with the first wound they give, or dries up after a day.</summary>
    internal static readonly EffectKind Smeared = new("smeared") { Second = SecondDose.Nothing, WhenDown = Then.Ends };

    /// <summary>
    /// What raw venison brings: daylight takes a little health every quarter of an hour, unless there is a roof over them
    /// (<see cref="Village.MayHurt"/>). The night does nothing.
    /// </summary>
    internal static readonly EffectKind Pallor = new("pallor") { Every = Hours.Hour / 4, Takes = static (pallor, time) => VillageMap.Night(pallor.At(time)) ? 0 : pallor.Strength };

    /// <summary>What an empty stomach takes every hour, but never the last point, nor from someone who lies there beaten.</summary>
    internal static readonly EffectKind Hunger = new("hunger") { Every = Hours.Hour, Takes = static (hunger, _) => hunger.Strength, Leaves = 1, Second = SecondDose.Nothing, WhenDown = Then.Waits };

    /// <summary>The moment after getting up. It holds off blows (<see cref="Village.MayHurt"/>), and neither venom nor hunger nor daylight.</summary>
    internal static readonly EffectKind Spared = new("spared") { Second = SecondDose.Nothing, WhenDown = Then.Ends };

    /// <summary>The pallor lasts longer than a month in the cell, and that moment for five seconds of play.</summary>
    internal const double PallorLasts = 40 * VillageMap.Day, SparedFor = 5 * Village.Pace;

    /// <summary>A bite festers for some hours. What is in a dead wolf's gland is stronger, and enough for a deer.</summary>
    internal const double BiteLasts = 4 * Hours.Hour, GlandLasts = 24 * Hours.Hour, GlandIsWorth = 4;

    private static readonly EffectKind[] All = [Venom, Smeared, Pallor, Hunger, Spared];

    /// <summary>Whether it is one of these that hurts someone, and no blow.</summary>
    internal static bool Is(string cause)
    {
        foreach (EffectKind kind in All) if (kind.Name == cause) return true;
        return false;
    }

    internal static EffectKind Called(string name) => Array.Find(All, kind => kind.Name == name) ?? throw new ArgumentException($"There is no '{name}' in the village.", nameof(name));
}
