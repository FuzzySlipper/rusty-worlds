using System.Globalization;
using System.Text.Json.Serialization;
using RustyWorlds.Trading;

namespace RustyWorlds.Lasting;

/// <summary>Standard domain-neutral event kinds for <see cref="Chronicle"/>. Games may use these or any custom words.</summary>
public static class ChronicleKind
{
    public const string Death = "death";
    public const string SiteDamaged = "site.damaged";
    public const string SiteDestroyed = "site.destroyed";
    public const string SiteRebuilt = "site.rebuilt";
    public const string StashThreatened = "stash.threatened";
    public const string StashDestroyed = "stash.destroyed";
    public const string StashEvacuated = "stash.evacuated";
    public const string Deal = "deal";
    public const string DirectiveIssued = "directive.issued";
    public const string DirectiveExecuted = "directive.executed";
    public const string DirectivePaused = "directive.paused";
    public const string DirectiveResumed = "directive.resumed";
    public const string DirectiveRedirected = "directive.redirected";
    public const string DirectiveEnded = "directive.ended";
    public const string QuestMilestone = "quest.milestone";
    public const string PoliticalMilestone = "political.milestone";

    /// <summary>Maps a <see cref="IDirectiveRules.Changed"/> event word to a <see cref="ChronicleKind"/>, or null for unknown events.</summary>
    public static string? ForDirectiveChange(string what) => what switch
    {
        "issued" => DirectiveIssued,
        "executed" => DirectiveExecuted,
        "paused" or "evacuated" or "partially evacuated" => DirectivePaused,
        "resumed" => DirectiveResumed,
        "redirected" => DirectiveRedirected,
        "completed" or "cancelled" or "aborted" => DirectiveEnded,
        _ => null,
    };
}

/// <summary>One immutable, append-only fact recorded in a <see cref="Chronicle"/>.</summary>
/// <param name="Sequence">Monotonically increasing 1-based entry id. Never reused.</param>
/// <param name="At">World moment on the game's clock when the fact occurred.</param>
/// <param name="Kind">Short event kind (see <see cref="ChronicleKind"/> or any game-defined string).</param>
/// <param name="Place">Where it happened (place, town, region, or site name), or null if placeless.</param>
/// <param name="Subject">Primary thing, site, directive, quest, or entity the fact is about, or null.</param>
/// <param name="Cause">Why or by what it happened (e.g. "fire", "arrow", "breach", "sold"), or null.</param>
/// <param name="Actors">Involved actors or parties (stable names or ids), or null/empty when none.</param>
/// <param name="PlayerInvolved">Whether the player caused, participated in, or directly owned the subject.</param>
/// <param name="Summary">Optional short human-readable fact line.</param>
/// <param name="Facts">Optional compact key-value details for end-of-run scoring, filtering, or narration.</param>
public sealed record ChronicleEntry(
    long Sequence,
    double At,
    string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Place = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Subject = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Cause = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] IReadOnlyList<string>? Actors = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool PlayerInvolved = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Summary = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] IReadOnlyDictionary<string, string>? Facts = null);

/// <summary>Compact serializable snapshot of a <see cref="Chronicle"/>.</summary>
/// <param name="NextSequence">Highest sequence number assigned so far (0 when empty).</param>
/// <param name="Entries">Recorded entries in append order.</param>
public sealed record ChronicleState(long NextSequence, IReadOnlyList<ChronicleEntry> Entries);

