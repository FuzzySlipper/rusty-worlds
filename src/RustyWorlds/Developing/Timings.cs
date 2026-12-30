using System.Diagnostics;
using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Developing;

/// <summary>One part in a slow moment, or in all updates so far.</summary>
/// <param name="Path">Its name, after those of the parts it is inside of.</param>
/// <param name="Milliseconds">How long it took, with the parts inside it.</param>
/// <param name="Itself">How much of that was in none of the parts inside it.</param>
/// <param name="Calls">How often it was begun.</param>
/// <param name="Bytes">How much new memory it made.</param>
/// <param name="Clearing">For how many milliseconds of it the world stood because .NET cleared up memory. Whoever makes the memory needn't be who has to wait.</param>
/// <param name="Usual">What it takes in an update, by the middle one of all in which it ran.</param>
/// <param name="Updates">In how many updates it has run by now. In one alone, what it usually takes says nothing.</param>
public sealed record TimedPart(IReadOnlyList<string> Path, double Milliseconds, double Itself, int Calls, long Bytes, double Clearing, double Usual, int Updates)
{
    /// <summary>Whether it is one of the calls to the Engine, by the Engine's own time. Its new memory and what cleared up memory meanwhile are told with the part that made it.</summary>
    public bool Engine { get; init; }
}

/// <summary>One update that took long, or came late.</summary>
/// <param name="Number">What it is called by.</param>
/// <param name="Ago">How many seconds ago it was.</param>
/// <param name="Where">Where the game was then, in its own words.</param>
/// <param name="Step">The Engine's simulation step it began with, by which it can be found among the Engine's own figures.</param>
/// <param name="Outside">For how many milliseconds longer than it should nothing of the game ran before it. Then the Engine was at work, or the machine at something else.</param>
/// <param name="Whole">The update itself.</param>
/// <param name="Parts">Every part that ran in it, each after the one it is inside of, and those that took longest first.</param>
public sealed record SlowMoment(long Number, double Ago, string Where, ulong Step, double Outside, TimedPart Whole, IReadOnlyList<TimedPart> Parts)
{
    /// <summary>How long the world stood, or would have if it could go faster.</summary>
    public double Milliseconds => Whole.Milliseconds + Outside;

    /// <summary>How much of the update was in calls to the Engine, in milliseconds.</summary>
    public double Engine => Parts.Where(part => part.Engine).Sum(part => part.Milliseconds);

    /// <summary>The innermost part that alone took at least half the update, or null when no part did.</summary>
    public TimedPart? Most
    {
        get
        {
            TimedPart? most = null;
            // Those inside a part follow it, the longest first.
            foreach (TimedPart part in Parts)
                if (part.Path.Count == (most?.Path.Count ?? 0) + 1 && part.Milliseconds * 2 >= Whole.Milliseconds && (most is null || part.Path.Take(most.Path.Count).SequenceEqual(most.Path))) most = part;
            return most;
        }
    }
}

/// <summary>What a part takes over all the updates so far.</summary>
/// <param name="Path">Its name, after those of the parts it is inside of.</param>
/// <param name="Usual">What it takes in an update, in milliseconds, by the middle one of all in which it ran.</param>
/// <param name="Longest">The most it ever took in one.</param>
/// <param name="Share">How much of the time of all updates it had, from 0 to 1.</param>
/// <param name="Updates">In how many updates it ran.</param>
/// <param name="Of">Of how many.</param>
public sealed record UsualPart(IReadOnlyList<string> Path, double Usual, double Longest, double Share, int Updates, int Of)
{
    /// <summary>What counts as holding the world up, in milliseconds: half of a step. A few of them come to any part on a busy machine, which has something else run in the middle of it.</summary>
    private const double Holds = 8;

    /// <summary>Whether it is one of the calls to the Engine.</summary>
    public bool Engine { get; init; }

    /// <summary>Whether it holds the world up once in a while, and otherwise is quick or doesn't run at all.</summary>
    public bool Seldom => Longest >= Holds && (Longest >= Usual * 5 || Updates * 10L <= Of);
}

