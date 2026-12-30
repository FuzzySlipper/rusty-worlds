using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Crossroads.Causeway;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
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
    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly PlayTime play = new();
    private readonly double pace;
    private readonly int guards;
    private readonly CausewayStart? causeway;

    // Null when the time passes in even steps.
    private readonly Random? dice;

    private WagonPlay(IEngineContext engine, double pace, int guards, GateTimes gate, Random? dice, CausewayStart? causeway = null)
    {
        (this.engine, this.pace, this.guards, this.dice, this.causeway) = (engine, pace, guards, dice, causeway);
        world = new BoxWorld(engine, causeway?.Boxes ?? WagonMap.Boxes);
        Game = new WagonGame(engine, world.Session, play, null, pace, guards, gate, causeway);
    }

    internal WagonGame Game
    {
        get;
        private set
        {
            field = value;
            field.MovesPlayer = (feet, _) => (Goes, Feet) = (null, feet);
        }
    }

    /// <summary>Where the player is, or where they go by where the wagon is.</summary>
    internal Vector3 Feet { get; set; } = WagonMap.PlayerStart;
    internal Func<WagonPlay, Vector3>? Goes { get; set; }
    /// <summary>Whether they never lie down near anything, because the play is about what happens before their eyes.</summary>
    internal bool StaysUp { get; set; }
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

    /// <summary>
    /// The same for the causeway: once with whatever passes far from the player in one go, and then cut at random. The same has to have
    /// happened at the same moments in each, and the first line that differs is named. In the second cut every ground that comes near
    /// also takes its time to load (<see cref="Loading"/>).
    /// </summary>
    /// <param name="as">What has to have happened, if another play of it has said so already. Then it is only played cut.</param>
    /// <param name="cuts">In how many ways it is cut. One is enough where the player looks on for long, because each step is played there.</param>
    /// <param name="compares">Not where a body that stops before another decides when something happens: that is seen from step to step.</param>
    /// <param name="note">Whether it is the morning of the clerk's note.</param>
    /// <param name="storm">How the weather comes, on the morning of the downpour.</param>
    /// <returns>What happened when. The player begins far from everything.</returns>
    internal static string[] OnTheCauseway(Action<WagonPlay> play, bool gun = true, string[]? @as = null, int cuts = 2, bool compares = true, bool note = false, Storm? storm = null)
    {
        string[]? whole = @as;
        foreach (int? seed in (int?[])[.. @as is null ? [null] : (int?[])[], .. Enumerable.Range(1, cuts)])
        {
            using EngineTestHost host = EngineTestHost.Create();
            host.Call(engine =>
            {
                using WagonPlay one = new(engine, 1, 2, default, seed is int cut ? new Random(cut) : null, new CausewayStart(gun && !note, seed == 2 ? Loading : 0, note, storm)) { Feet = Far };
                play(one);
                string[] all = one.Trace();
                whole ??= all;
                for (int i = 0; compares && i < Math.Max(all.Length, whole.Length); i++)
                    Assert.True(whole.ElementAtOrDefault(i) == all.ElementAtOrDefault(i), $"Cut by {seed}, line {i}: '{all.ElementAtOrDefault(i)}' and not '{whole.ElementAtOrDefault(i)}'.\n{string.Join('\n', all)}");
            });
        }
        return whole!;
    }

    /// <summary>What happened when. What the player is told of the wagon standing isn't in it: that is said when they look.</summary>
    internal string[] Trace() => [.. Game.Happenings.Where(one => one.What is not ("stops" or "goes on" or "asks to pass")).OrderBy(one => Math.Round(one.At, 2))
        .Select(one => string.Create(CultureInfo.InvariantCulture, $"{TimeSpan.FromSeconds(Math.Round(one.At, 2))} {one.What} {one.Who} by {one.By} with {one.With} {one.Much} {one.Why}"))];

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
        Game.Meanwhile();
        double before = Now;
        Game.Step((float)seconds, Feet, Looking);
        if (Game.WaitsForGround)
        {
            // The world waits for the ground beneath the player, however long that takes.
            for (int i = 0; Game.WaitsForGround; i++)
            {
                Assert.True(i < Loading && Now == before, "The ground never comes, or the world didn't wait for it.");
                Check();
                Game.Meanwhile();
            }
            Waited++;
            Game.Step((float)seconds, Feet, Looking);
        }
        Check();
    }

    /// <summary>How often the world had to wait for the ground beneath the player, and whether ground takes its time at all in this play.</summary>
    internal int Waited { get; private set; }
    internal bool GroundIsSlow => causeway?.Loads > 0;

    /// <summary>How many updates ground takes to load where it takes its time: a second and a half.</summary>
    private const int Loading = 90;

    /// <summary>Plays on to a moment of the road's time.</summary>
    internal void PlayTo(double moment)
    {
        while (Now < moment - 1e-6)
        {
            double left = (moment - Now) / pace;
            if (dice is null && causeway is not null && !Busy && (Goes?.Invoke(this) ?? Feet) == Far)
            {
                Step(Math.Min(.001, left));
                RestTo(moment);
            }
            else if (dice is null) Step(Math.Min(Seconds, left));
            // What the player is in the middle of has no place in a save, and nor has their arrow.
            else if (!Busy && dice.Next(120) == 0) SaveAndLoad(whole: false);
            // On the causeway they lie down wherever they are, also in the middle of it all.
            else if (!Busy && dice.Next(20) == 0 && (causeway is not null && !StaysUp || (Goes?.Invoke(this) ?? Feet) == Far))
            {
                Step(Math.Min(.001, left));
                if (Now < moment - 1e-6) RestTo(Math.Min(moment, Now + dice.NextDouble() * (causeway is null ? 8 : 40) * pace));
            }
            else Step(Math.Min(.001 + dice.NextDouble() * .05, left));
        }
    }

    private bool Busy => causeway is not null && (Game.Uses.Busy(Game.Player) || Game.Attacking || Game.ArrowFlies);

    /// <summary>Uses something that takes them so long, and has done so at just this moment.</summary>
    internal void Uses(string thing, string verb, double done, double takes)
    {
        PlayTo(done - takes);
        Assert.Null(Game.Uses.Begin(Game.Player, thing, verb));
        PlayTo(done);
        if (Game.Uses.TryGetUnderway(Game.Player, out _)) Step(.001);
        Assert.False(Game.Uses.TryGetUnderway(Game.Player, out _));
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
        if (Game.Fight is not SmallFight fight) return;
        // Every grain and every shot is somewhere.
        Assert.Equal(WagonGoods.Room, Game.OnTheWagon + Game.InTheStore + Has(WagonGoods.Grain) + fight.Now.Burned);
        Assert.Equal(fight.Now.HasGun ? SmallFight.Shots : 0, (ulong)fight.Now.Fired + fight.InTheGun + Has(WagonGoods.Shot));
        Assert.Equal(fight.Now.Fired, fight.Now.InTheAir.Count + fight.Now.Hit.Count);
    }

    /// <summary>Saves as text, and goes on in a new game that has nothing else from the old one.</summary>
    /// <param name="whole">Whether a save of that is the same. It isn't in the step in which a driver dies: the wagon had rolled a hair further.</param>
    internal void SaveAndLoad(bool whole = true)
    {
        string text = JsonSerializer.Serialize(Game.Save(), AsJson.Whole);
        Game = new WagonGame(engine, world.Session, play, JsonSerializer.Deserialize<WagonSave>(text, AsJson.Whole), pace, guards, causeway: causeway);
        Check();
        if (whole) Assert.Equal(Rounded(text), Rounded(JsonSerializer.Serialize(Game.Save(), AsJson.Whole)));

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

    /// <summary>How many of something the player carries.</summary>
    internal ulong Has(ItemDefinition item) => Game.Roster.TryGet(Game.Player, out Actor? you) ? Contents.PackOf(you)!.Lots.Where(lot => lot.Item == item.Id).Aggregate(0ul, (sum, lot) => sum + lot.Count) : 0;

    /// <summary>Where the grain is, and how many shots were fired: the columns of docs/far-fights.md.</summary>
    internal (ulong Wagon, ulong You, ulong Store, ulong Burned, int Shots) Account => (Game.OnTheWagon, Has(WagonGoods.Grain), Game.InTheStore, Game.Fight!.Now.Burned, Game.Fight.Now.Fired);

    /// <summary>When something happened, by the road's time, as it was told once and no more often.</summary>
    internal double When(string what) => Assert.Single(Game.Happenings, one => one.What == what).At;
    internal bool Has(string what) => Game.Happenings.Any(one => one.What == what);

    /// <summary>Where the wagon stands, on the ground plan.</summary>
    internal (float X, float North) Wagon => Game.Things.WhereIs(WagonMap.Wagon) is Spot at ? (MathF.Round(at.Feet.X, 2), MathF.Round(-at.Feet.Z, 2)) : throw new InvalidOperationException("It is where it began.");

    /// <summary>Puts a bale of straw on both sides of a point, so that nobody gets by whoever stands there.</summary>
    internal void Narrow(Vector3 at) => Narrow(world, at);

    internal static void Narrow(BoxWorld world, Vector3 at)
    {
        Color straw = new(.7f, .6f, .3f, 1);
        world.Add([.. ((Vector2[])[new(-.75f, -.75f), new(.75f, .75f), new(-.95f, 0), new(.95f, 0)]).Select(by => new Box(at + new Vector3(by.X, .6f, by.Y), new(.7f, 1.2f, .7f), straw))]);
    }

    public void Dispose() => world.Dispose();
}
