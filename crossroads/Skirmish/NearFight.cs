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

/// <summary>What the people near the player have to know of the whole battle.</summary>
internal interface INearRules
{
    bool SeesYou { get; }

    /// <summary>Whether their company fights now. Whoever doesn't, goes where they are to be, and nobody but the player strikes at them.</summary>
    bool Fights(One one);

    /// <summary>Where somebody goes who has nobody to fight near them, or null for nowhere.</summary>
    /// <param name="toward">The number they have chosen to walk up to, or -1.</param>
    Vector2? GoesTo(One one, int toward);

    /// <summary>How far off the nearest is who is only a number, counted as they count it themselves: farther for each who is at that one already.</summary>
    (int Who, float Far) NearestFar(One one, int already);

    /// <summary>How many who are only numbers are at somebody.</summary>
    int NumbersAt(One one);

    /// <summary>Whether they have lost heart and run. Then nobody but the player strikes at them.</summary>
    bool Runs(One one);
    void Fell(One one, Vector2 feet, float how);
}

/// <summary>
/// Soldiers who are people and fight with Worlds' own blows (<see cref="Strikes"/>), by the numbers of the ring's man with a sword. Their mind is as simple as can be: they go
/// for the nearest who has the fewest at them, keep their distance, wait, guard now and then, and strike. They have no fear and no plan.
/// </summary>
internal sealed class NearFight : IActorMaker<Nothing, Nothing>, IRosterRules, IHarmRules, IStrikeRules
{
    internal const string Field = "the field";

    // From where on they run, and how much faster, how near two bodies come, how often they look round, how soon they see a blow coming, and how well they face somebody they
    // strike at. And how long the player lies.
    internal const float RunsFrom = 6, Runs = 1.7f;
    // As in the ring: so much further off somebody keeps who wavers, and so many times as long they wait.
    internal const float ShiesBy = .9f, ShiesFor = 1.6f;
    private const float Apart = .75f, LooksAgain = .5f, Answers = .25f, Faces = .25f, YouLie = 8;

    /// <summary>How fast they give ground, as a share of how fast they walk.</summary>
    private const float GivesGround = .3f;

    private static readonly ActorOrigin YouAreCalled = ActorOrigin.Named("you");
    private static readonly StatId Full = StatId.Parse("health-at-best");
    private readonly RingValues ring = new();
    private readonly FoeValues sword;
    private readonly GuardValues guard;
    private readonly BreathValues breath;
    private readonly Attack yours;
    private readonly Dictionary<string, Attack> attacks;
    private readonly Dictionary<string, float> costs;
    private readonly string[] blows;
    private readonly INearRules rules;
    private readonly ulong seed;
    private readonly Harm harm;
    private readonly Nearby near = new();
    private readonly List<Standing> around = [];
    private readonly Dictionary<ActorId, One> ones = [];
    private readonly ActorId[] ids;
    // How many are at each of them, and at the player, who comes last.
    private readonly int[] at;
    // Where everybody stands as the step begins. All go by that, or whoever is asked later would know where the others have gone meanwhile.
    private readonly Standing[] stood;
    private readonly List<ActorId> fell = [];
    private readonly HashSet<ActorId> comes = [];
    private IReadOnlyList<NearState>? back;
    private double now;

    internal NearFight(Barriers barriers, IReadOnlyList<One> all, ulong seed, INearRules rules, double now, LedgerState<Nothing, Nothing>? saved, StrikeLog? log = null)
    {
        (this.rules, this.seed, this.now) = (rules, seed, now);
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
        YourValues own = ring.Yours;
        yours = new Attack("yours", own.Reach, own.Warning, own.Recovery) { HalfArc = .4f, Push = own.Push, Way = -Vector3.UnitX };
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Nothing, Nothing>(this);
        if (saved is not null) Ledger.Restore(saved);
        Roster = new Roster(store, Ledger, this, now);
        harm = new Harm(Ledger, Roster, this);
        Strikes = new Strikes(Ledger, Roster, harm, barriers, this) { Log = log };
        Steps = new HitSteps<BlowAt>();
        ids = [.. all.Select(one => Ledger.Know(ActorOrigin.Named(one.Name)))];
        foreach (One one in all) ones[ids[one.Index]] = one;
        (at, stood) = (new int[all.Count + 1], new Standing[all.Count + 1]);
        Player = Ledger.Know(YouAreCalled);
    }

