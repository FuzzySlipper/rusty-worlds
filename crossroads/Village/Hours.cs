using System.Numerics;
using RustyWorlds.Developing;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace Crossroads.Village;

/// <summary>Everything a save has of the village's time, but for what it does to bodies, which goes with each of them.</summary>
internal sealed record HoursSave(ClockState Clock, double WeatherTold, bool NoFood, Vector3 LaidAt, Dealings Dealings, QuestsState? Quests);

/// <summary>How wet the ground was at this time.</summary>
internal sealed record GroundSave(double At, Level Wet);

/// <summary>
/// The village's time: its one clock, everything that follows it (<see cref="List"/>), and what the hours do to the player.
/// They get hungry, wet and cold (<see cref="Needs"/>), and at night on the moor a wolf may come. A room is paid for by the
/// day, the keeper wants venison by a certain noon (<see cref="KeepersVenison"/>), the way to the town takes a day there and back, and whoever gives themselves up to the
/// guard spends a month in a cell.
/// </summary>
internal sealed class Hours : ITimeRules
{
    internal const string Sleep = "sleep", Rests = "rest", Lies = "lie", Story = "story", Journey = "journey", Lesson = "lesson", Cell = "cell";
    internal const double Hour = 3600;

    /// <summary>How much of the village's time goes by in a second of watching the way on the map.</summary>
    internal const double MapPace = Hour / 2;

    /// <summary>How long the player is locked up, and how much of it goes by in a second of watching.</summary>
    internal const double Term = 30 * VillageMap.Day, CellPace = 5 * VillageMap.Day;

    /// <summary>How near an enemy keeps you from lying down, and how far from where you lay is somewhere else.</summary>
    internal const float TooNear = 16;
    private const float Elsewhere = 12;
    private readonly Village village;
    private readonly Steady soaks;
    private double weatherTold;

    internal Hours(Village village, double start, HoursSave? saved, GroundSave? ground)
    {
        this.village = village;
        saved ??= new(new ClockState(start), start, false, default, new Dealings(), null);
        (weatherTold, NoFood, LaidAt, Dealings) = (saved.WeatherTold, saved.NoFood, saved.LaidAt, saved.Dealings);
        Ground = ground?.Wet ?? new(0, start);
        soaks = new Steady("ground", stretch => Ground = Ground.Pass(stretch, (Sky.Raining(stretch.From) ? .3 : VillageMap.Night(stretch.From) ? -.05 : -.15) / Hour)) { From = ground?.At ?? double.NaN };
        Quests = new Quests(village.HasRobbers ? [KeepersVenison.Kind(village, this), RobberOnTheMoor.Kind(village, this)] : [KeepersVenison.Kind(village, this)], village.Warned.Add, new Wants(this));
        if (saved.Quests is QuestsState quests) Quests.Restore(quests);
        else
        {
            Quests.Take(KeepersVenison.Name, start);
            if (village.HasRobbers) Quests.Take(RobberOnTheMoor.Name, start);
        }
        Clock = new Clock(this, List(), saved.Clock) { Pace = Village.Pace };
    }

    internal Clock Clock { get; }
    internal double Now => Clock.Now;

    /// <summary>How wet the ground is: 0 is dry and 1 is soaked.</summary>
    internal Level Ground { get; private set; }

    /// <summary>Whether the player has looked for something to eat and found nothing. Whoever gives them something says so.</summary>
    internal bool NoFood { get; set; }

    // The wolf that has come upon the camp, for as long as it takes to say what broke the sleep.
    private string? prowls;

    internal Dealings Dealings { get; private set; }

    /// <summary>What others want of the player.</summary>
    internal Quests Quests { get; }
    internal Quest? Venison => Quests.All.FirstOrDefault(static quest => quest.Kind.Name == KeepersVenison.Name);

    /// <summary>The last quest about a robber, in a village that has any.</summary>
    internal Quest? Robbery => Quests.All.LastOrDefault(static quest => quest.Kind.Name == RobberOnTheMoor.Name);

    /// <summary>Whoever a robber holds or held, by name, while that quest goes on.</summary>
    internal string? Trader { get { for (int i = Quests.All.Count - 1; i >= 0; i--) if (Quests.All[i] is { IsOpen: true } quest && quest.Kind.Name == RobberOnTheMoor.Name) return quest[RobberOnTheMoor.Trader]; return null; } }

    private sealed class Wants(Hours hours) : IQuestRules
    {
        private readonly KeepersVenison.Rules venison = new();
        public bool Knows(string asker, Quest quest) => quest.Kind.Name == RobberOnTheMoor.Name && RobberOnTheMoor.Knows(hours, quest);
        public QuestState? Changed(QuestState saved, string why) => venison.Changed(saved, why);
    }

