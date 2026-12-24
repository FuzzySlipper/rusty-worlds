using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace RustyWorlds.Places;

/// <summary>
/// One line in a game's list of what moves with the scene's origin: whatever it keeps, or has given the Engine, as a bare point of
/// the scene. That is what is lying about, lights, paths and what the player remembers seeing.
/// <para>The Engine has moved what is solid by then, with whatever it keeps by a point of the world, and everyone in the roster
/// stands where they stood. An arrow in the air (<see cref="Shot"/>) is in the coordinates of its place, so it needs no line.</para>
/// </summary>
/// <param name="name">The game's word for it, for messages and tests.</param>
/// <param name="moves">
/// Moves it. <c>LocalDelta</c> is what to add to a point of the scene. What the Engine moves only when asked, such as a dynamics
/// world, wants the receipt itself.
/// </param>
public sealed class AlsoMoves(string name, Action<WorldOriginCommitReceipt> moves)
{
    public string Name { get; } = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A line needs a name.", nameof(name)) : name;

    internal void Move(in WorldOriginCommitReceipt receipt) => moves(receipt);
}

/// <summary>
/// Moves the origin of a session's coordinates to where the player is, so that what is near them stays exact: a number that counts
/// from 300 kilometres off is right to three centimetres. Nobody goes anywhere by it.
/// <para>It is done between one step of the game and the next. Whoever holds a point of the scene from before is on the list, or
/// asks again.</para>
/// </summary>
/// <param name="grounds">Where every place lies.</param>
/// <param name="session">The session. One of several has a list of its own, of what is in it.</param>
/// <param name="roster">Who is here. Nobody else has to tell it that the origin has moved.</param>
/// <param name="also">
/// What else moves, in this order. A line that throws stops the list there, and whoever asked for the move is given what it threw.
/// </param>
public sealed class SceneOrigin(Grounds grounds, SpatialSession session, Roster roster, params IReadOnlyList<AlsoMoves> also)
{
    private readonly AlsoMoves[] also = [.. also];

    /// <summary>
    /// Keeps the origin near a spot, such as the player's: moves it there once that is further off than this, across the floor or
    /// in height. Say it once a step. Returns whether it has moved, which it doesn't for a spot that is in another session.
    /// </summary>
    public bool Follow(in Spot spot, float within)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(within);
        if (!grounds.LiesIn(spot.Place, session)) return false;
        Vector3 off = Vector3.Abs(grounds.InScene(spot));
        bool across = off.X > within || off.Z > within, height = off.Y > within;
        if (!across && !height) return false;
        (long x, long y, long z) = grounds.BeginningOf(session);
        WorldOriginGlobalPosition to = grounds.InWorld(spot);
        using OriginMove move = Prepare(across ? to.CellX : x, height ? to.CellY : y, across ? to.CellZ : z);
        move.Commit();
        return true;
    }

    /// <summary>
    /// Has a move to this spot ready, and changes nothing yet. When the Engine refuses, here or in <see cref="OriginMove.Commit"/>,
    /// it throws an <see cref="EngineCallException"/> and everything is as it was.
    /// </summary>
    public OriginMove Prepare(in Spot under)
    {
        if (!grounds.LiesIn(under.Place, session)) throw new ArgumentException($"The ground of '{under.Place}' isn't loaded in this session.", nameof(under));
        WorldOriginGlobalPosition to = grounds.InWorld(under);
        return Prepare(to.CellX, to.CellY, to.CellZ);
    }

    // The Engine is told of nobody here. It would refuse for the sake of anyone it couldn't have in reach of the new origin, such as
    // whoever is still in the place that is being left, and the roster knows better than the scene where they stand.
    private OriginMove Prepare(long x, long y, long z) =>
        new(this, grounds.Origins.Prepare(new WorldOriginPrepareRequest(session, x, y, z, ReadOnlyMemory<WorldOriginEntityRow>.Empty)));

    /// <summary>Has the Engine move the origin, which it may still refuse. Then nothing has changed.</summary>
    internal WorldOriginCommitReceipt Move(WorldOriginPrepared prepared)
    {
        roster.NoteWhereAllStand(place => grounds.LiesIn(place, session));
        return grounds.Origins.Commit(new WorldOriginCommitRequest(prepared));
    }

    /// <summary>The Engine has moved the origin, and everything else goes with it.</summary>
    internal void Moved(in WorldOriginCommitReceipt receipt)
    {
        grounds.Moved(session, receipt);
        roster.StandAgain(receipt.LocalDelta);
        roster.OriginMoved();
        foreach (AlsoMoves line in also) line.Move(receipt);
    }

    /// <summary>Whether a spot is in this session, and further than this from its origin across the floor or in height.</summary>
    internal bool IsFarFrom(in Spot spot, float within)
    {
        if (!grounds.LiesIn(spot.Place, session)) return false;
        Vector3 off = Vector3.Abs(grounds.InScene(spot));
        return off.X > within || off.Y > within || off.Z > within;
    }
}

/// <summary>A move of the origin that is ready. Letting it go without <see cref="Commit"/> calls it off.</summary>
public sealed class OriginMove : IDisposable
{
    private readonly SceneOrigin origin;
    private WorldOriginPrepared? prepared;

    internal OriginMove(SceneOrigin origin, WorldOriginPrepared prepared) => (this.origin, this.prepared) = (origin, prepared);

    /// <summary>Moves the origin and everything with it.</summary>
    public void Commit() => origin.Moved(Take());

    /// <summary>Only the Engine's part of it, which is all that can be refused. <see cref="SceneOrigin.Moved"/> is the rest.</summary>
    internal WorldOriginCommitReceipt Take()
    {
        using WorldOriginPrepared ready = prepared ?? throw new ObjectDisposedException(nameof(OriginMove));
        prepared = null;
        return origin.Move(ready);
    }

    public void Dispose()
    {
        prepared?.Dispose();
        prepared = null;
    }
}
