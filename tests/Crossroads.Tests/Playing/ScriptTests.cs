using System.Numerics;
using System.Text.Json;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Village;
using Crossroads.Walking;
using Crossroads.Words;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>Each scene played from its script, and what a script promises.</summary>
public sealed class ScriptTests
{
    public static TheoryData<string> Names => new(SceneList.All.Select(scene => scene.Name));

    /// <summary>
    /// It goes as the script expects. The same game left in the middle has written the same up to there, and another goes on from that to
    /// the same end: after every command everything in the world is the same to the last digit. Half way through the raid is a fight.
    /// </summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void Every_scene_goes_as_its_script_expects_and_the_same_again_from_the_script_of_a_game_left_in_the_middle(string scene)
    {
        string[] lines = Script(scene);
        Assert.Equal($"start {scene}", lines[0]);
        Assert.Contains(lines, line => line.StartsWith("expect "));
        string[] whole = Play(lines, marks: true), half = Play(lines[..(lines.Length / 2)], marks: true);
        Assert.True(whole.Count(line => line.StartsWith("= ")) >= lines.Count(line => !line.StartsWith("expect ")), string.Join('\n', whole));
        Assert.Equal(whole[..half.Length], half);
        // Up to the middle it is only played, and from there on it also has to come to each of the marks.
        Assert.Equal(whole, Play([.. half.Where(line => !line.StartsWith("= ")), .. whole[half.Length..]], marks: true));
    }

    /// <summary>The crossings of the parish, to watch in a window with <c>scripts/play.sh watch</c>: its doors, what its ruin remembers, and every other way to get somewhere.</summary>
    [Theory]
    [InlineData("parish-doors")]
    [InlineData("parish-remembers")]
    [InlineData("parish-far")]
    public void The_parishs_crossings_go_as_their_scripts_expect(string script) => Play(Script(script), marks: false);

    /// <summary>A whole visit to the shop of the old village: the way there, the prices, buying, selling, swapping, stealing, and all of it again after a save.</summary>
    [Fact]
    public void A_visit_to_the_shop_goes_as_its_script_expects() => Play(Script("shop"), marks: false);

    /// <summary>The second of the two games that decide whether a small fight can go on without the player. The first is the causeway's own script.</summary>
    [Fact]
    public void A_shot_that_comes_down_far_away_goes_as_its_script_expects() => Play(Script("causeway-far"), marks: false);

    /// <summary>A ring that is taken, put down in the street, cleared away in the morning and gone the day after, and what the well tells of it each time.</summary>
    [Fact]
    public void What_became_of_the_lost_ring_goes_as_its_script_expects() => Play(Script("lost-ring"), marks: false);

    /// <summary>The letter without you, and the letter burnt and sold. Brought to her it is the scene's own script.</summary>
    [Theory]
    [InlineData("letter-no")]
    [InlineData("letter-lost")]
    public void The_letter_goes_as_its_other_scripts_expect(string script) => Play(Script(script), marks: false);

    /// <summary>The clerk's note with the bell's rope cut. With the bells it is the scene's own script.</summary>
    [Fact]
    public void With_the_rope_cut_the_clerks_note_goes_as_its_script_expects() => Play(Script("note-cut"), marks: false);

    /// <summary>The downpour with the storm pushed away. As it comes it is the scene's own script.</summary>
    [Fact]
    public void With_the_storm_pushed_away_the_downpour_goes_as_its_script_expects() => Play(Script("downpour-pushed"), marks: false);

    /// <summary>Player road travel on the 84 m bent wagon road: both directions, halt, wait, reload, reverse, and stepping down midway.</summary>
    [Fact]
    public void Road_travel_on_the_wagon_road_goes_as_its_script_expects() => Play(Script("wagon-travel"), marks: false);

    /// <summary>Multi-leg routing, mid-leg rain, hidden closed deck discovery, detour via footpath, reload at the fork, and destination change.</summary>
    [Fact]
    public void Road_routing_on_the_wagon_network_goes_as_its_script_expects() => Play(Script("wagon-routes"), marks: false);

