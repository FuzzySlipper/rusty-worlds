using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace RustyWorlds.Lasting;

/// <summary>How a site hazard affects one item stored inside a bound stash.</summary>
public enum StashItemFate
{
    /// <summary>The item survives intact in the stash (for example metal in the ashes, or stone in rain).</summary>
    Survives,

    /// <summary>The item is destroyed by the hazard (for example paper, cloth, or grain in a fire).</summary>
    Destroyed,
}

/// <summary>One item kind and total quantity lost from a stash during a site hazard.</summary>
public readonly record struct StashLoss(ItemDefinitionId Item, ulong Quantity);

/// <summary>
/// Deferred hazard damage recorded when a hazard strikes a bound stash off-site before its initial
/// <see cref="HoldsThings.Fills"/> has ever materialized. Applied automatically on first load before the player can open it.
/// </summary>
public sealed record PendingStashDamage(
    string Hazard,
    string CauseWhat,
    double Moment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? CauseBecause = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RemoveIfEmpty = false);

/// <summary>What a site part change or hazard does to a bound stash.</summary>
public readonly record struct StashExposure
{
    internal enum Kind { None, Threaten, Calm, Damage, Obliterate }

    /// <summary>Nothing happens to the stash or its contents.</summary>
    public static StashExposure None => default;

    /// <summary>The stash is threatened (e.g. fire started, wall damaged); goods stay intact and can still be evacuated.</summary>
    public static StashExposure Threaten(string hazard)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hazard);
        return new() { Action = Kind.Threaten, Hazard = hazard };
    }

    /// <summary>Any active threat on the stash has passed (e.g. fire extinguished, wall mended).</summary>
    public static StashExposure Calm { get; } = new() { Action = Kind.Calm };

    /// <summary>
    /// Evaluates every stack and unique item in the stash via <see cref="IStashRules.ItemFate"/>. Items returning
    /// <see cref="StashItemFate.Destroyed"/> are destroyed with <paramref name="cause"/> (recording clean endings in
    /// <see cref="Histories"/> for followed items), while surviving items stay in the container (such as metal in ashes).
    /// When <paramref name="removeIfEmpty"/> is true and nothing survives, the container thing itself is removed.
    /// </summary>
    public static StashExposure Damage(Cause cause, string? hazard = null, bool removeIfEmpty = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cause.What);
        return new() { Action = Kind.Damage, Cause = cause, Hazard = string.IsNullOrWhiteSpace(hazard) ? cause.What : hazard, RemoveIfEmpty = removeIfEmpty };
    }

    /// <summary>
    /// Destroys everything inside the stash and removes the container thing from the world with <paramref name="cause"/>.
    /// </summary>
    public static StashExposure Obliterate(Cause cause, string? hazard = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cause.What);
        return new() { Action = Kind.Obliterate, Cause = cause, Hazard = string.IsNullOrWhiteSpace(hazard) ? cause.What : hazard, RemoveIfEmpty = true };
    }

    internal Kind Action { get; private init; }
    internal string? Hazard { get; private init; }
    internal Cause Cause { get; private init; }
    internal bool RemoveIfEmpty { get; private init; }
}

/// <summary>An owned stash or property container linked to a part of a <see cref="Site"/>.</summary>
/// <param name="Thing">The container's <see cref="Playing.Thing.Id"/> in <see cref="Things"/> / <see cref="Contents"/>.</param>
/// <param name="Site">The <see cref="Site.Name"/> that holds it.</param>
/// <param name="Part">The <see cref="SitePart.Name"/> it sits in.</param>
/// <param name="Owner">Who owns the stash (player, NPC, household, shop, or nobody).</param>
/// <param name="Kind">Optional game-defined kind (e.g. "chest", "drawer", "warehouse").</param>
public sealed record Stash(string Thing, string Site, string Part, Owner Owner, string? Kind = null)
{
    /// <summary>Active hazard threatening this stash, or null while safe.</summary>
    public string? Threat { get; init; }

