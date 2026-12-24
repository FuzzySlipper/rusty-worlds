using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Places;

/// <summary>The actors' own test game among the parish's places, with its edges looked after.</summary>
internal sealed class ParishGame
{
    internal const float Seconds = 1f / 60;

    private double now;

    internal ParishGame(Parish parish, Func<string, IMind?>? minds = null, params AtAnEdge[] told) : this(parish.Atlas, minds, told) { }

    internal ParishGame(Atlas atlas, Func<string, IMind?>? minds = null, params AtAnEdge[] told) : this(atlas, null, minds, told) { }

    /// <param name="loaded">What is loaded, if that comes and goes. Without it all of it is always there.</param>
    internal ParishGame(Atlas atlas, Grounds? loaded, Func<string, IMind?>? minds = null, params AtAnEdge[] told) : this(new Hamlet { Atlas = atlas, Loaded = loaded, MindOf = minds ?? (_ => null) }, told) { }

    internal ParishGame(Hamlet game, params AtAnEdge[] told)
    {
        (Game, now) = (game, game.Roster.Now);
        Edges = new Edges(game.Atlas!, game.Roster, told);
    }

    internal Hamlet Game { get; }
    internal Edges Edges { get; }
    internal Roster Roster => Game.Roster;

    /// <summary>Someone of this trade, at a spot, at once.</summary>
    internal ActorId Put(string trade, Spot at)
    {
        ActorId who = Roster.Make(ActorOrigin.Made(trade), at);
        Roster.Step(now);
        return who;
    }

    internal string PlaceOf(ActorId who) => Roster.Where(who)!.Value.Place;

    /// <summary>One step of the game: comings and goings, what everyone wants, and the edges they walked over.</summary>
    internal void Step(int steps = 1, Action? each = null)
    {
        for (int i = 0; i < steps; i++)
        {
            Roster.Step(now += Seconds);
            Game.Minds.Step(Seconds);
            Game.Strikes.Step(Seconds);
            Edges.Step();
            each?.Invoke();
        }
    }

    /// <summary>Walks someone this far, and looks where that is.</summary>
    internal void Go(ActorId who, Vector3 by)
    {
        Roster.Walk(who, Roster.StandingOf(who).Feet + by, 0);
        Edges.Step();
    }
}
