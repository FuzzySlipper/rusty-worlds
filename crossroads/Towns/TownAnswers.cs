using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Trade;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Answering;
using RustyWorlds.Between;
using RustyWorlds.Days;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Towns;

/// <summary>A shot that has been fired in the town.</summary>
/// <param name="Number">The number of the happening.</param>
/// <param name="At">When, by the clock in hours.</param>
/// <param name="By">Who fired it, or null when it was nobody that anyone could name.</param>
/// <param name="Hit">Whom it hit, or null.</param>
/// <param name="Where">Where that one lies, or where the bang was if it hit nobody.</param>
internal sealed record Shot(long Number, double At, ActorId? By, ActorId? Hit, Spot Where)
{
    /// <summary>What it is called in what people know of it and in what they do about it.</summary>
    internal string Matter => $"shot {Number}";

    /// <summary>When whoever was hit gets up again.</summary>
    public double Up { get; set; } = At + TownAnswers.LiesFor;

    /// <summary>Whether whoever was hit has got up since. They may be down again, but that is another shot's doing.</summary>
    public bool IsOver { get; set; }
}

/// <summary>
/// What the people of a town do about a shot at the well: who sees or hears it, what each of them can do about it, and what comes of it. How they choose is Worlds' (<see cref="Responses"/>), and so is what
/// they know (<see cref="Knowledge"/>). They decide by what they know and by nothing else, so it makes no difference to that whether the player is near.
/// <para>While the player is near, they take it in with their eyes and ears through the walls and doors that stand there, and whoever runs for somebody is there when their legs are. Otherwise both go by a rule:
/// who is out of doors with no house in between has seen it, and a way takes as long as it is long.</para>
/// </summary>
internal sealed class TownAnswers : INoticingRules, IKnowingRules, IResponseRules, IHarmRules
{
    /// <summary>What there is to do about it.</summary>
    internal const string Home = "runs home", Looks = "goes to look", Helps = "helps", Fetches = "goes for the guard", Comes = "comes to see to it", LetsBe = "lets it be";

    /// <summary>For how many hours whoever was hit lies there, with nobody to help and once somebody does.</summary>
    internal const double LiesFor = 6, HelpedFor = 1;

    /// <summary>How fast somebody runs who has set out for something, in metres a second.</summary>
    internal const float Runs = 3.5f;

    // How long somebody stays in after they have run home, looks, sees to it and is away for the guard at the most, in hours.
    private const double StaysIn = 1, LooksFor = .25, SeesTo = 1, AwayFor = 1;

    // For so many hours after it happened somebody still runs for it, and the guard goes to see.
    private const double Fresh = 1, StillThere = 6;

    /// <summary>What somebody knows who only heard it.</summary>
    internal const string ABang = "a bang";

    private const string SeesToIt = "sees to what has happened";

    // How far the bang carries, and from how far off one sees by the rule what happens in the open, in metres. A way round the houses is so much longer than the straight one.
    private const float Carries = 160, Farthest = 40, Winds = 1.3f;

    // How much a shot catches the eye beside somebody who walks. It is seen from about forty metres off.
    private const float Startles = 20;

    // How fast somebody looks about them, in radians a second.
    private const double LooksRound = 1.5;

    // How near one has to come to be there, and to say something to somebody, in metres.
    private const float There = 1.2f, Speaks = 2.5f;

    // For so many seconds after a shot somebody may still find out what it was, and for so many hours it counts who did what about it.
    private const double Dawns = 5, Counts = 24;

    private static readonly TrackId health = TrackId.Parse("health");
    private static readonly StatId full = StatId.Parse("health.full");

    // How bold each of them is, in the order of their names.
    private static readonly double[] bold = [.2, .9, .5, .1, .7, .3, .8, .4, .6, .15, .85, .35];

    private readonly TownLife life;
    private readonly TownDay day;
    private readonly Barriers barriers;
    private readonly List<Shot> shots = [];
    private readonly List<Errand> errands = [];
    // Who has the guard's post, once that was looked up.
    private ActorId? keeps;
    private bool knowsGuard;
    // Whoever has just fired is to be seen in that moment.
    private ActorId? fires;
    private readonly List<Vector3> flames = [];
    private LightDescriptor[] shine = [];
    // Whether they take things in with their own senses and go on their own legs, because the player is near.
    private bool bodily;

    /// <summary>The way that somebody has set out on. It is kept until that is over, for they are at its end meanwhile.</summary>
    private sealed class Errand(ActorId who, string matter, string does, Vector3 to)
    {
        internal ActorId Who => who;
        internal string Matter => matter;
        internal string Does => does;
        internal Vector3 To => to;

        /// <summary>When they are there by the rule, or null while they go on their own legs.</summary>
        internal double? At { get; set; }
        internal Vector3 From { get; set; }

        /// <summary>Whether they have arrived.</summary>
        internal bool IsDone { get; set; }

        /// <summary>Where they are by the rule at a moment.</summary>
        internal Vector3 PointAt(double now)
        {
            float all = Vector3.Distance(From, to), left = IsDone || At is null ? 0 : Math.Clamp((float)((At.Value - now) / TownLife.Pace) * Runs / Winds, 0, all);
            return left == 0 ? to : Vector3.Lerp(to, From, left / all);
        }
    }

