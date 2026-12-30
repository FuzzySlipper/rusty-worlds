using RustyWorlds.Time;

namespace RustyWorlds.Playing;

/// <summary>
/// The console in a game's window: a line in which somebody types what they would do, what came of it, what happens meanwhile,
/// and a script that plays while they watch. It is the same <see cref="Playing.Typist"/> that plays a game without a window.
/// <para>While it is open the world waits, unless the player has it run. Nothing moves between two typed lines then, not even an
/// arrow in the air, so that the script a game writes of itself plays the same again. <see cref="PlayTime"/> decides that as it
/// decides everything about time: the console adds its lines there, and closing it gives the player's own choice back.</para>
/// <para>A game constructs one, gives it its loop over the steps (<see cref="Go"/>) and reads no keys while
/// <see cref="TakesKeys"/>. Until it is opened for the first time it costs nothing.</para>
/// </summary>
/// <param name="game">What is played.</param>
/// <param name="heading">What a script of this game begins with.</param>
/// <param name="beginning">The line that begins the scene the player is in now, for a script that begins in the middle of one. Null when there is no such line.</param>
public sealed class PlayConsole(ITypedGame game, ScriptHeading heading, Func<string>? beginning = null)
{
    /// <summary>So many entries are kept, and so many lines that take no time are played at once at most.</summary>
    private const int Kept = 500, AtOnce = 200;

    private readonly List<ConsoleEntry> entries = [];
    private readonly Queue<(long Number, string Line)> waiting = [];
    // Developers' commands that were given before anybody opened it, for the script that begins then.
    private readonly List<string> given = [];
    private Typist? typist;

    // Where the player's own lines about time are now, and whether the console asks something itself, so that it doesn't stand in its own way.
    private PlayTime? time;
    private bool inside, waited;

    // The line whose answer is still to come, and whether somebody used the keys while it went on.
    private (long? Number, string Line)? begun;
    private bool hands;

    // How the world was when the last answer was given, for whether anything has changed since that nobody typed.
    private string? print;
    private double played;
    // Whether the world waits as far as the script has it. Every script begins with one that does.
    private bool waits = true;
    private Sight? sight;
    // What the last answer said can be typed next. It holds only for as long as nothing has moved.
    private IReadOnlyList<Offer>? next;

    private ScriptRun? run;
    private ScriptPace pace = new();
    private int slowFrom, marks, said;
    private string? rests;
    private ScriptEnd? ended;
    private bool first;
    private long last;

    public bool IsOpen { get; private set; }

    /// <summary>The number of the newest entry in the console, or 0 before any has been recorded.</summary>
    public long Last => last;

    /// <summary>
    /// Whether the player is at the line. When they have gone back into the game while the console stays open, the keys are the
    /// game's again and the world only waits as it always does.
    /// </summary>
    public bool AtTheLine { get; set; }

    /// <summary>Whether the keys belong to the console. The game reads none of them then, and lets go of any that is held when this changes.</summary>
    public bool TakesKeys => IsOpen && (AtTheLine || run is not null);

    /// <summary>Whether it plays a script, which goes at the speed that was asked for with it.</summary>
    public bool PlaysScript => run is not null;

    /// <summary>The game so far as a script that plays it again, as far as it can be repeated.</summary>
    public IReadOnlyList<string> Script => typist?.Script ?? (given.Count > 0 ? [heading.Line, .. given] : []);

    /// <summary>The whole of the last answer, for whoever can't see the game, and the number of the line it answers.</summary>
    public (long? To, Answer Answer)? LastAnswer { get; private set; }

    /// <summary>Opens it. The world goes no further by that.</summary>
    public void Open()
    {
        if (IsOpen) return;
        IsOpen = AtTheLine = true;
        waited = game.Time.Waits;
        game.Time.Waits = true;
        if (typist is null)
        {
            typist = new Typist(game, heading.Line);
            foreach (string line in given) typist.Write(line);
            given.Clear();
        }
        game.Typist = typist;
        // What happened while nobody read is over, and nobody can say whether the player noticed it.
        typist.Tells = null;
        typist.Resume();
        typist.Tells = told => Add(EntryKind.Told, AnswerWords.Heard(told));
        Attach();
    }