    /// <summary>The guard hears that the robber is dead.</summary>
    internal void Reports(Quest quest)
    {
        Dealings = Dealings with { Reported = quest.Name };
        Tells(RobberOnTheMoor.Learns);
    }

    /// <summary>What the player says to the guard about the robber: that they will see to it or won't, or how it stands. Or they take along whoever he holds.</summary>
    internal void Deals(QuestAnswer? says, ActorId? takes)
    {
        if (takes is ActorId her) village.Join(her);
        else if (Robbery is not { IsOpen: true } quest) return;
        else if (says is QuestAnswer answer)
        {
            if (Quests.Answers(quest, answer, Now) is not null) return;
            if (answer == QuestAnswer.Yes) village.Gets("bandage", RobberOnTheMoor.Bandages);
            village.Tell("robber", village.Player, why: answer == QuestAnswer.Yes ? "yes" : "no");
        }
        else if (quest.Has(RobberOnTheMoor.IsDead)) Reports(quest);
        else village.Tell("robber", village.Player, why: "not yet");
    }

    /// <summary>The number of the next friend of a robber.</summary>
    internal ulong NextFriend()
    {
        Dealings = Dealings with { FriendsCame = Dealings.FriendsCame + 1 };
        return (ulong)Dealings.FriendsCame - 1;
    }

    internal void Tried(int times) => Dealings = Dealings with { FriendsTried = times };

    /// <summary>In the morning another robber has his fire where the last one had it, once that is settled, and the guard asks again.</summary>
    private void AnotherRobber()
    {
        if (Robbery is { IsOpen: true } || Quests.TryTake(RobberOnTheMoor.Name, Now, out _) is null) return;
        village.Fills(VillageMap.Moor);
    }

    // Something has happened that a quest may wait for. It can be in the middle of a stretch of time, so the clock looks after the step.
    private bool told;
    internal void Tells(string what)
    {
        Quests.Tell(what);
        told = true;
    }

    internal void Catches()
    {
        if (!told) return;
        told = false;
        Clock.Look();
    }

    /// <summary>Whether the player is awake, on their feet and on the moor.</summary>
    internal bool IsOnTheMoor => Clock.Doing is null && village.Ledger.FateOf(village.Player) == Fate.Alive && VillageMap.PlaceAt(Feet) == VillageMap.Moor;

    /// <summary>Whether the player is on the way to the town or in it, and it goes on by itself while they watch.</summary>
    internal bool OnTheWay => Dealings.Road is not null && Clock.Passage is not null && Clock.StoppedBy is null;

    /// <summary>Whether the player sits in the cell.</summary>
    internal bool LockedUp => Clock.Passage?.Doing == Cell && Clock.StoppedBy is null;

    /// <summary>Where the player last lay down.</summary>
    internal Vector3 LaidAt { get; private set; }

    /// <summary>
    /// How fast the player's wounds mend, against anyone else's: twice as fast asleep, and a quarter as fast starving or cold.
    /// Neither may stop it, or someone beaten would lie there for ever.
    /// </summary>
    internal double Mending => (Clock.Doing == Sleep ? 2 : 1) * (village.Is(village.Player, Needs.Starving) || village.Is(village.Player, Needs.Cold) ? .25 : 1);

    string? ITimeRules.HeldBy => village.Play.HeldBy;

