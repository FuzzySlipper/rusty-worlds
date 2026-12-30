using System.Numerics;
using RustyWorlds.Playing;

namespace RustyWorlds.Commands;

/// <summary>A line of the ring as it is now, for whoever shows it.</summary>
/// <param name="Words">What stands there.</param>
/// <param name="WhyNot">Why it can't be done now, or null when it can.</param>
/// <param name="Asks">What it asks for, or null when it opens another ring or a number picker.</param>
/// <param name="Minded">Whether somebody would mind doing this (requires holding to confirm, never done by letting go).</param>
/// <param name="CanDrag">Whether this line can be dragged onto a hotbar (false for sub-rings, number pickers, and transient thing uses).</param>
public readonly record struct ShownLine(string Words, string? WhyNot, Asked? Asks, bool Minded = false, bool CanDrag = true)
{
    /// <summary>Whether it opens another ring or number picker.</summary>
    public bool Opens => Asks is null;
}

/// <summary>
/// The ring of commands. One key opens it (or holding the use key opens it for a thing or person). The player points in a direction
/// with a stick or the mouse, goes round with keys, or presses 1–8, and what they choose is asked for just as its key or its word would.
/// <para>A tap on the ring key opens it and it stays. Or they hold the key (ring or use), point, and let go. Letting go without having
/// pointed leaves it open. What somebody would mind is never done by letting go: that takes holding the entry.</para>
/// <para>It closes before it asks, so that from the ring to a screen there is no moment of play in between. What can't be done now
/// leaves it open, and the middle says why. The game has the time in between, and puts one line for it in its
/// <see cref="Time.PlayTime"/> like for any screen.</para>
/// </summary>
/// <param name="first">The ring that opens first, as the game made it.</param>
/// <param name="press">Asks for something as the press of a key does. The keys are the game's again by then.</param>
/// <param name="wouldRefuse">Why something wouldn't be done now, or null: <see cref="Actions.WouldRefuse"/>, asked as it will be once the ring has closed (<see cref="Time.PlayTime.Without"/>).</param>
/// <example><code>
/// Ring first = new("Commands", new("your pack", new("pack")), new("rest six hours", new("rest", Much: 6)), RingLine.To(Ring.Of("your own", own, words)));
/// CommandRing ring = new(first, presses.Press, asked => play.Without("the command ring", () => actions.WouldRefuse(asked)));
/// play.Screen("the command ring", () => ring.IsOpen, Behind.GoesOn);
/// </code></example>
public sealed class CommandRing(Ring first, Action<Asked> press, Func<Asked, Refusal?> wouldRefuse)
{
    private readonly Stack<Ring> before = [];
    private Ring now = first ?? throw new ArgumentNullException(nameof(first));
    private bool held, steered, pushed;
    private int? defaultSlot;
    private Action? onClose;
    private (Ring Ring, int Slot, string Words, float Held)? confirming;
    private (NumberPrompt Prompt, double? Value, string? Typed, bool Confirming, float Held)? picking;

    /// <summary>How far a stick is pushed to point, and how far back it comes before it can point anew, as in <see cref="Pressing.HeldWay"/>.</summary>
    public float Pushed { get; init; } = .6f;
    public float AtRest { get; init; } = .35f;

    /// <summary>How long a confirmation key must be held for a minded entry, in seconds on the player's clock.</summary>
    public float HoldFor { get; init; } = .35f;

    /// <summary>What a tap or release on a minded entry is answered with.</summary>
    public string HoldForIt { get; init; } = "Somebody would mind that. Hold the key if you mean it.";

    /// <summary>Optional callback announcing an open question heading (e.g. a road meeting): opening the ring jumps straight to that heading.</summary>
    public Func<RadialPrompt?>? Prompt { get; set; }

    /// <summary>Notified whenever the pointed line changes (with <see cref="RingLine.Tag"/>, or null).</summary>
    public Action<int?>? OnPoint { get; set; }

    public Ring First => first;
    public bool IsOpen { get; private set; }

    /// <summary>Whether the ring was opened on a transient ring (such as holding Use on a thing or person) rather than the root command ring.</summary>
    public bool IsTransient => IsOpen && onClose is not null;

    /// <summary>What the ring that is open is called, and whether there is one before it to go back to.</summary>
    public string Title => picking is { } pick ? pick.Prompt.Title : now.Title;
    public bool HasBack => picking is not null || before.Count > 0;

