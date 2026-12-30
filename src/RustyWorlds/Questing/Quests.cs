namespace RustyWorlds.Questing;

/// <summary>
/// All quests of a game, and the one place where they go on. They have two lines on the clock's list, however many there are:
/// <code>
/// new Due("what quests wait for", () => quests.NextAt, quests.SettleAt),
/// new LooksAgain("quests", quests.Look),
/// </code>
/// So they come out the same watched, slept through and cut into pieces. Where several things have the same moment, the game's list says
/// what comes first, and among quests it is the one that was taken first.
/// <para><b>One thing comes about at a time.</b> After each the clock lets happen whatever is due at that moment and then asks again, so
/// something else may come in between two steps of one quest.</para>
/// </summary>
public sealed class Quests
{
    /// <summary>More than this in one quest at one moment means that it goes round for ever.</summary>
    private const int MostAtOnce = 1000;

    private readonly Dictionary<string, QuestKind> kinds = [];
    private readonly Action<string> warn;
    private readonly IQuestRules? rules;
    private readonly List<Quest> all = [], open = [];

    // Those that no kind there is fits, as they were saved.
    private readonly List<QuestState> unread = [];

    // Those that are still under way, by each name that one of their kind's waits goes by.
    private readonly Dictionary<string, List<Quest>> hear = [];

    // How many under way have a wait that is asked at every look.
    private int always;
    private long taken;
    private bool asks, moved, busy;

    // Whose step is under way.
    private Quest? doing;
    private double? next;

    /// <param name="kinds">Every kind there is.</param>
    /// <param name="warn">Is told in a sentence when a quest has broken or can't be read. The game goes on without it.</param>
    /// <param name="rules">What the game decides about quests that somebody asks for, or null in a game where nobody does.</param>
    public Quests(IEnumerable<QuestKind> kinds, Action<string> warn, IQuestRules? rules = null)
    {
        this.rules = rules;
        ArgumentNullException.ThrowIfNull(kinds);
        this.warn = warn ?? throw new ArgumentNullException(nameof(warn));
        foreach (QuestKind kind in kinds)
            if (!this.kinds.TryAdd(kind.Name, kind)) throw new ArgumentException($"There are two kinds of quest called '{kind.Name}'.", nameof(kinds));
    }

    /// <summary>All there have been, in the order in which they were taken, with those that are over.</summary>
    public IReadOnlyList<Quest> All => all;

    /// <summary>The next moment at which a limit is past, or null while none runs.</summary>
    public double? NextAt
    {
        get
        {
            if (!moved) return next;
            (next, moved) = (null, false);
            foreach (Quest quest in open) foreach (Quest.Runs runs in quest.Running) if (!(next <= runs.Until)) next = runs.Until;
            return next;
        }
    }

    /// <summary>The one of this name, or null.</summary>
    public Quest? Of(string name) => all.Find(quest => quest.Name == name);

    /// <summary>One of this kind begins. What it waits for from the start is asked at the next look.</summary>
    /// <param name="kind">Which, by its name.</param>
    /// <param name="at">The time now.</param>
    public Quest Take(string kind, double at)
    {
        if (!kinds.TryGetValue(kind, out QuestKind? its)) throw new ArgumentException($"There is no kind of quest called '{kind}'.", nameof(kind));
        Quest quest = new($"{kind}, {++taken}", its, at) { Rules = rules };
        // One that is taken in a step of another belongs to its round, or two that take each other would never end.
        if (doing is not null) (quest.RoundAt, quest.Rounds) = (doing.RoundAt, doing.Rounds);
        foreach (Wait wait in its.Waits) if (wait.AtFirst) quest.Waiting.Add(new(wait, at));
        all.Add(quest);
        Begin(quest);
        asks = true;
        return quest;
    }

    /// <summary>
    /// Something has happened that somebody may wait for. Whoever goes by this name is asked at the next look, and nobody else. The clock
    /// looks by itself after whatever is due. For what happens otherwise the game has it look (<see cref="Time.Clock.Look"/>).
    /// </summary>
    /// <param name="what">What has happened, by the game's name for it.</param>
    /// <param name="thing">With what, by the game's name for that. Whoever waits for something about another thing isn't asked (<see cref="Wait.Of"/>). Null when it can be about any.</param>
    public void Tell(string what, string? thing = null)
    {
        if (!hear.TryGetValue(what, out List<Quest>? those)) return;
        // From the last on, because one that breaks is taken out.
        for (int i = those.Count - 1; i >= 0; i--)
        {
            Quest quest = those[i];
            foreach (Quest.Open waits in quest.Waiting)
            {
                if (!Goes(waits.Wait.On, what) || thing is not null && !IsOf(quest, waits.Wait, thing)) continue;
                asks = waits.Asks = true;
            }
        }
    }

