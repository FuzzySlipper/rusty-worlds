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

    /// <summary>Whether they in particular are protected or not, whatever the game says of others like them; null when nothing was said.</summary>
    public bool? Protected { get; init; }

    /// <summary>Null when they are at home.</summary>
    public Whereabouts? Where { get; init; }

    /// <summary>The time up to which everything about them is worked out, so that no stretch of it counts twice; none for the dead.</summary>
    public double? WorkedOut { get; init; }

    /// <summary>For someone who slept here before they left, until when they were here.</summary>
    public double? HereUntil { get; init; }

    /// <summary>
    /// Since when they have stood where they stand although they were caught up, in time that was passing at once when this was
    /// read. When it is over, their day takes them on by all of it.
    /// </summary>
    public double? StoodSince { get; init; }

    public IReadOnlyList<Grudge> Grudges { get; init; } = [];
    public TKept? Kept { get; init; }
    public TNotes? Notes { get; init; }
}

/// <summary>A whole ledger as plain values.</summary>
/// <param name="Made">How many have been made on the spot so far, so no number is given twice.</param>
/// <param name="Entries">Everyone about whom anything has changed, by number.</param>
public sealed record LedgerState<TKept, TNotes>(ulong Made, IReadOnlyList<LedgerEntry<TKept, TNotes>> Entries) where TKept : class where TNotes : class
{
    /// <summary>Every herd that something has happened to.</summary>
    public IReadOnlyList<HerdEntry> Herds { get; init; } = [];
}

/// <summary>
/// Who everyone is: a number for life, an origin, and what has changed. It is the only owner of what became of someone and
/// of their grudges, here or away. A game makes a <see cref="Ledger{TKept, TNotes}"/>; everything else in Worlds uses this.
/// </summary>
public abstract class Ledger
{
    private readonly Dictionary<ActorId, Line> lines = [];
    private readonly Dictionary<string, Herd> herds = [];
    private protected ulong made;

    private protected Ledger() { }

    internal Roster? Roster { get; set; }
    internal Dictionary<ActorId, Line>.ValueCollection Lines => lines.Values;

    /// <summary>
    /// The number of anyone not made on the spot. Knowing them changes nothing about them and saves nothing, and once they
    /// are known they can be hurt, moved or noted without ever having been here.
    /// </summary>
    public ActorId Know(ActorOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if (origin.Kind == OriginKind.Made) throw new ArgumentException("Someone made on the spot is made through the roster.", nameof(origin));
        if (origin.Kind == OriginKind.Born && !HerdOf(origin.Name).Had(origin.Seed)) throw new ArgumentException($"{origin} was never born.", nameof(origin));
        ActorId id = origin.Number();
        if (!lines.TryGetValue(id, out Line? line)) lines.Add(id, NewLine(id, origin));
        else if (line.Origin != origin) throw new InvalidOperationException($"{origin} and {line.Origin} come to the same number. Change either name.");
        return id;
    }

    /// <summary>
    /// A herd by its key, and how many it began with if nothing is known of it yet. Its members come through the roster like
    /// anyone else.
    /// </summary>
    public Herd KnowHerd(string key, int began)
    {
        if (!herds.TryGetValue(key, out Herd? herd)) herds.Add(key, herd = new Herd(key, began));
        return herd;
    }

    /// <summary>
    /// Whether the ledger knows this number. After a load it knows only those with an entry, until the game names the others
    /// again. A game that saves the number of someone nothing has happened to leaves a note about them.
    /// </summary>
    public bool Knows(ActorId who) => lines.ContainsKey(who);

    /// <summary>Whether they are gone for good: taken out of the world, or dead and their body cleared away.</summary>
    internal bool IsOver(ActorId who) => Line(who).Over;

    /// <summary>What became of someone, or null when the ledger doesn't know them (<see cref="Knows"/>).</summary>
    public Fate? FateIfKnown(ActorId who) => lines.TryGetValue(who, out Line? line) ? line.Fate : null;

    public ActorOrigin OriginOf(ActorId who) => Line(who).Origin;
    public Fate FateOf(ActorId who) => Line(who).Fate;

    /// <summary>
    /// What is written of where someone is: null when they are at home. Where they stand now is <see cref="Roster.Where"/>.
    /// </summary>
    public Whereabouts? WhereaboutsOf(ActorId who) => Line(who).Where;