    /// <summary>Which line they point at, counted from 0 clockwise from the top, or null for none.</summary>
    public int? Pointed { get; private set; }

    /// <summary>Which line is currently being held down to confirm a minded action, or null.</summary>
    public int? HoldingLine => confirming?.Slot;

    /// <summary>Whether a minded hold confirmation (on a slice or in the inline number picker) is currently in progress.</summary>
    public bool IsConfirming => confirming is not null || picking is { Confirming: true };

    /// <summary>The live inline "Number…" picker state when open, or null.</summary>
    public NumberPick? Picking => picking is not { } p ? null
        : new NumberPick(p.Prompt.Title, p.Prompt.Unit, p.Prompt.Least, p.Prompt.Most, p.Value, p.Prompt.Whole, IsNumberMinded(p.Prompt, p.Value), p.Typed, Radial.Humanize(p.Prompt.Action));

    /// <summary>The line they point at, or null when that is nothing.</summary>
    public RingLine? Line => IsOpen && picking is null && Pointed is int at && now.Lines is var lines && at >= 0 && at < lines.Count ? lines[at] : null;

    /// <summary>The key for it went down. It opens (jumping straight to any prompted heading), and what is open already goes a step back (<see cref="Back"/>), whatever they point at.</summary>
    public void Press()
    {
        if (IsOpen) Back();
        else Open(held: true);
    }

    /// <summary>Opens the root ring (or jumps directly to an active <see cref="Prompt"/> heading when present).</summary>
    /// <param name="held">Whether a key for it is down, so that letting go of that chooses what they point at by then.</param>
    public void Open(bool held = false)
    {
        Close();
        (IsOpen, this.held, pushed) = (true, held, true);
        if (Prompt?.Invoke() is RadialPrompt prompt && FindHeading(first, prompt.Heading) is Ring target)
        {
            before.Push(first);
            now = target;
        }
    }

    /// <summary>
    /// Opens a transient ring (such as holding Use on a thing or person) on this same radial, with optional default selection once
    /// left open and a cleanup callback invoked when the radial closes.
    /// </summary>
    public void Open(Ring transient, bool held = false, int? defaultSlot = null, Action? onClose = null)
    {
        ArgumentNullException.ThrowIfNull(transient);
        Close();
        now = transient;
        this.defaultSlot = defaultSlot;
        this.onClose = onClose;
        (IsOpen, this.held, pushed) = (true, held, true);
        if (defaultSlot is int slot)
        {
            Pointed = slot;
            NotifyPoint();
        }
    }

    /// <summary>
    /// The key that opened it came up. When they have pointed at something, that is chosen (unless somebody would mind it, in
    /// which case letting go refuses with <see cref="HoldForIt"/> and keeps the ring open); letting go without having pointed leaves
    /// the ring open.
    /// </summary>
    public Refusal? LetGo()
    {
        if (!IsOpen || !held) return null;
        held = false;
        if (picking is not null) return null;
        if (!steered)
        {
            if (Pointed is null && defaultSlot is int slot)
            {
                Pointed = slot;
                NotifyPoint();
            }
            return null;
        }
        return Choose(held: false);
    }

    /// <summary>The keys belong to something else for a while, such as a line to type in. Whoever still held the key hasn't chosen anything, and the ring closes.</summary>
    public void Lose()
    {
        confirming = null;
        if (picking is { } p) picking = p with { Confirming = false, Held = 0 };
        if (held) Close();
    }

    /// <summary>
    /// How far the stick is pushed, to the right and up. Told at every update. Pushed far enough it points, and once it has come back
    /// they still point where they did.
    /// </summary>
    public void Push(Vector2 by)
    {
        float far = by.Length();
        bool was = pushed;
        pushed = far >= (pushed ? AtRest : Pushed);
        if (!IsOpen || picking is not null || far < Pushed) return;
        // It has been pushed since before the ring opened.
        if (was && !steering) return;
        steering = true;
        Point(by);
    }

    // Whether the stick that is pushed now was pushed for this ring.
    private bool steering { get => field && pushed; set; }