    private bool IsOf(Quest quest, Wait wait, string thing)
    {
        if (wait.Of is null) return true;
        if (quest.Fault is not null) return false;
        bool before = busy;
        busy = true;
        try
        {
            return wait.Of(quest) is not string its || its == thing;
        }
        catch (Exception broke)
        {
            Break(quest, $"what '{wait.Name}' is about couldn't be told: {broke.Message}");
            return false;
        }
        finally
        {
            busy = before;
        }
    }

    /// <summary>Asks what there is to ask, in order, until one thing has come about. Whether one has: then it is to be asked again.</summary>
    /// <param name="at">The moment.</param>
    public bool Look(double at)
    {
        // Whoever is in the middle of a step is asked again after it.
        if (busy || !asks && always == 0) return false;
        for (int i = 0; i < open.Count; i++)
        {
            Quest quest = open[i];
            for (int j = 0; j < quest.Waiting.Count; j++)
            {
                Quest.Open waits = quest.Waiting[j];
                if (!waits.Asks && waits.Wait.On.Count > 0) continue;
                waits.Asks = false;
                if (!IsSo(quest, waits.Wait))
                {
                    if (quest.Fault is null) continue;
                    // The one after it has its place now.
                    i--;
                    break;
                }
                Come(quest, waits.Wait, at);
                return true;
            }
        }
        asks = false;
        return false;
    }

    /// <summary>One limit is past, at this moment, which is <see cref="NextAt"/>. Of several with the same moment it is that of the quest that was taken first.</summary>
    public void SettleAt(double at)
    {
        if (NextAt is not double its || its > at) return;
        foreach (Quest quest in open)
            foreach (Quest.Runs runs in quest.Running)
            {
                if (runs.Until != its) continue;
                Come(quest, runs.Limit, its);
                return;
            }
    }

