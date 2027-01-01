using System.Runtime.InteropServices;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;

namespace RustyWorlds.Politics;

/// <summary>What civic access a seat or its representative grants an actor.</summary>
public enum AccessLevel
{
    /// <summary>Freely admitted as a neutral, disguised, or sworn person.</summary>
    Tolerated,

    /// <summary>Neutrality is no longer tolerated: access requires a sworn and maintained loyalty oath.</summary>
    LoyaltyRequired,

    /// <summary>Refused civic access outright (persona non grata, enemy standing, broken oath, or witnessed hostile deed).</summary>
    Barred,
}

/// <summary>Why a seat or watcher reached a civic access verdict.</summary>
public enum AccessBasis
{
    /// <summary>No adverse notoriety, hostile coat, or political bar applies.</summary>
    Default,

    /// <summary>Judged by an unrecognized disguise/coat (<see cref="Uniforms.TakenSummary"/> or <see cref="PerceivedSide"/>) rather than the hidden actor's notoriety.</summary>
    Disguise,

    /// <summary>A sworn and maintained loyalty oath satisfied a <see cref="AccessLevel.LoyaltyRequired"/> gate.</summary>
    LoyaltyOath,

    /// <summary>Restricted or barred by what the seat or watcher knows the actor for (<see cref="Noticing.Knowledge"/> notoriety account).</summary>
    Notoriety,

    /// <summary>Restricted or barred by political standing (war, feud, hostile relation, regional persecution, or game rule).</summary>
    PoliticalStanding,

    /// <summary>Barred by a witnessed or reported hostile deed (<see cref="TakenKind.Deed"/> or <see cref="PerceivedSide.ByDeed"/>).</summary>
    WitnessedDeed,

    /// <summary>A broken loyalty oath removed access.</summary>
    OathBroken,
}

/// <summary>The state of an actor's loyalty oath to a seat.</summary>
public enum OathStatus
{
    /// <summary>Sworn and currently maintained (while before any <see cref="LoyaltyOath.ExpiresAt"/>).</summary>
    Maintained,

    /// <summary>Sworn previously, then breached or betrayed.</summary>
    Broken,

    /// <summary>Formally renounced or expired without breach.</summary>
    Lapsed,
}

/// <summary>One actor's loyalty oath record toward a seat.</summary>
public sealed record LoyaltyOath(
    string Subject,
    string Seat,
    OathStatus Status,
    double SwornAt,
    double? ExpiresAt = null,
    string? Terms = null,
    double? ChangedAt = null,
    string? Reason = null);

/// <summary>Save state for <see cref="CivicStanding"/> (notoriety and uniform beliefs live in <see cref="KnowledgeState"/>; political board state lives in <see cref="BoardSave"/>).</summary>
public sealed record CivicStandingState(IReadOnlyList<LoyaltyOath> Oaths);

/// <summary>
/// The civic access decision for an actor under a seat: permission level, basis, human-readable refusal/allowance reason,
/// perceived side, triggering notoriety mark, and whether a disguise, exposed identity, or loyalty oath decided it.
/// </summary>
public readonly record struct AccessVerdict(
    AccessLevel Level,
    AccessBasis Basis,
    string Reason,
    string? PerceivedSide = null,
    string? Mark = null,
    bool Disguised = false,
    bool IdentityExposed = false,
    bool OathHeld = false,
    Sure Sure = Sure.Certain)
{
    /// <summary>Whether civic access is currently permitted.</summary>
    public bool Allowed => Level == AccessLevel.Tolerated;
}

/// <summary>
/// What a game decides about how notoriety, political standing, disguises, and loyalty oaths gate civic access.
/// </summary>
public interface IStandingRules
{
    /// <summary>
    /// What civic access restriction <paramref name="seat"/> imposes on an actor known for <paramref name="mark"/>
    /// (from a <see cref="Noticing.Knowledge"/> notoriety account with optional <paramref name="againstSeat"/> and <paramref name="severity"/>).
    /// Return <see cref="AccessLevel.Tolerated"/> if this seat does not penalize <paramref name="mark"/>.
    /// </summary>
    AccessLevel OnNotoriety(string seat, string subject, string mark, string? againstSeat, double? severity, Sure sure);

