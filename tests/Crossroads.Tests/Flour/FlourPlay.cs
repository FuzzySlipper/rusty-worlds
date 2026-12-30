using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Crossroads.Flour;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Wagon;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Conversing;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Flour;

/// <summary>The flour road over the real Engine, with the player's body put where a test wants it.</summary>
internal sealed class FlourPlay : IDisposable
{
    internal static readonly Vector3 InTheYard = FlourMap.Plan.PlayerStart, AtTheCounter = new(51.6f, 0, -26.8f), AtTheTree = new(21, 0, -.4f), ByTheWagon = new(15, 0, 1.6f), ByTheBin = new(57, 0, -26.6f), FarOff = new(58, 0, 6);
    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly PlayTime play = new();

    // Null when whole hours pass in one go.
    private readonly Random? dice;

    private FlourPlay(IEngineContext engine, Random? dice)
    {
        (this.engine, this.dice) = (engine, dice);
        world = new BoxWorld(engine, FlourMap.Boxes);
        Game = new WagonGame(engine, world.Session, play, null, FlourMap.Pace, flour: true);
        Assert.Null(Game.PassTo(FlourMap.Enters).Not);
        Step();
    }

    internal WagonGame Game { get; private set; }
    internal FlourMorning Flour => Game.Flour!;
    internal Quest Quest => Flour.Quest!;
    internal double Now => Game.Clock.Now;
    internal Vector3 Feet { get; set; } = InTheYard;

    /// <summary>
    /// Plays it in whole hours, and then so many times with the hours cut at random, some of them played and most rested, and with a save
    /// after every piece. The same has to have happened at the same moments, and the same has to come of it.
    /// </summary>
    internal static string[] Run(Action<FlourPlay> play, int cuts = 3)
    {
        string[]? whole = null;
        foreach (int? seed in (int?[])[null, .. Enumerable.Range(1, cuts)])
        {
            using EngineTestHost host = EngineTestHost.Create();
            host.Call(engine =>
            {
                using FlourPlay one = new(engine, seed is int cut ? new Random(cut) : null);
                play(one);
                string[] all = one.Trace();
                whole ??= all;
                for (int i = 0; i < Math.Max(all.Length, whole.Length); i++)
                    Assert.True(whole.ElementAtOrDefault(i) == all.ElementAtOrDefault(i), $"Cut by {seed}, line {i}: '{all.ElementAtOrDefault(i)}' and not '{whole.ElementAtOrDefault(i)}'.\n{string.Join('\n', whole)}\n\n{string.Join('\n', all)}");
            });
        }
        return whole!;
    }

    /// <summary>What happened when, and how it all stands. That the wagon stands is said when the player looks.</summary>
    internal string[] Trace() =>
    [
        .. Game.Happenings.Where(one => one.What is not ("stops" or "goes on" or "asks to pass")).OrderBy(one => Math.Round(one.At, 1))
            .Select(one => string.Create(CultureInfo.InvariantCulture, $"{FlourWords.When(Math.Round(one.At, 1))} {one.What} {one.Who} by {one.By} with {one.With} {one.Much} {one.Why}")),
        .. Flour.Quests.All.SelectMany(one => Quests.Why(one, FlourWords.When)),
        .. Flour.Knowledge.Holders.Order().SelectMany(who => Flour.Knowledge.Tell(who, Now).Select(line => $"{who}: {line}")),
        .. Flour.Feelings.Read(Now).SelectMany(one => one.Causes.Select(cause => $"{one.Who} of {one.Toward}: {cause.What} since {FlourWords.When(cause.Since)}")),
        $"sacks {Flour.Sacks}, wagon {Game.OnTheWagon}, loaves {Flour.Loaves}, owes {Flour.Owes}, coins {Flour.Coins}, baker {Flour.Now.BakerAt}, smith {Flour.Now.SmithAt}, home {Flour.Now.WagonIsHome}, tree {Flour.TreeLies}",
    ];

    internal void Step(double seconds = 1 / 60d)
    {
        Game.Meanwhile();
        Game.Step((float)seconds, Feet, -Vector3.UnitZ);
        Assert.Empty(Game.Warned);
    }

    internal void To(double day, double hour) => To((day - 1) * FlourMap.Day + hour * FlourMap.Hour);

    /// <summary>Goes on to a moment. The player stays where they are.</summary>
    internal void To(double moment)
    {
        while (moment - Now > 1e-3)
        {
            double left = (moment - Now) / FlourMap.Pace;
            if (dice is null) Rest(left);
            else if (dice.Next(3) == 0) for (int i = dice.Next(1, 40); i > 0 && moment - Now > 1e-3; i--) Step(Math.Min(dice.NextDouble() * .05 + .001, (moment - Now) / FlourMap.Pace));
            else Rest(Math.Min(left, dice.NextDouble() * 150));
            if (dice is not null) SaveAndLoad();
        }
    }

    /// <summary>The same with open eyes all the while.</summary>
    internal void Watch(double day, double hour)
    {
        for (double moment = (day - 1) * FlourMap.Day + hour * FlourMap.Hour; moment - Now > 1e-3;) Step(Math.Min(1 / 30d, (moment - Now) / FlourMap.Pace));
    }

    private void Rest(double seconds)
    {
        Game.Rest(seconds);
        Assert.Empty(Game.Warned);
    }

    /// <summary>Puts something solid on both sides of a point, so that nobody gets by whoever stands there.</summary>
    internal void Narrow(Vector3 at) => WagonPlay.Narrow(world, at);

    internal void Go(Vector3 feet)
    {
        Feet = feet;
        Step(.001);
    }

    /// <summary>Says something to somebody, who has to be there and standing.</summary>
    internal string Say(string who, string topic)
    {
        long before = Game.Happened;
        Assert.Null(Game.Uses.Begin(Game.Player, who, topic));
        Step(.001);
        List<Happening> since = [];
        Game.HappenedSince(before, since);
        return Assert.Single(since, one => one.What == "says").Why!;
    }

    /// <summary>Does something that takes them a while.</summary>
    internal void Do(string thing, string verb)
    {
        Assert.Null(Game.Uses.Begin(Game.Player, thing, verb));
        while (Game.Uses.TryGetUnderway(Game.Player, out _)) Step();
        if (dice is not null) SaveAndLoad();
    }

    /// <summary>Moves so many sacks between the pack and something else.</summary>
    internal void Move(string thing, string verb, ulong many)
    {
        HoldsThings its = verb == "take" ? Holder(thing) : Contents.PackOf(Game.Roster.TryGet(Game.Player, out Rusty.Engine.Entities.Actor? you) ? you : throw new InvalidOperationException())!;
        Assert.Null(Game.Uses.Begin(Game.Player, thing, verb, new Portion(its.Lots.First(lot => lot.Item == WagonGoods.Flour.Id), many)));
        while (Game.Uses.TryGetUnderway(Game.Player, out _)) Step();
        Step(.001);

        HoldsThings Holder(string name) => Game.Contents.TryGet(name, out HoldsThings? holds) ? holds : throw new InvalidOperationException($"{name} isn't here.");
    }

    internal void Kill(ActorOrigin who)
    {
        Game.Harm.Hurt(Game.Of(who), Blow.Everything("a fall"));
        Step(.001);
    }

    internal void SaveAndLoad()
    {
        string text = JsonSerializer.Serialize(Game.Save(), AsJson.Whole);
        Game = new WagonGame(engine, world.Session, play, JsonSerializer.Deserialize<WagonSave>(text, AsJson.Whole), FlourMap.Pace, flour: true);
        Assert.Empty(Game.Warned);
    }

    public void Dispose() => world.Dispose();
}
