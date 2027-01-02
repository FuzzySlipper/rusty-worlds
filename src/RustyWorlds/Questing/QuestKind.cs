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

    /// <summary>The waits that are closed then, if currently open.</summary>
    public IReadOnlyList<string> Closes { get; init; } = [];

    /// <summary>The limits that are stopped then, if currently running.</summary>
    public IReadOnlyList<string> Stops { get; init; } = [];

    /// <summary>
    /// Who asks the player for it then, by the name that the record of what people know has for them, or null when nobody does. From then on
    /// the player can answer (<see cref="Quests.Answers"/>). Where and how they are asked is the game's: when they talk, or by a note on a board.
    /// </summary>
    public Func<Quest, string>? Offers { get; init; }

    /// <summary>The parts that it needs from then on (<see cref="QuestPart"/>). One that it has already stays as it is. If nobody fits, that is a loss.</summary>
    public IReadOnlyList<string> Holds { get; init; } = [];

    /// <summary>The parts that it doesn't need any longer. They are given back at once, and can't be lost any more.</summary>
    public IReadOnlyList<string> Lets { get; init; } = [];

    /// <summary>
    /// Who takes up the asking from now on, in the place of whoever did, by the name that the record of what people know has for them. What
    /// the player has said to it stands, which it doesn't when somebody asks anew (<see cref="Offers"/>). Whoever takes somebody's place with this step is there
    /// already (<see cref="Quest.this"/>).
    /// </summary>
    public Func<Quest, string>? TakenUpBy { get; init; }

    /// <summary>The end that the quest comes to with this, or null when it goes on. Nothing is waited for any more then, no limit runs, and all that it held is given back before <see cref="Then"/>.</summary>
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
    /// Whether it stays open after coming about so it can fire again on subsequent looks or events, until closed by <see cref="QuestStep.Closes"/>
    /// or the quest ends.
    /// </summary>
    public bool Repeats { get; init; }

    /// <summary>
    /// Edge-triggered repeating wait: fires once when <see cref="IsSo"/> is true while armed, stays open disarmed until <see cref="IsSo"/> becomes
    /// false again to re-arm, and then fires again the next time <see cref="IsSo"/> turns true.
    /// </summary>
    public bool Retriggers { get; init; }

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

/// <summary>Which clock a <see cref="Limit"/> counts by.</summary>
public enum LimitCounts
{
    /// <summary>World time (in the game's unit, such as hours). Moves with sleep and travel as well as play.</summary>
    Hours,

    /// <summary>Play time, in seconds of active play. Sleep and fast travel do not advance it.</summary>
    PlaySeconds,
}

/// <summary>A moment by the game's clock (or play time) at which it is too late. It is due, and comes at that very moment whatever the player does.</summary>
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

    /// <summary>Which clock this limit counts by. Defaults to <see cref="LimitCounts.Hours"/>.</summary>
    public LimitCounts Counts { get; init; } = LimitCounts.Hours;
}

/// <summary>What the game writes of a quest, by hand or in a loop over its own data. A <see cref="Quest"/> is one of them under way.</summary>
/// <param name="Name">The game's word for it, once among all kinds. It stands in saves.</param>
/// <param name="Ends">Every end it can come to, by name.</param>
/// <param name="Waits">What is waited for, in the order in which it is asked.</param>
public sealed record QuestKind(string Name, IReadOnlyList<string> Ends, IReadOnlyList<Wait> Waits)
{
    public IReadOnlyList<Limit> Limits { get; init; } = [];

    /// <summary>Whom and what it needs, in the order in which they are found.</summary>
    public IReadOnlyList<QuestPart> Parts { get; init; } = [];

    /// <summary>The end that it comes to when a part is lost and the game says nothing else. It is one of <see cref="Ends"/> wherever that can be.</summary>
    public string Nothing { get; init; } = "came to nothing";