    /// <summary>
    /// Closes it, and ends what was typed and still goes on. The world runs or waits again as the player had it before, unless
    /// they have it run by now.
    /// </summary>
    public void Close()
    {
        if (!IsOpen) return;
        Attach();
        Stop();
        Inside(typist!.Leave);
        Settle();
        if (typist.Unsealed)
        {
            NoteHand();
            typist.Seal();
        }
        Remember();
        IsOpen = AtTheLine = false;
        typist.Tells = null;
        game.Typist = null;
        if (game.Time.Waits) game.Time.Waits = waited;
    }

    /// <summary>
    /// Types a line, and returns its number, which its answer has too. A line that only reads is answered at once. Any other ends
    /// what still goes on, as soon as the player can begin something new, and also a script that is played.
    /// </summary>
    public long Type(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        Open();
        Attach();
        line = line.Trim();
        if (line.Length == 0)
        {
            Stop();
            return last;
        }
        long number = Add(EntryKind.Typed, line);
        if (game.Loading is string what)
        {
            if (line.Equals("go on", StringComparison.OrdinalIgnoreCase) && game.GoOn())
            {
                Add(EntryKind.Answer, "You go on without it.", null, number);
                return number;
            }
            LeaveScript($"The script ends at line {run?.Number}, because you typed something yourself.");
            waiting.Enqueue((number, line));
            Add(EntryKind.Told, $"{what} What you typed comes after that.");
            return number;
        }
        if (Inside(() => typist!.Read(line)) is Answer read)
        {
            LastAnswer = (number, read);
            Answered(read, number);
            return number;
        }
        LeaveScript($"The script ends at line {run?.Number}, because you typed something yourself.");
        waiting.Enqueue((number, line));
        if (begun is not null) Inside(typist!.Cut);
        Next();
        return number;
    }