    /// <param name="life">The people, and the town they live in.</param>
    /// <param name="day">Who has which post.</param>
    /// <param name="barriers">What stands between two of them.</param>
    internal TownAnswers(TownLife life, TownDay day, Barriers barriers)
    {
        (this.life, this.day, this.barriers) = (life, day, barriers);
        Harm = new Harm(life.Ledger, life.Roster, this);
        SetOut = new SetOut(over =>
        {
            foreach (SetOutOver one in over) errands.RemoveAll(errand => errand.Who == one.Entry.Who && errand.Matter == one.Entry.What);
            life.Settle(over.Select(one => one.Entry.Who));
            foreach (SetOutOver one in over) if (one is { Why: Over.InTime, Entry.Stay.Does: SeesToIt }) HasSeenToIt(one.Entry.Who, one.Entry.What);
            StandAnew();
        });
        Knows = new Knowledge(this);
        Notices = new Noticing(this, barriers, Knows);
        Responses = new Responses(this,
        [
            new(Home, one => IsGuard(one) || IsPast(one) ? 0 : 3 * (1 - Bold(one.Who)), one => life.Folk.VisitorOf(one.Who) is null ? new(Home, Ends.On(one.At + StaysIn)) { InTown = new(life.Laid!.Name, AtHome(one.Who)) }
                : new("runs from the village", Ends.On(one.At + StaysIn)) { Where = Whereabouts.At(life.WayOut) }),
            new(Looks, one => IsGuard(one) || IsPast(one) ? 0 : Hurt(one) is null ? 2 * Bold(one.Who) : .5, one => new("looks about", Ends.On(one.At + LooksFor)) { InTown = new(life.Laid!.Name, [new(Good.Stand, Near: Where(one).Feet)]) }),
            new(Helps, one => IsGuard(one) || IsPast(one) || Hurt(one) is null || !StillDown(one) ? 0 : 4 * Bold(one.Who), one => new($"sees to {Hurt(one)}", Ends.When($"{Hurt(one)} is up again", one.At + LiesFor)) { Where = Whereabouts.At(one.Doing(Helps) == 0 ? AtTheFeet(Where(one)) : Beside(one)) }) { Takes = 2 },
            new(Fetches, one => IsGuard(one) || IsPast(one) || Guard is null || one.Doing(Comes) > 0 ? 0 : Hurt(one) is null ? .3 : 3, one => new(Fetches, Ends.When("the guard knows", one.At + AwayFor)) { Where = Whereabouts.At(PlaceOf(Guard!.Value)) }) { Takes = 1 },
            new(Comes, one => IsGuard(one) && !IsPast(one) ? 1 : 0, one => new(SeesToIt, Ends.On(one.At + SeesTo)) { Where = Whereabouts.At(Beside(one)) }),
            new(LetsBe, one => IsPast(one) ? 1 : IsGuard(one) ? 0 : Hurt(one) is null ? 1 : .2, _ => null),
        ], SetOut, decided =>
        {
            // Nobody has moved yet, but what they have set out to do is already the new one.
            Vector3[] from = [.. decided.Select(one => FeetOf(one.Who, one.Matter))];
            // Whoever does something about a new matter leaves what they were at for another.
            foreach (Responded one in decided)
                if (SetOut.Of(one.Who, one.At)?.What == one.Matter)
                    foreach (SetOutEntry other in SetOut.Read().Where(other => other.Who == one.Who && other.What != one.Matter).ToArray()) SetOut.End(one.Who, other.What);
            life.Settle(decided.Select(one => one.Who));
            for (int i = 0; i < from.Length; i++) Begins(decided[i], from[i]);
            StandAnew();
        });
    }

    internal Harm Harm { get; }
    internal SetOut SetOut { get; }
    internal Knowledge Knows { get; }
    internal Noticing Notices { get; }
    internal Responses Responses { get; }

    /// <summary>The shots that anybody still does something about, the last one last.</summary>
    internal IReadOnlyList<Shot> Shots => shots;

    /// <summary>Whether what goes on reaches them by itself. A test that gives them what they know turns it off.</summary>
    internal bool TakesIn
    {
        get;
        set
        {
            field = value;
            // Nobody tells anybody anything either.
            foreach (ActorId who in life.People) life.Talk.Talk.Leaves(life.NameOf(who));
        }
    } = true;

    /// <summary>Told of everything that somebody learns, as it happens.</summary>
    internal event Action<ActorId, Learned, double>? Learnt;

    /// <summary>What follows the clock, in the order in which it happens at one moment: they arrive, they tell one another, they feel, they decide, they leave, and somebody gets up.</summary>
    internal IEnumerable<Timed> Timed =>
    [
        new Due("who runs for somebody", () => NextThere, Arrive),
        new Due("what they tell each other", () => life.Talk.Talk.NextAt, moment => life.Talk.Talk.SettleAt(moment)),
        new Due("what is said on the farms", () => life.Folk.Rumours.NextAt, moment => life.Folk.Rumours.SettleAt(moment)),
        new Due("what they feel", () => life.Feelings.Feelings.NextAt, moment => life.Feelings.Feelings.SettleAt(moment)),
        new Due("what they do about it", () => Responses.NextAt, Responses.SettleAt),
        new Due("what they set out to do", () => SetOut.NextAt, SetOut.SettleAt),
        new Due("who lies there", () => NextUp, GetUp),
    ];

    // Both are asked in every step.
    private double? NextThere
    {
        get
        {
            double? next = null;
            foreach (Errand one in errands) if (!one.IsDone && one.At is double at && !(at >= next)) next = at;
            return next;
        }
    }