    /// <summary>Stepping into a road meeting on the wagon road, taking 6 sacks, reloading at the offer, mid-meeting, and after parting, and delivering the remaining 8 once.</summary>
    [Fact]
    public void Road_meeting_on_the_wagon_road_goes_as_its_script_expects() => Play(Script("wagon-meeting"), marks: false);

    /// <summary>Seeing the wagon, losing it behind the bend, reading an old report, finding tracks at the bend, reloading, and seeing it again.</summary>
    [Fact]
    public void Road_sightings_on_the_wagon_road_goes_as_its_script_expects() => Play(Script("wagon-sightings"), marks: false);

    /// <summary>Whoever has the yard's wall before them hears the gun, and is told of no gun that they saw.</summary>
    [Fact]
    public void A_gun_that_nobody_sees_is_heard() => Play(["start causeway", "go yard", "wait 30", "wait news", "expect told You hear a gun fire", "expect not told flashes"], marks: false);

    /// <summary>
    /// From the hill the wagon is seen on its way, as it arrives and afterwards, also from a save. Whoever comes to it sees one wagon:
    /// two of that name would stop the game.
    /// </summary>
    [Fact]
    public void A_wagon_far_away_stays_in_sight_when_it_arrives() => Play(
    [
        "start causeway", "go hill", "rest 330", "expect not told is at the store", "expect wagon", "wait 25", "expect told The wagon is at the store", "expect wagon",
        "reload", "expect wagon", "rest 60", "expect wagon", "go yard", "expect wagon", "go store", "expect wagon", "go wagon", "search wagon", "expect came nothing",
    ], marks: false);

    /// <summary>Another key by typing, where nothing is drawn.</summary>
    [Fact]
    public void Keys_change_as_their_script_expects() => Play(Script("keys"), marks: false);

    /// <summary>Venom from a wolf, on an arrow and in a deer, which dies of it while the player is asleep.</summary>
    [Fact]
    public void Venom_goes_as_its_script_expects() => Play(Script("venom"), marks: false);

    /// <summary>What the keeper asks for after a good night, shot on the moor and brought to her stall.</summary>
    [Fact]
    public void The_keepers_venison_goes_as_its_script_expects() => Play(Script("venison"), marks: false);

    /// <summary>The flour that hasn't come: with the road cleared, with a no, and with three sacks carried.</summary>
    [Theory]
    [InlineData("flour")]
    [InlineData("flour-no")]
    [InlineData("flour-sacks")]
    public void The_flour_wagon_goes_as_its_script_expects(string name) => Play(Script(name), marks: false);

    /// <summary>Ten against ten: walking in, striking, loading in the middle of it, and leaving them to it.</summary>
    [Fact]
    public void Ten_against_ten_goes_as_its_script_expects() => Play(Script("skirmish"), marks: false);

    /// <summary>A guard and the player out of breath in turn, and a journey that tires.</summary>
    [Fact]
    public void Breath_goes_as_its_script_expects() => Play(Script("breath"), marks: false);

    /// <summary>Raw venison, a blow at the guard, and the month in the cell that it costs.</summary>
    [Fact]
    public void The_cell_goes_as_its_script_expects() => Play(Script("cell"), marks: false);

