using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>What a player in Crossroads knows of what is round them, in the scenes themselves.</summary>
public sealed class SeenTests
{
    private const float Step = 1f / 60;

    public static TheoryData<string, string> First => new()
    {
        { "room", "" },
        { "containers", "chest corpse" },
        { "walking", "corridor door" },
        { "walking-pushed", "corridor door" },
        { "village", "gateway stall" },
        { "village-mortal", "gateway stall" },
        { "raid", "gateway stall" },
    };

    /// <summary>No two things have one name, which looking would refuse, and to look and listen at every step changes nothing in the game.</summary>
    [Theory]
    [MemberData(nameof(First))]
    public void Every_scene_says_what_is_in_it_and_is_none_the_different_for_it(string scene, string seen)
    {
        string[] stood = [Lived(true), Lived(false)];
        Assert.Equal(stood[0], stood[1]);

        string Lived(bool looks)
        {
            string all = "";
            Play(scene, stage =>
            {
                List<Fact> facts = [];
                for (int step = 0; step < 900; step++)
                {
                    stage.Step(new(step % 300 < 100 ? new Vector2(0, 1) : default, false, false, false, false, false, false, Vector2.Zero, Vector2.Zero), Step);
                    if (!looks) continue;
                    stage.Sight.Look(stage.Player.Eyes, stage.Played);
                    string[] names = [.. stage.Sight.Known.Select(one => one.Thing.Name)];
                    Assert.Empty(seen.Split(' ', StringSplitOptions.RemoveEmptyEntries).Except(names));
                    foreach (Thing thing in stage.Sight.InView) stage.Scene.Describe(thing.Name, facts);
                    stage.Scene.Here(facts);
                }
                all = Window.All(stage);
            });
            return all;
        }
    }

    /// <summary>
    /// The player stands inside, well to the side of the gateway, and later outside. Of the wolves and the deer beyond the wall
    /// there is no word until one can be seen through the gateway or past its end, which is worked out here with a ruler.
    /// </summary>
    [Fact]
    public void Nobody_behind_the_wall_is_mentioned_until_they_come_out() => Play("village", stage =>
    {
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        stage.Player.Place(new(12, .02f, 7), 0);
        HashSet<string> seen = [];
        int hidden = 0;
        for (int step = 0; step < 1200; step++)
        {
            if (step == 900)
            {
                Assert.True(hidden > 3000, $"{hidden} times someone was behind the wall.");
                Assert.DoesNotContain(stage.Sight.Known, one => one.Thing.Name.StartsWith("wolf"));
                stage.Player.Place(new(8, .02f, -2), 0);
            }
            stage.Step(default, Step);
            stage.Sight.Look(stage.Player.Eyes, stage.Played);
            string[] wild = [.. village.Roster.Here.Select(village.NameOf).Where(name => name.StartsWith("wolf") || name.StartsWith("deer"))];
            foreach (string name in wild)
            {
                if (stage.Sight.Sees(name)) seen.Add(name);
                Vector3 feet = village.Roster.StandingOf(village.Called(name)!.Value).Feet, eyes = stage.Player.Eyes;
                if (eyes.Z < 0) continue;
                float through = eyes.X + (feet.X - eyes.X) * (eyes.Z / (eyes.Z - feet.Z));
                if (feet.Z > -1 || through is > -2.5f and < 2.5f) continue;
                hidden++;
                Assert.False(stage.Sight.Sees(name), $"{name} at {feet} is seen from {eyes} through the wall.");
            }
            foreach (Noticed noticed in stage.Sight.News)
                foreach (string name in wild)
                    if (noticed.Happening.Said.Contains(name)) Assert.Contains(name, seen);
        }
        Assert.Contains(seen, name => name.StartsWith("wolf"));
    });

    /// <summary>The den's door is shut and the beasts are behind it, so there is nothing to be seen of them until it opens.</summary>
    [Fact]
    public void A_shut_door_hides_what_is_behind_it() => Play("walking", stage =>
    {
        Assert.Equal("corridor door", Seen());
        Assert.Null(stage.Ask(new("door")));
        Assert.Equal("beast-2 beast-5 corridor door", Seen());
        Assert.Null(stage.Ask(new("door")));
        Assert.Equal("corridor door", Seen());

        string Seen()
        {
            stage.Step(default, Step);
            stage.Sight.Look(stage.Player.Eyes, 0);
            return string.Join(' ', stage.Sight.InView.ToArray().Select(thing => thing.Name).Order());
        }
    });

    private static void Play(string scene, Action<Stage> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), scene);
            play(stage);
        });
    }
}