    private double? NextUp
    {
        get
        {
            double? next = null;
            foreach (Shot one in shots) if (Lies(one) && !(one.Up >= next)) next = one.Up;
            return next;
        }
    }

    /// <summary>Whoever sees to the peace of the town, or null when it has nobody for it or they lie there themselves.</summary>
    internal ActorId? Guard
    {
        get
        {
            // It is asked in every step while somebody runs there, and who has the post stays the same as long as they live here.
            if (!knowsGuard && life.Town is Town town)
            {
                keeps = life.People.Where(who => day.PostOf(who) is int post && town.BuildingOf(post)?.Kind is "guardhouse" or "guard post").Select(who => (ActorId?)who).FirstOrDefault();
                knowsGuard = true;
            }
            return keeps is ActorId guard && IsUp(guard) ? guard : null;
        }
    }

    internal bool IsUp(ActorId who) => life.Ledger.FateOf(who) == Fate.Alive;

    /// <summary>Whether somebody has set out for something, and so runs.</summary>
    internal bool HasSetOut(ActorId who) => SetOut.Of(who, life.Clock.Now) is not null;

    /// <summary>Whether they run home from something, and not after somebody or to see what there is.</summary>
    internal bool Flees(ActorId who) => SetOut.Of(who, life.Clock.Now) is { Stay.Does: Home };

    // The shot.

    /// <summary>There is a shot at the middle of the town. It hits whoever is nearest to it in the open, if anybody is.</summary>
    /// <param name="by">Who fires it, or null for nobody that anyone could name.</param>
    internal Shot Shoot(ActorId? by = null)
    {
        Vector3 well = life.Laid!.Middle;
        return Shoot(by, life.People.Where(who => IsUp(who) && IsHit(who)).OrderBy(who => Vector3.Distance(FeetOf(who), well)).Select(who => (ActorId?)who).FirstOrDefault());

        bool IsHit(ActorId who)
        {
            Vector3 feet = FeetOf(who);
            if (Vector3.Distance(feet, well) > Farthest) return false;
            // From beside the well, for it has a roof on two posts.
            return (IsOutside(who) || bodily && !life.IsAtPlace(who)) && (bodily ? !barriers.Stops(Reaching.Blow, Bang(feet), feet + Vector3.UnitY * 1.4f) : IsOpen(well, feet));
        }
    }

    /// <summary>The same, and it hits this one.</summary>
    internal Shot Shoot(ActorId? by, ActorId? hit)
    {
        double at = life.Clock.Now, now = Seconds(at);
        shots.RemoveAll(one => at - one.At > Counts && !Lies(one));
        // Nobody has looked at anything since the last time.
        if (bodily && !IsAfoot) Notices.Passes(now);
        string town = life.Laid!.Name;
        Vector3 bang = Bang(hit is ActorId near ? FeetOf(near) : life.Laid.Middle + Vector3.UnitZ);
        // Which way they looked says how they lie there, and where their feet are.
        Spot where = hit is ActorId one ? new(town, FeetOf(one), bodily ? life.Roster.StandingOf(one).Yaw : PlaceOf(one).Yaw) : new(town, life.Laid.Middle);
        string? name = hit is ActorId its ? life.NameOf(its) : null;
        Happening happened = life.Happened.Add(new Happening(0, at, "shot")
        {
            Who = name, By = by is ActorId fired ? life.NameOf(fired) : null, Hurts = hit is not null, Sound = "a shot", Where = bang, Carries = Carries,
            Why = name is null ? "There is a shot, and nobody is hit." : $"There is a shot, and {name} goes down.",
        });
        Shot shot = new(happened.Number, at, by, hit, where);
        shots.Add(shot);
        Account heard = new(shot.Matter, ABang) { At = now, Happening = shot.Number, Where = new(town, life.Laid.Middle), Within = 10, Sure = Sure.Fairly };
        Account seen = new(shot.Matter, name is null ? "somebody shot, and hit nobody" : $"{name} was shot") { At = now, Happening = shot.Number, Who = name, Where = where };
        if (hit is ActorId down)
        {
            Harm.Hurt(down, Blow.Everything("a shot", by));
            // They know what has happened to them, and do nothing about it.
            Knows.Learns(name!, seen, How.Felt, now);
        }
        if (!TakesIn) return shot;
        if (bodily)
        {
            string from = by is ActorId known ? life.NameOf(known) : "a shot";
            if (name is not null) Notices.Shows(name, seen, Startles, now);
            fires = by;
            if (by is not null) Notices.Shows(from, seen with { By = from }, Startles, now);
            fires = null;
            Notices.Sounds(new(from, bang, Carries, heard), now);
            Take();
        }
        else
            foreach (ActorId who in life.People)
            {
                if (!IsUp(who)) continue;
                if (hit is not null && Sights(who, where.Feet)) Learns(who, seen, How.Saw, at);
                else if (Vector3.Distance(FeetOf(who), bang) <= (IsOutside(who) ? Carries : Carries / 2)) Learns(who, heard, How.Heard, at);
            }
        return shot;
    }

    // It sounds a little beside the well, towards whoever is hit.
    private Vector3 Bang(Vector3 towards)
    {
        Vector3 well = life.Laid!.Middle, way = (towards - well) with { Y = 0 };
        return well + (way.LengthSquared() > .01f ? Vector3.Normalize(way) * MathF.Min(1.7f, way.Length()) : default) + Vector3.UnitY * 1.5f;
    }

    private bool Lies(Shot shot) => !shot.IsOver && shot.Hit is ActorId who && !IsUp(who);