    /// <summary>
    /// Reason string for a notoriety-based restriction, for UI and refusals. Return a cached/constant string to keep hot queries allocation-free.
    /// </summary>
    string NotorietyReason(string seat, string mark, AccessLevel level) => level switch
    {
        AccessLevel.LoyaltyRequired => "notoriety: sworn loyalty required",
        AccessLevel.Barred => "persona non grata",
        _ => "tolerated",
    };

    /// <summary>
    /// The <see cref="Noticing.Knowledge"/> holder id representing <paramref name="seat"/>'s shared memory (e.g. notices,
    /// court records, newspapers). Defaults to <paramref name="seat"/>. Return null to check only the specific watcher.
    /// </summary>
    string? SeatHolder(string seat) => seat;

    /// <summary>
    /// Minimum certainty a notoriety account must retain (after fading) for <paramref name="seat"/> to act on it.
    /// Defaults to <see cref="Sure.Fairly"/> so <see cref="Sure.Hardly"/> rumors do not gate access.
    /// </summary>
    Sure MinimumNotorietySure(string seat) => Sure.Fairly;

    /// <summary>
    /// The actor's true side/seat id (used when undisguised or exposed), or null if unaffiliated.
    /// When null and <see cref="Uniforms"/> is wired into <see cref="CivicStanding"/>, falls back to <see cref="IUniformRules.TrueSideOf"/>.
    /// </summary>
    string? TrueSideOf(string subject) => null;

    /// <summary>
    /// Optional game override for civic access granted by <paramref name="seat"/> to someone belonging to (or taken for)
    /// <paramref name="otherSide"/>, optionally inside <paramref name="region"/>. Return null to let <see cref="CivicStanding"/>
    /// derive standing from the <see cref="Board"/> (or default to <see cref="AccessLevel.Tolerated"/> when no board is attached).
    /// </summary>
    AccessLevel? SideAccess(string seat, string otherSide, string? region = null) => null;

    /// <summary>
    /// How a <see cref="Board"/> relation score between <paramref name="seat"/> and <paramref name="otherSide"/> maps to
    /// civic access when not already barred by war, feud, or regional persecution. Defaults to <see cref="AccessLevel.Barred"/>
    /// at or below <see cref="Supply.Hostile"/> (-2) and <see cref="AccessLevel.Tolerated"/> otherwise.
    /// </summary>
    AccessLevel RelationAccess(string seat, string otherSide, int relation) =>
        relation <= Supply.Hostile ? AccessLevel.Barred : AccessLevel.Tolerated;

    /// <summary>Reason string when political/faction standing restricts or bars access.</summary>
    string SideReason(string seat, string otherSide, AccessLevel level, bool disguised) => level switch
    {
        AccessLevel.Barred => disguised ? "hostile uniform" : "hostile faction standing",
        AccessLevel.LoyaltyRequired => disguised ? "uniform requires sworn loyalty" : "faction standing requires sworn loyalty",
        _ => "tolerated",
    };

    /// <summary>
    /// Whether <paramref name="seat"/> accepts a maintained loyalty oath sworn to <paramref name="swornSeat"/>.
    /// Defaults to exact match (<paramref name="seat"/> == <paramref name="swornSeat"/>).
    /// </summary>
    bool AcceptsOathTo(string seat, string swornSeat) => string.Equals(seat, swornSeat, StringComparison.Ordinal);

    /// <summary>
    /// Access level imposed when <paramref name="subject"/> has a <see cref="OathStatus.Broken"/> oath to <paramref name="seat"/>,
    /// or null to only remove the oath override without adding an oathbreaker bar. Defaults to <see cref="AccessLevel.Barred"/>.
    /// </summary>
    AccessLevel? BrokenOathLevel(string seat, string subject, LoyaltyOath oath) => AccessLevel.Barred;

    /// <summary>
    /// Whether <paramref name="watcher"/>'s perception (<paramref name="taken"/>) counts as an unrecognized disguise that
    /// conceals <paramref name="subject"/>'s true identity and notoriety.
    /// By default, wearing a clean uniform of another side (<see cref="TakenKind.Side"/> via <see cref="TakenReason.Clothes"/>,
    /// distinct from <paramref name="trueSide"/>) bypasses hidden notoriety until face recognition, clothes-change spotting, or a witnessed deed.
    /// </summary>
    bool IsDisguised(string watcher, string subject, in TakenAs taken, string? trueSide) =>
        taken.Kind == TakenKind.Side
        && taken.Reason == TakenReason.Clothes
        && !string.IsNullOrEmpty(taken.Side)
        && !string.Equals(taken.Side, trueSide, StringComparison.Ordinal);
}

