using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;

namespace Crossroads.Parish;

/// <summary>
/// When a place begins anew. The heath remembers what the player did there for three days, each square of it by itself, and the
/// ruin for a month (<see cref="ParishMap.Remembers"/>). It is looked at when the ground comes again: nobody notices any earlier,
/// and what is still here can't be forgotten. Nor can what was here in a saved game when it is loaded.
/// </summary>
/// <param name="atlas">The parish's places.</param>
/// <param name="things">What has changed in them.</param>
/// <param name="now">The parish's own time, in seconds.</param>
/// <param name="left">When the player was last in a place, from a saved game.</param>
internal sealed class ParishMemory(Atlas atlas, Things things, Func<double> now, IReadOnlyDictionary<string, double>? left)
{
    internal const double Day = 24 * 3600;

    private readonly Dictionary<string, double> left = new(left ?? new Dictionary<string, double>());

    /// <summary>What a game forgets with a place besides its things. Here that is what the player knows of it.</summary>
    internal Action<string>? Also { get; set; }

    /// <summary>
    /// The piece that the player was on in a saved game. It comes first of all, and wasn't away. Without this they could stay in the
    /// ruin for a month, and a reload would take that for a month of absence.
    /// </summary>
    internal Part? NeverLeft { get; set; }

    /// <summary>The player has left a place.</summary>
    internal void Left(Place place) => left[place.Name] = now();

    /// <summary>A piece of ground is there again, and nothing stands on it yet.</summary>
    internal void Comes(Part part)
    {
        (Part? same, NeverLeft) = (NeverLeft, null);
        if (part == same) return;
        foreach (string place in things.Remembered.ToArray())
        {
            Spot at = new(place, default);
            if (ParishMap.PartOf(atlas, at) != part || atlas.Ask(ParishMap.Remembers, at) is not double days) continue;
            // They may have thrown something into a square where they never were. Its time begins now.
            if (left.TryAdd(place, now()) || now() - left[place] < days * Day) continue;
            things.Forget(place);
            Also?.Invoke(place);
            left.Remove(place);
        }
    }

    /// <summary>For a save: when they were last in those places that have anything to remember. There is no end to the rest.</summary>
    internal IReadOnlyDictionary<string, double> Read()
    {
        HashSet<string> changed = [.. things.Remembered];
        return left.Where(one => changed.Contains(one.Key)).ToDictionary();
    }
}
