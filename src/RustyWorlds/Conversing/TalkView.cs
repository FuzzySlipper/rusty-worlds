using RustyWorlds.Playing;

namespace RustyWorlds.Conversing;

/// <summary>One question or line offered in a conversation, in a fixed place so topics never jump about after an answer.</summary>
/// <param name="Id">What identifies this topic (such as <see cref="Topic.Verb"/>'s name).</param>
/// <param name="Words">How the player reads it.</param>
public sealed record TalkTopic(string Id, string Words)
{
    /// <summary>Why it can't be asked right now, or null when it can. Disabled lines remain reachable so keys and controllers can read why.</summary>
    public string? WhyNot { get; init; }

    /// <summary>Whether this topic has already been answered in the current conversation.</summary>
    public bool Asked { get; init; }
}

/// <summary>What came of choosing a topic in <see cref="TalkView"/>.</summary>
/// <param name="Words">What was answered, if anything.</param>
public sealed record TalkReply(string Words)
{
    /// <summary>Whether the conversation ends after this answer.</summary>
    public bool Ends { get; init; }

    /// <summary>Why it was refused instead of answered, or null.</summary>
    public Refusal? Refused { get; init; }
}

/// <summary>What a game supplies to <see cref="TalkView"/>: who is being spoken to, their topics in stable order, and how questions are answered.</summary>
public interface ITalkViewRules
{
    /// <summary>Display name of the person being spoken to.</summary>
    string Name(string id);

    /// <summary>Writes the topics offered for this person into <paramref name="into"/>, keeping a stable order across answers.</summary>
    void Topics(string id, List<TalkTopic> into);

    /// <summary>Asks one topic and returns what came of it.</summary>
    TalkReply Ask(string id, string topicId);

    /// <summary>Why the conversation can no longer go on (for example walked away, or they went down), or null while it holds.</summary>
    string? WhyLost(string id) => null;

    /// <summary>Called when the player leaves the conversation (for example to call <see cref="Conversations.Part"/>).</summary>
    void Part(string id) { }
}

/// <summary>
/// A conversation screen following <c>docs/screens.md</c>: questions stay together in stable order, disabled ones stay reachable
/// and say why, numbers, keys, pointer and controller all choose the same topic, and the world does behind it whatever one line
/// in the game's <c>PlayTime</c> says.
/// </summary>
public sealed class TalkView(ITalkViewRules rules)
{
    private readonly ITalkViewRules rules = rules ?? throw new ArgumentNullException(nameof(rules));
    private readonly List<TalkTopic> topics = [];
    private string? chosenId;

    /// <summary>Whether a conversation is open right now.</summary>
    public bool IsOpen => Who is not null;

    /// <summary>Who the player is talking to, by the id given to <see cref="Open"/>, or null when closed.</summary>
    public string? Who { get; private set; }

    /// <summary>The speaker's display name, or "" when closed.</summary>
    public string Title => Who is string who ? rules.Name(who) : "";

    /// <summary>The topics offered right now, in stable order.</summary>
    public IReadOnlyList<TalkTopic> Topics => topics;

    /// <summary>Which topic is currently highlighted, counted from 0, or -1 if there are none.</summary>
    public int Chosen { get; private set; } = -1;

    /// <summary>The currently highlighted topic, or null.</summary>
    public TalkTopic? ChosenTopic => Chosen >= 0 && Chosen < topics.Count ? topics[Chosen] : null;

    /// <summary>What needs to be said on the screen itself (such as why the highlighted line can't be asked).</summary>
    public string Said => ChosenTopic?.WhyNot ?? "";

