using System.Numerics;
using Crossroads.Battles;
using Crossroads.Ring;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using RustyWorlds.Between;
using Hit = RustyWorlds.Actors.Blow;

namespace Crossroads.Skirmish;

/// <summary>What a soldier of the ledger has to keep: their health, if they aren't whole.</summary>
internal sealed record Wounds(double Health);

/// <summary>
/// Soldiers who are people and fight with Worlds' own blows (<see cref="Strikes"/>), by the numbers of the ring's man with a sword. Their mind is as simple as can be: they go
/// for the nearest who has the fewest at them, keep their distance, wait, guard now and then, and strike. They have no fear and no plan.
/// </summary>
internal sealed class NearFight : IActorMaker<Wounds, string>, IRosterRules, IHarmRules, IStrikeRules
{
    internal const string Field = "the field";

    // How near they walk without running, how near two bodies come, how often they look round, and how soon they see a blow coming, in metres and seconds.
    private const float RunsFrom = 6, Runs = 1.7f, Apart = .75f, LooksAgain = .5f, Answers = .25f, Faces = .25f;

    /// <summary>How fast they give ground, as a share of how fast they walk.</summary>
    internal float GivesGround { get; init; } = .3f;

    private static readonly StatId Full = StatId.Parse("health-at-best");
    private readonly RingValues ring = new();
    private readonly FoeValues sword;
    private readonly GuardValues guard;
    private readonly BreathValues breath;
    private readonly Dictionary<string, Attack> attacks;
    private readonly Dictionary<string, float> costs;
    private readonly string[] blows;
    private readonly Dictionary<string, Company> companies;
    private readonly ulong seed;
    private readonly Nearby near = new();
    private readonly Dictionary<ActorId, int> at = [];
    private double now;

    internal NearFight(Barriers barriers, IReadOnlyList<Company> companies, ulong seed, StrikeLog? log = null)
    {
        (this.companies, this.seed) = (companies.ToDictionary(one => one.Name), seed);
        // The ring's man comes in to where the smear of his blow meets you. Whoever is seen from outside is met by the drawn blade alone, which ends ten centimetres before that,
        // so between two of them he has to come as near as the blade is long.
        sword = ring.Read(RingValues.Sword);
        sword = sword with { ComesTo = MathF.Min(sword.ComesTo, sword.Curves.Values.Min(one => one.Drawn)) };
        FoeGuard his = sword.Guard;
        guard = ring.Guard with { Rises = his.Rises, Falls = his.Rises, Least = 0, Covers = his.Covers, Holds = his.Holds, Grace = his.Grace, Grows = his.Grows, Again = his.Breath / 2 };
        breath = ring.Breath with { Most = his.Breath };
        attacks = sword.Kind.Blows.ToDictionary(one => Words.Of(one).Name, one => new Attack(Words.Of(one).Name, sword.LungeOf(one)) { Way = Swing.WayOf(one), Push = ring.Yours.Push });
        costs = sword.Kind.Blows.ToDictionary(one => Words.Of(one).Name, one => sword.Costs[one]);
        blows = [.. attacks.Keys];
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Wounds, string>(this);
        Roster = new Roster(store, Ledger, this);
        Strikes = new Strikes(Ledger, Roster, new Harm(Ledger, Roster, this), barriers, this) { Log = log };
        Steps = new HitSteps<BlowAt>();
    }

    internal Ledger<Wounds, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Strikes Strikes { get; }

    /// <summary>How many blows began, and what became of those that met somebody.</summary>
    internal (int Began, int Hit, int Guarded) Counts { get; private set; }

    internal static ActorOrigin OriginOf(Company company, int number) => ActorOrigin.Named($"{company.Name} {number}");
    internal ActorId Of(Company company, int number) => Ledger.Know(OriginOf(company, number));

    /// <summary>One soldier becomes a person where they stand.</summary>
    internal void Comes(Company company, int number, Vector3 feet, float yaw) => Roster.Send(Of(company, number), Whereabouts.At(new Spot(Field, feet, yaw)));

    /// <summary>One step of everybody who is near.</summary>
    internal void Step(double clock, float seconds)
    {
        now = clock;
        Roster.Step(now);
        at.Clear();
        foreach (ActorId who in Roster.Awake)
            if (Up(who) is { } one && one.Mind.At is ActorId other) at[other] = at.GetValueOrDefault(other) + 1;
        foreach (ActorId who in Roster.Awake)
            if (Up(who) is { } one) Thinks(who, one.Mind, one.Doing, seconds);
        Strikes.Step(seconds);
        // Whoever was struck is pushed, and whoever is at a blow is moved by it (Comes).
        foreach (ActorId who in Roster.Awake)
            if (Up(who) is { } one && !one.Doing.IsUnderWay) Moves(who, one.Doing.Goes());
    }