    /// <summary>Points in a direction, to the right and up, however far.</summary>
    public void Point(Vector2 toward)
    {
        if (!IsOpen || picking is not null || toward == Vector2.Zero) return;
        int count = now.Lines.Count;
        if (count == 0) return;
        float turn = MathF.Atan2(toward.X, toward.Y) / MathF.Tau;
        int next = (int)MathF.Round((turn + 1) * count) % count;
        if (next != Pointed) confirming = null;
        (Pointed, steered) = (next, true);
        NotifyPoint();
    }

    /// <summary>Points at a line as a page says it, which has worked out the direction. False when there is no such line any more.</summary>
    /// <param name="line">Which one, counted from 0.</param>
    /// <param name="words">What the page showed there, or null for nothing.</param>
    public bool Point(int line, string? words)
    {
        if (!IsOpen || picking is not null || now.Lines is var lines && (line < 0 || line >= lines.Count || lines[line]?.Words != words)) return false;
        if (line != Pointed) confirming = null;
        (Pointed, steered) = (line, true);
        NotifyPoint();
        return true;
    }

    /// <summary>Goes round to the next line, or the one before, and passes over directions in which there is nothing.</summary>
    public void Go(int by)
    {
        if (!IsOpen || by == 0) return;
        if (picking is not null)
        {
            StepNumber(Math.Sign(by));
            return;
        }
        IReadOnlyList<RingLine?> lines = now.Lines;
        if (lines.Count == 0) return;
        int way = Math.Sign(by), at = Pointed ?? (way > 0 ? -1 : 0);
        for (int i = 0; i < lines.Count; i++)
        {
            at = ((at + way) % lines.Count + lines.Count) % lines.Count;
            if (lines[at] is null) continue;
            if (at != Pointed) confirming = null;
            (Pointed, steered) = (at, true);
            NotifyPoint();
            return;
        }
    }

    /// <summary>
    /// Begins pressing or holding a confirmation input on the pointed line (or directly on <paramref name="slot"/> for 1–8).
    /// Non-minded entries, sub-rings, and number pickers act immediately; minded entries begin a hold timer that completes in
    /// <see cref="StepConfirm"/> or refuses on early <see cref="EndConfirm"/>.
    /// </summary>
    public Refusal? StartConfirm(int? slot = null)
    {
        if (!IsOpen) return null;
        if (Update() is Refusal gone) return gone;
        // Once an explicit confirmation input is pressed, releasing the opener key must never fire a second action.
        held = false;
        confirming = null;
        if (picking is { } pick)
        {
            if (slot is not null) return null;
            if (ValidateNumber(pick.Prompt, pick.Value) is Refusal bad) return bad;
            double chosen = pick.Value!.Value;
            if (pick.Prompt.Run is null && wouldRefuse(new(pick.Prompt.Action, pick.Prompt.Choice, chosen)) is Refusal why && why.Kind != RefusalKind.NotReady) return why;
            if (!IsNumberMinded(pick.Prompt, chosen)) return ConfirmNumber(held: false);
            picking = pick with { Confirming = true, Held = 0 };
            return null;
        }
        if (slot is int index)
        {
            IReadOnlyList<RingLine?> lines = now.Lines;
            if (index < 0 || index >= lines.Count) return null;
            Pointed = index;
            steered = true;
            NotifyPoint();
        }
        if (Line is not RingLine line) return new(RefusalKind.NothingByThatName, Pointed is null ? "You point at nothing." : "There is nothing there.");
        if (WhyNot(line) is Refusal refused && refused.Kind != RefusalKind.NotReady) return refused;
        if (line.Opens is not null || line.NumberPicker is not null || !line.Minded) return Choose(held: false);
        confirming = (now, Pointed!.Value, line.Words, 0f);
        return null;
    }

    /// <summary>Advances an active minded-entry hold while the owning confirmation key stays down.</summary>
    public Refusal? StepConfirm(float seconds)
    {
        if (!IsOpen) return null;
        if (picking is { Confirming: true } pick)
        {
            float elapsed = pick.Held + seconds;
            if (elapsed < HoldFor)
            {
                picking = pick with { Held = elapsed };
                return null;
            }
            picking = pick with { Confirming = false, Held = 0 };
            return ConfirmNumber(held: true);
        }
        if (confirming is not { } c) return null;
        if (now != c.Ring || Pointed != c.Slot || Line is not RingLine line || line.Words != c.Words || !line.Minded)
        {
            confirming = null;
            return null;
        }
        float next = c.Held + seconds;
        if (next < HoldFor)
        {
            confirming = c with { Held = next };
            return null;
        }
        confirming = null;
        return Choose(held: true);
    }

