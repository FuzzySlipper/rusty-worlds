using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Border;

/// <summary>One who fights here, as they begin.</summary>
/// <param name="Name">What they are called. Whatever has to come in some order goes by it, and never by who was asked first.</param>
/// <param name="Side">Whom they are with. They spare each other.</param>
/// <param name="Attack">The one thing they do, by its name in <see cref="BorderFight.Attacks"/>, or null for somebody who only stands there.</param>
/// <param name="Against">Whom they go for. "you" is the player, for whom nobody goes who doesn't say so.</param>
/// <param name="Begins">When they first may, in seconds of play.</param>
internal sealed record Fighter(string Name, string Side, float X, float Z, string? Attack = null, string? Against = null, double Begins = 0);

/// <summary>What is otherwise than usual here.</summary>
internal sealed record BorderRules
{
    /// <summary>How many bodies there is room for beside the player's.</summary>
    public int Room { get; init; } = 60;

    /// <summary>How many updates ground takes to load.</summary>
    public int Loads { get; init; }

    /// <summary>Whether a blow counts, where a rule has to say so: who strikes, and at whom. The only thing that a game would roll for.</summary>
    public Func<string, string, bool> Counts { get; init; } = (_, _) => true;
}

/// <summary>A blow under way, from when it begins until the blade has come to rest. It is one line, whoever decides whom it meets.</summary>
/// <param name="At">Whom it is meant for.</param>
/// <param name="Aim">Which way it goes, since it began.</param>
/// <param name="Where">Where the one it is meant for stood when it began. A shot goes there.</param>
/// <param name="Falls">The moment at which it falls.</param>
/// <param name="Rests">The moment at which the blade has come to rest.</param>
internal sealed record Stroke(ActorId At, Vector3 Aim, Vector3 Where, double Falls, double Rests)
{
    /// <summary>Who decides whom it meets: the blade, or a rule. Null until it falls.</summary>
    public bool? Blade { get; init; }

    /// <summary>Whom it has met.</summary>
    public IReadOnlyList<ActorId> Met { get; init; } = [];
}

/// <summary>What someone is at: whom they go for, when they may next begin a blow, and the one under way.</summary>
internal sealed record Bout(ActorId Who, string Attack, ActorId? Against, double Ready, Stroke? Stroke = null);

/// <summary>A ball in the air. Where it is follows from the time, and it belongs to neither side.</summary>
/// <param name="Asked">Up to when those with a body have been asked whether they were in its way.</param>
internal sealed record Ball(ActorId By, string Attack, ActorId At, Vector3 From, Vector3 To, double Left, double Lands, double Asked);

/// <summary>What has happened, at its moment.</summary>
internal sealed record Fact(double At, string What, string Who, string? With = null);

/// <summary>Everything a save has of the fight, in one part.</summary>
/// <param name="Near">Who is near. It doesn't follow from where they stand: some wait for room, or for a blade to come to rest.</param>
internal sealed record BorderSave(LedgerState<Wounds, string> People, ClockState Clock, IReadOnlyList<Bout> Bouts, IReadOnlyList<Ball> Balls, IReadOnlyList<Fact> Facts, IReadOnlyList<ActorId> Near, Vector3 Centre);

/// <summary>What is left of someone's health, if they aren't whole.</summary>
internal sealed record Wounds(double Health);

/// <summary>
/// A fight on a field, half of it near the player and half far away, to find out whether the border between the two holds
/// (#12806). Every blow is one line on the clock's list, near and far, and falls at its moment. Only one question goes to
/// two different places: whom it meets. Near the player the blade is asked, and far away a rule.
/// </summary>
internal sealed class BorderFight : IActorMaker<Wounds, string>, IRosterRules, IHarmRules, IStrikeRules, ITimeRules
{
    internal const string Field = "the field", Hours = "hours that pass at once";

    /// <summary>How near those come who are near, and how far about the player ground is there, in metres.</summary>
    internal const float Near = 12, Sight = 24;

    /// <summary>How many seconds of the field's time pass in one of play, how long someone looks before they look for somebody again, and how much health each has.</summary>
    internal const double Pace = 12, LooksAgain = .25, AtBest = 10;

