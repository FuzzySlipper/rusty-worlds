using RustyWorlds.Developing;

namespace RustyWorlds.Loading;

/// <summary>How far a step has come that goes on beside the game, such as ground that is loaded.</summary>
/// <param name="Done">Whether it is over.</param>
/// <param name="Share">The part of it that is done, from 0 to 1, or null while nobody can tell. The bar only moves then.</param>
public readonly record struct LoadingShare(bool Done, double? Share)
{
    /// <summary>
    /// Why it doesn't get on and what helps, in words for the player, or null. The screen then offers to go on without it
    /// (<see cref="LoadingScreen.GoOn"/>), so say it only of a step that the game can do without.
    /// </summary>
    public string? Trouble { get; init; }

    public static LoadingShare Over => new(true, 1);
    public static LoadingShare Unknown => new(false, null);
    public static LoadingShare Of(double share) => new(false, Math.Clamp(share, 0, 1));
}

/// <summary>One step of slow work. It is done as a whole in one update, or it begins something and waits for that.</summary>
/// <param name="Says">What the player reads meanwhile, such as "The ground is loading".</param>
/// <param name="Do">The work itself. Whatever it throws ends the whole of it.</param>
/// <param name="Waits">Asked once right after that and then once an update, until what was begun is over. Null for a step that is over at once.</param>
public sealed record LoadingStep(string Says, Action Do, Func<LoadingShare>? Waits = null);

/// <summary>What a loading screen shows.</summary>
/// <param name="Title">The whole of it, such as "To the parish".</param>
/// <param name="Says">The step that comes or goes on now.</param>
/// <param name="Share">How much of the whole is done, from 0 to 1, or null while nobody can tell.</param>
public sealed record LoadingFacts(string Title, string Says, double? Share)
{
    /// <summary>Why it doesn't get on and what helps, or null. While it says this, the player can go on without it.</summary>
    public string? Trouble { get; init; }
}

/// <summary>That it came to nothing: which step it was, and why.</summary>
public sealed record LoadingFailure(string Title, LoadingStep Step, Exception Why);

/// <summary>
/// The screen between two scenes, or before anything else that takes longer than the player should wait without a word. What they asked for
/// is answered in the same update, for <see cref="Open"/> only shows the screen. Each update after that does one step, or asks how one that
/// goes on beside the game has come along. After the last step it stays for one update more, in which the first picture of what was
/// made is drawn.
/// <para>It has no clock and no thread. The game calls <see cref="Update"/> once an update, and does nothing else in one that belongs to it:
/// no step of the world, no key, no save. It adds a line to its play time as for any other screen that holds the world.</para>
/// <para>What was there before is the game's to keep until the last step has gone well. Then whoever is told of a failure has only to throw away
/// what was made so far.</para>
/// </summary>
/// <example><code>
/// loading.Open("To the parish",
/// [
///     new("The parish is made ready", () => next = Make("parish")),
///     new("The ground is loading", () => { }, () => next.Loads ? LoadingShare.Unknown : LoadingShare.Over),
///     new("You arrive", () => Enter(next)),
/// ], failed => { next?.Dispose(); Say($"You can't go there: {failed.Why.Message}"); });
///
/// // Every update:
/// if (loading.Update()) { Publish(); return; }
/// </code></example>
public sealed class LoadingScreen
{
    private static readonly Part timedAs = new("loading");

    private IReadOnlyList<LoadingStep> steps = [];
    private Action<LoadingFailure>? failed;
    private string title = "";
    private int at;
    // Whether the step has begun and is waited for now.
    private bool waits;

    /// <summary>What it shows, or null while nothing is loading.</summary>
    public LoadingFacts? Facts { get; private set; }

    /// <summary>Whether it is there. The updates are its own then.</summary>
    public bool IsOpen => Facts is not null;

    /// <summary>In a few words what is loading, for whoever can't see it, or null.</summary>
    public string? InWords => Facts is LoadingFacts facts ? $"{facts.Title}: {facts.Says}.{(facts.Trouble is string trouble ? $" {trouble}" : "")}" : null;

    /// <summary>Shows the screen and does nothing yet. False while something else is loading, which goes on.</summary>
    /// <param name="title">What all of it is, such as "To the parish".</param>
    /// <param name="steps">The steps, in their order.</param>
    /// <param name="failed">Told when one of them has thrown. The screen is gone by then.</param>
    public bool Open(string title, IReadOnlyList<LoadingStep> steps, Action<LoadingFailure> failed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(failed);
        if (steps.Count == 0) throw new ArgumentException("There is no step to do.", nameof(steps));
        if (IsOpen) return false;
        (this.title, this.steps, this.failed, at, waits) = (title, [.. steps], failed, 0, false);
        Show(null);
        return true;
    }

    /// <summary>
    /// Said once an update. True when the update belonged to it, and false when nothing is loading, or when the first picture has been drawn and
    /// the screen has just gone.
    /// </summary>
    public bool Update()
    {
        using Timing timing = timedAs.Time();
        if (!IsOpen) return false;
        if (at == steps.Count)
        {
            Close();
            return false;
        }
        LoadingStep step = steps[at];
        LoadingShare share;
        try
        {
            if (!waits) step.Do();
            // Something the step itself has asked for may have called all of it off.
            if (!IsOpen) return true;
            share = step.Waits?.Invoke() ?? LoadingShare.Over;
        }
        catch (Exception why)
        {
            Action<LoadingFailure> told = failed!;
            LoadingFailure failure = new(title, step, why);
            Close();
            told(failure);
            return true;
        }
        waits = !share.Done;
        if (share.Done) at++;
        Show(share.Done ? null : share);
        return true;
    }

    /// <summary>
    /// The player goes on without what a step waits for, because the screen says that it doesn't get on. What comes after that step is still done.
    /// False when nothing is the matter, and then nothing changes.
    /// </summary>
    public bool GoOn()
    {
        if (Facts?.Trouble is null) return false;
        waits = false;
        at++;
        Show(null);
        return true;
    }

    /// <summary>Takes it away at once and does no further step, as when the game is left or begun anew. Nobody is told.</summary>
    public void Close() => (steps, failed, title, at, waits, Facts) = ([], null, "", 0, false, null);

    private void Show(LoadingShare? now)
    {
        // The last update still says what was done last.
        double? share = now is null ? (double)at / steps.Count : now.Value.Share is double part ? (at + part) / steps.Count : null;
        Facts = new(title, steps[Math.Min(at, steps.Count - 1)].Says, share) { Trouble = now?.Trouble };
    }
}
