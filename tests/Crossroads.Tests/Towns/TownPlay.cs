using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Towns;

/// <summary>A town on flat ground with its twelve people, over the real Engine, and the player who stands somewhere in it.</summary>
internal sealed class TownPlay : IDisposable
{
    internal const float Seconds = .05f;
    private readonly BoxWorld world;

    private TownPlay(IEngineContext engine, LaidTown town)
    {
        world = new BoxWorld(engine, [new(new(0, -1, 0), new(140, 2, 140), new(.3f, .5f, .3f, 1))]);
        Ground = new WalkGround(new Barriers(engine.Spatial, world.Session));
        Life = new TownLife(world, Ground);
        Life.MoveInto(town);
        Life.BeNear(true, deferred: false);
        Step();
    }

    internal TownLife Life { get; }
    internal WalkGround Ground { get; }
    internal Town Town => Life.Town!;

    /// <summary>Where the player stands: out of everybody's way, unless a test has them somewhere else.</summary>
    internal Vector3 Player { get; set; } = new(-55, 0, -55);

    internal static void Play(LaidTown town, Action<TownPlay> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using TownPlay game = new(engine, town);
            play(game);
        });
    }

    internal void Step(double seconds = Seconds)
    {
        for (double t = 0; t < seconds - 1e-6; t += Seconds)
        {
            Life.MakeRoom();
            Life.Step(Seconds, Player, 0);
        }
    }

    internal Standing Of(ActorId who) => Life.Roster.StandingOf(who);

    /// <summary>Everybody whose place isn't where they stand, with how far off they are.</summary>
    internal string[] NotThere() => [.. Life.People.Select(who => (who, Goal: Town.SpotOf(who)))
        .Where(one => one.Goal is not Spot goal || Vector3.Distance(goal.Feet, Of(one.who).Feet) > .1f)
        .Select(one => $"{Life.NameOf(one.who)} is at {Of(one.who).Feet} and not at {one.Goal} ({Life.Answer(one.who)})")];

    public void Dispose()
    {
        Life.Dispose();
        world.Dispose();
    }
}