    /// <summary>
    /// What fits a line that somebody has begun to type. It names only what the player has seen. Before anything is typed, what
    /// the last answer listed comes first.
    /// </summary>
    public IReadOnlyList<Offer> Offers(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!IsOpen) return [];
        Attach();
        IReadOnlyList<Offer> fits = Inside(() =>
        {
            typist?.TakeMap();
            return Playing.Offers.For(game, line);
        });
        if (next is null || !string.IsNullOrWhiteSpace(line) || played != game.Played || sight != game.Sight) return fits;
        return [.. next, .. fits.Where(one => next.All(listed => listed.Line != one.Line))];
    }

    /// <summary>
    /// Writes down a developer's command that is about to be given. A script with one in it says so, because it is no longer a
    /// player's game. The console gives none itself, and one that is shut stays shut.
    /// </summary>
    public void Developer(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!IsOpen)
        {
            Add(EntryKind.Developer, line.Trim());
            string written = $"! developer {line.Trim()}";
            if (typist is null) given.Add(written);
            else typist.Write(written);
            return;
        }
        Attach();
        LeaveScript($"The script ends at line {run?.Number}, because a developer's command was given.");
        Add(EntryKind.Developer, line.Trim());
        if (begun is null)
        {
            NoteHand();
            Remember();
        }
        typist!.Write($"! developer {line.Trim()}");
    }

    /// <summary>
    /// Does what a line asks as a key for it would: at once, without opening the console, and without waiting for what it begins. It returns what
    /// there is to say of it, or why it wasn't done.
    /// </summary>
    public (bool Done, string Says) Do(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (game.Loading is string what) return (false, what);
        if (game.Actions.Read(line) is not Asked asked) return (false, "Say what to do.");
        // To the script it is done by hand.
        Touched();
        return game.Ask(asked) is Refusal refused ? (false, refused.Why) : (true, game.Outcome ?? "Done.");
    }

    /// <summary>
    /// Writes down a fault that the game noticed itself and went on in spite of, for whoever opens the console, now or later. It opens nothing
    /// and ends nothing that goes on.
    /// </summary>
    public void Warn(string says)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(says);
        Add(EntryKind.Told, says, true);
    }

    /// <summary>
    /// Plays a script from its first line, beginning with the next update. It begins with a world that waits, and leaves the world
    /// running only if the script itself has it run.
    /// </summary>
    /// <param name="script">Its lines.</param>
    /// <param name="how">How fast, and where it rests.</param>
    public void Play(IEnumerable<string> script, ScriptPace how)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(how);
        if (how.Fast is < 1 or > 60) throw new ArgumentOutOfRangeException(nameof(how), how.Fast, "It goes from 1 to 60 steps at once.");
        if (how.Then is not (> 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(how), how.Then, "After the moment that matters it goes at most as fast as the clock on the wall.");
        ScriptRun next = new(script, heading);
        int from = SlowFrom(next.Lines, how.Until);
        Open();
        Stop();
        Inside(typist!.Leave);
        Settle();
        // A game without a window begins with a world that waits, whatever the player has chosen here.
        game.Time.Waits = true;
        (run, pace, slowFrom, marks, said, rests, first, ended) = (next, how, from, 0, 0, null, true, null);
        Add(EntryKind.Script, $"A script of {next.Lines.Count(line => line is not ("" or ['#', ..]))} lines begins.");
    }

    /// <summary>Has a script that rests go on, with the next update.</summary>
    public void GoOn() => rests = null;

    /// <summary>
    /// Ends what goes on: a script, whatever was typed and hasn't begun, and what is under way as soon as it can be. Each typed line
    /// has its answer then, because whoever typed it waits for one.
    /// </summary>
    public void Stop()
    {
        if (!IsOpen) return;
        LeaveScript($"The script ends at line {run?.Number}, because you stopped it.");
        while (waiting.TryDequeue(out (long Number, string Line) typed)) Add(EntryKind.Answer, "Not done, and no time has passed: It was stopped before it began.", true, typed.Number);
        Inside(typist!.Cut);
        Settle();
        Remember();
    }

    /// <summary>
    /// Told that the player used the keys or the mouse. If a typed line goes on just then, the script says that it wasn't alone.
    /// </summary>
    public void Touched() => hands |= begun is not null;

    /// <summary>
    /// The game's own loop over the steps of one update, whether or not the console is open. It takes as many as it is given, or
    /// several for each one while a script goes fast, and begins each line where the last one ended.
    /// </summary>
    /// <param name="steps">For how many steps there is time in this update.</param>
    /// <param name="step">One step of the game. False when it didn't go on.</param>
    public void Go(uint steps, Func<bool> step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (game.Loading is not null) return;
        if (!IsOpen)
        {
            for (; steps > 0 && step(); steps--) { }
            return;
        }
        Attach();
        if (typist!.UnderWay && !game.Time.Goes) Inside(typist.Stood);
        if (Ends()) return;
        for (; steps > 0; steps--)
            for (int i = 0; i < Speed; i++)
            {
                if (!step())
                {
                    if (!typist.UnderWay) return;
                    Inside(typist.Stood);
                    if (typist.UnderWay) return;
                }
                if (Ends()) return;
            }

        // However many steps there was time for, whoever looks after this update finds the world as the script left it.
        bool Ends()
        {
            bool script = run is not null;
            Next();
            return script && run is null;
        }
    }

    /// <summary>How it stands, and every entry after the one with this number that is still kept.</summary>
    public ConsoleState Since(long number)
    {
        int from = entries.FindIndex(entry => entry.Number > number);
        return new ConsoleState(IsOpen, AtTheLine, last, from < 0 ? [] : [.. entries.Skip(from)])
        {
            Doing = typist?.Doing, Waits = game.Time.Waits, HeldBy = Inside(() => game.Time.HeldBy), Busy = game.Time.BusyWith, Loads = game.Loads || game.Loading is not null, Played = game.Played, Ended = ended,
            Script = run is null ? null : new ScriptState(run.Number, run.Line, run.Lines.Count, Speed * Slower)
            {
                Rests = rests, Mark = rests is not null && IsMark(run.Line) ? marks : null, Wrong = run.Remarks.Count(one => one.Wrong),
            },
        };
    }

    private int Speed => run is not null && run.Number < slowFrom ? pace.Fast : 1;
    private double Slower => run is not null && run.Number >= slowFrom ? pace.Then : 1;

    /// <summary>A new scene has a clock of its own, on which the console's lines have to be.</summary>
    private void Attach()
    {
        if (game.Time == time) return;
        time = game.Time;
        // While a script plays, nothing moves between its lines even if the script has the world run: without a window nothing does either.
        time.Holds("the console", () => IsOpen && !inside && !typist!.UnderWay && (run is not null || AtTheLine && game.Time.Waits));
        time.Changes("a script played slowly", () => Slower);
    }

    /// <summary>Begins whatever there is to begin, until something is under way that takes time.</summary>
    private void Next()
    {
        Attach();
        // Another scene may have begun by a key or a tool.
        if (typist!.Elsewhere()) LeaveScript($"The script ends at line {run?.Number}, because another scene was begun by hand.");
        bool followed = false;
        for (int i = 0; i < AtOnce; i++)
        {
            if (typist.UnderWay) return;
            followed |= begun is not null;
            Settle();
            if (waiting.TryDequeue(out (long Number, string Line) typed)) Begin(typed.Number, typed.Line, followed);
            else if (run is null || rests is not null) break;
            else if (run.Next() is string line) Begin(null, line, followed);
            else
            {
                int wrong = run.Remarks.Count(one => one.Wrong);
                Remarks();
                LeaveScript(wrong == 0 ? "The script is over, and everything was as it says." : $"The script is over. {wrong} {(wrong == 1 ? "thing wasn't" : "things weren't")} as it says.", whole: true);
                break;
            }
        }
        Remember();
    }

    /// <summary>Keeps how the world is now that nothing is under way, so that whatever changes from here on without a line is noticed.</summary>
    private void Remember()
    {
        if (print is null && begun is null && !typist!.UnderWay) print = typist.Print();
    }

    private void Begin(long? number, string line, bool followed)
    {
        // Before a script begins, everything was done by hand.
        if (!followed && NoteHand() && number is null && !first)
        {
            LeaveScript($"The script ends before line {run!.Number}, because something was done by hand.");
            return;
        }
        if (number is null) first = false;
        (begun, hands) = ((number, line), false);
        // A mark of the world that is as it was is nothing to read about.
        if (number is null && line[0] != '=') Add(EntryKind.Typed, line);
        Inside(() => typist!.Begin(line));
        // Something else was typed already.
        if (waiting.Count > 0) Inside(typist!.Cut);
    }

    /// <summary>Takes the answer of a line that is over, if there is one.</summary>
    private void Settle()
    {
        if (begun is not { } over || typist!.UnderWay) return;
        begun = null;
        Answer answer = Inside(typist.Answer);
        // A scene that somebody else began is still to be written down.
        (print, played, sight) = (null, game.Played, typist.Gone ? null : game.Sight);
        if (hands) WriteHand(answer.Took);
        waits = game.Time.Waits;
        LastAnswer = (over.Number, answer);
        next = answer.Offers;
        if (run is null || over.Number is not null)
        {
            Answered(answer, over.Number);
            return;
        }
        run.Came(answer);
        if (answer.Refused is null && over.Line[0] is not ('=' or '!') && answer.Holds is null) Answered(answer, null);
        if (Remarks()) rests = "This isn't as the script says.";
        else if (IsMark(over.Line))
        {
            marks++;
            if (pace.RestsAtMarks) rests = $"Mark {marks} is here.";
        }
    }

    /// <summary>Says what the script has remarked since. True when some of it is wrong.</summary>
    private bool Remarks()
    {
        bool wrong = false;
        for (; said < run!.Remarks.Count; said++)
        {
            Add(EntryKind.Script, run.Remarks[said].Said, run.Remarks[said].Wrong ? true : null);
            wrong |= run.Remarks[said].Wrong;
        }
        return wrong;
    }

    private void Answered(Answer answer, long? to)
    {
        if (AnswerWords.Brief(answer) is { Length: > 0 } says) Add(EntryKind.Answer, says, answer.Refused is not null || answer.Holds == false ? true : null, to);
        else if (to is not null) Add(EntryKind.Answer, "", null, to);
    }

    private void LeaveScript(string why, bool whole = false)
    {
        if (run is null) return;
        ended = new ScriptEnd(whole, run.Remarks.Count(one => one.Wrong));
        (run, rests) = (null, null);
        Add(EntryKind.Script, why, whole && ended.Wrong > 0 ? true : null);
    }

    /// <summary>
    /// Writes into the script what has changed since the last answer without a line: someone played with the keys, time went by
    /// in a world that runs, or a tool did something. Nobody can type that again, and whoever plays the script is told. True when
    /// there was anything.
    /// </summary>
    private bool NoteHand()
    {
        bool moved = sight != game.Sight;
        if (!moved && waits == game.Time.Waits && typist!.Print() == print) return false;
        double by = moved ? game.Played : game.Played - played;
        if (moved && beginning is not null) typist!.Write(beginning());
        WriteHand(by);
        (print, played, sight, waits, next) = (null, game.Played, game.Sight, game.Time.Waits, null);
        return true;
    }

    private void WriteHand(double seconds)
    {
        string left = waits == game.Time.Waits ? "" : $" {(game.Time.Waits ? Typist.NowWaits : Typist.NowRuns)}";
        typist!.Write(FormattableString.Invariant($"! {Typist.ByHand} {seconds:0.###}{left}"));
    }

    private long Add(EntryKind kind, string says, bool? wrong = null, long? to = null)
    {
        if (entries.Count == Kept) entries.RemoveAt(0);
        entries.Add(new ConsoleEntry(++last, kind, says) { Wrong = wrong, To = to });
        return last;
    }

    /// <summary>What the console asks the game itself isn't kept from anything by the console.</summary>
    private T Inside<T>(Func<T> ask)
    {
        bool was = inside;
        inside = true;
        try
        {
            return ask();
        }
        finally
        {
            inside = was;
        }
    }

    private void Inside(Action ask) => Inside(() =>
    {
        ask();
        return true;
    });

    private static bool IsMark(string line) => Typist.Words(line) is [string first, ..] && first.Equals("mark", StringComparison.OrdinalIgnoreCase);

    /// <summary>From which line on a script goes slowly. A mark is typed after what it is about, so there it is the command before it.</summary>
    private static int SlowFrom(IReadOnlyList<string> lines, string? until)
    {
        int[] at = [.. Enumerable.Range(0, lines.Count).Where(i => IsMark(lines[i]))];
        string[] words = Typist.Words(until ?? "");
        if (words is ["end"]) return int.MaxValue;
        if (words is ["start"] || words.Length == 0 && at.Length == 0) return 0;
        if (words is [string one] && int.TryParse(one, out int line) && line >= 1 && line <= lines.Count) return line;
        int which = words.Length == 0 ? at.Length : words is ["mark", string number] && int.TryParse(number, out int mark) ? mark : 0;
        if (which < 1 || which > at.Length) throw new ArgumentException($"The script has no '{until}'. It has {at.Length} marks and {lines.Count} lines. You can also say 'start' or 'end'.", nameof(until));
        for (int i = at[which - 1] - 1; i >= 0; i--)
            if (Typist.Words(lines[i]) is [string first, ..] && first[0] is not ('#' or '=' or '!') && first is not ("note" or "expect" or "mark")) return i + 1;
        return 0;
    }
}
