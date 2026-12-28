using RustyWorlds.Developing;
using RustyWorlds.Handling;

namespace RustyWorlds.Conversing;

/// <summary>
/// What one can ask people and say to them. The game has a list of it (<see cref="Topic"/>), and this says what is offered now, why
/// something isn't, and what has been said already. It has no window of its own: offer it among the uses of somebody (<see cref="Offer"/>),
/// or show <see cref="Of"/> in a window of the game's.
/// </summary>
public sealed class Conversations : IExplains
{
    private readonly IConversationRules rules;
    private readonly IReadOnlyList<Topic> topics;
    private readonly int kept;
    private readonly List<Said> said = [];

    /// <param name="rules">What the game decides.</param>
    /// <param name="topics">What one can ask or say, in the order in which it is offered.</param>
    /// <param name="kept">How much of what two have said to each other is kept, mostly the latest of it. More than there are topics.</param>
    public Conversations(IConversationRules rules, IReadOnlyList<Topic> topics, int kept = 10)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(topics);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(kept, topics.Count);
        if (topics.GroupBy(one => one.Verb.Name).FirstOrDefault(some => some.Count() > 1) is { } twice)
            throw new ArgumentException($"There are two topics called '{twice.Key}'.", nameof(topics));
        if (topics.FirstOrDefault(one => one.After is string first && !topics.Any(other => other.Verb.Name == first)) is Topic lost)
            throw new ArgumentException($"'{lost.Verb.Name}' comes after '{lost.After}', and there is no such topic.", nameof(topics));
        (this.rules, this.topics, this.kept) = (rules, topics, kept);
        Verbs = [.. topics.Select(one => one.Verb)];
    }

    /// <summary>What it is all called, for a part that offers uses.</summary>
    public IReadOnlyList<Verb> Verbs { get; }

    /// <summary>Adds what one can ask somebody or say to them now, each with why it isn't possible if it isn't.</summary>
    public void Offer(Spoken spoken, List<Use> uses)
    {
        ArgumentNullException.ThrowIfNull(uses);
        foreach (Topic one in topics) if (one.Words(spoken) is string words) uses.Add(new(one.Verb, words) { WhyNot = WhyNot(spoken, one) });
    }

    /// <summary>The same as a list.</summary>
    public IReadOnlyList<Use> Of(Spoken spoken)
    {
        List<Use> uses = [];
        Offer(spoken, uses);
        return uses;
    }

    /// <summary>One asks or says something. Null when it isn't offered now.</summary>
    public Said? Ask(Spoken spoken, string topic)
    {
        if (topics.FirstOrDefault(one => one.Verb.Name == topic) is not Topic its || its.Words(spoken) is null || WhyNot(spoken, its) is not null) return null;
        Reply? no = rules.Refuses(spoken, its);
        Reply reply = no ?? its.Answer(spoken);
        int talk = GoingOn(spoken) ?? 1 + (said.FindLast(one => IsBetween(one, spoken))?.Conversation ?? 0);
        Said now = new(spoken.Who, spoken.By, topic, spoken.At, reply.Words, reply.KeepsBack, no is not null, reply.Ends, talk);
        said.Add(now);
        MakeRoom(now, spoken);
        return now;
    }

    /// <summary>What was said with somebody, the first of it first. It is what has been said and not what is so.</summary>
    public IEnumerable<Said> With(string who, string by) => said.Where(one => one.Who == who && one.By == by);

    /// <summary>They have parted. Whoever speaks to them again begins anew.</summary>
    public void Part(string who, string by)
    {
        if (said.FindLastIndex(one => one.Who == who && one.By == by) is >= 0 and int last) said[last] = said[last] with { IsLast = true };
    }

    /// <summary>Nobody has said anything to somebody any more, or they to anybody, for they are gone.</summary>
    public void Forget(string who) => said.RemoveAll(one => one.Who == who || one.By == who);

    /// <summary>What a save needs.</summary>
    public IReadOnlyList<Said> Read() => [.. said];

    /// <summary>Takes up a save, instead of all there is.</summary>
    public void Restore(IEnumerable<Said> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        said.Clear();
        said.AddRange(saved);
    }

    /// <summary>What was asked of somebody, and what they said to it.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        string who = of.Name(of.Who);
        foreach (Said one in said)
            if (one.Who == who) of.Add(About.Says, $"{of.Time(one.At)}, asked by {one.By} ({one.Topic}): {one.Words}{(one.Refused ? " They won't be asked." : one.KeepsBack ? " They keep something back." : "")}");
    }

    private string? WhyNot(Spoken spoken, Topic one) => one.After is string first && !WasAnswered(spoken, first) ? one.First : one.WhyNot?.Invoke(spoken);

    // Whether this was answered in the conversation that is going on.
    private bool WasAnswered(Spoken spoken, string topic) =>
        GoingOn(spoken) is int talk && said.Exists(one => one.Conversation == talk && one.Topic == topic && !one.Refused && IsBetween(one, spoken));

    /// <summary>The number of the conversation that the two are in, or null when they aren't in one.</summary>
    private int? GoingOn(Spoken spoken) =>
        said.FindLast(one => IsBetween(one, spoken)) is { IsLast: false } last && spoken.At - last.At <= rules.Lasts ? last.Conversation : null;

    private static bool IsBetween(Said one, Spoken spoken) => one.Who == spoken.Who && one.By == spoken.By;

    // What was said in earlier conversations goes first, and then what doesn't matter for what one can ask next: whatever was refused, or has been answered again since. There is always something of the kind, for more is kept than
    // there are topics. It goes by where it stands and not by what it says, for the same question can get the same answer twice at one moment.
    private void MakeRoom(Said now, Spoken spoken)
    {
        int last = said.Count - 1, many = 0, first = -1, least = -1;
        for (int i = last; i >= 0; i--)
        {
            Said one = said[i];
            if (!IsBetween(one, spoken)) continue;
            many++;
            first = i;
            if (one.Conversation != now.Conversation || i != last && (one.Refused || IsAnsweredAfter(i))) least = i;
        }
        if (many > kept) said.RemoveAt(least < 0 ? first : least);

        bool IsAnsweredAfter(int which) => said.FindIndex(which + 1, other => IsBetween(other, spoken) && other.Conversation == now.Conversation && other.Topic == said[which].Topic && !other.Refused) >= 0;
    }
}
