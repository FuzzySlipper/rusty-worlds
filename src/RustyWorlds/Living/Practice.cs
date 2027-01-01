using RustyWorlds.Actors;

namespace RustyWorlds.Living;

/// <summary>Whether a recorded skill use was an attempt (e.g. a miss or failed lockpick) or a success.</summary>
public enum PracticeOutcome
{
    Attempt,
    Success,
}

/// <summary>Why a skill practice use was not counted.</summary>
public enum PracticeRefusal
{
    None,

    /// <summary>The outcome or weight grants no practice credit under the skill's rule.</summary>
    NotQualifying,

    /// <summary>Minimum interval since the last accepted use has not elapsed.</summary>
    Cooldown,

    /// <summary>Rolling window cap (e.g. uses per minute) has been reached.</summary>
    RateLimited,

    /// <summary>Diminishing-returns curve reduced credit to zero.</summary>
    ZeroCredit,
}

/// <summary>
/// Per-skill cadence, weighting, and diminishing-returns rules supplied by the game.
/// Skill lists, level thresholds, and perks stay in the game.
/// </summary>
/// <param name="MinInterval">Minimum seconds between accepted uses for the same actor and skill (0 = no cooldown).</param>
/// <param name="MaxPerWindow">Maximum accepted uses within <paramref name="WindowSeconds"/> (0 = unlimited).</param>
/// <param name="WindowSeconds">Rolling window length in seconds (default 60 = per-minute cadence).</param>
/// <param name="AttemptWeight">Base credit for <see cref="PracticeOutcome.Attempt"/> (&lt;= 0 refuses attempts as non-qualifying).</param>
/// <param name="SuccessWeight">Base credit for <see cref="PracticeOutcome.Success"/> (&lt;= 0 refuses successes as non-qualifying).</param>
/// <param name="CountAttemptsTowardCadence">Whether accepted attempts consume cooldown and window cadence slots.</param>
public sealed record PracticeRule(
    double MinInterval = 0,
    int MaxPerWindow = 0,
    double WindowSeconds = 60,
    double AttemptWeight = 1.0,
    double SuccessWeight = 1.0,
    bool CountAttemptsTowardCadence = true)
{
    /// <summary>Default open rule: counts every attempt and success equally with no throttle.</summary>
    public static PracticeRule Default { get; } = new();

    /// <summary>
    /// Optional diminishing-returns multiplier hook given the actor's current skill view and the incoming outcome.
    /// Return a multiplier &gt;= 0 (e.g. 1.0 for full credit, 0.25 for diminished credit, 0.0 to refuse with <see cref="PracticeRefusal.ZeroCredit"/>).
    /// </summary>
    public Func<PracticeView, PracticeOutcome, double>? DiminishingReturns { get; init; }
}

/// <summary>Read-only snapshot of one actor's practice progress in one skill.</summary>
public readonly record struct PracticeView(
    int Attempts,
    int Successes,
    int QualifyingUses,
    double EffectiveUses,
    double? LastAcceptedAt,
    int UsesInWindow);

/// <summary>Outcome of calling <see cref="Practice.Record"/>.</summary>
public readonly record struct PracticeResult(
    bool Counted,
    PracticeRefusal Refusal,
    double Credit,
    int QualifyingUses,
    double EffectiveUses,
    double NextAllowedAt);

/// <summary>Saved practice state for one actor and skill.</summary>
public sealed record SkillPracticeState(
    ActorId Who,
    string Skill,
    int Attempts,
    int Successes,
    int QualifyingUses,
    double EffectiveUses,
    double? LastAcceptedAt = null,
    IReadOnlyList<double>? RecentAt = null);

/// <summary>Saved practice state for all actors and skills.</summary>
public sealed record PracticeState(IReadOnlyList<SkillPracticeState> Entries);

/// <summary>
/// Deterministic qualifying skill-use counter per actor and opaque skill key.
/// <para>Supports attempt vs. success weighting, minimum-interval cooldown, rolling per-minute/window cadence caps,
/// optional diminishing-returns hooks, and plain-value save/restore across time jumps. Once an <c>(ActorId, Skill)</c>
/// entry exists, recording allocates nothing on the heap.</para>
/// </summary>
public sealed class Practice
{
    private readonly PracticeRule defaultRule;
    private readonly Func<string, PracticeRule>? ruleFor;
    private readonly Dictionary<SkillKey, Entry> entries = [];

    private readonly record struct SkillKey(ActorId Who, string Skill);

    private sealed class Entry
    {
        internal int Attempts;
        internal int Successes;
        internal int QualifyingUses;
        internal double EffectiveUses;
        internal double? LastAcceptedAt;

        // Ring buffer of accepted timestamps within the rolling window (zero-alloc on steady state).
        private double[]? ring;
        private int head;
        internal int Count;

        internal double Oldest => Count > 0 ? ring![head] : double.PositiveInfinity;

        internal void Prune(double cutoff)
        {
            if (Count == 0 || ring is null) return;
            while (Count > 0 && ring[head] <= cutoff)
            {
                head++;
                if (head == ring.Length) head = 0;
                Count--;
            }
        }

