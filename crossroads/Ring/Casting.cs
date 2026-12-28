using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Wound = RustyWorlds.Actors.Blow;

namespace Crossroads.Ring;

/// <summary>What one of the two spells is now. Yours and the mage's are the same.</summary>
/// <param name="Warning">How long it takes until it leaves the hand, in seconds.</param>
/// <param name="Recovery">And after that.</param>
/// <param name="Flies">How fast it goes, in metres a second.</param>
/// <param name="Bursts">How far it bursts where it ends, in metres. At 0 it only strikes whom it meets.</param>
/// <param name="Takes">What share of your health it takes, which is only there for the pause that you get after it.</param>
/// <param name="Holds">For how long it can be held ready, in seconds.</param>
internal readonly record struct SpellValues(float Warning, float Recovery, float Flies, float Bursts, float Takes, float Holds);

/// <summary>
/// The spells in the ring. They are Worlds' casts, and Worlds' <see cref="Strikes"/> has them, which needs people in a roster. So everybody in the ring has a place in a
/// small one, and stands there where he stands in the ring. Nobody's blows go through it. They stay the ring's own.
/// </summary>
internal sealed class Casting : IActorMaker<Casting.Nothing, Casting.Nothing>, IRosterRules, IHarmRules, IStrikeRules, IBlastRules
{
    internal sealed record Nothing;

    /// <summary>The bolt is quick and strikes whom it meets. The fireball takes long and bursts.</summary>
    internal const string Bolt = "bolt", Fireball = "fireball";
    internal static readonly string[] Spells = [Bolt, Fireball];

    /// <summary>From how much of a fireball on somebody staggers.</summary>
    private const float StaggersFrom = .35f;

    /// <summary>No spell goes further than that, in metres.</summary>
    private const float Furthest = 40;
    private const string Room = "ring";
    private static readonly TrackId Life = TrackId.Parse("life");

    private readonly RingFight fight;
    private readonly Roster roster;
    private readonly Harm harm;
    private readonly Strikes strikes;
    private readonly ActorId you;
    private readonly Dictionary<Fighter, ActorId> all = [];
    private readonly List<Fighter> gone = [];
    private readonly List<Flash> flashes = [];
    private double now;
    private float reached;

    // Which way the last thing went that met somebody.
    private Vector3 way;

    internal Casting(RingFight fight, Barriers barriers)
    {
        this.fight = fight;
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        Ledger<Nothing, Nothing> ledger = new(this);
        roster = new Roster(store, ledger, this);
        harm = new Harm(ledger, roster, this);
        strikes = new Strikes(ledger, roster, harm, barriers, this);
        _ = new Blasts(strikes, this);
        you = Joins("you", fight.You, new());
    }

    /// <summary>How many of the mage's spells were broken, and how many of yours.</summary>
    internal int Broken { get; private set; }
    internal int YoursBroken { get; private set; }

    /// <summary>What you are at with a spell. Your blows and your guard are not here.</summary>
    internal Doing Yours => DoingOf(you);

    /// <summary>Whether you are at a spell, or hold one ready, so that your hands are taken.</summary>
    internal bool Busy => Yours.IsUnderWay || Yours.Is == DoingIs.Recovery || Yours.Ready is not null;

    /// <summary>For how long there is something to be seen where a spell ended, in seconds.</summary>
    internal const double Seen = .9;

    /// <summary>Where spells have ended a moment ago, and how much of that is over.</summary>
    internal List<Flash> Flashes => flashes;
    internal float Over(in Flash flash) => (float)((now - flash.Since) / Seen);

    /// <summary>What flies.</summary>
    internal ReadOnlySpan<RustyWorlds.Actors.Shot> Flying => strikes.Shots;
    internal bool YoursFlies
    {
        get
        {
            foreach (ref readonly RustyWorlds.Actors.Shot shot in strikes.Shots) if (shot.By == you) return true;
            return false;
        }
    }

    private Doing DoingOf(ActorId who) => roster.TryGet(who, out Actor? actor) ? actor.Get<Doing>() : throw new InvalidOperationException($"{who} isn't in the ring.");

    private ActorId Joins(string kind, Vector3 feet, Doing? doing)
    {
        ActorId who = roster.Make(ActorOrigin.Made(kind), new Spot(Room, feet));
        roster.Step(roster.Now);
        // Only whoever casts has something to do here. The others would be moved on twice.
        if (doing is not null && roster.TryGet(who, out Actor? actor)) actor.Add(doing);
        return who;
    }