    /// <summary>Whether they are alive, on their feet and in the place they belong to, so far as the ledger has it.</summary>
    public bool AtHome(ActorId who)
    {
        Line line = Line(who);
        return line.Fate == Fate.Alive && (line.Where is null || line.Where is { Kind: WhereKind.At, Spot: Spot spot } && (line.Home is null || InHome(line, spot)));
    }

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

    /// <summary>
    /// Marks one person as protected or not, whatever the game says of others like them. Null leaves it to the game again.
    /// Whether someone is protected is asked of <see cref="Harm.Protects"/>.
    /// </summary>
    public void Protect(ActorId who, bool? protect) => Line(who).Protected = protect;

    /// <summary>Whether a spot is in the place someone belongs to, or in any that lies in it.</summary>
    internal bool InHome(Line line, in Spot spot) => line.Home is string home && (spot.Place == home || Roster?.Within(spot.Place, home) == true);

    /// <summary>
    /// Whether someone is worth an entry. One of many who is gone isn't, nor is someone about whom nothing else is left but that
    /// they are in the place they belong to.
    /// </summary>
    internal bool Changed(Line line) => !(line.Over && line.Origin.OneOfMany) && (line.Marked || line.TimeKept || line.Where is not null && !(line.Where is { Kind: WhereKind.At, Spot: Spot spot } && InHome(line, spot)));

    internal Line Line(ActorId who) => lines.TryGetValue(who, out Line? line) ? line
        : throw new KeyNotFoundException($"The ledger has no {who}. Give it their origin first, or ask whether it knows them.");

    internal ActorId MakeNew(ActorOrigin origin)
    {
        if (origin.Kind != OriginKind.Made) throw new ArgumentException("Only someone made on the spot is made: anyone else belongs somewhere.", nameof(origin));
        ActorId id = new(++made);
        lines.Add(id, NewLine(id, origin));
        return id;
    }

    /// <summary>The one place where what became of someone is written, and so where a herd counts who it has lost.</summary>
    internal void Become(Line line, Fate fate, double now)
    {
        // Asked for first, so that nothing is written when the game hasn't named the herd yet.
        Herd? herd = fate is Fate.Dead or Fate.Removed && line.Origin.Kind == OriginKind.Born ? HerdOf(line.Origin.Name) : null;
        line.Become(fate, now);
        if (fate is Fate.Dead or Fate.Removed) line.TimeKept = false;
        herd?.Lose(line.Origin.Seed, now);
        Roster?.Became(line);
    }

    /// <summary>Forgets one of many who is gone, and what anyone held toward them or was to do with them.</summary>
    internal void Forget(ActorId who, Spot? last)
    {
        lines.Remove(who);
        foreach (Line line in lines.Values)
        {
            line.Grudges.RemoveAll(grudge => grudge.Toward == who);
            if (line.Where?.With == who) line.Where = last is Spot spot ? Whereabouts.At(spot) : null;
        }
    }

    internal void ForgetHerd(string key) => herds.Remove(key);

    private Herd HerdOf(string key) => herds.TryGetValue(key, out Herd? herd) ? herd : throw new KeyNotFoundException($"The ledger has no herd '{key}'. Give it the herd first.");

    private protected IReadOnlyList<HerdEntry> Herds => [.. herds.Values.Where(herd => herd.Touched).OrderBy(herd => herd.Key, StringComparer.Ordinal).Select(herd => herd.Read())];
    private protected void Put(Line line) => lines.Add(line.Id, line);
    private protected void Put(HerdEntry herd) => herds.Add(herd.Key, new Herd(herd));
    private protected void Clear()
    {
        lines.Clear();
        herds.Clear();
    }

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
        // Whoever keeps company with someone is only somewhere if that one is known. And whoever holds something toward one of a
        // herd stops when the herd is forgotten, which takes knowing whose number that was.
        HashSet<ActorId> meant = [];
        foreach (Line line in Lines.Where(Changed))
        {
            if (line.Where?.With is ActorId leader) meant.Add(leader);
            foreach (Grudge grudge in line.Grudges)
                if (Knows(grudge.Toward) && OriginOf(grudge.Toward).Kind == OriginKind.Born) meant.Add(grudge.Toward);
        }
        return new(made, [.. Lines.Where(line => Changed(line) || meant.Contains(line.Id)).OrderBy(line => line.Id).Select(line => new LedgerEntry<TKept, TNotes>(line.Id, line.Origin)
        {
            Fate = line.Fate,
            FateSince = line.FateSince,
            Protected = line.Protected,
            Where = line.Where,
            WorkedOut = GoesOn(line) ? line.WorkedOut : null,
            HereUntil = GoesOn(line) ? line.HereUntil : null,
            StoodSince = GoesOn(line) ? line.StoodSince : null,
            Grudges = [.. line.Grudges],
            Kept = ((Line<TKept, TNotes>)line).Kept,
            Notes = ((Line<TKept, TNotes>)line).Notes,
        })])
        { Herds = Herds };

