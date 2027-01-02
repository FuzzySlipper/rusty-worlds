using System.Numerics;
using Crossroads.Island;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Trade;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Playing;
using Xunit.Abstractions;

namespace Crossroads.Tests.Island;

/// <summary>Where on an island berries grow, deer graze and a chest stands, and that all of it can be had by typing.</summary>
public sealed class IslandWildsTests(ITestOutputHelper output)
{
    [Fact]
    public void Every_island_with_a_trail_gives_something()
    {
        int with = 0;
        foreach (ulong seed in (ulong[])[1, 2, 3, 4, 5, 6])
        {
            IslandLand land = KeptIslands.Land(seed);
            CountryPlaces? its = IslandWilds.Of(land);
            output.WriteLine($"{seed}: {(its is null ? "nothing" : $"{its.Bushes.Count} bushes, deer at {its.Pasture:0} {land.Country(its.Pasture.X, its.Pasture.Z)}")}, {(land.Trail is null ? "no trail" : $"a trail of {land.Trail.Road.Length:0} m")}");
            Assert.Equal(land.Trail is null, its is null);
            if (its is null) continue;
            with++;
            Assert.InRange(its.Bushes.Count, 2, 3);
            Assert.All(its.Bushes.Append(its.Pasture), at =>
            {
                Assert.True(land.Depth(at.X, at.Z) < .3, $"Under water at {at}.");
                Assert.Equal(land.Walks(at.X, at.Z).Height, at.Y, .01);
            });
            // The same land gives the same.
            Assert.Equal(its.Bushes, IslandWilds.Of(land)!.Bushes);
        }
        Assert.True(with >= 2);
    }

    [Fact]
    public void One_shoots_a_deer_saves_and_finds_it_there()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        host.Call(_ => Assert.True(On(stage).GoToLand(Countryside.Deer)));
        Loaded.Wait(host, () => stage);
        (string deer, Vector3 lies) = host.Call(_ =>
        {
            stage.Play.Waits = true;
            // Only for somebody who types is it worked out what they see.
            stage.Typist = new Typist(stage);
            Pass(stage, 1);
            Countryside country = On(stage).Life.Trade.Country;
            Assert.Equal(Countryside.Herd, country.Alive.Count());
            // In the village nobody shoots, and at the dog neither.
            Assert.Equal("You only shoot at animals here, and not at the dog.", stage.Ask(new("shoot", "dog"))?.Why);
            string seen = stage.Sight.InView.ToArray().First(thing => thing.Sort == Countryside.Deer).Name;
            Do(stage, new("shoot", seen));
            ActorId dead = Assert.Single(country.Dead);
            Assert.Null(stage.Ask(new("save")));
            return (On(stage).Life.NameOf(dead), On(stage).Life.Roster.StandingOf(dead).Feet);
        });
        host.Call(_ => stage.Start("street"));
        host.Call(_ => Assert.Null(stage.Ask(new("load", To: Saves.ByHand))));
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            Pass(stage, 1);
            Countryside country = On(stage).Life.Trade.Country;
            ActorId dead = Assert.Single(country.Dead);
            Assert.Equal((deer, lies), (On(stage).Life.NameOf(dead), On(stage).Life.Roster.StandingOf(dead).Feet));
            Assert.Equal(Countryside.Herd - 1, country.Alive.Count());
            stage.Dispose();
        });
    }

    /// <summary>The chest stands where somebody at the end of the trail reaches it, and so does a bush from beside it.</summary>
    [Theory]
    [InlineData(Countryside.Chest, "search")]
    [InlineData(Countryside.Bush, "pick")]
    public void One_gets_to_it_and_has_something_of_it(string what, string verb)
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        host.Call(_ => Assert.True(On(stage).GoToLand(what)));
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            stage.Play.Waits = true;
            // Only for somebody who types is it worked out what they see.
            stage.Typist = new Typist(stage);
            Pass(stage, 1);
            // The key for using things means it at once, without another look down.
            Assert.Null(stage.Actions.WouldRefuse(new("use")));
            stage.Hands!.Pointing.Look(stage.Player.Gaze);
            Assert.StartsWith($"{what}.", stage.Hands.Pointing.At?.Id);
            string name = stage.Sight.Known.Where(one => one.Thing.Sort == what).MinBy(one => Vector3.Distance(one.Thing.Feet, stage.Player.Feet)).Thing.Name;
            Do(stage, new("go", name));
            Do(stage, new(verb, name));
            stage.Dispose();
        });
    }

    private static IslandScene On(Stage stage) => (IslandScene)stage.Scene;
    private static void Pass(Stage stage, double seconds) => Do(stage, new("wait", Much: seconds));

    /// <summary>Asks for something and has it done to the end.</summary>
    private static void Do(Stage stage, Asked asked)
    {
        Assert.Null(stage.Ask(asked)?.Why);
        for (int i = 0; i < 20_000 && stage.Step(default, 1 / 60f); i++) { }
    }
}