    internal static readonly BodySize Person = new(.3f, 1.75f);
    internal static readonly Dictionary<string, Attack> Attacks = new()
    {
        ["sword"] = new("sword", 2, .4f, .4f) { Lasts = .15f },
        ["thrust"] = new("thrust", 2.5f, .5f, .5f) { Lasts = .1f, HalfArc = .2f },
        ["maul"] = new("maul", 2.2f, .6f, .6f) { Lasts = .2f, HalfArc = 1.2f, Most = 2 },
        ["gun"] = new("gun", 100, .5f, 3) { Speed = 20 },
    };

    private static readonly StatId Full = StatId.Parse("health-at-best");
    private static readonly ActorOrigin You = ActorOrigin.Named("you");

    private readonly BorderRules rules;
    private readonly Dictionary<string, Fighter> cast;
    private readonly List<Bout> bouts;
    private readonly List<Ball> balls;
    private readonly List<Fact> facts;
    private readonly HashSet<ActorId> comes = [];
    // Whoever is to be near and isn't yet, those of them who can come now, and those who are to leave. And whoever comes back with a save.
    private readonly List<ActorId> due = [], come = [], leave = [], back = [];
    private Vector3 centre, loads;
    private int loaded;

    // Hours are about to pass: what is under way comes to its end, and nobody begins anything.
    private bool ends;

    /// <param name="cast">Who fights, in the order in which they are asked.</param>
    internal BorderFight(IEngineContext engine, SpatialSession session, IReadOnlyList<Fighter> cast, BorderRules rules, Vector3 player, BorderSave? saved = null)
    {
        (this.rules, this.cast) = (rules, cast.ToDictionary(one => one.Name));
        Store.Register(EngineComponentTypes.Transform);
        Ledger = new Ledger<Wounds, string>(this);
        if (saved is not null) Ledger.Restore(saved.People);
        Roster = new Roster(Store, Ledger, this, saved?.Clock.Now ?? 0);
        Harm = new Harm(Ledger, Roster, this);
        Strikes = new Strikes(Ledger, Roster, Harm, new Barriers(engine.Spatial, session), this);
        foreach (Fighter one in cast) Ledger.Know(ActorOrigin.Named(one.Name));
        Player = Ledger.Know(You);
        bouts = saved is not null ? [.. saved.Bouts.OrderBy(bout => cast.ToList().FindIndex(one => one.Name == NameOf(bout.Who)))]
            : [.. cast.Where(one => one.Attack is not null).Select(one => new Bout(Of(one.Name), one.Attack!, one.Against is string at ? Of(at) : null, one.Begins * Pace))];
        (balls, facts) = ([.. saved?.Balls ?? []], [.. saved?.Facts ?? []]);
        centre = loads = saved?.Centre ?? player;
        Clock = new Clock(this,
        [
            new Steady("people", stretch =>
            {
                if (stretch.Doing is null) Roster.Lived(stretch.To);
                else Roster.Pass(stretch.To);
            }),
            // All fights are one line, which knows the earliest moment of any of them.
            new Due("blows", NextBlow, at => BlowsAt(Math.Max(at, Clock!.Now))),
            new Due("balls", () => balls.Count > 0 ? balls.Min(ball => ball.Lands) : null, BallsLandAt),
            new AtAStop("everyone", _ =>
            {
                Roster.Place();
                // Nobody with a body was asked while the hours passed, and what a ball has gone past by now it has gone past.
                for (int i = 0; i < balls.Count; i++) balls[i] = balls[i] with { Asked = Clock!.Now };
            }),
        ], saved?.Clock ?? new ClockState(0)) { Pace = Pace };
        comes.Add(Player);
        if (saved is null) foreach (Fighter one in cast) Put(Of(one.Name), new(one.X, 0, one.Z));
        Put(Player, player);
        back.AddRange(saved?.Near ?? []);
        foreach (ActorId who in back) Come(who);
        Roster.Step(Roster.Now);
        back.Clear();
        if (saved is null) See();
        Roster.Step(Roster.Now);
    }

    internal EntityStore Store { get; } = new();
    internal Ledger<Wounds, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Strikes Strikes { get; }
    internal Clock Clock { get; }
    internal ActorId Player { get; }
    internal IReadOnlyList<Bout> Bouts => bouts;
    internal IReadOnlyList<Ball> Balls => balls;
    internal IReadOnlyList<Fact> Facts => facts;

