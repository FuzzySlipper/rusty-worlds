using Rusty.Engine.Entities;

namespace RustyWorlds.Actors;

/// <summary>What became of someone, whether or not they are here.</summary>
public enum Fate
{
    Alive,

    /// <summary>Beaten but not dead. Healing ends it.</summary>
    Down,

    Dead,

    /// <summary>Gone for good without dying.</summary>
    Removed,
}

public enum Attitude { Hostile, Neutral, Friendly }

/// <summary>What someone holds against, or for, one other. It comes before whatever their sides think of each other.</summary>
public readonly record struct Grudge(ActorId Toward, Attitude Attitude);

/// <summary>What a game writes so that Worlds can make its actors and read out what changed.</summary>
/// <typeparam name="TKept">The game's plain record of what can change about someone: wounds, strength, gear.</typeparam>
/// <typeparam name="TNotes">The game's own notes about someone, such as a hireling's contract.</typeparam>
public interface IActorMaker<TKept, TNotes> where TKept : class where TNotes : class
{
    /// <summary>
    /// Gives an actor its parts: as its origin has it, and then as it has changed. It has no position yet, and may never get
    /// one, because someone away is made for a moment too. <see cref="IRosterRules.Came"/> says when someone is really here.
    /// </summary>
    void Make(ActorId who, Actor actor, ActorOrigin origin, TKept? kept, TNotes? notes);

    /// <summary>What differs from the origin, or null when nothing does. Someone with nothing to keep takes no room in a save.</summary>
    TKept? Read(ActorId who, Actor actor, ActorOrigin origin);

    /// <summary>Lets go of what <see cref="Make"/> registered outside the entity store, such as a pack.</summary>
    void Unmake(ActorId who, Actor actor) { }
}

/// <summary>All the ledger holds of one actor, as plain values a game can save its own way.</summary>
public sealed record LedgerEntry<TKept, TNotes>(ActorId Id, ActorOrigin Origin) where TKept : class where TNotes : class
{
    public Fate Fate { get; init; }

    /// <summary>When their fate last changed, by the game's clock: how long someone has been down, and which body is oldest.</summary>
    public double FateSince { get; init; }

    /// <summary>Null when they are at home.</summary>
    public Whereabouts? Where { get; init; }

    /// <summary>The time up to which everything about them is worked out, so that no stretch of it counts twice.</summary>
    public double? WorkedOut { get; init; }

    public IReadOnlyList<Grudge> Grudges { get; init; } = [];
    public TKept? Kept { get; init; }
    public TNotes? Notes { get; init; }
}

/// <summary>A whole ledger as plain values.</summary>
/// <param name="Made">How many have been made on the spot so far, so no number is given twice.</param>
/// <param name="Entries">Everyone about whom anything has changed, by number.</param>
public sealed record LedgerState<TKept, TNotes>(ulong Made, IReadOnlyList<LedgerEntry<TKept, TNotes>> Entries) where TKept : class where TNotes : class;

/// <summary>
/// Who everyone is: a number for life, an origin, and what has changed. It is the only owner of what became of someone and
/// of their grudges, here or away. A game makes a <see cref="Ledger{TKept, TNotes}"/>; everything else in Worlds uses this.
/// </summary>
public abstract class Ledger
{
    private readonly Dictionary<ActorId, Line> lines = [];
    private protected ulong made;

    private protected Ledger() { }

    internal Roster? Roster { get; set; }
    internal Dictionary<ActorId, Line>.ValueCollection Lines => lines.Values;

    /// <summary>
    /// The number of someone seeded or named. Knowing them changes nothing about them and saves nothing, and once they are
    /// known they can be hurt, moved or noted without ever having been here.
    /// </summary>
    public ActorId Know(ActorOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if (origin.Kind == OriginKind.Made) throw new ArgumentException("Someone made on the spot is made through the roster.", nameof(origin));
        ActorId id = origin.Number();
        if (!lines.TryGetValue(id, out Line? line)) lines.Add(id, NewLine(id, origin));
        else if (line.Origin != origin) throw new InvalidOperationException($"{origin} and {line.Origin} come to the same number. Change either name.");
        return id;
    }

    public bool Knows(ActorId who) => lines.ContainsKey(who);
    public ActorOrigin OriginOf(ActorId who) => Line(who).Origin;
    public Fate FateOf(ActorId who) => Line(who).Fate;

    /// <summary>
    /// What is written of where someone is: null when they are at home. Where they stand now is <see cref="Roster.Where"/>.
    /// </summary>
    public Whereabouts? WhereaboutsOf(ActorId who) => Line(who).Where;

    /// <summary>When their fate last changed, by the game's clock.</summary>
    public double FateSince(ActorId who) => Line(who).FateSince;

    /// <summary>What someone holds toward one other in particular, if anything.</summary>
    public Attitude? Holds(ActorId who, ActorId toward)
    {
        foreach (Grudge grudge in Line(who).Grudges)
            if (grudge.Toward == toward) return grudge.Attitude;
        return null;
    }

    /// <summary>Has someone feel this way about one other, whatever their sides think. Null makes them forget it.</summary>
    public void Hold(ActorId who, ActorId toward, Attitude? attitude)
    {
        List<Grudge> grudges = Line(who).Grudges;
        grudges.RemoveAll(grudge => grudge.Toward == toward);
        if (attitude is Attitude held) grudges.Add(new Grudge(toward, held));
    }