    /// <summary>One piece of a step. Everybody stands here where he stands in the ring.</summary>
    /// <param name="looks">Which way you look, and so where your spell goes when it leaves.</param>
    internal void Step(float seconds, Vector3 looks)
    {
        foreach ((Fighter foe, _) in all) if (!fight.Foes.Contains(foe)) gone.Add(foe);
        foreach (Fighter foe in gone)
        {
            roster.Remove(all[foe], "has left the ring");
            all.Remove(foe);
        }
        gone.Clear();
        foreach (Fighter foe in fight.Foes)
        {
            if (!all.TryGetValue(foe, out ActorId who)) all[foe] = who = Joins(foe.Kind.Name, foe.Feet, foe.Kind.Casts ? foe.Doing : null);
            roster.Walk(who, foe.Feet, foe.Yaw);
        }
        now += seconds;
        while (flashes.Count > 0 && now - flashes[0].Since > Seen) flashes.RemoveAt(0);
        roster.Walk(you, fight.You, Facing.Yaw(fight.Looks));
        strikes.Aim(you, looks);
        strikes.Step(seconds);
    }

    // The mage.

    /// <summary>He begins a spell at you.</summary>
    /// <param name="mage">Who.</param>
    /// <param name="spell">Which.</param>
    internal bool Begins(Fighter mage, string spell) => strikes.Begin(all[mage], spell, at: you) && mage.Doing.IsUnderWay;

    /// <summary>In how long the spell that he is at would reach you, in seconds, or null.</summary>
    internal float? HurtsIn(Fighter mage) => mage.Doing is { IsUnderWay: true, Attack: Attack attack } doing ? MathF.Max(0, attack.WindUp - doing.Into) + Vector3.Distance(mage.Middle, fight.YourMiddle) / attack.Speed : null;

    /// <summary>In how long one of his that he would begin now would reach you.</summary>
    internal float WouldHurtIn(Fighter mage, string spell) => fight.Values.SpellOf(spell).Warning * Longer(mage) + Vector3.Distance(mage.Middle, fight.YourMiddle) / fight.Values.SpellOf(spell).Flies;

    /// <summary>Those of his that fly at you.</summary>
    internal void Adds(List<Coming> coming)
    {
        foreach (ref readonly RustyWorlds.Actors.Shot shot in strikes.Shots)
            if (shot.By != you && Of(shot.By) is Fighter by && Vector3.Dot(fight.YourMiddle - shot.At, shot.Way) is var far && far > -RingFight.Body.Radius) coming.Add(new(by.Threat, MathF.Max(0, far) / shot.Attack.Speed, IsShot: true));
    }

    /// <summary>A hit has brought him down. For whoever is in a ledger that goes by his health.</summary>
    internal void Falls(Fighter mage) => harm.Hurt(all[mage], Wound.Everything("a blow"));

    /// <summary>He gets up again.</summary>
    internal void GetsUp(Fighter mage) => harm.Heal(all[mage], 1, "rest");

    internal void Breaks(Fighter mage)
    {
        Broken++;
        fight.Tell("loses his spell", mage);
    }

    /// <summary>Behind you the warning is longer, as it is for a blow.</summary>
    private float Longer(Fighter mage) => fight.Unseen(mage) ? fight.Values.Pressure.FromBehind : 1;

    // You.

    /// <summary>You begin a spell. Returns why you can't, or null.</summary>
    /// <param name="spell">Which.</param>
    /// <param name="looks">Which way it goes. It follows your eyes until it leaves.</param>
    /// <param name="holds">Whether you hold it ready until you let go.</param>
    internal string? Cast(string spell, Vector3 looks, bool holds = false)
    {
        if (WhyNot(null) is string why) return why;
        Readies = holds;
        strikes.Begin(you, spell, looks, holds: holds);
        return null;
    }

    /// <summary>Why you can't cast just now, or null.</summary>
    /// <param name="spell">One that you may let go if you hold it ready, or null.</param>
    internal string? WhyNot(string? spell) => spell is not null && Yours.Ready?.Name == spell ? null : fight.Yours.Strikes ? "You are still at your blow." : fight.Yours.Height > 0 ? "Your guard is up." : Yours.Is is DoingIs.Stagger ? "You stagger." : Busy ? "You are still at your last spell." : null;

    /// <summary>Whether the spell that you began last is one to hold ready, and not to throw.</summary>
    internal bool Readies { get; private set; }

    /// <summary>You let go of what you hold ready, or put it away.</summary>
    internal bool LetsGo() => strikes.LetsGo(you);
    internal bool PutsAway() => strikes.PutsAway(you);

    /// <summary>A blow or a shot has met you. A heavy one makes you lose your spell, and a light one doesn't.</summary>
    internal void YouAreStruck(bool heavy)
    {
        if (!heavy || !Yours.IsUnderWay && Yours.Ready is null) return;
        Yours.Takes(HitDoes.Stagger, default, new ReelValues { Staggers = Fighter.Staggered });
        YoursBroken++;
        fight.Happened.Add(new("you lose your spell", 0));
    }