    /// <summary>Opens a conversation with <paramref name="who"/>. Returns a refusal if there is nothing to talk about or it isn't possible.</summary>
    public Refusal? Open(string who)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(who);
        if (rules.WhyLost(who) is string lost) return new(RefusalKind.AgainstTheRules, lost);
        if (Who is string previous && previous != who) rules.Part(previous);
        Who = who;
        chosenId = null;
        Chosen = 0;
        Refresh();
        if (topics.Count == 0)
        {
            Who = null;
            Chosen = -1;
            return new(RefusalKind.AgainstTheRules, "There is nothing to ask them.");
        }
        return null;
    }

    /// <summary>Updates topics and checks whether the conversation can still go on. Returns a refusal if the world ended it.</summary>
    public Refusal? Look()
    {
        if (Who is not string who) return null;
        if (rules.WhyLost(who) is string why)
        {
            Close();
            return new(RefusalKind.Changed, why);
        }
        Refresh();
        if (topics.Count == 0) Close();
        return null;
    }

    /// <summary>Moves selection up or down. Holding at either end stops there; tapping wraps around.</summary>
    public void Go(int down, bool goesOn = false)
    {
        if (topics.Count == 0 || down == 0) return;
        int next = Chosen + down;
        if (goesOn && (next < 0 || next >= topics.Count)) return;
        Chosen = ((next % topics.Count) + topics.Count) % topics.Count;
        chosenId = topics[Chosen].Id;
    }

    /// <summary>Highlights a specific line by index without asking it.</summary>
    public void Point(int index)
    {
        if (index < 0 || index >= topics.Count) return;
        Chosen = index;
        chosenId = topics[index].Id;
    }

    /// <summary>Asks the currently highlighted topic.</summary>
    public Refusal? Choose() => Choose(Chosen);

    /// <summary>Asks the topic at <paramref name="index"/> (0-based).</summary>
    public Refusal? Choose(int index)
    {
        if (Who is not string who) return new(RefusalKind.AgainstTheRules, "You aren't talking to anyone.");
        if (index < 0 || index >= topics.Count) return new(RefusalKind.NoSuchCommand, "There is no such question.");
        Chosen = index;
        chosenId = topics[index].Id;
        TalkTopic topic = topics[index];
        if (topic.WhyNot is string why) return new(RefusalKind.AgainstTheRules, why);
        TalkReply reply = rules.Ask(who, topic.Id);
        if (reply.Refused is Refusal refused) return refused;
        if (reply.Ends)
        {
            Close();
            return null;
        }
        Refresh();
        if (topics.Count == 0) Close();
        return null;
    }

    /// <summary>Asks by 1-based number (keys 1–9).</summary>
    public Refusal? ChooseNumber(int number) => Choose(number - 1);

    /// <summary>Asks the topic matching what the page showed (<c>docs/screens.md</c> rule 9: what you press is what you saw).</summary>
    public Refusal? Choose(string topicId, string words)
    {
        if (Who is null) return new(RefusalKind.Changed, "The conversation has ended.");
        int index = topics.FindIndex(one => one.Id == topicId && one.Words == words);
        if (index < 0) return new(RefusalKind.Changed, "It isn't as it was any more.");
        return Choose(index);
    }

    /// <summary>One step back closes the conversation.</summary>
    public void Back() => Close();

    /// <summary>Closes the conversation and tells the game that they have parted.</summary>
    public void Close()
    {
        if (Who is not string who) return;
        Who = null;
        topics.Clear();
        chosenId = null;
        Chosen = -1;
        rules.Part(who);
    }

    private void Refresh()
    {
        if (Who is not string who) return;
        int before = Chosen;
        topics.Clear();
        rules.Topics(who, topics);
        if (topics.Count == 0)
        {
            Chosen = -1;
            chosenId = null;
            return;
        }
        // Keep the player on the same topic after an answer so selection never jumps about.
        int same = chosenId is null ? -1 : topics.FindIndex(one => one.Id == chosenId);
        Chosen = same >= 0 ? same : Math.Clamp(before < 0 ? 0 : before, 0, topics.Count - 1);
        chosenId = topics[Chosen].Id;
    }
}