    private void GetUp(double moment)
    {
        foreach (Shot shot in shots.Where(one => Lies(one) && one.Up <= moment).ToArray()) Harm.Heal(shot.Hit!.Value, double.MaxValue, "rest");
    }

    /// <summary>The player helps up whoever lies there, who then needs no more rest. Null when they don't lie there from a shot.</summary>
    internal Shot? HelpUp(ActorId who)
    {
        if (shots.FindLast(one => one.Hit == who && Lies(one)) is not Shot shot) return null;
        Harm.Heal(who, double.MaxValue, "help");
        return shot;
    }

    // What reaches them.

    /// <summary>Whether anybody could still take in something of a shot.</summary>
    private bool IsAfoot => NextUp is not null || shots.Count > 0 && Seconds(life.Clock.Now - shots[^1].At) < Dawns;

    /// <summary>One step of play with the player near. While nothing is going on it costs nothing.</summary>
    internal void Step()
    {
        if (!bodily) return;
        if (TakesIn && IsAfoot)
        {
            Notices.Step(Seconds(life.Clock.Now));
            Take();
        }
        for (int i = errands.Count - 1; i >= 0; i--)
            if (i < errands.Count && !errands[i].IsDone && IsThere(errands[i])) Arrives(errands[i], life.Clock.Now);
    }

    private void Take()
    {
        foreach (Change change in Notices.Changes)
            if (change.Learned is Learned learned && Find(change.Watcher) is ActorId who) Reaches(who, learned, change.At * TownLife.Pace);
    }

    private void Learns(ActorId who, Account account, How how, double at) => Reaches(who, Knows.Learns(life.NameOf(who), account, how, Seconds(at)), at);

    /// <summary>Somebody has learned something, and does something about it.</summary>
    internal void Reaches(ActorId who, Learned learned, double at)
    {
        Learnt?.Invoke(who, learned, at);
        life.Feelings.Feelings.Learns(life.NameOf(who), learned.Account.Matter, at);
        if (!IsUp(who)) return;
        Responses.Learns(who, learned, at);
        // What was told comes up again by itself.
        if (learned.Own) life.Talk.Talk.Learns(life.NameOf(who), at);
        // The notice says what the guard knows by now.
        if (life.Talk.Hangs && who == Guard) life.Talk.Posts(who, learned.Account.Matter);
    }

    /// <summary>While the player is away, whoever is in the open sees who lies there. It is asked when they go somewhere else with a new part of the day.</summary>
    internal void LookAround()
    {
        if (bodily || !TakesIn) return;
        foreach (Shot shot in shots.Where(Lies).ToArray())
            foreach (ActorId who in life.People) if (IsUp(who) && Sights(who, shot.Where.Feet)) Learns(who, Lying(shot), How.Saw, life.Clock.Now);
    }

    /// <summary>While the player is away, whoever has another place is at it at once, unless they are on the way there for something. Near the player their legs say so.</summary>
    internal void StandAnew()
    {
        if (bodily) return;
        foreach (ActorId who in life.People) life.Talk.Stands(who, there: !errands.Exists(one => one.Who == who && !one.IsDone));
    }

    private Account Lying(Shot shot) => new(shot.Matter, $"{life.NameOf(shot.Hit!.Value)} lay there, hurt") { At = Seconds(life.Clock.Now), Happening = shot.Number, Who = life.NameOf(shot.Hit.Value), Where = shot.Where };

    // Who is on the way, and what comes of it that they are there.

    private void Begins(Responded responded, Vector3 from)
    {
        errands.RemoveAll(one => one.Who == responded.Who && one.Matter == responded.Matter);
        if (SetOut.Of(responded.Who, responded.At)?.What != responded.Matter) return;
        Errand errand = new(responded.Who, responded.Matter, responded.Response!, PlaceOf(responded.Who).Feet) { From = from };
        if (!bodily) errand.At = responded.At + Takes(errand.From, errand.To);
        errands.Add(errand);
    }

    /// <summary>How long somebody runs from one point to another by the rule, in hours.</summary>
    private static double Takes(Vector3 from, Vector3 to) => Vector3.Distance(from, to) * Winds / Runs * TownLife.Pace;

    /// <summary>The guard says at the well what he knows, and to whoever was hit.</summary>
    private void HasSeenToIt(ActorId guard, string matter)
    {
        life.Talk.Posts(guard, matter);
        if (TakesIn && shots.Find(one => one.Matter == matter)?.Hit is ActorId hit && hit != guard) life.Talk.Talk.Tell(life.NameOf(guard), life.NameOf(hit), life.Clock.Now, matter);
    }

    /// <summary>Whether somebody on their own legs is where they wanted to be, or has met the guard on the way there.</summary>
    private bool IsThere(Errand errand)
    {
        Vector3 feet = FeetOf(errand.Who);
        return Vector3.Distance(feet, errand.To) <= There || errand.Does == Fetches && Guard is ActorId guard && CanSpeak(errand.Who, guard);
    }

    private bool CanSpeak(ActorId who, ActorId to) =>
        Vector3.Distance(FeetOf(who), FeetOf(to)) <= Speaks && !barriers.Stops(Reaching.Look, Eyes(FeetOf(who)), Eyes(FeetOf(to)));

    private void Arrive(double moment)
    {
        while (errands.Where(one => !one.IsDone && one.At <= moment).OrderBy(one => one.At).ThenBy(one => one.Who).FirstOrDefault() is Errand next) Arrives(next, moment);
    }

