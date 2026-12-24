using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Time;

namespace Crossroads.Village;

/// <summary>Everything a save has of the village's time, and of what time does to the player.</summary>
internal sealed record HoursSave(ClockState Clock, double WeatherTold, Level Ground, Level Wet, double Chill, bool Cold, Level Fed, bool Hungry, bool NoFood, double? PoisonedUntil, Vector3 LaidAt);

/// <summary>
/// The village's time: its one clock, everything that follows it (<see cref="List"/>), and what the hours do to the player.
/// They get hungry, wet and cold, a wolf's bite festers, and at night on the moor a wolf may come.
/// </summary>
internal sealed class Hours : ITimeRules
{
    internal const string Sleep = "sleep", Rests = "rest", Lies = "lie";
    internal const double Hour = 3600, Festers = 4 * Hour;

    /// <summary>How near an enemy keeps you from lying down, and how far from where you lay is somewhere else.</summary>
    private const float TooNear = 16, Elsewhere = 12;
    private readonly Village village;
    private double weatherTold;

    internal Hours(Village village, double start, HoursSave? saved, double peopleAt)
    {
        this.village = village;
        saved ??= new(new ClockState(start), start, new(0, start), new(0, start), 0, false, new(1, start), false, false, null, default);
        (weatherTold, Ground, Wet, Chill, Cold, Fed, Hungry, NoFood, PoisonedUntil, LaidAt) =
            (saved.WeatherTold, saved.Ground, saved.Wet, saved.Chill, saved.Cold, saved.Fed, saved.Hungry, saved.NoFood, saved.PoisonedUntil, saved.LaidAt);
        Clock = new Clock(this, List(peopleAt), saved.Clock) { Pace = Village.Pace };
    }

    internal Clock Clock { get; }
    internal double Now => Clock.Now;

    /// <summary>What holds the world still, such as an open menu.</summary>
    internal string? HeldBy { get; set; }

    /// <summary>How wet the ground is, and the player: 0 is dry and 1 is soaked.</summary>
    internal Level Ground { get; private set; }
    internal Level Wet { get; private set; }

    /// <summary>How chilled the player is, from 0 to 1. It feeds on being wet, so it goes in steps.</summary>
    internal double Chill { get; private set; }
    internal bool Cold { get; private set; }

    /// <summary>How well fed the player is: 1 is full.</summary>
    internal Level Fed { get; private set; }
    internal bool Hungry { get; private set; }

    /// <summary>Whether the player has looked for something to eat and found nothing. Whoever gives them something says so.</summary>
    internal bool NoFood { get; set; }
    internal double? PoisonedUntil { get; private set; }

    /// <summary>Where the player last lay down.</summary>
    internal Vector3 LaidAt { get; private set; }

    /// <summary>
    /// How fast the player's wounds mend, against anyone else's: twice as fast asleep, a quarter as fast starving or cold, and
    /// not at all with poison in them. Only what is sure to end may stop it, or someone beaten would lie there for ever.
    /// </summary>
    internal double Mending => PoisonedUntil is not null ? 0 : (Clock.Doing == Sleep ? 2 : 1) * (Hungry || Cold ? .25 : 1);

    string? ITimeRules.HeldBy => HeldBy;

    /// <summary>Someone who lies there beaten isn't woken by an empty stomach.</summary>
    bool ITimeRules.MayStop(in Interruption asks, Passage passage) => passage.Doing != Lies || asks.By is not ("hunger" or "cold");

