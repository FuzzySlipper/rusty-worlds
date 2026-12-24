namespace RustyWorlds.Time;

/// <summary>Someone or something that asks for the player while time passes: a wolf, a message, an empty stomach.</summary>
/// <param name="By">Who or what asks, by the game's word for it.</param>
/// <param name="Why">What for, in words the player can read.</param>
public readonly record struct Interruption(string By, string Why);

/// <summary>How far time came when it was told to pass.</summary>
public enum Passing
{
    /// <summary>The piece has passed, and there is more to come.</summary>
    GoesOn,

    /// <summary>Something wants the player (<see cref="Clock.StoppedBy"/>). The rest can be taken up again or given up.</summary>
    Stopped,

    /// <summary>All of it has passed. If something had been stopped before it began, that is still waiting.</summary>
    Over,

    /// <summary>Something holds the world still, from the start or since a moment on the way.</summary>
    Held,
}

/// <summary>
/// Time that passes at once for some reason: a night's sleep, a journey, a lesson, a month in prison. It has a beginning, any
/// number of pieces, and one end. Get one from <see cref="Clock.Begin"/>.
/// </summary>
public sealed class Passage
{
    private readonly Clock clock;
    private double waited;

    // Since when time hasn't been its own, because it was stopped or something else began. Null between two pieces.
    private double? waitingSince;

    internal Passage(Clock clock, Passage? within, PassageState state)
    {
        (this.clock, Within, Doing, Began, Length) = (clock, within, state.Doing, state.Began, state.Length);
        (waited, waitingSince) = (state.Waited, state.WaitingSince);
    }

    /// <summary>What the player does in it, by the game's word for it.</summary>
    public string Doing { get; }

    /// <summary>When it began, by the game's clock.</summary>
    public double Began { get; }

    /// <summary>How long it takes in all, without what passes inside it. Null while nobody knows, as on a journey that ends on arrival.</summary>
    public double? Length { get; }

    /// <summary>
    /// The passage this one is inside, if any: the journey during which a lesson is given. One that was begun after another
    /// had been stopped isn't inside it.
    /// </summary>
    public Passage? Within { get; }

    /// <summary>How much of it has passed, without what passed inside it or while it was stopped.</summary>
    public double Passed => (waitingSince ?? clock.Now) - Began - waited;

    /// <summary>How much is left, or null when nobody knows.</summary>
    public double? Left => Began + Length + waited is double ends ? Math.Max(0, ends - (waitingSince ?? clock.Now)) : null;

    /// <summary>Whether it ended before its time.</summary>
    public bool GivenUp { get; private set; }

    /// <summary>When it would end if it went on from now.</summary>
    internal double? Ends => Began + Length + Waited;

    private double Waited => waitingSince is double since ? waited + (clock.Now - since) : waited;

    /// <summary>Whether it was ended by the game, and is over as soon as the present moment is done.</summary>
    internal bool Closed { get; private set; }

    /// <summary>
    /// It is over, because it has come to what it was for: the party has arrived, or you are whole again. Whatever is inside it
    /// is given up. While time passes, it ends once everything at this moment has happened.
    /// </summary>
    public void Finish() => clock.Close(this, givenUp: false);

    /// <summary>The player gives up what is left of it, and of whatever is inside it. What has passed has passed.</summary>
    public void GiveUp() => clock.Close(this, givenUp: true);

    internal void Close(bool givenUp) => (Closed, GivenUp) = (true, GivenUp || givenUp);

    /// <summary>Whether time that passes now isn't its own.</summary>
    internal bool Waits => waitingSince is not null;

    /// <summary>From now on the time is its own.</summary>
    internal void GoOn() => (waited, waitingSince) = (Waited, null);

    internal void Wait() => waitingSince ??= clock.Now;
    internal PassageState Read() => new(Doing, Began, Length, waited, waitingSince, Within is not null);
}

/// <summary>What a save has of one passage, as plain values.</summary>
/// <param name="Doing">What the player does in it.</param>
/// <param name="Began">When it began.</param>
/// <param name="Length">How long it takes in all, if anybody knows.</param>
/// <param name="Waited">How much time since then wasn't its own.</param>
/// <param name="WaitingSince">Since when the time hasn't been its own again, or null when it was going on.</param>
/// <param name="Inside">Whether it is inside the one before it, and not just begun after that one was stopped.</param>
public sealed record PassageState(string Doing, double Began, double? Length = null, double Waited = 0, double? WaitingSince = null, bool Inside = false);

/// <summary>What a save has of the clock, as plain values. What follows the clock is saved by whoever owns it.</summary>
/// <param name="Now">The time by the game's clock.</param>
/// <param name="Played">How many seconds have been played.</param>
public sealed record ClockState(double Now, double Played = 0)
{
    /// <summary>What was passing or had been stopped, the last to have begun at the end.</summary>
    public IReadOnlyList<PassageState> Passages { get; init; } = [];
    public Interruption? StoppedBy { get; init; }
}