    private void Arrives(Errand errand, double at)
    {
        errand.IsDone = true;
        Shot? shot = shots.Find(one => one.Matter == errand.Matter);
        switch (errand.Does)
        {
            case Fetches:
                // Whoever finds nobody at the post goes on with their day.
                if (TakesIn && Guard is ActorId guard && (bodily ? CanSpeak(errand.Who, guard) : SetOut.Of(guard, at)?.What != errand.Matter))
                    life.Talk.Talk.Tell(life.NameOf(errand.Who), life.NameOf(guard), at, errand.Matter);
                SetOut.End(errand.Who, errand.Matter);
                break;
            case Helps:
                if (shot is not null) shot.Up = Math.Min(shot.Up, at + HelpedFor);
                break;
            case Looks or Comes:
                // Near the player their eyes tell them.
                if (!bodily && TakesIn && shot is not null && Lies(shot) && Sights(errand.Who, shot.Where.Feet)) Learns(errand.Who, Lying(shot), How.Saw, at);
                break;
        }
        StandAnew();
    }

    /// <summary>The player is near from now on. Whoever is on the way goes on from where they are by then.</summary>
    /// <param name="goesOn">Whether they were near already when the game was saved, and nobody has missed anything.</param>
    internal void Come(bool goesOn = false)
    {
        if (bodily) return;
        bodily = true;
        if (!goesOn) Notices.Passes(Seconds(life.Clock.Now));
    }

    /// <summary>What a save needs. Nothing changes by it.</summary>
    internal AnswersSave Save()
    {
        double now = life.Clock.Now;
        return new([.. shots.Select(one => one with { })], [.. errands.Select(Saved)], SetOut.Read(), Knows.Read(Seconds(now)), Notices.Read(), Responses.Read(now), life.Talk.Talk.Read(), life.Talk.CameTo, life.Talk.Hangs, life.Feelings.Feelings.Read(now), life.Asking.Conversations.Read());

        ErrandSave Saved(Errand one)
        {
            // On their own legs it depends on where those are.
            Vector3 from = one.At is null && !one.IsDone ? FeetOf(one.Who) : one.From;
            return new(one.Who, one.Matter, one.Does, one.To, from, one.At ?? (one.IsDone ? null : now + Takes(from, one.To)), one.IsDone);
        }
    }

    /// <summary>What they know and do goes on from a save. Say it before anybody is asked where they would be.</summary>
    internal void GoOn(AnswersSave saved)
    {
        shots.AddRange(saved.Shots);
        errands.AddRange(saved.Errands.Select(one => new Errand(one.Who, one.Matter, one.Does, one.To) { From = one.From, At = one.At, IsDone = one.IsDone }));
        SetOut.Restore(saved.SetOut);
        Knows.Restore(saved.Knows);
        Notices.Restore(saved.Notices);
        Responses.Restore(saved.Responses);
        life.Feelings.Feelings.Restore(saved.Feels ?? [], life.Clock.Now);
        life.Asking.Conversations.Restore(saved.Said ?? []);
        life.Talk.GoOn(saved);
    }

    /// <summary>The player has left, or hours pass. Whoever is on the way takes as long as is left of it.</summary>
    internal void GoAway()
    {
        if (!bodily) return;
        Notices.Passes(Seconds(life.Clock.Now));
        Take();
        foreach (Errand one in errands) if (!one.IsDone) (one.From, one.At) = (FeetOf(one.Who), life.Clock.Now + Takes(FeetOf(one.Who), one.To));
        bodily = false;
        life.Folk.GoAway();
        StandAnew();
    }

    /// <summary>Whether they go on their own legs, because the player is near and no hours pass.</summary>
    internal bool IsBodily => bodily;

    /// <summary>Where somebody is seen first when the player comes, if that isn't their place: where they lie, or on their way.</summary>
    internal Spot? SeenFirst(ActorId who)
    {
        if (shots.Find(one => one.Hit == who && Lies(one)) is Shot shot) return shot.Where;
        if (errands.Find(one => one.Who == who && !one.IsDone && one.At is not null) is not Errand errand) return null;
        Vector3 point = errand.PointAt(life.Clock.Now);
        errand.At = null;
        return Vector3.Distance(point, errand.To) < There ? null : new Spot(life.Laid!.Name, point, Facing.Yaw(errand.To - errand.From));
    }

    /// <summary>They live somewhere else from now on, and nothing has happened there.</summary>
    internal void MoveOut()
    {
        bodily = false;
        foreach (Shot shot in shots.Where(Lies).ToArray()) Harm.Heal(shot.Hit!.Value, double.MaxValue, "rest");
        foreach (ActorId who in life.People) Forget(who);
        shots.Clear();
        errands.Clear();
        life.Talk.MoveOut();
        life.Feelings.MoveOut();
        life.Asking.Conversations.Forget("player");
        knowsGuard = false;
    }

    /// <summary>Somebody does nothing more about what has happened here, and has noticed nothing of it.</summary>
    internal void Forget(ActorId who)
    {
        SetOut.EndAll(who);
        Responses.EndAll(who);
        Notices.Forget(life.NameOf(who));
    }

    // Where they are.

    // Near the player it is asked in every step, so that way stands by itself and makes nothing new.
    private Vector3 FeetOf(ActorId who) => bodily ? life.Roster.StandingOf(who).Feet : FeetByRule(who);
    private Vector3 FeetByRule(ActorId who) => shots.Find(one => one.Hit == who && Lies(one))?.Where.Feet ?? errands.Find(one => one.Who == who)?.PointAt(life.Clock.Now) ?? PlaceOf(who).Feet;