    /// <summary>World moment when the current threat began, or null while safe.</summary>
    public double? ThreatenedSince { get; init; }

    /// <summary>Whether the stash container itself has been destroyed or removed with its site part.</summary>
    public bool Destroyed { get; init; }

    /// <summary>World moment when the container was destroyed, or null while it still stands.</summary>
    public double? DestroyedAt { get; init; }

    /// <summary>Ordered deferred hazards awaiting first materialization of a stash that was hit off-site before ever loading.</summary>
    public IReadOnlyList<PendingStashDamage>? PendingDamages { get; init; }

    /// <summary>Whether the stash is currently threatened and not yet destroyed.</summary>
    public bool IsThreatened => !Destroyed && Threat is not null;
}

/// <summary>What happened to one stash when its site part changed or faced a hazard.</summary>
/// <param name="Stash">The stash after the event.</param>
/// <param name="Part">The site part involved.</param>
/// <param name="Moment">When, on the game's clock.</param>
/// <param name="Hazard">What threatened or struck it (e.g. "fire", "breach", "collapse").</param>
/// <param name="Threatened">Whether the stash became or remains threatened.</param>
/// <param name="DestroyedCount">How many total item pieces (stack quantities + unique items) were destroyed.</param>
/// <param name="SurvivingCount">How many total item pieces survived in the stash.</param>
/// <param name="ContainerRemoved">Whether the stash container thing itself was removed from the world.</param>
/// <param name="DestroyedItems">Item definitions destroyed and the total quantity of each lost.</param>
public sealed record StashImpact(
    Stash Stash,
    SitePart Part,
    double Moment,
    string Hazard,
    bool Threatened,
    ulong DestroyedCount,
    ulong SurvivingCount,
    bool ContainerRemoved,
    IReadOnlyList<StashLoss> DestroyedItems);

/// <summary>What a game decides about stashes bound to <see cref="Sites"/>.</summary>
public interface IStashRules
{
    /// <summary>
    /// Decides what happens to a bound stash when its site part changes state (for example <see cref="Left.Damaged"/> ->
    /// <see cref="StashExposure.Threaten"/>, <see cref="Left.Gone"/> -> <see cref="StashExposure.Damage"/>,
    /// <see cref="Left.Whole"/> -> <see cref="StashExposure.Calm"/>).
    /// </summary>
    StashExposure OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard);

    /// <summary>
    /// Decides whether one item inside a damaged/burning/collapsing stash survives or is destroyed.
    /// Defaults to <see cref="StashItemFate.Destroyed"/>.
    /// </summary>
    StashItemFate ItemFate(Stash stash, ItemDefinitionId item, bool isUnique, SitePart part, string hazard) => StashItemFate.Destroyed;

    /// <summary>Optional callback invoked whenever a stash is threatened, calmed, damaged, or obliterated.</summary>
    void Affected(StashImpact impact) { }
}

/// <summary>What a save has of one stash binding.</summary>
public sealed record StashState(
    string Thing,
    string Site,
    string Part,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string Owner = "",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Kind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? Threat = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double? ThreatenedSince = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Destroyed = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double? DestroyedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] IReadOnlyList<PendingStashDamage>? PendingDamages = null);

/// <summary>What a save has of all stashes bound to sites.</summary>
public sealed record StashesState(IReadOnlyList<StashState> All);

/// <summary>
/// Links persistent owned stash/property containers to parts of <see cref="Sites"/> so fires, breaches, and collapses
/// threaten or destroy stored goods according to game rules — near or far, across sleep and time jumps — while recording
/// clean endings in <see cref="Histories"/> for any followed items and sparing evacuated or surviving goods.
/// </summary>
/// <example><code>
/// Stashes stashes = new(sites, contents, stashRules, ownership);
/// stashes.Bind("shop chest", shop.Part("upper back"), Owner.Of(player), "chest");
/// // Inside ISiteRules.Changed(part, was, moment):
/// stashes.PartChanged(part, was, moment, hazard: "fire");
/// </code></example>
public sealed class Stashes
{
    private static readonly IReadOnlyList<StashImpact> NoImpacts = [];
    private static readonly IReadOnlyList<StashLoss> NoLosses = [];

