using System.Runtime.InteropServices;
using System.Text;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;

namespace RustyWorlds.Noticing;

/// <summary>One worn piece that says which side it belongs to, and how much of a uniform it counts for.</summary>
/// <param name="Side">Whose side this piece belongs to, by the game's name for it.</param>
/// <param name="Weight">How much it counts toward being taken for that side, against <see cref="IUniformRules.Enough"/> (usually 1).</param>
/// <param name="Label">Short word for the piece in plain language, such as "coat", "cap" or "sash".</param>
public readonly record struct UniformPiece(string Side, float Weight, string Label);

/// <summary>What somebody's worn clothes show in themselves, before distance, light or smoke.</summary>
public enum DressKind
{
    /// <summary>No piece that belongs to any side.</summary>
    None,

    /// <summary>Some piece of one side, not enough to be taken cleanly for them.</summary>
    Partial,

    /// <summary>Pieces of more than one side at once.</summary>
    Mixed,

    /// <summary>Enough pieces of one side to be taken for them.</summary>
    Uniform,
}

/// <summary>What somebody's worn clothes amount to objectively, and which pieces say so.</summary>
public readonly record struct DressAppearance(
    DressKind Kind,
    string? Side,
    float Total,
    float Enough,
    IReadOnlyList<UniformPiece> Pieces)
{
    /// <summary>Nothing worn that belongs to any side.</summary>
    public static DressAppearance Empty(float enough = 1f) => new(DressKind.None, null, 0f, enough, []);

    /// <summary>The piece labels joined as plain prose: "coat", "coat and cap", "coat, cap and sash".</summary>
    public string PiecesText => Uniforms.JoinLabels(Pieces);

    /// <summary>
    /// One short line saying what these clothes show, for the player's pack or screen:
    /// "The Watch: coat, cap and sash", "Partly The Watch: coat", "Mixed: coat and cap", or null when wearing nothing of any side.
    /// </summary>
    public string? Describe(Func<string, string>? sideName = null)
    {
        if (Kind == DressKind.None || Pieces.Count == 0) return null;
        string labels = PiecesText;
        string side = Side is null ? "" : sideName is not null ? sideName(Side) : Side;
        return Kind switch
        {
            DressKind.Uniform => labels.Length > 0 ? $"{side}: {labels}" : side,
            DressKind.Partial => labels.Length > 0 ? $"Partly {side}: {labels}" : $"Partly {side}",
            DressKind.Mixed => labels.Length > 0 ? $"Mixed: {labels}" : "Mixed",
            _ => null,
        };
    }
}

/// <summary>What somebody can make out of another's clothes from where they stand.</summary>
public enum AppearanceRead
{
    /// <summary>Too far, dark, or obscured by smoke to make out what their clothes say.</summary>
    Unclear,

    /// <summary>Wearing nothing that belongs to any side.</summary>
    Nobody,

    /// <summary>Wearing only part of a uniform, or pieces of more than one side.</summary>
    Unsure,

    /// <summary>Wearing enough of one side's clothes to be taken for them.</summary>
    Uniform,
}

/// <summary>One reading of clothes from a distance, light level, and air clarity, without needing <see cref="Knowledge"/>.</summary>
public readonly record struct PerceivedDress(
    AppearanceRead Read,
    string? Side,
    Sure Sure,
    float Clarity,
    bool Detail);

/// <summary>What kind of conclusion a watcher currently holds about a subject's side.</summary>
public enum TakenKind
{
    /// <summary>Never seen or heard of; no belief yet.</summary>
    Unknown,

    /// <summary>Taken for nobody's side (plain clothes, or known face without a side).</summary>
    Nobody,

    /// <summary>Unsure: partial or mixed clothes, unclear sight, or caught changing out of plain clothes.</summary>
    Unsure,

    /// <summary>Taken for a specific side (by clothes, known face, or previous side before changing).</summary>
    Side,

    /// <summary>Overridden directly by a witnessed or told deed (such as turning hostile after striking one of theirs).</summary>
    Deed,
}

/// <summary>Why a watcher currently takes a subject for that side or attitude.</summary>
public enum TakenReason
{
    NeverSeen,
    NotByClothes,
    Unclear,
    Clothes,
    PartialClothes,
    MixedClothes,
    SawChange,
    SeenCloseBefore,
    KnownFace,
    Deed,
}

/// <summary>Whom one person takes another for right now, why, how sure they are, and the backing entry in <see cref="Knowledge"/> when any.</summary>
public readonly record struct TakenAs(
    TakenKind Kind,
    string? Side,
    TakenReason Reason,
    Attitude? Attitude,
    Sure Sure,
    Learned? Learned);

/// <summary>What a game decides about uniform pieces, who judges or is judged by clothes, clarity, face memory, and deeds.</summary>
public interface IUniformRules
{
    /// <summary>What worn thing counts toward a side, or null when it belongs to no side.</summary>
    UniformPiece? PieceOf(in Lot lot);

    /// <summary>All that <paramref name="subject"/> wears right now, or empty when they wear nothing.</summary>
    IReadOnlyList<Worn> WornBy(string subject);

    /// <summary>What <paramref name="subject"/>'s true side actually is (used when their face is known, and for a watcher's own side against a deed), or null.</summary>
    string? TrueSideOf(string subject);

    /// <summary>What <paramref name="side"/> thinks of <paramref name="other"/>, one way: the same table given to <see cref="Sides"/>.</summary>
    Attitude Between(string side, string other) => string.Equals(side, other, StringComparison.Ordinal) ? Attitude.Friendly : Attitude.Neutral;

    /// <summary>What a side is called in prose (for <see cref="Uniforms.WearingAsLine"/> and developer text).</summary>
    string SideName(string side) => side;

    /// <summary>Total uniform weight needed to be taken cleanly for a side. Defaults to 1.</summary>
    float Enough => 1f;

    /// <summary>Whether <paramref name="subject"/> is judged by clothes (people in coats) rather than known straight by real side (animals, skeletons, turrets).</summary>
    bool JudgedByClothes(string subject) => true;

    /// <summary>Whether <paramref name="watcher"/> judges others by clothes and knowledge (guards, soldiers) rather than straight by real side (the player, animals).</summary>
    bool JudgesByClothes(string watcher) => true;

    /// <summary>Whether <paramref name="watcher"/> knows <paramref name="subject"/>'s face, and therefore knows them in any coat.</summary>
    bool KnowsFace(string watcher, string subject) => false;

    /// <summary>How clearly clothes can be made out at <paramref name="metres"/> with <paramref name="light"/> (0..1) and <paramref name="through"/> (0..1, 1 = clear air, 0 = opaque smoke).</summary>
    float Clarity(float metres, float light, float through) => Uniforms.Clarity(metres, light, through);

    /// <summary>Minimum clarity to make out whose side a uniform shows (<see cref="Sure.Fairly"/>). Below this it is <see cref="AppearanceRead.Unclear"/>.</summary>
    float SideClarity => Uniforms.DefaultSideClarity;

    /// <summary>Minimum clarity to make out individual pieces cleanly (<see cref="Sure.Certain"/>).</summary>
    float DetailClarity => Uniforms.DefaultDetailClarity;

    /// <summary>Minimum clarity to recognize a face up close for short-term unmasked memory.</summary>
    float FaceClarity => Uniforms.DefaultFaceClarity;

    /// <summary>Within how many metres a clear look remembers a stranger's face for <see cref="RemembersCloseFor"/>.</summary>
    float CloseFaceMetres => Uniforms.DefaultCloseFaceMetres;

    /// <summary>
    /// Within how many seconds of their last clear look a change of clothes counts as changing right before their eyes.
    /// Set to 0 to disable automatic change detection in <see cref="Uniforms.Observe"/>.
    /// </summary>
    double SawChangeWithin => Uniforms.DefaultSawChangeWithin;