    internal Ledger<Nothing, Nothing> Ledger { get; }
    internal Roster Roster { get; }
    internal Strikes Strikes { get; }
    internal ActorId Player { get; }

    /// <summary>How fast somebody walks, in metres a second, and how many hits they bear.</summary>
    internal float Pace => sword.Kind.Pace;
    internal int Bears => sword.Kind.Bears;

    /// <summary>How many blows began, and what became of those that met somebody.</summary>
    internal (int Began, int Hit, int Guarded) Counts { get; private set; }

    // The player.

    internal Vector2 You => Flat(Roster.StandingOf(Player).Feet);
    internal double YouDownSince { get; private set; }
    internal bool YouAreUp => Ledger.FateIfKnown(Player) == Fate.Alive;
    internal void YouAre(Vector3 feet, float yaw) => Roster.Walk(Player, feet, yaw);

    internal double YourHealth => Roster.TryGet(Player, out Actor? actor) ? HealthOf(actor).Current : 0;
    internal const int YouBear = 10;
    internal Breath YourBreath { get; } = new();

    /// <summary>How much breath you have, as a share.</summary>
    internal float YouBreathe => YourBreath.Left(ring.Breath) / ring.Breath.Most;
    internal Doing YourDoing => Roster.TryGet(Player, out Actor? actor) ? actor.Get<Doing>() : throw new InvalidOperationException("The player is always here.");

    /// <summary>You strike the way you look, at whoever is there.</summary>
    internal bool YouStrike(Vector3 looking) => YouAreUp && Strikes.Begin(Player, yours.Name, looking, Strikes.Ahead(Player, yours, looking));

    /// <summary>You raise your guard, or let it go.</summary>
    internal void YouGuard(bool up)
    {
        if (up) YourDoing.Guard!.Press();
        else YourDoing.Guard!.Release();
    }

    private GuardNow YourGuard(Doing doing) => new() { Values = ring.Guard, Breath = YourBreath.Left(ring.Breath), Hands = doing.IsUnderWay ? GuardHands.Taken : GuardHands.Free };

    private void YouGoOn(float seconds)
    {
        Doing doing = YourDoing;
        bool was = doing.Guard!.IsUp;
        GuardStep step = doing.Guards(seconds, YourGuard(doing));
        if (step.Spends > 0) YourBreath.Spend(step.Spends, ring.Breath);
        else if (!was) YourBreath.Rests(seconds, ring.Breath);
        if (!YouAreUp && now - YouDownSince >= YouLie) harm.Heal(Player, YouBear, "rest");
    }

    /// <summary>Somebody near is struck down at one blow, for a count of what that does.</summary>
    internal void StrikeDown(One one)
    {
        harm.Hurt(ids[one.Index], Hit.Everything("the player", Player));
        Clears();
    }

    // Who is here.

    /// <summary>The player comes, and whoever a save has near.</summary>
    internal void Begins(Vector3 player, IReadOnlyList<NearState>? saved, StrikesState? strikes, PressureState? pressure, double youDownSince, BreathSave yourBreath)
    {
        YouDownSince = youDownSince;
        YourBreath.Restore(yourBreath);
        if (saved is null)
        {
            Puts(Player, new Spot(Field, player));
            return;
        }
        back = saved;
        foreach (NearState one in saved) Puts(one.One < 0 ? Player : ids[one.One], one.Stands);
        back = null;
        if (strikes is not null) Strikes.Restore(strikes, named => named == yours.Name ? yours : attacks.GetValueOrDefault(named));
        if (pressure is not null) Strikes.Restores(Player, pressure);
    }

