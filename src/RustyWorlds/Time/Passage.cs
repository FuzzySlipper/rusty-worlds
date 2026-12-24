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

    /// <summary>All of it has passed.</summary>
    Over,

    /// <summary>The world stands still just now, so nothing passed.</summary>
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

    // Since when time hasn't been its own, because something inside it passes, or it was stopped, or it is between two pieces.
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

    /// <summary>The passage this one is inside, if any: the journey during which a lesson is given.</summary>
    public Passage? Within { get; }

    /// <summary>How much of it has passed, without what passed inside it or while it was stopped.</summary>
    public double Passed => (waitingSince ?? clock.Now) - Began - waited;

    /// <summary>How much is left, or null when nobody knows.</summary>
    public double? Left => Ends is double ends ? Math.Max(0, ends - (waitingSince ?? clock.Now)) : null;

    /// <summary>Whether it ended before its time.</summary>
    public bool GivenUp { get; private set; }

    internal double? Ends => Began + Length + waited;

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

    /// <summary>From now on the time is its own.</summary>
    internal void GoOn()
    {
        if (waitingSince is double since) waited += clock.Now - since;
        waitingSince = null;
    }

    internal void Wait() => waitingSince ??= clock.Now;

    /// <summary>It was saved a little earlier than something else, and went on until the clock's time now.</summary>
    internal void Missed() => waitingSince = clock.Now;
    internal PassageState Read() => new(Doing, Began, Length, waited, waitingSince ?? clock.Now);
}

/// <summary>What a save has of one passage, as plain values.</summary>
/// <param name="Doing">What the player does in it.</param>
/// <param name="Began">When it began.</param>
/// <param name="Length">How long it takes in all, if anybody knows.</param>
/// <param name="Waited">How much time since then wasn't its own.</param>
/// <param name="WaitingSince">Since when the time hasn't been its own again.</param>
public sealed record PassageState(string Doing, double Began, double? Length, double Waited, double WaitingSince);

/// <summary>What a save has of the clock, as plain values. What follows the clock is saved by whoever owns it.</summary>
/// <param name="Now">The time by the game's clock.</param>
/// <param name="Played">How many seconds have been played.</param>
public sealed record ClockState(double Now, double Played = 0)
{
    /// <summary>What was passing, from the outside in.</summary>
    public IReadOnlyList<PassageState> Passages { get; init; } = [];
    public Interruption? StoppedBy { get; init; }
}
