using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Living;

/// <summary>What the ward keeps about someone: their health if it isn't whole, and what is on them.</summary>
internal sealed record Chart(double? Life = null, ConditionState? On = null);

/// <summary>Everything a save has of the ward.</summary>
internal sealed record WardSave(ClockState Clock, LedgerState<Chart, string> People, string[] Told, Dictionary<string, double> Lost, ZonesState? Zones = null);

/// <summary>
/// The smallest game with bodies, in minutes. Everyone has a hundred points of life and ten of strength, and mends a point in
/// twenty minutes unless something poisons them. A person who has no life left is out cold for three hours, and a deer dies.
/// </summary>
internal sealed class Ward : IActorMaker<Chart, string>, IRosterRules, IHarmRules, IBodyRules, IZoneRules, ITimeRules
{
    internal const double Hour = 60, Day = 24 * Hour;
    internal static readonly TrackId Life = TrackId.Parse("life");
    internal static readonly StatId MostLife = StatId.Parse("most-life"), Strength = StatId.Parse("strength");
    internal const string Place = "ward";
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };

    /// <summary>Being out cold is an effect like any other.</summary>
    internal static readonly EffectKind OutCold = new("out cold") { Second = SecondDose.Nothing };
    private readonly Dictionary<string, EffectKind> kinds;
    private readonly Dictionary<string, ZoneKind> zoneKinds;
    private readonly Dictionary<(ActorId Who, string Cause), string> lostBy = [];

    internal Ward(IEnumerable<EffectKind> kinds, WardSave? saved = null, double start = 0, IEnumerable<ZoneKind>? zones = null)
    {
        this.kinds = kinds.Append(OutCold).ToDictionary(static kind => kind.Name);
        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Chart, string>(this);
        if (saved is not null) Ledger.Restore(saved.People);
        Roster = new Roster(Store, Ledger, this, saved?.Clock.Now ?? start);
        Harm = new Harm(Ledger, Roster, this);
        Bodies = new Bodies(Ledger, Roster, Harm, this);
        zoneKinds = (zones ?? []).ToDictionary(static kind => kind.Name);
        Zones = new Zones(Ledger, Roster, Bodies, this);
        if (saved?.Zones is ZonesState there) Zones.Restore(there, name => zoneKinds[name]);
        Told = [.. saved?.Told ?? []];
        Lost = new(saved?.Lost ?? []);
        Clock = new Clock(this,
        [
            new Steady("people", Live),
            new Turns("rain", time => Turns(time)),
            new Due("bodies", () => Bodies.Next, Bodies.Happen),
            new Due("zones", () => Zones.Next, Zones.Happen),
            new AtAStop("people", _ => Stops++),
        ], saved?.Clock ?? new ClockState(start));
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<Chart, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Bodies Bodies { get; }
    internal Zones Zones { get; }
    internal Clock Clock { get; }
    internal int Stops { get; private set; }

    /// <summary>Into how many stretches time was cut.</summary>
    internal int Stretches { get; private set; }

    /// <summary>Everything that happened to people, with its moment, and what each cause has taken from each of them.</summary>
    internal List<string> Told { get; }
    internal Dictionary<string, double> Lost { get; }

    /// <summary>How much of it was whose, and who can't hurt anybody.</summary>
    internal Dictionary<string, double> By { get; } = [];
    internal Func<string, bool> Harmless { get; set; } = _ => false;
    internal Func<ActorId, ActorOrigin, bool> Protected { get; set; } = (_, _) => false;
    internal Func<ActorId, double, double> MendsBy { get; set; } = (_, usual) => usual;
    internal Func<Blow, bool> Holds { get; set; } = _ => false;
    internal Func<ActorId, double?> Enough { get; set; } = _ => null;

    /// <summary>What everyone has that rises and falls, up to a hundred of each. How fast it does is up to the test, and so is what comes of a mark.</summary>
    internal IReadOnlyList<GaugeKind> Has { get; init; } = [];
    internal Func<string, GaugeKind, bool> HasIt { get; init; } = (_, _) => true;
    internal Func<Ward, Actor, GaugeKind, double, double> RateBy { get; init; } = (_, _, _, _) => 0;
    internal Action<Ward, ActorId, GaugeMark, bool> Marked { get; init; } = (_, _, _, _) => { };

    /// <summary>When the weather changes next.</summary>
    internal Func<double, double> Turns { get; init; } = _ => double.PositiveInfinity;

    string? ITimeRules.HeldBy => null;
    bool ITimeRules.MayStop(in Interruption asks, Passage passage) => true;

    private void Live(Stretch stretch)
    {
        Stretches++;
        if (stretch.Doing is not null)
        {
            Roster.Pass(stretch.To);
            return;
        }
        foreach (ActorId who in Roster.Awake) if (Roster.TryGet(who, out Actor? actor)) Bodies.Live(who, actor, stretch.To);
        Roster.Lived(stretch.To);
    }

    /// <summary>These are here, and awake.</summary>
    internal void Admit(params string[] names)
    {
        Roster.Belong(Place, names.Select(static name => new Placing(ActorOrigin.Seeded(Place, name), new Spot(Place, Vector3.Zero))));
        Roster.Step(Roster.Now);
    }

    internal ActorId Of(string name) => Ledger.Know(ActorOrigin.Seeded(Place, name));
    internal string NameOf(ActorId who) => Ledger.OriginOf(who).Name;

    internal T Read<T>(string name, Func<Actor, T> what)
    {
        using Visit visit = Roster.Visit(Of(name));
        return what(visit.Actor);
    }

    internal double LifeOf(string name) => Read(name, static actor => actor.Get<StatsComponent>().GetTrack(Life).Current);
    internal double StrengthOf(string name) => Read(name, static actor => actor.Get<StatsComponent>().GetStat(Strength).Value);
    internal double AmountOf(string name, GaugeKind kind) => Read(name, actor => actor.Get<StatsComponent>().GetTrack(kind.Track).Current);
    internal Effect? On(string name, string same) => Read(name, actor => actor.Get<Condition>().Find(same));
    internal double? LeftOf(string name, string same) => On(name, same)?.Left(Roster.TimeOf(Of(name)));
    internal Effect? Give(string name, EffectKind kind, double strength = 1, double? lasts = null, double after = 0, string? from = null, string? by = null) =>
        Bodies.Give(Of(name), kind, strength, lasts, after, by is null ? null : Of(by), from);

    /// <summary>Hours pass at once, in pieces of so many minutes.</summary>
    internal void Sleep(double minutes, double piece = double.PositiveInfinity)
    {
        Clock.Begin("sleep", minutes);
        while (Clock.Passage is not null) Clock.Pass(piece);
    }

    /// <summary>The same time in play, in steps of so many minutes.</summary>
    internal void Play(double minutes, double step = 1)
    {
        double until = Clock.Now + minutes;
        while (Clock.Now < until - 1e-9)
        {
            Clock.Step(Math.Min(step, until - Clock.Now));
            Roster.Step(Clock.Now);
            Zones.Step();
        }
    }

    /// <summary>They stand so many metres to the east of the middle, and so high.</summary>
    internal void Stand(string name, float east, float up = 0) => Roster.Walk(Of(name), new Vector3(east, up, 0), 0);

    /// <summary>Whom a zone does nothing to, where it isn't after all, and which are over.</summary>
    internal Func<Zone, string, bool> Spared { get; set; } = (_, _) => false;
    internal Func<Zone, string, bool> AvoidsIt { get; set; } = (_, _) => true;
    internal Func<Zone, string, bool> KeepsOutOf { get; set; } = (_, _) => false;
    /// <summary>Who takes no notice of it; none, all who don't keep out of it.</summary>
    internal Func<Zone, string, bool>? IgnoresIt { get; set; }
    internal Func<Vector3, bool> Burns { get; set; } = _ => true;

    /// <summary>The same for fires that each burn by themselves. It counts before <see cref="Burns"/>.</summary>
    internal Func<Zone, Vector3, bool>? BurnsIn { get; set; }

    /// <summary>Where the ward's own middle lies in the scene, once the world's origin has moved.</summary>
    internal Vector3 Offset { get; set; }
    Vector3 IRosterRules.SceneOffset(string place) => Offset;
    internal Action<Zone> Over { get; set; } = _ => { };
    bool IZoneRules.Spares(Zone zone, ActorId who) => Spared(zone, NameOf(who));
    bool IZoneRules.Avoids(Zone zone, ActorId who) => AvoidsIt(zone, NameOf(who));
    bool IZoneRules.Ignores(Zone zone, ActorId who) => IgnoresIt is not null ? IgnoresIt(zone, NameOf(who)) : !AvoidsIt(zone, NameOf(who));
    bool IZoneRules.KeepsOut(Zone zone, ActorId who) => KeepsOutOf(zone, NameOf(who));
    bool IZoneRules.IsAt(Zone zone, Vector3 feet) => BurnsIn?.Invoke(zone, feet) ?? Burns(feet);
    void IZoneRules.Ended(Zone zone) => Over(zone);

    /// <summary>They are left behind, and nobody sees them until someone asks.</summary>
    internal void Leave(string name)
    {
        Roster.Leave(Of(name));
        Roster.Step(Roster.Now);
    }

    internal Ward SaveAndLoad(params string[] names)
    {
        WardSave save = JsonSerializer.Deserialize<WardSave>(JsonSerializer.Serialize(new WardSave(Clock.Read(), Ledger.Read(), [.. Told], Lost, Zones.Save()), Plain), Plain)!;
        Ward loaded = new(kinds.Values.Where(static kind => kind != OutCold), save, zones: zoneKinds.Values) { MendsBy = MendsBy, Holds = Holds, Enough = Enough, Protected = Protected, Has = Has, HasIt = HasIt, RateBy = RateBy, Marked = Marked, Turns = Turns };
        loaded.Admit(names);
        return loaded;
    }

    private void Tell(ActorId who, string what) => Told.Add(string.Create(CultureInfo.InvariantCulture, $"{Math.Round(Roster.TimeOf(who), 3)} {NameOf(who)} {what}"));

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Chart? kept, string? notes)
    {
        actor.Add(new Body(new BodySize(.3f, 1.8f)));
        StatsComponent numbers = Numbers(100, 10);
        foreach (GaugeKind kind in Has) if (HasIt(origin.Name, kind)) numbers.AddTrack(kind.Track, new Track(100));
        actor.Add(numbers);
        Condition.Give(actor, kept?.On, name => kinds[name], Has);
        if (kept?.Life is double life) actor.Get<StatsComponent>().GetTrack(Life).SetCurrent(life);
    }

    internal static StatsComponent Numbers(double life, double strength)
    {
        StatsComponent numbers = new();
        Stat most = new(life);
        numbers.AddStat(MostLife, most);
        numbers.AddStat(Strength, new Stat(strength));
        numbers.AddTrack(Life, new Track(most));
        return numbers;
    }

    public Chart? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track life = actor.Get<StatsComponent>().GetTrack(Life);
        Chart chart = new(life.Current < life.MaximumValue ? life.Current : null, Condition.Read(actor));
        return chart == new Chart() ? null : chart;
    }

    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) => Bodies.CatchUp(who, actor, lapse);

    public TrackId Health => Life;
    public bool Protects(ActorId who, ActorOrigin origin) => Protected(who, origin);
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => NameOf(who).StartsWith("deer", StringComparison.Ordinal) ? Fate.Dead : Fate.Down;
    public bool GetsUp(ActorId who, Actor actor, Track health) => !actor.Get<Condition>().Has(OutCold.Name) && health.Current >= (Enough(who) ?? 5) - 1e-9;
    public bool MayHurt(ActorId who, Actor actor, in Blow blow) => !Holds(blow) && !(blow.By is ActorId by && Harmless(NameOf(by)));
    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost)
    {
        // Each name is made once, so that whoever measures what a step takes doesn't count these.
        if (!lostBy.TryGetValue((who, blow.Cause), out string? key)) lostBy[(who, blow.Cause)] = key = $"{NameOf(who)} by {blow.Cause}";
        Lost[key] = Lost.GetValueOrDefault(key) + lost;
        if (blow.By is ActorId by) By[NameOf(by)] = By.GetValueOrDefault(NameOf(by)) + lost;
    }

    public void Renewed(ActorId who, Actor actor, StatsComponent before, in Renewal how) => Bodies.Renewed(who, actor, before, how);

    public void FateChanged(in FateChange change, Actor actor)
    {
        Tell(change.Who, $"{change.Is}: {change.Cause}");
        Bodies.FateChanged(change, actor);
        Zones.FateChanged(change);
        if (change.Is == Fate.Down && Enough(change.Who) is null) Bodies.Give(change.Who, OutCold, lasts: 3 * Hour);
    }

    public double Mends(ActorId who, Actor actor) => Ledger.FateOf(who) == Fate.Down && Enough(who) is null || actor.Get<Condition>().Has("poison") ? 0 : MendsBy(who, .05);
    public double Rate(ActorId who, Actor actor, GaugeKind gauge, double at) => RateBy(this, actor, gauge, at);

    public void Reached(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark)
    {
        Tell(who, $"is {mark}");
        Marked(this, who, mark, true);
    }

    public void Recovered(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark)
    {
        Tell(who, $"is {mark} no longer");
        Marked(this, who, mark, false);
    }

    public double? UpWith(ActorId who, Actor actor, Track health) => Enough(who);
    public void Began(ActorId who, Actor actor, Effect effect) => Tell(who, $"begins {effect.Kind}");
    public void Ended(ActorId who, Actor actor, Effect effect, Ending why)
    {
        Tell(who, $"{why} {effect.Kind}");
        if (effect.Kind == OutCold) Harm.Heal(who, 5, "waking");
    }
}