    internal ActorId Of(string name) => Ledger.Know(ActorOrigin.Named(name));
    internal string NameOf(ActorId who) => Ledger.OriginOf(who).Name;
    internal bool IsNear(ActorId who) => Roster.PresenceOf(who) != Presence.Away;
    internal bool IsUp(ActorId who) => Ledger.FateOf(who) == Fate.Alive;

    internal BorderSave Save() => new(Ledger.Read(), Clock.Read(), [.. bouts], [.. balls], [.. facts], [.. Roster.Here.Where(who => who != Player)], loads);

    private void Tell(double at, string what, ActorId who, ActorId? with = null) => facts.Add(new(at, what, NameOf(who), with is ActorId other ? NameOf(other) : null));

    // Play.

    /// <summary>
    /// What holds the world: somebody is to come near, and the ground there isn't ready. If they stayed far until it was, how fast it loads
    /// would say whether a blade is asked or a rule.
    /// </summary>
    string? ITimeRules.HeldBy
    {
        get
        {
            Share();
            return due.Exists(who => GroundAt(SpotOf(who)) != Ground.Ready) ? "the ground" : null;
        }
    }

    /// <summary>One update. Returns whether the world went on.</summary>
    internal bool Step(double seconds, Vector3 player)
    {
        Roster.Walk(Player, player, 0);
        // What has begun to load is loaded, and then the ground follows the player again.
        if (centre == loads && Vector3.Distance(centre, player) > 1) (loads, loaded) = (player, 0);
        if (centre != loads && loaded++ >= rules.Loads) centre = loads;
        if (!Clock.Step(seconds)) return false;
        Sweep();
        Fly();
        See();
        Roster.Step(Clock.Now);
        return true;
    }

    /// <summary>
    /// So many seconds of play pass at once, in pieces if that is asked for. Before that, what is under way comes to its end in ordinary
    /// steps, and nobody begins anything. That is once, however many pieces there are.
    /// </summary>
    internal void Rest(double seconds, double step, Vector3 player)
    {
        ends = true;
        while (bouts.Exists(bout => bout.Stroke is not null) || balls.Count > 0) Step(step, player);
        ends = false;
        Clock.Begin(Hours, seconds * Pace);
    }

    /// <summary>A piece of the hours passes, or what is left of them. Returns whether they are over.</summary>
    internal bool Pass(double seconds = double.PositiveInfinity)
    {
        Passing came = Clock.Pass(seconds * Pace);
        if (came == Passing.Over) See();
        if (came == Passing.Over) Roster.Step(Clock.Now);
        return came == Passing.Over;
    }

    // Blows.

    private double? NextBlow()
    {
        double? next = null;
        foreach (Bout bout in bouts)
        {
            double? own = bout.Stroke is Stroke stroke ? stroke.Blade is null ? stroke.Falls : stroke.Rests : ends || !IsUp(bout.Who) ? null : bout.Ready;
            if (own is double at && !(at >= next)) next = at;
        }
        return next;
    }

    /// <summary>Everything about blows that is so at one moment, for all fights: blades come to rest, blows fall, and new ones begin.</summary>
    private void BlowsAt(double now)
    {
        for (int i = 0; i < bouts.Count; i++)
        {
            if (bouts[i].Stroke is not { Blade: not null } done || done.Rests > now) continue;
            if (done.Met.Count == 0 && Attacks[bouts[i].Attack].Speed <= 0) Tell(now, "misses", bouts[i].Who);
            bouts[i] = bouts[i] with { Stroke = null };
        }

        // Who strikes has to be alive, and whoever is strikes, also if another blow of this moment kills them. So all are asked first, and then hurt.
        List<(int Bout, List<ActorId> Met)> fall = [];
        for (int i = 0; i < bouts.Count; i++)
        {
            if (bouts[i].Stroke is not { Blade: null } stroke || stroke.Falls > now) continue;
            if (!StillUp(bouts[i].Who))
            {
                Tell(now, "is lost", bouts[i].Who);
                bouts[i] = bouts[i] with { Stroke = null };
                continue;
            }
            bool blade = Clock.Doing is null && IsNear(bouts[i].Who);
            bouts[i] = bouts[i] with { Stroke = stroke with { Blade = blade } };
            Tell(now, "falls", bouts[i].Who, stroke.At);
            if (Attacks[bouts[i].Attack] is { Speed: > 0 } gun) Loose(bouts[i], gun, now);
            else fall.Add((i, WhomItMeets(bouts[i])));
        }
        Land(fall, now);

        if (ends) return;
        for (int i = 0; i < bouts.Count; i++)
            if (bouts[i] is { Stroke: null } bout && bout.Ready <= now && IsUp(bout.Who)) bouts[i] = Begin(bout, now);
    }

