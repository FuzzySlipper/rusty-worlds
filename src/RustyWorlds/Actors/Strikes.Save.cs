using System.Numerics;
using Rusty.Engine.Entities;

namespace RustyWorlds.Actors;

/// <summary>What a save keeps of everything under way in <see cref="Strikes"/>, as plain values. All spots are in their place's coordinates.</summary>
/// <param name="NextDeed">The next deed number to hand out, so restored deeds never clash with later ones.</param>
/// <param name="UnderWay">Every blow, cast, recovery from one, or cast held ready. May hold more than one entry for the same actor when <see cref="UnderWayState.Hand"/> distinguishes them.</param>
/// <param name="Shots">Every shot in the air.</param>
public sealed record StrikesState(ulong NextDeed, IReadOnlyList<UnderWayState> UnderWay, IReadOnlyList<ShotState> Shots);

/// <summary>What a save keeps of a cast held ready or being made ready, as plain values.</summary>
public sealed record HeldState(string Attack, ulong Deed, ActorId? At = null, Vector3? Aim = null, float For = 0, bool LetsGo = false, bool Refused = false, float? Starts = null, string? Hand = null);

/// <summary>How much a cast that is kept up has taken from one person so far.</summary>
public readonly record struct UpheldMet(ActorId Who, double Lost);

/// <summary>What a save keeps of a cast that somebody is keeping up, as plain values.</summary>
public sealed record UpheldState(ActorId? At, float For, int Beats, Vector3 Wants, float Far, IReadOnlyList<UpheldMet> Met, IReadOnlyList<ActorId> Spared)
{
    /// <summary>Where it stood among all that were kept up, from 0. They go on in that order. An older save has 0 everywhere, and then they go by who they are.</summary>
    public int Turn { get; init; }
}

/// <summary>What a save keeps of one blow, cast or ready spell in <see cref="Strikes"/>, as plain values. All spots are in their place's coordinates.</summary>
public sealed record UnderWayState(ActorId Who)
{
    /// <summary>Which hand or hands this belongs to, or null when nothing is said (both hands).</summary>
    public string? Hand { get; init; }

    /// <summary>Which attack they are at (including its recovery), or null when they only hold a cast ready.</summary>
    public string? Attack { get; init; }

    /// <summary>The deed number of <see cref="Attack"/>.</summary>
    public ulong Deed { get; init; }

    /// <summary>How high up the striker's body <see cref="Attack"/> starts (e.g. eye fraction when standing vs crouching, or a mage's hand), or null to use the template's <see cref="Actors.Attack.Starts"/>.</summary>
    public float? Starts { get; init; }

    /// <summary>Which part of it they are in.</summary>
    public DoingIs Is { get; init; }

    /// <summary>Whether their arm is back and waiting, rather than drawing back.</summary>
    public bool IsHeld { get; init; }

    /// <summary>The times of this attack (including any unseen lengthening or held-cast release time).</summary>
    public BlowTimes Times { get; init; }

    /// <summary>Time before the current part, time into the current part, and where the current part started.</summary>
    public float Before { get; init; }
    public float Into { get; init; }
    public float Start { get; init; }

    /// <summary>How long they remain open if their weapon was turned aside, in seconds.</summary>
    public float Opens { get; init; }

    /// <summary>Whether they have committed themselves, and at what moment of the attack.</summary>
    public bool Commits { get; init; }
    public float Committed { get; init; }

    /// <summary>Whom it is meant for, which way it goes, and whether the game aimed it explicitly.</summary>
    public ActorId? At { get; init; }
    public Vector3 Aim { get; init; }
    public bool IsAimed { get; init; }

    /// <summary>Whether it has left the hand or fallen, whether its hit window is over, and whether it is the short release of a held cast.</summary>
    public bool Loosed { get; init; }
    public bool IsOver { get; init; }
    public bool IsRelease { get; init; }

