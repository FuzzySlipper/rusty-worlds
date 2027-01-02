using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Crossroads.Words;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>What a game leaves behind of itself: a script that is there whatever happens, and that says so when it goes another way.</summary>
public sealed class ScriptFileTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("words-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void Of_many_games_opened_at_the_same_moment_each_gets_a_number_of_its_own()
    {
        string[] names = new string[40];
        Parallel.For(0, names.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => names[i] = ScriptFile.Claim(folder));
        Assert.Equal(Enumerable.Range(1, names.Length).Select(number => $"{number}"), names.OrderBy(int.Parse));
    }

    /// <summary>The real program, twice at once: two games, each with its own scene and its own script.</summary>
    [Fact]
    public async Task Two_games_opened_at_once_are_two_games()
    {
        string[] scenes = ["hands", "water"];
        string[] opened = await Task.WhenAll(scenes.Select(scene => Program("open", scene, "--alone", "0.5")));
        string[] games = [.. opened.Select(said => said.Split(' ')[1])];
        Assert.Equal(["1", "2"], games.Order());
        foreach ((string game, string scene) in games.Zip(scenes))
        {
            Assert.Contains($"Now: {scene},", await Program(game, "wait", "1"));
            string closed = await Program("close", game), script = File.ReadAllText(Path.Combine(folder, $"crossroads-{Environment.UserName}", $"{game}.txt"));
            Assert.Contains($"open --from", closed);
            Assert.Equal([$"start {scene}", "wait 1"], ScriptTests.Lines(script).Where(line => line[0] != '='));
            Assert.EndsWith("# Closed by whoever played it.\n", script);
            Assert.Contains($"No game {game} is open. Closed by whoever played it.", await Program(game, "look"));
        }
    }

    /// <summary>A socket itself waits for 35 minutes at most. A game told to wait for longer broke before its first line.</summary>
    [Theory, InlineData(0.5), InlineData(60), InlineData(60 * 24 * 7)]
    public void A_game_can_wait_for_the_next_line_for_as_long_as_it_is_told(double minutes)
    {
        string path = Path.Combine(folder, "game.sock");
        using Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified), caller = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(path));
        listener.Listen();
        Assert.False(Open.Called(listener, TimeSpan.Zero));
        caller.Connect(new UnixDomainSocketEndPoint(path));
        Assert.True(Open.Called(listener, TimeSpan.FromMinutes(minutes)));
    }

    /// <summary>A script with one command changed, gone on from by the real program: whoever reads words and whoever reads data are told the same.</summary>
    [Fact]
    public async Task Going_on_from_a_script_says_where_it_goes_another_way_in_words_and_as_data()
    {
        string script = Path.Combine(folder, "changed.txt"), log = Path.Combine(folder, "log");
        JsonElement[] opened = Data(await Program("open", "hands", "--marks", "--json"));
        Assert.Equal(("1", "open"), (opened[0].GetProperty("game").GetString(), opened[0].GetProperty("now").GetString()));
        Assert.Equal("hands", opened[1].GetProperty("now").GetProperty("scene").GetString());
        await Program("1", "turn", "30");
        JsonElement closed = Assert.Single(Data(await Program("close", "1", "--json")));
        Assert.Equal("closed", closed.GetProperty("now").GetString());
        File.WriteAllText(script, File.ReadAllText(closed.GetProperty("script").GetString()!).Replace("turn 30", "turn 60").Replace("# Crossroads in words. ", "# Crossroads in words. Older "));

        const string Version = "This script was written by another version", Way = "and is another one after line 4, 'turn 60'";
        string words = await Program("open", "--from", script), again = await Program("here", "--from", script);
        string? data = Data(await Program("open", "--from", script, "--json", "--log", log))[1].GetProperty("came").GetString();
        string? here = Data(await Program("here", "--from", script, "--json"))[0].GetProperty("came").GetString();
        foreach (string? said in (string?[])[words, again, data, here, Data(File.ReadAllText(log))[^1].GetProperty("came").GetString()])
        {
            Assert.Contains(Version, said);
            Assert.Contains(Way, said);
        }
        await Program("close", "2");
        await Program("close", "4");

        // What isn't an answer is said beside them, and isn't data.
        static JsonElement[] Data(string said) => [.. said.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(line => line[0] == '{').Select(line => JsonDocument.Parse(line).RootElement)];
    }

    /// <summary>All games of one user are numbered in one folder, so a wrong number may well be somebody else's game.</summary>
    [Fact]
    public async Task A_line_typed_from_another_checkout_is_refused_and_does_nothing()
    {
        string game = (await Program("open", "hands", "--alone", "0.5")).Split(' ')[1], here = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        foreach (string line in (string[])["wait 1", "close"])
            Assert.Equal($"failed\nThat game isn't yours. Game {game} was opened from {here}, and you type from /another/checkout. Nothing was done.", Type("/another/checkout", line));
        Assert.Contains("Now: hands, 1.0 s played.", await Program(game, "wait", "1"));
        await Program("close", game);
        Assert.Equal(["start hands", "wait 1"], ScriptTests.Lines(File.ReadAllText(Path.Combine(folder, $"crossroads-{Environment.UserName}", $"{game}.txt"))).Where(line => line[0] != '='));

        string Type(string from, string line)
        {
            using Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(Path.Combine(folder, $"crossroads-{Environment.UserName}", $"{game}.sock")));
            using NetworkStream stream = new(socket);
            stream.Write(Encoding.UTF8.GetBytes($"{from}\nwords {line}\n"));
            socket.Shutdown(SocketShutdown.Send);
            return new StreamReader(stream, Encoding.UTF8).ReadToEnd();
        }
    }

    [Fact]
    public void A_line_is_written_down_before_it_is_played_and_stays_when_the_game_breaks_at_it()
    {
        string name = ScriptFile.Claim(folder);
        List<string> script = ["# what it is played on"];
        using (ScriptFile file = ScriptFile.Open(folder, name))
        {
            file.Follow(script);
            Do(file, "go keeper", "go keeper");
            Do(file, "go nobody", "# go nobody: You know of no 'nobody' here.");
            Do(file, "look");
            Do(file, "wait 1", "wait 1", "= 0123456789");
            Assert.Throws<InvalidOperationException>(() => file.During<int>("strike", () => throw new InvalidOperationException("broken"), script));
        }
        Assert.Equal(["# what it is played on", "go keeper", "# go nobody: You know of no 'nobody' here.", "wait 1", "= 0123456789", "strike"], File.ReadAllLines(ScriptFile.In(folder, name)));

        void Do(ScriptFile file, string line, params string[] written) => file.During(line, () =>
        {
            Assert.Equal(line, File.ReadLines(file.Path).Last());
            script.AddRange(written);
            return 0;
        }, script);
    }

    /// <summary>A script has the world's mark every ten commands and at its end, so a game that goes another way is found out, and where.</summary>
    [Fact]
    public void A_script_that_goes_another_way_says_after_which_command()
    {
        string name = ScriptFile.Claim(folder);
        using (ScriptFile file = ScriptFile.Open(folder, name))
        using (Table table = new(marks: false, log: null, file))
        {
            table.Do("start hands");
            for (int i = 0; i < 12; i++) table.Do("hold right 0.1");
            table.Leave();
        }
        string[] script = File.ReadAllLines(ScriptFile.In(folder, name));
        Assert.Equal([1 + 10, 1 + 10 + 4], script.Index().Where(line => line.Item[0] == '=').Select(line => line.Index));
        Assert.Empty(Play(script));

        // The same marks, but for one command that isn't the same.
        string[] other = [.. script];
        other[12] = "hold right 0.2";
        (string said, bool wrong) = Assert.Single(Play(other));
        Assert.True(wrong);
        Assert.Contains("still the same after line 11, 'hold right 0.1', and is another one after line 15, 'hold right 0.1'", said);

        // Another version is said first, and what goes another way after that isn't held against the script.
        other[0] = $"# Crossroads in words. Worlds 0.0.1, Engine 0.0.1, build 00000000.";
        ScriptRemark[] older = Play(other);
        Assert.Equal([false, false], older.Select(one => one.Wrong));
        Assert.Contains("written by another version", older[0].Said);
        Assert.Contains("0.0.1", older[0].Said);
        using Table goesOn = new(marks: false, log: null);
        string first = AnswerWords.Of(goesOn.GoOn(other));
        Assert.StartsWith("This script was written by another version", first);
        Assert.Contains("From here on it goes another way", first);

        static ScriptRemark[] Play(string[] lines)
        {
            using Table table = new(marks: false, log: null);
            return [.. table.Play(lines)];
        }
    }

    /// <summary>Runs the program as scripts/play.sh does, with its games in this test's own folder.</summary>
    private async Task<string> Program(params string[] words)
    {
        ProcessStartInfo start = new("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Crossroads.Words.dll"));
        foreach (string word in words) start.ArgumentList.Add(word);
        start.Environment["TMPDIR"] = folder;
        using Process process = Process.Start(start)!;
        process.StandardInput.Close();
        Task<string> said = process.StandardOutput.ReadToEndAsync(), wrong = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(40));
        return await said + await wrong;
    }
}