/// <summary>
/// Times the parts of each update (<see cref="Part"/>) while a developer has it on, and keeps the slowest moments of the last minutes with what
/// took the time in them. While it is off nothing is timed or kept. What was found before stays to be read, until it is switched on again.
/// <para>Each call to the Engine is a part too, inside the one that made it. The Engine tells of them while an update is timed and at no other
/// time. If the game has a listener of its own, that is told of each call as before.</para>
/// <para>Nothing in the game goes by any of it, and so the game comes out the same.</para>
/// </summary>
/// <example><code>
/// Timings timings = new(() => scene.Name);
///
/// public ProductUpdateResult Update(ProductUpdate update)
/// {
///     using Timings.Update timed = timings.Begin(update.Facts);
///     ...
/// }
/// </code></example>
/// <param name="where">Where the game is now, in a few words, for whoever reads of a moment later. It is asked when a moment is kept, and changes nothing.</param>
/// <param name="clock">What it goes by, in ticks of the <see cref="Stopwatch"/>. A test can have a clock of its own.</param>
public sealed class Timings(Func<string>? where = null, Func<long>? clock = null)
{
    /// <summary>For how many minutes moments are kept, and how many of each. So one bad minute doesn't take the place of all the others.</summary>
    public const int Minutes = 10, OfEachMinute = 6;

    /// <summary>How many different parts there may be. What comes after counts as the part it is inside of.</summary>
    public const int MostParts = 1000;

    /// <summary>What the update as a whole is called.</summary>
    internal const string WholeUpdate = "update";

    private readonly List<Node> ran = [];
    private readonly List<Kept>[] minutes = [.. Enumerable.Range(0, Minutes).Select(_ => new List<Kept>(OfEachMinute + 1))];
    private readonly long[] minuteOf = new long[Minutes];
    private Node root = new(WholeUpdate, null), current = null!;
    private long since, ended, took, number, round, clearing;
    private int parts, clearings;
    private double outside;
    private ulong step;
    private TimeSpan paused;
    private bool under;
    private readonly Func<long> clock = clock ?? Stopwatch.GetTimestamp;

    /// <summary>Whether it is on. An update that is under way is still timed to its end, or not at all.</summary>
    public bool IsOn { get; private set; }

    /// <summary>How many updates it has timed.</summary>
    public int Updates => root.Updates;

    /// <summary>What an update takes as a rule, in milliseconds.</summary>
    public double Usual => Milliseconds(root.Usual);

    /// <summary>Whether there were more parts than it tells apart.</summary>
    public bool TooMany => parts >= MostParts;

    public void Switch(bool on)
    {
        if (on == IsOn) return;
        IsOn = on;
        if (on) Forget();
    }

    /// <summary>Begins anew, as when a run is to be looked at by itself.</summary>
    public void Forget()
    {
        foreach (List<Kept> minute in minutes) minute.Clear();
        // What is under way belongs to what is forgotten.
        if (under) TimesNobody();
        (root, current, under, parts, ended, took) = (new(WholeUpdate, null), null!, false, 0, 0, 0);
        ran.Clear();
        since = clock();
    }

    /// <summary>An update begins, and is over when what this returns is disposed of. While it is off it does nothing.</summary>
    public Update Begin(in ProductUpdateFacts facts)
    {
        // One that goes on within another, as when a tool has a game update itself, is part of that.
        if (!IsOn || under) return default;
        round++;
        step = facts.SimulationStep;
        clearing = 0;
        (clearings, paused) = (GC.CollectionCount(0), GC.GetTotalPauseDuration());
        ran.Clear();
        current = root;
        long now = clock();
        // The next is due a step after the last began, or once that is over. Of a pause the Engine counts no time.
        outside = ended == 0 ? 0 : Math.Max(0, Math.Min(Milliseconds(now - ended + took), facts.HostElapsedSeconds * 1000) - Math.Max(facts.FixedDeltaSeconds * 1000, Milliseconds(took)));
        under = true;
        Part.Timer = this;
        EngineListener.Listens();
        Start(root, now);
        return new Update(this, root);
    }

    internal Timing Enter(string name)
    {
        Node inside = current;
        if (ReferenceEquals(inside.Name, name))
        {
            inside.Calls++;
            return default;
        }
        Node? node = inside.First;
        while (node is not null && !ReferenceEquals(node.Name, name)) node = node.Next;
        if (node is null)
        {
            if (parts >= MostParts) return default;
            node = Adds(new(name, inside) { Next = inside.First });
        }
        Start(node, clock());
        current = node;
        return new Timing(this, node);
    }

    /// <summary>The Engine has done what was asked of it. Its own time counts, so nothing is measured here.</summary>
    private void Called(string service, string operation, long ticks)
    {
        Node inside = current;
        Node? node = inside.First;
        while (node is not null && !(node.Operation == operation && node.Service == service)) node = node.Next;
        if (node is null)
        {
            if (parts >= MostParts) return;
            node = Adds(new($"Engine: {service}.{operation}", inside) { Next = inside.First, Service = service, Operation = operation });
        }
        Runs(node);
        node.Ticks += ticks;
    }

    private Node Adds(Node node)
    {
        parts++;
        return node.Parent!.First = node;
    }

    private static void TimesNobody()
    {
        Part.Timer = null;
        EngineListener.ListensNoMore();
    }

