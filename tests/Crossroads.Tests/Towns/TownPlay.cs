using System.Numerics;
using System.Text.Json;
using Crossroads.Bodily;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Towns;
using Crossroads.Trade;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Towns;

/// <summary>A town on flat ground with its twelve people, over the real Engine, and the player who stands somewhere in it.</summary>
internal sealed class TownPlay : IDisposable
{
    internal const float Seconds = .05f;
    private readonly IEngineContext engine;
    private readonly LaidTown town;
    private BoxWorld world;
    private ClosedWays closed = new();
    private Bodies? bodies;

    private TownPlay(IEngineContext engine, LaidTown town)
    {
        (this.engine, this.town) = (engine, town);
        (world, Ground) = OnFlatGround();
        Life = new TownLife(world, Ground, closed: closed);
        Life.MoveInto(town);
        Life.BeNear(true, deferred: false);
        Step();
    }

    private (BoxWorld, WalkGround) OnFlatGround()
    {
        BoxWorld made = new(engine, [new(new(0, -1, 0), new(140, 2, 140), new(.3f, .5f, .3f, 1))]);
        closed = new();
        return (made, new WalkGround(new Barriers(engine.Spatial, made.Session, new ShutDoors(closed))));
    }

    internal TownLife Life { get; private set; }
    internal WalkGround Ground { get; private set; }
    internal Town Town => Life.Town!;

    /// <summary>Where the player stands: out of everybody's way, unless a test has them somewhere else.</summary>
    internal Vector3 Player { get; set; } = new(-55, 0, -55);

    /// <summary>The bodies they are drawn with, for a test that asks where their hands are. The Engine then needs the game's own files.</summary>
    internal Bodies Drawn()
    {
        bodies ??= new(engine, world, MoveTable.Read());
        Life.Bodies = bodies;
        return bodies;
    }

    /// <summary>One picture of the town, and the joints of somebody in it.</summary>
    internal JointPose[] Draw(ulong id)
    {
        Life.Publish();
        world.Publish();
        return engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies!.MoverOf(id)!, bodies.PlaceOf(id), true)).ToArray();
    }

    /// <summary>The number of a joint in somebody's body.</summary>
    internal int Joint(string who, string name)
    {
        MoveTable table = MoveTable.Read();
        using ContentReference file = engine.Content.OpenReference(new(table.Bodies[table.BodyOf(who)!].Model));
        using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
        return (int)AnimationJoints.IndexOf(engine.Animation.ReadJoints(mesh).ToArray(), name);
    }

    /// <param name="files">Whether the Engine has the game's own files.</param>
    internal static void Play(LaidTown town, Action<TownPlay> play, bool files = false)
    {
        using EngineTestHost host = files ? Loaded.Host() : EngineTestHost.Create();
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

    /// <summary>What a save has of them now, as text.</summary>
    internal string Written() => JsonSerializer.Serialize(Life.Save(), AsJson.Whole);

    /// <summary>Saves the town and goes on from that save alone, with everything else made anew. The player is as near as before.</summary>
    /// <param name="older">Makes of it what an older version would have saved, or null for one of today.</param>
    internal void Reload(Func<string, string>? older = null)
    {
        string text = Written(), read = older?.Invoke(text) ?? text;
        string goods = JsonSerializer.Serialize(Life.Trade.Save(), AsJson.Whole);
        bool near = Life.IsNear;
        Dispose();
        TownSave saved = JsonSerializer.Deserialize<TownSave>(read, AsJson.Whole)!;
        (world, Ground) = OnFlatGround();
        Life = new TownLife(world, Ground, saved: saved, goods: JsonSerializer.Deserialize<GoodsSave>(goods, AsJson.Whole), closed: closed);
        Life.Stand(town);
        Life.GoOn(saved.Life!);
        // Whoever saves again at once has the same save.
        if (older is null) Assert.Equal(text, Written());
        Assert.Equal(goods, JsonSerializer.Serialize(Life.Trade.Save(), AsJson.Whole));
        Life.BeNear(near, deferred: false);
    }

    /// <summary>Goes on from a save in which they live nowhere. They begin anew in this town.</summary>
    internal void Reload(TownSave between)
    {
        string text = JsonSerializer.Serialize(between, AsJson.Whole), goods = JsonSerializer.Serialize(Life.Trade.Save(), AsJson.Whole);
        Dispose();
        (world, Ground) = OnFlatGround();
        Life = new TownLife(world, Ground, saved: JsonSerializer.Deserialize<TownSave>(text, AsJson.Whole), goods: JsonSerializer.Deserialize<GoodsSave>(goods, AsJson.Whole), closed: closed);
        Life.MoveInto(town);
        Life.BeNear(true, deferred: false);
    }

    internal Standing Of(ActorId who) => Life.Roster.StandingOf(who);

    /// <summary>Everybody whose place isn't where they stand, with how far off they are.</summary>
    internal string[] NotThere() => [.. Life.People.Select(who => (who, Goal: Town.SpotOf(who)))
        .Where(one => one.Goal is not Spot goal || Vector3.Distance(goal.Feet, Of(one.who).Feet) > .1f)
        .Select(one => $"{Life.NameOf(one.who)} is at {Of(one.who).Feet} and not at {one.Goal} ({Life.Answer(one.who)})")];

    public void Dispose()
    {
        bodies?.Dispose();
        Life.Dispose();
        world.Dispose();
    }
}
