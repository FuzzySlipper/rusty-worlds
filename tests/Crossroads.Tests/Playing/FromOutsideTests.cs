using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Debugging;
using Rusty.Engine.NativeProduct;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>
/// The program of scripts/play.sh, typing in a window that is open. The window is Crossroads' own with its own commands, and only
/// the Engine's host is a stand-in: it hands on what comes in and has no graphics card for the pictures.
/// </summary>
public sealed class FromOutsideTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("words-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void A_script_played_in_a_window_gives_one_picture_for_each_mark()
    {
        string file = Path.Combine(folder, "walk.txt"), pictures = Path.Combine(folder, "pictures");
        string[] script = ["start village", "wait 1", "mark", "go north 2", "note here", "mark", "wait 0.5"];
        File.WriteAllLines(file, script);
        List<double> at = [];
        string end = Quick(script, at);
        InAWindow((product, window) =>
        {
            (int code, string said) = window.Run("watch", file, "--at", window.Address, "--pictures", pictures, "--fast", "9");
            Assert.True(code == 0, said);
            Assert.Contains("> go north 2", said);
            Assert.EndsWith($"{file}: as expected.\n", said);
            Assert.Equal(["walk-mark-1.png", "walk-mark-2.png"], Directory.GetFiles(pictures).Select(Path.GetFileName).Order());
            // Each shows the very moment that was marked.
            Assert.Equal(at.Select(played => $"picture at {played:0.000}"), Directory.GetFiles(pictures).Order().Select(File.ReadAllText));
            Assert.Equal(end, ((ITypedGame)product.Stage).Everything());

            // Without any, it doesn't stop on its way.
            (code, said) = window.Run("watch", file, "--at", window.Address, "--no-pictures", "--until", "end");
            Assert.True(code == 0, said);
            Assert.DoesNotContain("Picture", said);
            Assert.Equal(2, window.Pictures);
        });
    }

    [Fact]
    public void What_is_not_as_a_script_says_gives_a_picture_too_and_the_program_says_so()
    {
        string file = Path.Combine(folder, "wrong.txt");
        File.WriteAllLines(file, ["start street", "wait 0.2", "expect wolf-1", "wait 0.1"]);
        InAWindow((product, window) =>
        {
            (int code, string said) = window.Run("watch", file, "--at", window.Address, "--pictures", folder);
            Assert.Equal(1, code);
            Assert.Contains("line 3: expect wolf-1", said);
            Assert.EndsWith($"{file}: NOT as expected.\n", said);
            Assert.True(File.Exists(Path.Combine(folder, "wrong-line-3.png")));
            // It went on to the end all the same.
            Assert.Equal(.3 + 1.0 / 60, product.Stage.Played, .001);
            (code, said) = window.Run("watch", file, "--at", window.Address, "--until", "mark 4");
            Assert.Equal(1, code);
            Assert.StartsWith("The script has no 'mark 4'.", said);
        });
    }

    [Fact]
    public void Whoever_types_from_outside_gets_a_number_and_the_same_answers() => InAWindow((product, window) =>
    {
        string opened = window.Say("open", "village", "--at", window.Address);
        Assert.StartsWith("You type in the window at", opened);
        Assert.Contains("Now: village,", opened);
        Assert.True(product.Console.IsOpen);
        Assert.StartsWith("You walk 1.", window.Say("1", "go", "north", "2"));
        Assert.StartsWith("{\"asked\":\"wait 0.5\"", window.Say("1", "wait", "0.5", "--json"));
        Assert.Contains("\"quoted\"", window.Say("1", "note a \"quoted\" word and a \\") + File.ReadAllText(ScriptOf("1")));
        Assert.StartsWith("Not done, and no time has passed: ", window.Say("1", "strike dragon"));

        // A developer's command isn't for whoever only plays.
        Assert.Equal((1, "'scene.list' is a developer's command, which no player has. Whoever wants those opens the window with --developer.\n"), window.Run("1", "scene.list"));
        Assert.Contains("The line in the window is closed", window.Say("close", "1"));
        Assert.False(product.Console.IsOpen);
        string[] script = File.ReadAllLines(ScriptOf("1"));
        Assert.Contains("go north 2", script);
        Assert.StartsWith("= ", script[^2]);
        Assert.Equal("# Closed by whoever played it.", script[^1]);
        Assert.Contains("No game 1 is open. Closed by whoever played it.", window.Run("1", "look").Said);

        // Whoever asked for them has them, and the script says so.
        Assert.Contains("Developer commands are allowed.", window.Say("open", "--at", window.Address, "--developer"));
        Assert.Contains("village", window.Say("2", "scene.list"));
        Assert.Contains("! developer scene.list", File.ReadAllLines(ScriptOf("2")));
    });

    [Fact]
    public void Where_no_window_is_the_program_says_what_is_wrong() => InAWindow((_, window) =>
    {
        Assert.Contains("is no address of a window", window.Run("open", "--at", "village").Said);
        Assert.Contains("There is no window at", window.Run("open", "--at", "http://127.0.0.1:9").Said);
        Assert.Contains("Say which window it plays in", window.Run("watch", "nothing.txt").Said);
        Assert.Contains("Only a game in a window (--at) takes developer commands.", window.Run("open", "--developer").Said);
        window.TakesCommands = false;
        Assert.Contains("Start it with 'rusty dev --live-debug'.", window.Run("open", "--at", window.Address).Said);
        window.TakesCommands = true;
        window.Say("open", "--at", window.Address);
        window.TakesCommands = false;
        Assert.Contains("takes no commands from outside", window.Run("1", "look").Said);
    });

    /// <summary>Plays it without a window, and returns how the world is at the end and when each mark was.</summary>
    private static string Quick(string[] script, List<double> marks)
    {
        string end = "";
        ConsoleTests.Quick(stage =>
        {
            foreach (string line in script)
            {
                stage.Typist!.Do(line, () => stage.Step(1f / 60));
                if (line == "mark") marks.Add(stage.Played);
            }
            end = ((ITypedGame)stage).Everything();
        });
        return end;
    }

    private string ScriptOf(string game) => Path.Combine(folder, $"crossroads-{Environment.UserName}", $"{game}.txt");

    private void InAWindow(Action<CrossroadsProduct, Served> play) => ConsoleTests.InTheWindow((product, window) =>
    {
        using Served served = new(product, window, folder);
        play(product, served);
    });

    /// <summary>A window that is reached over the network of this machine, and goes on while a program types in it.</summary>
    private sealed class Served : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly ConcurrentQueue<HttpListenerContext> asked = [];
        private readonly IDebugCommandCatalog commands;
        private readonly CrossroadsProduct product;
        private readonly Window window;
        private readonly string folder;

        internal Served(CrossroadsProduct product, Window window, string folder)
        {
            (this.product, this.window, this.folder) = (product, window, folder);
            commands = GeneratedDebugCommandCatalogFactory.Create(product);
            using (TcpListener free = new(IPAddress.Loopback, 0))
            {
                free.Start();
                Address = $"http://127.0.0.1:{((IPEndPoint)free.LocalEndpoint).Port}";
            }
            listener.Prefixes.Add($"{Address}/");
            listener.Start();
            _ = Listen();
        }

        internal string Address { get; }
        internal bool TakesCommands { get; set; } = true;
        internal int Pictures { get; private set; }

        internal string Say(params string[] words)
        {
            (int code, string said) = Run(words);
            Assert.True(code == 0, said);
            return said;
        }

        /// <summary>Runs the program, and has the window go on until it has ended. Commands come in between two updates, as the Engine does it.</summary>
        internal (int Code, string Said) Run(params string[] words)
        {
            ProcessStartInfo start = new("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Crossroads.Words.dll"));
            foreach (string word in words) start.ArgumentList.Add(word);
            start.Environment["TMPDIR"] = folder;
            using Process process = Process.Start(start)!;
            process.StandardInput.Close();
            Task<string> said = process.StandardOutput.ReadToEndAsync(), wrong = process.StandardError.ReadToEndAsync();
            Task<string[]> all = Task.WhenAll(said, wrong);
            Stopwatch took = Stopwatch.StartNew();
            while (!all.IsCompleted)
            {
                Assert.True(took.Elapsed < TimeSpan.FromSeconds(60), "The program never ended.");
                while (asked.TryDequeue(out HttpListenerContext? one)) Answer(one);
                window.Send();
                Thread.Sleep(1);
            }
            process.WaitForExit();
            return (process.ExitCode, all.Result[0] + all.Result[1]);
        }

        public void Dispose() => listener.Close();

        private async Task Listen()
        {
            try
            {
                while (true) asked.Enqueue(await listener.GetContextAsync());
            }
            catch (Exception over) when (over is HttpListenerException or ObjectDisposedException)
            {
            }
        }

        private void Answer(HttpListenerContext one)
        {
            (int code, byte[] body) = one.Request.Url!.AbsolutePath switch
            {
                "/__rusty/product/runtime/debug/execute" when TakesCommands && one.Request.ContentType == "text/plain; charset=utf-8" => Command(new StreamReader(one.Request.InputStream, Encoding.UTF8).ReadToEnd()),
                "/__rusty/product/runtime/frames/capture" => (200, Picture()),
                _ => (404, "live debug route is not admitted"u8.ToArray()),
            };
            one.Response.StatusCode = code;
            one.Response.Close(body, willBlock: true);
        }

        private (int, byte[]) Command(string line)
        {
            DebugCommandResult result = commands.Execute(line);
            return (result.Succeeded ? 200 : 422, Encoding.UTF8.GetBytes(result.Message));
        }

        /// <summary>What the Engine puts in front of a picture, and then only when it was taken.</summary>
        private byte[] Picture()
        {
            Pictures++;
            byte[] front = new byte[40];
            "RSF1"u8.CopyTo(front);
            front[4] = 40;
            return [.. front, .. Encoding.UTF8.GetBytes($"picture at {product.Stage.Played:0.000}")];
        }
    }
}
