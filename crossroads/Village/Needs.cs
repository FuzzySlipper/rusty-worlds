using Rusty.Engine.Mechanics;
using RustyWorlds.Living;

namespace Crossroads.Village;

/// <summary>
/// What rises and falls in a body of the village, each from 0 to 1. Only the player has these: they get hungry, wet and cold,
/// and nobody else is followed so closely here. How fast it goes is up to what they do and to the sky (<see cref="Hours.RateOf"/>).
/// </summary>
internal static class Needs
{
    /// <summary>Half empty, the player eats if they are awake and have anything.</summary>
    internal static readonly GaugeMark Peckish = new("peckish", .5, .51), Starving = new("starving", 0, .1);
    internal static readonly GaugeMark Soaked = new("wet", .3, .2), Cold = new("cold", .5, .25);

    internal static readonly GaugeKind Food = new("food", TrackId.Parse("food")) { Marks = [Peckish, Starving] };
    internal static readonly GaugeKind Wet = new("wet", TrackId.Parse("wetness")) { Empty = true, Marks = [Soaked] };

    /// <summary>Wet clothes chill, the wetter the faster, and dry ones warm up again. So it is looked at anew every ten minutes.</summary>
    internal static readonly GaugeKind Chill = new("chill", TrackId.Parse("chill")) { Empty = true, Every = 600, Marks = [Cold] };

    internal static readonly GaugeKind[] All = [Food, Wet, Chill];

    /// <summary>Gives someone of this kind the numbers for whatever they have of it.</summary>
    internal static void AddTo(StatsComponent numbers, string kind)
    {
        if (kind == "player") foreach (GaugeKind each in All) numbers.AddTrack(each.Track, new Track(1));
    }
}
