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
        host.Call(_ => stage.Start("room"));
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
            // Everybody but Kaya, or whoever else it was, has decided something in the end.
            Assert.Equal(11, On(stage).Life.Answers.Tells().Count());
            for (int i = 0; i < 20; i++) stage.Scene.Written();
            long began = Stopwatch.GetTimestamp();
            string now = stage.Scene.Written()!;
            output.WriteLine($"A save of {now.Length / 1024f:0} KB takes {Stopwatch.GetElapsedTime(began).TotalMilliseconds:0.00} ms.");
            stage.Dispose();
        });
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