    /// <summary>The one question with two answers: whom a blow meets that it hasn't met yet.</summary>
    private List<ActorId> WhomItMeets(Bout bout)
    {
        (Attack attack, Stroke stroke) = (Attacks[bout.Attack], bout.Stroke!);
        if (stroke.Blade == true)
        {
            List<ActorId> met = [.. stroke.Met];
            Strikes.Meets(bout.Who, attack, stroke.Aim, stroke.At, met);
            return met[stroke.Met.Count..];
        }
        return IsUp(stroke.At) && Apart(bout.Who, stroke.At) <= attack.Reach + Person.Radius && rules.Counts(NameOf(bout.Who), NameOf(stroke.At)) ? [stroke.At] : [];
    }

    private void Land(List<(int Bout, List<ActorId> Met)> blows, double now)
    {
        foreach ((int i, List<ActorId> met) in blows) bouts[i] = bouts[i] with { Stroke = bouts[i].Stroke! with { Met = [.. bouts[i].Stroke!.Met, .. met] } };
        foreach ((ActorId by, string with, ActorId met) in blows.SelectMany(blow => blow.Met.Select(met => (bouts[blow.Bout].Who, bouts[blow.Bout].Attack, met))).OrderBy(one => NameOf(one.Who), StringComparer.Ordinal).ThenBy(one => NameOf(one.met), StringComparer.Ordinal))
            Hits(by, with, met, now);
    }

    private void Hits(ActorId by, string with, ActorId met, double now)
    {
        Tell(now, "hits", by, met);
        if (Harm.Hurt(met, new Blow(with == "maul" ? 6 : 4, with, by)).Died) Tell(now, "dies", met);
    }

    private Bout Begin(Bout bout, double now)
    {
        if (Opponent(bout) is not ActorId at) return bout with { Ready = now + LooksAgain * Pace };
        Attack attack = Attacks[bout.Attack];
        Tell(now, "begins", bout.Who, at);
        double falls = now + attack.WindUp * Pace;
        return bout with { Against = at, Ready = now + attack.Whole * Pace, Stroke = new(at, Vector3.Normalize(FeetOf(at) - FeetOf(bout.Who)), FeetOf(at), falls, falls + attack.Lasts * Pace) };
    }

    /// <summary>Whom somebody strikes at: the one they go for, or somebody else within reach, always on their own side of the border. A shot may cross it.</summary>
    private ActorId? Opponent(Bout bout)
    {
        Attack attack = Attacks[bout.Attack];
        // The player is always near, so no rule may ever have to say what a blow does to them.
        if (bout.Against == Player) return Clock.Doing is null && IsUp(Player) && Apart(bout.Who, Player) <= attack.Reach && (attack.Speed > 0 || IsNear(bout.Who)) ? Player : null;
        return cast.Values.Where(one => one.Side != cast[NameOf(bout.Who)].Side).Select(one => Of(one.Name))
            .Where(one => IsUp(one) && Apart(bout.Who, one) <= attack.Reach && (attack.Speed > 0 || IsNear(one) == IsNear(bout.Who)))
            .OrderBy(one => one == bout.Against ? 0 : 1).ThenBy(one => Apart(bout.Who, one)).ThenBy(NameOf, StringComparer.Ordinal).Cast<ActorId?>().FirstOrDefault();
    }

    /// <summary>A blade that is on its way meets whoever comes into it. A rule has said all it says at the moment the blow fell.</summary>
    private void Sweep()
    {
        List<(int, List<ActorId>)> met = [];
        for (int i = 0; i < bouts.Count; i++)
            if (bouts[i] is { Stroke.Blade: true } bout && Attacks[bout.Attack].Speed <= 0 && IsUp(bout.Who)) met.Add((i, WhomItMeets(bout)));
        Land(met, Clock.Now);
    }

