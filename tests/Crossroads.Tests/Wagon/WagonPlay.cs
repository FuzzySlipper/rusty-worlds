using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Tests.Wagon;

/// <summary>The road over the real Engine, with the player's body put where a test wants it.</summary>
internal sealed class WagonPlay : IDisposable
{
    internal const float Seconds = 1f / 30;

    /// <summary>So far off that there is ground by no part of the road.</summary>
    internal static readonly Vector3 Far = new(58, 0, 6);
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly PlayTime play = new();
    private readonly double pace;
    private readonly int guards;

    // Null when the time passes in even steps.
    private readonly Random? dice;

    private WagonPlay(IEngineContext engine, double pace, int guards, GateTimes gate, Random? dice)
    {
        (this.engine, this.pace, this.guards, this.dice) = (engine, pace, guards, dice);
        world = new BoxWorld(engine, WagonMap.Boxes);
        Game = new WagonGame(engine, world.Session, play, null, pace, guards, gate);
    }

    internal WagonGame Game { get; private set; }

    /// <summary>Where the player is, or where they go by where the wagon is.</summary>
    internal Vector3 Feet { get; set; } = WagonMap.PlayerStart;
    internal Func<WagonPlay, Vector3>? Goes { get; set; }
    internal Vector3 Looking { get; set; } = -Vector3.UnitZ;
    internal double Now => Game.Clock.Now;
    internal double Metres => Game.Way!.At(Now);
    internal ActorId Driver => Game.Of(WagonGame.Driver);

    /// <summary>
    /// Plays it twice, and the same has to come out: once in even steps, and once in pieces cut at random, with a save now and then,
    /// and with whole stretches at once while the player is far away.
    /// </summary>
    internal static void Run(Action<WagonPlay> play, double pace = 1, int guards = 2, GateTimes gate = default)
    {
        foreach (int? seed in (int?[])[null, 7])
        {
            using EngineTestHost host = EngineTestHost.Create();
            host.Call(engine =>
            {
                using WagonPlay one = new(engine, pace, guards, gate, seed is int cut ? new Random(cut) : null);
                play(one);
            });
        }
    }

    /// <summary>Who watches: nobody, the player all the way, or the player on the middle leg alone. Whoever walks along keeps out of the way.</summary>
    internal static Func<WagonPlay, Vector3> Watching(string how) => how switch
    {
        "nobody" => _ => Far,
        "all the way" => Beside,
        "the middle" => play => play.Game.Way is Journey one && one.At(play.Now) is >= 28 and <= 56 ? Beside(play) : Far,
        _ => throw new ArgumentException(how),
    };

    internal static Vector3 Beside(WagonPlay play) => (play.Game.Way is Journey one ? one.SpotAt(one.At(play.Now)).Feet : new(56, 0, -28)) with { Y = 0 } + new Vector3(4, 0, 4);

    internal void Step(double seconds = Seconds)
    {
        if (Goes is not null) Feet = Goes(this);
        Game.Step((float)seconds, Feet, Looking);
        Check();
    }

    /// <summary>Plays on to a moment of the road's time.</summary>
    internal void PlayTo(double moment)
    {
        while (Now < moment - 1e-6)
        {
            double left = (moment - Now) / pace;
            if (dice is null) Step(Math.Min(Seconds, left));
            else if (dice.Next(120) == 0) SaveAndLoad(whole: false);
            else if (dice.Next(20) == 0 && (Goes?.Invoke(this) ?? Feet) == Far)
            {
                Step(Math.Min(.001, left));
                if (Now < moment - 1e-6) RestTo(Math.Min(moment, Now + dice.NextDouble() * 8 * pace));
            }
            else Step(Math.Min(.001 + dice.NextDouble() * .05, left));
        }
    }

    internal void Go(Vector3 feet)
    {
        (Goes, Feet) = (null, feet);
        Step(.001);
    }

    /// <summary>Lies down where they are until a moment of the road's time.</summary>
    internal void RestTo(double moment)
    {
        Game.Rest((moment - Now) / pace);
        Check();
    }

    /// <summary>Nobody is here twice, nobody whose body is here is on the road as well, and nothing has gone wrong.</summary>
    private void Check()
    {
        Assert.Empty(Game.Warned);
        Assert.Equal(Game.Roster.Here.Count, Game.Roster.Here.Select(Game.NameOf).Distinct().Count());
        if (Game.Way is Journey one && Game.Ledger.FateOf(one.People[0]) == Fate.Alive) Assert.Equal(one.InPlay, Game.Roster.PresenceOf(one.People[0]) != Presence.Away);
        // Nobody walks through the gate's leaf.
        if (Game.GateFar == 0)
            foreach (ActorId who in Game.Roster.Here)
                Assert.False(who != Game.Player && MathF.Abs(Game.Roster.StandingOf(who).Feet.X - WagonMap.GateX) < .3f && MathF.Abs(Game.Roster.StandingOf(who).Feet.Z + 28) < 1.3f, $"{Game.NameOf(who)} is in the shut gate at {Now}.");
        if (Game.Way is { InPlay: false }) Assert.False(Game.Things.TryGet(WagonMap.Wagon, out Usable _));
    }

    /// <summary>Saves as text, and goes on in a new game that has nothing else from the old one.</summary>
    /// <param name="whole">Whether a save of that is the same. It isn't in the step in which a driver dies: the wagon had rolled a hair further.</param>
    internal void SaveAndLoad(bool whole = true)
    {
        string text = JsonSerializer.Serialize(Game.Save(), Plain);
        Game = new WagonGame(engine, world.Session, play, JsonSerializer.Deserialize<WagonSave>(text, Plain), pace, guards);
        Check();
        if (whole) Assert.Equal(Rounded(text), Rounded(JsonSerializer.Serialize(Game.Save(), Plain)));

        // Where somebody stands is worked out from the middle of their body and back, which costs the last digit.
        static string Rounded(string save) => Regex.Replace(save, @"-?\d+\.\d{5,}(E-\d+)?", number => (Math.Round(double.Parse(number.Value, CultureInfo.InvariantCulture), 4) + 0.0).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>The player takes so much out of the wagon, from beside it.</summary>
    internal void Take(ulong many)
    {
        Go(Game.Things.WhereIs(WagonMap.Wagon)!.Value.Feet + new Vector3(0, 0, 1.5f));
        Assert.True(Game.Contents.TryGet(WagonMap.Wagon, out HoldsThings? its));
        Assert.Null(Game.Uses.Begin(Game.Player, WagonMap.Wagon, "take", new Portion(its.Lots.First(lot => lot.Item == WagonGoods.Grain.Id), many)));
    }

    /// <summary>When something happened, by the road's time, as it was told once and no more often.</summary>
    internal double When(string what) => Assert.Single(Game.Happenings, one => one.What == what).At;
    internal bool Has(string what) => Game.Happenings.Any(one => one.What == what);

    /// <summary>Where the wagon stands, on the ground plan.</summary>
    internal (float X, float North) Wagon => Game.Things.WhereIs(WagonMap.Wagon) is Spot at ? (MathF.Round(at.Feet.X, 2), MathF.Round(-at.Feet.Z, 2)) : throw new InvalidOperationException("It is where it began.");

    public void Dispose() => world.Dispose();
}
