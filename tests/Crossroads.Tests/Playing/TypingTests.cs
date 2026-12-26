using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Words;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>Crossroads played by typing: when a command stops, what it tells, and the program that stays open.</summary>
public sealed class TypingTests
{
    /// <summary>
    /// Out of the gate and to the wolves. Each wolf stops the walk once, when it comes into view, and never by still being there.
    /// Later they bite, and each time that stops what is going on.
    /// </summary>
    [Fact]
    public void Going_stops_when_a_wolf_first_comes_into_view_and_when_it_bites_but_not_because_it_is_still_there()
    {
        using Game game = new();
        game.Do("start village");
        Dictionary<string, double> seen = [];
        int bites = 0, inPeace = 0;
        // To the gateway, then on northwards, and on until the wolves have found them.
        for (int i = 0; i < 80 && bites < 3; i++)
        {
            Answer before = game.Do("look"), answer = game.Do(i < 5 ? "go gateway" : i < 8 ? "go north 12" : "wait 5");
            Assert.True(answer.Refused is null, answer.Refused?.Why);
            foreach (Alert alert in answer.New)
            {
                if (alert.Kind == AlertKind.Hostile)
                {
                    Assert.False(seen.TryGetValue(alert.Who!, out double last) && before.Now.Played - last < 5, $"{alert.Who} was in view just before, and stops them at {answer.Now.Played}.");
                    Assert.Contains(answer.Now.Sees, one => one.Name == alert.Who && one.Hostile);
                }
                if (alert.Kind == AlertKind.Hurt) bites++;
            }
            Assert.True(!answer.CutShort || answer.New.Count > 0, "It was cut short for no reason.");
            if (!answer.CutShort && answer.Took > 1 && answer.Now.Sees.Any(one => one.Hostile) && before.Now.Sees.Any(one => one.Hostile)) inPeace++;
            foreach (Shown one in answer.Now.Sees) if (one.Hostile) seen[one.Name] = answer.Now.Played;
        }
        Assert.Equal(["wolf-1", "wolf-2"], seen.Keys.Order());
        Assert.True(bites >= 3 && inPeace >= 2, $"{bites} bites, and {inPeace} commands that ended by themselves with a wolf in view.");
    }

    /// <summary>What is eaten takes as long in a pause as in play, and the answer comes when it is over. It wasn't cut short, and is paused again.</summary>
    [Fact]
    public void Eating_in_a_pause_takes_as_long_as_in_play_and_nothing_cuts_it_short()
    {
        using Game game = new();
        Answer inPlay = Eats(false), paused = Eats(true);
        Assert.Equal((null, 2d, false), (paused.Refused, paused.Took, paused.CutShort));
        Assert.Equal((inPlay.Took, inPlay.Came, inPlay.CutShort), (paused.Took, paused.Came, paused.CutShort));
        Assert.Equal((null, "the pause key"), (inPlay.Now.HeldBy, paused.Now.HeldBy));

        Answer Eats(bool pauses)
        {
            foreach (string line in (string[])["start street", "go bag", "take bag", .. pauses ? ["pause"] : (string[])[]])
            {
                Refusal? no = game.Do(line).Refused;
                Assert.True(no is null, $"{line}: {no?.Why}");
            }
            return game.Do("eat bread");
        }
    }

    /// <summary>
    /// Whoever an answer names in what happened, on the map, on offer or in a refusal is among those it says they see or have seen.
    /// That nobody comes to be seen through a wall is measured in <see cref="SeenTests"/>.
    /// </summary>
    [Fact]
    public void Nobody_is_named_before_they_were_seen()
    {
        using Game game = new();
        HashSet<string> seen = [];
        string[] all = ["wolf-1", "wolf-2", "deer-1", "deer-2", "deer-3", "deer-4", "deer-5", "deer-6", "cousin"];
        int hidden = 0;
        foreach (string line in (string[])["start village", "map", "go folk-2", "wait 10", "strike wolf-1", "look deer-3", "help", "go inn-door", "wait 20", "map", "go gateway", "go gateway", "go gateway", "map", "look"])
        {
            Answer answer = game.Do(line);
            foreach (Shown one in answer.Now.Sees.Concat(answer.Now.Knows)) seen.Add(one.Name);
            string told = AnswerWords.Json(answer with { Asked = "", Refused = answer.Refused is null ? null : answer.Refused with { Why = "" } }) + AnswerWords.Of(answer with { Refused = null });
            foreach (string name in all.Except(seen))
            {
                hidden++;
                Assert.False(told.Contains(name), $"{line}: {name} is named and was never seen.\n{told}");
            }
        }
        Assert.True(hidden > 40, $"{hidden}");
        Assert.Contains(seen, name => name.StartsWith("wolf"));
    }

