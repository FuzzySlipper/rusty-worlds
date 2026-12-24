using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Time;

namespace Crossroads.Village;

/// <summary>Everything a save has of the village's time, and of what time does to the player.</summary>
internal sealed record HoursSave(ClockState Clock, double WeatherTold, Level Wet, double Chill, bool Cold, Level Fed, bool Hungry, bool NoFood, double? PoisonedUntil, Vector3 LaidAt, Dealings Dealings);

/// <summary>How wet the ground was at this time.</summary>
internal sealed record GroundSave(double At, Level Wet);

/// <summary>
/// The village's time: its one clock, everything that follows it (<see cref="List"/>), and what the hours do to the player.
/// They get hungry, wet and cold, a wolf's bite festers, and at night on the moor a wolf may come. A room is paid for by the
/// day, an errand has its deadline, and the way to the town takes a day there and back.
/// </summary>
internal sealed class Hours : ITimeRules
{
    internal const string Sleep = "sleep", Rests = "rest", Lies = "lie", Story = "story", Journey = "journey", Lesson = "lesson";
    internal const double Hour = 3600, Festers = 4 * Hour;

    /// <summary>How much of the village's time goes by in a second of watching the way on the map.</summary>
    internal const double MapPace = Hour / 2;

    /// <summary>How near an enemy keeps you from lying down, and how far from where you lay is somewhere else.</summary>
    private const float TooNear = 16, Elsewhere = 12;
    private readonly Village village;
    private readonly Steady soaks;
    private double weatherTold;

    internal Hours(Village village, double start, HoursSave? saved, GroundSave? ground)
    {
        this.village = village;
        saved ??= new(new ClockState(start), start, new(0, start), 0, false, new(1, start), false, false, null, default, new Dealings());
        (weatherTold, Wet, Chill, Cold, Fed, Hungry, NoFood, PoisonedUntil, LaidAt, Dealings) =
            (saved.WeatherTold, saved.Wet, saved.Chill, saved.Cold, saved.Fed, saved.Hungry, saved.NoFood, saved.PoisonedUntil, saved.LaidAt, saved.Dealings);
        Ground = ground?.Wet ?? new(0, start);
        soaks = new Steady("ground", stretch => Ground = Ground.Pass(stretch, (Sky.Raining(stretch.From) ? .3 : VillageMap.Night(stretch.From) ? -.05 : -.15) / Hour)) { From = ground?.At ?? double.NaN };
        Clock = new Clock(this, List(), saved.Clock) { Pace = Village.Pace };
    }

    internal Clock Clock { get; }
    internal double Now => Clock.Now;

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

    internal Dealings Dealings { get; private set; }

    /// <summary>Whether the player is on the way to the town or in it, and it goes on by itself while they watch.</summary>
    internal bool OnTheWay => Dealings.Road is not null && Clock.Passage is not null && Clock.StoppedBy is null;

    /// <summary>Where the player last lay down.</summary>
    internal Vector3 LaidAt { get; private set; }

    /// <summary>
    /// How fast the player's wounds mend, against anyone else's: twice as fast asleep, a quarter as fast starving or cold, and
    /// not at all with poison in them. Only what is sure to end may stop it, or someone beaten would lie there for ever.
    /// </summary>
    internal double Mending => PoisonedUntil is not null ? 0 : (Clock.Doing == Sleep ? 2 : 1) * (Hungry || Cold ? .25 : 1);

    string? ITimeRules.HeldBy => village.Play.HeldBy;

    /// <summary>A rest may be broken by anything. Nothing but falling oneself ends a journey, a lesson, or lying there beaten.</summary>
    bool ITimeRules.MayStop(in Interruption asks, Passage passage) => passage.Doing is Sleep or Rests or Story || asks.By == "you";

