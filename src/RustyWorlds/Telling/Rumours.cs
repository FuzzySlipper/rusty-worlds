using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using Draws = RustyWorlds.Weather.Draws;

namespace RustyWorlds.Telling;

/// <summary>
/// What is said in a place with more people than anybody counts one by one: for each thing one line, with since when and how far it has got. Whether this one woman has heard of it, and when, follows from that line and from her own name,
/// so it is the same whoever asks and whenever, and nothing is kept for her until she is somebody.
/// <para>The place itself is a holder in the record (<see cref="Knowledge"/>), as a notice is. Whoever comes there and tells it something does so by <see cref="Talk.Tell"/>, and whoever comes out of the number has heard it from the place.</para>
/// </summary>
/// <example><code>
/// Rumours rumours = new(rules, knowledge, (who, learned, at) => feelings.Learns(who, learned.Account.Matter, at));
/// // The one whom Talk tells what somebody has learned. A place begins to talk about it:
/// if (isPlace) rumours.Learns(who, learned, at);
/// // You meet one of three hundred, who has heard by now whatever they have heard:
/// rumours.ComesOut("tam birch", "the farms", clock.Now);
/// // They are gone again, and nothing has happened to them:
/// rumours.GoesBack("tam birch", clock.Now);
/// </code></example>
/// <param name="rules">What the game decides.</param>
/// <param name="knowledge">What everybody knows.</param>
/// <param name="learnt">Told of everything that somebody hears who has come out of the number, with the moment by the clock. That lies in the past for whoever has just come out.</param>
public sealed class Rumours(IRumourRules rules, Knowledge knowledge, Action<string, Learned, double> learnt) : IExplains
{
    private readonly Dictionary<string, List<Rumour>> said = [];
    private readonly List<Person> people = [];

    private sealed class Person(string who, string place, double until)
    {
        internal string Who => who;
        internal string Place => place;
        internal double Until { get; set; } = until;
        internal double? Next { get; set; }
    }

    /// <summary>When the next one hears something who has come out of the number. What the others hear needs no moment of its own.</summary>
    public double? NextAt { get; private set; }

    /// <summary>Whoever has come out of the number.</summary>
    public IReadOnlyList<OutOfMany> People => [.. people.Select(one => new OutOfMany(one.Who, one.Place, one.Until))];

    /// <summary>What is said in a place at a moment, the latest last.</summary>
    public IEnumerable<Rumour> Of(string place, double at) => In(place).Where(one => !one.IsOver(at));

    /// <summary>What share of a place has heard of something by a moment, from 0 to 1.</summary>
    public static double HowFar(Rumour rumour, double at)
    {
        ArgumentNullException.ThrowIfNull(rumour);
        if (at <= rumour.At || rumour.IsOver(at)) return 0;
        double passed = (at - rumour.At) / rumour.Spread.Half;
        return rumour.Spread.Most * (1 - 1 / (1 + passed * passed));
    }

    /// <summary>When somebody of the place hears of it, by the game's clock, or null when they never do. It is asked of nobody else, and changes nothing.</summary>
    public static double? HearsAt(Rumour rumour, string who)
    {
        ArgumentNullException.ThrowIfNull(rumour);
        ArgumentException.ThrowIfNullOrEmpty(who);
        double own = Draws.Unit(Draws.Word(who), rumour.Learned.Account.Number, unchecked((long)Draws.Word(rumour.Place)));
        double after = rumour.Spread.Half;
        // They are told by name, and so before nobody talks about it any more. It is never at the very moment at which the place itself hears of it.
        if (rumour.Concerns.Contains(who)) after = Math.Min(after, rumour.Spread.Lasts) * Math.Max(own, .001);
        else if (own >= rumour.Spread.Most) return null;
        // The moment at which so many have heard of it.
        else after *= Math.Sqrt(1 / (1 - own / rumour.Spread.Most) - 1);
        return after < rumour.Spread.Lasts ? rumour.At + after : null;
    }

    /// <summary>
    /// Whether one of many is among those who do something: half of them stay in tonight. It is always the same for the same one and the same thing.
    /// </summary>
    /// <param name="who">Who it is.</param>
    /// <param name="what">What they do, and about what if it is to be others each time.</param>
    /// <param name="share">How many of them do it, from 0 to 1.</param>
    public static bool IsAmong(string who, string what, double share) => Draws.Unit(Draws.Word(who), unchecked((long)Draws.Word(what)), 1) < share;

    /// <summary>A place has heard of something, and begins to talk about it. Whom it concerns is somebody from now on.</summary>
    /// <param name="place">Its name in the record of what people know.</param>
    /// <param name="learned">What it has learned (<see cref="Knowledge.Hears"/>).</param>
    /// <param name="at">Now, by the game's clock.</param>
    public Rumour Learns(string place, Learned learned, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(place);
        ArgumentNullException.ThrowIfNull(learned);
        Spread spread = rules.Spreads(place, learned);
        if (!(spread.Half > 0 && double.IsFinite(spread.Half) && spread.Most is > 0 and <= 1 && spread.Lasts > 0)) throw new InvalidOperationException($"Nothing gets about in {place} like this: {spread}.");
        if (!said.TryGetValue(place, out List<Rumour>? its)) said.Add(place, its = []);
        its.RemoveAll(one => one.IsOver(at));
        Rumour now = new(place, learned, at, spread, [.. rules.Concerns(place, learned)]);
        its.Add(now);
        foreach (string who in now.Concerns) ComesOut(who, place, at);
        foreach (Person one in people) if (one.Place == place) Look(one);
        Soonest();
        return now;
    }

