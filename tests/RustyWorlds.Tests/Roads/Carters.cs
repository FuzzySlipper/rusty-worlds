using System.Globalization;
using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Roads;

/// <summary>Everything a save has of the carters, in one part.</summary>
internal sealed record CartersSave(ClockState Clock, LedgerState<Kept, string> Ledger, IReadOnlyList<JourneyState> Journeys, bool Shut, Dictionary<string, double> Dies, string[] Told);

/// <summary>
/// The smallest game with wagons: the bent road with its gate, which may shut and open at set times, open ground wherever the
/// player watches, and things that a test puts in the way.
/// </summary>
internal sealed class Carters : IJourneyRules, ITimeRules
{
    internal const string Wagon = "wagon", Gate = "gate", Sleep = "sleep";
    internal const double Speed = 1.4;
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    internal static readonly ActorOrigin Driver = ActorOrigin.Named("driver"), First = ActorOrigin.Named("guard-1"), Second = ActorOrigin.Named("guard-2");
    private readonly Dictionary<string, double> dies;

    internal Carters(CartersSave? saved = null, Road? road = null)
    {
        Way = road ?? RoadTests.Bent;
        Shut = saved?.Shut ?? false;
        dies = saved?.Dies ?? [];
        Told = [.. saved?.Told ?? []];
        Game = new Hamlet(saved?.Ledger, saved?.Clock.Now ?? 0)
        {
            Kinds = { ["driver"] = (10, new Body(Hamlet.Person)), ["guard-1"] = (10, new Body(Hamlet.Person)), ["guard-2"] = (10, new Body(Hamlet.Person)) },
            Directs = (who, moment) => Journeys!.Where(who, moment),
            Near = spot => Watches(Roster!.Now, spot),
            HasRoom = spot => Room(spot),
            OnCatchUp = (who, lapse) =>
            {
                if (DiesAt(who) is double at && at <= lapse.Now) Die(who, at);
            },
        };
        Journeys = new Journeys(Game.Ledger, Game.Roster, this);
        Clock = new Clock(this,
        [
            new Steady("people", stretch =>
            {
                if (stretch.Doing is null) Roster.Lived(stretch.To);
                else Roster.Pass(stretch.To);
            }),
            new Due("wounds", () => Roster.Here.Min(DiesAt), at => Die(Roster.Here.First(who => DiesAt(who) == at), at)),
            new Due("the gate shuts", () => Shut || !(ShutsAt >= Clock!.Now) ? null : ShutsAt, _ => Shut = true),
            new Due("the gate opens", () => Shut ? OpensAt : null, _ =>
            {
                Shut = false;
                Journeys.TryAgain(Gate);
            }),
            new Due("journeys", () => Journeys.NextAt, Journeys.SettleAt),
            new AtAStop("everyone", _ =>
            {
                Roster.Place();
                Journeys.Step(0);
            }),
        ], saved?.Clock ?? new ClockState(0));
        if (saved is not null) Journeys.Restore(saved.Journeys, _ => Way);
    }

    internal Road Way { get; }
    internal Hamlet Game { get; }
    internal Roster Roster => Game.Roster;
    internal Journeys Journeys { get; }
    internal Clock Clock { get; }
    internal List<string> Told { get; }
    internal bool Shut { get; private set; }
    internal double? ShutsAt { get; init; }
    internal double? OpensAt { get; init; }

    /// <summary>Whether somebody watches this spot at that moment.</summary>
    internal Func<double, Spot, bool> Watches { get; set; } = (_, _) => false;
    internal Func<Spot, bool> Room { get; set; } = _ => true;

    /// <summary>How high the real floor is by a point of the road.</summary>
    internal Func<Vector3, float> Floor { get; set; } = point => point.Y;

    /// <summary>What stands on the way, and from which metre on.</summary>
    internal (string What, double Metres)? InTheWay { get; set; }
    internal Func<string, bool> Stays { get; set; } = _ => false;
    internal Func<IReadOnlyList<Vector3>?> Back { get; set; } = () => [];
    internal double TakesHold { get; set; } = 10;

    /// <summary>How often a body was asked to roll.</summary>
    internal int Rolls { get; private set; }

    /// <summary>Hears how far a body was asked to roll, from where and up to where.</summary>
    internal Action<double, double>? Rolling { get; set; }
    internal Func<Journey, Gate, double, bool?>? OnGate { get; set; }
    internal Func<Journey, double, Takeover?>? OnTakesOver { get; set; }
    internal Action<Journey, Spot, double>? OnEnded { get; set; }
    internal Journey? One => Journeys.TryGet(Wagon, out Journey? one) ? one : null;