    /// <summary>Everything that follows the clock, in the order in which it happens at one moment.</summary>
    private Timed[] List() =>
    [
        new Steady("people", stretch => village.Live(stretch)),
        // Both by the time alone, and whether or not anyone has been told: the ground may have been saved before they were.
        new Turns("light", static time => VillageMap.NextLight(time)),
        new Turns("rain", static time => Sky.NextChange(time)),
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
        soaks,
        new Steady("wet", stretch => Wet = Wet.Pass(stretch, (Roofed ? -.5 : Sky.Raining(stretch.From) ? .5 : -.25) / Hour)),
        new Steady("food", stretch => Fed = Fed.Pass(stretch, FedRate)),
        new Steady("road", stretch => { if (Dealings.Road is Level road && road.Pass(stretch, RoadRate(stretch.From)) is Level on && on != road) Dealings = Dealings with { Road = on }; }),
        new Every("chill", 600, Chills),
        new Due("meal", MealAt, _ => Eat()),
        new Due("empty stomach", () => Hungry ? null : Fed.Reaches(0, Now, FedRate), _ =>
        {
            Hungry = true;
            village.Tell("hunger", "You are starving.", village.Player);
            Clock.Interrupt("hunger", "Your stomach is empty.");
        }),
        new Due("getting up", () => village.NextUp, village.GetUp),
        new Due("rent", () => Dealings.RoomUntil, _ =>
        {
            bool slept = InTheRoom && Clock.Doing is Sleep or Story;
            Dealings = Dealings with { RoomUntil = null };
            village.Tell("rent", "Your room at the inn is no longer paid for.", village.Player);
            if (slept) Clock.Interrupt("rent", "The room is no longer yours.");
        }),
        // Before anyone looks whether it is done: what comes at the deadline comes too late.
        new Due("the errand's deadline", () => Dealings.ErrandUntil, _ => EndErrand(kept: false, "The keeper has waited long enough for her venison.")),
        new Due("the town", () => Dealings.BeenInTown ? null : Dealings.Road?.Reaches(Dealings.ToTown, Now, RoadRate(Now)), _ => Arrive()),
        new Due("home", () => Dealings.Road?.Reaches(2 * Dealings.ToTown, Now, RoadRate(Now)), _ =>
        {
            Dealings = Dealings with { Road = null, BeenInTown = false };
            Asleep(until: null, Journey)?.Finish();
        }),
        new Every("the stall's stock", VillageMap.Day, _ => village.Restock(), 6 * Hour),
        new Every("a storyteller at the inn", VillageMap.Day, _ => TellStory(), 23 * Hour),
        new Every("a wolf in the night", Hour, Prowl),
        new Every("morning", VillageMap.Day, _ => Asleep(until: null)?.Finish(), VillageMap.Morning * Hour),
        new LooksAgain("the errand", _ => LookAtErrand()),
        new AtAStop("people", _ => village.Look()),
        new AtAStop("why", Stopped),
        new AtTheEnd("what came of it", Ended),
    ];

    private Vector3 Feet => village.Roster.StandingOf(village.Player).Feet;
    private bool InTheRoom => Dealings.RoomUntil is not null && VillageMap.AtTheInn(Feet);

    /// <summary>Whether the rain is kept off the player: in a room that is theirs, under the awning, or at a lesson.</summary>
    internal bool Roofed => Clock.Doing == Lesson || Clock.Doing != Journey && (InTheRoom || VillageMap.Roofed(Feet));

    /// <summary>Kilometres in a second: four in an hour, three in the rain, and none while the player does something else.</summary>
    private double RoadRate(double at) => Clock.Doing != Journey ? 0 : (Sky.Raining(at) ? 3 : 4) / Hour;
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

    /// <summary>In the town at last. The lesson passes by itself, and the way home begins when it is over.</summary>
    private void Arrive()
    {
        Dealings = Dealings with { BeenInTown = true };
        village.Tell("town", "You come to the town, and find someone to teach you.", village.Player);
        Clock.Begin(Lesson, 3 * Hour);
    }

    /// <summary>At eleven, for whoever sleeps at the inn. The story takes an hour of the night, and the sleep is an hour longer for it.</summary>
    private void TellStory()
    {
        if (!InTheRoom || Clock.Doing != Sleep) return;
        village.Tell("story", "A storyteller at the inn keeps you up.", village.Player);
        Clock.Begin(Story, Hour);
    }

    /// <summary>
    /// The keeper asks for venison once the player has slept well and is about in the village by day, and takes it when they
    /// come to the stall with it. Neither has a moment of its own.
    /// </summary>
    private bool LookAtErrand()
    {
        if (Clock.Doing is not null || VillageMap.Night(Now) || VillageMap.PlaceAt(Feet) != VillageMap.Village) return false;
        if (!Dealings.Asked && Dealings.Nights > 0)
        {
            // By noon of the day after tomorrow.
            Dealings = Dealings with { Asked = true, ErrandUntil = (Math.Floor(Now / VillageMap.Day) + 2) * VillageMap.Day + 12 * Hour };
            village.Tell("errand", $"The keeper asks you for {Dealings.Wanted} venison by noon of {VillageFacts.TimeOf(Dealings.ErrandUntil.Value).Split(',')[0]}.", village.Player);
            return true;
        }
        if (Dealings.ErrandUntil is null || !VillageMap.AtTheStall(Feet) || !village.Deliver("venison", Dealings.Wanted, Dealings.Pays)) return false;
        EndErrand(kept: true, $"The keeper takes the venison and gives you {Dealings.Pays} coins.");
        return true;
    }

    private void EndErrand(bool kept, string said)
    {
        Dealings = Dealings with { ErrandUntil = null, Kept = kept };
        village.Tell("errand", said, village.Player);
    }

    // What the player can do with their time.

    /// <summary>Why the player can't have a room at the inn, or null.</summary>
    internal string? WhyNoRoom => village.CanPay(1) ? null : "A room at the inn costs a coin, and you have none.";

    /// <summary>Pays for the room at the inn for a day, or for a day longer.</summary>
    internal void HireRoom()
    {
        if (WhyNoRoom is string why)
        {
            Refuse(why);
            return;
        }
        village.Pay(1);
        Dealings = Dealings with { RoomUntil = Math.Max(Now, Dealings.RoomUntil ?? 0) + VillageMap.Day };
        village.Tell("rent", $"The room at the inn is yours until {VillageFacts.TimeOf(Dealings.RoomUntil.Value)}.", village.Player);
    }

