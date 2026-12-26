namespace RustyWorlds.Saving;

/// <summary>
/// Says when the game is to save itself, and because of what. The game takes its state and writes it as it does for any other save,
/// and says what came of it: nothing here knows of a file. Which slot it goes to is for <see cref="AutosaveSlots"/>.
/// <para>The game adds a line for each reason it wants and for each moment that is a bad one. What is due waits for the next good
/// moment, and several reasons make one save. It belongs to the game being played: make a new one for a new or a loaded game, which
/// counts as saved when it begins. None of it is saved.</para>
/// </summary>
/// <example><code>
/// Autosave autosave = new(leastApart: 60, () => settings.Autosave);
/// autosave.For("arriving");
/// autosave.Every("playing", () => settings.AutosaveMinutes * 60);
/// autosave.NotWhile("a fall", () => player.InTheAir);
///
/// // After every step of the world, and then once an update, between two steps and also while the world stands still:
/// autosave.Passed(seconds);
/// if (autosave.Look() is { } reasons) Write(slots.Next(kept), TakeState(), reasons);
///
/// // Once it is written whole, or has failed:
/// autosave.Written();
/// if (autosave.NotWritten()) Tell("The game couldn't be saved.");
/// </code></example>
public sealed class Autosave
{
    private readonly double leastApart;
    private readonly Func<bool>? isOn;
    private readonly List<Reason> reasons = [];
    private readonly List<(string Name, Func<bool> IsSo)> bad = [];
    private readonly List<Reason> due = [];
    private IReadOnlyList<string>? making;
    private double since;
    private bool failed;

    private sealed class Reason(string name, Func<bool>? isOn, Func<double>? every)
    {
        public string Name => name;
        public bool IsOn => isOn is null || isOn();
        public Func<double>? Every => every;
        public double Played { get; set; }
    }

    /// <param name="leastApart">The shortest time between two, in seconds of play.</param>
    /// <param name="isOn">Whether it saves by itself at all: the player's setting, a developer who jumps about, a script. Asked each time.</param>
    public Autosave(double leastApart, Func<bool>? isOn = null)
    {
        if (!(leastApart >= 0) || double.IsInfinity(leastApart)) throw new ArgumentOutOfRangeException(nameof(leastApart));
        (this.leastApart, this.isOn) = (leastApart, isOn);
    }

    /// <summary>Whether one has been asked for and not yet been begun.</summary>
    public bool IsDue => due.Count > 0;

    /// <summary>Whether one is being made: since the game was told to, and until it has said what came of it.</summary>
    public bool IsBeingMade => making is not null;

    /// <summary>What makes this a bad moment, or null when it is a good one.</summary>
    public string? NotNow
    {
        get
        {
            foreach ((string name, Func<bool> isSo) in bad) if (isSo()) return name;
            return null;
        }
    }

    /// <summary>A reason to save, which the game asks for when it comes about: arriving, going in or out, resting, quitting, a quest done.</summary>
    /// <param name="reason">The game's word for it.</param>
    /// <param name="isOn">Whether the player wants it. Asked each time.</param>
    public void For(string reason, Func<bool>? isOn = null) => Add(reason, isOn, null);

    /// <summary>Saves every so many seconds of play, counted from the last save of any kind.</summary>
    /// <param name="reason">The game's word for it.</param>
    /// <param name="seconds">How many. Asked each time, so that the player can change it.</param>
    /// <param name="isOn">Whether the player wants it.</param>
    public void Every(string reason, Func<double> seconds, Func<bool>? isOn = null)
    {
        ArgumentNullException.ThrowIfNull(seconds);
        Add(reason, isOn, seconds);
    }

    /// <summary>A moment in which none is made: a blow, a fall, a conversation, ground that is loading, hours that are passing, a fight, a player who is beaten.</summary>
    /// <param name="name">What it is, for whoever asks why none is made (<see cref="NotNow"/>).</param>
    /// <param name="isSo">Whether it is so now.</param>
    public void NotWhile(string name, Func<bool> isSo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(isSo);
        if (bad.Exists(line => line.Name == name)) throw new ArgumentException($"There is a line '{name}' already.", nameof(name));
        bad.Add((name, isSo));
    }

