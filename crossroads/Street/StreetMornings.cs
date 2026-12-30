using System.Numerics;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Crossroads.Street;

/// <summary>How far the clearing up has come.</summary>
/// <param name="Morning">The last morning on which it was begun.</param>
/// <param name="Left">What still lies there that morning, because the player was looking on.</param>
internal sealed record Clearing(double Morning, IReadOnlyList<string> Left);

/// <summary>
/// Each morning, before the shop opens, whoever keeps it puts into the box at the inn what they have bought and what lies about in the street, and what
/// has lain in there since the last time is taken away. Nothing goes before the player's eyes: that waits until they look elsewhere.
/// </summary>
internal sealed class StreetMornings(Street street, StreetTime time, Clearing? saved)
{
    private readonly List<string> left = [.. saved?.Left ?? []];
    private double morning = saved?.Morning ?? time.Morning(street.Played);
    private double? wakes;
    private int waited;

    /// <summary>Whether the player sleeps until the shop is open.</summary>
    internal bool Asleep => wakes is not null;
    internal void Sleep() => wakes = time.Morning(street.Played) + 1;

    /// <summary>What a save has of it: nothing when all is done for today.</summary>
    internal Clearing? Save() => left.Count == 0 && morning == time.Morning(street.Played) ? null : new(morning, [.. left]);

    internal void Step()
    {
        double now = time.Morning(street.Played);
        if (now > morning && street.Roster.TryGet(street.ShopKeeper, out _))
        {
            morning = now;
            Goes(StreetTales.Box, Party.Nobody, Portion.Everything, new(StreetTales.TakenAway));
            // As long as nobody has looked at the shelf nothing is decided there, and nobody has sold anything.
            foreach (Lot lot in street.Shelf.IsEmpty == false ? street.Shelf.Lots.Where(lot => lot.Unique is not null).ToArray() : []) Goes("shelf", StreetTales.Box, new(lot, 1), Cleared);
            left.Clear();
            left.AddRange(street.Things.Lying.Where(LiesAbout));
            waited = 0;
        }
        // Whether they look on is asked a few times in a second.
        if (left.Count > 0 && waited++ % 15 == 0)
            for (int i = left.Count - 1; i >= 0; i--)
            {
                if (street.Things.WhereIs(left[i]) is Spot at && LiesAbout(left[i]))
                {
                    if (!Asleep && street.PlayerSees(at.Feet)) continue;
                    Goes(left[i], StreetTales.Box, Portion.Everything, Cleared);
                }
                left.RemoveAt(i);
            }
        if (now >= wakes) wakes = null;
    }

    private Cause Cleared => new(StreetTales.Cleared, street.ShopKeeper);

    /// <summary>It is whoever's it was, wherever it lies.</summary>
    private void Goes(Party from, Party to, Portion what, Cause cause) => street.Contents.Do(new Deal(new Goes(from, to, what) { StaysTheirs = true, Cause = cause }), out _);

    private bool LiesAbout(string thing) => street.Things.WhereIs(thing) is { Feet: Vector3 at } && at.Z > StreetMap.WallZ && !StreetMap.Rooms.Any(room => room.Has(at));
}
