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
            Console.WriteLine($"Game {opened} is open: type a line with 'scripts/play.sh {opened} help'. It closes itself when nobody has typed for {alone ?? $"{Open.LeftAlone}"} minutes.");
            Console.WriteLine(json ? Open.Type(opened, "look", json) : Open.Type(opened, "first", json));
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
      scripts/play.sh close 1           closes it and says where its script is
      scripts/play.sh here [scene]      plays here, a line at a time
      scripts/play.sh run FILE...       plays scripts, and says what isn't as they expect

    With --json every answer is data. With --alone MINUTES a game closes itself after that long alone. With --marks each command adds a mark of the whole world, and a script that has
    them says where another game first went differently. With --log FILE every answer is also kept as data.
    The scenes: {string.Join(", ", SceneList.All.Select(one => one.Name))}.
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
    using Table table = new(marks, log);
    Console.WriteLine(table.Say($"start {scene}", json));
    while (Console.ReadLine() is string line)
    {
        if (line.Trim() is "close" or "quit") break;
        if (line.Trim().Length > 0) Console.WriteLine(table.Say(line, json));
    }
    return 0;
}

// Plays a script to its end, also past what isn't as expected, and says whether everything was.
bool Run(string file)
{
    using Table table = new(marks, log);
    Stopwatch took = Stopwatch.StartNew();
    int number = 0, wrong = 0;
    foreach (string line in File.ReadLines(file))
    {
        number++;
        if (line.Trim() is "" or ['#', ..]) continue;
        if (Table.Fault(table.Do(line)) is not string fault) continue;
        Console.WriteLine($"{file}:{number}: {line}\n  {fault}");
        // After the first command that went differently every mark differs.
        if (++wrong > 0 && line.StartsWith('=')) break;
    }
    Console.WriteLine($"{file}: {(wrong == 0 ? "as expected" : "NOT as expected")}, {table.Played:0.0} s of play in {took.Elapsed.TotalSeconds:0.00} s.");
    return wrong == 0;
}