/// <summary>Filter criteria for querying a <see cref="Chronicle"/>. Every null field matches anything.</summary>
public readonly record struct ChronicleQuery
{
    public string? Place { get; init; }
    public string? Actor { get; init; }
    public string? Kind { get; init; }

    /// <summary>Optional prefix match on <see cref="ChronicleEntry.Kind"/> (for example "site." or "directive.").</summary>
    public string? KindPrefix { get; init; }

    public string? Subject { get; init; }
    public string? Cause { get; init; }
    public bool? PlayerInvolved { get; init; }

    /// <summary>Inclusive lower bound on <see cref="ChronicleEntry.At"/>.</summary>
    public double? From { get; init; }

    /// <summary>Inclusive upper bound on <see cref="ChronicleEntry.At"/>.</summary>
    public double? Until { get; init; }

    /// <summary>Only entries with <see cref="ChronicleEntry.Sequence"/> strictly greater than this value.</summary>
    public long? AfterSequence { get; init; }

    /// <summary>Whether <paramref name="entry"/> satisfies every active filter criterion. Allocates nothing.</summary>
    public bool Matches(ChronicleEntry entry)
    {
        if (AfterSequence is long after && entry.Sequence <= after) return false;
        if (From is double from && entry.At < from) return false;
        if (Until is double until && entry.At > until) return false;
        if (PlayerInvolved is bool involved && entry.PlayerInvolved != involved) return false;
        if (Kind is not null && !string.Equals(entry.Kind, Kind, StringComparison.Ordinal)) return false;
        if (KindPrefix is not null && !entry.Kind.StartsWith(KindPrefix, StringComparison.Ordinal)) return false;
        if (Place is not null && !string.Equals(entry.Place, Place, StringComparison.Ordinal)) return false;
        if (Subject is not null && !string.Equals(entry.Subject, Subject, StringComparison.Ordinal)) return false;
        if (Cause is not null && !string.Equals(entry.Cause, Cause, StringComparison.Ordinal)) return false;
        if (Actor is not null)
        {
            IReadOnlyList<string>? actors = entry.Actors;
            if (actors is null) return false;
            bool found = false;
            for (int i = 0; i < actors.Count; i++)
            {
                if (string.Equals(actors[i], Actor, StringComparison.Ordinal))
                {
                    found = true;
                    break;
                }
            }
            if (!found) return false;
        }
        return true;
    }
}

/// <summary>
/// Lightweight, domain-neutral append-only world fact ledger. Records deaths, site destruction and rebuilds, stash
/// losses and evacuations, major deals and standing directives, and quest or political milestones without forcing an event bus.
/// </summary>
public sealed class Chronicle
{
    private readonly List<ChronicleEntry> entries = [];
    private long sequence;

    /// <summary>All recorded facts in strict append order.</summary>
    public IReadOnlyList<ChronicleEntry> Entries => entries;

    /// <summary>How many entries have been recorded.</summary>
    public int Count => entries.Count;

    /// <summary>Highest assigned sequence id (0 while empty).</summary>
    public long LastSequence => sequence;

    /// <summary>Changes with every appended entry or restore.</summary>
    public ulong Revision { get; private set; }

    /// <summary>Most recently recorded entry, or null while empty.</summary>
    public ChronicleEntry? Last => entries.Count > 0 ? entries[^1] : null;

    /// <summary>Appends a new immutable fact to the chronicle.</summary>
    public ChronicleEntry Record(
        double at,
        string kind,
        string? place = null,
        string? subject = null,
        string? cause = null,
        IReadOnlyList<string>? actors = null,
        bool playerInvolved = false,
        string? summary = null,
        IReadOnlyDictionary<string, string>? facts = null)
    {
        if (!double.IsFinite(at)) throw new ArgumentOutOfRangeException(nameof(at), "Chronicle timestamp must be finite.");
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);

        string[]? copiedActors = actors is { Count: > 0 } ? CopyActors(actors) : null;
        Dictionary<string, string>? copiedFacts = facts is { Count: > 0 } ? new Dictionary<string, string>(facts, StringComparer.Ordinal) : null;