        // The dead are worked out no further. How far they had got would only say how the time was cut.
        bool GoesOn(Line line) => Changed(line) && line.Fate is not (Fate.Dead or Fate.Removed);
    }

    /// <summary>
    /// Takes up a saved ledger, before this one has a roster. Who is awaited, what is bound to whom and the clock are the
    /// roster's and belong to the game that was going on, so a game that loads makes a new one.
    /// </summary>
    public void Restore(LedgerState<TKept, TNotes> state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (Roster is not null) throw new InvalidOperationException("This ledger has a roster already. Take up a save in a new ledger, and make its roster after that.");
        Clear();
        made = state.Made;
        foreach (HerdEntry herd in state.Herds) Put(herd);
        foreach (LedgerEntry<TKept, TNotes> entry in state.Entries)
        {
            Line<TKept, TNotes> line = new(entry.Id, entry.Origin) 
            {
                Came = true, Over = entry.Fate == Fate.Removed || entry.Fate == Fate.Dead && entry.Where == Whereabouts.Cleared, Protected = entry.Protected, Where = entry.Where, WorkedOut = entry.WorkedOut, HereUntil = entry.HereUntil, StoodSince = entry.StoodSince, Kept = entry.Kept, Notes = entry.Notes,
            };
            line.Become(entry.Fate, entry.FateSince);
            line.Grudges.AddRange(entry.Grudges);
            line.TimeKept = entry.WorkedOut is not null && !Changed(line);
            Put(line);
        }
    }

    private Line<TKept, TNotes> Own(ActorId who) => (Line<TKept, TNotes>)Line(who);
    private protected override Line NewLine(ActorId id, ActorOrigin origin) => new Line<TKept, TNotes>(id, origin);

    internal override void Make(Line line, Actor actor) => maker.Make(line.Id, actor, line.Origin, ((Line<TKept, TNotes>)line).Kept, ((Line<TKept, TNotes>)line).Notes);
    internal override void Keep(Line line, Actor actor) => ((Line<TKept, TNotes>)line).Kept = maker.Read(line.Id, actor, line.Origin);
    /// <summary>
    /// What is written of somebody's parts, or null when nothing is. For somebody here it may be old: their parts say how they are now.
    /// It is for reading only.
    /// </summary>
    public TKept? KeptOf(ActorId who) => ((Line<TKept, TNotes>)Line(who)).Kept;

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
    internal double? HereUntil { get; set; }

    /// <summary>Since when they have been caught up but stand where they stood, until they are set where their day has taken them.</summary>
    internal double? StoodSince { get; set; }
    internal bool? Protected { get; set; }
    internal List<Grudge> Grudges { get; } = [];

    /// <summary>The place they belong to, once the game has said that they do. It isn't saved, because the game says it again.</summary>
    internal string? Home { get; set; } = origin.Kind == OriginKind.Seeded ? origin.Place : null;

    /// <summary>Whether they have ever been here, or are in a save, so that they are someone and not only asked for.</summary>
    internal bool Came { get; set; }

    /// <summary>Whether they were removed, or their body cleared: nothing about them is read out any more.</summary>
    internal bool Over { get; set; }

    /// <summary>
    /// Whether an untouched away actor's <see cref="WorkedOut"/> baseline is kept across visits and saves because the game is
    /// watching when something next comes of them (<see cref="Living.Bodies.NextFor"/>).
    /// </summary>
    internal bool TimeKept { get; set; }

    /// <summary>Whether anything but where they stand is worth keeping.</summary>
    internal bool Marked => Origin.Kind == OriginKind.Made || Fate != Fate.Alive || Protected is not null || Grudges.Count > 0 || HasOwn;

    private protected abstract bool HasOwn { get; }

    /// <summary>For the ledger alone (<see cref="Ledger.Become"/>), and for a restored save.</summary>
    internal void Become(Fate fate, double now) => (Fate, FateSince) = (fate, now);
}

internal sealed class Line<TKept, TNotes>(ActorId id, ActorOrigin origin) : Line(id, origin) where TKept : class where TNotes : class
{
    internal TKept? Kept { get; set; }
    internal TNotes? Notes { get; set; }
    private protected override bool HasOwn => Kept is not null || Notes is not null;
}