    /// <summary>A rest may be broken by anything. Nothing but falling oneself ends a journey, a lesson, or lying there beaten, and only death gets anyone out of the cell.</summary>
    bool ITimeRules.MayStop(in Interruption asks, Passage passage) =>
        passage.Doing is Sleep or Rests or Story || asks.By == "you" && (passage.Doing != Cell || village.Ledger.FateOf(village.Player) == Fate.Dead);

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
            // In the cell nobody knows whether it rains.
            if (Clock.Doing != Cell) village.Tell("weather", why: Sky.Raining(at) ? "rain" : "dry");
        }),
        // Venom wears off, a wound is healed enough to get up with, somebody falls, the player is cold or starving.
        new Due("bodies", () => village.Bodies.Next, village.Bodies.Happen),
        soaks,
        new Steady("road", stretch => { if (Dealings.Road is Level road && road.Pass(stretch, RoadRate(stretch.From)) is Level on && on != road) Dealings = Dealings with { Road = on }; }),
        new Due("meal", () => !NoFood && Clock.Doing is not (Sleep or Lies or Cell) && village.Is(village.Player, Needs.Peckish) ? Now : null, _ => Eat()),
        new Due("rent", () => Dealings.RoomUntil, _ =>
        {
            bool slept = InTheRoom && Clock.Doing is Sleep or Story;
            Dealings = Dealings with { RoomUntil = null };
            village.Tell("rent", village.Player);
            if (slept) Clock.Interrupt("rent", "The room is no longer yours.");
        }),
        // Before anyone looks whether it is done: what comes at the deadline comes too late.
        new Due("what quests wait for", () => Quests.NextAt, Quests.SettleAt),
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
        .. village.HasRobbers ? [new Every("another robber", VillageMap.Day, _ => AnotherRobber(), VillageMap.Morning * Hour)] : Array.Empty<Timed>(),
        new LooksAgain("quests", Quests.Look),
        new AtAStop("people", _ => village.Look()),
        new AtAStop("why", Stopped),
        new AtTheEnd("what came of it", Ended),
    ];

    private Vector3 Feet => village.Roster.StandingOf(village.Player).Feet;

    /// <summary>Whether the player is about in the village by day, and at nothing that takes hours.</summary>
    internal bool IsAbout => Clock.Doing is null && !VillageMap.Night(Now) && VillageMap.PlaceAt(Feet) == VillageMap.Village;
    internal bool AtTheStall => VillageMap.AtTheStall(Feet);
    private bool InTheRoom => Dealings.RoomUntil is not null && VillageMap.AtTheInn(Feet);

    /// <summary>Whether the rain is kept off the player: in a room that is theirs, under the awning, at a lesson, or in the cell.</summary>
    internal bool Roofed => Clock.Doing is Lesson or Cell || Clock.Doing != Journey && (InTheRoom || VillageMap.Roofed(Feet));

    /// <summary>Kilometres in a second: four in an hour, three in the rain, and none while the player does something else.</summary>
    private double RoadRate(double at) => Clock.Doing != Journey ? 0 : (Sky.Raining(at) ? 3 : 4) / Hour;

    /// <summary>
    /// How fast the player hungers, gets wet, is chilled and tires from this moment on, by what they do and where they are. The
    /// same holds whether they walk, sleep or are on the way to the town, so the same hours do the same. In the cell there is
    /// bread and water, and nothing to do but rest.
    /// </summary>
    internal double RateOf(GaugeKind gauge, double at) =>
        gauge == Needs.Food ? Clock.Doing == Cell ? 1 / (24 * Hour) : -village.Rules.Toil / ((Clock.Doing == Sleep ? 48 : 24) * Hour)
        : gauge == Needs.Wet ? (Roofed ? -.5 : Sky.Raining(at) ? .5 : -.25) / Hour
        : gauge == Needs.Chill ? village.AmountOf(village.Player, Needs.Wet) is double wet and > 0 && village.Rules.Toil > 0 ? .36 * wet * village.Rules.Toil / Hour : -.3 / Hour
        : gauge != Needs.Tiredness ? 0
        : Clock.Doing is Sleep or Rests or Lies or Cell ? -1 / (12 * Hour) : RoadRate(at) / Needs.Far * village.Rules.Toil;

    /// <summary>The player is told once that they starve or are cold, and either breaks a rest.</summary>
    internal void Came(GaugeMark mark)
    {
        if (mark == Needs.Cold)
        {
            village.Tell("cold", village.Player, why: "cold");
            Clock.Interrupt("cold", "You are wet and cold.");
        }
        else if (mark == Needs.Starving)
        {
            village.Tell("hunger", village.Player);
            village.Bodies.Give(village.Player, Ailments.Hunger, village.Hundredth(village.Player));
            Clock.Interrupt("hunger", "Your stomach is empty.");
        }
        else if (mark == Needs.Weary) village.Tell("tired", village.Player, why: "tired");
    }

    private void Eat()
    {
        NoFood = !village.EatOne();
        if (NoFood) return;
        village.Bodies.Change(village.Player, Needs.Food, .4);
        village.Tell("meal", village.Player, with: "apple");
    }

    /// <summary>On the hour, at night, in the open on the moor: whether a wolf finds whoever sleeps there.</summary>
    private void Prowl(double at)
    {
        if (Clock.Doing != Sleep || !VillageMap.Night(at) || !Dice.Falls("wolf", at, onceIn: 5) || village.Prowler() is not string wolf) return;
        prowls = wolf;
        village.Tell("wolf", village.Player, wolf);
        Clock.Interrupt("wolf", "A wolf is at your camp.");
    }

    /// <summary>In the town at last. The lesson passes by itself, and the way home begins when it is over.</summary>
    private void Arrive()
    {
        Dealings = Dealings with { BeenInTown = true };
        village.Tell("town", village.Player);
        Clock.Begin(Lesson, 3 * Hour);
    }

    /// <summary>At eleven, for whoever sleeps at the inn. The story takes an hour of the night, and the sleep is an hour longer for it.</summary>
    private void TellStory()
    {
        if (!InTheRoom || Clock.Doing != Sleep) return;
        village.Tell("story", village.Player, why: "begins");
        Clock.Begin(Story, Hour);
    }

    // What the player can do with their time.

    /// <summary>Why the player can't have a room at the inn, or null.</summary>
    internal string? WhyNoRoom => village.CanPay(1) ? null : "A room at the inn costs a coin, and you have none. There may be work for you at the stall.";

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
        village.Tell("rent", village.Player, much: Dealings.RoomUntil);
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
        village.Tell("journey", village.Player, why: "begins");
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

    /// <summary>
    /// The guard locks the player up for a month, or for as long as is said, and when it is over nobody holds anything against
    /// them. It goes by while they watch, unless all of it is to pass at once.
    /// </summary>
    internal Passing LockUp(double lasts = Term, double piece = 0)
    {
        GiveUp();
        LaidAt = Feet;
        village.Tell("cell", village.Player, why: "begins", much: lasts);
        Clock.Begin(Cell, lasts);
        return Pass(piece);
    }

    /// <summary>
    /// Has the time pass until an hour comes next, as if the player had rested until then. Whatever breaks a rest off happens, and it goes
    /// on after that, unless they can't rest any more.
    /// </summary>
    internal HourCame PassTo(double hour)
    {
        if (WhyNoRest(Rests) is string why) return HourCame.Refused(why);
        double until = Now + ((hour - VillageMap.HourOf(Now)) % 24 + 24) % 24 * Hour;
        while (until - Now > 1e-3)
        {
            double before = Now;
            if (LieDown(Rests, until - Now) == Passing.Over) break;
            // What breaks it off lets some time pass before it. If none did, it would do so for ever.
            if ((WhyNoRest(Rests) ?? (Now > before ? null : "Something keeps you from it.")) is string stopped) return HourCame.BrokenOff($"{stopped} It is {VillageFacts.TimeOf(Now)} now.");
        }
        GiveUp();
        return HourCame.Done;
    }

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
        string why = by.By != "you" ? by.By : village.Ledger.FateOf(village.Player) == Fate.Dead ? "dead" : "down";
        village.Tell("stopped", village.Player, why == "wolf" ? prowls : null, stopped.Doing, why, stopped.Left);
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
        // Who is set down somewhere else hasn't walked there.
        if (Vector2.Distance(new(from.X, from.Z), new(to.X, to.Z)) is > 0 and < 1 and float metres) village.Bodies.Change(village.Player, Needs.Tiredness, metres / 1000 / Needs.Far * village.Rules.Toil);
        if (VillageMap.AtTheStall(to) && !VillageMap.AtTheStall(from) || VillageMap.PlaceAt(to) != VillageMap.PlaceAt(from)) Clock.Look();
    }

    /// <summary>The player has gone down, got up or died.</summary>
    internal void Became(Fate fate, string how)
    {
        if (fate == Fate.Alive) Asleep(until: null, Lies)?.Finish();
        else if (Clock.Doing is null) GiveUp();
        else Clock.Interrupt("you", how);
    }

    internal HoursSave Save() => new(Clock.Read(), weatherTold, NoFood, LaidAt, Dealings, Quests.Read());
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
        village.Tell("refused", village.Player, why: why);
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
        double? whole = passage.GivenUp ? passage.Length : null;
        switch (passage.Doing)
        {
            case Journey:
                Dealings = Dealings with { Road = null, BeenInTown = false, Journeys = Dealings.Journeys + (passage.GivenUp ? 0 : 1) };
                village.Tell("journey", village.Player, why: passage.GivenUp ? "given up" : "over", much: passage.Passed);
                break;
            case Lesson:
                if (passage.GivenUp) break;
                Dealings = Dealings with { Lessons = Dealings.Lessons + 1 };
                village.Tell("lesson", village.Player, much: passage.Passed);
                break;
            case Story:
                village.Tell("story", village.Player, why: "over");
                break;
            case Cell:
                if (passage.GivenUp) break;
                village.Forgive();
                village.Tell("cell", village.Player, why: "over", much: passage.Passed);
                break;
            default:
                if (passage is { Doing: Sleep, GivenUp: false, Passed: >= 6 * Hour }) Dealings = Dealings with { Nights = Dealings.Nights + 1 };
                village.Tell("rest", village.Player, with: passage.Doing, much: passage.Passed, of: whole);
                break;
        }
        Clock.Look();
    }
}
