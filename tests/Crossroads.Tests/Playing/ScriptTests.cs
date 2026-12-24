using System.Text.Json;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Village;
using Crossroads.Words;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>Each scene played from its script, and what a script promises.</summary>
public sealed class ScriptTests
{
    public static TheoryData<string> Names => new(SceneList.All.Select(scene => scene.Name));

    /// <summary>
    /// It goes as the script expects, and the script that game writes of itself plays the same game again: after every command
    /// everything in the world is the same to the last digit.
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void Every_scene_goes_as_its_script_expects_and_twice_the_same(string scene)
    {
        string[] lines = Script(scene);
        Assert.Equal($"start {scene}", lines[0]);
        Assert.Contains(lines, line => line.StartsWith("expect "));
        string[] written = Play(lines, marks: true);
        Assert.True(written.Count(line => line.StartsWith("= ")) >= lines.Count(line => !line.StartsWith("expect ")), string.Join('\n', written));
        Assert.Equal(written, Play(written, marks: false));
    }

    /// <summary>One game is left in the middle, and another goes on from the script it left behind. Half way through the raid is a fight.</summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void A_game_left_in_the_middle_goes_on_the_same_from_its_script(string scene)
    {
        string[] lines = Script(scene), whole = Play(lines, marks: true);
        string[] half = Play(lines[..(lines.Length / 2)], marks: true);
        Assert.Equal(whole[..half.Length], half);
        using Game game = new(marks: true);
        foreach (string line in Lines(string.Join('\n', half)).Where(line => !line.StartsWith("= ")).Concat(lines[(lines.Length / 2)..])) Hold(game, line);
        Assert.Equal(whole, Lines(game.Script));
    }

    /// <summary>What a save of the village has is the same after going on from it, in the middle of a fight too, and so is what follows from it, twice.</summary>
    [Fact]
    public void The_villages_own_save_can_be_gone_on_from_in_the_middle_of_a_fight()
    {
        string[] ends = [After(), After()];
        Assert.Equal(ends[0], ends[1]);

        static string After()
        {
            string end = "";
            using EngineTestHost host = EngineTestHost.Create();
            host.Call(engine =>
            {
                using Stage stage = new(engine, new PlayerTuning(), "raid");
                stage.Play.Waits = true;
                stage.Typist = new Typist(stage);
                Do("go keeper");
                Do("wait 3");
                Do("shoot raider-6");
                Crossroads.Village.Village before = Village();
                Assert.Contains(before.Roster.Here, who => before.Roster.StandingOf(who).Fate == RustyWorlds.Actors.Fate.Down);
                (string saved, string player, int raiders) = (Saved(), $"{stage.Player.Feet}", before.Raiders.Count);
                Assert.Null(stage.Ask(new("reload")));
                Assert.NotSame(before, Village());
                Assert.Equal((saved, raiders), (Saved(), Village().Raiders.Count));
                // What they had been told of isn't told again, and what they knew they still know.
                Answer answer = Do("wait 0.1");
                Assert.DoesNotContain(answer.Happened, told => told.Said.StartsWith("guard goes down"));
                Assert.Contains(answer.Now.Sees.Concat(answer.Now.Knows), one => one.Name == "guard");
                for (int i = 0; i < 60 && Village().Raiders.Count > 0; i++) Do("wait 30");
                Assert.Empty(Village().Raiders);
                end = ((ITypedGame)stage).Everything();

                Answer Do(string line)
                {
                    Answer came = stage.Typist!.Do(line, () => stage.Step(1f / 60));
                    Assert.True(came.Refused is null, $"{line}: {came.Refused?.Why}");
                    return came;
                }

                Crossroads.Village.Village Village() => ((VillageScene)stage.Scene).Village;
                // The player's body is kept a hair's breadth over the floor, and comes back onto the floor itself.
                string Saved() => JsonSerializer.Serialize(Village().Save(), new JsonSerializerOptions { IncludeFields = true }).Replace("\"Y\":0.01999998", "\"Y\":0");
            });
            return end;
        }
    }

    /// <summary>Dice go by whose blow it is and how many they have struck, so a load changes no roll and neither does somebody else's blow.</summary>
    [Fact]
    public void Each_ones_dice_are_their_own_and_go_by_their_blows()
    {
        MortalRules rules = new(seed: 7), same = new(seed: 7);
        double?[] wolf = [.. Enumerable.Range(0, 400).Select(number => rules.Hurts("teeth", "deer", "wolf-1", number))];
        Assert.Equal(wolf, Enumerable.Range(0, 400).Select(number => { same.Hurts("sword", "guard", "raider-1", number); return same.Hurts("teeth", "deer", "wolf-1", number); }));
        Assert.NotEqual(wolf, Enumerable.Range(0, 400).Select(number => rules.Hurts("teeth", "deer", "wolf-2", number)));
        // Fair dice: every face comes up about as often as it should.
        double[] hits = [.. wolf.OfType<double>()];
        Assert.Equal(400, hits.Length);
        Assert.All(Enumerable.Range(1, 6), face => Assert.InRange(hits.Count(hit => hit == face), 40, 95));
        Assert.InRange(Enumerable.Range(0, 400).Count(number => rules.Hurts("sword", "guard", "raider-1", number) is null), 25, 60);
    }

    internal static string[] Script(string scene) => Lines(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "scripts", $"{scene}.txt")));

    /// <summary>The lines of a script that aren't comments.</summary>
    internal static string[] Lines(string script) => [.. script.Split('\n', StringSplitOptions.TrimEntries).Where(line => line is not ("" or ['#', ..]))];

    /// <summary>Plays a script in a game of its own, in which everything has to be as it says, and returns the one that game writes.</summary>
    private static string[] Play(string[] lines, bool marks)
    {
        using Game game = new(marks);
        foreach (string line in lines) Hold(game, line);
        return Lines(game.Script);
    }

    private static void Hold(Game game, string line)
    {
        string? fault = Table.Fault(game.Do(line));
        Assert.True(fault is null, $"{line}: {fault}");
    }
}
