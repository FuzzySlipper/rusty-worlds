using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Places;

/// <summary>
/// The squares of a land where one stretch of its ground is loaded. They are made with the ground, before anybody walks there, so
/// that crossing from one to the next makes nothing new, and they stay for as long as the ground does. A game has one of these for
/// each stretch that it loads, such as the ground around the player and that at the end of a journey.
/// </summary>
/// <param name="atlas">The game's places.</param>
/// <param name="land">The land, which is divided into squares.</param>
public sealed class LoadedSquares(Atlas atlas, Place land) : IDisposable
{
    private readonly Place land = atlas.Known(land).Squares > 0 ? land : throw new ArgumentException($"'{land}' isn't divided into squares.", nameof(land));
    private (int X, int Z) from, to = (-1, -1);

    /// <summary>The ground is loaded for so many metres around this spot now, and no longer where it was before.</summary>
    public void Around(in Spot middle, float reach)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(reach);
        if (atlas.GroundOf(middle.Place, out Vector3 lies) != land.Ground) throw new ArgumentException($"'{middle.Place}' is no part of the ground of '{land}'.", nameof(middle));
        Vector3 all = new(reach, 0, reach), corner = lies - land.Lies;
        ((int X, int Z) least, (int X, int Z) most) = (Inside.SquareOf(middle.Feet - all, corner, land.Squares), Inside.SquareOf(middle.Feet + all, corner, land.Squares));
        if (least == from && most == to) return;
        // The new ones first, so that those in both are never let go.
        Count(least, most, 1);
        Count(from, to, -1);
        (from, to) = (least, most);
    }

    /// <summary>The ground is let go. The squares go too, once nobody is there and the game has said nothing of them.</summary>
    public void Dispose()
    {
        Count(from, to, -1);
        (from, to) = (default, (-1, -1));
    }

    private void Count((int X, int Z) least, (int X, int Z) most, int by)
    {
        for (int x = least.X; x <= most.X; x++)
            for (int z = least.Z; z <= most.Z; z++) atlas.Square(land, (x, z)).Loaded += by;
    }
}
