namespace RustyWorlds.Questing;

/// <summary>
/// Somebody, somewhere or something that a quest needs: who asks, whom the letter is for, the letter itself.
/// <para>It is found among what there is, and not made for the quest. From then on the quest holds it, until the quest is over, a step lets go
/// of it, or it is lost. However that comes, <see cref="GivesBack"/> is called for it once.</para>
/// </summary>
public sealed record QuestPart
{
    /// <param name="name">The game's word for it, once in a kind. It stands in saves.</param>
    /// <param name="fits">Whoever or whatever would do, by the game's names, the best first. It is asked when the quest begins to need it, and changes nothing.</param>
    /// <param name="givesBack">What the game does with it afterwards, or null when it simply goes on as it is (<see cref="GivesBack"/>).</param>
    public QuestPart(string name, Func<Quest, IEnumerable<string>> fits, Func<Quest, string, string?>? givesBack)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(fits);
        (Name, Fits, GivesBack) = (name, fits, givesBack);
    }

    public string Name { get; init; }

    /// <summary>
    /// Whoever or whatever would do, the best first. The quest takes the first that no other has for itself. It can go by the parts before
    /// it in the kind, which are there already (<see cref="Quest.this"/>).
    /// </summary>
    public Func<Quest, IEnumerable<string>> Fits { get; init; }

    /// <summary>
    /// What the game does as the quest lets go of it: somebody goes home, a claim on a house ends, nobody asks any longer what became of a
    /// letter. It comes once for whatever was held, also for somebody who is dead or something that is gone, so it has to look. It says null, or in a
    /// sentence why it can't be done just now, because its place isn't loaded or a door is blocked. Then nothing has been done, it is still
    /// held, and it is tried again at every look. The quest is over all the same.
    /// </summary>
    public Func<Quest, string, string?>? GivesBack { get; init; }

    /// <summary>Whether the quest needs it from the start, or only once a step says so (<see cref="QuestStep.Holds"/>).</summary>
    public bool AtFirst { get; init; } = true;

    /// <summary>Whether others may have it too: somebody who only has to be there to talk. A quest has everything else for itself.</summary>
    public bool Shared { get; init; }

    /// <summary>Whether the quest goes without it when nobody fits. That isn't a loss.</summary>
    public bool MayLack { get; init; }

    /// <summary>What the game does once the quest holds it: it has somebody wait at the mill, or follows the letter.</summary>
    public Action<Quest, string>? Then { get; init; }

    /// <summary>Whether it is lost by now: dead, burnt, gone for good. It is asked often, and changes nothing. Null for what can't be lost.</summary>
    public Func<Quest, string, bool>? IsLost { get; init; }

    /// <summary>
    /// What has to have been told for that to be worth asking again (<see cref="Quests.Tell"/>). What is told of another thing than this one doesn't
    /// count. Empty when it is asked at every look.
    /// </summary>
    public IReadOnlyList<string> On { get; init; } = [];

    /// <summary>
    /// What becomes of the quest when it is lost. The first of these that holds comes about. If none does, the quest has come to nothing
    /// (<see cref="QuestKind.Nothing"/>).
    /// </summary>
    public IReadOnlyList<QuestLoss> Losses { get; init; } = [];

    /// <summary>For a developer who wants to see that (<see cref="Quests.Make"/>): has it be lost in the world, or says in a sentence why it can't and does nothing.</summary>
    public Func<Quest, string, string?>? Loses { get; init; }

    /// <summary>What stands among the steps that have come about when it is lost and nothing here holds.</summary>
    internal string LostForGood => $"{Name}: lost";
}

/// <summary>
/// One thing that can become of a quest when something it needs is lost. Another takes its place (<see cref="Another"/>), or it goes on some
/// other way (<see cref="QuestStep.Opens"/>), or it is over (<see cref="QuestStep.Ends"/>).
/// </summary>
public sealed record QuestLoss : QuestStep
{
    /// <param name="name">The game's word for it, once in a kind.</param>
    /// <param name="isSo">Whether it holds, or null when it always does.</param>
    /// <param name="then">What the game does then. The quest has the other one already.</param>
    public QuestLoss(string name, Func<Quest, bool>? isSo = null, Action<Quest>? then = null) : base(name) => (IsSo, Then) = (isSo, then);

    /// <summary>Whether it holds. It changes nothing.</summary>
    public Func<Quest, bool>? IsSo { get; init; }

    /// <summary>Whoever or whatever would do instead, the best first. If there is nobody, this doesn't hold, and the next one is asked. Not for one with which the quest is over.</summary>
    public Func<Quest, IEnumerable<string>>? Another { get; init; }
}

/// <summary>Something that a quest has needed: who or what, and since when.</summary>
/// <param name="Part">Which part, by its name in the kind.</param>
/// <param name="What">Who or what it is, by the game's name, or null when nobody was found.</param>
/// <param name="Since">Since when.</param>
public sealed record QuestHolds(string Part, string? What, double Since)
{
    /// <summary>When it was given back, or null while it hasn't been.</summary>
    public double? GivenBack { get; init; }

    /// <summary>Why that couldn't be done yet, for something that the quest has let go of.</summary>
    public string? StillToDo { get; init; }

    /// <summary>Whether something has been told that it hasn't been asked about yet.</summary>
    public bool Asks { get; init; }
}