    /// <summary>
    /// One of the many is somebody from now on: you meet them, or something hangs on them. They have heard by now what they would have, each thing at its moment, and hear the rest when it comes to them. Saying it again changes nothing.
    /// </summary>
    /// <param name="who">Their name in the record of what people know, which has to be theirs alone.</param>
    /// <param name="place">Where they belong.</param>
    /// <param name="at">Now, by the game's clock.</param>
    public void ComesOut(string who, string place, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(who);
        ArgumentException.ThrowIfNullOrEmpty(place);
        if (Find(who) is not null) return;
        Person its = new(who, place, double.NegativeInfinity);
        (Rumour Rumour, double At)[] heard = [.. Hears(its).Where(one => one.At <= at && !one.Rumour.IsOver(at)).OrderBy(one => one.At)];
        its.Until = at;
        people.Add(its);
        Look(its);
        Soonest();
        foreach ((Rumour one, double when) in heard) Give(who, one, when);
    }

    /// <summary>
    /// Somebody goes back into the number, if they know nothing but what is said where they belong. Then nothing is kept of them, and they come out of it again as they went in. Whether anything else has happened to them, ask first: what
    /// has become of them, whom they mind, what they own.
    /// </summary>
    /// <returns>False when they know something of their own, or have still to hear of something that concerns them, and so stay somebody.</returns>
    public bool GoesBack(string who, double at)
    {
        if (Find(who) is not Person its) return true;
        foreach (Learned one in knowledge.Of(who, rules.Moment(at))) if (one.From != its.Place) return false;
        foreach ((Rumour one, _) in Hears(its)) if (one.Concerns.Contains(who)) return false;
        knowledge.Forget(who);
        people.Remove(its);
        Soonest();
        return true;
    }

    /// <summary>Somebody no longer belongs to any place of the kind, for they are gone or live elsewhere. They keep what they know.</summary>
    public void Leaves(string who)
    {
        if (people.RemoveAll(one => one.Who == who) > 0) Soonest();
    }

    /// <summary>Everybody who has come out of the number hears by a moment what comes to them until then.</summary>
    public void SettleAt(double moment)
    {
        while (NextAt <= moment)
        {
            double when = NextAt.Value;
            Person next = people.Where(one => one.Next == when).MinBy(one => one.Who, StringComparer.Ordinal)!;
            Rumour[] now = [.. Hears(next).Where(its => its.At == when).Select(its => its.Rumour)];
            next.Until = when;
            Look(next);
            Soonest();
            foreach (Rumour heard in now) Give(next.Who, heard, when);
        }
    }

    /// <summary>What a save needs.</summary>
    public RumourState Read(double at) => new([.. said.OrderBy(place => place.Key, StringComparer.Ordinal).SelectMany(place => place.Value).Where(one => !one.IsOver(at))], People);

    /// <summary>Takes up a save, instead of all there is. What the places know themselves comes with the record.</summary>
    public void Restore(RumourState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        said.Clear();
        foreach (IGrouping<string, Rumour> place in saved.Said.GroupBy(one => one.Place)) said.Add(place.Key, [.. place]);
        people.Clear();
        people.AddRange(saved.People.Select(one => new Person(one.Who, one.Place, one.Until)));
        foreach (Person one in people) Look(one);
        Soonest();
    }

    /// <summary>To which number somebody belongs, and what they hear next.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        string who = of.Name(of.Who);
        if (Find(who) is not Person its) return;
        of.Add(About.Knows, $"has come out of the number of {knowledge.Rules.Name(its.Place)}");
        foreach ((Rumour one, double at) in Hears(its).OrderBy(one => one.At)) of.Add(About.Next, $"hears at {of.Time(at)} what is said there: {knowledge.Rules.Say(one.Learned.Account)}");
    }

    private List<Rumour> In(string place) => said.GetValueOrDefault(place) ?? [];
    private Person? Find(string who) => people.Find(one => one.Who == who);

    // What somebody has still to hear, and when.
    private IEnumerable<(Rumour Rumour, double At)> Hears(Person its)
    {
        foreach (Rumour one in In(its.Place)) if (HearsAt(one, its.Who) is double at && at > its.Until) yield return (one, at);
    }

    private void Look(Person one) => one.Next = Hears(one).Select(its => (double?)its.At).Min();

    private void Give(string who, Rumour rumour, double at)
    {
        if (knowledge.Hears(who, rumour.Place, rumour.Learned.Account, How.Told, rules.Moment(at)) is Learned learned) learnt(who, learned, at);
    }

    private void Soonest()
    {
        double? next = null;
        foreach (Person one in people) if (one.Next is double at && !(at >= next)) next = at;
        NextAt = next;
    }
}
