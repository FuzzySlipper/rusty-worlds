namespace RustyWorlds.Questing;

/// <summary>
/// Something that can come about in a quest, once a wait is over or a limit is past, and what comes of it.
/// <para>What becomes of the quest itself is said by name, so that <see cref="QuestKind.Check"/> can go through a kind without playing
/// it. All of it is written down first and at once, and <see cref="Then"/> comes after that: it does what the game has to do, and sees
/// the quest as it is from now on. If it breaks, the quest stands as written down and stops there.</para>
/// </summary>
public abstract record QuestStep
{
    private protected QuestStep(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>The game's word for it, once in a kind. It stands in saves.</summary>
    public string Name { get; init; }

    /// <summary>What the game does then: it says something, hands something over, sends somebody.</summary>
    public Action<Quest>? Then { get; init; }

    /// <summary>The waits that begin then. One that has come about before may do so again.</summary>
    public IReadOnlyList<string> Opens { get; init; } = [];

    /// <summary>The limits that begin to run then. One that runs already begins anew.</summary>
    public IReadOnlyList<string> Starts { get; init; } = [];

    /// <summary>
    /// Who asks the player for it then, by the name that the record of what people know has for them, or null when nobody does. From then on
    /// the player can answer (<see cref="Quests.Answers"/>). Where and how they are asked is the game's: when they talk, or by a note on a board.
    /// </summary>
    public Func<Quest, string>? Offers { get; init; }

    /// <summary>The end that the quest comes to with this, or null when it goes on. Nothing is waited for any more then, and no limit runs.</summary>
    public string? Ends { get; init; }
}

/// <summary>Something that is waited for.</summary>
public sealed record Wait : QuestStep
{
    /// <param name="name">The game's word for it, once in a kind.</param>
    /// <param name="isSo">Whether it has come about. It is asked often, and changes nothing.</param>
    /// <param name="then">What the game does then.</param>
    public Wait(string name, Func<Quest, bool> isSo, Action<Quest>? then = null) : base(name)
    {
        ArgumentNullException.ThrowIfNull(isSo);
        (IsSo, Then) = (isSo, then);
    }

    /// <summary>Whether it has come about.</summary>
    public Func<Quest, bool> IsSo { get; init; }

    /// <summary>Whether it is waited for from the start, or only once another step opens it.</summary>
    public bool AtFirst { get; init; } = true;

    /// <summary>
    /// What has to have been told for it to be worth asking again (<see cref="Quests.Tell"/>), by the game's names. Empty for one that is
    /// asked at every look, because it waits for something that nobody tells, such as daylight.
    /// </summary>
    public IReadOnlyList<string> On { get; init; } = [];

    /// <summary>
    /// The one thing it is about, by the game's name for it, or null when it is about any. What is told of another thing
    /// (<see cref="Quests.Tell"/>) doesn't have it asked again then: flour that goes into some other bin.
    /// </summary>
    public Func<Quest, string?>? Of { get; init; }

    /// <summary>What it takes for it to come about, in words for a developer: "two venison at the stall, by day".</summary>
    public string Needs { get; init; } = "";

    /// <summary>
    /// For a developer who has it come about by hand (<see cref="Quests.Make"/>): brings into the world what <see cref="QuestStep.Then"/>
    /// counts on, such as the venison that is handed over, or says in a sentence why it can't and does nothing. Null when it counts on nothing.
    /// </summary>
    public Func<Quest, string?>? Brings { get; init; }
}

/// <summary>A moment by the game's clock at which it is too late. It is due, and comes at that very moment whatever the player does.</summary>
public sealed record Limit : QuestStep
{
    /// <param name="name">The game's word for it, once in a kind.</param>
    /// <param name="until">The moment, asked for when it begins to run. If it has gone by already, the limit comes at once.</param>
    /// <param name="why">Why there is one at all, in words for the player: "the guests come at noon".</param>
    public Limit(string name, Func<Quest, double> until, string why) : base(name)
    {
        ArgumentNullException.ThrowIfNull(until);
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
        (Until, Why) = (until, why);
    }

    /// <summary>The moment, asked for when it begins to run.</summary>
    public Func<Quest, double> Until { get; init; }