    /// <summary>Ends an active minded-entry hold when its owning confirmation key is released or dropped.</summary>
    public Refusal? EndConfirm(bool dropped = false)
    {
        if (picking is { Confirming: true } pick)
        {
            picking = pick with { Confirming = false, Held = 0 };
            return dropped ? null : new Refusal(RefusalKind.AgainstTheRules, HoldForIt);
        }
        if (confirming is null) return null;
        confirming = null;
        return dropped ? null : new Refusal(RefusalKind.AgainstTheRules, HoldForIt);
    }

    /// <summary>Steps the inline "Number…" picker by <paramref name="delta"/>, clamped to its allowed range.</summary>
    public void StepNumber(int delta)
    {
        if (!IsOpen || picking is not { } p || delta == 0) return;
        double next = p.Value is double current && double.IsFinite(current)
            ? ClampNumber(p.Prompt, current + delta)
            : ClampNumber(p.Prompt, p.Prompt.Start);
        picking = p with { Value = next, Typed = null, Confirming = false, Held = 0 };
    }

    /// <summary>
    /// Sets the inline "Number…" picker's live value (from keyboard typing or UI input) without clamping,
    /// so the displayed text matches what <see cref="ConfirmNumber"/> validates and executes. Pass null (or NaN) when cleared or non-numeric.
    /// </summary>
    public void SetNumber(double? value, string? typed = null)
    {
        if (!IsOpen || picking is not { } p) return;
        double? next = value is double v && double.IsFinite(v) ? v : null;
        picking = p with
        {
            Value = next,
            Typed = typed ?? (next is double finite ? Radial.FormatNumber(finite) : ""),
            Confirming = false,
            Held = 0,
        };
    }

    /// <summary>Confirms the inline "Number…" picker (requiring <paramref name="held"/> when minded).</summary>
    public Refusal? ConfirmNumber(bool held = false)
    {
        if (!IsOpen || picking is not { } p) return null;
        if (ValidateNumber(p.Prompt, p.Value) is Refusal bad) return bad;
        double chosen = p.Value!.Value;
        Asked asked = new(p.Prompt.Action, p.Prompt.Choice, chosen);
        if (p.Prompt.Run is null && wouldRefuse(asked) is Refusal why && why.Kind != RefusalKind.NotReady) return why;
        if (IsNumberMinded(p.Prompt, chosen) && !held) return new Refusal(RefusalKind.AgainstTheRules, HoldForIt);
        if (p.Prompt.Run is { } run)
        {
            Refusal? refused = run(chosen);
            if (refused is null) Close();
            return refused;
        }
        Close();
        press(asked);
        return null;
    }

    /// <summary>
    /// Does what they point at: opens the ring or number picker it leads to, or closes this one and asks for it. What can't be done
    /// now is refused, and the ring stays. What somebody would mind requires <paramref name="held"/> = true. What only comes a moment
    /// too early goes the way of every press, which may keep it.
    /// </summary>
    public Refusal? Choose(bool held = false)
    {
        if (!IsOpen) return null;
        if (Update() is Refusal gone) return gone;
        this.held = false;
        confirming = null;
        if (picking is not null) return ConfirmNumber(held);
        if (Line is not RingLine line) return new(RefusalKind.NothingByThatName, Pointed is null ? "You point at nothing." : "There is nothing there.");
        if (WhyNot(line) is Refusal why && why.Kind != RefusalKind.NotReady) return why;
        if (line.Opens is Ring next)
        {
            before.Push(now);
            Turn(next);
            return null;
        }
        if (line.NumberPicker is NumberPrompt prompt)
        {
            picking = (prompt, prompt.Start, null, false, 0f);
            return null;
        }
        if (line.Minded && !held) return new Refusal(RefusalKind.AgainstTheRules, HoldForIt);
        if (line.Run is Func<Refusal?> run)
        {
            Refusal? refused = run();
            if (refused is null) Close();
            return refused;
        }
        Close();
        press(line.Asks!.Value);
        return null;
    }

    /// <summary>One step back: first out of "Number…" back to the amounts ring, then to the ring before, then closed.</summary>
    public void Back()
    {
        confirming = null;
        if (picking is not null)
        {
            picking = null;
            return;
        }
        if (before.TryPop(out Ring? was)) Turn(was);
        else Close();
    }

