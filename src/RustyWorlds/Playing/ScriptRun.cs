namespace RustyWorlds.Playing;

/// <summary>What a script begins with: which game it is of, and what it was played on. The same script goes the same way only on the same.</summary>
/// <param name="Game">Which game, in a few words.</param>
/// <param name="Version">The versions of everything that decides how the game goes.</param>
/// <param name="Build">A short word that differs between two builds of the same version.</param>
public sealed record ScriptHeading(string Game, string Version, string Build)
{
    private string Title => $"# {Game}. ";

    /// <summary>The script's first line.</summary>
    public string Line => $"{Title}{Version}, build {Build}.";

    /// <summary>Whether a line is the heading of this game, played on something else.</summary>
    internal bool Differs(string line) => line.StartsWith(Title, StringComparison.Ordinal) && line != Line;
}

/// <summary>What there is to say of a script while it is played.</summary>
/// <param name="Said">In a sentence, with the line it is about.</param>
/// <param name="Wrong">Whether something wasn't as the script says it should be.</param>
public readonly record struct ScriptRemark(string Said, bool Wrong);

/// <summary>
/// A script on its way: it gives the lines to type one after the other, is told what came of each, and says what wasn't as the
/// script expects. That is a line that was refused, something that isn't so, or a mark of the world that is another one now. After
/// the first mark that differs the others do too, so they are left out until a scene begins afresh.
/// <para>A script of another version may well go another way, and so may one in which somebody played by hand. Then only what it
/// expects counts, and a mark that differs is said and isn't wrong.</para>
/// </summary>
public sealed class ScriptRun(IEnumerable<string> script, ScriptHeading heading)
{
    private readonly string[] lines = [.. script.Select(line => line.Trim())];
    private readonly List<ScriptRemark> remarks = [];
    private bool parted, other, byHand;
    private string same = "", last = "";

    /// <summary>The line of the script that was typed last, counted from 1 with every comment, and what it says.</summary>
    public int Number { get; private set; }
    public string Line => Number == 0 ? "" : lines[Number - 1];
    public IReadOnlyList<string> Lines => lines;

    /// <summary>Everything there was to say so far.</summary>
    public IReadOnlyList<ScriptRemark> Remarks => remarks;

    /// <summary>The next line to type, or null when the script is over.</summary>
    public string? Next()
    {
        while (Number < lines.Length)
        {
            string line = lines[Number++];
            if (heading.Differs(line))
            {
                other = true;
                remarks.Add(new($"This script was written by another version, so it may go another way now.\n  It has: {line[2..]}\n  This is: {heading.Line[2..]}", false));
            }
            if (line is not ("" or ['#', ..])) return line;
        }
        return null;
    }

    /// <summary>What came of the line that was given last.</summary>
    public void Came(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.ByHand == true)
        {
            byHand = true;
            remarks.Add(new($"line {Number}: {answer.Came} From here on the script may go another way.", false));
            return;
        }
        if (answer.Afresh == true) (parted, byHand, same) = (false, false, "");
        bool mark = Line[0] == '=';
        string? fault = Fault(answer);
        if (!mark) last = $"line {Number}, '{Line}'";
        else if (fault is null) same = last;
        if (fault is null || mark && parted) return;
        parted |= mark;
        remarks.Add(mark ? new($"line {Number}: From here on it goes another way than it did. The world was {(same.Length > 0 ? $"still the same after {same}" : "never seen to be the same")}, and is another one after {last}.", !other && !byHand)
            : new($"line {Number}: {Line}\n  {fault}", true));
    }

    /// <summary>What was wrong with a line: it was refused, or something isn't as expected. Null when nothing was.</summary>
    public static string? Fault(Answer answer) => answer.Refused is Refusal refused ? refused.Why : answer.Holds == false ? answer.Came : null;
}
