using System.Diagnostics;
using System.Numerics;
using Crossroads.Island;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Towns;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Playing;
using Xunit.Abstractions;

namespace Crossroads.Tests.Island;

/// <summary>An island is saved in the words a player types, and one goes on from that as from any other scene.</summary>
public sealed class IslandSaveTests(ITestOutputHelper output)
{
    /// <summary>You fire at the well, save while they run, go off to another scene and come back: you stand there, crouched, with the dog where it was and the villagers in the middle of it.</summary>
    [Fact]
    public void One_goes_on_in_the_middle_of_the_village()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        host.Call(_ => Assert.True(On(stage).GoToVillage()));
        Loaded.Wait(host, () => stage);
        (string text, string where, Vector3 feet, Vector3 dog, string[] stood, string[] went) = host.Call(_ =>
        {
            stage.Play.Waits = true;
            Assert.Null(stage.Ask(new("crouch")));
            Pass(stage, "wait", 1);
            Assert.Null(stage.Ask(new("fire")));
            Pass(stage, "wait", 8);
            Assert.Null(stage.Ask(new("save")));
            Assert.StartsWith("Saved: ", ((ITypedGame)stage).Outcome);
            Assert.NotEmpty(On(stage).Life.Answers.Tells());
            return (stage.Saves.In(Saves.ByHand)!.Text, stage.Scene.Where!, stage.Player.Feet, On(stage).Dog!.Feet, Stood(stage), On(stage).Life.Talk.Went().ToArray());
        });
        output.WriteLine($"{where}: {text.Length / 1024f:0} KB");
        host.Call(_ => stage.Start("street"));
        host.Call(_ => Assert.Null(stage.Ask(new("load", To: Saves.ByHand))));
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            Assert.Equal(("island", where), (stage.Name, stage.Scene.Where));
            Assert.True(Vector3.Distance(feet, stage.Player.Feet) < .05f, $"They stood at {feet} and are at {stage.Player.Feet}.");
            Assert.True(stage.Scene.PlayerCrouches && stage.Player.Crouched);
            Assert.Equal(dog, On(stage).Dog!.Feet);
            Assert.Equal(went, On(stage).Life.Talk.Went());
            Pass(stage, "wait", 1);
            Assert.True(On(stage).Life.IsHere);
            output.WriteLine(string.Join('\n', stood.Zip(Stood(stage)).Select(pair => $"{pair.First}, and after loading {pair.Second}")));
            Pass(stage, "wait", 60);
            // Everybody but Kaya, or whoever else it was, has decided something in the end, and so has whoever has come from the farms.
            Assert.Equal(On(stage).Life.People.Count - 1, On(stage).Life.Answers.Tells().Count());
            for (int i = 0; i < 20; i++) stage.Scene.Written();
            long began = Stopwatch.GetTimestamp();
            string now = stage.Scene.Written()!;
            output.WriteLine($"A save of {now.Length / 1024f:0} KB takes {Stopwatch.GetElapsedTime(began).TotalMilliseconds:0.00} ms.");
            stage.Dispose();
        });
    }

    /// <summary>
    /// Whoever walks away sees the villagers until they are 280 m off, and whoever comes only from 220 m on. In between a save has to say
    /// which of the two it is.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Between_near_and_far_it_stays_as_it_was(bool isLeaving)
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        if (isLeaving) host.Call(_ => Assert.True(On(stage).GoToVillage()));
        else host.Call(_ => On(stage).Brings(Off(stage, 400), 0));
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            stage.Play.Waits = true;
            Pass(stage, "wait", 1);
            Assert.Equal(isLeaving, On(stage).Life.IsHere);
            On(stage).Brings(Off(stage, 250), 0);
        });
        Loaded.Wait(host, () => stage);
        string[] stood = host.Call(_ =>
        {
            Pass(stage, "wait", 2);
            Assert.Equal(isLeaving, On(stage).Life.IsHere);
            string[] before = isLeaving ? Stood(stage) : [];
            stage.Reload();
            return before;
        });
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            // One step alone, which has them there and moves nobody yet.
            stage.Play.Waits = false;
            stage.Step(default, 1 / 60f);
            Assert.Equal(isLeaving, On(stage).Life.IsHere);
            if (isLeaving) Assert.Equal(stood, Stood(stage));
            stage.Dispose();
        });
    }

    // On dry land so far from the middle of the village, and on the side where the other one isn't nearer.
    private static Vector3 Off(Stage stage, float metres)
    {
        IslandLand land = On(stage).Land!;
        Vector3 middle = On(stage).Life.Laid!.Middle;
        return Enumerable.Range(0, 72).Select(i => middle + metres * new Vector3(MathF.Cos(i * MathF.Tau / 72), 0, MathF.Sin(i * MathF.Tau / 72)))
            .Where(at => land.Walks(at.X, at.Z) is var (height, level) && height > level + 1 && land.At(at.X, at.Z).Slope < .4)
            .Where(at => On(stage).Life.Standing.All(town => Vector3.Distance(at, town.Middle) > metres - 1))
            .Select(at => at with { Y = (float)land.Walks(at.X, at.Z).Height }).First();
    }

    /// <summary>On the bridge one is as high as one was, and an island that is still being made can be saved as well.</summary>
    [Fact]
    public void One_goes_on_on_the_bridge_and_on_the_way_to_another_island()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        Vector3 bridge = host.Call(_ =>
        {
            IslandLand land = On(stage).Land!;
            var over = land.Trail!.Road.Crossings[0];
            Vector3 middle = new((float)(over.From.X + over.To.X) / 2, 0, (float)(over.From.Z + over.To.Z) / 2);
            middle.Y = (float)land.Trail.Deck(middle.X, middle.Z)!.Value;
            On(stage).Brings(middle, 1);
            return middle;
        });
        Loaded.Wait(host, () => stage);
        host.Call(_ => stage.Reload());
        Loaded.Wait(host, () => stage);
        host.Call(_ => Assert.Equal(bridge.Y, stage.Player.Feet.Y, .05));
        // Nothing is there of the next one yet, and the hour goes on.
        double hour = host.Call(_ =>
        {
            Assert.Null(On(stage).PassTo(15).Not);
            Assert.Null(stage.Ask(new("island", Much: 2)));
            Assert.True(stage.Scene.Loads);
            stage.Reload();
            Assert.True(stage.Scene.Loads);
            stage.Reload();
            return 15d;
        });
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            Assert.Equal((2ul, hour), (On(stage).Seed, Math.Round(On(stage).Life.Hour, 3)));
            Assert.Equal(On(stage).Land!.Start.X, stage.Player.Feet.X, .5);
            Assert.True(On(stage).Life.Laid is null || On(stage).Life.Reasons.Now(On(stage).Life.People[0], On(stage).Life.Clock.Now) is not null);
            stage.Dispose();
        });
    }

    private static IslandScene On(Stage stage) => (IslandScene)stage.Scene;
    private static string[] Stood(Stage stage) => [.. On(stage).Life.People.Select(who => $"{On(stage).Life.NameOf(who)} at {On(stage).Life.Roster.StandingOf(who).Feet}")];

    private static void Pass(Stage stage, string line, double much)
    {
        Assert.Null(stage.Ask(new(line, Much: much)));
        for (int i = 0; i < 20_000 && stage.Step(default, 1 / 60f); i++) { }
    }
}
