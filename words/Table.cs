using Crossroads.Scenes;
using RustyWorlds.Playing;

namespace Crossroads.Words;

/// <summary>One game and what is written down of it.</summary>
/// <param name="marks">Whether each command adds a mark of the world.</param>
/// <param name="log">A file for the fuller log, or null.</param>
/// <param name="file">Where the game writes itself down as it goes, or null.</param>
internal sealed class Table(bool marks, string? log, ScriptFile? file = null) : IDisposable
{
    private const int MostSaid = 3;
    private bool began;
    private readonly Game game = new(marks);

    internal double Played => game.Played;
    internal IReadOnlyList<string> Script => game.Script;

    internal Answer Do(string line)
    {
        // What the script begins with comes before its first line.
        if (file is not null && !began) file.Follow(game.Script);
        began = true;
        return Logged(file is null ? game.Do(line) : file.During(line, () => game.Do(line), game.Script));
    }

    /// <summary>The fuller log: every answer has what the player knew and what was on offer, and so the choice after it is explained.</summary>
    private Answer Logged(Answer answer)
    {
        if (log is not null) File.AppendAllText(log, AnswerWords.Json(answer) + "\n");
        return answer;
    }

    internal string Say(string line, bool json) => Written(Do(line), json);
    internal static string Written(Answer answer, bool json) => json ? AnswerWords.Json(answer) : AnswerWords.Of(answer);

    /// <summary>Leaves the game: its script ends with the world's mark, so that whoever goes on from it can tell whether it came out the same.</summary>
    internal void Leave()
    {
        game.Seal();
        file?.Follow(game.Script);
    }

    /// <summary>
    /// Plays a script to its end, and answers with how things are then. What in it wasn't as it says is what came of it, so that
    /// whoever reads the answer as data is told too.
    /// </summary>
    internal Answer GoOn(IEnumerable<string> lines)
    {
        List<string> said = [.. Play(lines).Select(one => one.Said)];
        if (said.Count > MostSaid) said = [.. said.Take(MostSaid), $"And {said.Count - MostSaid} more after that. Play the script with 'run' to see them all."];
        return Logged(game.Do("look") with { Came = said.Count == 0 ? null : string.Join('\n', said) });
    }

    /// <summary>Plays a script, and says of each line what wasn't as it expects (<see cref="ScriptRun"/>).</summary>
    internal IEnumerable<ScriptRemark> Play(IEnumerable<string> lines)
    {
        ScriptRun run = new(lines, Heading.Now);
        int said = 0;
        while (run.Next() is string line)
        {
            run.Came(Do(line));
            for (; said < run.Remarks.Count; said++) yield return run.Remarks[said];
        }
        for (; said < run.Remarks.Count; said++) yield return run.Remarks[said];
    }

    public void Dispose() => game.Dispose();
}