    private readonly Sites sites;
    private readonly Contents contents;
    private readonly IStashRules rules;
    private readonly Ownership? ownership;
    private readonly List<Stash> all = [];
    private readonly Dictionary<string, int> byThing = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Site, string Part), List<string>> byPart = [];
    private List<(string Thing, Cause Cause)>? pendingRemovals;

    public Stashes(Sites sites, Contents contents, IStashRules rules, Ownership? ownership = null)
    {
        this.sites = sites ?? throw new ArgumentNullException(nameof(sites));
        this.contents = contents ?? throw new ArgumentNullException(nameof(contents));
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        this.ownership = ownership;
        this.contents.Stashes = this;
    }

    /// <summary>All bound stashes, in the order in which they were bound.</summary>
    public IReadOnlyList<Stash> All => all;

    /// <summary>Changes whenever a stash is bound, rebound, transferred, threatened, calmed, or destroyed.</summary>
    public ulong Revision { get; private set; }

    /// <summary>Binds a container thing to a site part with an owner.</summary>
    public Stash Bind(string thing, SitePart part, Owner owner, string? kind = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        return Bind(thing, part.Site.Name, part.Name, owner, kind);
    }

    /// <summary>Binds a container thing to a named site and part with an owner.</summary>
    public Stash Bind(string thing, string site, string part, Owner owner, string? kind = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(thing);
        ArgumentException.ThrowIfNullOrWhiteSpace(site);
        ArgumentException.ThrowIfNullOrWhiteSpace(part);
        _ = RequirePart(site, part);
        if (byThing.ContainsKey(thing)) throw new ArgumentException($"Stash '{thing}' is already bound.", nameof(thing));
        Stash stash = new(thing, site, part, owner, kind);
        AddInternal(stash);
        // Realize and persist any lazy Fills stock now so leaving before opening yields identical off-site damage/evacuation outcomes.
        if (contents.TryGet(thing, out HoldsThings? here)) MaterializeStock(here);
        Revision++;
        return stash;
    }

    /// <summary>Moves a stash binding to another site part (for example a chest carried to a new house) and clears any old threat.</summary>
    public Stash Rebind(string thing, SitePart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        int index = IndexOf(thing);
        Stash current = all[index];
        _ = RequirePart(part.Site.Name, part.Name);
        RemoveFromPartIndex(current);
        Stash updated = current with { Site = part.Site.Name, Part = part.Name, Threat = null, ThreatenedSince = null };
        all[index] = updated;
        AddToPartIndex(updated);
        Revision++;
        return updated;
    }

    /// <summary>Changes the owner of a bound stash (for example when a house or shop changes hands).</summary>
    public Stash TransferOwner(string thing, Owner owner)
    {
        int index = IndexOf(thing);
        Stash updated = all[index] with { Owner = owner };
        all[index] = updated;
        Revision++;
        return updated;
    }

    /// <summary>Removes a stash binding without touching the underlying container.</summary>
    public bool Unbind(string thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        if (!byThing.TryGetValue(thing, out int index)) return false;
        Stash removed = all[index];
        RemoveFromPartIndex(removed);
        all.RemoveAt(index);
        byThing.Remove(thing);
        for (int i = index; i < all.Count; i++) byThing[all[i].Thing] = i;
        Revision++;
        return true;
    }

    /// <summary>Looks up a bound stash by container thing id.</summary>
    public bool TryGet(string thing, [NotNullWhen(true)] out Stash? stash)
    {
        ArgumentNullException.ThrowIfNull(thing);
        if (byThing.TryGetValue(thing, out int index))
        {
            stash = all[index];
            return true;
        }
        stash = null;
        return false;
    }

    /// <summary>Whether a bound stash is currently under active threat. Allocates nothing.</summary>
    public bool IsThreatened(string thing) =>
        thing is not null && byThing.TryGetValue(thing, out int index) && all[index].IsThreatened;

    /// <summary>Whether any active stash on <paramref name="part"/> is currently threatened. Allocates nothing.</summary>
    public bool HasThreatened(SitePart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (!byPart.TryGetValue((part.Site.Name, part.Name), out List<string>? things)) return false;
        for (int i = 0; i < things.Count; i++)
            if (all[byThing[things[i]]].IsThreatened) return true;
        return false;
    }

    /// <summary>All stashes bound to a specific site part.</summary>
    public IReadOnlyList<Stash> At(SitePart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return At(part.Site.Name, part.Name);
    }

    /// <summary>All stashes bound to a site, or to one part of it when <paramref name="part"/> is given.</summary>
    public IReadOnlyList<Stash> At(string site, string? part = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(site);
        if (part is not null)
        {
            if (!byPart.TryGetValue((site, part), out List<string>? things) || things.Count == 0) return [];
            Stash[] result = new Stash[things.Count];
            for (int i = 0; i < things.Count; i++) result[i] = all[byThing[things[i]]];
            return result;
        }
        List<Stash> matching = [];
        for (int i = 0; i < all.Count; i++)
            if (all[i].Site == site) matching.Add(all[i]);
        return matching;
    }

    /// <summary>All stashes owned by <paramref name="owner"/>.</summary>
    public IReadOnlyList<Stash> OfOwner(in Owner owner)
    {
        List<Stash> matching = [];
        for (int i = 0; i < all.Count; i++)
            if (all[i].Owner == owner) matching.Add(all[i]);
        return matching;
    }

    /// <summary>All currently threatened stashes.</summary>
    public IReadOnlyList<Stash> Threatened()
    {
        List<Stash> matching = [];
        for (int i = 0; i < all.Count; i++)
            if (all[i].IsThreatened) matching.Add(all[i]);
        return matching;
    }

    /// <summary>Marks every active stash on <paramref name="part"/> as threatened by <paramref name="hazard"/>.</summary>
    public IReadOnlyList<StashImpact> Threaten(SitePart part, string hazard, double moment)
    {
        ArgumentNullException.ThrowIfNull(part);
        return Strike(part, StashExposure.Threaten(hazard), moment);
    }

    /// <summary>Clears any active threat on all stashes bound to <paramref name="part"/>.</summary>
    public IReadOnlyList<StashImpact> Calm(SitePart part, double moment)
    {
        ArgumentNullException.ThrowIfNull(part);
        return Strike(part, StashExposure.Calm, moment);
    }

    /// <summary>Clears any active threat on one bound stash. Returns false if not bound or not threatened.</summary>
    public bool Calm(string thing, double moment)
    {
        ArgumentNullException.ThrowIfNull(thing);
        if (!byThing.TryGetValue(thing, out int index)) return false;
        Stash current = all[index];
        if (!current.IsThreatened) return false;
        string hazard = current.Threat!;
        Stash updated = current with { Threat = null, ThreatenedSince = null };
        all[index] = updated;
        Revision++;
        SitePart part = RequirePart(updated.Site, updated.Part);
        rules.Affected(new StashImpact(updated, part, moment, hazard, Threatened: false, 0, 0, ContainerRemoved: false, NoLosses));
        return true;
    }

    /// <summary>
    /// Called when a site part changes state (typically from <see cref="ISiteRules.Changed"/>). Evaluates
    /// <see cref="IStashRules.OnPartChanged"/> for each active stash bound to <paramref name="part"/> and applies any
    /// threat, calm, selective item destruction, or container obliteration. Allocates nothing when no stashes are bound to the part.
    /// </summary>
    public IReadOnlyList<StashImpact> PartChanged(SitePart part, Left was, double moment, string? hazard = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (!byPart.TryGetValue((part.Site.Name, part.Name), out List<string>? things) || things.Count == 0) return NoImpacts;
        List<StashImpact>? impacts = null;
        string[] snapshot = [.. things];
        for (int i = 0; i < snapshot.Length; i++)
        {
            if (!byThing.TryGetValue(snapshot[i], out int index)) continue;
            Stash stash = all[index];
            if (stash.Destroyed) continue;
            StashExposure exposure = rules.OnPartChanged(stash, part, was, moment, hazard);
            if (Apply(index, part, exposure, moment) is StashImpact impact)
                (impacts ??= []).Add(impact);
        }
        return impacts ?? NoImpacts;
    }

    /// <summary>Applies an explicit <see cref="StashExposure"/> to every active stash on <paramref name="part"/>.</summary>
    public IReadOnlyList<StashImpact> Strike(SitePart part, StashExposure exposure, double moment)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (exposure.Action == StashExposure.Kind.None) return NoImpacts;
        if (!byPart.TryGetValue((part.Site.Name, part.Name), out List<string>? things) || things.Count == 0) return NoImpacts;
        List<StashImpact>? impacts = null;
        string[] snapshot = [.. things];
        for (int i = 0; i < snapshot.Length; i++)
        {
            if (!byThing.TryGetValue(snapshot[i], out int index)) continue;
            if (all[index].Destroyed) continue;
            if (Apply(index, part, exposure, moment) is StashImpact impact)
                (impacts ??= []).Add(impact);
        }
        return impacts ?? NoImpacts;
    }

    /// <summary>
    /// Evacuates goods from a stash container to another container (here or away), moving as much as fits while
    /// preserving item ownership (<see cref="Goes.StaysTheirs"/>) and recording <paramref name="cause"/> in <see cref="Histories"/>.
    /// </summary>
    public Handover? Evacuate(string fromThing, string toThing, out Refused? why, Cause? cause = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fromThing);
        ArgumentException.ThrowIfNullOrWhiteSpace(toThing);
        Deal deal = new(new Goes(fromThing, toThing, Portion.Everything) { AsFarAsItFits = true, StaysTheirs = true })
        {
            Cause = cause ?? new("evacuated"),
        };
        return contents.Do(deal, out why);
    }

    /// <summary>Evacuates goods from a stash container into an actor's pack, moving as much as fits while preserving ownership.</summary>
    public Handover? Evacuate(string fromThing, ActorId toPerson, out Refused? why, Cause? cause = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fromThing);
        Deal deal = new(new Goes(fromThing, toPerson, Portion.Everything) { AsFarAsItFits = true, StaysTheirs = true })
        {
            Cause = cause ?? new("evacuated", toPerson),
        };
        return contents.Do(deal, out why);
    }

    /// <summary>Reads all stash bindings for saving.</summary>
    public StashesState Read()
    {
        StashState[] states = new StashState[all.Count];
        for (int i = 0; i < all.Count; i++)
        {
            Stash one = all[i];
            states[i] = new(one.Thing, one.Site, one.Part, WriteOwner(one.Owner), one.Kind, one.Threat, one.ThreatenedSince, one.Destroyed, one.DestroyedAt, one.PendingDamages);
        }
        return new(states);
    }

    /// <summary>Restores stash bindings from a save. Every referenced site and part must already exist in <see cref="Sites"/>.</summary>
    public void Restore(StashesState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        all.Clear();
        byThing.Clear();
        byPart.Clear();
        pendingRemovals?.Clear();
        foreach (StashState one in saved.All)
        {
            _ = RequirePart(one.Site, one.Part);
            if (byThing.ContainsKey(one.Thing)) throw new ArgumentException($"Saved stashes contain duplicate thing '{one.Thing}'.", nameof(saved));
            Stash restored = new(one.Thing, one.Site, one.Part, ReadOwner(one.Owner), one.Kind)
            {
                Threat = one.Threat,
                ThreatenedSince = one.ThreatenedSince,
                Destroyed = one.Destroyed,
                DestroyedAt = one.DestroyedAt,
                PendingDamages = one.PendingDamages is { Count: > 0 } pending ? [.. pending] : null,
            };
            AddInternal(restored);
            if (!restored.Destroyed && contents.TryGet(restored.Thing, out HoldsThings? here)) OnLoaded(here);
        }
        Revision++;
    }

    /// <summary>
    /// Called by <see cref="Contents.Here"/> when a container enters the scene: realizes lazy <see cref="HoldsThings.Fills"/>
    /// on bound stashes so leaving before opening persists their stock, and applies any <see cref="Stash.PendingDamages"/>
    /// recorded while the stash was unloaded before first access. Allocates nothing for non-stash things.
    /// </summary>
    internal void OnLoaded(HoldsThings its)
    {
        if (its.Thing is not string thing || !byThing.TryGetValue(thing, out int index)) return;
        Stash current = all[index];
        if (current.Destroyed) return;
        MaterializeStock(its);
        if (current.PendingDamages is not { Count: > 0 } pendingList) return;

        SitePart part = RequirePart(current.Site, current.Part);
        all[index] = current with { PendingDamages = null };
        Revision++;

        for (int p = 0; p < pendingList.Count; p++)
        {
            PendingStashDamage pending = pendingList[p];
            if (!byThing.TryGetValue(thing, out index)) return;
            current = all[index];
            if (current.Destroyed) return;

            Cause cause = new(pending.CauseWhat, Because: pending.CauseBecause);
            (ulong destroyedCount, ulong survivingCount, IReadOnlyList<StashLoss> losses) = DamageItems(current, part, pending.Hazard, cause, destroyAll: false);
            bool remove = pending.RemoveIfEmpty && survivingCount == 0 && !contents.Things.IsGone(current.Thing);
            Stash updated = current with
            {
                PendingDamages = null,
                Destroyed = remove ? true : current.Destroyed,
                DestroyedAt = remove ? pending.Moment : current.DestroyedAt,
            };
            all[index] = updated;
            Revision++;
            if (remove) (pendingRemovals ??= []).Add((current.Thing, cause));
            rules.Affected(new StashImpact(updated, part, pending.Moment, pending.Hazard, Threatened: false, destroyedCount, survivingCount, remove, losses));
            if (remove) return;
        }
    }

    /// <summary>Flushes any empty containers marked for removal during <see cref="OnLoaded"/> once <see cref="Things.Add"/> has returned.</summary>
    internal void FlushRemovals()
    {
        if (pendingRemovals is not { Count: > 0 }) return;
        for (int i = 0; i < pendingRemovals.Count; i++)
        {
            (string thing, Cause cause) = pendingRemovals[i];
            if (!contents.Things.IsGone(thing)) RemoveStash(thing, cause);
        }
        pendingRemovals.Clear();
    }

    private static void MaterializeStock(HoldsThings its)
    {
        if (its.Fills is null || its.Filled is not null) return;
        _ = its.Container;
        its.Touch();
    }

    private StashImpact? Apply(int index, SitePart part, StashExposure exposure, double moment)
    {
        Stash current = all[index];
        switch (exposure.Action)
        {
            case StashExposure.Kind.None:
                return null;

            case StashExposure.Kind.Threaten:
            {
                if (current.Threat == exposure.Hazard) return null;
                Stash updated = current with { Threat = exposure.Hazard, ThreatenedSince = current.ThreatenedSince ?? moment };
                all[index] = updated;
                Revision++;
                StashImpact impact = new(updated, part, moment, exposure.Hazard!, Threatened: true, 0, 0, ContainerRemoved: false, NoLosses);
                rules.Affected(impact);
                return impact;
            }

            case StashExposure.Kind.Calm:
            {
                if (!current.IsThreatened) return null;
                string wasHazard = current.Threat!;
                Stash updated = current with { Threat = null, ThreatenedSince = null };
                all[index] = updated;
                Revision++;
                StashImpact impact = new(updated, part, moment, wasHazard, Threatened: false, 0, 0, ContainerRemoved: false, NoLosses);
                rules.Affected(impact);
                return impact;
            }

            case StashExposure.Kind.Damage:
            {
                string hazard = exposure.Hazard!;
                bool loadedHere = contents.TryGet(current.Thing, out _);
                bool hasPersistedStock = loadedHere || contents.Things.KeptOf(current.Thing, "holds") is not null;
                if (!hasPersistedStock && !contents.Things.IsGone(current.Thing))
                {
                    // Stash has never been loaded or persisted yet; append deferred damage in order so first load applies every hazard before access.
                    PendingStashDamage next = new(hazard, exposure.Cause.What, moment, exposure.Cause.Because, exposure.RemoveIfEmpty);
                    IReadOnlyList<PendingStashDamage> queue = current.PendingDamages is { Count: > 0 } existing ? [.. existing, next] : [next];
                    Stash deferred = current with
                    {
                        Threat = null,
                        ThreatenedSince = null,
                        PendingDamages = queue,
                    };
                    all[index] = deferred;
                    Revision++;
                    return null;
                }

                (ulong destroyedCount, ulong survivingCount, IReadOnlyList<StashLoss> losses) = DamageItems(current, part, hazard, exposure.Cause, destroyAll: false);
                bool removed = false;
                Stash updated = current with { Threat = null, ThreatenedSince = null, PendingDamages = null };
                if (exposure.RemoveIfEmpty && survivingCount == 0 && !contents.Things.IsGone(current.Thing))
                {
                    RemoveStash(current.Thing, exposure.Cause);
                    removed = true;
                    updated = updated with { Destroyed = true, DestroyedAt = moment };
                }
                all[index] = updated;
                Revision++;
                StashImpact impact = new(updated, part, moment, hazard, Threatened: false, destroyedCount, survivingCount, removed, losses);
                rules.Affected(impact);
                return impact;
            }

            case StashExposure.Kind.Obliterate:
            {
                string hazard = exposure.Hazard!;
                (ulong destroyedCount, _, IReadOnlyList<StashLoss> losses) = DamageItems(current, part, hazard, exposure.Cause, destroyAll: true);
                bool removed = false;
                if (!contents.Things.IsGone(current.Thing))
                {
                    RemoveStash(current.Thing, exposure.Cause);
                    removed = true;
                }
                Stash updated = current with { Threat = null, ThreatenedSince = null, PendingDamages = null, Destroyed = true, DestroyedAt = moment };
                all[index] = updated;
                Revision++;
                StashImpact impact = new(updated, part, moment, hazard, Threatened: false, destroyedCount, SurvivingCount: 0, removed, losses);
                rules.Affected(impact);
                return impact;
            }

            default:
                return null;
        }
    }

    /// <summary>Destroys affected stacks and unique items inside a stash container (here or away) with a single edit and cause.</summary>
    private (ulong Destroyed, ulong Surviving, IReadOnlyList<StashLoss> Losses) DamageItems(Stash stash, SitePart part, string hazard, Cause cause, bool destroyAll)
    {
        if (contents.TryGet(stash.Thing, out HoldsThings? here)) MaterializeStock(here);

        ulong destroyed = 0, surviving = 0;
        Dictionary<ItemDefinitionId, ulong>? byItem = null;
        List<EntityId>? goneEntities = null;

        bool changed = contents.Change(stash.Thing, (edit, container) =>
        {
            InventoryView view = edit.Inventory.View(container.Owner);
            foreach (InventoryStack stack in view.Stacks)
            {
                if ((destroyAll || rules.ItemFate(stash, stack.Definition, isUnique: false, part, hazard) == StashItemFate.Destroyed) && container.LetsGo(stack))
                {
                    if (edit.UseStack(container, stack.Id, stack.Quantity))
                    {
                        destroyed += stack.Quantity;
                        byItem ??= [];
                        byItem[stack.Definition] = byItem.GetValueOrDefault(stack.Definition) + stack.Quantity;
                        continue;
                    }
                }
                surviving += stack.Quantity;
            }

            foreach (UniqueInventoryItem item in view.UniqueItems)
            {
                if ((destroyAll || rules.ItemFate(stash, item.Definition, isUnique: true, part, hazard) == StashItemFate.Destroyed) && container.LetsGo(item))
                {
                    if (edit.IsWorn(container, item.Entity)) edit.TakeOff(container, item.Entity);
                    if (edit.UseUnique(container, item.Entity))
                    {
                        destroyed++;
                        byItem ??= [];
                        byItem[item.Definition] = byItem.GetValueOrDefault(item.Definition) + 1;
                        (goneEntities ??= []).Add(item.Entity);
                        continue;
                    }
                }
                surviving++;
            }
        }, cause);

        if (!changed) return (0, 0, NoLosses);
        if (goneEntities is not null) contents.NotifyGone(goneEntities);
        if (byItem is null) return (0, surviving, NoLosses);
        StashLoss[] losses = new StashLoss[byItem.Count];
        int i = 0;
        foreach ((ItemDefinitionId id, ulong quantity) in byItem) losses[i++] = new(id, quantity);
        return (destroyed, surviving, losses);
    }

    /// <summary>Removes a stash container from the world with its destruction cause so <see cref="Histories"/> records any remaining followed items.</summary>
    private void RemoveStash(string thing, Cause cause) => contents.Things.Remove(thing, cause);

    private SitePart RequirePart(string siteName, string partName)
    {
        if (!sites.TryGet(siteName, out Site? site)) throw new ArgumentException($"There is no site '{siteName}'.", nameof(siteName));
        return site.Part(partName);
    }

    private int IndexOf(string thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        return byThing.TryGetValue(thing, out int index) ? index : throw new ArgumentException($"Stash '{thing}' is not bound.", nameof(thing));
    }

    private void AddInternal(Stash stash)
    {
        byThing.Add(stash.Thing, all.Count);
        all.Add(stash);
        AddToPartIndex(stash);
    }

    private void AddToPartIndex(Stash stash)
    {
        (string, string) key = (stash.Site, stash.Part);
        if (!byPart.TryGetValue(key, out List<string>? list)) byPart.Add(key, list = []);
        list.Add(stash.Thing);
    }

    private void RemoveFromPartIndex(Stash stash)
    {
        (string, string) key = (stash.Site, stash.Part);
        if (byPart.TryGetValue(key, out List<string>? list) && list.Remove(stash.Thing) && list.Count == 0)
            byPart.Remove(key);
    }

    private string WriteOwner(in Owner owner)
    {
        if (ownership is not null) return ownership.Write(owner);
        if (owner.Person is ActorId who) return $"@{who.Value.ToString(CultureInfo.InvariantCulture)}";
        return owner.Group is string group ? Uri.EscapeDataString(group) : "";
    }

    private Owner ReadOwner(string written)
    {
        if (ownership is not null) return ownership.ReadOwner(written);
        if (string.IsNullOrEmpty(written)) return Owner.Nobody;
        if (written[0] != '@') return Owner.Of(Uri.UnescapeDataString(written));
        return Owner.Of(new ActorId(ulong.Parse(written[1..], CultureInfo.InvariantCulture)));
    }
}
