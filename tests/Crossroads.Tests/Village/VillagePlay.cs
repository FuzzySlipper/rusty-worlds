using System.Numerics;
using System.Text.Json;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>The village over the real Engine, with the player's body put where a test wants it.</summary>
internal sealed class VillagePlay : IDisposable
{
    internal const float Seconds = 1f / 60;

    /// <summary>In the village's street, and far enough over the moor that nobody of the village is about.</summary>
    internal static readonly Vector3 Street = VillageMap.PlayerStart, FarMoor = new(-13, 0, -30);
    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly bool homely;
    private readonly double toil;
    private readonly bool robbers;

    private VillagePlay(IEngineContext engine, bool homely, double hour, double toil, bool robbers)
    {
        (this.engine, this.homely, this.toil, this.robbers) = (engine, homely, toil, robbers);
        world = new BoxWorld(engine, VillageMap.Boxes);
        Play.Holds("a menu", () => MenuOpen);
        Village = Start(null, hour);
    }

    internal Crossroads.Village.Village Village { get; private set; }
    internal PlayTime Play { get; } = new();
    internal bool MenuOpen { get; set; }
    internal Vector3 Feet { get; set; } = Street;
    internal float Yaw { get; set; }

    /// <summary>Everyone's changes of fate, over every load.</summary>
    internal List<FateChange> Changes { get; } = [];

    /// <param name="toil">How much everything costs a body, against what is usual.</param>
    /// <param name="robbers">Whether a robber has his fire on the moor.</param>
    internal static void Run(bool homely, Action<VillagePlay> play, double hour = 9, double toil = 1, bool robbers = false)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using VillagePlay one = new(engine, homely, hour, toil, robbers);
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

    /// <summary>Has the player do the first thing there is to do with someone, from beside them if they can't from where they stand.</summary>
    internal void Use(ActorId who)
    {
        string name = Village.NameOf(who);
        // Whoever has been struck may keep indoors for a while.
        Until(() => Village.Uses.TryGet(name, out _), 3000, $"{name} being out where they can be dealt with");
        foreach (Vector3 side in (Vector3[])[Vector3.UnitZ, -Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitX])
            if (Village.Uses.WouldRefuse(Village.Player, name) is not null) Go(Village.Roster.StandingOf(who).Feet + side);
        Assert.Null(Village.Uses.Begin(Village.Player, name));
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
        return Load(Village.Save());
    }

    /// <summary>Goes on from a save, which may have been put together from parts, by way of its text.</summary>
    internal string Load(VillageSave save)
    {
        string text = JsonSerializer.Serialize(save, AsJson.Whole);
        Village = Start(JsonSerializer.Deserialize<VillageSave>(text, AsJson.Whole), 0);
        return text;
    }

    /// <summary>Rests for so many hours, going back to sleep whenever something breaks it off. A player who is down lies there first until they can get up.</summary>
    internal void Rest(double hours)
    {
        if (Village.Ledger.FateOf(Village.Player) == Fate.Down) Done(Village.Hours.Rest());
        Done(Village.Hours.Rest(hours));

        void Done(Passing came)
        {
            for (int i = 0; came == Passing.Stopped && i < 100; i++) came = Village.Hours.GoOn();
            Assert.True(came == Passing.Over, $"{came}: {Village.Outcome}");
        }
    }

    internal double Amount(RustyWorlds.Living.GaugeKind of) => Village.AmountOf(Village.Player, of);
    internal double Missing(ActorId who) => 1 - Village.HealthOf(who);
    internal int Deaths(ActorId who) => Changes.Count(change => change.Who == who && change.Is == Fate.Dead);
    public void Dispose()
    {
        Assert.Empty(Village.Warned);
        world.Dispose();
    }

    private Crossroads.Village.Village Start(VillageSave? saved, double hour) => new(engine, world.Session, homely ? new HomelyRules { Toil = toil } : new MortalRules(seed: 7), Play, saved, hour, robbers);
}

/// <summary>What a test has the player do with a body, wherever they are.</summary>
internal static class Bodies
{
    /// <summary>The player takes everything it has, as with "Take everything", or puts something with it.</summary>
    internal static Held Search(this Crossroads.Village.Village village, ActorId body)
    {
        Held had = village.PackOf(body);
        Hand(village, body, village.Player, Portion.Everything);
        return had;
    }

    internal static void Leave(this Crossroads.Village.Village village, ActorId body, string item) => Hand(village, village.Player, body,
        new(village.Roster.TryGet(village.Player, out Rusty.Engine.Entities.Actor? player) ? Contents.PackOf(player)!.Lots.First(lot => lot.Item.Value == item) : default, 1));

    private static void Hand(Crossroads.Village.Village village, ActorId from, ActorId to, in Portion what)
    {
        using RustyWorlds.Actors.Visit giver = village.Roster.Visit(from), taker = village.Roster.Visit(to);
        if (village.Contents.Give(Contents.PackOf(giver.Actor)!, Contents.PackOf(taker.Actor)!, what) is Handover hands) village.Told(from == village.Player ? to : from, hands);
    }
}
