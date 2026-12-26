using System.Numerics;
using RustyWorlds.Playing;

namespace RustyWorlds.Commands;

/// <summary>A line of the ring as it is now, for whoever shows it.</summary>
/// <param name="Words">What stands there.</param>
/// <param name="WhyNot">Why it can't be done now, or null when it can.</param>
/// <param name="Asks">What it asks for, or null when it opens another ring.</param>
public readonly record struct ShownLine(string Words, string? WhyNot, Asked? Asks)
{
    /// <summary>Whether it opens another ring.</summary>
    public bool Opens => Asks is null;
}

/// <summary>
/// The ring of commands. One key opens it. The player points in a direction with a stick or the mouse, or goes round with keys, and
/// what they choose is asked for just as its key or its word would.
/// <para>A tap opens it, and it stays. Or they hold the key, point, and let go. The press that opened it never closes it, and letting
/// go without having pointed at anything leaves it open.</para>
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

    /// <summary>How far a stick is pushed to point, and how far back it comes before it can point anew, as in <see cref="Pressing.HeldWay"/>.</summary>
    public float Pushed { get; init; } = .6f;
    public float AtRest { get; init; } = .35f;

    public Ring First => first;
    public bool IsOpen { get; private set; }

    /// <summary>What the ring that is open is called, and whether there is one before it to go back to.</summary>
    public string Title => now.Title;
    public bool HasBack => before.Count > 0;

    /// <summary>Which line they point at, counted from 0 clockwise from the top, or null for none.</summary>
    public int? Pointed { get; private set; }

    /// <summary>The line they point at, or null when that is nothing.</summary>
    public RingLine? Line => IsOpen && Pointed is int at && now.Lines is var lines && at < lines.Count ? lines[at] : null;

    /// <summary>The key for it went down. It opens, and what is open already goes a step back (<see cref="Back"/>), whatever they point at.</summary>
    public void Press()
    {
        if (IsOpen) Back();
        else Open(held: true);
    }

    /// <summary>Opens it.</summary>
    /// <param name="held">Whether a key for it is down, so that letting go of that chooses what they point at by then.</param>
    public void Open(bool held = false)
    {
        Close();
        (IsOpen, this.held) = (true, held);
        // A stick that is still pushed from walking points nowhere until it has come back.
        pushed = true;
    }

    /// <summary>
    /// The key that opened it came up. When they have pointed at something, that is chosen, and else the ring stays. Why nothing came
    /// of it, or null.
    /// </summary>
    public Refusal? LetGo()
    {
        if (!IsOpen || !held) return null;
        held = false;
        return steered ? Choose() : null;
    }

    /// <summary>The keys belong to something else for a while, such as a line to type in. Whoever still held the key hasn't chosen anything, and the ring closes.</summary>
    public void Lose()
    {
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
        if (!IsOpen || far < Pushed) return;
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
        if (!IsOpen || toward == Vector2.Zero) return;
        int count = now.Lines.Count;
        float turn = MathF.Atan2(toward.X, toward.Y) / MathF.Tau;
        (Pointed, steered) = ((int)MathF.Round((turn + 1) * count) % count, true);
    }

    /// <summary>Points at a line as a page says it, which has worked out the direction. False when there is no such line any more.</summary>
    /// <param name="line">Which one, counted from 0.</param>
    /// <param name="words">What the page showed there, or null for nothing.</param>
    public bool Point(int line, string? words)
    {
        if (!IsOpen || now.Lines is var lines && (line < 0 || line >= lines.Count || lines[line]?.Words != words)) return false;
        (Pointed, steered) = (line, true);
        return true;
    }

    /// <summary>Goes round to the next line, or the one before, and passes over directions in which there is nothing.</summary>
    public void Go(int by)
    {
        if (!IsOpen || by == 0) return;
        IReadOnlyList<RingLine?> lines = now.Lines;
        int way = Math.Sign(by), at = Pointed ?? (way > 0 ? -1 : 0);
        for (int i = 0; i < lines.Count; i++)
        {
            at = ((at + way) % lines.Count + lines.Count) % lines.Count;
            if (lines[at] is null) continue;
            (Pointed, steered) = (at, true);
            return;
        }
    }

    /// <summary>
    /// Does what they point at: opens the ring it leads to, or closes this one and asks for it. What can't be done now is refused, and
    /// the ring stays. What only comes a moment too early goes the way of every press, which may keep it.
    /// </summary>
    public Refusal? Choose()
    {
        if (!IsOpen) return null;
        if (Line is not RingLine line) return new(RefusalKind.NothingByThatName, Pointed is null ? "You point at nothing." : "There is nothing there.");
        if (WhyNot(line) is Refusal why && why.Kind != RefusalKind.NotReady) return why;
        if (line.Opens is Ring next)
        {
            before.Push(now);
            Turn(next);
            return null;
        }
        Close();
        press(line.Asks!.Value);
        return null;
    }

    /// <summary>One step back: to the ring before, or out of it.</summary>
    public void Back()
    {
        if (before.TryPop(out Ring? was)) Turn(was);
        else Close();
    }

    public void Close()
    {
        before.Clear();
        now = first;
        (IsOpen, held, steered, steering, Pointed) = (false, false, false, false, null);
    }

    /// <summary>Every line as it is now, and why it can't be done. That costs about as much as asking for each, so it is for a ring that is on the screen, and is best asked for at one look (<see cref="Actions.AtOneLook"/>).</summary>
    public IReadOnlyList<ShownLine?> Shown() =>
        [.. now.Lines.Select(line => line is null ? (ShownLine?)null : new ShownLine(line.Words, WhyNot(line)?.Why, line.Asks))];

    private Refusal? WhyNot(RingLine line) => line.Asks is Asked asked ? wouldRefuse(asked)
        : line.Opens!.Lines.All(static one => one is null) ? new(RefusalKind.AgainstTheRules, line.Opens.IsEmpty) : null;

    private void Turn(Ring to)
    {
        // Whoever holds the key has let go of it to come here, and nothing is pointed at yet.
        (now, Pointed, steered, held) = (to, null, false, false);
        pushed = true;
        steering = false;
    }
}
