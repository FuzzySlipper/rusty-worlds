using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;

namespace RustyWorlds.Containers;

/// <summary>What a game says for the histories of what is followed.</summary>
public interface IHistoryRules
{
    /// <summary>What something is called that holds things, or somebody: "the smith". It is written down, for by the time somebody asks they may be long gone.</summary>
    string Call(in Holder who);

    /// <summary>What a spot is called, so that somebody could find it: "beside the smithy's door". Null when there is no word for it.</summary>
    string? Call(in Spot where) => null;

    /// <summary>Something that is followed is missing, and nothing said how. That is a fault of the program.</summary>
    void Warn(string what);
}

/// <summary>
/// What has become of whatever somebody cares about, by its own name, until its end and beyond: who had it, and that it was put,
/// sold, stolen, burnt or cleared away with its place. It is what is true, and not what anybody knows of it.
/// <para>What is followed has a name of its own, which lies beside it as its mark does (<see cref="ItemMarks"/>). It goes with it
/// through every <see cref="ContainerEdit"/>, and what has a name never becomes one with others of its kind. The game writes the name down with
/// it (<see cref="NameOf(EntityId)"/>) and says it again when it reads (<see cref="Set(EntityId, string?)"/>), for its number is another one then.</para>
/// <para>Whatever isn't followed costs nothing.</para>
/// </summary>
/// <example><code>
/// Histories histories = new(rules, saved?.Histories);
/// ItemContainers containers = new(store, definitions) { Histories = histories };
/// Contents contents = new(things, ledger, roster, containers, content);
/// contents.Follow("the smith's ring", lot, new("given", smith));
/// contents.Do(new Deal(new Goes(you, pedlar, ring), new Goes(pedlar, you, coin, 5)) { Cause = new("sold", you) }, out _);
/// histories.Of("the smith's ring")?.Last;
/// </code></example>
public sealed class Histories
{
    /// <summary>How many lines are left of one that is over and that nobody waits for.</summary>
    private const int AfterItsEnd = 6;

    /// <summary>What has a name now: a single item, or a stack with one piece in it.</summary>
    private readonly record struct Piece(EntityId? Item, StackPlace Stack);

    private readonly IHistoryRules rules;
    private readonly int keeps;
    private readonly Dictionary<string, History> all = new(StringComparer.Ordinal);
    private readonly Dictionary<EntityId, string> items = [];
    private readonly Dictionary<StackPlace, string> stacks = [];
    // Where each name lies that is in the store now. What sleeps in a chest is only a text.
    private readonly Dictionary<string, Piece> pieces = new(StringComparer.Ordinal);
    // Everything that isn't over, by what has it.
    private readonly Dictionary<Holder, List<string>> held = [];
    // What was begun when a thing was first filled, and nothing has become of since.
    private readonly HashSet<string> provisional = new(StringComparer.Ordinal);
    private Contents? contents;
    // From when a save is read until the game goes on: until then not everything is where it belongs, and nothing is missing.
    private bool loading;