    /// <summary>What a save of the village has is the same after going on from it, in the middle of a fight too, and so is what follows from it, twice.</summary>
    /// <summary>Whoever types and watches sees whom they have gone to: from a step off, and in the face.</summary>
    [Fact]
    public void Whoever_has_gone_to_somebody_stands_a_step_off_and_looks_them_in_the_face()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "village");
            stage.Play.Waits = true;
            stage.Typist = new Typist(stage);
            Assert.Null(stage.Typist.Do("go keeper", () => stage.Step(1f / 60)).Refused);
            Assert.True(stage.Sight.Knows("keeper", out Sighting keeper));
            Assert.InRange(Vector3.Distance(stage.Player.Feet, keeper.Thing.Feet), 1.2f, 1.6f);
            Assert.InRange(stage.Player.PitchDegrees, -10, 10);
        });
    }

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
                string Saved() => JsonSerializer.Serialize(Village().Save(), AsJson.Whole).Replace("\"Y\":0.01999998", "\"Y\":0");
            });
            return end;
        }
    }

    /// <summary>
    /// Blows under way are kept across a save now, so reloading during a fight loses no attack.
    /// What still has no place in a save (such as a walk cut short) is still named.
    /// </summary>
    [Fact]
    public void A_reload_says_what_it_lost()
    {
        using Game game = new();
        Hold(game, "start raid");
        Assert.Equal("You go on from the save. Nothing that you know of was under way.", Reload());
        Hold(game, "go keeper");
        string[] lost = [.. Enumerable.Range(0, 30).Select(_ => { Hold(game, "wait 0.2"); return Reload(); }).Where(came => came.Contains("is lost"))];
        Assert.Empty(lost);
        Hold(game, "start raid");
        Hold(game, "wait 2");
        Hold(game, "go stall");
        Hold(game, "wait 2");
        Hold(game, "go raider-2");
        Assert.Equal("You go on from the save. This was under way, and is lost: walking.", Reload());

        string Reload() => game.Do("reload").Came!;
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

    /// <summary>One die more for a sword leaves the first one, and whether the blow hits, as they were.</summary>
    [Fact]
    public void Every_question_about_a_blow_has_a_roll_of_its_own()
    {
        MortalRules rules = new(seed: 7);
        List<double> second = [];
        for (int number = 0; number < 600; number++)
        {
            double? bite = rules.Hurts("teeth", "guard", "raider-1", number), cut = rules.Hurts("sword", "guard", "raider-1", number);
            Assert.Equal(bite is null, cut is null);
            if (cut - bite is double other) second.Add(other);
        }
        Assert.All(Enumerable.Range(1, 6), face => Assert.InRange(second.Count(shown => shown == face), 60, 120));
    }

    /// <summary>What decides the next step is in the mark, also when nobody sees it: a pause, or how long until a beast can strike again.</summary>
    [Fact]
    public void The_worlds_mark_goes_by_everything_that_decides_what_comes_next()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "walking-pushed");
            for (int i = 0; i < 30; i++) stage.Step(1f / 60);
            Assert.Equal(Mark(), Mark());
            HashSet<string> marks = [Mark()];
            stage.Paused = true;
            Assert.True(marks.Add(Mark()));
            stage.Paused = false;
            Assert.False(marks.Add(Mark()));
            stage.Play.Waits = true;
            Assert.True(marks.Add(Mark()));
            stage.Play.Waits = false;
            ((WalkingScene)stage.Scene).Pack[2].UntilStrike = .5f;
            Assert.True(marks.Add(Mark()));

            string Mark() => ((ITypedGame)stage).Everything();
        });
    }

    internal static string[] Script(string scene) => Lines(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "scripts", $"{scene}.txt")));

    /// <summary>The lines of a script that aren't comments.</summary>
    internal static string[] Lines(string script) => [.. script.Split('\n', StringSplitOptions.TrimEntries).Where(line => line is not ("" or ['#', ..]))];

    private static string[] Lines(Game game) => Lines(string.Join('\n', game.Script));

    /// <summary>Plays a script in a game of its own, in which everything has to be as it says, and returns the one that game writes.</summary>
    private static string[] Play(string[] lines, bool marks)
    {
        using Game game = new(marks);
        foreach (string line in lines) Hold(game, line);
        return Lines(game);
    }

    private static void Hold(Game game, string line)
    {
        string? fault = ScriptRun.Fault(game.Do(line));
        Assert.True(fault is null, $"{line}: {fault}");
    }
}