    internal Line Line(ActorId who) => lines.TryGetValue(who, out Line? line) ? line
        : throw new KeyNotFoundException($"The ledger has no {who}. Give it the origin of someone seeded or named first.");

    internal ActorId MakeNew(ActorOrigin origin)
    {
        if (origin.Kind != OriginKind.Made) throw new ArgumentException("Someone seeded or named isn't made: they belong somewhere.", nameof(origin));
        ActorId id = new(++made);
        lines.Add(id, NewLine(id, origin));
        return id;
    }

    internal void Forget(ActorId who) => lines.Remove(who);

    private protected void Put(Line line) => lines.Add(line.Id, line);
    private protected void Clear() => lines.Clear();
    private protected abstract Line NewLine(ActorId id, ActorOrigin origin);

    internal abstract void Make(Line line, Actor actor);
    internal abstract void Keep(Line line, Actor actor);
    internal abstract void DropKept(Line line);
    internal abstract void Unmake(Line line, Actor actor);
}

/// <summary>The ledger of one game, with the record it keeps for each actor.</summary>
public sealed class Ledger<TKept, TNotes>(IActorMaker<TKept, TNotes> maker) : Ledger where TKept : class where TNotes : class
{
    public TNotes? NotesOf(ActorId who) => Own(who).Notes;

    /// <summary>Replaces the game's own notes about someone, here or away. An entry stays for as long as it has any.</summary>
    public void Note(ActorId who, TNotes? notes) => Own(who).Notes = notes;

    /// <summary>Everything worth saving, with whoever is here read out as they are now.</summary>
    public LedgerState<TKept, TNotes> Read()
    {
        Roster?.KeepEveryone();
        return new(made, [.. Lines.Where(line => line.Changed).OrderBy(line => line.Id).Select(line => new LedgerEntry<TKept, TNotes>(line.Id, line.Origin)
        {
            Fate = line.Fate,
            FateSince = line.FateSince,
            Where = line.Where,
            WorkedOut = line.WorkedOut,
            Grudges = [.. line.Grudges],
            Kept = ((Line<TKept, TNotes>)line).Kept,
            Notes = ((Line<TKept, TNotes>)line).Notes,
        })]);
    }

    /// <summary>Takes up a saved ledger in place of this one. Nobody may be here.</summary>
    public void Restore(LedgerState<TKept, TNotes> state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (Roster is { Empty: false }) throw new InvalidOperationException("Everyone has to leave before another ledger is taken up.");
        Clear();
        made = state.Made;
        foreach (LedgerEntry<TKept, TNotes> entry in state.Entries)
        {
            Line<TKept, TNotes> line = new(entry.Id, entry.Origin) { Came = true, Where = entry.Where, WorkedOut = entry.WorkedOut, Kept = entry.Kept, Notes = entry.Notes };
            line.Become(entry.Fate, entry.FateSince);
            line.Grudges.AddRange(entry.Grudges);
            Put(line);
        }
    }

    private Line<TKept, TNotes> Own(ActorId who) => (Line<TKept, TNotes>)Line(who);
    private protected override Line NewLine(ActorId id, ActorOrigin origin) => new Line<TKept, TNotes>(id, origin);

    internal override void Make(Line line, Actor actor) => maker.Make(line.Id, actor, line.Origin, ((Line<TKept, TNotes>)line).Kept, ((Line<TKept, TNotes>)line).Notes);
    internal override void Keep(Line line, Actor actor) => ((Line<TKept, TNotes>)line).Kept = maker.Read(line.Id, actor, line.Origin);
    internal override void DropKept(Line line) => ((Line<TKept, TNotes>)line).Kept = null;
    internal override void Unmake(Line line, Actor actor) => maker.Unmake(line.Id, actor);
}

/// <summary>One known actor in the ledger. Those about whom nothing has changed are known only until the game ends.</summary>
internal abstract class Line(ActorId id, ActorOrigin origin)
{
    internal ActorId Id { get; } = id;
    internal ActorOrigin Origin { get; } = origin;
    internal Fate Fate { get; private set; }
    internal double FateSince { get; private set; }
    internal Whereabouts? Where { get; set; }
    internal double? WorkedOut { get; set; }
    internal List<Grudge> Grudges { get; } = [];

    /// <summary>The place they belong to, once the game has said that they do. It isn't saved, because the game says it again.</summary>
    internal string? Home { get; set; } = origin.Kind == OriginKind.Seeded ? origin.Place : null;

    /// <summary>Whether they have ever been here, or are in a save, so that they are someone and not only asked for.</summary>
    internal bool Came { get; set; }

    /// <summary>Whether anything but where they stand is worth keeping.</summary>
    internal bool Marked => Origin.Kind == OriginKind.Made || Fate != Fate.Alive || Grudges.Count > 0 || HasOwn;
    internal bool Changed => Marked || Where is not null;
    private protected abstract bool HasOwn { get; }

    /// <summary>Only <see cref="Harm"/>, a removal for good and a restored save change what became of someone.</summary>
    internal void Become(Fate fate, double now) => (Fate, FateSince) = (fate, now);
}

internal sealed class Line<TKept, TNotes>(ActorId id, ActorOrigin origin) : Line(id, origin) where TKept : class where TNotes : class
{
    internal TKept? Kept { get; set; }
    internal TNotes? Notes { get; set; }
    private protected override bool HasOwn => Kept is not null || Notes is not null;
}