    /// <summary>
    /// For how many seconds somebody seen clearly up close (<see cref="CloseFaceMetres"/>) is remembered if they return in another coat.
    /// Set to 0 to disable short-term close-face memory.
    /// </summary>
    double RemembersCloseFor => Uniforms.DefaultRemembersCloseFor;

    /// <summary>
    /// What <paramref name="watcher"/>'s side thinks of somebody who did <paramref name="deed"/> against a member of
    /// <paramref name="victimSide"/>, or null when that deed does not turn them against the doer.
    /// Defaults to <see cref="Attitude.Hostile"/> when <paramref name="watcherSide"/> is <paramref name="victimSide"/> or friendly to it.
    /// </summary>
    Attitude? AgainstDeed(string watcher, string? watcherSide, string victimSide, ReadOnlySpan<char> deed)
    {
        if (watcherSide is null) return null;
        return string.Equals(watcherSide, victimSide, StringComparison.Ordinal) || Between(watcherSide, victimSide) == Attitude.Friendly
            ? Attitude.Hostile
            : null;
    }
}

/// <summary>
/// What somebody wears says whose side it belongs to, and people respond to it.
/// <para>The static queries (<see cref="DressOf(IReadOnlyList{Worn}, Func{Lot, UniformPiece?}, float)"/>,
/// <see cref="Clarity"/>, <see cref="ReadFromHere(in DressAppearance, float, float, float)"/>) are pure and need no
/// <see cref="Knowledge"/>, so a company of soldiers can ask once without keeping per-soldier memory.</para>
/// <para>For individuals, every belief — what clothes were seen, a face recognized, clothes changed in sight, or a witnessed
/// deed — lives in <see cref="Knowledge"/> with a source and an age, fades by <see cref="IKnowingRules.Lasts"/>, survives
/// saves, and can be told on through <see cref="Telling.Talk"/> or <see cref="Noticing.Sounds"/>.</para>
/// </summary>
public sealed class Uniforms(Knowledge knowledge, IUniformRules rules) : IExplains
{
    /// <summary>Distance (metres) at which clarity in clear daylight is 0.5.</summary>
    public const float DefaultReferenceMetres = 20f;

    /// <summary>Default minimum clarity to read which side a uniform belongs to (Fairly sure).</summary>
    public const float DefaultSideClarity = 0.20f;

    /// <summary>Default minimum clarity to read individual uniform pieces cleanly (Certain).</summary>
    public const float DefaultDetailClarity = 0.45f;

    /// <summary>Default minimum clarity to recognize a face up close.</summary>
    public const float DefaultFaceClarity = 0.75f;

    /// <summary>Default maximum distance (metres) for a clear look to memorize a stranger's face briefly.</summary>
    public const float DefaultCloseFaceMetres = 4f;

    /// <summary>Default window (seconds since last clear look) within which a clothes change counts as changing in plain sight.</summary>
    public const double DefaultSawChangeWithin = 2.0;

    /// <summary>Default duration (seconds) for which somebody seen clearly up close is remembered if they return in another coat.</summary>
    public const double DefaultRemembersCloseFor = 60.0;

    private const float WeightEpsilon = 1e-5f;
    private const string MatterPrefix = "side:";
    private const string PrefixUniform = "uniform:";
    private const string PrefixPartial = "unsure:partial:";
    private const string PrefixMixed = "unsure:mixed";
    private const string PrefixDeed = "deed:";
    private const string WhatUnclear = "unsure:unclear";
    private const string WhatNobody = "nobody";
    private const string WhatFace = "face";
    private const string WhatSeenClose = "seen-close";
    private const string WhatChangedSaw = "changed:saw-change";
    private const string WhatChangedClose = "changed:seen-close";

    private readonly Dictionary<string, string> matters = new(StringComparer.Ordinal);

    /// <summary>Optional mapping from <see cref="ActorId"/> to the string holder/subject id used in <see cref="Knowledge"/>, for <see cref="Explain"/>.</summary>
    public Func<ActorId, string?>? IdOf { get; init; }

    public Knowledge Knowledge => knowledge;
    public IUniformRules Rules => rules;

    // --- Account classification helpers for IKnowingRules (Lasts / Weighs) ---

    public static bool IsUniformMatter(Account account) => account.Matter.StartsWith(MatterPrefix, StringComparison.Ordinal);
    public static bool IsDeed(Account account) => account.What.StartsWith(PrefixDeed, StringComparison.Ordinal);
    public static bool IsChanged(Account account) => account.What is WhatChangedSaw or WhatChangedClose;
    public static bool IsCloseLook(Account account) => account.What == WhatSeenClose;
    public static bool IsFace(Account account) => account.What == WhatFace;

    // --- Pure stateless queries (no Knowledge required; usable by companies and battle trials) ---

    /// <summary>How clearly clothes can be made out at <paramref name="metres"/>, given <paramref name="light"/> (0..1) and air transmittance <paramref name="through"/> (0..1, 1 = clear, 0 = opaque smoke).</summary>
    public static float Clarity(float metres, float light = 1f, float through = 1f, float referenceMetres = DefaultReferenceMetres)
    {
        float clampedLight = Math.Clamp(light, 0f, 1f);
        float clampedThrough = Math.Clamp(through, 0f, 1f);
        if (clampedLight <= 0f || clampedThrough <= 0f) return 0f;
        float dist = MathF.Max(0f, metres);
        float scale = MathF.Max(0.001f, referenceMetres);
        return Math.Clamp(scale / (scale + dist) * clampedLight * clampedThrough, 0f, 1f);
    }

    /// <summary>What these worn lots show objectively, deduplicating items that span more than one slot.</summary>
    public static DressAppearance DressOf(IReadOnlyList<Worn> worn, Func<Lot, UniformPiece?> pieceOf, float enough = 1f)
    {
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(pieceOf);
        if (worn.Count == 0) return DressAppearance.Empty(enough);
        List<UniformPiece>? pieces = null;
        string? firstSide = null;
        float firstWeight = 0f, total = 0f;
        bool mixed = false;
        for (int i = 0; i < worn.Count; i++)
        {
            if (!IsFirst(worn, i)) continue;
            if (pieceOf(worn[i].Lot) is not UniformPiece piece || !(piece.Weight > 0f) || string.IsNullOrEmpty(piece.Side)) continue;
            pieces ??= [];
            pieces.Add(piece);
            total += piece.Weight;
            if (firstSide is null) (firstSide, firstWeight) = (piece.Side, piece.Weight);
            else if (string.Equals(firstSide, piece.Side, StringComparison.Ordinal)) firstWeight += piece.Weight;
            else mixed = true;
        }
        return BuildDress(pieces, firstSide, firstWeight, total, mixed, enough);
    }

    /// <summary>What these uniform pieces show objectively, without needing a pack or <see cref="Worn"/> list.</summary>
    public static DressAppearance DressOf(ReadOnlySpan<UniformPiece> pieces, float enough = 1f)
    {
        if (pieces.IsEmpty) return DressAppearance.Empty(enough);
        List<UniformPiece>? kept = null;
        string? firstSide = null;
        float firstWeight = 0f, total = 0f;
        bool mixed = false;
        for (int i = 0; i < pieces.Length; i++)
        {
            UniformPiece piece = pieces[i];
            if (!(piece.Weight > 0f) || string.IsNullOrEmpty(piece.Side)) continue;
            kept ??= [];
            kept.Add(piece);
            total += piece.Weight;
            if (firstSide is null) (firstSide, firstWeight) = (piece.Side, piece.Weight);
            else if (string.Equals(firstSide, piece.Side, StringComparison.Ordinal)) firstWeight += piece.Weight;
            else mixed = true;
        }
        return BuildDress(kept, firstSide, firstWeight, total, mixed, enough);
    }

    /// <summary>What a watcher can make out of <paramref name="dress"/> at <paramref name="clarity"/> (0..1).</summary>
    public static PerceivedDress ReadFromHere(
        in DressAppearance dress,
        float clarity,
        float sideClarity = DefaultSideClarity,
        float detailClarity = DefaultDetailClarity) =>
        ReadDress(dress.Kind, dress.Side, Math.Clamp(clarity, 0f, 1f), sideClarity, detailClarity);