    /// <summary>Everything that follows the clock, in the order in which it happens at one moment.</summary>
    private Timed[] List(double peopleAt) =>
    [
        new Steady("people", stretch => village.Live(stretch)) { From = peopleAt },
        new Turns("light", static time => VillageMap.NextLight(time)),
        new Due("weather", () => Sky.NextChange(weatherTold), at =>
        {
            weatherTold = at;
            village.Tell("weather", Sky.Raining(at) ? "It begins to rain." : "The rain stops.");
        }),
        new Due("poison", () => PoisonedUntil, _ =>
        {
            PoisonedUntil = null;
            village.Tell("poison", "The bite has stopped festering.", village.Player);
        }),
        new Steady("ground", stretch => Ground = Ground.Pass(stretch, (Sky.Raining(stretch.From) ? .3 : VillageMap.Night(stretch.From) ? -.05 : -.15) / Hour)),
        new Steady("wet", stretch => Wet = Wet.Pass(stretch, (Roofed ? -.5 : Sky.Raining(stretch.From) ? .5 : -.25) / Hour)),
        new Steady("food", stretch => Fed = Fed.Pass(stretch, FedRate)),
        new Every("chill", 600, Chills),
        new Due("meal", MealAt, _ => Eat()),
        new Due("empty stomach", () => Hungry ? null : Fed.Reaches(0, Now, FedRate), _ =>
        {
            Hungry = true;
            village.Tell("hunger", "You are starving.", village.Player);
            Clock.Interrupt("hunger", "Your stomach is empty.");
        }),
        new Due("getting up", () => village.NextUp, village.GetUp),
        new Every("a wolf in the night", Hour, Prowl),
        new Every("morning", VillageMap.Day, _ => Asleep(until: null)?.Finish(), VillageMap.Morning * Hour),
        new AtAStop("people", _ => village.Look()),
        new AtTheEnd("rest", Rested),
    ];

    private bool Roofed => VillageMap.Roofed(village.Roster.StandingOf(village.Player).Feet);
    private double FedRate => -1 / ((Clock.Doing == Sleep ? 48 : 24) * Hour);

    /// <summary>Wet clothes chill, and dry ones warm up again.</summary>
    private void Chills(double at)
    {
        double wet = Wet.At(at);
        Chill = Math.Clamp(Chill + (wet > 0 ? .06 * wet : -.05), 0, 1);
        if (!Cold && Chill >= .5)
        {
            Cold = true;
            village.Tell("cold", "You are wet and cold.", village.Player);
            Clock.Interrupt("cold", "You are wet and cold.");
        }
        else if (Cold && Chill < .25)
        {
            Cold = false;
            village.Tell("cold", "You are warm again.", village.Player);
        }
    }

    /// <summary>Awake, the player eats as soon as they are half empty, if they have anything.</summary>
    private double? MealAt() => NoFood || Clock.Doing is Sleep or Lies ? null : Fed.At(Now) <= .5 ? Now : Fed.Reaches(.5, Now, FedRate);

    private void Eat()
    {
        NoFood = !village.EatOne();
        if (NoFood) return;
        (Fed, Hungry) = (Fed.Set(Now, Fed.At(Now) + .4), false);
        village.Tell("meal", "You eat an apple.", village.Player);
    }

    /// <summary>A bite festers for some hours from now.</summary>
    internal void Bitten() => PoisonedUntil = Now + Festers;

    /// <summary>On the hour, at night, in the open on the moor: whether a wolf finds whoever sleeps there.</summary>
    private void Prowl(double at)
    {
        if (Clock.Doing != Sleep || !VillageMap.Night(at) || !Dice.Falls("wolf", at, onceIn: 5) || village.Prowler() is not string wolf) return;
        village.Tell("wolf", $"{wolf} comes upon your camp.", village.Player, wolf);
        Clock.Interrupt("wolf", $"{wolf} is at your camp.");
    }

    // What the player can do with their time.

    /// <summary>Lies down for so many hours. Of what is begun or gone back to, all passes unless it is asked for in pieces.</summary>
    internal Passing Rest(double hours, double piece = double.PositiveInfinity) => LieDown(hours >= 4 || VillageMap.Night(Now) ? Sleep : Rests, hours * Hour, piece);

    /// <summary>Lies down until morning, however long that is.</summary>
    internal Passing SleepUntilMorning(double piece = double.PositiveInfinity) => LieDown(Sleep, null, piece);