    /// <summary>The wagon sets out with its driver, and with guards or none.</summary>
    internal Carters SetOut(int guards = 2, double speed = Speed)
    {
        Journeys.SetOut(Wagon, Way, speed, [.. new[] { Driver, First, Second }.Take(1 + guards).Select(Game.Ledger.Know)]);
        return this;
    }

    internal ActorId Know(ActorOrigin who) => Game.Ledger.Know(who);

    /// <summary>They have a wound that they die of then, wherever they are.</summary>
    internal void Wound(ActorOrigin who, double at) => dies[who.Name] = at;

    private double? DiesAt(ActorId who) => Game.Ledger.FateOf(who) == Fate.Alive && dies.TryGetValue(Game.Ledger.OriginOf(who).Name, out double at) ? at : null;

    private void Die(ActorId who, double at)
    {
        if (Roster.PresenceOf(who) == Presence.Away) Roster.Reach(who, at);
        Game.Harm.Hurt(who, Blow.Everything("a wound"));
    }

    /// <summary>One step of play.</summary>
    internal void Step(double seconds, double pace = 1)
    {
        Clock.Pace = pace;
        Journeys.Step(seconds, pace);
        Clock.Step(seconds);
        Roster.Step(Clock.Now);
    }

    /// <summary>Plays on up to a moment, in steps of a sixtieth of a second or of whatever length is given.</summary>
    internal void Play(double until, double pace = 1, Func<double>? step = null)
    {
        while (Clock.Now < until - 1e-9) Step(Math.Min(step?.Invoke() ?? 1 / 60d, (until - Clock.Now) / pace), pace);
    }

    /// <summary>So many hours pass at once.</summary>
    internal void Rest(double length)
    {
        Journeys.BackToTheRoad();
        Clock.Begin(Sleep, length);
        while (Clock.Pass() != Passing.Over) { }
    }

    internal Carters SaveAndLoad()
    {
        CartersSave save = new(Clock.Read(), Game.Ledger.Read(), Journeys.Read(), Shut, dies, [.. Told]);
        return new Carters(JsonSerializer.Deserialize<CartersSave>(JsonSerializer.Serialize(save, Plain), Plain), Way)
        {
            ShutsAt = ShutsAt, OpensAt = OpensAt, Watches = Watches, Room = Room, Floor = Floor, InTheWay = InTheWay, Stays = Stays, Back = Back, TakesHold = TakesHold,
        };
    }

    internal void Tell(string what, double at) => Told.Add(string.Create(CultureInfo.InvariantCulture, $"{at:R}: {what}"));

    bool IJourneyRules.MayPass(Journey journey, Gate gate, double moment)
    {
        if (OnGate?.Invoke(journey, gate, moment) is bool custom) return custom;
        Tell(Shut ? $"waits for the {gate.Name}" : $"passes the {gate.Name}", moment);
        return !Shut;
    }

    Rolled IJourneyRules.Roll(Journey journey, double from, double to)
    {
        Rolls++;
        Rolling?.Invoke(from, to);
        if (!Journeys.All.Contains(journey)) return Rolled.There;
        double at = InTheWay is ({ } what, double stops) && to > stops ? Math.Max(from, stops) : to;
        Spot stands = journey.SpotAt(at);
        if (at > from) Roster.Walk(journey.People[0], Roster.InScene(stands.Place, stands.Feet with { Y = Floor(stands.Feet) }), stands.Yaw);
        return at == to ? Rolled.There : Rolled.StoppedBy(InTheWay!.Value.What, at);
    }

    bool IJourneyRules.StaysInTheWay(Journey journey, string what) => Stays(what);
    IReadOnlyList<Vector3>? IJourneyRules.WayBack(Journey journey, Vector3 from, Vector3 to) => Back();
    Takeover? IJourneyRules.TakesOver(Journey journey, double moment) => OnTakesOver is not null ? OnTakesOver(journey, moment) : new Takeover(journey.People[0], TakesHold);
    void IJourneyRules.Arrived(Journey journey, double moment) => Tell($"arrives with {string.Join(", ", journey.People.Select(who => Game.Ledger.OriginOf(who).Name))}", moment);
    void IJourneyRules.Ended(Journey journey, in Spot stands, double moment)
    {
        Tell($"stands at {stands.Feet.X:0.##}, {0 - stands.Feet.Z:0.##}", moment);
        OnEnded?.Invoke(journey, stands, moment);
    }
}