    internal void Leave(Node node)
    {
        // Begun before everything was forgotten.
        if (!under || node.Round != round || node.Parent is null) return;
        Stop(node, clock());
        current = node.Parent;
    }

    private void Start(Node node, long now)
    {
        Clears();
        Runs(node);
        (node.Began, node.BytesBefore, node.ClearingBefore) = (now, GC.GetAllocatedBytesForCurrentThread(), clearing);
    }

    private void Runs(Node node)
    {
        if (node.Round != round)
        {
            (node.Round, node.Ticks, node.Bytes, node.Clearing, node.Calls) = (round, 0, 0, 0, 0);
            ran.Add(node);
        }
        node.Calls++;
    }

    private void Stop(Node node, long now)
    {
        Clears();
        node.Ticks += now - node.Began;
        node.Bytes += GC.GetAllocatedBytesForCurrentThread() - node.BytesBefore;
        node.Clearing += clearing - node.ClearingBefore;
    }

    /// <summary>Adds what clearing up memory has taken since this was last asked. That it happened at all is quick to see.</summary>
    private void Clears()
    {
        int count = GC.CollectionCount(0);
        if (count == clearings) return;
        TimeSpan all = GC.GetTotalPauseDuration();
        clearing += (all - paused).Ticks;
        (clearings, paused) = (count, all);
    }

    private void End(Node of)
    {
        // Everything was forgotten meanwhile, or it was switched off and on again.
        if (!under || of != root || of.Round != round) return;
        long now = clock();
        Stop(root, now);
        TimesNobody();
        under = false;
        (ended, took) = (now, root.Ticks);
        foreach (Node node in ran) node.Add(node.Ticks);
        Keep(now);
    }

    private void Keep(long now)
    {
        long minute = MinuteOf(now);
        List<Kept> of = minutes[minute % Minutes];
        if (minuteOf[minute % Minutes] != minute)
        {
            of.Clear();
            minuteOf[minute % Minutes] = minute;
        }
        double all = Milliseconds(root.Ticks) + outside;
        int at = of.Count;
        while (at > 0 && of[at - 1].Milliseconds < all) at--;
        if (at >= OfEachMinute) return;
        List<Ran> parts = new(ran.Count);
        Write(root, parts);
        of.Insert(at, new(++number, now, where?.Invoke() ?? "", step, outside, all, parts));
        if (of.Count > OfEachMinute) of.RemoveAt(OfEachMinute);
    }

    private void Write(Node node, List<Ran> into)
    {
        long inside = 0;
        List<Node> within = [];
        for (Node? child = node.First; child is not null; child = child.Next)
        {
            if (child.Round != round) continue;
            within.Add(child);
            inside += child.Ticks;
        }
        into.Add(new(node, node.Ticks, node.Ticks - inside, node.Calls, node.Bytes, node.Clearing));
        within.Sort(static (one, other) => other.Ticks.CompareTo(one.Ticks));
        foreach (Node child in within) Write(child, into);
    }

    /// <summary>The slowest moments of the last minutes, the longest first.</summary>
    public IReadOnlyList<SlowMoment> Slowest()
    {
        long now = clock();
        return [.. Recent(now).OrderByDescending(one => one.Milliseconds).ThenBy(one => one.Number).Select(one => Read(one, now))];
    }

    /// <summary>One of them by its number, or null when there is none or it is too long ago.</summary>
    public SlowMoment? Find(long number)
    {
        long now = clock();
        return Recent(now).FirstOrDefault(one => one.Number == number) is { } kept ? Read(kept, now) : null;
    }

    /// <summary>What each part takes as a rule, each after the one it is inside of.</summary>
    public IReadOnlyList<UsualPart> Parts()
    {
        List<UsualPart> all = [];
        Add(root);
        return all;

        void Add(Node node)
        {
            // Of a new one the last is the first of the list, and they are told in the order in which they were first met.
            foreach (Node child in node.Children().Reverse())
            {
                // One that began in the update that is under way hasn't ended yet.
                if (child.Updates == 0) continue;
                all.Add(new(child.Path(), Milliseconds(child.Usual), Milliseconds(child.Longest), root.All == 0 ? 0 : (double)child.All / root.All, child.Updates, root.Updates) { Engine = child.Service is not null });
                Add(child);
            }
        }
    }

    private IEnumerable<Kept> Recent(long now)
    {
        long minute = MinuteOf(now);
        return Enumerable.Range(0, Minutes).Where(i => minuteOf[i] > minute - Minutes).SelectMany(i => minutes[i]);
    }