    /// <summary>Zero-allocation reading of worn lots at distance, light and smoke transmittance, without <see cref="Knowledge"/>.</summary>
    public static PerceivedDress ReadFromHere(
        IReadOnlyList<Worn> worn,
        Func<Lot, UniformPiece?> pieceOf,
        float metres,
        float light = 1f,
        float through = 1f,
        float enough = 1f,
        float sideClarity = DefaultSideClarity,
        float detailClarity = DefaultDetailClarity,
        float referenceMetres = DefaultReferenceMetres)
    {
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(pieceOf);
        Summarize(worn, pieceOf, enough, out DressKind kind, out string? side, out _);
        return ReadDress(kind, side, Clarity(metres, light, through, referenceMetres), sideClarity, detailClarity);
    }

    /// <summary>Zero-allocation reading of plain uniform pieces at distance, light and smoke transmittance, without <see cref="Knowledge"/>.</summary>
    public static PerceivedDress ReadFromHere(
        ReadOnlySpan<UniformPiece> pieces,
        float metres,
        float light = 1f,
        float through = 1f,
        float enough = 1f,
        float sideClarity = DefaultSideClarity,
        float detailClarity = DefaultDetailClarity,
        float referenceMetres = DefaultReferenceMetres)
    {
        Summarize(pieces, enough, out DressKind kind, out string? side, out _);
        return ReadDress(kind, side, Clarity(metres, light, through, referenceMetres), sideClarity, detailClarity);
    }

    // --- Knowledge-backed instance API ---

