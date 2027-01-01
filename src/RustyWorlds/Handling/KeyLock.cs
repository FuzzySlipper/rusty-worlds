using System.Globalization;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>What a game decides about its locks. All of it is asked each time and as often as <see cref="IOffersUses.Offer"/>, so it makes nothing new.</summary>
public interface ILockRules
{
    /// <summary>
    /// Whether it is locked now when nobody has turned it, or no longer has (<see cref="KeyLock.Turn"/>): by the hour of the
    /// day, because nobody is home, or always.
    /// </summary>
    bool IsLocked(KeyLock its);

    /// <summary>Whether whoever asks can lock and unlock it: they live here, or carry the key. It never stops them.</summary>
    bool HasKey(in Asking asking, KeyLock its);

    /// <summary>Whether it doesn't stop whoever asks though they have no key: they belong to the guild, or are expected.</summary>
    bool LetsIn(in Asking asking, KeyLock its) => false;

    /// <summary>Until when it stays as somebody has turned it, in world time, such as the morning when they come and see. After that it is as the hours have it. Left alone, for good.</summary>
    double Until(KeyLock its, bool locked) => double.PositiveInfinity;

    /// <summary>What it says to whoever it does stop: "Locked. They open at eight."</summary>
    string Says(in Asking asking, KeyLock its) => "It is locked.";
}

/// <summary>
/// The locks of a scene. Several doors can have one lock, such as all the doors of a house or the two sides of one door. Then
/// what was tried at one of them counts at the others, and so does who opened it. It is kept once, with the thing it began
/// with, and can be asked about and turned while that thing isn't here.
/// </summary>
/// <param name="things">What keeps them.</param>
/// <param name="now">The world's time, in the game's own unit (<see cref="Time.Clock.Now"/>).</param>
/// <param name="rules">What the game decides about them.</param>
public sealed class Locks(Things things, Func<double> now, ILockRules rules)
{
    private readonly Dictionary<string, KeyLock> all = new(StringComparer.Ordinal);

    internal Things Things => things;
    internal ILockRules Rules => rules;
    internal double Now => now();

    /// <summary>What is done to lock and to unlock, in the game's words, by those who have the key. Left out, nobody can.</summary>
    public (Use Lock, Use Unlock)? Turns { get; init; }

    /// <summary>The lock that began with this thing. It is one and the same for whoever asks, so every door that has it is given this.</summary>
    /// <param name="thing">Which thing, by <see cref="Thing.Id"/>. It has the lock itself, whether it is here now or not.</param>
    public KeyLock Of(string thing)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(thing);
        if (!all.TryGetValue(thing, out KeyLock? its)) all[thing] = its = new KeyLock(this, thing);
        return its;
    }
}

/// <summary>
/// A lock, as a part of every door that has it. The game says who may pass, and each time anew. What this knows is whether
/// somebody has turned it, and what was tried on it in vain, so that a game can say whether another try makes sense. The ways
/// past it (a key, a pick, a spell, a knock) are uses that a game gives to whoever has them, and the odds are its own.
/// </summary>
public sealed class KeyLock : IHoldsShut, IOffersUses, IKeeps
{
    private readonly record struct Try(ActorId Who, string How, double With);

    private readonly Locks locks;
    private readonly List<Try> tries = [];
    private bool? turned;
    private double until = double.PositiveInfinity;
    private ulong seen;

    internal KeyLock(Locks locks, string id)
    {
        (this.locks, Id) = (locks, id);
        Verbs = locks.Turns is var (one, other) ? one.Verb == other.Verb ? [one.Verb] : [one.Verb, other.Verb] : [];
        Reload();
    }

    /// <summary>The thing it began with, by which a game knows whose lock it is and how hard.</summary>
    public string Id { get; }

    /// <summary>Whether it is locked now, for whoever may not pass.</summary>
    public bool Locked
    {
        get
        {
            Reload();
            return Turned ?? locks.Rules.IsLocked(this);
        }
    }

    /// <summary>Whether somebody has manually locked (true) or unlocked (false) this lock and that override still applies, or null when it follows its rules/schedule.</summary>
    public bool? ManualState
    {
        get
        {
            Reload();
            return Turned;
        }
    }

    /// <summary>World time when the current manual lock/unlock override expires, or <see cref="double.PositiveInfinity"/> when untouched or permanent.</summary>
    public double ManualUntil
    {
        get
        {
            Reload();
            return Turned is null ? double.PositiveInfinity : until;
        }
    }

    /// <summary>Whether somebody has locked or unlocked it and that still counts, or null when it is as the hours have it.</summary>
    private bool? Turned => locks.Now < until ? turned : null;