    /// <summary>The same for somebody who has just set out for a matter, and stands where they were before.</summary>
    private Vector3 FeetOf(ActorId who, string matter) =>
        bodily || errands.Exists(one => one.Who == who) || SetOut.Of(who, life.Clock.Now)?.What != matter ? FeetOf(who) : SeatOf(who).Feet;

    /// <summary>The place that somebody is at or on the way to, whether or not anybody has looked at the town up close.</summary>
    private Spot PlaceOf(ActorId who) => SetOut.Of(who, life.Clock.Now)?.Stay.Where?.Spot ?? SeatOf(who);

    /// <summary>The place that somebody has in the town. Whoever has set out for a point of their own keeps it.</summary>
    internal Spot SeatOf(ActorId who)
    {
        LaidTown laid = life.Laid!;
        if (life.Town!.Of(who) is not Seat seat) return new(laid.Name, laid.Middle);
        if (bodily && life.Town.SpotOf(who) is Spot spot) return spot;
        TownSpot[] all = [.. laid.SpotsIn(seat.Building).Where(one => one.For == seat.For)];
        return seat.Index < all.Length ? all[seat.Index].At : new(laid.Name, laid.Middle);
    }

    private bool IsOutside(ActorId who) => errands.Exists(one => one.Who == who && !one.IsDone) || SetOut.Of(who, life.Clock.Now)?.Stay.Where is not null || life.Town!.Of(who) is not Seat seat || life.Laid!.SpotsIn(seat.Building).First(one => one.For == seat.For).Cover != Cover.Indoors;

    /// <summary>Whether somebody sees by the rule what is at a point: they are up and about in the open, and no house stands in between.</summary>
    private bool Sights(ActorId who, Vector3 at) => !Sleeps(who) && IsOutside(who) && Vector3.Distance(FeetOf(who), at) <= Farthest && IsOpen(FeetOf(who), at);

    private bool IsOpen(Vector3 from, Vector3 to)
    {
        Vector2 a = new(from.X, from.Z), b = new(to.X, to.Z);
        foreach (Site site in life.Town!.Plan!.Sites)
            for (int i = 0; i < site.Outline.Count; i++)
                if (Cross(a, b, site.Outline[i], site.Outline[(i + 1) % site.Outline.Count])) return false;
        return true;

        static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => Side(a, b, c) != Side(a, b, d) && Side(c, d, a) != Side(c, d, b);
        static bool Side(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X) > 0;
    }

    internal bool Sleeps(ActorId who) => TownDay.At(life.Clock.Now).Part == DayPart.Night && !HasSetOut(who);

    /// <summary>A spot beside whoever lies there, or beside the well when they know of nobody. Each has a side of their own, so that no two want the same, and nobody has the one at the feet.</summary>
    private Spot Beside(Concern one)
    {
        Spot where = Where(one);
        float among = (IndexOf(one.Who) is var its && its < TownLife.Names.Count ? its : its - TownLife.Names.Count + .5f) / TownLife.Names.Count;
        if (Hurt(one) is null)
        {
            Vector3 way = Facing.Forward(LaidTown.Turned(0, 360 * among));
            return new(where.Place, where.Feet + way * 3, Facing.Yaw(-way));
        }
        // They lie with the head where they looked, and it is their middle that the others stand about.
        Vector3 side = Facing.Forward(LaidTown.Turned(where.Yaw, 300 * among - 140));
        return new(where.Place, where.Feet + Facing.Forward(where.Yaw) * Halfway + side * 1.3f, Facing.Yaw(-side));
    }

    /// <summary>How far the middle of whoever lies there is from their feet, in metres.</summary>
    private const float Halfway = .7f;

    /// <summary>Where the first of those stands who help: at the feet of whoever lies there with the head where they looked, for from there one pulls somebody up.</summary>
    internal static Spot AtTheFeet(in Spot lies)
    {
        (Vector3 feet, float yaw) = Raising.Pulls(lies.Feet, lies.Yaw + MathF.PI);
        return new(lies.Place, feet, yaw);
    }

    /// <summary>Whether that spot is at the feet of somebody who lies there.</summary>
    internal bool StandsAtTheFeet(in Spot spot)
    {
        foreach (Shot shot in shots) if (Lies(shot) && Vector3.Distance(AtTheFeet(shot.Where).Feet, spot.Feet) < .01f) return true;
        return false;
    }

    private static Spot Where(Concern one) => one.Learned.Account.Where!.Value;

    // Who they are.

    private static string? Hurt(Concern one) => one.Learned.Account.Who;
    private bool StillDown(Concern one)
    {
        string matter = one.Learned.Account.Matter;
        for (int i = shots.Count - 1; i >= 0; i--)
            if (shots[i].Matter == matter) return Lies(shots[i]);
        return false;
    }
    private bool IsGuard(Concern one) => Guard == one.Who;
    private bool IsPast(Concern one) => one.At - one.Learned.Account.At * TownLife.Pace > (IsGuard(one) ? StillThere : Fresh);
    internal double BoldnessOf(ActorId who) => Bold(who);
    private double Bold(ActorId who) => life.Folk.BoldnessOf(who) ?? bold[IndexOf(who)];
    private int IndexOf(ActorId who)
    {
        for (int i = 0; i < life.People.Count; i++) if (life.People[i] == who) return i;
        throw new ArgumentException($"{who} doesn't live here.", nameof(who));
    }