    private static SlowMoment Read(Kept kept, long now)
    {
        TimedPart[] all = [.. kept.Parts.Select(one => new TimedPart(one.Node.Path(), Milliseconds(one.Ticks), Milliseconds(one.Itself), one.Calls, one.Bytes, TimeSpan.FromTicks(one.Clearing).TotalMilliseconds, Milliseconds(one.Node.Usual), one.Node.Updates) { Engine = one.Node.Service is not null })];
        return new(kept.Number, Milliseconds(now - kept.At) / 1000, kept.Where, kept.Step, kept.Outside, all[0], all[1..]);
    }

    private long MinuteOf(long now) => (now - since) / (Stopwatch.Frequency * 60);

    private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    /// <summary>An update that is timed.</summary>
    public readonly ref struct Update
    {
        private readonly Timings? timings;
        private readonly Node? node;

        internal Update(Timings timings, Node node) => (this.timings, this.node) = (timings, node);

        public void Dispose() => timings?.End(node!);
    }

    private sealed record Kept(long Number, long At, string Where, ulong Step, double Outside, double Milliseconds, List<Ran> Parts);

    private readonly record struct Ran(Node Node, long Ticks, long Itself, int Calls, long Bytes, long Clearing);

    /// <summary>
    /// Hears of each call to the Engine while an update is timed. The Engine tells only one, so it takes the place of the game's own, hands on to
    /// that what it hears, and gives the place back when the update is over. The place is one for the whole program, so of several games that are
    /// timed at once, each on a thread of its own, the first to begin takes it and the last to end gives it back.
    /// </summary>
    private sealed class EngineListener : IEngineCallListener
    {
        private static readonly EngineListener only = new();
        private static readonly Lock changing = new();
        private static volatile IEngineCallListener? games;
        private static int timed;

        // A call is told on the thread that made it, so what another game's listener does meanwhile is nothing to this one.
        [ThreadStatic]
        private static bool telling;

        internal static void Listens()
        {
            lock (changing)
            {
                timed++;
                if (EngineCalls.Listener == only) return;
                games = EngineCalls.Listener;
                EngineCalls.Listener = only;
            }
        }

        internal static void ListensNoMore()
        {
            lock (changing)
            {
                if (--timed > 0) return;
                // The game may have set another meanwhile, and that one stays.
                if (EngineCalls.Listener == only) EngineCalls.Listener = games;
                games = null;
            }
        }

        public void Called(string service, string operation, long began, long ended)
        {
            // The game's own may hand on what it is told to the one it found in its place, which can be this.
            if (telling) return;
            Part.Timer?.Called(service, operation, ended - began);
            if (games is not { } game) return;
            telling = true;
            // When it throws the Engine says so and tells neither of them any more. The next update that is timed listens again, without it.
            try { game.Called(service, operation, began, ended); }
            finally { telling = false; }
        }
    }

    /// <summary>A part at its place among the others. The same part inside two others has two.</summary>
    internal sealed class Node(string name, Node? parent)
    {
        // How many updates took how long. Four to each doubling, so that what is read from it is right to an eighth.
        private readonly int[] times = new int[4 * 62];

        internal string Name => name;
        internal Node? Parent => parent;
        internal Node? First { get; set; }
        internal Node? Next { get; init; }

        // Of a call to the Engine, what it calls it.
        internal string? Service { get; init; }
        internal string? Operation { get; init; }

        // In the update that is under way, or was the last in which it ran.
        internal long Round, Ticks, Bytes, Clearing, Began, BytesBefore, ClearingBefore;
        internal int Calls;

        // In all of them.
        internal int Updates { get; private set; }
        internal long Longest { get; private set; }
        internal long All { get; private set; }

        internal void Add(long ticks)
        {
            ticks = Math.Max(0, ticks);
            Updates++;
            All += ticks;
            Longest = Math.Max(Longest, ticks);
            int power = BitOperations.Log2((ulong)ticks | 1);
            times[power < 2 ? (int)ticks : (power - 1) * 4 + (int)(ticks >> power - 2 & 3)]++;
        }

        /// <summary>The middle one of them all, or none before the first is over.</summary>
        internal long Usual
        {
            get
            {
                int left = Updates / 2;
                for (int i = 0; i < times.Length; i++)
                {
                    if (left < times[i])
                    {
                        if (i < 4) return i;
                        int power = i / 4 + 1;
                        long width = 1L << power - 2;
                        return Math.Min(Longest, (4 + i % 4) * width + width / 2);
                    }
                    left -= times[i];
                }
                return 0;
            }
        }

        internal IEnumerable<Node> Children()
        {
            for (Node? child = First; child is not null; child = child.Next) yield return child;
        }

        internal string[] Path() => parent is null ? [] : [.. parent.Path(), name];
    }
}