    /// <summary>Where on the ground a cast goes, in place coordinates, or null.</summary>
    public Spot? Spot { get; init; }

    /// <summary>What was settled about a shot at somebody under pressure, or null while still aiming.</summary>
    public Spared? Settled { get; init; } = Spared.No;

    /// <summary>How long they have aimed on past settling, and how much longer they held back while unseen.</summary>
    public float AimedOn { get; init; }
    public float Longer { get; init; }

    /// <summary>For how long a kept-up cast lasted before entering recovery, and whether they have let go.</summary>
    public float Kept { get; init; }
    public bool HasLetGo { get; init; }

    /// <summary>How many attacks they have begun in all, so dice that depend on it continue unchanged.</summary>
    public uint Count { get; init; }

    /// <summary>Whom this swing or lunge has already struck, and which breakables it has already struck.</summary>
    public IReadOnlyList<ActorId>? Struck { get; init; }
    public IReadOnlyList<ulong>? Broken { get; init; }

    /// <summary>A cast being made ready to hold, and one already held ready.</summary>
    public HeldState? Making { get; init; }
    public HeldState? Ready { get; init; }

    /// <summary>What they are currently keeping up, or null.</summary>
    public UpheldState? Up { get; init; }

    /// <summary>How their lunge is progressing, in place coordinates, or null.</summary>
    public LungeState? Lunge { get; init; }
}

/// <summary>What a save keeps of a shot in the air, as plain values. <see cref="At"/> is in <see cref="Place"/>'s coordinates.</summary>
public sealed record ShotState(
    ActorId By,
    string Attack,
    ulong Deed,
    string Place,
    Vector3 At,
    Vector3 Way,
    float Gone,
    float Force = 1,
    ActorId? Whom = null,
    float Inside = 0,
    int Passed = 0,
    IReadOnlyList<ulong>? Broken = null,
    Spared Spared = Spared.No);