/// <summary>
/// Links what a faction/seat knows an actor for (<see cref="Noticing.Knowledge"/> notoriety accounts), political standing
/// (<see cref="Board"/>), sworn loyalty oaths, and disguise recognition (<see cref="Uniforms"/> / <see cref="PerceivedSide"/>)
/// into one domain-neutral civic access decision.
/// <para>Hot <see cref="Evaluate(string, string, double, string?, string?)"/> and <see cref="HasMaintainedOath"/> queries
/// perform zero heap allocations in steady state.</para>
/// </summary>
public sealed class CivicStanding(Knowledge knowledge, IStandingRules rules, Uniforms? uniforms = null, Board? board = null)
{
    private const string MatterPrefix = "notoriety:";
    private const string ReasonTolerated = "tolerated";
    private const string ReasonDisguiseTolerated = "tolerated in disguise";
    private const string ReasonLoyaltyOath = "sworn loyalty maintained";
    private const string ReasonOathBroken = "loyalty oath broken";
    private const string ReasonWitnessedDeed = "witnessed hostile deed";
    private const string ReasonAtWar = "at war";
    private const string ReasonInFeud = "in feud";
    private const string ReasonPersecuted = "persecuted in region";

    private readonly Dictionary<string, string> notorietyMatters = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Subject, string Seat), LoyaltyOath> oaths = [];
    private readonly Dictionary<string, List<LoyaltyOath>> oathsBySubject = new(StringComparer.Ordinal);

    public Knowledge Knowledge => knowledge;
    public IStandingRules Rules => rules;
    public Uniforms? Uniforms => uniforms;
    public Board? Board => board;

    // --- Account classification & construction helpers ---

    /// <summary>Whether <paramref name="account"/> is a notoriety account created for <see cref="CivicStanding"/>.</summary>
    public static bool IsNotorietyMatter(Account account) => account.Matter.StartsWith(MatterPrefix, StringComparison.Ordinal);

    /// <summary>Cached <see cref="Account.Matter"/> key ("notoriety:&lt;subject&gt;") for <paramref name="subject"/> (zero allocation after first lookup).</summary>
    public string NotorietyMatterOf(string subject)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ref string? cached = ref CollectionsMarshal.GetValueRefOrAddDefault(notorietyMatters, subject, out bool exists);
        if (!exists) cached = MatterPrefix + subject;
        return cached!;
    }

    /// <summary>
    /// Builds a notoriety <see cref="Account"/> ready for <see cref="Knowledge.Learns"/>, <see cref="Noticing.Noticing.Shows"/>, or <see cref="SpreadNotoriety"/>.
    /// <paramref name="mark"/> is the game's notoriety tag (e.g. "high-magic", "wanted-theft", "regicide").
    /// </summary>
    public Account NotorietyAccount(
        string subject,
        string mark,
        double at,
        string? againstSeat = null,
        double? severity = null,
        Spot? where = null,
        long? happening = null,
        Sure sure = Sure.Certain)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentException.ThrowIfNullOrEmpty(mark);
        return new(NotorietyMatterOf(subject), mark)
        {
            By = subject,
            Who = againstSeat,
            Much = severity,
            At = at,
            Where = where,
            Happening = happening,
            Sure = sure,
        };
    }

    /// <summary>Records firsthand or reasoned notoriety in <see cref="Knowledge"/> for <paramref name="holder"/> (a watcher or a seat's institutional holder).</summary>
    public Learned RecordNotoriety(
        string holder,
        string subject,
        string mark,
        double at,
        string? againstSeat = null,
        double? severity = null,
        Spot? where = null,
        long? happening = null,
        How how = How.Saw,
        Sure sure = Sure.Certain)
    {
        ArgumentException.ThrowIfNullOrEmpty(holder);
        return knowledge.Learns(holder, NotorietyAccount(subject, mark, at, againstSeat, severity, where, happening, sure), how, at);
    }

    /// <summary>
    /// Propagates an existing notoriety account from <paramref name="fromHolder"/> to <paramref name="toHolder"/> through
    /// <see cref="Knowledge.Hears"/>, applying <see cref="IKnowingRules.Trusts"/> certainty and fading rules.
    /// </summary>
    public Learned? SpreadNotoriety(string toHolder, string fromHolder, Account account, double at, How how = How.Told)
    {
        ArgumentException.ThrowIfNullOrEmpty(toHolder);
        ArgumentException.ThrowIfNullOrEmpty(fromHolder);
        ArgumentNullException.ThrowIfNull(account);
        return knowledge.Hears(toHolder, fromHolder, account, how, at);
    }

    /// <summary>Plain-English half-sentence for a notoriety account, suitable for <see cref="IKnowingRules.Say"/>. Returns null for non-notoriety accounts.</summary>
    public static string? Say(Account account, IKnowingRules? knowing = null)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (!IsNotorietyMatter(account)) return null;
        string subject = account.By is string by ? (knowing is not null ? knowing.Name(by) : by) : account.Matter[MatterPrefix.Length..];
        if (account.Who is string against)
        {
            string target = knowing is not null ? knowing.Name(against) : against;
            return $"{subject} is known for {account.What} against {target}";
        }
        return $"{subject} is known for {account.What}";
    }

    // --- Loyalty oaths ---

    /// <summary>Records or renews a maintained loyalty oath from <paramref name="subject"/> to <paramref name="seat"/>.</summary>
    public LoyaltyOath SwearLoyalty(string subject, string seat, double at, double? expiresAt = null, string? terms = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentException.ThrowIfNullOrEmpty(seat);
        LoyaltyOath oath = new(subject, seat, OathStatus.Maintained, at, expiresAt, terms);
        PutOath(oath);
        return oath;
    }

    /// <summary>Renews an existing active maintained loyalty oath (e.g. extending <paramref name="expiresAt"/>). Returns false if no active maintained oath exists at <paramref name="at"/>.</summary>
    public bool RenewLoyalty(string subject, string seat, double at, double? expiresAt = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentException.ThrowIfNullOrEmpty(seat);
        if (!oaths.TryGetValue((subject, seat), out LoyaltyOath? existing) || !IsActive(existing, at)) return false;
        PutOath(existing with { ExpiresAt = expiresAt, ChangedAt = at });
        return true;
    }

    /// <summary>Marks <paramref name="subject"/>'s oath to <paramref name="seat"/> as <see cref="OathStatus.Broken"/>. Returns false if no oath existed.</summary>
    public bool BreakLoyalty(string subject, string seat, double at, string? reason = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentException.ThrowIfNullOrEmpty(seat);
        if (!oaths.TryGetValue((subject, seat), out LoyaltyOath? existing)) return false;
        PutOath(existing with { Status = OathStatus.Broken, ChangedAt = at, Reason = reason });
        return true;
    }

    /// <summary>Marks <paramref name="subject"/>'s oath to <paramref name="seat"/> as <see cref="OathStatus.Lapsed"/> without breach. Returns false if no oath existed.</summary>
    public bool RenounceLoyalty(string subject, string seat, double at, string? reason = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentException.ThrowIfNullOrEmpty(seat);
        if (!oaths.TryGetValue((subject, seat), out LoyaltyOath? existing)) return false;
        PutOath(existing with { Status = OathStatus.Lapsed, ChangedAt = at, Reason = reason });
        return true;
    }

    /// <summary>Returns the current oath record between <paramref name="subject"/> and <paramref name="seat"/>, if any.</summary>
    public LoyaltyOath? OathOf(string subject, string seat)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentException.ThrowIfNullOrEmpty(seat);
        return oaths.GetValueOrDefault((subject, seat));
    }

    /// <summary>Whether <paramref name="subject"/> currently maintains an unexpired oath accepted by <paramref name="seat"/> (zero allocation).</summary>
    public bool HasMaintainedOath(string subject, string seat, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentException.ThrowIfNullOrEmpty(seat);
        if (oaths.TryGetValue((subject, seat), out LoyaltyOath? direct) && IsActive(direct, at) && rules.AcceptsOathTo(seat, direct.Seat))
            return true;
        if (!oathsBySubject.TryGetValue(subject, out List<LoyaltyOath>? list)) return false;
        ReadOnlySpan<LoyaltyOath> span = CollectionsMarshal.AsSpan(list);
        for (int i = 0; i < span.Length; i++)
        {
            LoyaltyOath oath = span[i];
            if (IsActive(oath, at) && rules.AcceptsOathTo(seat, oath.Seat)) return true;
        }
        return false;
    }

    // --- Access evaluation (zero allocations in steady state) ---

    /// <summary>
    /// Evaluates civic access for <paramref name="subject"/> under <paramref name="seat"/> at clock time <paramref name="at"/>,
    /// optionally as perceived by <paramref name="watcher"/> (using <see cref="Uniforms"/> for disguise bypass / face recognition / deeds)
    /// and optionally inside <paramref name="region"/> (for regional political conditions such as <see cref="ConditionKind.Persecution"/>).
    /// </summary>
    public AccessVerdict Evaluate(string seat, string subject, double at, string? watcher = null, string? region = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(seat);
        ArgumentException.ThrowIfNullOrEmpty(subject);

        string? trueSide = rules.TrueSideOf(subject) ?? uniforms?.Rules.TrueSideOf(subject);
        bool identityExposed = false;

        if (watcher is not null && uniforms is not null)
        {
            TakenAs taken = uniforms.TakenSummary(watcher, subject, at);
            if (taken.Kind == TakenKind.Deed && taken.Attitude == Attitude.Hostile)
                return new(AccessLevel.Barred, AccessBasis.WitnessedDeed, ReasonWitnessedDeed, PerceivedSide: taken.Side, Disguised: false, IdentityExposed: true, Sure: taken.Sure);

            if (rules.IsDisguised(watcher, subject, in taken, trueSide))
                return EvaluateDisguise(seat, taken.Side, region, taken.Sure);

            identityExposed = taken.Reason is TakenReason.KnownFace or TakenReason.SawChange or TakenReason.SeenCloseBefore;
        }

        return EvaluateTrueIdentity(seat, subject, trueSide, at, watcher, region, identityExposed);
    }

    /// <summary>
    /// Evaluates civic access using a caller-supplied <see cref="PerceivedSide"/> (such as from <see cref="Sides.TakenFor"/>)
    /// when a game integrates directly with <see cref="Sides"/> rather than <see cref="Uniforms"/>.
    /// </summary>
    public AccessVerdict Evaluate(string seat, string subject, double at, PerceivedSide? perceived, string? region = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(seat);
        ArgumentException.ThrowIfNullOrEmpty(subject);

        string? trueSide = rules.TrueSideOf(subject) ?? uniforms?.Rules.TrueSideOf(subject);
        bool identityExposed = false;

        if (perceived is PerceivedSide seen)
        {
            if (seen.Attitude == Attitude.Hostile)
                return new(AccessLevel.Barred, AccessBasis.WitnessedDeed, ReasonWitnessedDeed, PerceivedSide: seen.Side, Disguised: false, IdentityExposed: true);

            if (!seen.IdentityExposed && !string.IsNullOrEmpty(seen.Side) && !string.Equals(seen.Side, trueSide, StringComparison.Ordinal))
                return EvaluateDisguise(seat, seen.Side, region, Sure.Certain);

            identityExposed = seen.IdentityExposed;
        }

        return EvaluateTrueIdentity(seat, subject, trueSide, at, watcher: null, region, identityExposed);
    }

    // --- Save / restore ---

    /// <summary>Snapshot of loyalty oaths for a save.</summary>
    public CivicStandingState Read()
    {
        List<LoyaltyOath> list = new(oaths.Count);
        foreach (LoyaltyOath oath in oaths.Values) list.Add(oath);
        list.Sort(static (a, b) =>
        {
            int bySubject = string.CompareOrdinal(a.Subject, b.Subject);
            return bySubject != 0 ? bySubject : string.CompareOrdinal(a.Seat, b.Seat);
        });
        return new(list);
    }

    /// <summary>Restores loyalty oaths from a save.</summary>
    public void Restore(CivicStandingState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        oaths.Clear();
        oathsBySubject.Clear();
        for (int i = 0; i < state.Oaths.Count; i++) PutOath(state.Oaths[i]);
    }

    // --- Internal evaluation helpers ---

    private AccessVerdict EvaluateDisguise(string seat, string? perceivedSide, string? region, Sure sure)
    {
        if (string.IsNullOrEmpty(perceivedSide))
            return new(AccessLevel.Tolerated, AccessBasis.Disguise, ReasonDisguiseTolerated, PerceivedSide: null, Disguised: true, IdentityExposed: false, Sure: sure);

        AccessLevel sideLevel = EvaluateSide(seat, perceivedSide, region, disguised: true, out string reason);
        if (sideLevel == AccessLevel.Tolerated) reason = ReasonDisguiseTolerated;
        return new(sideLevel, AccessBasis.Disguise, reason, PerceivedSide: perceivedSide, Disguised: true, IdentityExposed: false, Sure: sure);
    }

    private AccessVerdict EvaluateTrueIdentity(string seat, string subject, string? trueSide, double at, string? watcher, string? region, bool identityExposed)
    {
        AccessLevel worstLevel = AccessLevel.Tolerated;
        AccessBasis worstBasis = AccessBasis.Default;
        string worstReason = ReasonTolerated;
        string? worstMark = null;
        Sure worstSure = Sure.Certain;

        // 1. Broken oath check (direct oath to this seat or any accepted patron seat).
        if (FindBrokenOath(subject, seat, at) is LoyaltyOath broken && rules.BrokenOathLevel(seat, subject, broken) is AccessLevel brokenLevel && brokenLevel > worstLevel)
        {
            worstLevel = brokenLevel;
            worstBasis = AccessBasis.OathBroken;
            worstReason = ReasonOathBroken;
        }

        // 2. Scan unfaded notoriety accounts in Knowledge (institutional seat holder + specific watcher).
        string matter = NotorietyMatterOf(subject);
        NotorietyScan scan = new()
        {
            Rules = rules,
            Seat = seat,
            Subject = subject,
            MinSure = rules.MinimumNotorietySure(seat),
            Level = AccessLevel.Tolerated,
            Sure = Sure.Hardly,
        };
        string? seatHolder = rules.SeatHolder(seat);
        if (!string.IsNullOrEmpty(seatHolder)) knowledge.ForMatter(seatHolder, matter, at, ref scan, ScanNotoriety);
        if (!string.IsNullOrEmpty(watcher) && !string.Equals(watcher, seatHolder, StringComparison.Ordinal))
            knowledge.ForMatter(watcher, matter, at, ref scan, ScanNotoriety);

        if (scan.Level > worstLevel)
        {
            worstLevel = scan.Level;
            worstBasis = AccessBasis.Notoriety;
            worstMark = scan.Mark;
            worstSure = scan.Sure;
            worstReason = rules.NotorietyReason(seat, scan.Mark!, scan.Level);
        }

        // 3. Political standing of the actor's true side (war, feud, hostile relation, regional persecution, or game rule).
        if (!string.IsNullOrEmpty(trueSide))
        {
            AccessLevel sideLevel = EvaluateSide(seat, trueSide, region, disguised: false, out string sideReason);
            if (sideLevel > worstLevel)
            {
                worstLevel = sideLevel;
                worstBasis = AccessBasis.PoliticalStanding;
                worstReason = sideReason;
                worstMark = null;
                worstSure = Sure.Certain;
            }
        }

        // 4. Maintained loyalty oath overrides LoyaltyRequired (but never overrides Barred or WitnessedDeed).
        bool oathHeld = HasMaintainedOath(subject, seat, at);
        if (worstLevel == AccessLevel.LoyaltyRequired && oathHeld)
            return new(AccessLevel.Tolerated, AccessBasis.LoyaltyOath, ReasonLoyaltyOath, PerceivedSide: trueSide, Mark: worstMark, Disguised: false, IdentityExposed: identityExposed, OathHeld: true, Sure: worstSure);

        return new(worstLevel, worstBasis, worstReason, PerceivedSide: trueSide, Mark: worstMark, Disguised: false, IdentityExposed: identityExposed, OathHeld: oathHeld, Sure: worstSure);
    }

    private AccessLevel EvaluateSide(string seat, string otherSide, string? region, bool disguised, out string reason)
    {
        if (rules.SideAccess(seat, otherSide, region) is AccessLevel explicitLevel)
        {
            reason = rules.SideReason(seat, otherSide, explicitLevel, disguised);
            return explicitLevel;
        }

        if (string.Equals(seat, otherSide, StringComparison.Ordinal) || board is null || !board.HasSeat(seat))
        {
            reason = ReasonTolerated;
            return AccessLevel.Tolerated;
        }

        // Active war between seat and otherSide (or their war sides).
        IReadOnlyList<War> wars = board.Wars;
        for (int i = 0; i < wars.Count; i++)
        {
            War war = wars[i];
            string? seatSide = war.Side(seat);
            if (seatSide is null) continue;
            string? otherWarSide = war.Side(otherSide);
            if (otherWarSide is not null && !string.Equals(seatSide, otherWarSide, StringComparison.Ordinal))
            {
                reason = disguised ? rules.SideReason(seat, otherSide, AccessLevel.Barred, true) : ReasonAtWar;
                return AccessLevel.Barred;
            }
        }

        // Active feud between seat and otherSide.
        IReadOnlyList<Feud> feuds = board.Feuds;
        for (int i = 0; i < feuds.Count; i++)
        {
            if (feuds[i].Between(seat, otherSide))
            {
                reason = disguised ? rules.SideReason(seat, otherSide, AccessLevel.Barred, true) : ReasonInFeud;
                return AccessLevel.Barred;
            }
        }

        // Regional persecution targeting otherSide.
        if (!string.IsNullOrEmpty(region) && board.HasRegion(region))
        {
            List<RegionCondition> conditions = board.Region(region).Conditions;
            ReadOnlySpan<RegionCondition> span = CollectionsMarshal.AsSpan(conditions);
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i].Kind == ConditionKind.Persecution && string.Equals(span[i].Detail, otherSide, StringComparison.Ordinal))
                {
                    reason = disguised ? rules.SideReason(seat, otherSide, AccessLevel.Barred, true) : ReasonPersecuted;
                    return AccessLevel.Barred;
                }
            }
        }

        // Diplomatic relation score on the board.
        if (board.HasSeat(otherSide))
        {
            AccessLevel level = rules.RelationAccess(seat, otherSide, board.Relation(seat, otherSide));
            reason = rules.SideReason(seat, otherSide, level, disguised);
            return level;
        }

        reason = ReasonTolerated;
        return AccessLevel.Tolerated;
    }

    private LoyaltyOath? FindBrokenOath(string subject, string seat, double at)
    {
        if (oaths.TryGetValue((subject, seat), out LoyaltyOath? direct))
        {
            if (direct.Status == OathStatus.Broken) return direct;
            if (IsActive(direct, at)) return null;
        }
        if (!oathsBySubject.TryGetValue(subject, out List<LoyaltyOath>? list)) return null;
        ReadOnlySpan<LoyaltyOath> span = CollectionsMarshal.AsSpan(list);
        for (int i = 0; i < span.Length; i++)
        {
            LoyaltyOath oath = span[i];
            if (oath.Status == OathStatus.Broken && rules.AcceptsOathTo(seat, oath.Seat)) return oath;
        }
        return null;
    }

    private static bool IsActive(LoyaltyOath oath, double at) =>
        oath.Status == OathStatus.Maintained && (oath.ExpiresAt is null || at < oath.ExpiresAt.Value);

    private void PutOath(LoyaltyOath oath)
    {
        oaths[(oath.Subject, oath.Seat)] = oath;
        List<LoyaltyOath> list = CollectionsMarshal.GetValueRefOrAddDefault(oathsBySubject, oath.Subject, out _) ??= [];
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Seat, oath.Seat, StringComparison.Ordinal))
            {
                list[i] = oath;
                return;
            }
        }
        list.Add(oath);
    }

    private struct NotorietyScan
    {
        internal IStandingRules Rules;
        internal string Seat;
        internal string Subject;
        internal Sure MinSure;
        internal AccessLevel Level;
        internal string? Mark;
        internal Sure Sure;
        internal double At;
    }

    private static readonly Knowledge.MatterVisitor<NotorietyScan> ScanNotoriety =
        static (ref NotorietyScan scan, Learned learned, double accountAt, double freshAt, double fadedGiveOrTake, Sure fadedSure) =>
        {
            if (fadedSure < scan.MinSure) return;
            Account acc = learned.Account;
            if (acc.By is not null && !string.Equals(acc.By, scan.Subject, StringComparison.Ordinal)) return;
            AccessLevel level = scan.Rules.OnNotoriety(scan.Seat, scan.Subject, acc.What, acc.Who, acc.Much, fadedSure);
            if (level > scan.Level || (level == scan.Level && level > AccessLevel.Tolerated && (fadedSure > scan.Sure || (fadedSure == scan.Sure && accountAt > scan.At))))
            {
                scan.Level = level;
                scan.Mark = acc.What;
                scan.Sure = fadedSure;
                scan.At = accountAt;
            }
        };
}
