using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places.StandIns;

/// <summary>
/// A door that leads somewhere, as a stand-in's game has it: a thing on either side while that side's ground is there, and one lock
/// for both. Nothing about it is remembered but what the lock keeps.
/// </summary>
internal sealed class Doorway : IUseRules, ILockRules
{
    private static readonly Shape Leaf = new(new Extent(new(-.6f, 0, -.05f), new(.6f, 2, .05f)));
    private readonly TripGame game;
    private readonly Spot outside, inside;

    internal Doorway(TripGame game, Spot outside, Spot inside, IReadOnlyList<ThingState>? saved = null)
    {
        (this.game, this.outside, this.inside) = (game, outside, inside);
        Things = new Things(game.Game.Game.Store, Warn);
        if (saved is not null) Things.Restore(saved);
        Uses = new Uses(game.Game.Game.Ledger, game.Roster, game.Game.Game.Barriers, this, Things);
        Locks = new Locks(Things, () => game.Roster.Now, this);
    }

    internal Things Things { get; }
    private Uses Uses { get; }
    private Locks Locks { get; }
    internal KeyLock Lock => Locks.Of("outside");

    /// <summary>Has the player go in or out, and answers why they don't.</summary>
    internal string? Go(bool goesIn)
    {
        (string name, Spot here, Spot there) = goesIn ? ("outside", outside, inside) : ("inside", inside, outside);
        Things.Add(name, game.Grounds.InScene(here), Leaf, thing => thing.Give(new LeadsTo(game.Crossings, new(new("go", "Goes through."), "Go through"), here, there)).Give(Lock), here.Yaw);
        string? why = Uses.Begin(game.Player, name)?.Why;
        Things.Leave(name);
        return why;
    }

    /// <summary>The player stands in front of the side they came out of, with their back to it.</summary>
    internal void Before(bool isIn)
    {
        Spot side = isIn ? inside : outside, at = game.Roster.Where(game.Player)!.Value, own = game.Atlas.In(side.Place, at);
        Assert.Equal(game.Atlas.At(side).Name, at.Place);
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(side.Yaw - at.Yaw, MathF.Tau)), 0, .001f);
        // By the place they are in, which knows it to a fraction of a millimetre however far out that place lies.
        Vector3 foot = game.Atlas.In(at.Place, side).Feet + Facing.Forward(side.Yaw) * (Hamlet.Person.Radius + .3f);
        Assert.InRange(Vector3.Distance(foot, at.Feet), 0, .001f);
        Assert.Equal(side.Place, own.Place);
    }

    public void Told(in Used used) { }
    public void Warn(string what) => throw new InvalidOperationException(what);
    public bool IsLocked(KeyLock its) => false;
    public bool HasKey(in Asking asking, KeyLock its) => false;
}