// Saving and restoring blows, casts, kept-up casts, ready spells and flying shots.
public sealed partial class Strikes
{
    /// <summary>
    /// What a save keeps of everything under way here: blows, casts, held-ready spells, what is kept up, recoveries from an attack, and shots in the air.
    /// All spots are in their place's coordinates. Save <see cref="Doing.State"/>, <see cref="Guard.State"/>, <see cref="KeepsPressure"/> and <see cref="Blasts.Save"/>
    /// alongside it where used.
    /// </summary>
    public StrikesState Save()
    {
        List<UnderWayState> active = [];
        foreach (ActorId who in roster.Awake)
        {
            if (!roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing) || doing.Seen + 1 < step || !ledger.Knows(who) || ledger.FateOf(who) != Fate.Alive) continue;
            SaveLane(who, doing, doing.Primary, active);
            if (doing.LeftLane is Doing.HandLane left) SaveLane(who, doing, left, active);
            if (doing.NoneLane is Doing.HandLane none) SaveLane(who, doing, none, active);
        }
        active.Sort(static (a, b) => a.Who.Value != b.Who.Value ? a.Who.Value.CompareTo(b.Who.Value) : HandOrder(a.Hand).CompareTo(HandOrder(b.Hand)));
        List<ShotState> flying = new(shots.Count);
        foreach (Shot shot in shots)
        {
            if (shot.Attack is null) continue;
            flying.Add(new ShotState(shot.By, shot.Attack.Name, shot.Attack.Deed, shot.Place, shot.At, shot.Way, shot.Gone, shot.Attack.Force,
                shot.Whom, shot.Inside, shot.Passed, shot.Broken is { Length: > 0 } ? [.. shot.Broken] : null, shot.Spared));
        }
        return new(nextDeed + 1, active, flying);
    }

    private void SaveLane(ActorId who, Doing doing, Doing.HandLane lane, List<UnderWayState> into)
    {
        if (lane.Making is null && lane.InHand is null) return;
        (float before, float into_, float start, float opens, float committed, bool commits, float kept) = lane.Parts;
        Attack? attack = lane.Making;
        Hands laneHands = attack?.Hands ?? lane.InHand?.Attack.Hands ?? lane.Takes;
        into.Add(new UnderWayState(who)
        {
            Hand = HandName(laneHands),
            Attack = attack?.Name,
            Deed = attack?.Deed ?? 0,
            Starts = attack?.Starts,
            Is = lane.Is,
            IsHeld = lane.Phase == Doing.Phase.Hold,
            Times = lane.Times,
            Before = before,
            Into = into_,
            Start = start,
            Opens = opens,
            Commits = commits,
            Committed = committed,
            At = lane.At,
            Aim = lane.Aim,
            IsAimed = lane.IsAimed,
            Loosed = lane.Loosed,
            IsOver = lane.IsOver,
            IsRelease = lane.IsRelease,
            Spot = lane.Spot,
            Settled = lane.Settled,
            AimedOn = lane.AimedOn,
            Longer = lane.Longer,
            Kept = kept,
            HasLetGo = lane.HasLetGo,
            Count = doing.Count,
            Struck = lane.Struck.Count > 0 ? [.. lane.Struck] : null,
            Broken = lane.Broken.Count > 0 ? [.. lane.Broken] : null,
            Making = lane.InMaking is Held making ? SaveHeld(making) : null,
            Ready = lane.InHand is Held ready ? SaveHeld(ready) : null,
            Up = lane.Up is Upheld up ? new UpheldState(up.At, up.For, up.Beats, up.Wants, keptUp[IndexOf(up)].Far, up.MetSnapshot(), up.SparedSnapshot()) { Turn = IndexOf(up) } : null,
            Lunge = attack?.Lunge is not null ? doing.Lunging.Save() : null,
        });
    }

    private static string? HandName(Hands hands) => hands switch
    {
        Hands.Right => "right",
        Hands.Left => "left",
        Hands.None => "none",
        _ => null,
    };

    private static Hands HandOf(string? name, Hands fallback) => name switch
    {
        "right" => Hands.Right,
        "left" => Hands.Left,
        "none" => Hands.None,
        "both" => Hands.Both,
        null => fallback,
        _ => fallback,
    };

    private static int HandOrder(string? name) => name switch
    {
        null or "both" => 0,
        "right" => 1,
        "left" => 2,
        "none" => 3,
        _ => 4,
    };

    /// <summary>
    /// Restores everything under way from a save. Restore in this order: ledger, roster, everybody here (with their <see cref="Doing.State"/> and <see cref="Guard.State"/>),
    /// then <see cref="Restore(StrikesState, Func{string, Attack?})"/> (and <see cref="Restores"/> for pressure, and <see cref="Blasts.Restore"/> for lit charges).
    /// <para>
    /// Returns the names of any attacks that were dropped: either because <paramref name="named"/> returned null (or an incompatible attack), or because whoever was under way
    /// is not here and alive when this runs. An actor whose attack is dropped becomes free in that hand while keeping any other hand, push, flinch timer, guard or count already on their <see cref="Doing"/>.
    /// A shot whose <see cref="ShotState.By"/> has been forgotten by the ledger or is not here yet is kept.
    /// </para>
    /// <para>
    /// Worlds does not know who the player is. After restoring, if the player is no longer holding a key: call <see cref="LetsGo"/> to end what they keep up,
    /// <see cref="PutsAway"/> to drop a cast they hold ready or are making ready, and <see cref="Drops"/> to drop a heavy blow they were drawing back.
    /// </para>
    /// </summary>
    /// <param name="saved">What <see cref="Save"/> gave.</param>
    /// <param name="named">Looks up an attack by its <see cref="Attack.Name"/>, or returns null when that attack is no longer known.</param>
    public IReadOnlyList<string> Restore(StrikesState saved, Func<string, Attack?> named)
    {
        ArgumentNullException.ThrowIfNull(named);
        return Restore(saved, (_, name) => named(name));
    }

    /// <inheritdoc cref="Restore(StrikesState, Func{string, Attack?})"/>
    /// <param name="saved">What <see cref="Save"/> gave.</param>
    /// <param name="named">
    /// Looks up an attack for <see cref="ActorId"/> by its <see cref="Attack.Name"/> (for shots, the actor is <see cref="ShotState.By"/>, who may be absent or forgotten),
    /// or returns null when that attack is no longer known.
    /// </param>
    public IReadOnlyList<string> Restore(StrikesState saved, Func<ActorId, string, Attack?> named)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(named);
        shots.Clear();
        ups.Clear();
        keptUp.Clear();
        underWay.Clear();
        foreach (ActorId who in roster.Here)
            if (roster.TryGet(who, out Actor? existing) && existing.TryGet(out Doing? doing))
            {
                if (!doing.IsDriven && ledger.Knows(who)) doing.Drives(ledger.Line(who));
                doing.ClearAttack(step);
            }

        List<string>? dropped = null;
        List<int> turns = [];
        ulong lastDeed = saved.NextDeed > 0 ? saved.NextDeed - 1 : 0;

        foreach (UnderWayState one in saved.UnderWay)
        {
            if (one.Deed > lastDeed) lastDeed = one.Deed;
            if (one.Making is { Deed: > 0 } md && md.Deed > lastDeed) lastDeed = md.Deed;
            if (one.Ready is { Deed: > 0 } rd && rd.Deed > lastDeed) lastDeed = rd.Deed;

            if (!roster.TryGet(one.Who, out Actor? actor) || roster.PresenceOf(one.Who) != Presence.Awake || !ledger.Knows(one.Who) || ledger.FateOf(one.Who) != Fate.Alive)
            {
                if (one.Attack is string lost) (dropped ??= []).Add(lost);
                if (one.Ready is HeldState lostReady) (dropped ??= []).Add(lostReady.Attack);
                continue;
            }
            if (!actor.TryGet(out Doing? doing)) actor.Add(doing = new Doing());
            if (!doing.IsDriven) doing.Drives(ledger.Line(one.Who));

            if (one.Attack is string attackName)
            {
                Attack? template = named(one.Who, attackName);
                bool compatible = template is not null
                    && (one.Lunge is not null) == (template.Lunge is not null)
                    && (one.Up is null || template.Cast?.Keeps is not null)
                    && (one.Making is null || template.Cast is not null);
                if (!compatible)
                {
                    (dropped ??= []).Add(attackName);
                    Doing.HandLane? stale = doing.ExistingLaneFor(HandOf(one.Hand, Hands.Both));
                    if (stale is { Phase: Doing.Phase.Recovery }) doing.Stop(stale);
                }
                else
                {
                    Checks(template!);
                    Hands restoredHands = HandOf(one.Hand, template!.Hands);
                    float starts = one.Starts ?? template!.Starts;
                    Attack attack = template!.Lunge is null
                        ? template with { Deed = one.Deed, WindUp = one.Times.Back, Starts = starts, Hands = restoredHands }
                        : template with { Deed = one.Deed, Starts = starts, Hands = restoredHands };
                    Held? making = null;
                    if (one.Making is HeldState m)
                    {
                        Attack? makingTemplate = m.Attack == attackName ? template : named(one.Who, m.Attack);
                        if (makingTemplate is null || makingTemplate.Cast is null)
                        {
                            (dropped ??= []).Add(m.Attack);
                            continue;
                        }
                        float makingStarts = m.Starts ?? makingTemplate.Starts;
                        Hands makingHands = m.Hand is not null ? HandOf(m.Hand, makingTemplate.Hands) : restoredHands;
                        Attack makingAttack = m.Attack == attackName && m.Deed == attack.Deed && makingStarts == attack.Starts && makingHands == attack.Hands
                            ? attack
                            : makingTemplate with { Deed = m.Deed, Starts = makingStarts, Hands = makingHands };
                        making = new Held(makingAttack) { At = m.At, Aim = m.Aim, For = m.For, LetsGo = m.LetsGo, Refused = m.Refused };
                    }
                    Upheld? up = null;
                    if (one.Up is UpheldState u)
                    {
                        up = new Upheld(u.At) { For = u.For, Beats = u.Beats, Wants = u.Wants };
                        up.Restore(u.Met, u.Spared);
                    }
                    Doing.HandLane lane = doing.RestoreAttack(attack, one.Times, one.Is, one.IsHeld, one.Before, one.Into, one.Start, one.Opens, one.Committed, one.Commits,
                        one.At, one.Aim, one.IsAimed, one.Loosed, one.IsOver, one.IsRelease, one.Spot, one.Settled, one.AimedOn, one.Longer,
                        one.Kept, one.HasLetGo, one.Count, one.Struck, one.Broken, making, up, one.Lunge, step);
                    if (up is not null)
                    {
                        Standing own = StandingOf(one.Who);
                        int at = turns.FindIndex(turn => turn > one.Up!.Turn);
                        if (at < 0) at = turns.Count;
                        turns.Insert(at, one.Up!.Turn);
                        ups.Insert(at, (doing, lane, up));
                        keptUp.Insert(at, new(one.Who, attack, own.Place, roster.InPlace(own.Place, StartOf(one.Who, attack, own)), lane.Aim, one.Up!.Far) { Who = up.At, For = up.For, Beats = up.Beats });
                        Shows(one.Who, lane, attack, attack.Cast!, up);
                    }
                }
            }

            if (one.Ready is HeldState readyState)
            {
                Attack? readyTemplate = named(one.Who, readyState.Attack);
                if (readyTemplate is null || readyTemplate.Cast is null) (dropped ??= []).Add(readyState.Attack);
                else
                {
                    Checks(readyTemplate);
                    Hands readyHands = readyState.Hand is not null
                        ? HandOf(readyState.Hand, readyTemplate.Hands)
                        : one.Attack is null ? HandOf(one.Hand, readyTemplate.Hands) : readyTemplate.Hands;
                    Held ready = new(readyTemplate with { Deed = readyState.Deed, Starts = readyState.Starts ?? readyTemplate.Starts, Hands = readyHands })
                    {
                        At = readyState.At, Aim = readyState.Aim, For = readyState.For, LetsGo = readyState.LetsGo, Refused = readyState.Refused,
                    };
                    doing.RestoreReady(ready, one.Count, step);
                }
            }
        }

        foreach (ShotState one in saved.Shots)
        {
            if (one.Deed > lastDeed) lastDeed = one.Deed;
            Attack? template = named(one.By, one.Attack);
            if (template is null || template.Speed <= 0)
            {
                (dropped ??= []).Add(one.Attack);
                continue;
            }
            Checks(template);
            Attack attack = template with { Deed = one.Deed, Force = one.Force };
            shots.Add(new Shot(one.By, attack, one.Place, one.At, one.Way, one.Gone)
            {
                Whom = one.Whom, Inside = one.Inside, Passed = one.Passed,
                Broken = one.Broken is { Count: > 0 } ? [.. one.Broken] : null,
                Spared = one.Spared,
            });
        }

        nextDeed = lastDeed;
        RefreshPieces();
        return dropped ?? (IReadOnlyList<string>)[];
    }

    private static HeldState SaveHeld(Held held) => new(held.Attack.Name, held.Attack.Deed, held.At, held.Aim, held.For, held.LetsGo, held.Refused, held.Attack.Starts, ExplicitHandName(held.Attack.Hands));

    private static string ExplicitHandName(Hands hands) => hands switch
    {
        Hands.Right => "right",
        Hands.Left => "left",
        Hands.None => "none",
        _ => "both",
    };
}