    internal ActorId? Find(string name)
    {
        // By number, for the page of a shop asks this way at every frame.
        IReadOnlyList<ActorId> all = life.People;
        for (int i = 0; i < all.Count; i++) if (life.NameOf(all[i]) == name) return all[i];
        return null;
    }

    private IReadOnlyList<Choice> AtHome(ActorId who) => day.HomeOf(who) is int home ? [new(Good.HomeSeat, home), new(Good.Bed, home), new(Good.Stand)] : [new(Good.Seat), new(Good.Stand)];

    // What Worlds asks of how they take things.

    // A guard waits for somebody to say what it was, and goes by himself if nobody comes.
    (double Least, double Most) IResponseRules.Fright(ActorId who, Learned learned)
    {
        (double least, double most) = learned.How switch
        {
            How.Told => (.5, 1.5),
            How.Saw => (1, 3),
            _ when Guard == who => (20, 30),
            _ => Sleeps(who) ? (6, 12) : (2, 5),
        };
        return (least * TownLife.Pace, most * TownLife.Pace);
    }

    Learned? IResponseRules.Knows(ActorId who, string matter, double at) => Knows.GoesBy(life.NameOf(who), matter, Seconds(at)).Goes;

    /// <summary>Those who have seen it stand about the same spot, and see one another. It goes by what they know, so that it is the same near and far.</summary>
    bool IResponseRules.Sees(ActorId who, Responded other, double at) => other.By.How == How.Saw && ((IResponseRules)this).Knows(who, other.Matter, at)?.How == How.Saw;

    /// <summary>A bang was all that they knew of, and now somebody lies there. A guard goes on to them, and whoever runs for him runs on.</summary>
    bool IResponseRules.Again(ActorId who, Learned learned, Responded was) => learned.Account.Who is not null && was.By.Account.Who is null && was.Response is not Fetches;
    double IResponseRules.Lasts(string matter) => Counts;

    // What Worlds asks of what they remember. Its time is in seconds of play, as their senses go by those.

    internal static double Seconds(double at) => at / TownLife.Pace;
    double IKnowingRules.Lasts(string holder, Learned learned) => Seconds(14 * TownDay.Hours);
    /// <summary>Nobody doubts somebody who comes running.</summary>
    Sure IKnowingRules.Trusts(string holder, string from, Account account, How how) => account.Sure;
    string IKnowingRules.Say(Account account) => $"{account.Matter}: {account.What}{(account.By is null ? "" : $", by {account.By}")}";
    internal static bool IsOfShot(Account account) => account.Matter.StartsWith("shot ", StringComparison.Ordinal);
    string IKnowingRules.Time(double at) => TownLife.Says(at * TownLife.Pace + 1e-6);

    // What Worlds asks of what they see and hear.

    void INoticingRules.Watchers(List<Watcher> watchers)
    {
        for (int i = 0; i < life.People.Count; i++)
        {
            ActorId who = life.People[i];
            if (!IsUp(who) || life.Roster.PresenceOf(who) == Presence.Away) continue;
            Standing one = life.Roster.StandingOf(who);
            watchers.Add(new(life.NameOf(who), new(Eyes(one.Feet), Head(who, one))) { Looks = !(Sleeps(who) && life.IsAtPlace(who)), Keen = LooksAbout(who) });
        }
    }

    private bool LooksAbout(ActorId who) => HasSetOut(who) && life.IsAtPlace(who);

    /// <summary>Which way somebody looks: just after a bang to where it came from, all about them once they have come to see what it was, and otherwise ahead.</summary>
    private Vector3 Head(ActorId who, in Standing one)
    {
        double now = Seconds(life.Clock.Now);
        Vector3 way = shots.Count == 0 ? default : (shots[^1].Where.Feet - one.Feet) with { Y = 0 };
        if (way.LengthSquared() > .01f && now - Seconds(shots[^1].At) < Dawns) return Vector3.Normalize(way);
        return LooksAbout(who) ? Facing.Forward((float)(now * LooksRound % MathF.Tau)) : Facing.Forward(one.Yaw);
    }

    void INoticingRules.Subjects(List<Subject> subjects)
    {
        float light = TownDay.At(life.Clock.Now).Part == DayPart.Night ? .1f : 1;
        foreach (Shot shot in shots)
            if (Lies(shot)) subjects.Add(new(new(life.NameOf(shot.Hit!.Value), ThingKind.Someone, life.Roster.StandingOf(shot.Hit.Value).Feet, TownLife.Lying)) { Light = light });
        if (fires is ActorId who && life.Roster.StandingOf(who) is var one) subjects.Add(new(new(life.NameOf(who), ThingKind.Someone, one.Feet, one.Body)) { Light = light });
    }

    /// <summary>The torches and lanterns that shine here. While there are none, everybody is as light as the hour makes them.</summary>
    ReadOnlyMemory<LightDescriptor> INoticingRules.Lights
    {
        get
        {
            flames.Clear();
            life.Trade.Gear.Flames(flames);
            if (shine.Length < flames.Count) shine = new LightDescriptor[flames.Count * 2];
            for (int i = 0; i < flames.Count; i++) shine[i] = Flames.ToSeeBy(flames[i]);
            return shine.AsMemory(0, flames.Count);
        }
    }

    /// <summary>A flame makes somebody lighter than the night does, and never darker than the day.</summary>
    float INoticingRules.Lit(in Subject subject, float luminance) => MathF.Max(subject.Light, Influencing.Lit(luminance));