    /// <summary>One soldier becomes a person where they stand.</summary>
    internal void Comes(One one, Vector2 feet) => Puts(ids[one.Index], new Spot(Field, new(feet.X, 0, feet.Y), one.Yaw));

    private void Puts(ActorId who, in Spot at)
    {
        comes.Add(who);
        Roster.Send(who, Whereabouts.At(at));
        Roster.Step(Roster.Now);
    }

    /// <summary>One person becomes a number, and this is what they take with them.</summary>
    internal (Vector2 Feet, float Yaw, int Borne, double Ready) Goes(One one)
    {
        ActorId who = ids[one.Index];
        Standing own = Roster.StandingOf(who);
        Roster.TryGet(who, out Actor? actor);
        int borne = Bears - (int)Math.Round(HealthOf(actor!).Current);
        Soldier mind = actor!.Get<Soldier>();
        if (mind.Struck) Rests(mind);
        double ready = now + Math.Max(mind.Waits, 0) + (mind.RaisesAt >= 0 ? sword.Guard.Lasts : actor!.Get<Doing>().Guard!.IsUp ? Math.Max(mind.KeepsUp, 0) : 0);
        Roster.Leave(who);
        Roster.Step(Roster.Now);
        return (Flat(own.Feet), own.Yaw, borne, ready);
    }

    /// <summary>What a person is at, for whoever draws them.</summary>
    internal (Standing Stands, Doing Doing, double Health) Of(One one) => Roster.TryGet(ids[one.Index], out Actor? actor) ? (Roster.StandingOf(ids[one.Index]), actor.Get<Doing>(), HealthOf(actor).Current) : throw new ArgumentException($"{one.Name} is no person.", nameof(one));
    internal FoeValues Sword => sword;
    internal RingValues Ring => ring;
    internal YourValues Yours => ring.Yours;

    internal Vector2 FeetOf(One one) => Flat(Roster.StandingOf(ids[one.Index]).Feet);

    /// <summary>How many hits somebody has borne, wherever that is written just now.</summary>
    internal int BorneBy(One one) => one.IsNear && Roster.TryGet(ids[one.Index], out Actor? actor) ? Bears - (int)Math.Round(HealthOf(actor).Current) : one.Borne;

    /// <summary>Whether they are at nothing that has to be ended first.</summary>
    internal bool IsFree(One one) => Up(ids[one.Index]) is { Doing.Is: DoingIs.Free or DoingIs.Guard };

    /// <summary>Whether a blow of theirs is under way or one at them, or they can't stand quietly yet.</summary>
    internal bool IsBusy(One one)
    {
        ActorId who = ids[one.Index];
        if (Up(who) is not { } own || own.Doing.Is is not (DoingIs.Free or DoingIs.Guard)) return true;
        foreach (ActorId other in Roster.Awake) if (other != who && Roster.TryGet(other, out Actor? actor) && actor.TryGet(out Doing? doing) && doing.IsUnderWay && doing.At == who) return true;
        return false;
    }

    /// <summary>Whom they are at, by that one's place in the list of all, or -1 for nobody or the player.</summary>
    internal int AtWhom(One one) => Up(ids[one.Index]) is { Mind.At: ActorId other } && other != Player ? ones[other].Index : -1;

    /// <summary>Adds up how many people are at each soldier, by their place in the list of all.</summary>
    internal void CountsAt(int[] into)
    {
        foreach (ActorId who in Roster.Awake) if (Up(who) is { } one && (one.Mind.At is ActorId other ? other == Player ? -1 : ones[other].Index : one.Mind.Toward) is >= 0 and int at) into[at]++;
    }

    /// <summary>Whether they are at somebody who is near too.</summary>
    internal bool HasSomebody(One one) => Up(ids[one.Index]) is { Mind.At: not null };

    internal IReadOnlyList<NearState> Save()
    {
        List<NearState> all = [];
        // In the order in which they are asked, which has to be the same after loading.
        foreach (ActorId who in Roster.Awake)
        {
            Roster.TryGet(who, out Actor? actor);
            Doing doing = actor!.Get<Doing>();
            all.Add(new(who == Player ? -1 : ones[who].Index, Roster.Where(who)!.Value, HealthOf(actor).Current, doing.State, doing.Lunging.Save(), doing.Guard!.State) { Mind = actor.TryGet(out Soldier? mind) ? mind.State : null, Leaves = mind?.One.Leaves ?? false });
        }
        return all;
    }