    /// <summary>
    /// Checks whether the currently open sub-ring can stay open. When it cannot (such as a container's Take ring after somebody
    /// shuts the lid), steps back until an available ring is reached and returns the reason why.
    /// </summary>
    public Refusal? Update()
    {
        if (!IsOpen) return null;
        string? reason = null;
        while (IsOpen && before.Count > 0 && now.WhyGone?.Invoke() is string why)
        {
            reason ??= why;
            picking = null;
            confirming = null;
            Turn(before.Pop());
        }
        return reason is null ? null : new Refusal(RefusalKind.Changed, reason);
    }

    public void Close()
    {
        Action? closing = onClose;
        onClose = null;
        before.Clear();
        now = first;
        (IsOpen, held, steered, steering, Pointed, defaultSlot, confirming, picking) = (false, false, false, false, null, null, null, null);
        closing?.Invoke();
    }

    /// <summary>Every line as it is now, and why it can't be done. That costs about as much as asking for each, so it is for a ring that is on the screen, and is best asked for at one look (<see cref="Actions.AtOneLook"/>).</summary>
    public IReadOnlyList<ShownLine?> Shown() =>
        [.. now.Lines.Select(line => line is null ? (ShownLine?)null : new ShownLine(line.Words, WhyNot(line)?.Why, line.Asks, line.Minded, CanDrag: line.Asks is not null && line.Run is null))];

    private Refusal? WhyNot(RingLine line) => line.WhyNot is not null ? line.WhyNot()
        : line.Asks is Asked asked ? wouldRefuse(asked)
        : line.Opens is Ring sub ? (sub.Lines.All(static one => one is null) ? new(RefusalKind.AgainstTheRules, sub.IsEmpty) : null)
        : null;

    private static bool IsNumberMinded(NumberPrompt prompt, double? value) =>
        prompt.Minded?.Invoke(new Asked(prompt.Action, prompt.Choice, value is double v && double.IsFinite(v) ? v : prompt.Start)) == true;

    private static double ClampNumber(NumberPrompt prompt, double value)
    {
        double v = prompt.Whole ? Math.Round(value) : value;
        if (v < prompt.Least) v = prompt.Least;
        if (double.IsFinite(prompt.Most) && v > prompt.Most) v = prompt.Most;
        return v;
    }

    private static Refusal? ValidateNumber(NumberPrompt prompt, double? value)
    {
        string unit = string.IsNullOrWhiteSpace(prompt.Unit) || prompt.Unit == "how many" ? "" : $" {prompt.Unit}";
        if (value is not double v || !double.IsFinite(v))
            return new(RefusalKind.NoSuchCommand, double.IsFinite(prompt.Most)
                ? $"Enter a number from {Radial.FormatNumber(prompt.Least)} to {Radial.FormatNumber(prompt.Most)}{unit}."
                : $"Enter a number of at least {Radial.FormatNumber(prompt.Least)}{unit}.");
        if (v < prompt.Least || v > prompt.Most)
            return new(RefusalKind.AgainstTheRules, double.IsFinite(prompt.Most)
                ? $"It takes from {Radial.FormatNumber(prompt.Least)} to {Radial.FormatNumber(prompt.Most)}{unit}."
                : $"It takes at least {Radial.FormatNumber(prompt.Least)}{unit}.");
        if (prompt.Whole && v != Math.Floor(v))
            return new(RefusalKind.NoSuchCommand, "Say a whole number of them.");
        return null;
    }

    private static Ring? FindHeading(Ring ring, string heading)
    {
        foreach (RingLine? line in ring.Lines)
        {
            if (line?.Opens is not Ring sub) continue;
            if (string.Equals(sub.Title, heading, StringComparison.Ordinal)) return sub;
            if (string.Equals(sub.Title, "More", StringComparison.Ordinal) && FindHeading(sub, heading) is Ring nested) return nested;
        }
        return null;
    }

    private void Turn(Ring to)
    {
        // Whoever holds the key has let go of it to come here, and nothing is pointed at yet.
        (now, Pointed, steered, held, confirming, picking) = (to, null, false, false, null, null);
        pushed = true;
        steering = false;
        NotifyPoint();
    }

    private void NotifyPoint() => OnPoint?.Invoke(Line?.Tag);
}