    bool INoticingRules.Minds(in Watcher watcher, in Subject subject) => true;

    Account INoticingRules.Knows(in Watcher watcher, in Subject subject, double at)
    {
        string id = subject.Thing.Id;
        return shots.FindLast(one => Lies(one) && life.NameOf(one.Hit!.Value) == id) is Shot shot ? Lying(shot) with { At = at } : new(id, "stands there") { At = at, Where = SpotOf(subject.Thing) };
    }

    /// <summary>Whoever fired is known by those who stand near enough to tell.</summary>
    Account INoticingRules.Saw(in Watcher watcher, in Subject subject, Account act, bool known) =>
        act.By is null || Vector3.Distance(watcher.From.Eyes, subject.Thing.Middle) * (subject.Light < .5f ? 4 : 1) <= 30 ? act : act with { By = null };

    public Spot? SpotOf(in Thing thing) => new Spot(life.Laid!.Name, thing.Feet);

    // They know at once what a bang is.
    Taking INoticingRules.By(string watcher) => new() { Warns = 0 };

    private static Vector3 Eyes(Vector3 feet) => feet + Vector3.UnitY * 1.6f;

    // What Worlds asks of how they are hurt.

    /// <summary>What somebody has who is made: all their health, or none while they lie there.</summary>
    internal void Give(ActorId who, Actor actor)
    {
        StatsComponent numbers = new();
        Stat most = new(10);
        numbers.AddStat(full, most);
        numbers.AddTrack(health, new Track(most));
        if (life.Ledger.FateIfKnown(who) == Fate.Down) numbers.GetTrack(health).SetCurrent(0);
        actor.Add(numbers);
    }

    TrackId IHarmRules.Health => health;

    /// <summary>Nobody who lives in a town dies by chance. A deer does.</summary>
    bool IHarmRules.Protects(ActorId who, ActorOrigin origin) => !Countryside.IsDeer(origin);
    Fate IHarmRules.WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => life.Trade.Country.IsDeer(who) ? Fate.Dead : Fate.Down;

    void IHarmRules.FateChanged(in FateChange change, Actor actor)
    {
        ActorId who = change.Who;
        if (life.Trade.Country.IsDeer(who))
        {
            // Nobody in the town has anything to do with that.
            if (change.Is == Fate.Dead) life.Trade.Country.Died(who);
            return;
        }
        if (change.Is == Fate.Down)
        {
            SetOut.EndAll(who);
            Responses.EndAll(who);
        }
        else
        {
            life.Happened.Add(new Happening(0, life.Clock.Now, "up") { Who = life.NameOf(who), Why = $"{life.NameOf(who)} gets up again." });
            // Nobody has to see to them any more.
            foreach (Shot shot in shots)
            {
                if (shot.Hit != who || shot.IsOver) continue;
                if (bodily) life.GetsUp(who, Responses.To(shot.Matter, life.Clock.Now).Where(one => one.Response == Helps && SetOut.Of(one.Who, life.Clock.Now)?.What == shot.Matter).Select(one => one.Who));
                shot.IsOver = true;
                foreach (Responded one in Responses.To(shot.Matter, life.Clock.Now).Where(one => one.Response == Helps).ToArray()) SetOut.End(one.Who, shot.Matter);
                foreach (SetOutEntry entry in SetOut.Read().Where(one => one.What == shot.Matter && one.Stay.Does.StartsWith("sees to ", StringComparison.Ordinal) && one.Stay.Does != SeesToIt).ToArray()) SetOut.End(entry.Who, shot.Matter);
            }
        }
        life.Settle([who]);
        StandAnew();
    }

    // What the player and whoever works on it are told.

    /// <summary>What can be seen of somebody that isn't their day, or null.</summary>
    internal string? Shows(string name) =>
        Find(name) is not ActorId who ? null : !IsUp(who) ? "lies on the ground" : SetOut.Of(who, life.Clock.Now) is not SetOutEntry set ? null : life.IsAtPlace(who) ? set.Stay.Does is var does && does == Home ? null : does : life.IsHeldUp(who) ? "wants to get past you" : "runs";

    /// <summary>What everybody has done about the last shot, a line for each.</summary>
    internal IEnumerable<string> Tells() => shots.Count == 0 ? [] :
        Responses.To(shots[^1].Matter, life.Clock.Now).Select(one => $"{TownLife.Says(one.At)} {life.NameOf(one.Who)}: {one.Response ?? "nothing"}, having {(one.By.How switch { How.Told => $"been told by {one.By.From}", How.Read => "read", How.Saw => "seen", _ => "heard" })}: {one.By.Account.What}");

    /// <summary>What somebody knows, for a developer who asks about them. Its time is another than the roster's.</summary>
    internal IExplains WhatTheyKnow => field ??= new Explains(of =>
    {
        if (of.Who == life.Player) return;
        foreach (string line in Knows.Tell(life.NameOf(of.Who), Seconds(of.Now))) of.Add(About.Knows, line);
    });

    /// <summary>All of it, to the last digit.</summary>
    internal string Everything() => shots.Count == 0 ? "" : $"{string.Join(' ', shots)} {string.Join(' ', Responses.Read(life.Clock.Now).Deciding)} {string.Join(' ', Tells())} {string.Join(' ', errands.Select(one => $"{one.Who} {one.Does} {one.At:R}"))} {string.Join(' ', life.Talk.Talk.Read().Next)} {string.Join(' ', life.Talk.Went())}";
}
