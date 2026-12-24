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

    /// <summary>
    /// Plays a script, and says of each line what wasn't as it expects: it was refused, something isn't so, or the world has
    /// another mark. After the first mark that differs the others do too, so they are left out.
    /// <para>A script of another version may well go another way. That is said all the same, but it isn't wrong: there only what
    /// the script expects counts.</para>
    /// </summary>
    internal IEnumerable<(string Said, bool Wrong)> Play(IEnumerable<string> lines)
    {
        int number = 0;
        bool parted = false, other = false;
        string same = "", last = "";
        foreach (string whole in lines)
        {
            string line = whole.Trim();
            number++;
            if (line.StartsWith(Game.Heading, StringComparison.Ordinal) && line != Game.Header)
            {
                other = true;
                yield return ($"This script was written by another version, so it may go another way now.\n  It has: {line[2..]}\n  This is: {Game.Header[2..]}", false);
            }
            if (line is "" or ['#', ..]) continue;
            bool mark = line[0] == '=';
            string? fault = Fault(Do(line));
            if (!mark) last = $"line {number}, '{line}'";
            else if (fault is null) same = last;
            if (fault is null || mark && parted) continue;
            parted |= mark;
            yield return mark ? ($"line {number}: From here on it goes another way than it did. The world was {(same.Length > 0 ? $"still the same after {same}" : "never seen to be the same")}, and is another one after {last}.", !other)
                : ($"line {number}: {line}\n  {fault}", true);
        }
    }

    /// <summary>What was wrong with a line of a script: it was refused, or something isn't as expected. Null when nothing was.</summary>
    internal static string? Fault(Answer answer) => answer.Refused is Refusal refused ? refused.Why : answer.Holds == false ? answer.Came : null;

    public void Dispose() => game.Dispose();
}
