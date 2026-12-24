using System.Diagnostics;
using System.Globalization;
using Crossroads.Scenes;
using Crossroads.Words;
using RustyWorlds.Playing;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
List<string> words = [.. args];
bool json = words.Remove("--json"), marks = words.Remove("--marks");
string? log = Option("--log"), from = Option("--from"), alone = Option("--alone");
try
{
    switch (words)
    {
        case ["open", ..] when words.Count <= 2:
            string scene = Scene(words.ElementAtOrDefault(1) ?? "village"), opened = Open.Begin(scene, from, marks, log, alone is null ? Open.LeftAlone : double.Parse(alone));
            Console.WriteLine(json ? Open.About(opened, "open") : $"Game {opened} is open: type a line with 'scripts/play.sh {opened} help'. It closes itself when nobody has typed for {alone ?? $"{Open.LeftAlone}"} minutes.");
            Console.WriteLine(Open.Type(opened, "first", json));
            return 0;
        case ["here", ..] when words.Count <= 2:
            return Here(Scene(words.ElementAtOrDefault(1) ?? "village"));
        case ["run", _, ..]:
            return words[1..].Count(file => !Run(file)) == 0 ? 0 : 1;
        case ["close", string name]:
            Console.WriteLine(Open.Type(name, "close", json));
            return 0;
        case ["serve", string name, string played, string script, string marked, string logged, string minutes]:
            Open.Serve(name, played, script.Length > 0 ? script : null, marked.Length > 0, logged.Length > 0 ? logged : null, double.Parse(minutes));
            return 0;
        case [string name, _, ..] when int.TryParse(name, out _):
            Console.WriteLine(Open.Type(name, string.Join(' ', words.Skip(1)), json));
            return 0;
    }
}
catch (InvalidOperationException problem)
{
    Console.Error.WriteLine(problem.Message);
    return 1;
}
Console.Error.WriteLine($"""
    Crossroads played by typing, with nothing drawn. The world waits while you think.

      scripts/play.sh open [scene]      opens a game in the background and says its number
      scripts/play.sh open --from FILE  goes on from where a script ends
      scripts/play.sh 1 go keeper       types a line in game 1. 'help' lists everything you can type
      scripts/play.sh 1 "note it's odd" a line with any of ' ; ( ) & < > in it goes in quotes
      scripts/play.sh close 1           closes it and says where its script is
      scripts/play.sh here [scene]      plays here, a line at a time
      scripts/play.sh run FILE...       plays scripts, and says what isn't as they expect

    Every game writes itself down as a script while it is played. Every ten commands it adds a mark of the whole world, and going on
    from a script says so when the world comes out another one. With --marks there is a mark after each command, to find the first
    that differs. With --json every answer is data. With --alone MINUTES a game closes itself after that long alone. With --log FILE
    every answer is also kept as data.
    The scenes:
    {string.Join('\n', SceneList.All.Select(one => $"  {one.Name}: {one.Says}"))}
    """);
return 2;

string? Option(string name)
{
    int at = words.IndexOf(name);
    if (at < 0 || at + 1 >= words.Count) return null;
    string value = words[at + 1];
    words.RemoveRange(at, 2);
    return value;
}

static string Scene(string name) => SceneList.Has(name) ? name
    : throw new InvalidOperationException($"There is no scene '{name}'. The scenes are {string.Join(", ", SceneList.All.Select(one => one.Name))}.");

int Here(string scene)
{
    string name = ScriptFile.Claim(Open.Folder);
    using ScriptFile script = ScriptFile.Open(Open.Folder, name);
    using Table table = new(marks, log, script);
    Console.WriteLine(Table.Written(from is null ? table.Do($"start {scene}") : table.GoOn(File.ReadLines(from)), json));
    while (Console.ReadLine() is string line)
    {
        if (line.Trim() is "close" or "quit") break;
        if (line.Trim().Length > 0) Console.WriteLine(table.Say(line, json));
    }
    table.Leave();
    script.Remark("Closed by whoever played it.");
    // Said beside the answers, so that they stay whole for a program that reads them.
    Console.Error.WriteLine(Open.After(name));
    return 0;
}

// Plays a script to its end, also past what isn't as expected, and says whether everything was.
bool Run(string file)
{
    using Table table = new(marks, log);
    Stopwatch took = Stopwatch.StartNew();
    int wrong = 0;
    foreach ((string said, bool isWrong) in table.Play(File.ReadLines(file)))
    {
        Console.WriteLine($"{file}: {said}");
        if (isWrong) wrong++;
    }
    Console.WriteLine($"{file}: {(wrong == 0 ? "as expected" : "NOT as expected")}, {table.Played:0.0} s of play in {took.Elapsed.TotalSeconds:0.00} s.");
    return wrong == 0;
}
