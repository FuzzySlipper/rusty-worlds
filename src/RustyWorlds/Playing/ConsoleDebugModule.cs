using System.Text.Json;
using Rusty.Engine.Debugging;

namespace RustyWorlds.Playing;

/// <summary>
/// The console for whoever isn't in the game's own code: its page, a tool or a script from outside. Every answer is data. A game
/// registers it beside its own commands, and it needs a host that takes commands at all.
/// <para>What is typed here is only ever a player's line. A developer's command isn't one, and whoever gives one says so with
/// "words.developer" first.</para>
/// </summary>
public sealed class ConsoleDebugModule(PlayConsole console) : IDebugCommandModule
{
    [DebugCommand("words.open", Description = "Open the console in which one plays by typing. The world waits while it is open.")]
    public DebugCommandResult Open()
    {
        console.Open();
        return State(long.MaxValue);
    }

    [DebugCommand("words.close", Description = "Close the console. The world runs or waits as before.")]
    public DebugCommandResult Close()
    {
        console.Close();
        return State(long.MaxValue);
    }

    [DebugCommand("words.at-the-line", Description = "Say whether the player is at the line, or has gone back into the game while the console stays open.")]
    public DebugCommandResult AtTheLine(bool so)
    {
        console.AtTheLine = so;
        return State(long.MaxValue);
    }

    [DebugCommand("words.type", Description = "Type a line in the console, such as \"go keeper\". An empty one stops what goes on. It returns the line's number, which its answer has too.")]
    public DebugCommandResult Type(string line) => Said(new { number = console.Type(line) });

    [DebugCommand("words.offers", Description = "Say what fits a line that somebody has begun to type.")]
    public DebugCommandResult Offers(string line) => Said(console.Offers(line));

    [DebugCommand("words.since", Description = "Say how the console stands, and everything in it after the entry with this number.")]
    public DebugCommandResult Since(long number) => State(number);

    [DebugCommand("words.answer", Description = "The whole answer to the line with this number, for whoever can't see the game: what came of it and how things are now. In words, or as data.")]
    public DebugCommandResult Answer(long number, bool asData) => console.LastAnswer is { } last && last.To == number
        ? DebugCommandResult.Success(asData ? AnswerWords.Json(last.Answer) : AnswerWords.Of(last.Answer))
        : DebugCommandResult.Failure(DebugCommandStatus.Empty, $"There is no answer to line {number} yet, or there has been another one since.");

    [DebugCommand("words.play", Description = "Play a script: its whole text, how many steps at once until the moment that matters, that moment (\"mark 2\", a line's number, start, end, or \"\" for the last mark), how fast from there on (1 is real time), and whether to rest at each mark.")]
    public DebugCommandResult Play(string script, int fast, string until, double then, bool restAtMarks)
    {
        try
        {
            console.Play(script.Split('\n'), new ScriptPace { Fast = fast, Until = until.Trim().Length == 0 ? null : until, Then = then, RestsAtMarks = restAtMarks });
        }
        catch (ArgumentException wrong)
        {
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, wrong.Message);
        }
        return State(long.MaxValue);
    }

    [DebugCommand("words.go-on", Description = "Have a script that rests go on.")]
    public DebugCommandResult GoOn()
    {
        console.GoOn();
        return State(long.MaxValue);
    }

    [DebugCommand("words.stop", Description = "Stop the script, or whatever was typed and still goes on.")]
    public DebugCommandResult Stop()
    {
        console.Stop();
        return State(long.MaxValue);
    }

    [DebugCommand("words.script", Description = "The game so far as a script.")]
    public DebugCommandResult Script() => DebugCommandResult.Success(string.Join('\n', console.Script));

    [DebugCommand("words.do", Description = "Do what a line such as \"start village\" asks, as a key for it would: at once, and without opening the console.")]
    public DebugCommandResult Do(string line)
    {
        (bool done, string says) = console.Do(line);
        return done ? DebugCommandResult.Success(says) : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, says);
    }

    [DebugCommand("words.developer", Description = "Write into the console and its script that a developer's command is about to be given. It doesn't give it, and doesn't open the console.")]
    public DebugCommandResult Developer(string line)
    {
        console.Developer(line);
        return State(long.MaxValue);
    }

    private DebugCommandResult State(long number) => Said(console.Since(number));
    private static DebugCommandResult Said(object what) => DebugCommandResult.Success(JsonSerializer.Serialize(what, AnswerWords.Plain));
}