    private (Soldier Mind, Doing Doing)? Up(ActorId who) => Ledger.FateIfKnown(who) == Fate.Alive && Roster.TryGet(who, out Actor? actor) ? (actor.Get<Soldier>(), actor.Get<Doing>()) : null;

    // The mind.

    private void Thinks(ActorId who, Soldier mind, Doing doing, float seconds)
    {
        Guards(mind, doing, seconds);
        if (doing.Is is not (DoingIs.Free or DoingIs.Guard)) return;
        if (mind.Struck)
        {
            mind.Struck = false;
            mind.Waits = sword.Waits + sword.WaitsLonger * mind.Dice.Next();
            mind.RaisesAt = mind.Dice.Next() < sword.Guard.Often ? mind.Waits * mind.Dice.Next() : -1;
        }
        mind.Waits -= seconds;
        if ((mind.Looks -= seconds) <= 0 || mind.At is ActorId old && Ledger.FateIfKnown(old) != Fate.Alive) LooksRound(who, mind);
        if (mind.At is not ActorId other) return;

        Standing own = Roster.StandingOf(who), his = Roster.StandingOf(other);
        Vector3 to = (his.Feet - own.Feet) with { Y = 0 };
        float far = to.Length();
        if (far < .01f) return;
        (float yaw, float off) = doing.Lunging.Between(own.Yaw, Facing.Yaw(to, own.Yaw), sword.Turning, seconds);
        // They come as fast as they walk. They give ground slowly, and none at all behind their guard: whoever stepped back as fast as a blow comes in would never be met.
        float wants = far - sword.Threatens, pace = sword.Kind.Pace * (far > RunsFrom ? Runs : 1) * seconds;
        Roster.Walk(who, own.Feet, yaw);
        if (MathF.Abs(wants) > .05f) Moves(who, to / far * Math.Clamp(wants, doing.Guard!.IsUp ? 0 : -pace * GivesGround, pace));
        doing.Rest = MathF.Abs(wants) > .05f ? Stance.Walking : Stance.Standing;

        if (mind.AnswersIn >= 0 && (mind.AnswersIn -= seconds) < 0 || mind.RaisesAt >= 0 && mind.Waits <= mind.RaisesAt && far < sword.Threatens + 1)
        {
            (mind.AnswersIn, mind.RaisesAt, mind.KeepsUp) = (-1, -1, sword.Guard.Lasts);
            doing.Guard!.Press();
        }
        if (doing.Guard!.IsUp || mind.Waits > 0 || MathF.Abs(off) > Faces) return;
        string blow = blows[(int)(mind.Dice.Next() * blows.Length)];
        if (!attacks[blow].Lunge!.CouldMeet(new Striker(own.Feet, yaw, 0), his.Feet, his.Body, StruckAt.SeenFromOutside)) return;
        Strikes.Begin(who, blow, out ulong began, at: other);
        if (began == 0) return;
        mind.Struck = true;
        Counts = Counts with { Began = Counts.Began + 1 };
        // Whoever it is meant for may see it coming.
        if (Up(other) is { } met && met.Mind.AnswersIn < 0 && met.Doing.Is == DoingIs.Free && met.Mind.Dice.Next() < sword.Guard.Against) met.Mind.AnswersIn = Answers;
    }

    /// <summary>The nearest of the others, and rather one with fewer at them.</summary>
    private void LooksRound(ActorId who, Soldier mind)
    {
        mind.Looks = LooksAgain;
        Vector3 feet = Roster.StandingOf(who).Feet;
        (ActorId? best, float least) = (null, float.PositiveInfinity);
        foreach (ActorId other in Roster.Awake)
        {
            if (Up(other) is not { } one || one.Mind.Of.Side == mind.Of.Side) continue;
            int others = at.GetValueOrDefault(other) - (mind.At == other ? 1 : 0);
            float much = Vector3.Distance(feet, Roster.StandingOf(other).Feet) + 3 * others - (mind.At == other ? 1 : 0);
            if (much < least) (best, least) = (other, much);
        }
        if (mind.At is ActorId old && at.TryGetValue(old, out int had)) at[old] = had - 1;
        mind.At = best;
        if (best is ActorId now) at[now] = at.GetValueOrDefault(now) + 1;
    }

    private void Guards(Soldier mind, Doing doing, float seconds)
    {
        Guard own = doing.Guard!;
        bool was = own.IsUp;
        if (own.Held && (mind.KeepsUp -= seconds) <= 0) own.Release();
        GuardStep step = doing.Guards(seconds, GuardOf(mind, doing));
        if (step.Spends > 0) mind.Breath.Spend(step.Spends, breath);
        else if (!was) mind.Breath.Rests(seconds, breath);
        if (!own.IsUp) own.Release();
    }