    internal QuestPart? PartOf(string name)
    {
        foreach (QuestPart part in Parts) if (part.Name == name) return part;
        return null;
    }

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
        List<QuestStep> steps = [.. Waits, .. Limits, .. Parts.SelectMany(static part => part.Losses)];
        foreach (string same in steps.Select(static step => step.Name).Concat(Parts.Select(static part => part.LostForGood)).GroupBy(static name => name).Where(static same => same.Count() > 1).Select(static same => same.Key))
            Fault($"has {steps.Count(step => step.Name == same)} steps called '{same}'");
        foreach (IGrouping<string, QuestPart> same in Parts.GroupBy(static part => part.Name).Where(static same => same.Count() > 1)) Fault($"has {same.Count()} parts called '{same.Key}'");
        foreach (QuestStep step in steps)
        {
            foreach (string opens in step.Opens) if (WaitOf(opens) is null) Fault($"has no wait '{opens}' for '{step.Name}' to open");
            foreach (string starts in step.Starts) if (LimitOf(starts) is null) Fault($"has no limit '{starts}' for '{step.Name}' to start");
            foreach (string closes in step.Closes) if (WaitOf(closes) is null) Fault($"has no wait '{closes}' for '{step.Name}' to close");
            foreach (string stops in step.Stops) if (LimitOf(stops) is null) Fault($"has no limit '{stops}' for '{step.Name}' to stop");
            foreach (string holds in step.Holds.Concat(step.Lets)) if (PartOf(holds) is null) Fault($"has no part '{holds}' for '{step.Name}' to hold or to let go");
            if (step.Ends is string end && !Ends.Contains(end)) Fault($"comes to '{end}' with '{step.Name}', and that isn't among its ends");
            if (step.Ends is not null && step.Opens.Count + step.Starts.Count + step.Closes.Count + step.Stops.Count + step.Holds.Count > 0) Fault($"is over with '{step.Name}', and nothing that this opens or starts can come");
            if (step is QuestLoss { Another: not null, Ends: not null }) Fault($"is over with '{step.Name}', and nobody takes the place of what is lost then");
            if (step.Offers is not null && step.TakenUpBy is not null) Fault($"has somebody ask anew and somebody else take it up, both with '{step.Name}'");
        }

        // Whatever a step that can come leads to can come too, unless the quest is over with it.
        HashSet<QuestStep> comes = [.. Waits.Where(static wait => wait.AtFirst)];
        HashSet<QuestPart> held = [], asked = [], again = [];
        HashSet<string> let = [];
        Queue<QuestStep> left = new(comes);
        foreach (QuestPart part in Parts) if (part.AtFirst) Hold(part);
        while (left.TryDequeue(out QuestStep? step))
        {
            if (step.Ends is not null) continue;
            foreach (string opens in step.Opens) if (WaitOf(opens) is Wait wait && comes.Add(wait)) left.Enqueue(wait);
            foreach (string starts in step.Starts) if (LimitOf(starts) is Limit limit && comes.Add(limit)) left.Enqueue(limit);
            foreach (string holds in step.Holds) if (PartOf(holds) is QuestPart part)
            {
                Hold(part);
                asked.Add(part);
            }
            // What the quest has let go of may be with somebody else when it is needed again.
            let.UnionWith(step.Lets);
            foreach (QuestPart part in asked) if (let.Contains(part.Name) && again.Add(part)) MayBeLost(part);
        }
        foreach (Wait wait in Waits)
        {
            if (!comes.Contains(wait)) Fault($"never waits for '{wait.Name}', because nothing opens it");
            foreach (string on in wait.On) if (!told.Contains(on)) Fault($"asks for '{wait.Name}' once '{on}' is told, and nobody tells that");
        }
        foreach (Limit limit in Limits)
        {
            if (!comes.Contains(limit)) Fault($"has a limit '{limit.Name}' that nothing starts");
            if (limit is { Then: null, Ends: null, Opens.Count: 0, Starts.Count: 0, Closes.Count: 0, Stops.Count: 0, Holds.Count: 0, Lets.Count: 0, Offers: null, TakenUpBy: null }) Fault($"has a limit '{limit.Name}' from which nothing follows");
        }
        bool toNothing = false;
        foreach (QuestPart part in Parts)
        {
            if (!held.Contains(part)) Fault($"never needs '{part.Name}', because nothing holds it");
            foreach (string on in part.On) if (!told.Contains(on)) Fault($"asks whether '{part.Name}' is lost once '{on}' is told, and nobody tells that");
            if (!CanBeLost(part))
            {
                if (part.Losses.Count > 0) Fault($"says what comes of it when '{part.Name}' is lost, and that can't be");
                continue;
            }
            int always = part.Losses.TakeWhile(static loss => loss.IsSo is not null || loss.Another is not null).Count();
            if (always < part.Losses.Count - 1) Fault($"never comes to '{part.Losses[always + 1].Name}', because '{part.Losses[always].Name}' holds before it");
            if (always < part.Losses.Count) continue;
            toNothing |= held.Contains(part);
            if (!Ends.Contains(Nothing)) Fault($"comes to '{Nothing}' when '{part.Name}' is lost, and that isn't among its ends");
        }
        foreach (string end in Ends) if (!comes.Any(step => step.Ends == end) && !(toNothing && end == Nothing)) Fault($"can't come to '{end}', because nothing leads there");
        if (!toNothing && !comes.Any(static step => step.Ends is not null)) Fault("has no way to an end");

        void Hold(QuestPart part)
        {
            if (held.Add(part)) MayBeLost(part);
        }
        void MayBeLost(QuestPart part)
        {
            if (!CanBeLost(part)) return;
            foreach (QuestLoss loss in part.Losses) if (comes.Add(loss)) left.Enqueue(loss);
        }
        // Whoever is only needed later, or needed again, may not be found then.
        bool CanBeLost(QuestPart part) => part.IsLost is not null || !part.MayLack && (!part.AtFirst || again.Contains(part));
        void Fault(string what) => faults.Add($"'{Name}' {what}.");
    }
}