        ChronicleEntry entry = new(++sequence, at, kind, place, subject, cause, copiedActors, playerInvolved, summary, copiedFacts);
        entries.Add(entry);
        Revision++;
        return entry;
    }

    /// <summary>Looks up an entry by sequence id in O(log N) time with zero allocations, or null if not found.</summary>
    public ChronicleEntry? BySequence(long id)
    {
        int lo = 0, hi = entries.Count - 1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            long current = entries[mid].Sequence;
            if (current == id) return entries[mid];
            if (current < id) lo = mid + 1;
            else hi = mid - 1;
        }
        return null;
    }

    /// <summary>Populates <paramref name="into"/> with every entry matching <paramref name="filter"/>. Zero allocations once <paramref name="into"/> has capacity.</summary>
    public int Query(in ChronicleQuery filter, List<ChronicleEntry> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        for (int i = 0; i < entries.Count; i++)
        {
            ChronicleEntry entry = entries[i];
            if (filter.Matches(entry)) into.Add(entry);
        }
        return into.Count;
    }

    /// <summary>Counts entries matching <paramref name="filter"/> with zero allocations.</summary>
    public int CountMatching(in ChronicleQuery filter)
    {
        int count = 0;
        for (int i = 0; i < entries.Count; i++)
            if (filter.Matches(entries[i])) count++;
        return count;
    }

    /// <summary>Returns all entries matching <paramref name="filter"/>.</summary>
    public IReadOnlyList<ChronicleEntry> Where(in ChronicleQuery filter)
    {
        List<ChronicleEntry> result = [];
        Query(filter, result);
        return result;
    }

    public IReadOnlyList<ChronicleEntry> ByPlace(string place) => Where(new ChronicleQuery { Place = place });
    public IReadOnlyList<ChronicleEntry> ByActor(string actor) => Where(new ChronicleQuery { Actor = actor });
    public IReadOnlyList<ChronicleEntry> ByKind(string kind) => Where(new ChronicleQuery { Kind = kind });
    public IReadOnlyList<ChronicleEntry> ForPlayer() => Where(new ChronicleQuery { PlayerInvolved = true });
    public IReadOnlyList<ChronicleEntry> Between(double from, double until) => Where(new ChronicleQuery { From = from, Until = until });

    // Explicit, typed recording helpers (no event bus required).

    /// <summary>Records an actor's death.</summary>
    public ChronicleEntry RecordDeath(
        double at,
        string victim,
        string? place = null,
        string? killer = null,
        string? cause = null,
        bool playerInvolved = false,
        string? summary = null,
        IReadOnlyDictionary<string, string>? facts = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(victim);
        string[] actors = string.IsNullOrWhiteSpace(killer) ? [victim] : [victim, killer];
        return Record(at, ChronicleKind.Death, place, subject: victim, cause: cause, actors: actors, playerInvolved: playerInvolved, summary: summary, facts: facts);
    }

    /// <summary>Records a lasting <see cref="SitePart"/> state change (damaged, destroyed, or rebuilt). Returns null if <see cref="SitePart.Left"/> equals <paramref name="was"/>.</summary>
    public ChronicleEntry? RecordSiteChange(
        SitePart part,
        Left was,
        double at,
        string? cause = null,
        bool playerInvolved = false,
        IReadOnlyList<string>? actors = null,
        string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (part.Left == was) return null;
        string kind = part.Left == Left.Gone ? ChronicleKind.SiteDestroyed
            : part.Left < was ? ChronicleKind.SiteRebuilt
            : ChronicleKind.SiteDamaged;
        Dictionary<string, string> facts = new(StringComparer.Ordinal)
        {
            ["part"] = part.Name,
            ["was"] = was.ToString(),
            ["now"] = part.Left.ToString(),
        };
        return Record(at, kind, place: part.Site.Name, subject: $"{part.Site.Name}.{part.Name}", cause: cause, actors: actors, playerInvolved: playerInvolved, summary: summary, facts: facts);
    }

    /// <summary>Records a <see cref="StashImpact"/> (threat, destruction, or obliteration). Returns null when nothing was threatened or lost.</summary>
    public ChronicleEntry? RecordStashImpact(
        StashImpact impact,
        bool playerInvolved = false,
        IReadOnlyList<string>? actors = null,
        string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(impact);
        if (!impact.Threatened && impact.DestroyedCount == 0 && !impact.ContainerRemoved) return null;
        string kind = impact.DestroyedCount > 0 || impact.ContainerRemoved ? ChronicleKind.StashDestroyed : ChronicleKind.StashThreatened;
        Dictionary<string, string> facts = new(StringComparer.Ordinal)
        {
            ["part"] = impact.Part.Name,
            ["destroyed"] = impact.DestroyedCount.ToString(CultureInfo.InvariantCulture),
            ["surviving"] = impact.SurvivingCount.ToString(CultureInfo.InvariantCulture),
        };
        if (impact.ContainerRemoved) facts["containerRemoved"] = "true";
        return Record(impact.Moment, kind, place: impact.Part.Site.Name, subject: impact.Stash.Thing, cause: impact.Hazard, actors: actors, playerInvolved: playerInvolved, summary: summary, facts: facts);
    }

    /// <summary>Records goods evacuated from a threatened stash.</summary>
    public ChronicleEntry RecordStashEvacuated(
        Stash stash,
        string destination,
        double at,
        ulong movedCount,
        string? cause = null,
        bool playerInvolved = false,
        IReadOnlyList<string>? actors = null,
        string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(stash);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        Dictionary<string, string> facts = new(StringComparer.Ordinal)
        {
            ["destination"] = destination,
            ["moved"] = movedCount.ToString(CultureInfo.InvariantCulture),
        };
        return Record(at, ChronicleKind.StashEvacuated, place: stash.Site, subject: stash.Thing, cause: cause ?? stash.Threat, actors: actors, playerInvolved: playerInvolved, summary: summary, facts: facts);
    }

    /// <summary>Records a major deal or trade event.</summary>
    public ChronicleEntry RecordDeal(
        double at,
        string subject,
        string? place = null,
        IReadOnlyList<string>? actors = null,
        string? cause = null,
        bool playerInvolved = false,
        string? summary = null,
        IReadOnlyDictionary<string, string>? facts = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        return Record(at, ChronicleKind.Deal, place, subject, cause, actors, playerInvolved, summary, facts);
    }

    /// <summary>Records a standing directive lifecycle event (issued, executed, paused, evacuated, or ended).</summary>
    public ChronicleEntry RecordDirective(
        Directive directive,
        double at,
        string? kind = null,
        string? cause = null,
        bool playerInvolved = false,
        string? summary = null)
    {
        ArgumentNullException.ThrowIfNull(directive);
        string resolvedKind = kind ?? directive.Status switch
        {
            DirectiveStatus.Paused => ChronicleKind.DirectivePaused,
            DirectiveStatus.Completed or DirectiveStatus.Cancelled => ChronicleKind.DirectiveEnded,
            _ => directive.Runs == 0 ? ChronicleKind.DirectiveIssued : ChronicleKind.DirectiveExecuted,
        };
        Dictionary<string, string> facts = new(StringComparer.Ordinal)
        {
            ["number"] = directive.Number.ToString(CultureInfo.InvariantCulture),
            ["posture"] = directive.Posture,
            ["status"] = directive.Status.ToString(),
        };
        return Record(at, resolvedKind, place: directive.Site, subject: $"{directive.Kind}:{directive.Agent}", cause: cause ?? directive.PauseReason, actors: [directive.Agent], playerInvolved: playerInvolved, summary: summary ?? directive.LastSummary, facts: facts);
    }

    /// <summary>Records a quest milestone or outcome.</summary>
    public ChronicleEntry RecordQuestMilestone(
        double at,
        string quest,
        string milestone,
        string? place = null,
        IReadOnlyList<string>? actors = null,
        bool playerInvolved = true,
        string? summary = null,
        IReadOnlyDictionary<string, string>? facts = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(quest);
        ArgumentException.ThrowIfNullOrWhiteSpace(milestone);
        return Record(at, ChronicleKind.QuestMilestone, place, subject: quest, cause: milestone, actors: actors, playerInvolved: playerInvolved, summary: summary, facts: facts);
    }

    /// <summary>Records a political, faction, or leadership milestone.</summary>
    public ChronicleEntry RecordPoliticalMilestone(
        double at,
        string subject,
        string cause,
        string? place = null,
        IReadOnlyList<string>? actors = null,
        bool playerInvolved = false,
        string? summary = null,
        IReadOnlyDictionary<string, string>? facts = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(cause);
        return Record(at, ChronicleKind.PoliticalMilestone, place, subject, cause, actors, playerInvolved: playerInvolved, summary: summary, facts: facts);
    }

    /// <summary>Reads the full append-only ledger for saving.</summary>
    public ChronicleState Read() => new(sequence, [.. entries]);

    /// <summary>Restores the chronicle from a save, validating strictly increasing sequence ids.</summary>
    public void Restore(ChronicleState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (saved.NextSequence < 0) throw new ArgumentOutOfRangeException(nameof(saved), "NextSequence cannot be negative.");
        long previous = 0;
        List<ChronicleEntry> restored = new(saved.Entries.Count);
        foreach (ChronicleEntry entry in saved.Entries)
        {
            if (entry.Sequence <= previous)
                throw new ArgumentException($"Chronicle entry sequence {entry.Sequence} is not strictly greater than {previous}.", nameof(saved));
            if (!double.IsFinite(entry.At))
                throw new ArgumentException($"Chronicle entry #{entry.Sequence} has non-finite timestamp {entry.At}.", nameof(saved));
            if (string.IsNullOrWhiteSpace(entry.Kind))
                throw new ArgumentException($"Chronicle entry #{entry.Sequence} has empty Kind.", nameof(saved));
            previous = entry.Sequence;
            restored.Add(entry with
            {
                Actors = entry.Actors is { Count: > 0 } ? CopyActors(entry.Actors) : null,
                Facts = entry.Facts is { Count: > 0 } ? new Dictionary<string, string>(entry.Facts, StringComparer.Ordinal) : null,
            });
        }
        if (saved.NextSequence < previous)
            throw new ArgumentException($"Chronicle NextSequence ({saved.NextSequence}) is behind last entry ({previous}).", nameof(saved));
        entries.Clear();
        entries.AddRange(restored);
        sequence = saved.NextSequence;
        Revision++;
    }

    private static string[] CopyActors(IReadOnlyList<string> actors)
    {
        string[] copy = new string[actors.Count];
        for (int i = 0; i < actors.Count; i++) copy[i] = actors[i];
        return copy;
    }
}