        internal void Push(double at, int capacity)
        {
            if (capacity <= 0) return;
            if (ring is null || ring.Length < capacity)
            {
                double[] grown = new double[capacity];
                int keep = Math.Min(Count, capacity);
                int skip = Count - keep;
                for (int i = 0; i < keep; i++)
                    grown[i] = ring![(head + skip + i) % ring.Length];
                ring = grown;
                head = 0;
                Count = keep;
            }
            if (Count == capacity)
            {
                ring[head] = at;
                head++;
                if (head == ring.Length) head = 0;
            }
            else
            {
                int tail = (head + Count) % ring.Length;
                ring[tail] = at;
                Count++;
            }
        }

        internal double[]? CopyRecent()
        {
            if (Count == 0 || ring is null) return null;
            double[] copy = new double[Count];
            for (int i = 0; i < Count; i++)
                copy[i] = ring[(head + i) % ring.Length];
            return copy;
        }

        internal void RestoreRecent(IReadOnlyList<double>? recent)
        {
            if (recent is null || recent.Count == 0)
            {
                ring = null;
                head = 0;
                Count = 0;
                return;
            }
            ring = new double[recent.Count];
            for (int i = 0; i < recent.Count; i++) ring[i] = recent[i];
            head = 0;
            Count = recent.Count;
        }
    }

    /// <param name="defaultRule">Fallback rule when <paramref name="ruleFor"/> is null. Defaults to <see cref="PracticeRule.Default"/>.</param>
    /// <param name="ruleFor">Optional per-skill rule selector supplied by the game.</param>
    public Practice(PracticeRule? defaultRule = null, Func<string, PracticeRule>? ruleFor = null)
    {
        this.defaultRule = defaultRule ?? PracticeRule.Default;
        this.ruleFor = ruleFor;
    }

    /// <summary>Number of tracked <c>(actor, skill)</c> pairs.</summary>
    public int Count => entries.Count;

    /// <summary>
    /// Records one skill practice event at world time <paramref name="at"/> (in seconds).
    /// Evaluates attempt/success qualification, cooldown, rolling window cadence, and diminishing returns.
    /// </summary>
    public PracticeResult Record(ActorId who, string skill, PracticeOutcome outcome, double at, double weight = 1.0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skill);
        if (!double.IsFinite(at)) throw new ArgumentOutOfRangeException(nameof(at), "Timestamp must be finite.");
        if (!double.IsFinite(weight) || weight < 0) throw new ArgumentOutOfRangeException(nameof(weight), "Weight must be finite and non-negative.");

        PracticeRule rule = ruleFor?.Invoke(skill) ?? defaultRule;
        ValidateRule(rule);

        SkillKey key = new(who, skill);
        if (!entries.TryGetValue(key, out Entry? entry))
        {
            entry = new Entry();
            entries.Add(key, entry);
        }

        if (rule.MaxPerWindow > 0) entry.Prune(at - rule.WindowSeconds);

        double baseWeight = outcome == PracticeOutcome.Success ? rule.SuccessWeight : rule.AttemptWeight;
        if (baseWeight <= 0 || weight <= 0)
            return new(false, PracticeRefusal.NotQualifying, 0, entry.QualifyingUses, entry.EffectiveUses, at);

        bool checksCadence = outcome == PracticeOutcome.Success || rule.CountAttemptsTowardCadence;
        if (checksCadence)
        {
            double cooldownUntil = rule.MinInterval > 0 && entry.LastAcceptedAt is double last
                ? last + rule.MinInterval
                : double.NegativeInfinity;
            double windowUntil = rule.MaxPerWindow > 0 && entry.Count >= rule.MaxPerWindow
                ? entry.Oldest + rule.WindowSeconds
                : double.NegativeInfinity;

            bool inCooldown = at < cooldownUntil;
            bool rateLimited = at < windowUntil;
            if (inCooldown || rateLimited)
            {
                double readyAt = Math.Max(cooldownUntil, windowUntil);
                PracticeRefusal refusal = rateLimited && windowUntil >= cooldownUntil
                    ? PracticeRefusal.RateLimited
                    : inCooldown ? PracticeRefusal.Cooldown : PracticeRefusal.RateLimited;
                return new(false, refusal, 0, entry.QualifyingUses, entry.EffectiveUses, readyAt);
            }
        }

        PracticeView before = ViewOf(entry);
        double factor = rule.DiminishingReturns is { } curve ? curve(before, outcome) : 1.0;
        if (!double.IsFinite(factor) || factor < 0) factor = 0;

        double credit = baseWeight * weight * factor;
        if (credit <= 0)
            return new(false, PracticeRefusal.ZeroCredit, 0, entry.QualifyingUses, entry.EffectiveUses, at);

        if (outcome == PracticeOutcome.Success) entry.Successes++;
        else entry.Attempts++;
        entry.QualifyingUses++;
        entry.EffectiveUses += credit;

        double nextAllowed = at;
        if (checksCadence)
        {
            entry.LastAcceptedAt = at;
            if (rule.MinInterval > 0) nextAllowed = Math.Max(nextAllowed, at + rule.MinInterval);
            if (rule.MaxPerWindow > 0)
            {
                entry.Push(at, rule.MaxPerWindow);
                if (entry.Count >= rule.MaxPerWindow)
                    nextAllowed = Math.Max(nextAllowed, entry.Oldest + rule.WindowSeconds);
            }
        }

