using System.Diagnostics;
using System.Globalization;
using Crossroads.Scenes;
using Crossroads.Words;
using RustyWorlds.Playing;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
List<string> words = [.. args];
bool json = words.Remove("--json"), marks = words.Remove("--marks");
bool developer = words.Remove("--developer"), noPictures = words.Remove("--no-pictures");
bool includeTooFar = words.Remove("--include-too-far"), noMap = words.Remove("--no-map"), noFlagStuck = words.Remove("--no-flag-stuck");
string? log = Option("--log"), from = Option("--from"), alone = Option("--alone"), at = Option("--at"), until = Option("--until"), fast = Option("--fast"), then = Option("--then"), pictures = Option("--pictures");
string? seed = Option("--seed"), outDir = Option("--out"), maxActions = Option("--max-actions"), mapRadius = Option("--map-radius");
try
{
    if (developer && at is null) throw new InvalidOperationException("Only a game in a window (--at) takes developer commands.");
    switch (words)
    {
        case ["open", ..] when words.Count <= 2 && at is not null:
            if (from is not null || marks || log is not null || alone is not null) throw new InvalidOperationException("A window can't be opened with --from, --marks, --log or --alone. To play a script in it: scripts/play.sh watch FILE --at ADDRESS");
            string typing = InWindow.Begin(at, developer);
            Console.WriteLine(json ? Open.About(typing, "open") : $"You type in the window at {at} as game {typing}, and the world there waits meanwhile: 'scripts/play.sh {typing} help'.{(developer ? " Developer commands are allowed." : "")}");
            Console.WriteLine(Open.Type(typing, words.Count == 2 ? $"start {Scene(words[1])}" : "look", json));
            return 0;
        case ["watch", string file]:
            return InWindow.Watch(file, at ?? throw new InvalidOperationException("Say which window it plays in: --at ADDRESS, as 'rusty dev' printed it."), Pace(), noPictures ? null : pictures ?? Open.Folder) ? 0 : 1;
        case ["open", ..] when words.Count <= 2:
            string scene = Scene(words.ElementAtOrDefault(1) ?? "village"), opened = Open.Begin(scene, from, marks, log, alone is null ? Open.LeftAlone : double.Parse(alone));
            Console.WriteLine(json ? Open.About(opened, "open") : $"Game {opened} is open: type a line with 'scripts/play.sh {opened} help'. It closes itself when nobody has typed for {alone ?? $"{Open.LeftAlone}"} minutes.");
            Console.WriteLine(Open.Type(opened, "first", json));
            return 0;
        case ["here", ..] when words.Count <= 2:
            return Here(Scene(words.ElementAtOrDefault(1) ?? "village"));
        case ["qa", ..] when words.Count <= 2:
            return QaBridge.Run(
                new QaBridgeOptions(
                    Scene: Scene(words.ElementAtOrDefault(1) ?? "village"),
                    Seed: seed,
                    OutDir: outDir,
                    MaxActions: maxActions is null ? 40 : int.Parse(maxActions, CultureInfo.InvariantCulture),
                    MapRadius: mapRadius is null ? 10 : int.Parse(mapRadius, CultureInfo.InvariantCulture),
                    IncludeTooFar: includeTooFar,
                    IncludeMap: !noMap,
                    FlagPlayerStuck: !noFlagStuck),
                Console.In,
                Console.Out,
                Console.Error);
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
catch (Exception problem) when (problem is InvalidOperationException or FormatException or FileNotFoundException or DirectoryNotFoundException)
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
      scripts/play.sh qa [scene]        runs a player-blind NDJSON QA bridge (Channel 1 stdio, Channel 2 truth & oracles to --out DIR)
          --seed S --out DIR            sets repro seed and writes trajectory.jsonl, violations.jsonl, repro.json, repro.txt, meta.json
          --max-actions N               caps Observation.Actions (default 40; 0 for unlimited). --include-too-far keeps TooFar refusals
          --map-radius N --no-map       controls local explored map window radius (default 10 for 21x21 m) or omits Navigation
      scripts/play.sh run FILE...       plays scripts, and says what isn't as they expect

    In a window that is open ('rusty dev --live-debug' says its address), so that somebody can look on:
      scripts/play.sh watch FILE --at ADDRESS   plays a script there, fast up to its last mark and then in real time, and saves a
                                        picture of each mark and of whatever isn't as expected
          --until "mark 2"              goes fast up to another moment: a mark, a line's number, start or end
          --fast 20 --then 0.5          so many times as fast before it, and so fast after it (1 is real time, and the most)
          --pictures FOLDER             puts the pictures there. --no-pictures takes none
      scripts/play.sh open [scene] --at ADDRESS types in that window, like in any other game. With --developer it takes developer
                                        commands too, and the script says so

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

ScriptPace Pace()
{
    ScriptPace pace = new();
    return pace with { Until = until, Fast = fast is null ? pace.Fast : int.Parse(fast), Then = then is null ? pace.Then : double.Parse(then) };
}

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
