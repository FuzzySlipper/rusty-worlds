using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Hands = RustyWorlds.Actors.Hands;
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

/// <summary>What the beam or the shield is now, which are kept up for as long as the key is held. Yours and the mage's are the same.</summary>
/// <param name="Warning">How long it takes until it is there, in seconds.</param>
/// <param name="Recovery">And after it is over.</param>
/// <param name="Every">How long it is from one beat to the next, in seconds.</param>
/// <param name="Longest">For how long it can be kept up, in seconds.</param>
/// <param name="Costs">What each beat costs you, in breath.</param>
/// <param name="Takes">What share of your health each beat of his beam takes, which is only there for the pause that you get after it.</param>
/// <param name="Reach">How far a beam goes, in metres.</param>
/// <param name="Turns">How fast a beam turns, in radians a second.</param>
internal readonly record struct KeptValues(float Warning, float Recovery, float Every, float Longest, float Costs, float Takes, float Reach, float Turns);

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

    /// <summary>The two that are kept up. The beam meets whoever is first in it, and has him stagger if it is held to the last. The shield stops spells from the front, and no blow.</summary>
    internal const string Beam = "beam", Shield = "shield";
    internal static readonly string[] KeptOnes = [Beam, Shield];

    /// <summary>From how far to either side a shield still stops a spell: the cosine of 70 degrees.</summary>
    private const float ShieldCovers = .34f;

    /// <summary>From how much of a fireball on somebody staggers.</summary>
    private const float StaggersFrom = .35f;

    /// <summary>No spell goes further than that, in metres.</summary>
    private const float Furthest = 40;
    private const string Room = "ring";
    private static readonly TrackId Life = TrackId.Parse("life");

    /// <summary>More health than any number of spells takes. How many hits somebody bears is the ring's to count, and here nobody runs out of health by them.</summary>
    private const double Plenty = 1e9;

    private readonly RingFight fight;
    private readonly Ledger<Nothing, Nothing> ledger;
    private readonly Roster roster;
    private readonly Harm harm;
    private readonly Strikes strikes;
    private readonly Blasts blasts;
    private readonly ActorId you;
    private readonly Dictionary<Fighter, ActorId> all = [];
    private readonly List<Fighter> gone = [];
    private readonly List<Flash> flashes = [];
    private double now;
    private float reached;

    // Whom each beam has met since it began, with how many of its beats, and whether a shield has stopped it.
    private readonly List<(ActorId By, ActorId Met, int Beats, bool Stopped)> beamed = [];

    // For how long you go on keeping something up that you asked for with a time.
    private float lets;

    // Which way the last thing went that met somebody.
    private Vector3 way;

    internal Casting(RingFight fight, Barriers barriers, CastingSave? saved = null, bool dropsKeptUp = false)
    {
        this.fight = fight;
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        ledger = new(this);
        if (saved is not null) ledger.Restore(saved.Ledger);
        roster = new Roster(store, ledger, this);
        harm = new Harm(ledger, roster, this);
        strikes = new Strikes(ledger, roster, harm, barriers, this);
        blasts = new Blasts(strikes, this);
        if (saved is null)
        {
            you = Joins("you", fight.You, new());
            return;
        }
        you = saved.You;
        roster.Belong(Room, []);
        roster.Step(roster.Now);
        if (roster.TryGet(you, out Actor? youActor))
        {
            Doing doing = new() { State = saved.YouDoing };
            youActor.Add(doing);
        }
        foreach (RingActor one in saved.Actors)
        {
            Fighter? foe = fight.Foes.FirstOrDefault(f => f.Number == one.Foe);
            if (foe is null) continue;
            all[foe] = one.Id;
            if (foe.Kind.HasSpells && roster.TryGet(one.Id, out Actor? actor))
            {
                if (!foe.Kind.Casts && one.SpellDoing is DoingState sd) foe.SpellDoing.State = sd;
                actor.Add(foe.ActiveSpellDoing);
            }
        }
        strikes.Restore(saved.Strikes, AttackNamed);
        blasts.Restore(saved.Blasts, ChargeNamed);
        foreach (BeamedSave one in saved.Beamed) beamed.Add((one.By, one.Met, one.Beats, one.Stopped));
        (now, lets, Broken, YoursBroken, Readies) = (saved.Now, saved.Lets, saved.Broken, saved.YoursBroken, saved.Readies);
        if (dropsKeptUp && lets <= 0 && KeepsUp(Yours) is not null) strikes.LetsGo(you);
    }

    internal CastingSave Save() => new(
        ledger.Read(),
        you,
        [.. all.Select(static pair => new RingActor(pair.Key.Number, pair.Value, !pair.Key.Kind.Casts && pair.Key.Kind.HasSpells ? pair.Key.SpellDoing.State : null))],
        Yours.State,
        strikes.Save(),
        blasts.Save(),
        [.. beamed.Select(static one => new BeamedSave(one.By, one.Met, one.Beats, one.Stopped))],
        now, lets, Broken, YoursBroken, Readies);

    private Attack? AttackNamed(ActorId who, string name) => name switch
    {
        Beam or Shield => Keeps(name, Of(who)),
        Bolt or Fireball => SpellOf(name, Of(who)),
        _ => null,
    };

    private Charge? ChargeNamed(string name) => name is Bolt or Fireball && fight.Values.SpellOf(name) is { Bursts: > 0 } spell
        ? new(new Attack(name, spell.Bursts, 0, 0) { As = Reaching.Spell }) : null;

    /// <summary>How many of the mage's spells were broken, and how many of yours.</summary>
    internal int Broken { get; private set; }
    internal int YoursBroken { get; private set; }

    /// <summary>What you are at with a spell. Your blows and your guard are not here.</summary>
    internal Doing Yours => DoingOf(you);

    /// <summary>Whether you are at a spell, or hold one ready.</summary>
    internal bool Busy => Yours.IsActing || Yours.Ready is not null || Yours.Of(Hands.Left).Ready is not null;

    /// <summary>Whether you gather a spell or keep one up, so that it could be taken from you.</summary>
    internal bool AtASpell => IsActiveSpell(Yours.Of(Hands.Right)) || IsActiveSpell(Yours.Of(Hands.Left));

    private static bool IsActiveSpell(in HandState state) => state.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Keeping;

    /// <summary>What everybody keeps up, and what one of them does, by name, or null.</summary>
    internal ReadOnlySpan<KeptUp> KeptUp => strikes.KeptUp;
    internal bool IsYours(in KeptUp kept) => kept.By == you;
    internal static string? KeepsUp(Doing doing)
    {
        if (doing.Of(Hands.Left) is { Is: DoingIs.Keeping, Attack: Attack left }) return left.Name;
        if (doing.Of(Hands.Right) is { Is: DoingIs.Keeping, Attack: Attack right }) return right.Name;
        return null;
    }

    internal Hands SpellHands(string? spell) => fight.Values.TwoHands && spell is Bolt or Shield ? Hands.Left : Hands.Both;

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
            if (!all.TryGetValue(foe, out ActorId who)) all[foe] = who = Joins(foe.Kind.Name, foe.Feet, foe.Kind.HasSpells ? foe.ActiveSpellDoing : null);
            else if (foe.Kind.HasSpells && roster.TryGet(who, out Actor? actor) && !actor.TryGet(out Doing? _)) actor.Add(foe.ActiveSpellDoing);
            // Whoever is outside isn't in the way of anything. What he has let fly goes on.
            roster.Walk(who, foe.Feet, foe.Yaw);
            if (roster.TryGet(who, out Actor? here) && here.Has<OutOfSight>() != foe.IsOut)
            {
                if (foe.IsOut) roster.Hide(who, "outside");
                else roster.Show(who);
            }
            if (roster.StandingOf(who).Body != foe.Body) roster.Reshape(who, new Body(foe.Body));
        }
        now += seconds;
        while (flashes.Count > 0 && now - flashes[0].Since > Seen) flashes.RemoveAt(0);
        roster.Walk(you, fight.You, Facing.Yaw(fight.Looks));
        strikes.Aim(you, looks);
        strikes.Step(seconds);
        if (lets > 0 && (lets -= seconds) <= 1e-5f) EndsIt();
    }

    // The mage.

    /// <summary>He begins a spell at you.</summary>
    /// <param name="mage">Who.</param>
    /// <param name="spell">Which.</param>
    internal bool Begins(Fighter mage, string spell)
    {
        if (!all.TryGetValue(mage, out ActorId who)) all[mage] = who = Joins(mage.Kind.Name, mage.Feet, mage.ActiveSpellDoing);
        else if (roster.TryGet(who, out Actor? actor) && !actor.TryGet(out Doing? _)) actor.Add(mage.ActiveSpellDoing);
        return strikes.Begin(who, spell, out ulong started, at: you) && started > 0;
    }

    /// <summary>In how long the spell that he is at would reach you, in seconds, or null.</summary>
    internal float? HurtsIn(Fighter mage)
    {
        Doing doing = mage.ActiveSpellDoing;
        return doing is { IsUnderWay: true, Attack: { Name: not Shield } attack } ? MathF.Max(0, attack.WindUp - doing.Into) + (attack.Speed > 0 ? Vector3.Distance(mage.Middle, fight.YourMiddle) / attack.Speed : 0)
            : KeepsUp(doing) == Beam ? 0 : null;
    }

    /// <summary>In how long one of his that he would begin now would reach you.</summary>
    internal float WouldHurtIn(Fighter mage, string spell) => spell == Beam ? fight.Values.KeptOf(Beam).Warning * Longer(mage) : fight.Values.SpellOf(spell).Warning * Longer(mage) + Vector3.Distance(mage.Middle, fight.YourMiddle) / fight.Values.SpellOf(spell).Flies;

    /// <summary>What he keeps up, or null when he doesn't.</summary>
    internal KeptUp? KeptUpBy(Fighter mage)
    {
        if (all.TryGetValue(mage, out ActorId who) && KeepsUp(mage.ActiveSpellDoing) is not null)
            foreach (ref readonly KeptUp one in strikes.KeptUp) if (one.By == who) return one;
        return null;
    }

    /// <summary>He lets go of what he keeps up.</summary>
    internal void Ends(Fighter mage)
    {
        if (all.TryGetValue(mage, out ActorId who)) strikes.LetsGo(who);
    }

    /// <summary>Whether you gather a spell that would come at him, one of yours flies, or you keep your beam up.</summary>
    internal bool YoursThreatens(Fighter mage) =>
        YoursFlies && Toward(mage) || Yours is { IsUnderWay: true, Attack.Name: not Shield } && Toward(mage) || KeepsUp(Yours) == Beam;
    private bool Toward(Fighter mage) => (mage.Feet - fight.You) with { Y = 0 } is var to && Vector3.Dot(to, fight.Looks) > .85f * to.Length();

    /// <summary>Those of his that fly at you.</summary>
    internal void Adds(List<Coming> coming)
    {
        foreach (ref readonly RustyWorlds.Actors.Shot shot in strikes.Shots)
            if (shot.By != you && Of(shot.By) is Fighter by && Vector3.Dot(fight.YourMiddle - shot.At, shot.Way) is var far && far > -RingFight.Body.Radius) coming.Add(new(by.Threat, MathF.Max(0, far) / shot.Attack.Speed, IsShot: true));
    }

    /// <summary>A hit has brought him down. For whoever is in a ledger that goes by his health.</summary>
    internal void Falls(Fighter mage)
    {
        if (all.TryGetValue(mage, out ActorId who)) harm.Hurt(who, Wound.Everything("a blow"));
    }

    /// <summary>He gets up again, with all of his health, or the next spell would fell him whatever the ring has counted.</summary>
    internal void GetsUp(Fighter mage)
    {
        if (all.TryGetValue(mage, out ActorId who)) harm.Heal(who, Plenty, "rest");
    }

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
        if (WhyNot(holds ? null : spell, spell) is string why) return why;
        (Readies, lets) = (holds, 0);
        strikes.Begin(you, spell, looks, holds: holds);
        return null;
    }

    /// <summary>You begin to keep something up, until <see cref="EndsIt"/>. Returns why you can't, or null.</summary>
    /// <param name="what">The beam or the shield.</param>
    /// <param name="looks">Which way you look. The beam goes after your eyes, slowly.</param>
    /// <param name="seconds">For how long you keep it up if that is settled already, or 0.</param>
    internal string? Keeps(string what, Vector3 looks, float seconds)
    {
        if (WhyNotKeep(what) is string why) return why;
        Cast(what, looks);
        lets = seconds > 0 ? seconds + fight.Values.KeptOf(what).Warning : 0;
        return null;
    }

    internal string? WhyNotKeep(string what) => WhyNot(null, what) ?? (MayPay(what) ? null : "You are out of breath.");
    private bool MayPay(string what) => fight.Yours is { Winded: false } yours && yours.Breath > fight.Values.KeptOf(what).Costs;

    /// <summary>You let go of what you keep up. If it isn't there yet it comes for one beat.</summary>
    internal bool EndsIt(Hands? hand = null)
    {
        if (KeepsUp(Yours) is null && Yours.Attack is not { Cast.Keeps: not null }) return false;
        if (!strikes.LetsGo(you, hand: hand)) return false;
        lets = 0;
        return true;
    }

    /// <summary>Why you can't cast just now, or null.</summary>
    /// <param name="readySpell">One that you may let go if you hold it ready, or null.</param>
    /// <param name="castingSpell">The spell being cast (to know which hands it needs), or null.</param>
    internal string? WhyNot(string? readySpell, string? castingSpell = null)
    {
        string? name = castingSpell ?? readySpell;
        Hands need = SpellHands(name);
        if (Yours.Is is DoingIs.Stagger) return "You stagger.";
        if (fight.Yours.IsOpen) return "Your weapon was turned aside.";
        if ((fight.YourWeaponHands & need) != 0) return fight.Yours.Strikes ? "You are still at your blow." : "Your guard is up.";
        if (readySpell is not null && (Yours.Ready?.Name == readySpell || Yours.Of(Hands.Left).Ready?.Name == readySpell)) return null;
        return !Yours.IsFree(need) ? "You are still at your last spell." : null;
    }

    /// <summary>Whether the spell that you began last is one to hold ready, and not to throw.</summary>
    internal bool Readies { get; private set; }

    /// <summary>You let go of what you hold ready, or put it away.</summary>
    internal bool LetsGo(Hands? hand = null) => strikes.LetsGo(you, hand: hand);
    internal bool PutsAway(Hands? hand = null) => strikes.PutsAway(you, hand: hand);

    /// <summary>A blow or a shot has met you. A heavy one makes you lose your spell, and a light one doesn't.</summary>
    internal void YouAreStruck(bool heavy)
    {
        if (heavy && HasSpell) YouStagger();
    }

    private bool HasSpell => AtASpell || Yours.Ready is not null || Yours.Of(Hands.Left).Ready is not null;

    /// <summary>You can't cast for a moment, and lose the spell and any blow that you are at or hold ready.</summary>
    private void YouStagger()
    {
        bool loses = HasSpell;
        Yours.Takes(HitDoes.Stagger, default, new ReelValues { Staggers = Fighter.Staggered });
        fight.Yours.Staggered();
        if (!loses) return;
        YoursBroken++;
        fight.Happened.Add(new("you lose your spell", 0));
    }

    // Whoever a spell has reached.

    private Fighter? Of(ActorId who)
    {
        foreach ((Fighter foe, ActorId his) in all) if (his == who) return foe;
        return null;
    }

    /// <summary>A beam has met somebody at another beat. All of it is one hit, and only the pause after it goes on growing.</summary>
    private void Beams(ActorId by, ActorId who)
    {
        int i = Beamed(by, who), beats = i < 0 ? 1 : beamed[i].Beats + 1;
        if (i < 0) beamed.Add((by, who, beats, false));
        else beamed[i] = beamed[i] with { Beats = beats };
        float takes = fight.Values.KeptOf(Beam).Takes * beats;
        Fighter? caster = Of(by);
        if (beats > 1)
        {
            if (who == you) fight.Pressure.Hurt(takes);
        }
        else if (who != you) fight.SpellMeets(caster, Of(who)!, way, heavy: false);
        else if (caster is not null) fight.SpellHits(caster, takes, way);
    }

    private int Beamed(ActorId by, ActorId met)
    {
        for (int i = 0; i < beamed.Count; i++) if (beamed[i].By == by && beamed[i].Met == met) return i;
        return -1;
    }

    public bool Pays(ActorId who, Actor actor, Attack attack, int beat) => who != you || Pays(attack.Name);
    public bool LetsGo(ActorId who, Actor actor, Attack attack) => who != you || attack.Cast?.Keeps is null || Pays(attack.Name);
    private bool Pays(string what)
    {
        if (!MayPay(what)) return false;
        fight.Yours.Spends(fight.Values.KeptOf(what).Costs);
        return true;
    }

    /// <summary>Whoever stands in a beam that is held to the last staggers. If it has met nobody at all it has missed.</summary>
    public void Kept(in KeptUp cast, string? why)
    {
        if (cast.With.Name != Beam) return;
        ActorId by = cast.By;
        bool met = beamed.Exists(one => one.By == by && (by == you ? one.Beats > 0 || one.Stopped : one.Met == you));
        ActorId? last = why is null && cast.Who is ActorId whom && beamed.Exists(one => one.By == by && one.Met == whom && one.Beats > 0) && !Stops(whom, by) ? whom : null;
        beamed.RemoveAll(one => one.By == by);
        // One that was taken from him isn't a miss as well.
        if (!met && why != WhyMissed.BrokenOff) Missed(by);
        if (last == you)
        {
            fight.Happened.Add(new("his beam ends", Of(by)?.Number ?? 0));
            YouStagger();
        }
        else if (last is ActorId one && Of(one) is Fighter foe) fight.SpellMeets(Of(by), foe, cast.Way, heavy: true);
    }

    /// <summary>Whether somebody has a shield up toward somebody else.</summary>
    private bool Stops(ActorId met, ActorId from)
    {
        Doing? doing = met == you ? Yours : Of(met)?.ActiveSpellDoing;
        if (doing is null || KeepsUp(doing) != Shield) return false;
        Standing own = roster.StandingOf(met);
        Vector3 to = (roster.StandingOf(from).Feet - own.Feet) with { Y = 0 };
        return Vector3.Dot(to, Facing.Forward(own.Yaw)) >= ShieldCovers * to.Length();
    }

    /// <summary>Whether a shield stops a spell, which is then seen and heard. Of a beam that is once.</summary>
    private bool IsStopped(ActorId by, string spell, ActorId met)
    {
        if (!Stops(met, by)) return false;
        if (spell == Beam)
        {
            int i = Beamed(by, met);
            if (i >= 0 && beamed[i].Stopped) return true;
            if (i < 0) beamed.Add((by, met, 0, true));
            else beamed[i] = beamed[i] with { Stopped = true };
        }
        if (met == you) fight.Happened.Add(new("your shield stops it", Of(by)?.Number ?? 0));
        else fight.ShieldStops(Of(met)!);
        return true;
    }

    public void Hurt(ActorId who, Actor actor, in Wound blow, double lost)
    {
        if (blow is { By: ActorId with, Cause: Beam })
        {
            Beams(with, who);
            return;
        }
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
        if (deed is Beam or Shield) return Keeps(deed, Of(who));
        return SpellOf(deed, Of(who));
    }

    private Attack SpellOf(string deed, Fighter? mage)
    {
        SpellValues spell = fight.Values.SpellOf(deed);
        return new(deed, Furthest, spell.Warning * (mage is null ? 1 : Longer(mage)), spell.Recovery)
        {
            // Yours comes from beside your eyes, and his from his hand.
            Speed = spell.Flies, Starts = mage is null ? .85f : .65f, Girth = .08f, As = Reaching.Spell,
            Hands = SpellHands(deed),
            Cast = new(CastTo.Line)
            {
                Harms = true, FlinchBreaks = mage?.Values.FlinchStops ?? false, Slows = spell.Bursts > 0, Holds = mage is null ? spell.Holds : 0,
                Bursts = spell.Bursts > 0 ? new(new Attack(deed, spell.Bursts, 0, 0) { As = Reaching.Spell }) : null,
            },
        };
    }

    private Attack Keeps(string deed, Fighter? mage)
    {
        KeptValues kept = fight.Values.KeptOf(deed);
        bool beam = deed == Beam;
        return new(deed, beam ? kept.Reach : 0, kept.Warning * (mage is null || !beam ? 1 : Longer(mage)), kept.Recovery)
        {
            Starts = mage is null ? .85f : .65f, Girth = .08f, As = Reaching.Spell,
            Hands = SpellHands(deed),
            Cast = new(beam ? CastTo.Line : CastTo.Oneself) { Harms = beam, FlinchBreaks = mage?.Values.FlinchStops ?? false, Keeps = new(kept.Every) { Longest = kept.Longest, Turns = kept.Turns } },
        };
    }

    public Wound? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        if (IsStopped(who, attack.Name, met))
        {
            why = "a shield stopped it";
            return null;
        }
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
        // Whatever a shield has stopped has met it.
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
        // From where it bursts he may be to one side, but it is whoever threw it that a shield is held toward.
        if (blast.By is ActorId by && IsStopped(by, blast.Of.Name, met))
        {
            why = "a shield stopped it";
            return null;
        }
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
        foreach (ref readonly BurstMet one in met) if (one is { Share: > 0, Who: ActorId who } && who != by && (by == you || who == you)) return;
        Missed(by);
    }

    TrackId IHarmRules.Health => Life;
    public bool Protects(ActorId who, ActorOrigin origin) => false;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Wound blow) => Fate.Down;
    public void FateChanged(in FateChange change, Actor actor) { }

    public void Make(ActorId who, Actor actor, ActorOrigin origin, Nothing? kept, Nothing? notes)
    {
        StatsComponent numbers = new();
        Track health = new(new Stat(Plenty));
        // A save says only that somebody is down. With health left the next hit would have him get up.
        if (ledger.Knows(who) && ledger.FateOf(who) != Fate.Alive) health.SetCurrent(health.Minimum);
        numbers.AddTrack(Life, health);
        actor.Add(numbers);
        actor.Add(new Body(origin.Name == "you" ? RingFight.Body : Kind.All[origin.Name].Body));
    }

    public Nothing? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
    public Ground GroundAt(in Spot spot) => Ground.Ready;
    Spot? IRosterRules.Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    internal string Everything => $"{Broken} {YoursBroken} {Yours.Is} {Yours.Into:R} {Yours.Ready?.Name} {string.Join(' ', strikes.KeptUp.ToArray().Select(one => $"{one.With.Name} {one.Way} {one.Beats}"))} {string.Join(' ', strikes.Shots.ToArray().Select(shot => $"{shot.At} {shot.Way}"))}";
}

/// <summary>Which actor in the casting roster stands for which enemy in the ring.</summary>
internal readonly record struct RingActor(int Foe, ActorId Id, DoingState? SpellDoing = null);

/// <summary>What a save keeps of one beam's beats on somebody in the ring.</summary>
internal readonly record struct BeamedSave(ActorId By, ActorId Met, int Beats, bool Stopped);

/// <summary>What a save keeps of spells under way in the ring.</summary>
internal sealed record CastingSave(
    LedgerState<Casting.Nothing, Casting.Nothing> Ledger,
    ActorId You,
    IReadOnlyList<RingActor> Actors,
    DoingState YouDoing,
    StrikesState Strikes,
    LitState[] Blasts,
    IReadOnlyList<BeamedSave> Beamed,
    double Now,
    float Lets,
    int Broken,
    int YoursBroken,
    bool Readies);