    /// <summary>Looking round is work for whoever reads. With nobody at the keyboard of a typed game no step does any.</summary>
    [Theory]
    [InlineData("raid")]
    [InlineData("walking")]
    public void An_ordinary_game_never_looks_about_for_anyone(string scene)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), scene);
            for (int i = 0; i < 300; i++) stage.Step(new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero), 1f / 60);
            Assert.Empty(stage.Sight.Known);
            Assert.Equal((default, 0), (stage.Sight.Eyes, stage.Sight.Noticed));
        });
    }

    [Theory]
    [InlineData("village", "go wolf-1", RefusalKind.NothingByThatName)]
    [InlineData("village", "go folk", RefusalKind.WhichOne)]
    [InlineData("village", "strike keeper", RefusalKind.TooFar)]
    [InlineData("village", "go keeper 3", RefusalKind.NoSuchCommand)]
    [InlineData("village", "attack keeper", RefusalKind.NoSuchCommand)]
    [InlineData("village", "invite keeper", RefusalKind.TooFar)]
    [InlineData("village", "travel", RefusalKind.TooFar)]
    [InlineData("village", "strike gateway", RefusalKind.AgainstTheRules)]
    [InlineData("containers", "take", RefusalKind.TooFar)]
    [InlineData("containers", "take chest 3", RefusalKind.NoSuchCommand)]
    [InlineData("walking", "reload", RefusalKind.AgainstTheRules)]
    [InlineData("walking", "save", RefusalKind.AgainstTheRules)]
    public void A_refusal_says_of_which_kind_it_is_and_nothing_has_changed(string scene, string line, RefusalKind kind)
    {
        using Game game = new(marks: true);
        game.Do($"start {scene}");
        Answer before = game.Do("wait 0.5"), refused = game.Do(line), after = game.Do($"= {before.Print}");
        Assert.Equal((kind, 0.0), (refused.Refused?.Kind, refused.Took));
        Assert.True(after.Holds, after.Came);
        Assert.Contains($"\"kind\":\"{char.ToLowerInvariant($"{kind}"[0])}{$"{kind}"[1..]}\"", AnswerWords.Json(refused));
    }

    /// <summary>Whether or not a scene has things to use, a program gets what can be done with something as whole lines.</summary>
    [Theory]
    [InlineData("containers", "chest", "take chest, stow chest")]
    [InlineData("street", "barrel", "open barrel, kick barrel")]
    public void What_can_be_done_with_a_thing_comes_as_lines_to_type(string scene, string thing, string lines)
    {
        using Game game = new();
        game.Do($"start {scene}");
        game.Do("wait 0.5");
        Answer answer = game.Do($"deal with {thing}");
        Assert.Equal((null, 0.0, lines), (answer.Refused, answer.Took, string.Join(", ", answer.Offers!.Select(one => one.Line))));
        Assert.All(answer.Offers!, one => Assert.Equal(one.Refused, game.Do(one.Line).Refused?.Why));
        Assert.Contains($"\"offers\":[{{\"line\":\"{answer.Offers![0].Line}\"", AnswerWords.Json(answer));
        Assert.Null(game.Do("look").Offers);
    }

    /// <summary>What the first small models that played took wrongly or asked about, each in the words that tell it now.</summary>
    [Theory]
    [InlineData("room", "You see no way further in that direction.", "go north")]
    [InlineData("room", "You are ready already, and no time has passed.", "wait ready")]
    [InlineData("room", "You can say: look post.", "help post")]
    [InlineData("room", "  jump: Jumps.", "help jump")]
    [InlineData("room", "You jump, and land again.", "jump")]
    [InlineData("room", "You look north, 30 degrees up.", "turn up 30")]
    [InlineData("room", "Something is in the way there.", "hold left 5")]
    [InlineData("room", "There is no command 'touch' here.", "touch post")]
    [InlineData("room", "You can say: post, north, north-east,", "go wall")]
    [InlineData("room", "The world is paused. Another 'pause' ends that.", "pause")]
    [InlineData("room", "Not done, and no time has passed: The world is held by the pause key.", "pause", "go north 2")]
    [InlineData("room", "The pause is over. The world waits for you.\nNow", "pause", "go north 2", "pause")]
    [InlineData("raid", "You meant raider-5, but someone else was in the way.", "shoot raider-5")]
    [InlineData("village", "It is an animal, and it lives. Once it is dead, you can search it.\nYou can: shoot deer-1, go deer-1.", "go gateway", "go gateway", "deal with deer-1")]
    [InlineData("containers", "You can't pick one thing out. From the chest you get the next kind of thing, and from the corpse all you can carry.\nYou can say: chest, corpse.", "go corpse", "take lantern")]
    [InlineData("containers", "You can only put in apples, two at a time.", "go chest", "stow torches")]
    [InlineData("room", "This scene is never saved, so there is nothing to go on from.", "reload")]
    [InlineData("room", "This scene is never saved.", "save")]
    [InlineData("room", "There are no saved games.", "saves")]
    [InlineData("village", "mine: village, by hand, after 0:00 of play.", "save", "saves")]
    [InlineData("room", "A bare room with a post in it", "start room")]
    [InlineData("village", "As expected: health over 0.5.", "expect health over 0.5")]
    [InlineData("village", "Not as expected: health under 0.5.", "expect health under 0.5")]
    [InlineData("containers", "The chest is 3.8 m away, and you have to be beside it.", "take chest")]
    [InlineData("containers", "You can say: go chest, go corpse.", "stow")]
    [InlineData("walking", "Someone stands in the doorway, and the door can't shut until it is clear.", "door", "go door", "go door", "go door", "door")]
    [InlineData("village", "'deal' can't be done to stall.", "go keeper", "deal stall")]
    [InlineData("village", "Still under way: your arrow.", "go gateway", "shoot")]
    [InlineData("village", "You carry your sword and bow, and 3 bandage.", "look")]
    [InlineData("raid", " m from gateway.", "go gateway")]
    [InlineData("village", "keeper: invite.", "deal with keeper")]
    [InlineData("village", "keeper: part.", "go keeper", "invite keeper", "deal with keeper")]
    public void What_confused_a_player_is_said_in_so_many_words(string scene, string words, params string[] lines)
    {
        using Game game = new();
        string last = AnswerWords.Of(game.Do($"start {scene}"));
        foreach (string line in lines) last = AnswerWords.Of(game.Do(line));
        Assert.Contains(words, last);
    }

    [Fact]
    public void Somebody_who_is_down_is_told_what_gets_them_up()
    {
        using Game game = new();
        foreach (string line in (string[])["start raid", "go stall"]) game.Do(line);
        for (int i = 0; i < 60 && game.Do("expect fate down").Holds != true; i++) game.Do("wait 30");
        Assert.Contains("You can: rest.", AnswerWords.Of(game.Do("rest 1")));
        Assert.StartsWith("You are down. Rest until you can get up.", AnswerWords.Of(game.Do("wait ready")));
        for (int i = 0; i < 60 && game.Do("rest").Refused is not null; i++) game.Do("wait 30");
        Assert.True(game.Do("expect fate alive").Holds);
    }

    /// <summary>
    /// The program as it is run: a game stays open between commands, tells what it was asked, writes its script and its log, goes
    /// on from a script, and closes itself when it is left alone.
    /// </summary>
    [Fact]
    public void A_game_stays_open_between_commands_and_closes_itself_when_left_alone()
    {
        string folder = Directory.CreateTempSubdirectory("cw").FullName;
        try
        {
            string log = Path.Combine(folder, "log");
            Assert.Contains("Now: containers", Run("open", "containers", "--marks", "--log", log));
            Assert.Contains("You are beside chest.", Run("1", "go", "chest"));
            Assert.Contains("You get 4 apple and give 4 coin.", Run("1", "take"));
            // The one coin that is left doesn't buy the next stack, so that isn't offered.
            Assert.Equal("stow", JsonDocument.Parse(Run("1", "look", "--json")).RootElement.GetProperty("now").GetProperty("sees")[0].GetProperty("can")[0].GetString());
            string script = Run("close", "1").Trim().TrimEnd('.').Split(' ')[^1];
            Assert.Equal(["start containers", "go chest", "take"], ScriptTests.Lines(File.ReadAllText(script)).Where(line => line[0] != '='));
            Assert.Equal(4, File.ReadLines(log).Count(line => JsonDocument.Parse(line).RootElement.TryGetProperty("now", out _)));
            Assert.Contains("as expected", Run("run", script));

            // It goes on from there under another number.
            string on = Run("open", "--from", script);
            Assert.Contains("Game 2 is open", on);
            Assert.Contains("chest: 0.8 m", on);
            Assert.Contains("1 coin", Run("2", "look"));
            Assert.Contains("Game 2 is closed.", Run("close", "2"));

            // One that is left alone for three seconds is gone, and not before. Counted from before it opens, a slow machine only adds to that.
            Stopwatch waited = Stopwatch.StartNew();
            Assert.Contains("Game 3 is open", Run("open", "containers", "--alone", "0.05"));
            while (File.Exists(Path.Combine(folder, $"crossroads-{Environment.UserName}", "3.sock")) && waited.Elapsed.TotalSeconds < 60) Thread.Sleep(50);
            Assert.InRange(waited.Elapsed.TotalSeconds, 3, 59);
            Assert.Contains("No game 3 is open. Closed by itself, because nobody had typed for 0.05 minutes. Its script is ", Run("3", "look"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        string Run(params string[] words)
        {
            ProcessStartInfo start = new("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string word in (string[])[Path.Combine(AppContext.BaseDirectory, "Crossroads.Words.dll"), .. words]) start.ArgumentList.Add(word);
            // Its games and scripts are kept apart from anyone else's.
            start.Environment["TMPDIR"] = folder;
            using Process process = Process.Start(start)!;
            Task<string> said = process.StandardOutput.ReadToEndAsync(), wrong = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(60000), string.Join(' ', words));
            return said.Result + wrong.Result;
        }
    }
}