        return new(true, PracticeRefusal.None, credit, entry.QualifyingUses, entry.EffectiveUses, nextAllowed);
    }

    /// <summary>Returns the current view for <paramref name="who"/> and <paramref name="skill"/>, or zeroed defaults if untracked.</summary>
    public PracticeView Of(ActorId who, string skill, double? at = null) =>
        TryGet(who, skill, out PracticeView view, at) ? view : default;

    /// <summary>Looks up tracked practice state for <paramref name="who"/> and <paramref name="skill"/>.</summary>
    public bool TryGet(ActorId who, string skill, out PracticeView view, double? at = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skill);
        if (!entries.TryGetValue(new SkillKey(who, skill), out Entry? entry))
        {
            view = default;
            return false;
        }
        if (at is double now)
        {
            PracticeRule rule = ruleFor?.Invoke(skill) ?? defaultRule;
            if (rule.MaxPerWindow > 0 && rule.WindowSeconds > 0) entry.Prune(now - rule.WindowSeconds);
        }
        view = ViewOf(entry);
        return true;
    }

    /// <summary>
    /// Spends up to <paramref name="amount"/> from <see cref="PracticeView.EffectiveUses"/> (for example when a game advances a skill rank),
    /// preserving cadence throttle timestamps so spending does not bypass rate limits. Returns the amount actually spent.
    /// </summary>
    public double Spend(ActorId who, string skill, double amount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skill);
        if (!double.IsFinite(amount) || amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be finite and non-negative.");
        if (!entries.TryGetValue(new SkillKey(who, skill), out Entry? entry) || amount == 0) return 0;
        double spent = Math.Min(entry.EffectiveUses, amount);
        entry.EffectiveUses -= spent;
        return spent;
    }

    /// <summary>Clears tracked practice for one skill or all skills of <paramref name="who"/>.</summary>
    public void Reset(ActorId who, string? skill = null)
    {
        if (skill is not null)
        {
            entries.Remove(new SkillKey(who, skill));
            return;
        }
        Forget(who);
    }

    /// <summary>Removes all tracked practice entries for an actor who has left the world.</summary>
    public void Forget(ActorId who)
    {
        List<SkillKey>? remove = null;
        foreach (SkillKey key in entries.Keys)
            if (key.Who == who) (remove ??= []).Add(key);
        if (remove is null) return;
        for (int i = 0; i < remove.Count; i++) entries.Remove(remove[i]);
    }

    /// <summary>Reads deterministic plain-value state for saving.</summary>
    public PracticeState Read()
    {
        List<SkillPracticeState> list = new(entries.Count);
        foreach ((SkillKey key, Entry entry) in entries)
        {
            list.Add(new SkillPracticeState(
                key.Who,
                key.Skill,
                entry.Attempts,
                entry.Successes,
                entry.QualifyingUses,
                entry.EffectiveUses,
                entry.LastAcceptedAt,
                entry.CopyRecent()));
        }
        list.Sort(static (a, b) =>
        {
            int byActor = a.Who.Value.CompareTo(b.Who.Value);
            return byActor != 0 ? byActor : StringComparer.Ordinal.Compare(a.Skill, b.Skill);
        });
        return new PracticeState(list);
    }

    /// <summary>Restores practice state from a save, replacing all current entries.</summary>
    public void Restore(PracticeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        entries.Clear();
        if (state.Entries is null) return;
        for (int i = 0; i < state.Entries.Count; i++)
        {
            SkillPracticeState item = state.Entries[i] ?? throw new ArgumentException("Practice entry cannot be null.", nameof(state));
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Skill);
            Entry entry = new()
            {
                Attempts = item.Attempts,
                Successes = item.Successes,
                QualifyingUses = item.QualifyingUses,
                EffectiveUses = item.EffectiveUses,
                LastAcceptedAt = item.LastAcceptedAt,
            };
            entry.RestoreRecent(item.RecentAt);
            entries[new SkillKey(item.Who, item.Skill)] = entry;
        }
    }

    private static PracticeView ViewOf(Entry entry) =>
        new(entry.Attempts, entry.Successes, entry.QualifyingUses, entry.EffectiveUses, entry.LastAcceptedAt, entry.Count);

    private static void ValidateRule(PracticeRule rule)
    {
        if (!double.IsFinite(rule.MinInterval) || rule.MinInterval < 0)
            throw new ArgumentOutOfRangeException(nameof(rule), "MinInterval must be finite and non-negative.");
        if (rule.MaxPerWindow < 0)
            throw new ArgumentOutOfRangeException(nameof(rule), "MaxPerWindow must be non-negative.");
        if (rule.MaxPerWindow > 0 && (!double.IsFinite(rule.WindowSeconds) || rule.WindowSeconds <= 0))
            throw new ArgumentOutOfRangeException(nameof(rule), "WindowSeconds must be positive and finite when MaxPerWindow > 0.");
    }
}