    /// <summary>Why there is one at all.</summary>
    public string Why { get; init; }
}

/// <summary>What the game writes of a quest, by hand or in a loop over its own data. A <see cref="Quest"/> is one of them under way.</summary>
/// <param name="Name">The game's word for it, once among all kinds. It stands in saves.</param>
/// <param name="Ends">Every end it can come to, by name.</param>
/// <param name="Waits">What is waited for, in the order in which it is asked.</param>
public sealed record QuestKind(string Name, IReadOnlyList<string> Ends, IReadOnlyList<Wait> Waits)
{
    public IReadOnlyList<Limit> Limits { get; init; } = [];

    internal Wait? WaitOf(string name)
    {
        foreach (Wait wait in Waits) if (wait.Name == name) return wait;
        return null;
    }

    internal Limit? LimitOf(string name)
    {
        foreach (Limit limit in Limits) if (limit.Name == name) return limit;
        return null;
    }

    /// <summary>
    /// Finds what can never come or never end, without playing, for a test of the game's. Whether something that is waited for ever is so
    /// can't be found out this way.
    /// </summary>
    /// <param name="kinds">All kinds there are.</param>
    /// <param name="told">Every name that some part of the game tells (<see cref="Quests.Tell"/>).</param>
    /// <returns>A sentence for each fault, or none.</returns>
    public static IReadOnlyList<string> Check(IEnumerable<QuestKind> kinds, IReadOnlyCollection<string> told)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(told);
        List<string> faults = [];
        HashSet<string> names = [];
        foreach (QuestKind kind in kinds)
        {
            if (!names.Add(kind.Name)) faults.Add($"There are two kinds called '{kind.Name}'.");
            kind.LookOver(told, faults);
        }
        return faults;
    }

    private void LookOver(IReadOnlyCollection<string> told, List<string> faults)
    {
        List<QuestStep> steps = [.. Waits, .. Limits];
        foreach (IGrouping<string, QuestStep> same in steps.GroupBy(static step => step.Name).Where(static same => same.Count() > 1))
            Fault($"has {same.Count()} steps called '{same.Key}'");
        foreach (QuestStep step in steps)
        {
            foreach (string opens in step.Opens) if (WaitOf(opens) is null) Fault($"has no wait '{opens}' for '{step.Name}' to open");
            foreach (string starts in step.Starts) if (LimitOf(starts) is null) Fault($"has no limit '{starts}' for '{step.Name}' to start");
            if (step.Ends is string end && !Ends.Contains(end)) Fault($"comes to '{end}' with '{step.Name}', and that isn't among its ends");
            if (step.Ends is not null && step.Opens.Count + step.Starts.Count > 0) Fault($"is over with '{step.Name}', and nothing that this opens or starts can come");
        }

        // Whatever a step that can come leads to can come too, unless the quest is over with it.
        HashSet<QuestStep> comes = [.. Waits.Where(static wait => wait.AtFirst)];
        Queue<QuestStep> left = new(comes);
        while (left.TryDequeue(out QuestStep? step))
        {
            if (step.Ends is not null) continue;
            foreach (string opens in step.Opens) if (WaitOf(opens) is Wait wait && comes.Add(wait)) left.Enqueue(wait);
            foreach (string starts in step.Starts) if (LimitOf(starts) is Limit limit && comes.Add(limit)) left.Enqueue(limit);
        }
        foreach (Wait wait in Waits)
        {
            if (!comes.Contains(wait)) Fault($"never waits for '{wait.Name}', because nothing opens it");
            foreach (string on in wait.On) if (!told.Contains(on)) Fault($"asks for '{wait.Name}' once '{on}' is told, and nobody tells that");
        }
        foreach (Limit limit in Limits)
        {
            if (!comes.Contains(limit)) Fault($"has a limit '{limit.Name}' that nothing starts");
            if (limit is { Then: null, Ends: null, Opens.Count: 0, Starts.Count: 0 }) Fault($"has a limit '{limit.Name}' from which nothing follows");
        }
        foreach (string end in Ends) if (!comes.Any(step => step.Ends == end)) Fault($"can't come to '{end}', because nothing leads there");
        if (!comes.Any(static step => step.Ends is not null)) Fault("has no way to an end");

        void Fault(string what) => faults.Add($"'{Name}' {what}.");
    }
}