    private static Vector2 Flat(Vector3 feet) => new(feet.X, feet.Z);
    private Track HealthOf(Actor actor) => actor.Get<StatsComponent>().GetTrack(Health);

    /// <summary>What time it is, for whoever becomes a person before the next step.</summary>
    internal void IsAt(double clock) => now = clock;

    /// <summary>One step of everybody who is near.</summary>
    internal void Step(double clock, float seconds)
    {
        now = clock;
        Array.Clear(at);
        foreach (ActorId who in Roster.Awake)
        {
            stood[IndexOf(who)] = Roster.StandingOf(who);
            if (Up(who) is { Mind.At: ActorId other }) at[IndexOf(other)]++;
        }
        // In the order of the battle's list, as far away too. Whoever chooses later finds the nearest taken, so by another order they would pair off in another way.
        foreach (ActorId who in ids) if (Up(who) is { } one) Thinks(who, one.Mind, one.Doing, seconds);
        Strikes.Step(seconds);
        // Whoever was struck is pushed, and whoever is at a blow is moved by it (Comes).
        foreach (ActorId who in Roster.Awake) if (Up(who) is { } one && !one.Doing.IsUnderWay) Moves(who, one.Doing.Goes());
        YouGoOn(seconds);
        Clears();
    }

    /// <summary>Whoever has fallen is no person any more. Where they lie is in the battle's own list.</summary>
    private void Clears()
    {
        if (fell.Count == 0) return;
        foreach (ActorId who in fell) Roster.Leave(who);
        fell.Clear();
        Roster.Step(Roster.Now);
    }

    private int IndexOf(ActorId who) => who == Player ? ids.Length : ones[who].Index;
    private (Soldier Mind, Doing Doing)? Up(ActorId who) => who != Player && Ledger.FateIfKnown(who) == Fate.Alive && Roster.TryGet(who, out Actor? actor) ? (actor.Get<Soldier>(), actor.Get<Doing>()) : null;

    /// <summary>Whether somebody near can be gone for by this one: an enemy who is up, whose company fights, and who isn't about to be only a number.</summary>
    private bool IsFor(One one, ActorId other) => other == Player ? rules.SeesYou && one.Of.Side != "blue" && YouAreUp
        : ones[other] is { IsNear: true, Leaves: false } his && his.Of.Side != one.Of.Side && his.Stands && rules.Fights(his);

    // The mind.