    /// <summary>Cached <see cref="Account.Matter"/> key ("side:&lt;subject&gt;") under which knowledge of <paramref name="subject"/>'s side is stored.</summary>
    public string MatterOf(string subject)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ref string? cached = ref CollectionsMarshal.GetValueRefOrAddDefault(matters, subject, out bool exists);
        if (!exists) cached = MatterPrefix + subject;
        return cached!;
    }

    /// <summary>What <paramref name="subject"/>'s currently worn clothes show objectively (for the player's pack or screen).</summary>
    public DressAppearance WearingAs(string subject)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        IReadOnlyList<Worn> worn = rules.WornBy(subject);
        if (worn.Count == 0) return DressAppearance.Empty(rules.Enough);
        List<UniformPiece>? pieces = null;
        string? firstSide = null;
        float firstWeight = 0f, total = 0f;
        bool mixed = false;
        for (int i = 0; i < worn.Count; i++)
        {
            if (!IsFirst(worn, i)) continue;
            if (rules.PieceOf(worn[i].Lot) is not UniformPiece piece || !(piece.Weight > 0f) || string.IsNullOrEmpty(piece.Side)) continue;
            pieces ??= [];
            pieces.Add(piece);
            total += piece.Weight;
            if (firstSide is null) (firstSide, firstWeight) = (piece.Side, piece.Weight);
            else if (string.Equals(firstSide, piece.Side, StringComparison.Ordinal)) firstWeight += piece.Weight;
            else mixed = true;
        }
        return BuildDress(pieces, firstSide, firstWeight, total, mixed, rules.Enough);
    }

    /// <summary>One short line describing what <paramref name="subject"/>'s clothes show ("The Watch: coat, cap and sash"), or null if wearing nothing of any side.</summary>
    public string? WearingAsLine(string subject) => WearingAs(subject).Describe(rules.SideName);

    /// <summary>
    /// Records what <paramref name="watcher"/> makes out of <paramref name="subject"/>'s clothes right now into <see cref="Knowledge"/>.
    /// In steady state (nothing changed) this refreshes the existing entry in place without allocating.
    /// Detects clothes changed in plain sight (<see cref="IUniformRules.SawChangeWithin"/>) and remembers somebody seen clearly
    /// up close (<see cref="IUniformRules.CloseFaceMetres"/>, <see cref="IUniformRules.RemembersCloseFor"/>).
    /// </summary>
    public PerceivedDress Observe(
        string watcher,
        string subject,
        float metres,
        double at,
        float light = 1f,
        float through = 1f,
        Spot? where = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(watcher);
        ArgumentException.ThrowIfNullOrEmpty(subject);
        IReadOnlyList<Worn> worn = rules.WornBy(subject);
        Summarize(worn, rules, out DressKind dressKind, out string? dressSide, out float dressTotal);
        float clarity = Math.Clamp(rules.Clarity(metres, light, through), 0f, 1f);
        PerceivedDress seen = ReadDress(dressKind, dressSide, clarity, rules.SideClarity, rules.DetailClarity);
        if (watcher == subject || !rules.JudgesByClothes(watcher) || !rules.JudgedByClothes(subject)) return seen;

        string matter = MatterOf(subject);
        ObserveScan scan = default;
        knowledge.ForMatter(watcher, matter, at, ref scan, ScanObserve);

        if (seen.Read == AppearanceRead.Unclear)
        {
            if (scan.HasOwnUnclear) knowledge.Keeps(watcher, scan.OwnUnclearNumber, at, where);
            else knowledge.Learns(watcher, new Account(matter, WhatUnclear) { By = subject, At = at, Where = where, Sure = Sure.Hardly }, How.Saw, at);
            return seen;
        }

        // 1. Plain-sight change detection: only against a previous clear own observation within SawChangeWithin.
        bool hasSawChange = scan.HasOwnChangedSaw;
        if (rules.SawChangeWithin > 0
            && scan.HasPrevOwnClear
            && at - scan.PrevOwnClearFresh <= rules.SawChangeWithin
            && (scan.PrevOwnClearRead != seen.Read || !string.Equals(scan.PrevOwnClearSide, seen.Side, StringComparison.Ordinal)))
        {
            hasSawChange = true;
            if (scan.HasOwnChangedSaw)
            {
                // Preserve who they were before they started changing clothes so further swaps cannot overwrite it.
                if (scan.OwnChangedSawSure >= seen.Sure) knowledge.Keeps(watcher, scan.OwnChangedSawNumber, at, where);
                else knowledge.Learns(watcher, new Account(matter, WhatChangedSaw) { Who = scan.OwnChangedSawSide, By = subject, At = at, Where = where, Sure = seen.Sure }, How.Saw, at);
            }
            else
            {
                string? prevUniformSide = scan.PrevOwnClearRead == AppearanceRead.Uniform ? scan.PrevOwnClearSide : null;
                knowledge.Learns(watcher, new Account(matter, WhatChangedSaw) { Who = prevUniformSide, By = subject, At = at, Where = where, Sure = seen.Sure }, How.Saw, at);
            }
        }

        // 2. Short-term close-face memory: if seen clearly up close recently as somebody else, a new coat does not fool them.
        string? nowUniformSide = seen.Read == AppearanceRead.Uniform ? seen.Side : null;
        if (rules.RemembersCloseFor > 0)
        {
            bool hasRecentClose = scan.HasOwnClose && at - scan.OwnCloseFresh <= rules.RemembersCloseFor;
            if (hasRecentClose)
            {
                if (clarity >= rules.FaceClarity)
                {
                    if (!hasSawChange && !string.Equals(scan.OwnCloseSide, nowUniformSide, StringComparison.Ordinal))
                    {
                        if (scan.HasOwnChangedClose && string.Equals(scan.OwnChangedCloseSide, scan.OwnCloseSide, StringComparison.Ordinal) && scan.OwnChangedCloseSure >= seen.Sure)
                            knowledge.Keeps(watcher, scan.OwnChangedCloseNumber, at, where);
                        else
                            knowledge.Learns(watcher, new Account(matter, WhatChangedClose) { Who = scan.OwnCloseSide, By = subject, At = at, Where = where, Sure = seen.Sure }, How.Reasoned, at);
                    }
                    else if (metres <= rules.CloseFaceMetres && string.Equals(scan.OwnCloseSide, nowUniformSide, StringComparison.Ordinal))
                    {
                        knowledge.Keeps(watcher, scan.OwnCloseNumber, at, where);
                    }
                }
            }
            else if (metres <= rules.CloseFaceMetres && clarity >= rules.FaceClarity)
            {
                knowledge.Learns(watcher, new Account(matter, WhatSeenClose) { Who = nowUniformSide, By = subject, At = at, Where = where, Sure = Sure.Certain }, How.Saw, at);
            }
        }

        // 3. Record or refresh the clothing observation itself (zero allocation in steady state).
        Span<char> buf = stackalloc char[256];
        string? heapWhat = null;
        ReadOnlySpan<char> whatSpan = FormatWhat(buf, dressKind, seen, worn, rules, ref heapWhat);
        if (scan.HasPrevOwnClear
            && scan.PrevOwnClearAt >= scan.LatestClearAt
            && scan.PrevOwnClearStoredSure == seen.Sure
            && string.Equals(scan.PrevOwnClearSide, seen.Side, StringComparison.Ordinal)
            && scan.PrevOwnClearWhat is not null
            && whatSpan.SequenceEqual(scan.PrevOwnClearWhat.AsSpan()))
        {
            knowledge.Keeps(watcher, scan.PrevOwnClearNumber, at, where);
        }
        else
        {
            string what = heapWhat ?? (seen.Read == AppearanceRead.Nobody ? WhatNobody : new string(whatSpan));
            knowledge.Learns(watcher, new Account(matter, what) { Who = seen.Side, By = subject, Much = dressTotal, At = at, Where = where, Sure = seen.Sure }, How.Saw, at);
        }

        return seen;
    }

    /// <summary>
    /// Builds an account for somebody seen changing clothes, ready for <see cref="Noticing.Shows"/> or <see cref="Knowledge.Learns"/>.
    /// <paramref name="wasSide"/> is the side they were cleanly taken for just before changing, or null if plain/partial/mixed.
    /// </summary>
    public Account ChangeAccount(
        string subject,
        double at,
        string? wasSide = null,
        Spot? where = null,
        long? happening = null,
        Sure sure = Sure.Certain)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        return new(MatterOf(subject), WhatChangedSaw)
        {
            Who = wasSide,
            By = subject,
            At = at,
            Where = where,
            Happening = happening,
            Sure = sure,
        };
    }

    /// <summary>Records that <paramref name="watcher"/> saw <paramref name="subject"/> change clothes.</summary>
    public Learned? SawChange(
        string watcher,
        string subject,
        double at,
        string? wasSide = null,
        Spot? where = null,
        long? happening = null,
        Sure sure = Sure.Certain)
    {
        ArgumentException.ThrowIfNullOrEmpty(watcher);
        ArgumentException.ThrowIfNullOrEmpty(subject);
        if (watcher == subject || !rules.JudgesByClothes(watcher) || !rules.JudgedByClothes(subject)) return null;
        return knowledge.Learns(watcher, ChangeAccount(subject, at, wasSide, where, happening, sure), How.Saw, at);
    }

    /// <summary>
    /// Records in <see cref="Knowledge"/> that <paramref name="watcher"/> recognizes <paramref name="subject"/>'s face
    /// (and therefore their true side, <see cref="IUniformRules.TrueSideOf"/>, in any coat). Can be told on like any other account.
    /// </summary>
    public Learned? RecognizeFace(
        string watcher,
        string subject,
        double at,
        Spot? where = null,
        How how = How.Saw,
        Sure sure = Sure.Certain)
    {
        ArgumentException.ThrowIfNullOrEmpty(watcher);
        ArgumentException.ThrowIfNullOrEmpty(subject);
        if (watcher == subject || !rules.JudgesByClothes(watcher) || !rules.JudgedByClothes(subject)) return null;
        return knowledge.Learns(watcher, new Account(MatterOf(subject), WhatFace)
        {
            Who = rules.TrueSideOf(subject),
            By = subject,
            At = at,
            Where = where,
            Sure = sure,
        }, how, at);
    }

    /// <summary>
    /// Builds an account for an intentional hostile deed against somebody on <paramref name="victimSide"/>,
    /// ready to pass to <see cref="Noticing.Shows"/> or <see cref="Knowledge.Learns"/>.
    /// Records the victim's side (<see cref="Account.Who"/>), never an invented side for the doer.
    /// </summary>
    public Account DeedAccount(
        string doer,
        string victimSide,
        double at,
        string deed = "struck",
        Spot? where = null,
        long? happening = null,
        Sure sure = Sure.Certain)
    {
        ArgumentException.ThrowIfNullOrEmpty(doer);
        ArgumentException.ThrowIfNullOrEmpty(victimSide);
        string what = string.IsNullOrEmpty(deed) ? $"{PrefixDeed}{victimSide}" : $"{PrefixDeed}{victimSide}:{deed}";
        return new(MatterOf(doer), what)
        {
            Who = victimSide,
            By = doer,
            At = at,
            Where = where,
            Happening = happening,
            Sure = sure,
        };
    }

    /// <summary>
    /// Records that <paramref name="watcher"/> witnessed <paramref name="doer"/> commit <paramref name="deed"/> against
    /// somebody on <paramref name="victimSide"/>. Returns null when <paramref name="intended"/> is false (a stray blow in
    /// melee or smoke does not make a traitor) or when <paramref name="watcher"/> does not judge by knowledge.
    /// </summary>
    public Learned? WitnessedDeed(
        string watcher,
        string doer,
        string victimSide,
        double at,
        bool intended = true,
        string deed = "struck",
        Spot? where = null,
        long? happening = null,
        How how = How.Saw,
        Sure sure = Sure.Certain)
    {
        ArgumentException.ThrowIfNullOrEmpty(watcher);
        ArgumentException.ThrowIfNullOrEmpty(doer);
        ArgumentException.ThrowIfNullOrEmpty(victimSide);
        if (!intended || watcher == doer || !rules.JudgesByClothes(watcher)) return null;
        return knowledge.Learns(watcher, DeedAccount(doer, victimSide, at, deed, where, happening, sure), how, at);
    }

    /// <summary>
    /// Zero-allocation side/attitude lookup for <see cref="Sides.TakenFor"/>.
    /// Returns <see langword="null"/> when clothes do not apply to this pair so <see cref="Sides.Of"/> falls back to true <see cref="Side"/>.
    /// </summary>
    public PerceivedSide? SideFor(string watcher, string subject, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(watcher);
        ArgumentException.ThrowIfNullOrEmpty(subject);
        if (!rules.JudgesByClothes(watcher) || !rules.JudgedByClothes(subject)) return null;
        Resolution resolved = Resolve(watcher, subject, at);
        bool exposed = resolved.Reason is TakenReason.KnownFace or TakenReason.SawChange or TakenReason.SeenCloseBefore;
        return resolved.Kind switch
        {
            TakenKind.Deed => PerceivedSide.ByDeed(resolved.Attitude!.Value),
            TakenKind.Side => resolved.Side is string s ? PerceivedSide.OfSide(s, exposed) : PerceivedSide.Unidentified,
            _ => PerceivedSide.Unidentified,
        };
    }

    /// <summary>
    /// Full explanation of whom <paramref name="watcher"/> takes <paramref name="subject"/> for right now,
    /// including reason, certainty, and the backing <see cref="Learned"/> entry in <see cref="Knowledge"/> (if any).
    /// </summary>
    public TakenAs TakenFor(string watcher, string subject, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(watcher);
        ArgumentException.ThrowIfNullOrEmpty(subject);
        if (!rules.JudgesByClothes(watcher) || !rules.JudgedByClothes(subject))
        {
            string? real = rules.TrueSideOf(subject);
            return new(real is null ? TakenKind.Nobody : TakenKind.Side, real, TakenReason.NotByClothes, null, Sure.Certain, null);
        }
        Resolution resolved = Resolve(watcher, subject, at);
        Learned? backing = resolved.EntryNumber != 0 ? knowledge.FadedByNumber(watcher, resolved.EntryNumber, at) : null;
        return new(resolved.Kind, resolved.Side, resolved.Reason, resolved.Attitude, resolved.Sure, backing);
    }

    /// <summary>
    /// Zero-allocation summary of whom <paramref name="watcher"/> takes <paramref name="subject"/> for right now
    /// (kind, perceived side, reason, deed attitude, and certainty), leaving <see cref="TakenAs.Learned"/> null so
    /// hot per-actor queries never allocate a faded <see cref="Learned"/> record.
    /// </summary>
    public TakenAs TakenSummary(string watcher, string subject, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(watcher);
        ArgumentException.ThrowIfNullOrEmpty(subject);
        if (!rules.JudgesByClothes(watcher) || !rules.JudgedByClothes(subject))
        {
            string? real = rules.TrueSideOf(subject);
            return new(real is null ? TakenKind.Nobody : TakenKind.Side, real, TakenReason.NotByClothes, null, Sure.Certain, null);
        }
        Resolution resolved = Resolve(watcher, subject, at);
        return new(resolved.Kind, resolved.Side, resolved.Reason, resolved.Attitude, resolved.Sure, null);
    }

    /// <summary>Builds a delegate for <see cref="Sides.TakenFor"/> that performs zero allocations per call.</summary>
    public Func<ActorId, ActorId, PerceivedSide?> ForSides(Func<ActorId, string?> idOf, Func<double> now)
    {
        ArgumentNullException.ThrowIfNull(idOf);
        ArgumentNullException.ThrowIfNull(now);
        return (who, toward) =>
        {
            if (idOf(who) is not string watcher || idOf(toward) is not string subject) return null;
            return SideFor(watcher, subject, now());
        };
    }

    /// <summary>
    /// Plain-English half-sentence for an account created by <see cref="Uniforms"/>, suitable for <see cref="IKnowingRules.Say"/>.
    /// Returns null for accounts that do not belong to <see cref="Uniforms"/>.
    /// </summary>
    public string? Say(Account account, IKnowingRules? knowing = null)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (!IsUniformMatter(account)) return null;
        string subject = account.By is string by ? NameOf(by, knowing) : "somebody";
        string what = account.What;
        if (what.StartsWith(PrefixDeed, StringComparison.Ordinal))
        {
            ReadOnlySpan<char> deed = ParseDeedVerb(what);
            string verb = deed.IsEmpty ? "acted against" : deed.ToString();
            string victim = account.Who is string side ? rules.SideName(side) : "somebody";
            return $"{subject} {verb} one of {victim}";
        }
        if (what == WhatFace)
        {
            return account.Who is string side
                ? $"knows {subject}'s face ({rules.SideName(side)})"
                : $"knows {subject}'s face (nobody's side)";
        }
        if (what == WhatChangedSaw)
        {
            return account.Who is string prev
                ? $"saw {subject} change out of {rules.SideName(prev)} clothes"
                : $"saw {subject} change clothes";
        }
        if (what == WhatChangedClose)
        {
            return account.Who is string prev
                ? $"saw {subject} up close earlier in {rules.SideName(prev)} clothes"
                : $"saw {subject} up close earlier without that uniform";
        }
        if (what == WhatSeenClose)
        {
            return account.Who is string side
                ? $"saw {subject} clearly up close in {rules.SideName(side)} clothes"
                : $"saw {subject} clearly up close in plain clothes";
        }
        if (what.StartsWith(PrefixUniform, StringComparison.Ordinal))
        {
            string side = account.Who is string s ? rules.SideName(s) : "";
            string? detail = ExtractDetailAfterSecondColon(what, PrefixUniform.Length);
            return detail is not null ? $"{subject} wears {side}: {detail}" : $"{subject} wears {side} uniform";
        }
        if (what.StartsWith(PrefixPartial, StringComparison.Ordinal))
        {
            string side = account.Who is string s ? rules.SideName(s) : "";
            string? detail = ExtractDetailAfterSecondColon(what, PrefixPartial.Length);
            return detail is not null ? $"{subject} wears part of {side}: {detail}" : $"{subject} wears part of {side}";
        }
        if (what == PrefixMixed || what.StartsWith(PrefixMixed + ":", StringComparison.Ordinal))
        {
            string? detail = what.Length > PrefixMixed.Length + 1 ? what[(PrefixMixed.Length + 1)..] : null;
            return detail is not null ? $"{subject} wears mixed clothes: {detail}" : $"{subject} wears mixed clothes";
        }
        if (what == WhatUnclear) return $"could not make out what {subject} wears";
        if (what == WhatNobody) return $"{subject} wears nothing of any side";
        return null;
    }

    /// <summary>Explains what somebody wears and whom they take others for, for the developer inspector.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        string? who = IdOf is not null ? IdOf(of.Who) : of.Name(of.Who);
        if (string.IsNullOrEmpty(who)) return;
        if (WearingAsLine(who) is string wornLine) of.Add(About.Is, $"wearing {wornLine}");
        HashSet<string>? seenSubjects = null;
        foreach (Learned entry in knowledge.Of(who, of.Now))
        {
            if (!IsUniformMatter(entry.Account)) continue;
            string subject = entry.Account.Matter[MatterPrefix.Length..];
            seenSubjects ??= new(StringComparer.Ordinal);
            if (!seenSubjects.Add(subject)) continue;
            TakenAs taken = TakenFor(who, subject, of.Now);
            string target = knowledge.Rules.Name(subject);
            string sureText = taken.Sure switch { Sure.Certain => "certain", Sure.Fairly => "fairly sure", _ => "hardly sure" };
            string sourceText = taken.Learned?.From is string from ? $", told by {knowledge.Rules.Name(from)}" : "";
            string summary = taken.Kind switch
            {
                TakenKind.Deed => $"takes {target} as {taken.Attitude?.ToString().ToLowerInvariant()} by deed against {(taken.Side is string vs ? rules.SideName(vs) : "them")} ({sureText}{sourceText})",
                TakenKind.Side => $"takes {target} for {(taken.Side is string s ? rules.SideName(s) : "a side")} ({ReasonText(taken.Reason)}, {sureText}{sourceText})",
                TakenKind.Nobody => $"takes {target} for nobody's side ({ReasonText(taken.Reason)}, {sureText}{sourceText})",
                TakenKind.Unsure => $"unsure about {target} ({ReasonText(taken.Reason)}, {sureText}{sourceText})",
                _ => $"has not made out {target}",
            };
            of.Add(About.Knows, summary);
        }
    }

    // --- Resolution (zero allocations) ---

    private Resolution Resolve(string watcher, string subject, double at)
    {
        ResolveState state = new()
        {
            Rules = rules,
            Watcher = watcher,
            WatcherSide = rules.TrueSideOf(watcher),
            Subject = subject,
        };
        knowledge.ForMatter(watcher, MatterOf(subject), at, ref state, ScanResolve);

        // 1. Witnessed or told deed beats both clothes and known face (personal Ledger.Holds still comes before Uniforms in Sides.Of).
        if (state.HasDeed) return new(TakenKind.Deed, state.DeedVictimSide, TakenReason.Deed, state.DeedAttitude, state.DeedSure, state.DeedNumber);

        // 2. Known face (static rule or recorded in Knowledge) beats any coat and beats clothes changes.
        if (rules.KnowsFace(watcher, subject))
        {
            string? real = rules.TrueSideOf(subject);
            return new(real is null ? TakenKind.Nobody : TakenKind.Side, real, TakenReason.KnownFace, null, Sure.Certain, 0);
        }
        if (state.HasFace)
        {
            return new(state.FaceSide is null ? TakenKind.Nobody : TakenKind.Side, state.FaceSide, TakenReason.KnownFace, null, state.FaceSure, state.FaceNumber);
        }

        // 3. Saw change / closely seen recently as somebody else beats a newly donned coat until it fades.
        // A side the watcher is friendly to is not kept once they have seen clothes change (shedding a friendly uniform makes them wonder).
        if (state.HasChanged)
        {
            TakenReason reason = state.ChangedIsSaw ? TakenReason.SawChange : TakenReason.SeenCloseBefore;
            bool keepPrev = state.ChangedSide is string prev
                && (state.WatcherSide is null || rules.Between(state.WatcherSide, prev) != Attitude.Friendly);
            return keepPrev
                ? new(TakenKind.Side, state.ChangedSide, reason, null, state.ChangedSure, state.ChangedNumber)
                : new(TakenKind.Unsure, null, reason, null, state.ChangedSure, state.ChangedNumber);
        }

        // 4. Latest clear clothing observation (Certain rules out Hardly rumors, matching Knowledge.GoesBy).
        ClearPick clear = state.HasCertainClear ? state.BestClearNonHardly : state.BestClearAny;
        if (clear.HasValue)
        {
            return clear.Kind switch
            {
                ClearKind.Uniform => new(TakenKind.Side, clear.Side, TakenReason.Clothes, null, clear.Sure, clear.Number),
                ClearKind.Partial => new(TakenKind.Unsure, clear.Side, TakenReason.PartialClothes, null, clear.Sure, clear.Number),
                ClearKind.Mixed => new(TakenKind.Unsure, null, TakenReason.MixedClothes, null, clear.Sure, clear.Number),
                _ => new(TakenKind.Nobody, null, TakenReason.Clothes, null, clear.Sure, clear.Number),
            };
        }

        // 5. Unclear sighting only when there is no unfaded clear clothing observation.
        if (state.HasUnclear) return new(TakenKind.Unsure, null, TakenReason.Unclear, null, state.UnclearSure, state.UnclearNumber);

        return new(TakenKind.Unknown, null, TakenReason.NeverSeen, null, Sure.Hardly, 0);
    }

    private static readonly Knowledge.MatterVisitor<ResolveState> ScanResolve = static (ref ResolveState s, Learned learned, double accountAt, double freshAt, double fadedGiveOrTake, Sure fadedSure) =>
    {
        Account acc = learned.Account;
        string what = acc.What;

        // Deed: must identify subject as By and carry victimSide in Who; Hardly rumors do not override clothes/face.
        if (what.StartsWith(PrefixDeed, StringComparison.Ordinal))
        {
            if (fadedSure == Sure.Hardly || !string.Equals(acc.By, s.Subject, StringComparison.Ordinal) || acc.Who is not string victimSide) return;
            if (s.Rules.AgainstDeed(s.Watcher, s.WatcherSide, victimSide, ParseDeedVerb(what)) is not Attitude attitude) return;
            if (!s.HasDeed || IsBetterByTime(accountAt, fadedGiveOrTake, fadedSure, learned.Own, learned.Since, acc.Number,
                s.DeedAt, s.DeedGiveOrTake, s.DeedSure, s.DeedOwn, s.DeedSince, s.DeedNumber))
            {
                s.HasDeed = true;
                s.DeedVictimSide = victimSide;
                s.DeedAttitude = attitude;
                s.DeedAt = accountAt;
                s.DeedGiveOrTake = fadedGiveOrTake;
                s.DeedSure = fadedSure;
                s.DeedOwn = learned.Own;
                s.DeedSince = learned.Since;
                s.DeedNumber = acc.Number;
            }
            return;
        }

        // Known face recorded in Knowledge.
        if (what == WhatFace)
        {
            if (fadedSure == Sure.Hardly || !string.Equals(acc.By, s.Subject, StringComparison.Ordinal)) return;
            if (!s.HasFace || CompareQuality(fadedSure, learned.Own, accountAt, learned.Since, acc.Number,
                s.FaceSure, s.FaceOwn, s.FaceAt, s.FaceSince, s.FaceNumber) > 0)
            {
                s.HasFace = true;
                s.FaceSide = acc.Who;
                s.FaceAt = accountAt;
                s.FaceSure = fadedSure;
                s.FaceOwn = learned.Own;
                s.FaceSince = learned.Since;
                s.FaceNumber = acc.Number;
            }
            return;
        }

        // Saw change or recognized from a recent close look.
        if (what is WhatChangedSaw or WhatChangedClose)
        {
            if (fadedSure == Sure.Hardly) return;
            bool isSaw = what == WhatChangedSaw;
            if (!s.HasChanged || IsBetterByTime(accountAt, fadedGiveOrTake, fadedSure, learned.Own, learned.Since, acc.Number,
                s.ChangedAt, s.ChangedGiveOrTake, s.ChangedSure, s.ChangedOwn, s.ChangedSince, s.ChangedNumber))
            {
                s.HasChanged = true;
                s.ChangedIsSaw = isSaw;
                s.ChangedSide = acc.Who;
                s.ChangedAt = accountAt;
                s.ChangedGiveOrTake = fadedGiveOrTake;
                s.ChangedSure = fadedSure;
                s.ChangedOwn = learned.Own;
                s.ChangedSince = learned.Since;
                s.ChangedNumber = acc.Number;
            }
            return;
        }

        if (what == WhatSeenClose) return;

        if (what == WhatUnclear)
        {
            if (!s.HasUnclear || accountAt > s.UnclearAt || accountAt == s.UnclearAt && fadedSure > s.UnclearSure)
            {
                s.HasUnclear = true;
                s.UnclearAt = accountAt;
                s.UnclearSure = fadedSure;
                s.UnclearNumber = acc.Number;
            }
            return;
        }

        // Clear clothing observations.
        ClearKind clearKind;
        if (what.StartsWith(PrefixUniform, StringComparison.Ordinal)) clearKind = ClearKind.Uniform;
        else if (what.StartsWith(PrefixPartial, StringComparison.Ordinal)) clearKind = ClearKind.Partial;
        else if (what == PrefixMixed || what.StartsWith(PrefixMixed + ":", StringComparison.Ordinal)) clearKind = ClearKind.Mixed;
        else if (what == WhatNobody) clearKind = ClearKind.Nobody;
        else return;

        if (fadedSure == Sure.Certain) s.HasCertainClear = true;
        UpdateClear(ref s.BestClearAny, clearKind, acc.Who, accountAt, fadedGiveOrTake, fadedSure, learned.Own, learned.Since, acc.Number);
        if (fadedSure != Sure.Hardly)
            UpdateClear(ref s.BestClearNonHardly, clearKind, acc.Who, accountAt, fadedGiveOrTake, fadedSure, learned.Own, learned.Since, acc.Number);
    };

    private static readonly Knowledge.MatterVisitor<ObserveScan> ScanObserve = static (ref ObserveScan s, Learned learned, double accountAt, double freshAt, double fadedGiveOrTake, Sure fadedSure) =>
    {
        Account acc = learned.Account;
        string what = acc.What;

        if (what == WhatSeenClose)
        {
            if (learned.Own && (!s.HasOwnClose || freshAt > s.OwnCloseFresh))
            {
                s.HasOwnClose = true;
                s.OwnCloseNumber = acc.Number;
                s.OwnCloseSide = acc.Who;
                s.OwnCloseFresh = freshAt;
            }
            return;
        }

        if (what == WhatChangedSaw)
        {
            if (learned.Own && (!s.HasOwnChangedSaw || freshAt > s.OwnChangedSawFresh))
            {
                s.HasOwnChangedSaw = true;
                s.OwnChangedSawNumber = acc.Number;
                s.OwnChangedSawSide = acc.Who;
                s.OwnChangedSawSure = acc.Sure;
                s.OwnChangedSawFresh = freshAt;
            }
            return;
        }

        if (what == WhatChangedClose)
        {
            if (learned.How < How.Read && (!s.HasOwnChangedClose || freshAt > s.OwnChangedCloseFresh))
            {
                s.HasOwnChangedClose = true;
                s.OwnChangedCloseNumber = acc.Number;
                s.OwnChangedCloseSide = acc.Who;
                s.OwnChangedCloseSure = acc.Sure;
                s.OwnChangedCloseFresh = freshAt;
            }
            return;
        }

        if (what == WhatUnclear)
        {
            if (learned.Own && !s.HasOwnUnclear)
            {
                s.HasOwnUnclear = true;
                s.OwnUnclearNumber = acc.Number;
            }
            return;
        }

        AppearanceRead read;
        if (what.StartsWith(PrefixUniform, StringComparison.Ordinal)) read = AppearanceRead.Uniform;
        else if (what.StartsWith(PrefixPartial, StringComparison.Ordinal) || what == PrefixMixed || what.StartsWith(PrefixMixed + ":", StringComparison.Ordinal)) read = AppearanceRead.Unsure;
        else if (what == WhatNobody) read = AppearanceRead.Nobody;
        else return;

        if (!s.HasAnyClear || accountAt > s.LatestClearAt)
        {
            s.HasAnyClear = true;
            s.LatestClearAt = accountAt;
        }

        if (learned.Own && (!s.HasPrevOwnClear || freshAt > s.PrevOwnClearFresh || freshAt == s.PrevOwnClearFresh && acc.Number > s.PrevOwnClearNumber))
        {
            s.HasPrevOwnClear = true;
            s.PrevOwnClearNumber = acc.Number;
            s.PrevOwnClearRead = read;
            s.PrevOwnClearSide = acc.Who;
            s.PrevOwnClearWhat = what;
            s.PrevOwnClearStoredSure = acc.Sure;
            s.PrevOwnClearAt = accountAt;
            s.PrevOwnClearFresh = freshAt;
        }
    };

    // --- Internal helpers ---

    private static DressAppearance BuildDress(List<UniformPiece>? pieces, string? firstSide, float firstWeight, float total, bool mixed, float enough)
    {
        if (pieces is null || pieces.Count == 0) return DressAppearance.Empty(enough);
        if (mixed) return new(DressKind.Mixed, null, total, enough, pieces);
        return firstWeight + WeightEpsilon >= enough
            ? new(DressKind.Uniform, firstSide, firstWeight, enough, pieces)
            : new(DressKind.Partial, firstSide, firstWeight, enough, pieces);
    }

    private static void Summarize(IReadOnlyList<Worn> worn, IUniformRules rules, out DressKind kind, out string? side, out float total)
    {
        string? firstSide = null;
        float firstWeight = 0f;
        total = 0f;
        bool mixed = false;
        int count = 0;
        for (int i = 0; i < worn.Count; i++)
        {
            if (!IsFirst(worn, i)) continue;
            if (rules.PieceOf(worn[i].Lot) is not UniformPiece piece || !(piece.Weight > 0f) || string.IsNullOrEmpty(piece.Side)) continue;
            count++;
            total += piece.Weight;
            if (firstSide is null) (firstSide, firstWeight) = (piece.Side, piece.Weight);
            else if (string.Equals(firstSide, piece.Side, StringComparison.Ordinal)) firstWeight += piece.Weight;
            else mixed = true;
        }
        FinishSummary(count, firstSide, firstWeight, mixed, rules.Enough, out kind, out side);
    }

    private static void Summarize(IReadOnlyList<Worn> worn, Func<Lot, UniformPiece?> pieceOf, float enough, out DressKind kind, out string? side, out float total)
    {
        string? firstSide = null;
        float firstWeight = 0f;
        total = 0f;
        bool mixed = false;
        int count = 0;
        for (int i = 0; i < worn.Count; i++)
        {
            if (!IsFirst(worn, i)) continue;
            if (pieceOf(worn[i].Lot) is not UniformPiece piece || !(piece.Weight > 0f) || string.IsNullOrEmpty(piece.Side)) continue;
            count++;
            total += piece.Weight;
            if (firstSide is null) (firstSide, firstWeight) = (piece.Side, piece.Weight);
            else if (string.Equals(firstSide, piece.Side, StringComparison.Ordinal)) firstWeight += piece.Weight;
            else mixed = true;
        }
        FinishSummary(count, firstSide, firstWeight, mixed, enough, out kind, out side);
    }

    private static void Summarize(ReadOnlySpan<UniformPiece> pieces, float enough, out DressKind kind, out string? side, out float total)
    {
        string? firstSide = null;
        float firstWeight = 0f;
        total = 0f;
        bool mixed = false;
        int count = 0;
        for (int i = 0; i < pieces.Length; i++)
        {
            UniformPiece piece = pieces[i];
            if (!(piece.Weight > 0f) || string.IsNullOrEmpty(piece.Side)) continue;
            count++;
            total += piece.Weight;
            if (firstSide is null) (firstSide, firstWeight) = (piece.Side, piece.Weight);
            else if (string.Equals(firstSide, piece.Side, StringComparison.Ordinal)) firstWeight += piece.Weight;
            else mixed = true;
        }
        FinishSummary(count, firstSide, firstWeight, mixed, enough, out kind, out side);
    }

    private static void FinishSummary(int count, string? firstSide, float firstWeight, bool mixed, float enough, out DressKind kind, out string? side)
    {
        if (count == 0) { kind = DressKind.None; side = null; return; }
        if (mixed) { kind = DressKind.Mixed; side = null; return; }
        kind = firstWeight + WeightEpsilon >= enough ? DressKind.Uniform : DressKind.Partial;
        side = firstSide;
    }

    private static PerceivedDress ReadDress(DressKind kind, string? side, float clarity, float sideClarity, float detailClarity)
    {
        if (clarity < sideClarity) return new(AppearanceRead.Unclear, null, Sure.Hardly, clarity, Detail: false);
        bool detail = clarity >= detailClarity;
        Sure sure = detail ? Sure.Certain : Sure.Fairly;
        return kind switch
        {
            DressKind.Uniform => new(AppearanceRead.Uniform, side, sure, clarity, detail),
            DressKind.Partial => new(AppearanceRead.Unsure, side, sure, clarity, detail),
            DressKind.Mixed => new(AppearanceRead.Unsure, null, sure, clarity, detail),
            _ => new(AppearanceRead.Nobody, null, sure, clarity, detail),
        };
    }

    private static bool IsFirst(IReadOnlyList<Worn> all, int at)
    {
        if (all[at].Lot.Unique is null) return true;
        for (int i = 0; i < at; i++) if (all[i].Lot.Unique == all[at].Lot.Unique) return false;
        return true;
    }

    internal static string JoinLabels(IReadOnlyList<UniformPiece> pieces)
    {
        int count = 0;
        for (int i = 0; i < pieces.Count; i++) if (!string.IsNullOrWhiteSpace(pieces[i].Label)) count++;
        if (count == 0) return "";
        StringBuilder sb = new();
        int seen = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            string label = pieces[i].Label;
            if (string.IsNullOrWhiteSpace(label)) continue;
            if (seen > 0) sb.Append(seen == count - 1 ? " and " : ", ");
            sb.Append(label);
            seen++;
        }
        return sb.ToString();
    }

    private static ReadOnlySpan<char> FormatWhat(
        Span<char> buffer,
        DressKind dressKind,
        in PerceivedDress seen,
        IReadOnlyList<Worn> worn,
        IUniformRules rules,
        ref string? heapFallback)
    {
        if (seen.Read == AppearanceRead.Nobody) return WhatNobody.AsSpan();
        if (seen.Read == AppearanceRead.Unclear) return WhatUnclear.AsSpan();

        int pos = 0;
        bool ok = true;
        if (seen.Read == AppearanceRead.Uniform)
        {
            ok &= Append(buffer, ref pos, PrefixUniform.AsSpan());
            ok &= Append(buffer, ref pos, (seen.Side ?? "").AsSpan());
        }
        else if (dressKind == DressKind.Partial)
        {
            ok &= Append(buffer, ref pos, PrefixPartial.AsSpan());
            ok &= Append(buffer, ref pos, (seen.Side ?? "").AsSpan());
        }
        else
        {
            ok &= Append(buffer, ref pos, PrefixMixed.AsSpan());
        }

        if (seen.Detail)
        {
            int labelCount = 0;
            for (int i = 0; i < worn.Count; i++)
            {
                if (!IsFirst(worn, i)) continue;
                if (rules.PieceOf(worn[i].Lot) is UniformPiece piece && piece.Weight > 0f && !string.IsNullOrEmpty(piece.Side) && !string.IsNullOrWhiteSpace(piece.Label))
                    labelCount++;
            }
            if (labelCount > 0)
            {
                ok &= Append(buffer, ref pos, ":".AsSpan());
                int written = 0;
                for (int i = 0; i < worn.Count; i++)
                {
                    if (!IsFirst(worn, i)) continue;
                    if (rules.PieceOf(worn[i].Lot) is not UniformPiece piece || !(piece.Weight > 0f) || string.IsNullOrEmpty(piece.Side) || string.IsNullOrWhiteSpace(piece.Label)) continue;
                    if (written > 0) ok &= Append(buffer, ref pos, (written == labelCount - 1 ? " and " : ", ").AsSpan());
                    ok &= Append(buffer, ref pos, piece.Label.AsSpan());
                    written++;
                }
            }
        }

        if (ok) return buffer[..pos];

        StringBuilder sb = new();
        if (seen.Read == AppearanceRead.Uniform) sb.Append(PrefixUniform).Append(seen.Side);
        else if (dressKind == DressKind.Partial) sb.Append(PrefixPartial).Append(seen.Side);
        else sb.Append(PrefixMixed);
        if (seen.Detail)
        {
            List<UniformPiece> pieces = [];
            for (int i = 0; i < worn.Count; i++)
                if (IsFirst(worn, i) && rules.PieceOf(worn[i].Lot) is UniformPiece p && p.Weight > 0f && !string.IsNullOrEmpty(p.Side)) pieces.Add(p);
            string labels = JoinLabels(pieces);
            if (labels.Length > 0) sb.Append(':').Append(labels);
        }
        heapFallback = sb.ToString();
        return heapFallback.AsSpan();
    }

    private static bool Append(Span<char> dest, ref int pos, ReadOnlySpan<char> text)
    {
        if (pos + text.Length > dest.Length) return false;
        text.CopyTo(dest[pos..]);
        pos += text.Length;
        return true;
    }

    private static ReadOnlySpan<char> ParseDeedVerb(string what)
    {
        ReadOnlySpan<char> rest = what.AsSpan(PrefixDeed.Length);
        int colon = rest.IndexOf(':');
        return colon >= 0 ? rest[(colon + 1)..] : rest;
    }

    private static string? ExtractDetailAfterSecondColon(string what, int prefixLen)
    {
        int colon = what.IndexOf(':', prefixLen);
        return colon >= 0 && colon + 1 < what.Length ? what[(colon + 1)..] : null;
    }

    private static string NameOf(string id, IKnowingRules? knowing) => knowing is not null ? knowing.Name(id) : id;

    private static string ReasonText(TakenReason reason) => reason switch
    {
        TakenReason.Clothes => "clothes",
        TakenReason.PartialClothes => "partial clothes",
        TakenReason.MixedClothes => "mixed clothes",
        TakenReason.Unclear => "unclear",
        TakenReason.SawChange => "saw change",
        TakenReason.SeenCloseBefore => "seen up close earlier",
        TakenReason.KnownFace => "known face",
        TakenReason.Deed => "deed",
        TakenReason.NotByClothes => "true side",
        _ => "never seen",
    };

    private static void UpdateClear(
        ref ClearPick best,
        ClearKind kind,
        string? side,
        double at,
        double giveOrTake,
        Sure sure,
        bool own,
        double since,
        long number)
    {
        if (!best.HasValue || IsBetterByTime(at, giveOrTake, sure, own, since, number,
            best.At, best.GiveOrTake, best.Sure, best.Own, best.Since, best.Number))
        {
            best = new(true, kind, side, at, giveOrTake, sure, own, since, number);
        }
    }

    private static bool IsBetterByTime(
        double aAt, double aGot, Sure aSure, bool aOwn, double aSince, long aNum,
        double bAt, double bGot, Sure bSure, bool bOwn, double bSince, long bNum)
    {
        if (Math.Abs(aAt - bAt) <= aGot + bGot)
            return CompareQuality(aSure, aOwn, aAt, aSince, aNum, bSure, bOwn, bAt, bSince, bNum) > 0;
        return aAt > bAt;
    }

    private static int CompareQuality(
        Sure aSure, bool aOwn, double aAt, double aSince, long aNum,
        Sure bSure, bool bOwn, double bAt, double bSince, long bNum)
    {
        int cmp = ((int)aSure).CompareTo((int)bSure);
        if (cmp != 0) return cmp;
        cmp = aOwn.CompareTo(bOwn);
        if (cmp != 0) return cmp;
        cmp = aAt.CompareTo(bAt);
        if (cmp != 0) return cmp;
        cmp = aSince.CompareTo(bSince);
        if (cmp != 0) return cmp;
        return aNum.CompareTo(bNum);
    }

    private enum ClearKind { Nobody, Partial, Mixed, Uniform }

    private readonly record struct Resolution(TakenKind Kind, string? Side, TakenReason Reason, Attitude? Attitude, Sure Sure, long EntryNumber);

    private readonly record struct ClearPick(
        bool HasValue,
        ClearKind Kind,
        string? Side,
        double At,
        double GiveOrTake,
        Sure Sure,
        bool Own,
        double Since,
        long Number);

    private struct ResolveState
    {
        public IUniformRules Rules;
        public string Watcher;
        public string? WatcherSide;
        public string Subject;

        public bool HasDeed;
        public string? DeedVictimSide;
        public Attitude DeedAttitude;
        public double DeedAt;
        public double DeedGiveOrTake;
        public Sure DeedSure;
        public bool DeedOwn;
        public double DeedSince;
        public long DeedNumber;

        public bool HasFace;
        public string? FaceSide;
        public double FaceAt;
        public Sure FaceSure;
        public bool FaceOwn;
        public double FaceSince;
        public long FaceNumber;

        public bool HasChanged;
        public bool ChangedIsSaw;
        public string? ChangedSide;
        public double ChangedAt;
        public double ChangedGiveOrTake;
        public Sure ChangedSure;
        public bool ChangedOwn;
        public double ChangedSince;
        public long ChangedNumber;

        public bool HasCertainClear;
        public ClearPick BestClearAny;
        public ClearPick BestClearNonHardly;

        public bool HasUnclear;
        public double UnclearAt;
        public Sure UnclearSure;
        public long UnclearNumber;
    }

    private struct ObserveScan
    {
        public bool HasAnyClear;
        public double LatestClearAt;

        public bool HasPrevOwnClear;
        public long PrevOwnClearNumber;
        public AppearanceRead PrevOwnClearRead;
        public string? PrevOwnClearSide;
        public string? PrevOwnClearWhat;
        public Sure PrevOwnClearStoredSure;
        public double PrevOwnClearAt;
        public double PrevOwnClearFresh;

        public bool HasOwnClose;
        public long OwnCloseNumber;
        public string? OwnCloseSide;
        public double OwnCloseFresh;

        public bool HasOwnChangedSaw;
        public long OwnChangedSawNumber;
        public string? OwnChangedSawSide;
        public Sure OwnChangedSawSure;
        public double OwnChangedSawFresh;

        public bool HasOwnChangedClose;
        public long OwnChangedCloseNumber;
        public string? OwnChangedCloseSide;
        public Sure OwnChangedCloseSure;
        public double OwnChangedCloseFresh;

        public bool HasOwnUnclear;
        public long OwnUnclearNumber;
    }
}
