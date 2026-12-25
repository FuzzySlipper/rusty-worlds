using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Handling;

namespace RustyWorlds.Tests.Places.StandIns;

/// <summary>
/// A stand-in's game with things in it. It knows where each of its own is at first, and puts those here whose ground is there. It
/// writes down nothing about them.
/// </summary>
internal sealed class Furnished : IDisposable
{
    private readonly SpatialSession session = TestOrigins.Session();
    private readonly SceneOrigin origin;

    /// <param name="atlas">Its places.</param>
    /// <param name="has">What it has, by name, and where.</param>
    /// <param name="saved">A saved game to go on from.</param>
    internal Furnished(Atlas atlas, IReadOnlyDictionary<string, Spot> has, ThingsState? saved = null)
    {
        (Atlas, Has) = (atlas, has);
        Grounds = new Grounds(atlas, new TestOrigins());
        Game = new Hamlet { Atlas = atlas, Loaded = Grounds };
        Things = new Things(Game.Store, Game, warned => throw new InvalidOperationException(warned)) { Makes = (_, _) => Cottage.Bag };
        origin = new SceneOrigin(Grounds, session, Game.Roster, new AlsoMoves("things", _ => Things.OriginMoved()));
        if (saved is not null) Things.Restore(saved);
    }

    internal Atlas Atlas { get; }
    internal Grounds Grounds { get; }
    internal Hamlet Game { get; }
    internal Things Things { get; }
    private IReadOnlyDictionary<string, Spot> Has { get; }

    internal Lid Lid(string thing) => Things.TryGet(thing, out Actor? its) ? its.Get<Lid>() : throw new InvalidOperationException($"'{thing}' isn't here.");
    internal bool IsHere(string thing) => Things.TryGet(thing, out Actor? _);

    /// <summary>Loads the ground about a spot, with what there is on it.</summary>
    internal Stretch Load(Spot about, float reach)
    {
        Stretch stretch = Grounds.Load(Atlas.At(about).Ground, session);
        About(stretch, about, reach);
        stretch.Ready = true;
        Come();
        return stretch;
    }

    /// <summary>The window over a land goes along with the player, and the scene's origin after them.</summary>
    internal void Follow(Stretch stretch, Spot player, float reach)
    {
        About(stretch, player, reach);
        Come();
        Things.Step(Cottage.Seconds);
    }

    private void About(Stretch stretch, Spot at, float reach)
    {
        stretch.Around(at, reach);
        origin.Follow(at, 500);
    }

    private void Come()
    {
        foreach ((string thing, Spot at) in Has)
            if (Grounds.GroundAt(at) == Ground.Elsewhere) Things.Leave(thing);
            else if (Grounds.GroundAt(at) == Ground.Ready && !IsHere(thing)) Things.Add(thing, at, Cottage.Box, its => its.Give(new Lid()));
        Things.ComeAll();
    }

    public void Dispose() => session.Dispose();
}