    /// <summary>
    /// Somebody has locked or unlocked it, with a key, a pick or a spell. Unlocked, it stops nobody, and what was tried on it
    /// is forgotten.
    /// </summary>
    /// <param name="locked">Whether it is locked now.</param>
    public void Turn(bool locked)
    {
        Reload();
        (turned, until) = (locked, locks.Rules.Until(this, locked));
        if (!locked) tries.Clear();
        Save();
    }

    /// <summary>Clears any active manual lock/unlock override so the lock immediately follows its rules/schedule again.</summary>
    public void ClearManual()
    {
        Reload();
        if (turned is null && double.IsPositiveInfinity(until)) return;
        (turned, until) = (null, double.PositiveInfinity);
        Save();
    }

    /// <summary>
    /// Whether it makes sense for someone to try this once more: they never have, or only with less than they have now. A
    /// failed try with a skill of 12 says that 12 isn't enough, until the lock has been opened.
    /// </summary>
    /// <param name="who">Who.</param>
    /// <param name="how">By what means.</param>
    /// <param name="with">How good the try is, however the game counts that: their skill, their strength, or the day on which they knock.</param>
    public bool IsWorthTrying(ActorId who, Verb how, double with)
    {
        ArgumentNullException.ThrowIfNull(how);
        Reload();
        foreach (Try one in tries) if (one.Who == who && one.How == how.Name) return with > one.With;
        return true;
    }

    /// <summary>Somebody has tried this in vain.</summary>
    /// <inheritdoc cref="IsWorthTrying"/>
    public void Failed(ActorId who, Verb how, double with)
    {
        ArgumentNullException.ThrowIfNull(how);
        Reload();
        int before = tries.FindIndex(one => one.Who == who && one.How == how.Name);
        if (before < 0) tries.Add(new Try(who, how.Name, with));
        else tries[before] = tries[before] with { With = Math.Max(with, tries[before].With) };
        Save();
    }

    public string? WhyShut(in Asking asking) => Locked && !locks.Rules.HasKey(asking, this) && !locks.Rules.LetsIn(asking, this) ? locks.Rules.Says(asking, this) : null;

    public IReadOnlyList<Verb> Verbs { get; }

    public void Offer(in Asking asking, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        if (locks.Turns is not var (toLock, toUnlock) || asking.Of.Actor.TryGet(out Openable? its) && !its.Shut) return;
        if (locks.Rules.HasKey(asking, this)) uses.Add(Locked ? toUnlock : toLock);
    }

    public string? Do(in Asking asking, Verb verb)
    {
        Turn(!Locked);
        return null;
    }

    public string Part => "lock";

    /// <summary>Only the thing it began with keeps it, however many doors have it.</summary>
    public string? KeptWith => Id;

    /// <summary>How it is turned and until when, and then each failed try: "unlocked 86400 3:pick=12".</summary>
    public string? Read()
    {
        Reload();
        if (Turned is null && tries.Count == 0) return null;
        string state = Turned switch { true => "locked", false => "unlocked", _ => "untouched" };
        return string.Join(' ', [state, Number(Turned is null ? double.PositiveInfinity : until), .. tries.Select(one => $"{one.Who.Value}:{one.How}={Number(one.With)}")]);

        static string Number(double number) => number.ToString("R", CultureInfo.InvariantCulture);
    }

    public void Restore(string kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        string[] words = kept.Split(' ');
        List<Try> read = [];
        foreach (string word in words.AsSpan(2))
        {
            (int who, int with) = (word.IndexOf(':'), word.LastIndexOf('='));
            read.Add(new Try(new ActorId(ulong.Parse(word.AsSpan(0, who), CultureInfo.InvariantCulture)), word[(who + 1)..with], double.Parse(word.AsSpan(with + 1), CultureInfo.InvariantCulture)));
        }
        (turned, until) = (words[0] switch { "locked" => true, "unlocked" => false, _ => null }, double.Parse(words[1], CultureInfo.InvariantCulture));
        tries.Clear();
        tries.AddRange(read);
        seen = locks.Things.KeptChanges;
    }

    /// <summary>While the thing it began with isn't here, what is kept of that thing says how it stands. It may have been forgotten or loaded since.</summary>
    private void Reload()
    {
        if (seen == locks.Things.KeptChanges) return;
        seen = locks.Things.KeptChanges;
        if (locks.Things.IsHere(Id)) return;
        if (locks.Things.KeptOf(Id, Part) is string kept)
            try
            {
                Restore(kept);
                return;
            }
            catch (Exception wrong)
            {
                locks.Things.Unread(Id, Part, wrong.Message);
            }
        (turned, until) = (null, double.PositiveInfinity);
        tries.Clear();
    }

    private void Save()
    {
        if (!locks.Things.IsHere(Id)) locks.Things.Keep(Id, Part, Read());
    }
}