    // Balls.

    private void Loose(Bout bout, Attack gun, double now)
    {
        Vector3 from = FeetOf(bout.Who) + Vector3.UnitY, to = bout.Stroke!.Where + Vector3.UnitY;
        balls.Add(new(bout.Who, bout.Attack, bout.Stroke!.At, from, to, now, now + Vector3.Distance(from, to) / gun.Speed * Pace, now));
    }

    private void Fly()
    {
        for (int i = balls.Count - 1; i >= 0; i--) Fly(i, Clock.Now);
    }

    /// <summary>Those with a body are asked whether they were in its way since they were last asked. Returns whether it goes on.</summary>
    private bool Fly(int i, double now)
    {
        Ball ball = balls[i];
        Attack gun = Attacks[ball.Attack];
        Vector3 way = Vector3.Normalize(ball.To - ball.From);
        float gone = (float)((ball.Asked - ball.Left) / Pace * gun.Speed), far = (float)((now - ball.Asked) / Pace * gun.Speed);
        if (far <= 0) return true;
        if (Strikes.Meets(new Shot(ball.By, gun, Field, ball.From + way * gone, way, gone), far) is { Who: ActorId met })
        {
            balls.RemoveAt(i);
            Hits(ball.By, ball.Attack, met, now);
            return false;
        }
        balls[i] = ball with { Asked = now };
        return true;
    }

