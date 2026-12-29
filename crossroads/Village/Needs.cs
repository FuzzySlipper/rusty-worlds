using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Living;

namespace Crossroads.Village;

/// <summary>
/// What rises and falls in a body of the village, each from 0 to 1. The player has all of it. The guard has stamina and nobody
/// else does, so that a fight shows the difference. How fast the slow ones go is up to what the player does and to the sky
/// (<see cref="Hours.RateOf"/>).
/// </summary>
internal static class Needs
{
    /// <summary>Half empty, the player eats if they are awake and have anything.</summary>
    internal static readonly GaugeMark Peckish = new("peckish", .5, .51), Starving = new("starving", 0, .1);
    internal static readonly GaugeMark Soaked = new("wet", .3, .2), Cold = new("cold", .5, .25);

    /// <summary>Out of breath, nobody strikes or shoots until they have half of it back.</summary>
    internal static readonly GaugeMark Winded = new("out of breath", .1, .5), Weary = new("tired", .5, .25);

    internal static readonly GaugeKind Food = new("food", TrackId.Parse("food")) { Marks = [Peckish, Starving] };
    internal static readonly GaugeKind Wet = new("wet", TrackId.Parse("wetness")) { Empty = true, Marks = [Soaked] };

    /// <summary>Wet clothes chill, the wetter the faster, and dry ones warm up again. So it is looked at anew every ten minutes.</summary>
    internal static readonly GaugeKind Chill = new("chill", TrackId.Parse("chill")) { Empty = true, Every = 600, Marks = [Cold] };

    /// <summary>Attacks take it, and it comes back once they have let two seconds of play go by without one.</summary>
    internal static readonly GaugeKind Stamina = new("stamina", TrackId.Parse("stamina")) { Quiet = 2 * Village.Pace, Marks = [Winded] };

    /// <summary>Every kilometre adds the same, on foot and on the map, and only lying down takes it away.</summary>
    internal static readonly GaugeKind Tiredness = new("tiredness", TrackId.Parse("tiredness")) { Empty = true, Marks = [Weary] };

    internal static readonly GaugeKind[] All = [Food, Wet, Chill, Stamina, Tiredness];

    /// <summary>After so many kilometres they can be no more tired, and this is how fast an empty breath fills again, by the time of the clock.</summary>
    internal const double Far = 48, Breathes = 1 / (6 * Village.Pace);

    /// <summary>What an attack takes from whoever has stamina, as soon as they begin it.</summary>
    internal static double CostOf(Attack attack) => attack.Name == Village.HardSword.Name ? .32 : .18;

    /// <summary>Gives someone of this kind the numbers for whatever they have of it.</summary>
    internal static void AddTo(StatsComponent numbers, string kind)
    {
        foreach (GaugeKind each in All)
            if (kind == "player" || kind == "guard" && each == Stamina) numbers.AddTrack(each.Track, new Track(1));
    }
}