    // Whoever a spell has reached.

    private Fighter? Of(ActorId who)
    {
        foreach ((Fighter foe, ActorId his) in all) if (his == who) return foe;
        return null;
    }

    public void Hurt(ActorId who, Actor actor, in Wound blow, double lost)
    {
        if (blow.By is not ActorId by || blow.Cause is not (Bolt or Fireball)) return;
        bool heavy = blow.Cause == Fireball && reached >= StaggersFrom;
        Fighter? caster = Of(by);
        if (who == you)
        {
            if (caster is null) return;
            fight.SpellHits(caster, fight.Values.SpellOf(blow.Cause).Takes * reached, way);
            YouAreStruck(heavy);
        }
        else if (Of(who) is Fighter met) fight.SpellMeets(caster, met, way, heavy);
    }

    // What Worlds asks.

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        SpellValues spell = fight.Values.SpellOf(deed);
        Fighter? mage = Of(who);
        return new(deed, Furthest, spell.Warning * (mage is null ? 1 : Longer(mage)), spell.Recovery)
        {
            // Yours comes from beside your eyes, and his from his hand.
            Speed = spell.Flies, Starts = mage is null ? .85f : .65f, Girth = .08f, As = Reaching.Spell,
            Cast = new(CastTo.Line)
            {
                Harms = true, FlinchBreaks = mage?.Values.FlinchStops ?? false, Slows = spell.Bursts > 0, Holds = mage is null ? spell.Holds : 0,
                Bursts = spell.Bursts > 0 ? new(new Attack(deed, spell.Bursts, 0, 0) { As = Reaching.Spell }) : null,
            },
        };
    }

    public Wound? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        if ((who == you ? fight.You : Of(who)?.Feet) is not Vector3 from)
        {
            why = "whoever cast it has left";
            return null;
        }
        Vector3 to = (roster.StandingOf(met).Feet - from) with { Y = 0 };
        (reached, way) = (1, to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : Vector3.UnitY);
        return new Wound(1, attack.Name, who);
    }

    public bool Spares(ActorId who, ActorId met) => false;

    public void Ended(in ShotEnd end)
    {
        if (end.Shot.Attack.Cast?.Bursts is null && end.On is EndedOn.Somebody or EndedOn.Wall or EndedOn.Breakable) flashes.Add(new(end.Shot.At, .8f, now, Cold: true));
        if (end is { On: EndedOn.Somebody } || end.Shot.Attack.Cast?.Bursts is not null) return;
        Missed(end.Shot.By);
    }

    private void Missed(ActorId by)
    {
        if (by == you) fight.Happened.Add(new("your spell misses", 0));
        else if (Of(by) is Fighter mage) fight.SpellMisses(mage);
    }

    // The wound that has just been made is the only one that there is, so what it was and which way it went is kept beside it.
    Wound? IBlastRules.BlowOf(in Burst blast, ActorId met, float share, out string? why)
    {
        why = null;
        Vector3 to = (roster.StandingOf(met).Middle - blast.At) with { Y = 0 };
        (reached, way) = (share, to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : Vector3.UnitY);
        return new Wound(1, blast.Of.Name, blast.By);
    }

    /// <summary>The ring has no health that you could take from yourself, so your own fire goes past you, and his past him.</summary>
    bool IBlastRules.Spares(in Burst blast, ActorId met) => blast.By == met;

    void IBlastRules.WentOff(in Burst blast, ReadOnlySpan<BurstMet> met)
    {
        flashes.Add(new(blast.At, blast.Of.With.Reach, now));
        if (blast.By is not ActorId by) return;
        foreach (ref readonly BurstMet one in met) if (one is { Share: > 0, Spared: false, Who: ActorId who } && (by == you || who == you)) return;
        Missed(by);
    }

    TrackId IHarmRules.Health => Life;
    public bool Protects(ActorId who, ActorOrigin origin) => false;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Wound blow) => Fate.Down;
    public void FateChanged(in FateChange change, Actor actor) { }

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Nothing? kept, Nothing? notes)
    {
        StatsComponent numbers = new();
        // How many hits somebody bears is the ring's to count, and here nobody runs out of health by them.
        numbers.AddTrack(Life, new Track(new Stat(1e9)));
        actor.Add(numbers);
        actor.Add(new Body(origin.Name == "you" ? RingFight.Body : Kind.All[origin.Name].Body));
    }

    public Nothing? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
    public Ground GroundAt(in Spot spot) => Ground.Ready;
    Spot? IRosterRules.Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    internal string Everything => $"{Broken} {YoursBroken} {Yours.Is} {Yours.Into:R} {Yours.Ready?.Name} {string.Join(' ', strikes.Shots.ToArray().Select(shot => $"{shot.At} {shot.Way}"))}";
}
