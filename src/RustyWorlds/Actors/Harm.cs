using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Actors;

/// <summary>
/// Harm of any kind: a blade, a fall, the cold, a spell. It can't say that someone is to die, only how much it hurts.
/// </summary>
/// <param name="Amount">How much health it takes, with armour and the like already counted.</param>
/// <param name="Cause">The game's word for what did it.</param>
/// <param name="By">Who did it, if anyone.</param>
public readonly record struct Blow(double Amount, string Cause, ActorId? By = null)
{
    /// <summary>
    /// Takes all the health they have, for drowning or a spell that kills outright. The protected go down and live, as from
    /// any other harm.
    /// </summary>
    public static Blow Everything(string cause, ActorId? by = null) => new(double.PositiveInfinity, cause, by);
}

/// <summary>What one blow, healing or change of health came to: how much health was really lost or gained, and their fate before and after.</summary>
public readonly record struct HarmDone(double Amount, Fate Was, Fate Is)
{
    public bool WentDown => Is == Fate.Down && Was != Is;
    public bool Died => Is == Fate.Dead && Was != Is;
    public bool GotUp => Is == Fate.Alive && Was == Fate.Down;
}

/// <summary>
/// Someone went down, got up or died, and who did it, if anyone. Each is told once. When it is on purpose it is a death by
/// <see cref="Harm.KillOnPurpose"/>, and the cause is the reason given there.
/// </summary>
public readonly record struct FateChange(ActorId Who, Fate Was, Fate Is, string Cause, ActorId? By, bool OnPurpose);

/// <summary>What becomes of someone's wounds when they are given new health.</summary>
public enum Wounds
{
    /// <summary>The same amount of health is missing as before.</summary>
    Kept,

    /// <summary>The same share of health is missing as before.</summary>
    Scaled,

    /// <summary>Nothing is missing.</summary>
    Fresh,
}

/// <summary>What the game decides about being hurt.</summary>
public interface IHarmRules
{
    /// <summary>The track that is someone's health. An actor without it can't be hurt.</summary>
    TrackId Health { get; }

    /// <summary>
    /// Whether nothing that happens in play may kill anyone like this, such as all who live in a town. It is asked by who they
    /// are, not by what parts they have now, so a change of parts can't lose it. A mark on one person comes before it
    /// (<see cref="Ledger.Protect"/>). Ask <see cref="Harm.Protects"/>, which has both.
    /// </summary>
    bool Protects(ActorId who, ActorOrigin origin);

    /// <summary>
    /// What it means to have no health left: down or dead, and nothing else. It is asked again when someone down is hurt
    /// again. The answer for the protected is always down, whatever this says.
    /// </summary>
    Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow);

    /// <summary>Whether someone down gets up, now that they have this much health.</summary>
    bool GetsUp(ActorId who, Actor actor, Track health) => health.Current > health.Minimum;

    /// <summary>Whether this harm may touch them at all, just now.</summary>
    bool MayHurt(ActorId who, Actor actor, in Blow blow) => true;

    /// <summary>Someone was hurt and has lost this much. Going down or dying is told apart from it, after it.</summary>
    void Hurt(ActorId who, Actor actor, in Blow blow, double lost) { }

    /// <summary>
    /// Someone went down, got up or died, here or away. What follows is the game's own list, in its own order. Their parts
    /// can be read. Harm done from in here is told once this returns.
    /// </summary>
    void FateChanged(in FateChange change, Actor actor);
}

/// <summary>
/// The one way to be hurt, healed or given new health, for anyone, here or away. Nobody is dead because their health reads
/// nothing: they are dead when this class says so, and it says so in one place.
/// </summary>
public sealed class Harm(Ledger ledger, Roster roster, IHarmRules rules)
{
    private readonly Queue<(FateChange Change, Visit Visit)> changes = [];
    private bool telling;

    /// <summary>
    /// Whether this person can be hurt and downed but not killed by anything that happens in play. A mind, a tool and the game
    /// ask here, and the answer is the one that keeps them alive.
    /// </summary>
    public bool Protects(ActorId who)
    {
        Line line = ledger.Line(who);
        return line.Protected ?? rules.Protects(who, line.Origin);
    }

    public HarmDone Hurt(ActorId who, in Blow blow)
    {
        if (!(blow.Amount >= 0)) throw new ArgumentOutOfRangeException(nameof(blow), "Harm takes health. Use Heal to give it.");
        Fate was = ledger.FateOf(who);
        if (was is Fate.Dead or Fate.Removed) return new HarmDone(0, was, was);
        using Visit visit = roster.Visit(who);
        // Asked again, because catching up with someone away may have changed it.
        was = ledger.FateOf(who);
        if (HealthOf(visit.Actor) is not Track health || was == Fate.Dead || !rules.MayHurt(who, visit.Actor, blow)) return new HarmDone(0, was, was);
        double before = health.Current;
        health.SetCurrent(Math.Max(health.Minimum, before - blow.Amount));
        double lost = before - health.Current;
        if (lost > 0)
        {
            rules.Hurt(who, visit.Actor, blow, lost);
            if (visit.Actor.TryGet(out IMind? mind)) mind.Told(new News(NewsKind.Hurt, blow.By, lost));
        }
        return new HarmDone(lost, was, Judge(who, visit.Actor, health, blow));
    }

