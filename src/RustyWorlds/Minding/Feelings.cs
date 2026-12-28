using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;

namespace RustyWorlds.Minding;

/// <summary>
/// What people feel about one another and about the player, each from reasons that they can name. A reason comes from something they know
/// (<see cref="Knowledge"/>), so nobody minds what they haven't heard of, and whoever is blamed by mistake has the trouble until they know
/// better. It fades, can be settled, and outlasts the memory.
/// <para>Whether somebody is a friend or a foe follows from it by the game's limits. Give it to the ledger when it changes
/// (<see cref="Ledger.Hold"/>), and change it nowhere else. Put this on the clock's list (<see cref="NextAt"/>, <see cref="SettleAt"/>), for it
/// also changes as reasons fade.</para>
/// </summary>
public sealed class Feelings : IExplains
{
    private const double Hair = 1e-9;

    private readonly IFeelingRules rules;
    private readonly Knowledge knowledge;
    private readonly Action<string, string, Attitude?, double> changed;
    private readonly Dictionary<(string Who, string Toward), Pair> all = [];

    private sealed class Pair
    {
        internal List<Cause> Causes { get; } = [];
        internal Attitude? Attitude { get; set; }
        internal double? Next { get; set; }
    }

    /// <param name="rules">What the game decides.</param>
    /// <param name="knowledge">What everybody knows.</param>
    /// <param name="changed">
    /// Told who has become a foe or a friend to whom, and when. Null is neither, and then what their sides think of each other counts again.
    /// </param>
    public Feelings(IFeelingRules rules, Knowledge knowledge, Action<string, string, Attitude?, double> changed)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(knowledge);
        ArgumentNullException.ThrowIfNull(changed);
        (this.rules, this.knowledge, this.changed) = (rules, knowledge, changed);
    }

    /// <summary>When somebody next becomes a foe or a friend, or stops being one, because a reason has faded. Null when nobody does.</summary>
    public double? NextAt { get; private set; }

    /// <summary>What one feels about another at a moment.</summary>
    public Feeling Of(string who, string toward, double at)
    {
        Feeling sum = rules.Usual(who, toward);
        if (all.TryGetValue((who, toward), out Pair? pair)) foreach (Cause one in pair.Causes) sum += one.At(at);
        return sum;
    }

    /// <summary>Whether one is a foe or a friend to another, or null when they are neither.</summary>
    public Attitude? AttitudeOf(string who, string toward) => all.TryGetValue((who, toward), out Pair? pair) ? pair.Attitude : null;

    /// <summary>Why somebody feels as they do about another: whatever weighs the most first, and what is settled last.</summary>
    public IReadOnlyList<Cause> Why(string who, string toward, double at) => !all.TryGetValue((who, toward), out Pair? pair) ? [] :
        [.. pair.Causes.Where(one => !one.IsGone(at)).OrderBy(one => one.Settled is not null).ThenByDescending(one => Weighs(one, at)).ThenBy(one => one.Since)];

    /// <summary>
    /// Somebody has learned something of a matter. They hold it against whoever did it by what they know now: by what they are surest of, by
    /// what they took in themselves before what they were told, and otherwise by what they heard last. If that is another than before, they no
    /// longer hold it against that one, unless it has melted into many small things. Hearing the same again changes nothing.
    /// </summary>
    public void Learns(string who, string matter, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(who);
        ArgumentException.ThrowIfNullOrEmpty(matter);
        Learned? goes = null;
        foreach (Learned one in knowledge.Of(who, rules.Moment(at)))
            if (one.Account.Matter == matter && one.Account.By is not null
                && (goes is null || (one.Account.Sure, one.Own, one.Since, one.Account.Number).CompareTo((goes.Account.Sure, goes.Own, goes.Since, goes.Account.Number)) > 0)) goes = one;
        // Nobody they know of did it.
        if (goes is null) return;
        foreach (string toward in About(who)) all[(who, toward)].Causes.RemoveAll(one => IsOver(who, one, at, matter));
        Felt? felt = rules.Feels(who, goes, this, at);
        foreach (string toward in About(who))
            if (toward != felt?.Toward && all[(who, toward)] is var pair && pair.Causes.RemoveAll(one => one.Matter == matter && one.How is not null) > 0) Look(who, toward, pair, at);
        if (felt is not null) Put(who, felt.Toward, new(matter, felt.What, at, felt.Liking, felt.Fear, felt.Fades) { How = goes.How, From = goes.From }, at);
        Soonest();
    }

    /// <summary>Something was between the two that nobody has to learn first: a kindness, a present, a word. The same matter counts once.</summary>
    public void Feels(string who, string matter, Felt felt, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(who);
        ArgumentException.ThrowIfNullOrEmpty(matter);
        ArgumentNullException.ThrowIfNull(felt);
        Put(who, felt.Toward, new(matter, felt.What, at, felt.Liking, felt.Fear, felt.Fades), at);
        Soonest();
    }

    /// <summary>What somebody holds against another is settled: paid for, made good, forgiven or fought out. It stays, and no longer weighs.</summary>
    /// <param name="who">Who held it.</param>
    /// <param name="toward">Against whom.</param>
    /// <param name="by">By what, in the game's words.</param>
    /// <param name="at">Now.</param>
    /// <param name="which">Which of the reasons, or null for all.</param>
    /// <returns>What is settled by it.</returns>
    public IReadOnlyList<Cause> Settle(string who, string toward, string by, double at, Func<Cause, bool>? which = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(by);
        if (!all.TryGetValue((who, toward), out Pair? pair)) return [];
        List<Cause> settled = [];
        for (int i = 0; i < pair.Causes.Count; i++)
        {
            Cause one = pair.Causes[i];
            if (one.Settled is not null || one.IsGone(at) || one is { Liking: >= 0, Fear: <= 0 } || which?.Invoke(one) == false) continue;
            settled.Add(one);
            pair.Causes[i] = one with { Settled = by };
        }
        if (settled.Count > 0) Look(who, toward, pair, at);
        Soonest();
        return settled;
    }

    /// <summary>Somebody feels nothing any more about anybody, for they are dead or gone. They are nobody's foe or friend by it either.</summary>
    public void Forget(string who, double at)
    {
        foreach (string toward in About(who))
            if (all.Remove((who, toward), out Pair? pair) && pair.Attitude is not null) changed(who, toward, null, at);
        Soonest();
    }

    /// <summary>Whoever is a foe or a friend by a moment becomes one, or stops being one.</summary>
    public void SettleAt(double moment)
    {
        foreach ((string who, string toward) in InOrder(all.Where(one => one.Value.Next <= moment).Select(one => one.Key)).ToArray())
            if (all.TryGetValue((who, toward), out Pair? pair)) Look(who, toward, pair, moment);
        Soonest();
    }

    /// <summary>What a save needs. What has faded by then is in it only as long as they still know of it.</summary>
    public IReadOnlyList<Relation> Read(double at) =>
    [
        .. from key in InOrder(all.Keys)
           let causes = all[key].Causes.Where(cause => !IsOver(key.Who, cause, at)).ToArray()
           where causes.Length > 0
           select new Relation(key.Who, key.Toward, causes, all[key].Attitude),
    ];

    /// <summary>Takes up a save, instead of all there is. Nobody is told of who is whose foe, for the ledger has that saved.</summary>
    public void Restore(IEnumerable<Relation> saved, double at)
    {
        ArgumentNullException.ThrowIfNull(saved);
        all.Clear();
        foreach (Relation one in saved)
        {
            Pair pair = new() { Attitude = one.Attitude };
            pair.Causes.AddRange(one.Causes);
            pair.Next = Changes(one.Who, one.Toward, pair, at);
            all.Add((one.Who, one.Toward), pair);
        }
        Soonest();
    }

    /// <summary>What somebody feels about whom, and from what reasons.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        string who = of.Name(of.Who);
        foreach (string toward in About(who))
        {
            if (Why(who, toward, of.Now) is not { Count: > 0 } why) continue;
            Feeling now = Of(who, toward, of.Now);
            string so = AttitudeOf(who, toward) switch { Attitude.Hostile => ", a foe", Attitude.Friendly => ", a friend", _ => "" };
            of.Add(Developing.About.Feels, FormattableString.Invariant($"about {knowledge.Rules.Name(toward)}: liking {now.Liking:0.#}, fear {now.Fear:0.#}{so}"));
            foreach (Cause one in why)
            {
                Feeling weighs = one.At(of.Now);
                string way = one.From is string from ? $", from {knowledge.Rules.Name(from)}" : "";
                string ends = one.Settled is string by ? $"settled: {by}" : one.Fades is double fades ? $"gone at {of.Time(one.Since + fades)}" : "never fades";
                of.Add(Developing.About.Feels, FormattableString.Invariant($"  {one.What}{way}, since {of.Time(one.Since)}: liking {weighs.Liking:0.#}, fear {weighs.Fear:0.#}, {ends}"));
            }
        }
    }

    // About whom somebody has reasons, always in the same order.
    private string[] About(string who) => [.. all.Keys.Where(key => key.Who == who).Select(key => key.Toward).Order(StringComparer.Ordinal)];

    private static IEnumerable<(string Who, string Toward)> InOrder(IEnumerable<(string Who, string Toward)> keys) =>
        keys.OrderBy(key => key.Who, StringComparer.Ordinal).ThenBy(key => key.Toward, StringComparer.Ordinal);

    /// <summary>
    /// Whether a reason has faded and nothing is left of it. Until they have forgotten the matter itself, somebody may tell them of it once more,
    /// and they don't begin to mind it anew.
    /// </summary>
    /// <param name="who">Who had it.</param>
    /// <param name="one">The reason.</param>
    /// <param name="at">Now.</param>
    /// <param name="news">What they have learned just now. Whether they still knew of it goes by what they have known for longer.</param>
    private bool IsOver(string who, Cause one, double at, string? news = null)
    {
        if (!one.IsGone(at)) return false;
        double moment = rules.Moment(at), hair = Hair * (1 + Math.Abs(moment));
        foreach (Learned known in knowledge.Of(who, moment))
            if (one.IsAbout(known.Account.Matter) && (known.Account.Matter != news || known.Since < moment - hair)) return false;
        return true;
    }

    private void Put(string who, string toward, Cause cause, double at)
    {
        if (!double.IsFinite(cause.Liking) || !(cause.Fear >= 0 && double.IsFinite(cause.Fear)) || cause.Fades is double fades && !(fades > 0))
            throw new ArgumentException($"{who} can't feel {cause.Liking} and {cause.Fear} for {cause.Fades} about {toward}.", nameof(cause));
        if (cause is { Liking: 0, Fear: 0 }) return;
        if (!all.TryGetValue((who, toward), out Pair? pair)) all.Add((who, toward), pair = new());
        pair.Causes.RemoveAll(one => IsOver(who, one, at));
        int had = pair.Causes.FindIndex(one => one.IsAbout(cause.Matter));
        if (had >= 0)
        {
            Cause was = pair.Causes[had];
            // Whoever hears more of it minds it more, from when they first did. What is settled or has melted stays as it is.
            if (was.Settled is not null || was.Melted.Count > 0) return;
            if (Math.Sign(cause.Liking) == Math.Sign(was.Liking))
            {
                if (Math.Abs(cause.Liking) <= Math.Abs(was.Liking) && cause.Fear <= was.Fear) return;
                cause = cause with { Liking = Math.Abs(cause.Liking) > Math.Abs(was.Liking) ? cause.Liking : was.Liking, Fear = Math.Max(cause.Fear, was.Fear) };
            }
            pair.Causes[had] = cause with { Since = was.Since };
        }
        else pair.Causes.Add(cause);
        Melt(who, toward, pair.Causes, at);
        Look(who, toward, pair, at);
    }

    /// <summary>
    /// The least of too many go into one, those for somebody and those against them each by themselves. Together they weigh what they weighed,
    /// and are gone when the last of them would be.
    /// </summary>
    private void Melt(string who, string toward, List<Cause> causes, double at)
    {
        while (causes.Count(cause => !cause.IsGone(at)) > rules.Most(who))
        {
            Cause[]? least = causes.Where(one => one.Settled is null && !one.IsGone(at)).GroupBy(one => one.IsFor).Where(some => some.Count() > 1)
                .Select(some => some.OrderBy(one => one.Melted.Count == 0).ThenBy(one => Weighs(one, at)).ThenBy(one => one.Since).Take(2).ToArray())
                .OrderBy(two => Weighs(two[1], at)).FirstOrDefault();
            if (least is not [Cause one, Cause other])
            {
                // Then what was settled first is forgotten.
                if (causes.FindIndex(cause => cause.Settled is not null && !cause.IsGone(at)) is not (>= 0 and int settled)) return;
                causes.RemoveAt(settled);
                continue;
            }
            Feeling both = one.At(at) + other.At(at);
            string[] matters = [.. Matters(one), .. Matters(other)];
            double? fades = one.Fades is double its && other.Fades is double others ? Math.Max(one.Since + its, other.Since + others) - at : null;
            causes.RemoveAll(cause => ReferenceEquals(cause, one) || ReferenceEquals(cause, other));
            causes.Add(new(one.IsFor ? "melted for" : "melted against", rules.Melted(who, toward, matters.Length, one.IsFor), at, both.Liking, both.Fear, fades) { Melted = matters });
        }
    }

    private static IReadOnlyList<string> Matters(Cause one) => one.Melted.Count > 0 ? one.Melted : [one.Matter];

    private static double Weighs(Cause one, double at) => one.At(at) is var (liking, fear) ? Math.Abs(liking) + fear : 0;

    private void Look(string who, string toward, Pair pair, double at)
    {
        Attitude? now = By(Needs(who, toward), pair, at);
        pair.Next = Changes(who, toward, pair, at);
        if (now == pair.Attitude) return;
        pair.Attitude = now;
        changed(who, toward, now, at);
    }

    /// <summary>
    /// What their reasons weigh for or against somebody, as a line from a moment until the next one has faded: so much, less so much for each
    /// unit of time. It goes by the clock's own zero, so that it is the same from whichever moment it is asked.
    /// </summary>
    private static (double Liking, double Less) Line(Pair pair, double at)
    {
        double liking = 0, less = 0;
        foreach (Cause one in pair.Causes)
        {
            if (one.Settled is not null || one.IsGone(at)) continue;
            liking += one.Liking;
            if (one.Fades is not double fades) continue;
            liking += one.Liking * (one.Since / fades);
            less += one.Liking / fades;
        }
        return (liking, less);
    }

    // How far their reasons have to go to make a foe or a friend. They have to speak against somebody to make a foe: a kindness never does.
    private Limits Needs(string who, string toward)
    {
        (double foe, double friend) = rules.Limits(who, toward);
        double usual = rules.Usual(who, toward).Liking;
        return new(foe - usual, friend - usual);
    }

    /// <summary>What they are from a moment on. Exactly at a limit it goes by which way it is going.</summary>
    private static Attitude? By(Limits needs, Pair pair, double at)
    {
        (double liking, double less) = Line(pair, at);
        double now = liking - less * at, hair = Hair * (1 + Math.Abs(liking));
        if (now < -hair && (now < needs.Foe - hair || now <= needs.Foe + hair && less >= 0)) return Attitude.Hostile;
        return now > hair && (now > needs.Friend + hair || now >= needs.Friend - hair && less <= 0) ? Attitude.Friendly : null;
    }

    /// <summary>When they next become something else by fading alone.</summary>
    private double? Changes(string who, string toward, Pair pair, double at)
    {
        Limits needs = Needs(who, toward);
        Attitude? now = By(needs, pair, at);
        double from = at;
        foreach (double end in pair.Causes.Where(one => one.Settled is null && !one.IsGone(at)).Select(one => one.Since + one.Fades).OfType<double>().Distinct().Order())
        {
            (double liking, double less) = Line(pair, from);
            if (less != 0)
                foreach (double when in new[] { (liking - needs.Foe) / less, (liking - needs.Friend) / less, liking / less }.Order())
                    if (when > from && when < end && By(needs, pair, when) != now) return when;
            if (By(needs, pair, end) != now) return end;
            from = end;
        }
        return null;
    }

    private void Soonest()
    {
        double? next = null;
        foreach (Pair one in all.Values) if (one.Next is double at && !(at >= next)) next = at;
        NextAt = next;
    }
}
