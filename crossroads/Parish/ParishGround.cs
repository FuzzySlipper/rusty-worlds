using System.Numerics;
using Crossroads.Scenes;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Crossroads.Parish;

/// <summary>
/// Which pieces of the parish are loaded, and what goes with each: its boxes, the ways about it and what there is to use. A piece is loaded
/// once, however many need it, and goes when nobody does.
/// </summary>
/// <param name="comes">Told of a piece that is there, before anybody stands on it.</param>
/// <param name="things">What there is to use. Whatever stands on a piece goes with it.</param>
/// <param name="shut">The doors that are shut, which are in everybody's way.</param>
internal sealed class ParishGround(BoxWorld world, Grounds grounds, Atlas atlas, WalkGround walk, Action<Part> comes, Func<Things> things, ShutDoors shut)
{
    private readonly List<Piece> pieces = [];

    // The piece on the other side of the door they came through last. It stays, so that whatever goes on there does go on.
    private Piece? behind;

    /// <summary>The piece that the player is on, or null before they are on any.</summary>
    internal Piece? Here { get; private set; }

    /// <summary>In how many updates a piece is loaded: half a second's worth, as if it came from a disk.</summary>
    internal int LoadsIn { get; set; } = 30;

    /// <summary>The ways about every piece that is there.</summary>
    internal IEnumerable<(Wayfinder, WalkGrid)> Ways => pieces.Where(piece => piece.Stretch.Ready).Select(piece => (piece.Ways, piece.Grid));

    /// <summary>Begins to load a piece, if it isn't loaded or loading already. Whoever needed it lets it go again.</summary>
    internal Piece Need(Part part)
    {
        Piece? piece = pieces.Find(one => one.Part == part);
        if (piece is null)
        {
            Stretch stretch = grounds.Load(atlas[part.Zero.Place], world.Session);
            stretch.Around(part.Zero with { Feet = part.Zero.Feet + part.Middle }, part.Reach);
            WalkGrid grid = world.WaysOf(part.Id, shut);
            // Every piece has ways of its own, and they go with it.
            pieces.Add(piece = new Piece(part, stretch, grid, new Wayfinder(walk, new WalkRules { Footing = new Footing(walk, [grid], new(6, 1), within: 1, againAfter: 600) })) { Left = LoadsIn });
        }
        piece.Needed++;
        return piece;
    }

    /// <summary>Loads a little more of a piece, and says whether all of it is there now.</summary>
    internal bool GoOn(Piece piece)
    {
        if (piece.Stretch.Ready) return true;
        piece.Left--;
        Vector3 zero = Zero(piece.Part);
        // First what is solid, and then the ways between that.
        if (piece.Left <= LoadsIn / 2) piece.Boxes ??= world.Add(piece.Part.Boxes, zero);
        if (piece.Left > 0) return false;
        piece.Grid.Derive(zero + piece.Part.Least, zero + piece.Part.Most);
        piece.Stretch.Ready = true;
        comes(piece.Part);
        return true;
    }

    /// <summary>The player is on this piece now, which was loaded for them, and no longer on the one before.</summary>
    /// <param name="throughDoor">Whether they came through a door. Then the piece before stays for as long as they are behind it.</param>
    internal void Stand(Piece piece, Roster roster, bool throughDoor = false)
    {
        (Piece? before, Piece? last) = (Here, behind);
        (Here, behind) = (piece, throughDoor ? before : null);
        if (last is not null) LetGo(last, roster);
        if (before is not null && !throughDoor) LetGo(before, roster);
    }

    /// <summary>So much time goes by that nothing goes on behind the door any more.</summary>
    internal void LeaveBehind(Roster roster)
    {
        (Piece? last, behind) = (behind, null);
        if (last is not null) LetGo(last, roster);
    }

    /// <summary>Before anybody walks: a door that was opened or shut since the last step opens or shuts the way through it.</summary>
    internal void Step()
    {
        foreach (Piece piece in pieces) if (piece.Stretch.Ready) piece.Grid.Update();
    }

    /// <summary>The piece that a spot is on, if it is there.</summary>
    internal Piece? Under(in Spot spot)
    {
        Part part = ParishMap.PartOf(atlas, spot);
        foreach (Piece piece in pieces) if (piece.Part == part && piece.Stretch.Ready) return piece;
        return null;
    }

    /// <summary>Whether a body has room at a point. The ways about are made for the player's height, and somebody taller has to look for themselves.</summary>
    internal bool Fits(BodySize body, Vector3 floor) => walk.Fits(body, floor);

    internal void LetGo(Piece piece, Roster roster)
    {
        if (--piece.Needed > 0) return;
        pieces.Remove(piece);
        // Whoever and whatever is left there leaves the scene while it still says where they stand.
        piece.Stretch.LetGo(roster, things());
        piece.Boxes?.Dispose();
        piece.Grid.Clear();
    }

    /// <summary>Where a piece's boxes and things count from, in the scene.</summary>
    internal Vector3 Zero(Part part) => grounds.InScene(part.Zero);

    /// <summary>Whether someone standing at a spot would be inside a box.</summary>
    internal bool InABox(in Spot at)
    {
        Part part = ParishMap.PartOf(atlas, at);
        return part.InABox(atlas.In(part.Zero.Place, at).Feet - part.Zero.Feet + Vector3.UnitY * .5f);
    }

    /// <summary>The scene's origin has moved, and the ways about every piece with it.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        foreach (Piece piece in pieces)
        {
            piece.Grid.MoveOrigin(by);
            piece.Ways.MoveOrigin(by);
        }
    }

    internal sealed class Piece(Part part, Stretch stretch, WalkGrid grid, Wayfinder ways)
    {
        internal Part Part => part;
        internal Stretch Stretch => stretch;
        internal WalkGrid Grid => grid;
        internal Wayfinder Ways => ways;
        internal ulong[] Grids { get; } = [part.Id];
        internal IDisposable? Boxes { get; set; }
        internal int Left { get; set; }
        internal int Needed { get; set; }
    }
}