    /// <param name="rules">What the game says.</param>
    /// <param name="saved">What <see cref="Read"/> said, or null in a new game. It has to be there before anything is read that has a name.</param>
    /// <param name="keeps">How many lines a history has at most. When there are more, those after the first go, the oldest first.</param>
    public Histories(IHistoryRules rules, IReadOnlyList<History>? saved = null, int keeps = 20)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentOutOfRangeException.ThrowIfLessThan(keeps, AfterItsEnd);
        (this.rules, this.keeps) = (rules, keeps);
        if (saved is not null) Restore(saved);
    }

    /// <summary>Changes with every name that comes to lie beside something or doesn't any more.</summary>
    internal ulong Revision { get; private set; }

    /// <summary>Whether anything is followed that isn't over.</summary>
    internal bool IsAny => held.Count > 0 || pieces.Count > 0;

    /// <summary>Everything that was ever followed and hasn't been forgotten.</summary>
    public IReadOnlyCollection<History> All => all.Values;

    /// <summary>All that is known of it, also when it no longer exists. Null for a name that was never followed.</summary>
    public History? Of(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return all.GetValueOrDefault(name);
    }

    /// <summary>What an item is followed as, for the game to write down with it, or null.</summary>
    public string? NameOf(EntityId item) => items.Count == 0 ? null : items.GetValueOrDefault(item);

    /// <summary>The same for a stack.</summary>
    public string? NameOf(StackPlace stack) => stacks.Count == 0 ? null : stacks.GetValueOrDefault(stack);

    /// <summary>Says again what an item is followed as, when the game has read it. A name that isn't followed, is over, or lies beside something else already is left out with a warning.</summary>
    public void Set(EntityId item, string? name)
    {
        if (NameOf(item) is string had) Unname(had);
        if (IsFree(name)) Name(name!, new(item, default));
    }

    /// <inheritdoc cref="Set(EntityId, string?)"/>
    public void Set(StackPlace stack, string? name)
    {
        if (NameOf(stack) is string had) Unname(had);
        if (IsFree(name)) Name(name!, new(null, stack));
    }

    private bool IsFree(string? name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string? wrong = !all.TryGetValue(name, out History? its) ? "nobody follows it" : its.IsOver ? $"it is over: {its.Last.What}" : pieces.ContainsKey(name) ? "there is one of that name already" : null;
        if (wrong is not null) rules.Warn($"Something was read that is called '{name}', and goes without a name from now on, for {wrong}.");
        return wrong is null;
    }

    /// <summary>Whoever waits for it wants all of its lines, also after its end. A quest says so.</summary>
    public void Await(string name)
    {
        all[name] = all[name] with { IsAwaited = true };
        // It has to be there again after a save, even if nobody has touched it yet.
        if (all[name].Last.In is Holder its) contents?.Touch(its);
    }

    /// <summary>Nobody waits for it any more. If it is over, the first line and the last five are enough.</summary>
    public void LetGo(string name)
    {
        if (all.TryGetValue(name, out History? its)) all[name] = Short(its with { IsAwaited = false });
    }

    /// <summary>Forgets a history. If it isn't over, it is followed no longer. Worlds never does that by itself.</summary>
    public void Forget(string name)
    {
        if (!all.Remove(name, out History? its)) return;
        provisional.Remove(name);
        Unname(name);
        if (its.Last.In is Holder has) Leaves(has, name);
    }

    /// <summary>
    /// Everything for a save. First it looks whether all that is followed is where its history says, so that whatever went without
    /// a word is found on the day it did (<see cref="Look"/>). What was begun when a thing was filled, and lies in there untouched, isn't among them: a look
    /// changes nothing, and it is begun anew with the next one.
    /// </summary>
    public IReadOnlyList<History> Read()
    {
        Look();
        return [.. all.Values.Where(one => !IsAsAtFirst(one)).OrderBy(one => one.Name, StringComparer.Ordinal)];
    }

    /// <summary>Goes on from a save. Nobody is told anything by it.</summary>
    public void Restore(IReadOnlyList<History>? saved)
    {
        foreach (string name in pieces.Keys.ToArray()) Unname(name);
        all.Clear();
        held.Clear();
        provisional.Clear();
        loading = saved is { Count: > 0 };
        foreach (History one in saved ?? [])
        {
            all.Add(one.Name, one);
            if (one is { IsOver: false, Last.In: Holder has }) Comes(has, one.Name);
        }
    }

    /// <summary>Whether what is followed is where its history says. What isn't has come to its end then, with a warning. It looks only at what is awake: what sleeps is looked at when it wakes. After a load it is looked at with the first <see cref="Handling.Contents.Step"/>.</summary>
    public void Look()
    {
        loading = false;
        if (contents is null || held.Count == 0) return;
        foreach (Holder holder in held.Keys.ToArray())
        {
            if (contents.IsLost(holder, out Container? awake)) Lost(holder, []);
            else if (awake is not null) Check(awake);
        }
    }

    /// <summary>The game goes on, and whatever a save held is back.</summary>
    internal void Step()
    {
        if (loading) Look();
    }

    /// <summary>
    /// For a game's own tests: does something, and says what is wrong with the history of one that is followed afterwards, or null when all
    /// is well. A game goes through each of its own ways to take things out of the world with it.
    /// </summary>
    /// <param name="name">What is followed.</param>
    /// <param name="way">What is done with it.</param>
    /// <param name="ends">The word it has to end with, or null when it is still somewhere.</param>
    public string? WhatIsWrongAfter(string name, Action way, string? ends = null)
    {
        ArgumentNullException.ThrowIfNull(way);
        if (Of(name) is not { IsOver: false } before) return $"'{name}' isn't followed, or was over before.";
        way();
        Look();
        History now = Of(name)!;
        return now.Last.What == Became.Lost ? $"'{name}' is gone and nothing said how."
            : ends is not null && now.Ever == before.Ever ? $"Nothing was written of '{name}'."
            : now.IsOver != ends is not null || ends is not null && now.Last.What != ends ? $"'{name}' should {(ends is null ? "still be somewhere" : $"have ended as '{ends}'")}, and its last line is '{now.Last.What}'." : null;
    }

    // What the containers, the things and the roster say.

    /// <summary>From now on this is where its things are.</summary>
    internal void Belongs(Contents to) => contents = to;

    private double Now => contents?.Now ?? throw new InvalidOperationException("Nothing can be followed before there are contents (Contents) that these histories go with.");

    /// <summary>A name lies beside something else from now on.</summary>
    internal void Name(string name, EntityId? item, StackPlace stack) => Name(name, new Piece(item, stack));

    private void Name(string name, Piece piece)
    {
        Unname(name);
        pieces[name] = piece;
        if (piece.Item is EntityId item) items[item] = name;
        else stacks[piece.Stack] = name;
        Revision++;
    }

    internal void Unname(string name)
    {
        if (!pieces.Remove(name, out Piece piece)) return;
        if (piece.Item is EntityId item) items.Remove(item);
        else stacks.Remove(piece.Stack);
        Revision++;
    }

    internal void Begin(string name, Container @in, Cause cause)
    {
        all.Add(name, new(name, []));
        Write(name, cause, @in.Holder, isEnd: false);
    }

    /// <summary>It has gone from one to another, or has come to its end.</summary>
    internal void Went(string name, Container? to, Cause? cause) => Write(name, cause ?? new(to is null ? Became.UsedUp : Became.Went), to?.Holder, isEnd: to is null);

    /// <summary>Something has happened to it where it is.</summary>
    internal void Tells(string name, Cause cause) => Write(name, cause, all[name].Last.In, isEnd: false);

    /// <summary>The histories of what is with somebody or in something.</summary>
    internal IReadOnlyList<History> In(Holder holder) => held.TryGetValue(holder, out List<string>? names) ? [.. names.Select(name => all[name])] : [];

    /// <summary>
    /// A thing was filled for the first time, and whatever is followed in it and wasn't before was begun by that. False when something has become of what was: that
    /// can't be done a second time.
    /// </summary>
    /// <param name="holder">The thing.</param>
    /// <param name="had">What was followed in it before.</param>
    internal bool Began(Holder holder, IReadOnlyList<History> had)
    {
        foreach (History its in In(holder)) if (its.Ever == 1 && !had.Any(one => one.Name == its.Name)) provisional.Add(its.Name);
        return had.All(one => ReferenceEquals(Of(one.Name), one));
    }

    private bool IsAsAtFirst(History its) => provisional.Contains(its.Name) && its.Last.In is Holder holder && contents?.IsAsAtFirst(holder) == true;

    /// <summary>What was only looked at goes out of sight, and is as if nobody had.</summary>
    internal void NeverMind(Holder holder)
    {
        if (!held.TryGetValue(holder, out List<string>? names)) return;
        foreach (string name in names.ToArray()) if (provisional.Contains(name)) Forget(name);
    }

    /// <summary>What held things is gone for good, and they with it.</summary>
    /// <param name="holder">What, or who.</param>
    /// <param name="cause">How that came.</param>
    /// <param name="where">Where they were, if that can't be asked any more.</param>
    internal void Ends(Holder holder, Cause cause, Spot? where = null)
    {
        if (!held.TryGetValue(holder, out List<string>? names)) return;
        foreach (string name in names.ToArray()) Write(name, cause, null, isEnd: true, where);
    }

    /// <summary>What holds things can't be made or read just now, and is kept as it was.</summary>
    internal void NotLoaded(Holder holder)
    {
        if (!held.TryGetValue(holder, out List<string>? names)) return;
        foreach (string name in names.ToArray()) if (all[name].Last.What != Became.NotLoaded) Tells(name, new(Became.NotLoaded));
    }

    /// <summary>Holds what is in a container against the histories: everything that should be in there is, and nothing else is.</summary>
    internal void Check(Container container)
    {
        if (loading || !IsAny || container.Holder is not Holder holder || contents is null) return;
        List<string> there = NamesIn(container, contents.Containers.Store);
        // The game has moved it without a word, through the Engine or in what it has written.
        foreach (string name in there) if (all[name].Last.In != holder) Write(name, new(Became.Went), holder, isEnd: false);
        Lost(holder, there);
    }

    private List<string> NamesIn(Container container, InventoryStore store)
    {
        List<string> there = [];
        if (pieces.Count == 0) return there;
        InventoryView view = store.View(container.Owner);
        foreach (InventoryStack stack in view.Stacks) if (NameOf(new StackPlace(container.Owner, stack.Id)) is string name) there.Add(name);
        foreach (UniqueInventoryItem item in view.UniqueItems) if (NameOf(item.Entity) is string name) there.Add(name);
        return there;
    }

    private void Lost(Holder holder, List<string> there)
    {
        if (!held.TryGetValue(holder, out List<string>? names) || names.TrueForAll(there.Contains)) return;
        // Before anything is said to be lost it is looked for in everything that is open.
        List<(Holder Holder, List<string> Names)> elsewhere = [.. contents!.Open().Where(open => open.Holder is not null && open.Holder != holder).Select(open => (open.Holder!.Value, NamesIn(open, contents.Containers.Store)))];
        foreach (string name in names.Where(name => !there.Contains(name)).ToArray())
        {
            if (elsewhere.Find(open => open.Names.Contains(name)) is { Names: not null } found)
            {
                Write(name, new(Became.Went), found.Holder, isEnd: false);
                continue;
            }
            Write(name, new(Became.Lost), null, isEnd: true);
            rules.Warn($"'{name}' should be with {all[name].Last.InName} and isn't, and nothing said how it went.");
        }
    }

    /// <summary>A container is put away. What is in it is a text from now on, and nothing has become of it.</summary>
    internal void PutAway(Container container, InventoryStore store)
    {
        if (pieces.Count == 0 && held.Count == 0) return;
        Check(container);
        foreach (string name in NamesIn(container, store)) Unname(name);
    }

    private void Write(string name, Cause cause, Holder? @in, bool isEnd, Spot? where = null)
    {
        History its = all[name];
        Happened? last = its.Lines.Count == 0 ? null : its.Last;
        if (last is { IsEnd: true }) return;
        Holder? about = @in ?? last?.In;
        Spot? at = where ?? (about is Holder one ? contents?.WhereIs(one) : null) ?? (@in is null ? last?.Where : null);
        Happened line = new(cause.What, Now)
        {
            IsEnd = isEnd, In = @in, InName = @in is Holder has ? rules.Call(has) : last?.InName, Where = at, WhereName = at is Spot spot ? rules.Call(spot) : null,
            By = cause.By, ByName = cause.By is ActorId who ? rules.Call(new Holder(null, who)) : null, Because = cause.Because,
        };
        all[name] = Short(its with { Lines = [.. its.Lines, line] });
        provisional.Remove(name);
        if (last?.In is Holder had && had != @in) Leaves(had, name);
        if (@in is Holder now && now != last?.In) Comes(now, name);
        if (isEnd) Unname(name);
    }

    private History Short(History its)
    {
        int most = its is { IsOver: true, IsAwaited: false } ? AfterItsEnd : keeps, over = its.Lines.Count - most;
        return over <= 0 ? its : its with { Lines = [its.Lines[0], .. its.Lines.Skip(1 + over)], Missing = its.Missing + over };
    }

    private void Comes(Holder holder, string name) => (CollectionsMarshal.GetValueRefOrAddDefault(held, holder, out _) ??= []).Add(name);

    private void Leaves(Holder holder, string name)
    {
        if (held.TryGetValue(holder, out List<string>? names) && names.Remove(name) && names.Count == 0) held.Remove(holder);
    }
}