    /// <summary>
    /// The player says to whoever asked what they will do. After yes they can only give it back, after no they can still change their mind, and
    /// so they can after giving it back, for as long as the quest goes on. What follows from it is in the kind: a wait can ask for
    /// <see cref="Quest.Answer"/>. Have the clock look after it (<see cref="Time.Clock.Look"/>).
    /// </summary>
    /// <returns>Null, or in a sentence why they can't say that, and then nothing has changed.</returns>
    public string? Answers(Quest quest, QuestAnswer answer, double at)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (answer == QuestAnswer.None || !Enum.IsDefined(answer)) throw new ArgumentOutOfRangeException(nameof(answer), answer, "That is no answer.");
        if (!quest.IsOpen) return "That is over.";
        if (quest.Asker is null) return "Nobody has asked you.";
        if (answer == quest.Answer) return "You have said so already.";
        if (answer == QuestAnswer.GivenBack && quest.Answer != QuestAnswer.Yes) return "You haven't said that you would.";
        if (answer is QuestAnswer.No or QuestAnswer.Later && quest.Answer is QuestAnswer.Yes) return "You have said yes. You can only give it back.";
        (quest.Answer, quest.AnsweredAt) = (answer, at);
        foreach (Quest.Open waits in quest.Waiting) waits.Asks = true;
        asks = true;
        return null;
    }

    /// <summary>
    /// For a developer: has something come about in a quest as if it were so, or a limit be past now. Then have the clock look
    /// (<see cref="Time.Clock.Look"/>), for whatever follows from it.
    /// </summary>
    /// <returns>Null, or in a sentence why it can't, and then nothing has changed.</returns>
    public string? Make(string name, string step, double at)
    {
        if (Of(name) is not Quest quest) return $"There is no quest called '{name}'.";
        if (quest.Fault is not null) return $"'{name}' has broken: {quest.Fault}";
        if (quest.End is not null) return $"'{name}' is over: {quest.End}.";
        foreach (Quest.Runs runs in quest.Running)
        {
            if (runs.Limit.Name != step) continue;
            Come(quest, runs.Limit, at);
            return quest.Fault;
        }
        if (quest.WaitsFor(step) is not Quest.Open waits)
            return $"'{name}' doesn't wait for '{step}' now, but for: {string.Join(", ", quest.Waiting.Select(static one => one.Wait.Name).Concat(quest.Running.Select(static one => one.Limit.Name)))}.";
        if (waits.Wait.Brings?.Invoke(quest) is string why) return why;
        Come(quest, waits.Wait, at);
        return quest.Fault;
    }

    /// <summary>
    /// For a developer: where one stands, a line for each thing. What it waits for and since when, what it takes, what has to be told for
    /// it to be asked again, its limits with their reason, what has come about already, and how it ended or broke.
    /// </summary>
    /// <param name="quest">Which.</param>
    /// <param name="when">How the game says a time.</param>
    public static IEnumerable<string> Why(Quest quest, Func<double, string> when)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(when);
        yield return $"{quest.Name}: {(quest.End is string end ? $"over since {when(quest.EndedAt!.Value)}: {end}" : "under way")}, taken {when(quest.Began)}";
        if (quest.Fault is string fault) yield return $"  broken: {fault}";
        if (quest.Asker is string asker)
        {
            string said = quest.Answer switch
            {
                QuestAnswer.None => "no answer yet",
                QuestAnswer.Later => "the player will say later",
                QuestAnswer.Yes => "the player said yes",
                QuestAnswer.No => "the player said no",
                _ => "the player gave it back",
            };
            yield return $"  asked for by {asker} {when(quest.AskedAt!.Value)}, {said}{(quest.AnsweredAt is double answered ? $" {when(answered)}" : "")}{(quest.IsKnown ? ". They know that it is done" : "")}";
        }
        foreach (Quest.Open waits in quest.Waiting)
        {
            yield return $"  waits for '{waits.Wait.Name}' since {when(waits.Since)}{(waits.Wait.Needs.Length > 0 ? $": {waits.Wait.Needs}" : "")}";
            yield return $"    asked {(waits.Wait.On.Count == 0 ? "at every look" : $"when told of: {string.Join(", ", waits.Wait.On)}{(waits.Asks ? ", and so at the next look" : "")}")}";
        }
        foreach (Quest.Runs runs in quest.Running) yield return $"  '{runs.Limit.Name}' comes {when(runs.Until)}, and runs since {when(runs.Since)}: {runs.Limit.Why}";
        foreach (QuestCame came in quest.Before) yield return $"  '{came.Name}' came about {when(came.At)}";
    }

    /// <summary>All of it, for a save. Not from inside of a step.</summary>
    public QuestsState Read()
    {
        if (busy) throw new InvalidOperationException("A step of a quest is under way. Save when it is done.");
        return new(taken,
        [
            .. all.Select(static quest => new QuestState(quest.Name, quest.Kind.Name, quest.Began)
            {
                Waits = [.. quest.Waiting.Select(static waits => new QuestWaits(waits.Wait.Name, waits.Since, waits.Asks))],
                Limits = [.. quest.Running.Select(static runs => new QuestRuns(runs.Limit.Name, runs.Until, runs.Since))],
                Came = [.. quest.Before],
                End = quest.End,
                EndedAt = quest.EndedAt,
                Fault = quest.Fault,
                Asker = quest.Asker,
                AskedAt = quest.AskedAt,
                Answer = quest.Answer,
                AnsweredAt = quest.AnsweredAt,
            }),
            .. unread,
        ]);
    }

    /// <summary>
    /// Puts them back as they were, and tells nobody anything. One whose kind is gone, or no longer has what the quest waits for, is left
    /// out with a warning. A save goes on having it as it was.
    /// </summary>
    public void Restore(QuestsState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (busy) throw new InvalidOperationException("A step of a quest is under way.");
        all.Clear();
        open.Clear();
        unread.Clear();
        hear.Clear();
        (taken, always, asks, moved) = (saved.Taken, 0, false, true);
        foreach (QuestState state in saved.Quests)
        {
            if (WhyNot(state) is string why)
            {
                unread.Add(state);
                warn($"The quest '{state.Name}' is left out: {why}");
                continue;
            }
            QuestKind kind = kinds[state.Kind];
            Quest quest = new(state.Name, kind, state.Began)
            {
                End = state.End, EndedAt = state.EndedAt, Fault = state.Fault, Rules = rules,
                Asker = state.Asker, AskedAt = state.AskedAt, Answer = state.Answer, AnsweredAt = state.AnsweredAt,
            };
            foreach (QuestWaits waits in state.Waits)
            {
                quest.Waiting.Add(new(kind.WaitOf(waits.Name)!, waits.Since) { Asks = waits.Asks });
                asks |= waits.Asks;
            }
            foreach (QuestRuns runs in state.Limits) quest.Running.Add(new(kind.LimitOf(runs.Name)!, runs.Until, runs.Since));
            quest.Before.AddRange(state.Came);
            all.Add(quest);
            if (quest.IsOpen) Begin(quest);
        }
    }

    private string? WhyNot(QuestState state)
    {
        if (!kinds.TryGetValue(state.Kind, out QuestKind? kind)) return $"there is no kind '{state.Kind}'.";
        foreach (QuestWaits waits in state.Waits) if (kind.WaitOf(waits.Name) is null) return $"'{state.Kind}' has no wait '{waits.Name}'.";
        foreach (QuestRuns runs in state.Limits) if (kind.LimitOf(runs.Name) is null) return $"'{state.Kind}' has no limit '{runs.Name}'.";
        return null;
    }

    private bool IsSo(Quest quest, Wait wait)
    {
        busy = true;
        try
        {
            return wait.IsSo(quest);
        }
        catch (Exception broke)
        {
            Break(quest, $"whether '{wait.Name}' is so couldn't be told: {broke.Message}");
            return false;
        }
        finally
        {
            busy = false;
        }
    }

    /// <summary>A step comes about. All that becomes of the quest is written down first, and then the game does what it has to.</summary>
    private void Come(Quest quest, QuestStep step, double at)
    {
        if (quest.RoundAt != at) (quest.RoundAt, quest.Rounds) = (at, 0);
        if (++quest.Rounds > MostAtOnce)
        {
            Break(quest, $"it goes round for ever at one moment, and has come to '{step.Name}' again.");
            return;
        }
        (busy, doing) = (true, quest);
        try
        {
            // Whatever may break comes before anything is written down.
            List<Quest.Runs> starts = [];
            List<Wait> opens = [];
            foreach (string name in step.Starts)
            {
                Limit limit = quest.Kind.LimitOf(name) ?? throw new InvalidOperationException($"there is no limit '{name}'.");
                double until = limit.Until(quest);
                if (!double.IsFinite(until)) throw new InvalidOperationException($"'{name}' can't be until {until}.");
                // One that is past already is due now, and not at a moment that has gone by.
                starts.Add(new(limit, Math.Max(until, at), at));
            }
            string? asker = step.Offers?.Invoke(quest);
            if (step.Offers is not null && string.IsNullOrWhiteSpace(asker)) throw new InvalidOperationException("there is nobody to ask for it.");
            foreach (string name in step.Opens) opens.Add(quest.Kind.WaitOf(name) ?? throw new InvalidOperationException($"there is no wait '{name}'."));

            quest.Waiting.RemoveAll(waits => waits.Wait == step);
            quest.Running.RemoveAll(runs => runs.Limit == step);
            quest.Before.RemoveAll(came => came.Name == step.Name);
            quest.Before.Add(new(step.Name, at));
            foreach (Quest.Runs its in starts)
            {
                quest.Running.RemoveAll(runs => runs.Limit == its.Limit);
                quest.Running.Add(its);
            }
            foreach (Wait wait in opens) if (quest.WaitsFor(wait.Name) is null) quest.Waiting.Add(new(wait, at));
            // They are asked in the order in which the kind has them, whenever they were opened.
            if (opens.Count > 0) quest.Waiting.Sort((one, other) => Place(quest, one).CompareTo(Place(quest, other)));
            // What has come about may be what another of them waits for.
            foreach (Quest.Open waits in quest.Waiting) waits.Asks = true;
            (asks, moved) = (true, true);
            // Whoever is asked anew can answer anew.
            if (asker is not null) (quest.Asker, quest.AskedAt, quest.Answer, quest.AnsweredAt) = (asker, at, QuestAnswer.None, null);
            if (step.Ends is string end)
            {
                (quest.End, quest.EndedAt) = (end, at);
                quest.Waiting.Clear();
                quest.Running.Clear();
                Leave(quest);
            }
            step.Then?.Invoke(quest);
        }
        catch (Exception broke)
        {
            Break(quest, $"'{step.Name}' couldn't be done: {broke.Message}");
        }
        finally
        {
            (busy, doing) = (false, null);
        }
    }

    private static int Place(Quest quest, Quest.Open waits)
    {
        for (int i = 0; i < quest.Kind.Waits.Count; i++) if (quest.Kind.Waits[i] == waits.Wait) return i;
        return -1;
    }

    private void Break(Quest quest, string why)
    {
        quest.Fault = why;
        Leave(quest);
        warn($"The quest '{quest.Name}' has broken and stands still: {why}");
    }

    private void Begin(Quest quest)
    {
        open.Add(quest);
        moved = true;
        foreach (Wait wait in quest.Kind.Waits)
        {
            foreach (string on in wait.On)
            {
                if (!hear.TryGetValue(on, out List<Quest>? those)) hear.Add(on, those = []);
                if (those.Count == 0 || those[^1] != quest) those.Add(quest);
            }
        }
        if (Always(quest)) always++;
    }

    private void Leave(Quest quest)
    {
        if (!open.Remove(quest)) return;
        moved = true;
        foreach (Wait wait in quest.Kind.Waits) foreach (string on in wait.On) hear[on].Remove(quest);
        if (Always(quest)) always--;
    }

    private static bool Always(Quest quest)
    {
        foreach (Wait wait in quest.Kind.Waits) if (wait.On.Count == 0) return true;
        return false;
    }

    private static bool Goes(IReadOnlyList<string> on, string what)
    {
        for (int i = 0; i < on.Count; i++) if (on[i] == what) return true;
        return false;
    }
}
