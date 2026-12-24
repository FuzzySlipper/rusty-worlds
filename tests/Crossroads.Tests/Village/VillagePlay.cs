using System.Numerics;
using System.Text.Json;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Village;

/// <summary>The village over the real Engine, with the player's body put where a test wants it.</summary>
internal sealed class VillagePlay : IDisposable
{
    internal const float Seconds = 1f / 60;

    /// <summary>In the village's street, and far enough over the moor that nobody of the village is about.</summary>
    internal static readonly Vector3 Street = VillageMap.PlayerStart, FarMoor = new(-13, 0, -30);
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly bool homely;

    private VillagePlay(IEngineContext engine, bool homely)
    {
        (this.engine, this.homely) = (engine, homely);
        world = new BoxWorld(engine, VillageMap.Boxes);
        Village = Start(null);
    }

    internal Crossroads.Village.Village Village { get; private set; }
    internal Vector3 Feet { get; set; } = Street;
    internal float Yaw { get; set; }

    /// <summary>Everyone's changes of fate, over every load.</summary>
    internal List<FateChange> Changes { get; } = [];

    internal static void Run(bool homely, Action<VillagePlay> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using VillagePlay one = new(engine, homely);
            play(one);
        });
    }

    /// <summary>Has the player shoot with the mark at his eyes on someone's body, this share of the way up it.</summary>
    internal void ShootAt(ActorId target, float high = .5f)
    {
        Standing met = Village.Roster.StandingOf(target);
        Vector3 eyes = Village.Roster.StandingOf(Village.Player).Feet + Vector3.UnitY * new PlayerTuning().EyeHeight;
        Village.Controls.Hold(Vector3.Zero, met.Feet + Vector3.UnitY * met.Body.Height * high - eyes);
        Village.Controls.Press("shoot");
    }

    internal void Step(int steps = 1, Action? each = null)
    {
        for (int i = 0; i < steps; i++)
        {
            Village.Step(Seconds, Feet, Yaw);
            Changes.AddRange(Village.Changed);
            Village.Changed.Clear();
            each?.Invoke();
            // Whatever else happens, nobody is here twice.
            Assert.Equal(Village.Roster.Here.Count, Village.Roster.Here.Select(Village.NameOf).Distinct().Count());
        }
    }

    /// <summary>Steps until something is so, and fails when it isn't in time.</summary>
    internal void Until(Func<bool> so, int steps, string what)
    {
        for (int i = 0; i < steps && !so(); i++) Step();
        Assert.True(so(), $"Never came about: {what}.");
    }

    internal void Go(Vector3 feet)
    {
        Feet = feet;
        Step();
    }

    /// <summary>Walks from point to point at an easy pace.</summary>
    internal void Walk(params Vector3[] points)
    {
        foreach (Vector3 point in points)
            while (Feet != point)
            {
                Vector3 way = point - Feet;
                const float stride = 2.6f * Seconds;
                Feet = way.Length() <= stride ? point : Feet + Vector3.Normalize(way) * stride;
                Step();
            }
    }

    /// <summary>Saves as text, and goes on in a new village that has nothing else from the old one.</summary>
    internal string SaveAndLoad()
    {
        Changes.AddRange(Village.Changed);
        string text = JsonSerializer.Serialize(Village.Save(), Plain);
        Village = Start(JsonSerializer.Deserialize<VillageSave>(text, Plain));
        return text;
    }

    internal double Missing(ActorId who) => 1 - Village.HealthOf(who);
    internal int Deaths(ActorId who) => Changes.Count(change => change.Who == who && change.Is == Fate.Dead);
    public void Dispose() => world.Dispose();

    private Crossroads.Village.Village Start(VillageSave? saved) => new(engine, world.Session, homely ? new HomelyRules() : new MortalRules(seed: 7), saved);
}
