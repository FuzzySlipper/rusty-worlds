using System.Globalization;
using System.Text.Json;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Time;

/// <summary>What the quest is at: it waits for its hero to stand in the hall by day, trains them there, and is over.</summary>
public enum QuestStage { Waits, Trains, Done, Failed }

/// <summary>Everything a save has of it, as plain values.</summary>
internal sealed record MinuteState
{
    public int Health { get; init; } = 20;
    public Level Rested { get; init; } = new(0, 0, Most: double.MaxValue);
    public int HoursHealed { get; init; }
    public double? DiesAt { get; init; }
    public double? RoomUntil { get; init; }
    public int WagesOwed { get; init; }
    public bool HirelingLeft { get; init; }
    public int BandAt { get; init; }
    public int BandLost { get; init; }
    public QuestStage Quest { get; init; }
    public double? QuestUntil { get; init; }
    public bool InTheHall { get; init; }
    public int Skill { get; init; }
    public int Rounds { get; init; }

    /// <summary>What the gates were last seen as, and what was last told of a holiday.</summary>
    public bool GatesOpen { get; init; }
}

/// <summary>
/// Stands in for Rusty Dagger. It counts seconds, its rounds are minutes, it heals for each whole hour of rest, a foe may come
/// in any minute of a rest, and rest, training, journeys and prison pass all of it at once. The numbers are made up.
/// </summary>
internal sealed class MinuteGame : ITimeRules
{
    internal const double Minute = 60, Hour = 3600, Day = 24 * Hour;
    internal const int Whole = 50;
    private static readonly int[] Holidays = [3, 5, 8];
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    private bool acting;

    internal MinuteGame(double now, MinuteState state, ClockState? saved = null)
    {
        State = state;
        Clock = new Clock(this, List(), saved ?? new ClockState(now));
    }

    internal Clock Clock { get; }
    internal MinuteState State { get; set; }

    /// <summary>The minutes in which a foe comes upon whoever rests.</summary>
    internal HashSet<double> Foes { get; init; } = [];
    internal List<string> Told { get; init; } = [];

    /// <summary>In a cell nothing but death gets at you.</summary>
    bool ITimeRules.MayStop(in Interruption asks, Passage passage) => passage.Doing != "prison" || asks.By == "death";

    /// <summary>What follows the clock, in the order in which it happens at one moment.</summary>
    private Timed[] List() =>
    [
        new Due("illness", () => State.DiesAt, _ => { State = State with { DiesAt = null, Health = 0 }; Tell("the illness kills you"); Clock.Interrupt("death", "You are dead."); }),
        new Every("round", Minute, _ => State = State with { Rounds = State.Rounds + 1 }),
        new Steady("rested", stretch => State = State with { Rested = State.Rested.Pass(stretch, stretch.Doing == "rest" ? 1 : 0) }),
        new Due("a whole hour of rest", () => State.Rested.Reaches((State.HoursHealed + 1) * Hour, Clock.Now, Clock.Doing == "rest" ? 1 : 0),
            _ =>
            {
                State = State with { HoursHealed = State.HoursHealed + 1, Health = Math.Min(Whole, State.Health + 3) };
                // A rest until they are whole again has no length: this is what ends it.
                if (State.Health == Whole && Clock.Passage is { Doing: "rest", Length: null } rest) rest.Finish();
            }),
        new Due("the room", () => State.RoomUntil, _ => { State = State with { RoomUntil = null }; Tell("the room is no longer yours"); Clock.Interrupt("room", "Your room is no longer paid for."); }),
        // Everyone on the road goes a day's way and meets what that day holds, before the news of the week tells where they are.
        new Every("the band on the road", Day, at => State = State with { BandAt = State.BandAt + 20, BandLost = State.BandLost + (Dangerous(at) ? 1 : 0) }),
        new Every("Sunday's news", 7 * Day, _ => Tell($"news: the band has come {State.BandAt} miles and lost {State.BandLost}")),
        new Every("wages", Day, _ =>
        {
            if (State.HirelingLeft) return;
            State = State with { WagesOwed = State.WagesOwed + 1, HirelingLeft = State.WagesOwed + 1 > 20 };
            if (State.HirelingLeft) Tell("your hireling has had enough");
        }),
        new Due("the quest's deadline", () => State.QuestUntil, _ =>
        {
            // It never comes while the quest is in the middle of doing something.
            Assert.False(acting);
            State = State with { QuestUntil = null, Quest = State.Quest == QuestStage.Done ? QuestStage.Done : QuestStage.Failed };
            Tell("the quest's time is up");
        }),
        new Every("a foe", Minute, at => { if (Clock.Doing == "rest" && Foes.Contains(at)) { Tell("a foe comes"); Clock.Interrupt("foe", "A foe is upon you."); } }),
        new LooksAgain("the quest", _ => Act()),
        new AtAStop("what the player sees", _ => State = State with { GatesOpen = Clock.Now % Day / Hour is >= 6 and < 18 }),
        new AtTheEnd("what comes of it", End),
    ];

    /// <summary>The quest does what it can now: in the hall it has its hero trained for three hours, once.</summary>
    private bool Act()
    {
        if (State.Quest != QuestStage.Waits || !State.InTheHall) return false;
        acting = true;
        State = State with { Quest = QuestStage.Trains };
        Tell("training begins");
        Clock.Begin("training", 3 * Hour);
        acting = false;
        return true;
    }

    private void End(Passage passage)
    {
        if (passage is { Doing: "training", GivenUp: false })
        {
            State = State with { Skill = State.Skill + 1, Quest = State.Quest == QuestStage.Trains ? QuestStage.Done : State.Quest, QuestUntil = null };
            Tell("trained");
        }
        // The day on which all of it is over, and none that went by.
        if (passage.Within is null && Holidays.Contains((int)(Clock.Now / Day))) Tell($"holiday {(int)(Clock.Now / Day)}");
        Tell($"{passage.Doing} is over");
    }

    /// <summary>Some days on the road are dangerous, whichever day anyone asks on.</summary>
    internal static bool Dangerous(double at) => (int)(at / Day) % 3 == 1;

    internal void Tell(string what) => Told.Add(string.Create(CultureInfo.InvariantCulture, $"day {(int)(Clock.Now / Day)}, {Clock.Now % Day / Hour:0.###}: {what}"));

    /// <summary>Has all of what was begun pass in such pieces, and saves and loads after some of them. Returns the game it ends in.</summary>
    internal static (MinuteGame Game, Passing Came) Pass(MinuteGame game, Func<double> piece, Func<bool>? saves = null)
    {
        Passing came = Passing.GoesOn;
        while (came == Passing.GoesOn)
        {
            came = game.Clock.Pass(piece());
            if (came != Passing.GoesOn || saves?.Invoke() is not true) continue;
            (MinuteState state, ClockState clock) = JsonSerializer.Deserialize<(MinuteState, ClockState)>(JsonSerializer.Serialize((game.State, game.Clock.Read()), Plain), Plain);
            game = new MinuteGame(0, state, clock) { Foes = game.Foes, Told = game.Told };
        }
        return (game, came);
    }

    /// <summary>Everything there is, to the last digit.</summary>
    internal string World() => string.Create(CultureInfo.InvariantCulture, $"{Clock.Now:R} rested {State.Rested.At(Clock.Now):R} {State with { Rested = default }}\n{string.Join('\n', Told)}");
}