    private void Thinks(ActorId who, Soldier mind, Doing doing, float seconds)
    {
        Guards(mind, doing, seconds);
        if (doing.Is is not (DoingIs.Free or DoingIs.Guard)) return;
        if (mind.Struck) Rests(mind);
        mind.Waits -= seconds;
        bool fights = rules.Fights(mind.One) && !mind.One.Leaves;
        if (!fights) (mind.At, mind.Toward) = (null, -1);
        else if ((mind.Looks -= seconds) <= 0 || mind.At is ActorId old && !IsFor(mind.One, old)) LooksRound(who, mind);
        Standing own = Roster.StandingOf(who);
        if (mind.At is not ActorId other)
        {
            GoesOn(who, mind, doing, own, seconds);
            return;
        }

        Standing his = stood[IndexOf(other)];
        Vector3 to = (his.Feet - own.Feet) with { Y = 0 };
        float far = to.Length();
        if (far < .01f) return;
        (float yaw, float off) = doing.Lunging.Between(own.Yaw, Facing.Yaw(to, own.Yaw), sword.Turning, seconds);
        // They come as fast as they walk. They give ground slowly, and none at all behind their guard: whoever stepped back as fast as a blow comes in would never be met.
        float wants = far - sword.Threatens - (mind.One.Wavers && mind.Waits > 0 ? ShiesBy : 0), pace = Pace * (far > RunsFrom ? Runs : 1) * seconds;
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

    /// <summary>After a blow they wait, and perhaps they raise their guard in that time.</summary>
    private void Rests(Soldier mind)
    {
        mind.Struck = false;
        mind.Waits = (sword.Waits + sword.WaitsLonger * mind.Dice.Next()) * (mind.One.Wavers ? ShiesFor : 1);
        mind.RaisesAt = mind.Dice.Next() < sword.Guard.Often ? mind.Waits * mind.Dice.Next() : -1;
    }

    /// <summary>When somebody may strike for the first time. They don't all begin at once.</summary>
    internal double AtFirst(One one) => (sword.Waits + sword.WaitsLonger) * new Dice((uint)Wear.Mix(seed ^ Wear.Of(one.Name))).Next();

    /// <summary>Whoever becomes a person waits for as long as they had left to wait. If that is longer than anybody waits without it, they guard meanwhile.</summary>
    private void TakesUp(Soldier mind)
    {
        float left = MathF.Max((float)(mind.One.Ready - now), 0), lasts = sword.Guard.Lasts;
        bool guards = left > sword.Waits + sword.WaitsLonger || left > lasts && mind.Dice.Next() < sword.Guard.Often;
        mind.Waits = guards ? left - lasts : left;
        mind.RaisesAt = guards ? mind.Waits * mind.Dice.Next() : -1;
    }

    /// <summary>Whoever has nobody to fight here goes where the battle has them go, if anywhere.</summary>
    private void GoesOn(ActorId who, Soldier mind, Doing doing, in Standing own, float seconds)
    {
        doing.Rest = Stance.Standing;
        if (rules.GoesTo(mind.One, mind.Toward) is not Vector2 there) return;
        Vector3 to = new Vector3(there.X, 0, there.Y) - own.Feet with { Y = 0 };
        float far = to.Length(), near = rules.Fights(mind.One) ? sword.Threatens : .1f;
        if (far <= near) return;
        (float yaw, _) = doing.Lunging.Between(own.Yaw, Facing.Yaw(to, own.Yaw), sword.Turning, seconds);
        Roster.Walk(who, own.Feet, yaw);
        Moves(who, to / far * MathF.Min(far - near, (rules.Runs(mind.One) ? ring.RunsAt : Pace * (far > RunsFrom ? Runs : 1)) * seconds));
        doing.Rest = Stance.Walking;
    }

    /// <summary>The nearest of the others, and rather one with fewer at them.</summary>
    private void LooksRound(ActorId who, Soldier mind)
    {
        mind.Looks = LooksAgain;
        Vector3 feet = Roster.StandingOf(who).Feet;
        (ActorId? best, float least) = (null, float.PositiveInfinity);
        foreach (ActorId other in Roster.Awake)
        {
            if (!IsFor(mind.One, other)) continue;
            int others = at[IndexOf(other)] - (mind.At == other ? 1 : 0) + (other == Player ? 0 : rules.NumbersAt(ones[other]));
            float much = Vector3.Distance(feet, stood[IndexOf(other)].Feet) + 3 * others - (mind.At == other ? 1 : 0);
            if (much < least) (best, least) = (other, much);
        }
        if (mind.At is ActorId old) at[IndexOf(old)]--;
        // Whoever is nearer but only a number is walked up to (GoesTo), and is a person by then.
        (int number, float far) = rules.NearestFar(mind.One, mind.Toward);
        mind.Toward = far < least ? number : -1;
        if (mind.Toward >= 0) best = null;
        mind.At = best;
        if (best is ActorId now) at[IndexOf(now)]++;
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
        // Each of them pushes a little, and in which order that is shows in the last digit. So it is always the same one, and not the order in which they came to be here.
        around.Clear();
        foreach (Standing other in near.All) if (other.Who != who && other.Fate == Fate.Alive && (other.Who != Player || rules.SeesYou)) around.Add(other);
        around.Sort(static (one, other) => one.Who.Value.CompareTo(other.Who.Value));
        foreach (Standing other in around)
        {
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
        return who == Player ? yours : attacks.GetValueOrDefault(deed);
    }

    public Hit? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        return new(1, attack.Name, who);
    }

    public bool Spares(ActorId who, ActorId met) => who == met || (who == Player || met == Player) && !rules.SeesYou || SideOf(who) == SideOf(met) || met != Player && who != Player && !rules.Fights(ones[met]);
    private string SideOf(ActorId who) => who == Player ? "blue" : ones[who].Of.Side;

    public void Guards(ref Impact<BlowAt> hit, Actor actor, Doing struck)
    {
        Soldier? mind = hit.Of.Met == Player ? null : actor.Get<Soldier>();
        Breath own = mind?.Breath ?? YourBreath;
        Standing met = Roster.StandingOf(hit.Of.Met), by = Roster.StandingOf(hit.Of.By);
        GuardNow how = mind is null ? YourGuard(struck) : GuardOf(mind, struck);
        GuardedBlow blow = struck.Guard!.Meets(how, Guard.Off(met.Feet, Facing.Forward(met.Yaw), by.Feet), costs: hit.Of.By == Player ? sword.Guard.Costs : costs[hit.Of.With.Name]);
        struck.Guard!.Takes(how, ref blow);
        if (blow.Spends > 0) own.Spend(blow.Spends, mind is null ? ring.Breath : breath);
        hit.Stops = blow.Stops;
        Counts = blow.Stops > 0 ? Counts with { Guarded = Counts.Guarded + 1 } : Counts with { Hit = Counts.Hit + 1 };
        if (blow.Stops > 0) hit.Why = "guarded";
    }

    public void Comes(ActorId who, Actor actor, in LungeStep step, float seconds)
    {
        Roster.Walk(who, Roster.StandingOf(who).Feet, step.Yaw);
        Moves(who, step.By + actor.Get<Doing>().Goes());
    }

    public StruckAt HowStruck(ActorId who, Actor actor) => who == Player ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;
    public PressureValues? PressureOn(ActorId who, Actor actor) => who == Player ? ring.Pressure : null;

    // Harm.

    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) => false;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Hit blow) => Fate.Down;
    public void FateChanged(in FateChange change, Actor actor)
    {
        if (change.Who == Player)
        {
            if (change.Is == Fate.Down) YouDownSince = now;
            return;
        }
        if (change.Is == Fate.Alive) return;
        Vector2 feet = Flat(Roster.StandingOf(change.Who).Feet);
        fell.Add(change.Who);
        rules.Fell(ones[change.Who], feet, actor.Get<Soldier>().Dice.Next());
    }

    // The roster.

    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => comes.Contains(who) ? near : null;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    public void Going(ActorId who, Actor actor, Parting parting) => comes.Remove(who);

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Nothing? kept, Nothing? notes)
    {
        One? one = ones.GetValueOrDefault(who);
        NearState? saved = null;
        foreach (NearState state in back ?? []) if (state.One == (one?.Index ?? -1)) saved = state;
        actor.Add(new Body(sword.Kind.Body));
        StatsComponent numbers = new();
        Stat full = new(one is null ? YouBear : Bears);
        numbers.AddStat(Full, full);
        numbers.AddTrack(Health, new Track(full));
        numbers.GetTrack(Health).SetCurrent(saved?.Health ?? (one is null ? YouBear : Bears - one.Borne));
        actor.Add(numbers);
        Doing doing = new() { Guard = new Guard() };
        if (saved is not null)
        {
            (doing.State, doing.Guard.State) = (saved.Doing, saved.Guard);
            doing.Lunging.Restore(saved.Turns, null);
        }
        actor.Add(doing);
        if (one is null) return;
        // They throw something else each time they come.
        Soldier mind = new(one, (uint)Wear.Mix(seed ^ Wear.Mix(Wear.Of(one.Name) ^ BitConverter.DoubleToUInt64Bits(now))));
        if (saved?.Mind is MindState had) mind.State = had;
        else TakesUp(mind);
        actor.Add(mind);
    }

    public Nothing? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
}