    /// <summary>One is due because of this, and is made at the next good moment. What is switched off asks for nothing.</summary>
    public void Ask(string reason) => Ask(Find(reason));

    private void Ask(Reason reason)
    {
        if (IsOn && reason.IsOn && !due.Contains(reason)) due.Add(reason);
    }

    /// <summary>The world has gone on by a step. Hours that pass at once are none.</summary>
    public void Passed(double seconds)
    {
        since += seconds;
        foreach (Reason reason in reasons)
        {
            if (reason.Every is not { } every) continue;
            reason.Played += seconds;
            if (reason.Played < every()) continue;
            reason.Played = 0;
            Ask(reason);
        }
    }

    /// <summary>
    /// Whether one is to be made now, and because of what. Asked once an update between two steps of the world, also while that stands
    /// still. When it answers, the game takes its state at once, and says later whether it was written.
    /// </summary>
    /// <returns>Every reason there is, the first first, or null when none is to be made.</returns>
    public IReadOnlyList<string>? Look()
    {
        if (due.Count == 0) return null;
        if (!IsOn) due.Clear();
        due.RemoveAll(static reason => !reason.IsOn);
        return due.Count == 0 || making is not null || since < leastApart || NotNow is not null ? null : Begin();
    }

    /// <summary>
    /// The same for what can't wait, because something is about to happen: hours that pass, or the end of the game. When none is made
    /// now, this isn't due later.
    /// </summary>
    /// <param name="reason">What is about to happen.</param>
    /// <param name="evenSoSoon">Whether it doesn't matter how short a time ago the last one was, as on quitting.</param>
    /// <returns>As for <see cref="Look"/>. Null also in a bad moment (<see cref="NotNow"/>) and while another is still being made.</returns>
    public IReadOnlyList<string>? Now(string reason, bool evenSoSoon = false)
    {
        Reason why = Find(reason);
        if (!IsOn || !why.IsOn || making is not null || since < leastApart && !evenSoSoon || NotNow is not null) return null;
        due.RemoveAll(static one => !one.IsOn);
        Ask(why);
        return Begin();
    }

    /// <summary>The one being made is written whole.</summary>
    public void Written()
    {
        if (making is null) throw new InvalidOperationException("None is being made.");
        (making, failed) = (null, false);
    }

    /// <summary>
    /// The one being made couldn't be written. What it was for is due again, and is tried once the shortest time has gone by since. Whatever
    /// was there before has to be there still, which is up to the game.
    /// </summary>
    /// <returns>Whether that is news. It isn't when the last one failed too, so that the player is told once and not again and again.</returns>
    public bool NotWritten()
    {
        if (making is null) throw new InvalidOperationException("None is being made.");
        for (int i = 0; i < making.Count; i++)
        {
            Reason reason = Find(making[i]);
            due.Remove(reason);
            due.Insert(Math.Min(i, due.Count), reason);
        }
        (bool news, making, failed) = (!failed, null, true);
        return news;
    }

    /// <summary>The player has saved the game themselves, so nothing is due any more.</summary>
    public void SavedByHand() => Fresh();

    private bool IsOn => isOn is null || isOn();

    private IReadOnlyList<string> Begin()
    {
        making = due.ConvertAll(static reason => reason.Name);
        Fresh();
        return making;
    }

    private void Fresh()
    {
        due.Clear();
        since = 0;
        foreach (Reason reason in reasons) reason.Played = 0;
    }

    private Reason Find(string name) => reasons.Find(one => one.Name == name) ?? throw new ArgumentException($"The game has no reason '{name}' to save itself.", nameof(name));

    private void Add(string name, Func<bool>? isOn, Func<double>? every)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (reasons.Exists(one => one.Name == name)) throw new ArgumentException($"There is a reason '{name}' already.", nameof(name));
        reasons.Add(new(name, isOn, every));
    }
}
