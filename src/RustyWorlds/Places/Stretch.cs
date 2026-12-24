using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;

namespace RustyWorlds.Places;

/// <summary>
/// A stretch of ground that is loaded, or being loaded, with everything the game made for it. <see cref="Grounds.Load"/> begins
/// one, and letting it go lets go of the rest.
/// <para>Loaded isn't shown. A game draws the ground the player is on (<see cref="Atlas.Together"/>), so the land they left for a
/// ruin can be hidden and kept, and is there again at once.</para>
/// </summary>
public sealed class Stretch : IDisposable
{
    private readonly Atlas atlas;
    private readonly Grounds grounds;
    private (double West, double East, double North, double South)? only;
    // The squares it lies in, if the land is divided into them.
    private (int X, int Z) from, to = (-1, -1);
    private bool gone;

    internal Stretch(Atlas atlas, Grounds grounds, Place ground)
    {
        (this.atlas, this.grounds, Ground) = (atlas, grounds, ground);
        Belongings = grounds.Furnish();
    }

    /// <summary>The land, or the place apart, that it is a stretch of.</summary>
    public Place Ground { get; }

    /// <summary>
    /// Whether you could stand anywhere on it. The game says so once the Engine has all of it. Whoever is to come waits until then,
    /// and whether anyone there is awake is decided for each of them.
    /// </summary>
    public bool Ready { get; set; }

    /// <summary>What the game made for this stretch, and what goes with it.</summary>
    public Belongings Belongings { get; }

    /// <summary>
    /// Only the ground for so many metres around this spot is loaded, and no longer any other, as for a window that follows the
    /// player over a land. If the land is divided into squares, those are made now, before anybody walks there, so that crossing
    /// from one to the next makes nothing new, and they stay for as long as the ground does.
    /// </summary>
    public void Around(in Spot middle, float reach)
    {
        ObjectDisposedException.ThrowIf(gone, this);
        ArgumentOutOfRangeException.ThrowIfNegative(reach);
        if (atlas.GroundOf(middle.Place, out Vector3 lies) != Ground) throw new ArgumentException($"'{middle.Place}' is no part of the ground of '{Ground}'.", nameof(middle));
        (double x, double z) = ((double)middle.Feet.X + lies.X, (double)middle.Feet.Z + lies.Z);
        only = (x - reach, x + reach, z - reach, z + reach);
        if (Ground.Squares == 0) return;
        Vector3 all = new(reach, 0, reach);
        ((int X, int Z) least, (int X, int Z) most) = (Inside.SquareOf(middle.Feet - all, lies, Ground.Squares), Inside.SquareOf(middle.Feet + all, lies, Ground.Squares));
        if (least == from && most == to) return;
        // The new ones first, so that those in both are never let go.
        Count(least, most, 1);
        Count(from, to, -1);
        (from, to) = (least, most);
    }

    /// <summary>
    /// Lets the ground go with everyone who stands on it and on no other that is loaded, and with every thing there: they leave now,
    /// and are written down where they stood. It is said between two steps, as when a crossing has ended (<see cref="IGetsReady.Arrived"/>).
    /// </summary>
    /// <param name="roster">Everybody who is here.</param>
    /// <param name="things">Everything that is here, in a game that has things to use.</param>
    public void LetGo(Roster roster, Things? things = null)
    {
        ArgumentNullException.ThrowIfNull(roster);
        if (gone) return;
        roster.LeaveNow(spot => grounds.OnlyOn(this, spot));
        things?.LeaveNow(spot => grounds.OnlyOn(this, spot));
        Dispose();
    }

    /// <summary>
    /// Lets the ground go, and everything the game made for it. Whoever and whatever is still there has to have left
    /// (<see cref="LetGo"/>, <see cref="Roster.LeaveAll"/>, <see cref="Things.LeaveAll"/>). Its squares go too, once nobody is there and the game has said nothing of them.
    /// </summary>
    public void Dispose()
    {
        if (gone) return;
        // If one of those can't be let go, whoever asked is told, and can ask again for the rest.
        Belongings.Dispose();
        gone = true;
        Count(from, to, -1);
        (from, to) = (default, (-1, -1));
        grounds.LetGo(this);
    }

    /// <summary>Whether a point is on it, given from where a place lies on the same ground.</summary>
    internal bool Covers(Vector3 feet, Vector3 lies)
    {
        if (only is not var (west, east, north, south)) return true;
        (double x, double z) = ((double)feet.X + lies.X, (double)feet.Z + lies.Z);
        return x >= west && x <= east && z >= north && z <= south;
    }

    private void Count((int X, int Z) least, (int X, int Z) most, int by)
    {
        for (int x = least.X; x <= most.X; x++)
            for (int z = least.Z; z <= most.Z; z++) atlas.Square(Ground, (x, z)).Loaded += by;
    }
}

/// <summary>
/// Everything the game made in one loaded place: its lights, water and furnishings, and what a grid of paths needs. Its numbers are
/// nobody else's, so that one cave's lamp never replaces another's, and all of it goes together.
/// </summary>
public sealed class Belongings : IDisposable
{
    private readonly ulong block;
    private readonly Stack<IDisposable> kept = [];

    internal Belongings(uint block) => this.block = (ulong)block << 32;

    /// <summary>
    /// The number to give the Engine for something here that the game counts by itself in every place: the first lamp is 1 in each
    /// cave, and each gets another number. It holds for as long as this does, and is for no save.
    /// </summary>
    public ulong Number(uint own) => block | own;

    /// <summary>This goes when the place does. What was made last goes first.</summary>
    public T Keep<T>(T what) where T : IDisposable
    {
        ArgumentNullException.ThrowIfNull(what);
        kept.Push(what);
        return what;
    }

    public void Dispose()
    {
        while (kept.TryPop(out IDisposable? what)) what.Dispose();
    }
}