    /// <summary>
    /// The one key for it: goes back to a rest that was broken, sleeps until morning at night, and rests for six hours by day.
    /// Someone who is down lies there until they can get up.
    /// </summary>
    internal Passing Rest() => village.Ledger.FateOf(village.Player) == Fate.Down ? LieDown(Lies, null)
        : Clock.Passage is not null ? GoOn() : VillageMap.Night(Now) ? SleepUntilMorning() : Rest(6);

    /// <summary>Goes back to what was broken off.</summary>
    internal Passing GoOn(double piece = double.PositiveInfinity)
    {
        if (Clock.Passage is null) return Refuse("There is nothing to go back to.");
        return Refusal() is string why ? Refuse(why) : Pass(piece);
    }

    /// <summary>Has a piece of what was begun pass, or all of it.</summary>
    internal Passing Pass(double piece = double.PositiveInfinity)
    {
        Passing came = Clock.Pass(piece);
        if (came != Passing.Stopped || Clock is not { StoppedBy: Interruption by, Passage: Passage stopped }) return came;
        village.Tell("stopped", $"Your {stopped.Doing} is broken off{(stopped.Left is double left ? $", with {left / Hour:0.#} hours left" : "")}.", village.Player, by.By, by.Why);
        // Whoever falls doesn't go back to sleep.
        if (stopped.Doing != Lies && village.Ledger.FateOf(village.Player) != Fate.Alive) GiveUp();
        return came;
    }

    /// <summary>What was broken off is over for good.</summary>
    internal void GiveUp()
    {
        while (Clock.Passage is Passage waits) waits.GiveUp();
    }

    /// <summary>The player has gone somewhere, and is no longer where they lay.</summary>
    internal void Went(Vector3 feet)
    {
        if (Clock.Passage is not null && Vector3.Distance(feet, LaidAt) > Elsewhere) GiveUp();
    }

    /// <summary>The player has gone down, got up or died.</summary>
    internal void Became(Fate fate, string how)
    {
        if (fate == Fate.Alive) Asleep(until: null, Lies)?.Finish();
        else if (Clock.Doing is null) GiveUp();
        else Clock.Interrupt("you", how);
    }

    internal HoursSave Save() => new(Clock.Read(), weatherTold, Ground, Wet, Chill, Cold, Fed, Hungry, NoFood, PoisonedUntil, LaidAt);

    private Passing LieDown(string doing, double? length, double piece = double.PositiveInfinity)
    {
        if (Refusal(doing) is string why) return Refuse(why);
        GiveUp();
        LaidAt = village.Roster.StandingOf(village.Player).Feet;
        Clock.Begin(doing, length);
        return Pass(piece);
    }

    private string? Refusal(string doing = Sleep)
    {
        Fate fate = village.Ledger.FateOf(village.Player);
        if (HeldBy is string held) return $"Not while {held} is open.";
        if (fate == Fate.Dead) return "You are dead.";
        if (doing != Lies && fate != Fate.Alive) return "You are down.";
        return doing != Lies && village.EnemyWithin(TooNear) is string enemy ? $"You can't rest with {enemy} about." : null;
    }

    private Passing Refuse(string why)
    {
        village.Tell("refused", why, village.Player);
        return Passing.Held;
    }

    /// <summary>The passage of this kind that has this length, or none, whether it is passing, waiting or has another inside it.</summary>
    private Passage? Asleep(double? until, string doing = Sleep)
    {
        for (Passage? passage = Clock.Passage; passage is not null; passage = passage.Within)
            if (passage.Doing == doing && passage.Length == until) return passage;
        return null;
    }

    private void Rested(Passage passage)
    {
        string did = passage.Doing switch { Sleep => "slept", Rests => "rested", Lies => "lay there", _ => "were busy" };
        string of = passage is { GivenUp: true, Length: double length } ? $" of {length / Hour:0.#}" : "";
        village.Tell("rest", $"You {did} for {passage.Passed / Hour:0.#}{of} hours.", village.Player);
    }
}