    private void BallsLandAt(double now)
    {
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            if (balls[i].Lands > now || Clock.Doing is null && !Fly(i, now)) continue;
            Ball ball = balls[i];
            balls.RemoveAt(i);
            // Whoever has a body was asked just now. Of those who have none, a rule says whether it meets the one it was meant for.
            bool byRule = (Clock.Doing is not null || !IsNear(ball.At)) && IsUp(ball.At) && Vector3.Distance(ball.To, FeetOf(ball.At) + Vector3.UnitY) <= Person.Radius && rules.Counts(NameOf(ball.By), NameOf(ball.At));
            if (byRule) Hits(ball.By, ball.Attack, ball.At, now);
            else Tell(now, "goes wide", ball.By);
        }
    }

    // Who is near.

    /// <summary>Who comes near and who leaves, between two steps.</summary>
    private void See()
    {
        Share();
        foreach (ActorId who in come) Come(who);
        foreach (ActorId who in leave) Roster.Leave(who);
    }

    /// <summary>
    /// Shares out what room there is: who is to come near now, and who is to leave. Whoever is bound to one another crosses together or
    /// not at all, and nobody does while a blade of theirs is on its way. The nearest come first, and keep their room while they wait,
    /// but nobody gets the room of those who can't leave yet.
    /// <para>The player is always near. So whoever is near and has a blow under way at them stays until it is over, however far away the
    /// player has gone. A shot is over for whoever fired it once it has left, because it belongs to nobody then.</para>
    /// </summary>
    private void Share()
    {
        due.Clear();
        come.Clear();
        leave.Clear();
        List<List<ActorId>> groups = Groups();
        // Whoever is near and can't leave yet has their room before anybody else, however near those are.
        int left = rules.Room - groups.Where(MustStay).Sum(group => group.Count);
        foreach (List<ActorId> group in groups.Where(group => !MustStay(group)).OrderBy(group => group.Min(FarFrom)).ThenBy(group => group.Select(NameOf).Min(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            bool waits = HasABladeOut(group), near = group.Exists(who => FarFrom(who) <= Near) && group.Count <= left;
            if (near) left -= group.Count;
            foreach (ActorId who in group)
                if (near && !IsNear(who))
                {
                    due.Add(who);
                    if (!waits) come.Add(who);
                }
                else if (!near && IsNear(who)) leave.Add(who);
        }
    }

    private bool HasABladeOut(List<ActorId> group) => bouts.Exists(bout => bout.Stroke?.Blade is not null && group.Contains(bout.Who));
    private bool MustStay(List<ActorId> group) => group.Exists(IsNear) && (HasABladeOut(group) || bouts.Exists(bout => bout.Stroke?.At == Player && group.Contains(bout.Who)));

    private void Come(ActorId who)
    {
        comes.Add(who);
        Put(who, FeetOf(who));
    }

    private void Put(ActorId who, Vector3 feet) => Roster.Send(who, Whereabouts.At(new Spot(Field, feet)));

    /// <summary>Who is bound to whom: two who go for one another, and whoever has a blow under way at somebody. A shot binds nobody.</summary>
    private List<List<ActorId>> Groups()
    {
        List<List<ActorId>> groups = [.. cast.Keys.Select(name => new List<ActorId> { Of(name) })];
        foreach (Bout bout in bouts)
        {
            if (!IsUp(bout.Who) || Attacks[bout.Attack].Speed > 0) continue;
            if (bout.Stroke is Stroke stroke && stroke.At != Player) Bind(bout.Who, stroke.At);
            if (bout.Against is ActorId other && IsUp(other) && bouts.Exists(one => one.Who == other && one.Against == bout.Who)) Bind(bout.Who, other);
        }
        return groups;

        void Bind(ActorId one, ActorId other)
        {
            List<ActorId> its = groups.Find(group => group.Contains(one))!, theirs = groups.Find(group => group.Contains(other))!;
            if (its == theirs) return;
            its.AddRange(theirs);
            groups.Remove(theirs);
        }
    }

    /// <summary>Somebody walks: with a body, or as a line in the ledger.</summary>
    internal void Walk(string name, float x, float z)
    {
        ActorId who = Of(name);
        if (IsNear(who)) Roster.Walk(who, new(x, 0, z), 0);
        else Put(who, new(x, 0, z));
    }

    private Spot SpotOf(ActorId who) => Roster.Where(who)!.Value;
    private Vector3 FeetOf(ActorId who) => SpotOf(who).Feet;
    private float Apart(ActorId one, ActorId other) => Vector3.Distance(FeetOf(one), FeetOf(other));
    private float FarFrom(ActorId who) => Vector3.Distance(FeetOf(who), FeetOf(Player));

    /// <summary>Whether somebody lives, once whatever time has done to them has happened.</summary>
    private bool StillUp(ActorId who)
    {
        if (IsUp(who)) Roster.Visit(who).Dispose();
        return IsUp(who);
    }

    // The roster.

    /// <summary>
    /// Whoever comes back with a save finds their ground there, also where the player is far away by now and they only stay for a blow.
    /// The roster doesn't ask again about ground on which somebody stands already. A game has to keep it beneath them until they go.
    /// </summary>
    public Ground GroundAt(in Spot spot) => ComesBack(spot.Feet) ? Ground.Ready : Vector3.Distance(spot.Feet, centre) <= Sight ? Ground.Ready : Vector3.Distance(spot.Feet, loads) <= Sight ? Ground.Loading : Ground.Elsewhere;

    private bool ComesBack(Vector3 feet)
    {
        foreach (ActorId who in back) if (FeetOf(who) == feet) return true;
        return false;
    }

    /// <summary>Nobody comes by themselves. Whoever is bound to somebody comes with them, or not at all.</summary>
    public Spot? Room(ActorId who, in Spot near, BodySize body) => comes.Contains(who) ? near : null;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    public void Going(ActorId who, Actor actor, Parting parting) => comes.Remove(who);

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Wounds? kept, string? notes)
    {
        actor.Add(new Body(Person));
        StatsComponent numbers = new();
        Stat full = new(AtBest);
        numbers.AddStat(Full, full);
        numbers.AddTrack(Health, new Track(full));
        if (kept is not null) numbers.GetTrack(Health).SetCurrent(kept.Health);
        actor.Add(numbers);
    }

    public Wounds? Read(ActorId who, Actor actor, ActorOrigin origin) => actor.Get<StatsComponent>().GetTrack(Health) is { } health && health.Current < health.MaximumValue ? new(health.Current) : null;

    // Harm and blows.

    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) => origin == You;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
    public void FateChanged(in FateChange change, Actor actor) { }
    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return Attacks.GetValueOrDefault(deed);
    }

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        return null;
    }

    public bool Spares(ActorId who, ActorId met) => met != Player && cast[NameOf(who)].Side == cast[NameOf(met)].Side;
}