    private GuardNow GuardOf(Soldier mind, Doing doing) => new() { Values = guard, Breath = mind.Breath.Left(breath), Hands = doing.IsUnderWay ? GuardHands.Taken : GuardHands.Free };

    /// <summary>They go so far, and no nearer to anybody than there is room for.</summary>
    private void Moves(ActorId who, Vector3 by)
    {
        Standing own = Roster.StandingOf(who);
        Vector3 feet = own.Feet + by;
        Roster.Near(Field, own.Middle, 3, near);
        foreach (Standing other in near.All)
        {
            if (other.Who == who || other.Fate != Fate.Alive) continue;
            Vector3 off = (feet - other.Feet) with { Y = 0 };
            float far = off.Length();
            if (far < Apart) feet += (far < .001f ? Vector3.UnitX : off / far) * (Apart - far);
        }
        if (feet != own.Feet) Roster.Walk(who, feet, own.Yaw);
    }

    // Blows.

    public HitSteps<BlowAt>? Steps { get; }
    public ReelValues ReelsOf(ActorId who, Actor actor) => new() { FlinchStops = sword.FlinchStops };
    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return attacks.GetValueOrDefault(deed);
    }

    public Hit? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        return new(1, attack.Name, who);
    }

    public bool Spares(ActorId who, ActorId met) => CompanyOf(who).Side == CompanyOf(met).Side;

    public void Guards(ref Impact<BlowAt> hit, Actor actor, Doing struck)
    {
        Standing met = Roster.StandingOf(hit.Of.Met), by = Roster.StandingOf(hit.Of.By);
        Soldier mind = actor.Get<Soldier>();
        GuardNow how = GuardOf(mind, struck);
        GuardedBlow blow = struck.Guard!.Meets(how, Guard.Off(met.Feet, Facing.Forward(met.Yaw), by.Feet), costs: costs[hit.Of.With.Name]);
        struck.Guard!.Takes(how, ref blow);
        if (blow.Spends > 0) mind.Breath.Spend(blow.Spends, breath);
        hit.Stops = blow.Stops;
        Counts = blow.Stops > 0 ? Counts with { Guarded = Counts.Guarded + 1 } : Counts with { Hit = Counts.Hit + 1 };
        if (blow.Stops > 0) hit.Why = "guarded";
    }

    public void Comes(ActorId who, Actor actor, in LungeStep step, float seconds)
    {
        Roster.Walk(who, Roster.StandingOf(who).Feet, step.Yaw);
        Moves(who, step.By + actor.Get<Doing>().Goes());
    }

    // Harm.

    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) => false;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Hit blow) => Fate.Down;
    public void FateChanged(in FateChange change, Actor actor)
    {
        Soldier mind = actor.Get<Soldier>();
        float how = mind.Dice.Next();
        if (!mind.Of.Falls(mind.Number, how < .3f ? Gone.Dead : how < .6f ? Gone.BadlyHurt : Gone.LightlyHurt, now)) throw new InvalidOperationException($"{mind.Of.Name} {mind.Number} has fallen twice.");
    }

    // The roster.

    private Company CompanyOf(ActorId who) => companies[Split(Ledger.OriginOf(who)).Company];
    private static (string Company, int Number) Split(ActorOrigin origin) => origin.Name.LastIndexOf(' ') is int space ? (origin.Name[..space], int.Parse(origin.Name.AsSpan(space + 1), System.Globalization.CultureInfo.InvariantCulture)) : default;

    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Wounds? kept, string? notes)
    {
        (string company, int number) = Split(origin);
        actor.Add(new Body(sword.Kind.Body));
        StatsComponent numbers = new();
        Stat full = new(sword.Kind.Bears);
        numbers.AddStat(Full, full);
        numbers.AddTrack(Health, new Track(full));
        if (kept is not null) numbers.GetTrack(Health).SetCurrent(kept.Health);
        actor.Add(numbers);
        actor.Add(new Doing { Guard = new Guard() });
        Soldier mind = new(companies[company], number, (uint)Wear.Mix(seed ^ Wear.Mix(Wear.Of(company) + (ulong)number)));
        mind.Waits = sword.WaitsLonger * mind.Dice.Next();
        actor.Add(mind);
    }

    public Wounds? Read(ActorId who, Actor actor, ActorOrigin origin) => actor.Get<StatsComponent>().GetTrack(Health) is { } health && health.Current < health.MaximumValue ? new(health.Current) : null;
}