    /// <summary>
    /// Sets out for the town and back. Left alone, it goes on a little with every step while the player watches it on the map,
    /// or all of it passes at once.
    /// </summary>
    internal Passing SetOut(double piece = double.PositiveInfinity)
    {
        if (WhyNoRest(Journey) is string why) return Refuse(why);
        GiveUp();
        Dealings = Dealings with { Road = new Level(0, Now, Most: 2 * Dealings.ToTown), BeenInTown = false };
        LaidAt = Feet;
        village.Tell("journey", "You set out for the town.", village.Player);
        Clock.Begin(Journey);
        return Pass(piece);
    }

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
        return WhyNoRest() is string why ? Refuse(why) : Pass(piece);
    }

    /// <summary>Has a piece of what was begun pass, or all of it.</summary>
    internal Passing Pass(double piece = double.PositiveInfinity)
    {
        Passing came = Clock.Pass(piece);
        // Whoever falls doesn't go back to sleep.
        if (came == Passing.Stopped && Clock.Passage?.Doing != Lies && village.Ledger.FateOf(village.Player) != Fate.Alive) GiveUp();
        return came;
    }

    /// <summary>Tells what has broken off a rest, at that moment. It is also said when one is over or play goes on: then nothing passes.</summary>
    private void Stopped(Passage stopped)
    {
        if (Clock is not { Doing: not null, StoppedBy: Interruption by }) return;
        village.Tell("stopped", $"Your {stopped.Doing} is broken off{(stopped.Left is double left ? $", with {left / Hour:0.#} hours left" : "")}: {by.Why}", village.Player, by.By, by.Why);
    }

    /// <summary>What was broken off is over for good.</summary>
    internal void GiveUp()
    {
        while (Clock.Passage is Passage waits) waits.GiveUp();
    }

    /// <summary>The player has gone somewhere, and may no longer be where they lay, or be at the stall now.</summary>
    internal void Went(Vector3 from, Vector3 to)
    {
        if (Clock.Passage is not null && Vector3.Distance(to, LaidAt) > Elsewhere) GiveUp();
        if (VillageMap.AtTheStall(to) && !VillageMap.AtTheStall(from) || VillageMap.PlaceAt(to) != VillageMap.PlaceAt(from)) Clock.Look();
    }

    /// <summary>The player has gone down, got up or died.</summary>
    internal void Became(Fate fate, string how)
    {
        if (fate == Fate.Alive) Asleep(until: null, Lies)?.Finish();
        else if (Clock.Doing is null) GiveUp();
        else Clock.Interrupt("you", how);
    }

    internal HoursSave Save() => new(Clock.Read(), weatherTold, Wet, Chill, Cold, Fed, Hungry, NoFood, PoisonedUntil, LaidAt, Dealings);
    internal GroundSave SaveGround() => new(soaks.Reached, Ground);

    private Passing LieDown(string doing, double? length, double piece = double.PositiveInfinity)
    {
        if (WhyNoRest(doing) is string why) return Refuse(why);
        GiveUp();
        LaidAt = village.Roster.StandingOf(village.Player).Feet;
        Clock.Begin(doing, length);
        return Pass(piece);
    }

    /// <summary>Why the player can't lie down or set out now, or null. It names no one, because they may not have seen who it is.</summary>
    internal string? WhyNoRest(string doing = Sleep)
    {
        Fate fate = village.Ledger.FateOf(village.Player);
        if (village.Play.HeldBy is string held) return $"Not while {held} holds the world.";
        if (fate == Fate.Dead) return "You are dead.";
        if (doing != Lies && fate != Fate.Alive) return "You are down.";
        return doing != Lies && village.EnemyWithin(TooNear) ? $"You can't {(doing == Journey ? "set out" : "rest")} with an enemy so near." : null;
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

    /// <summary>What happens once, however the time was cut or broken.</summary>
    private void Ended(Passage passage)
    {
        string hours = $"{passage.Passed / Hour:0.#}{(passage is { GivenUp: true, Length: double length } ? $" of {length / Hour:0.#}" : "")} hours";
        switch (passage.Doing)
        {
            case Journey:
                Dealings = Dealings with { Road = null, BeenInTown = false, Journeys = Dealings.Journeys + (passage.GivenUp ? 0 : 1) };
                village.Tell("journey", passage.GivenUp ? "You turn back." : $"You are home again after {hours} on the road.", village.Player);
                break;
            case Lesson:
                if (passage.GivenUp) break;
                Dealings = Dealings with { Lessons = Dealings.Lessons + 1 };
                village.Tell("lesson", $"You have learned something in {hours}.", village.Player);
                break;
            case Story:
                village.Tell("story", "The story is over.", village.Player);
                break;
            default:
                if (passage is { Doing: Sleep, GivenUp: false, Passed: >= 6 * Hour }) Dealings = Dealings with { Nights = Dealings.Nights + 1 };
                village.Tell("rest", $"You {passage.Doing switch { Sleep => "slept", Rests => "rested", _ => "lay there" }} for {hours}.", village.Player);
                break;
        }
        Clock.Look();
    }
}