    /// <summary>Gives health back, and has someone down get up if the game says it is enough. The dead stay dead.</summary>
    public HarmDone Heal(ActorId who, double amount, string cause, ActorId? by = null)
    {
        Fate was = ledger.FateOf(who);
        if (was is Fate.Dead or Fate.Removed) return new HarmDone(0, was, was);
        using Visit visit = roster.Visit(who);
        was = ledger.FateOf(who);
        if (HealthOf(visit.Actor) is not Track health || was == Fate.Dead) return new HarmDone(0, was, was);
        double given = health.Restore(amount);
        return new HarmDone(given, was, Judge(who, visit.Actor, health, new Blow(0, cause, by)));
    }

    /// <summary>
    /// Gives someone other numbers, as when they change shape or are promoted. The game says what becomes of their wounds.
    /// </summary>
    public HarmDone Renew(ActorId who, StatsComponent numbers, Wounds wounds, string cause, ActorId? by = null)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        using Visit visit = roster.Visit(who);
        Fate was = ledger.FateOf(who);
        Track? old = HealthOf(visit.Actor);
        double before = old?.Current ?? 0;
        if (numbers.TryGetTrack(rules.Health, out Track? health) && old is not null && was != Fate.Dead)
            health.SetCurrent(wounds switch
            {
                Wounds.Kept => health.MaximumValue - (old.MaximumValue - old.Current),
                Wounds.Scaled => health.Minimum + (health.MaximumValue - health.Minimum) * Share(old),
                _ => health.MaximumValue,
            }, clamp: true);
        if (visit.Actor.Has<StatsComponent>()) visit.Actor.Replace(numbers);
        else visit.Actor.Add(numbers);
        if (health is null || was == Fate.Dead) return new HarmDone(0, was, was);
        return new HarmDone(health.Current - before, was, Judge(who, visit.Actor, health, new Blow(0, cause, by)));
    }

    /// <summary>
    /// Say so when someone's health changed in another way, as when an effect lowered its maximum. They may have none left.
    /// </summary>
    public HarmDone Check(ActorId who, string cause, ActorId? by = null) => Hurt(who, new Blow(0, cause, by));

    /// <summary>
    /// Kills someone deliberately, protected or not, because the game means this person to die: a step in a story. It isn't
    /// for a weapon, a spell or anything else that happens in play. <see cref="Blow.Everything"/> is. The reason says why the
    /// game means it, and what follows from the death is told it.
    /// </summary>
    public HarmDone KillOnPurpose(ActorId who, string reason, ActorId? by = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Fate was = ledger.FateOf(who);
        if (was is Fate.Dead or Fate.Removed) return new HarmDone(0, was, was);
        using Visit visit = roster.Visit(who);
        double lost = 0;
        if (HealthOf(visit.Actor) is Track health)
        {
            lost = health.Current - health.Minimum;
            health.SetCurrent(health.Minimum);
        }
        return new HarmDone(lost, was, Become(who, visit.Actor, Fate.Dead, new Blow(0, reason, by), onPurpose: true));
    }

    /// <summary>What someone's health makes of them now.</summary>
    private Fate Judge(ActorId who, Actor actor, Track health, in Blow blow)
    {
        Fate was = ledger.FateOf(who);
        // The dead stay dead: a callback may have killed them on purpose while this blow was being told.
        if (was is Fate.Dead or Fate.Removed) return was;
        if (health.Current <= health.Minimum)
        {
            Fate without = rules.WithoutHealth(who, actor, was, blow);
            if (without is not (Fate.Down or Fate.Dead)) throw new InvalidOperationException($"Having no health left makes someone down or dead, not {without}.");
            return Become(who, actor, without, blow, onPurpose: false);
        }
        return was == Fate.Down && rules.GetsUp(who, actor, health) ? Become(who, actor, Fate.Alive, blow, onPurpose: false) : was;
    }

    /// <summary>The only place where someone goes down, gets up or dies, and so where the protected are kept alive.</summary>
    private Fate Become(ActorId who, Actor actor, Fate fate, in Blow blow, bool onPurpose)
    {
        Line line = ledger.Line(who);
        Fate was = line.Fate;
        if (was is Fate.Dead or Fate.Removed) return was;
        if (fate == Fate.Dead && !onPurpose && Protects(who)) fate = Fate.Down;
        if (fate == was) return was;
        ledger.Become(line, fate, roster.Now);
        if (fate == Fate.Dead) roster.Ties.Tell(who, actor, Loosening.Died);
        if (actor.TryGet(out IMind? mind)) mind.Told(new News(fate switch { Fate.Alive => NewsKind.GotUp, Fate.Down => NewsKind.WentDown, _ => NewsKind.Died }, blow.By));
        // The visit keeps their parts until this has been told.
        changes.Enqueue((new FateChange(who, was, fate, blow.Cause, blow.By, onPurpose), roster.Visit(who)));
        Tell();
        return fate;
    }

    private void Tell()
    {
        if (telling) return;
        telling = true;
        try
        {
            while (changes.TryDequeue(out (FateChange Change, Visit Visit) next))
            {
                using Visit visit = next.Visit;
                rules.FateChanged(next.Change, visit.Actor);
            }
        }
        finally
        {
            telling = false;
        }
    }

    private Track? HealthOf(Actor actor) =>
        actor.TryGet(out StatsComponent? numbers) && numbers.TryGetTrack(rules.Health, out Track? health) ? health : null;

    private static double Share(Track health) =>
        health.MaximumValue > health.Minimum ? (health.Current - health.Minimum) / (health.MaximumValue - health.Minimum) : 1;
}
