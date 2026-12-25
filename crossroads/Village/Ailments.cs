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

    /// <summary>A bite festers for some hours. What is in a dead wolf's gland is stronger, and enough for a deer.</summary>
    internal const double BiteLasts = 4 * Hours.Hour, GlandLasts = 24 * Hours.Hour, GlandIsWorth = 4;

    private static readonly EffectKind[] All = [Venom, Smeared];

    internal static EffectKind Called(string name) => Array.Find(All, kind => kind.Name == name) ?? throw new ArgumentException($"There is no '{name}' in the village.", nameof(name));
}
