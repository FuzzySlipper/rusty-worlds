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
/// <para><b>A quest is asked first what it has lost, and only then what it waits for.</b> So a wait can count on everybody it needs.</para>
/// </summary>
public sealed class Quests
{
    /// <summary>More than this in one quest at one moment means that it goes round for ever.</summary>
    private const int MostAtOnce = 1000;

    private readonly Dictionary<string, QuestKind> kinds = [];
    private readonly Action<string> warn;
    private readonly IQuestRules? rules;
    // The last are those that have something to give back that couldn't be given back yet.
    private readonly List<Quest> all = [], open = [], owing = [];

    // Those that no kind there is fits, as they were saved.
    private readonly List<QuestState> unread = [];

    // Those that are still under way, by each name that one of their kind's waits goes by.
    private readonly Dictionary<string, List<Quest>> hear = [];

    // How many under way have a wait that is asked at every look.
    private int always;
    private long taken;
    private bool asks, moved, busy, checking;

    // Whose step is under way.
    private Quest? doing;
    private double? next, nextPlay;

    // The last moments that anybody has said, for what breaks where nobody says one and for play-time limits.
    private double latest, latestPlay;

    internal bool Checking => checking;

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

    /// <summary>The next moment of world time at which an <see cref="LimitCounts.Hours"/> limit is past, or null while none runs.</summary>
    public double? NextAt
    {
        get
        {
            if (moved) RefreshNext();
            return next;
        }
    }

    /// <summary>The next moment of play time (in seconds) at which a <see cref="LimitCounts.PlaySeconds"/> limit is past, or null while none runs.</summary>
    public double? NextPlayAt
    {
        get
        {
            if (moved) RefreshNext();
            return nextPlay;
        }
    }

    private void RefreshNext()
    {
        (next, nextPlay, moved) = (null, null, false);
        foreach (Quest quest in open)
        {
            if (quest.IsHeld) continue;
            foreach (Quest.Runs runs in quest.Running)
            {
                if (runs.Limit.Counts == LimitCounts.PlaySeconds)
                {
                    if (!(nextPlay <= runs.Until)) nextPlay = runs.Until;
                }
                else
                {
                    if (!(next <= runs.Until)) next = runs.Until;
                }
            }
        }
    }

    /// <summary>The one of this name, or null.</summary>
    public Quest? Of(string name) => all.Find(quest => quest.Name == name);

    /// <summary>One of this kind begins. What it waits for from the start is asked at the next look.</summary>
    /// <param name="kind">Which, by its name.</param>
    /// <param name="at">The time now.</param>
    /// <exception cref="InvalidOperationException">Nobody fits for something that it needs. Where that can be, ask with <see cref="TryTake"/>.</exception>
    public Quest Take(string kind, double at) => TryTake(kind, at, out string? lacks) ?? throw new InvalidOperationException($"'{kind}' can't begin: there is nobody and nothing for '{lacks}'.");

    /// <summary>One of this kind begins, if there is somebody or something free for every part that it needs from the start.</summary>
    /// <param name="kind">Which, by its name.</param>
    /// <param name="at">The time now.</param>
    /// <param name="lacks">The first part for which there is nobody, or null.</param>
    /// <returns>The quest, or null, and then nothing has changed.</returns>
    public Quest? TryTake(string kind, double at, out string? lacks)
    {
        if (!kinds.TryGetValue(kind, out QuestKind? its)) throw new ArgumentException($"There is no kind of quest called '{kind}'.", nameof(kind));
        latest = at;
        Quest quest = new($"{kind}, {taken + 1}", its, at) { Rules = rules, Owner = this };
        lacks = null;
        foreach (QuestPart part in its.Parts)
        {
            if (!part.AtFirst) continue;
            string? found = Find(quest, part, part.Fits, null);
            if (found is null && !part.MayLack)
            {
                lacks = part.Name;
                return null;
            }
            quest.Needs.Add(new(part, found, at));
        }
        taken++;
        // One that is taken in a step of another belongs to its round, or two that take each other would never end.
        if (doing is not null) (quest.RoundAt, quest.RoundPlayAt, quest.Rounds) = (doing.RoundAt, doing.RoundPlayAt, doing.Rounds);
        foreach (Wait wait in its.Waits) if (wait.AtFirst) quest.Waiting.Add(new(wait, at));
        all.Add(quest);
        Begin(quest);
        asks = true;
        bool before = busy;
        busy = true;
        try
        {
            foreach (Quest.Held held in quest.Needs.ToArray()) if (held.What is string what) held.Part.Then?.Invoke(quest, what);
        }
        catch (Exception broke)
        {
            Break(quest, $"what it needs couldn't be held: {broke.Message}");
        }
        finally
        {
            busy = before;
        }
        return quest;
    }

    /// <summary>
    /// Which quest has somebody or something for itself, by the game's name, or null when none does. One that is over has it still as long as it
    /// couldn't be given back.
    /// </summary>
    public Quest? NeededBy(string what)
    {
        foreach (Quest quest in open) if (Has(quest, what)) return quest;
        foreach (Quest quest in owing) if (Has(quest, what)) return quest;
        return null;
    }

    private static bool Has(Quest quest, string what)
    {
        foreach (Quest.Held held in quest.Needs) if (held is { GivenBack: null, Part.Shared: false } && held.What == what) return true;
        return false;
    }

    /// <summary>The first of those who fit that isn't anybody else's.</summary>
    private string? Find(Quest quest, QuestPart part, Func<Quest, IEnumerable<string>> fits, string? not)
    {
        foreach (string what in fits(quest)) if (what != not && (part.Shared || NeededBy(what) is null && !Has(quest, what))) return what;
        return null;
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
            foreach (Quest.Held held in quest.Needs)
                if (!held.IsLet && Goes(held.Part.On, what) && (thing is null || thing == held.What)) asks = held.Asks = true;
        }
    }

    private bool IsOf(Quest quest, Wait wait, string thing)
    {
        if (wait.Of is null) return true;
        if (quest.Fault is not null) return false;
        bool before = busy, wasChecking = checking;
        (busy, checking) = (true, true);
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
            (busy, checking) = (before, wasChecking);
        }
    }

    /// <summary>Asks what there is to ask, in order, until one thing has come about. Whether one has: then it is to be asked again.</summary>
    /// <param name="at">The moment.</param>
    public bool Look(double at)
    {
        // Whoever is in the middle of a step is asked again after it.
        if (busy) return false;
        latest = at;
        for (int i = owing.Count - 1; i >= 0; i--) GiveBack(owing[i], at);
        if (!asks && always == 0) return false;
        for (int i = 0; i < open.Count; i++)
        {
            Quest quest = open[i];
            if (quest.IsHeld) continue;
            if (Loses(quest, at)) return true;
            if (quest.Fault is not null)
            {
                i--;
                continue;
            }
            for (int j = 0; j < quest.Waiting.Count; j++)
            {
                Quest.Open waits = quest.Waiting[j];
                if (!waits.Asks && waits.Wait.On.Count > 0) continue;
                waits.Asks = false;
                bool isSo = IsSo(quest, waits.Wait);
                if (quest.Fault is not null)
                {
                    // The one after it has its place now.
                    i--;
                    break;
                }
                if (waits.Wait.Retriggers)
                {
                    if (!isSo)
                    {
                        waits.Armed = true;
                        continue;
                    }
                    if (!waits.Armed) continue;
                }
                else if (!isSo)
                {
                    continue;
                }
                Come(quest, waits.Wait, at);
                return true;
            }
        }
        asks = false;
        return false;
    }

    /// <summary>One <see cref="LimitCounts.Hours"/> limit is past, at this moment, which is <see cref="NextAt"/>. Of several with the same moment it is that of the quest that was taken first.</summary>
    public void SettleAt(double at)
    {
        if (NextAt is not double its || its > at) return;
        latest = at;
        foreach (Quest quest in open)
        {
            if (quest.IsHeld) continue;
            foreach (Quest.Runs runs in quest.Running)
            {
                if (runs.Limit.Counts != LimitCounts.Hours || runs.Until != its) continue;
                Come(quest, runs.Limit, its);
                return;
            }
        }
    }

    /// <summary>
    /// One <see cref="LimitCounts.PlaySeconds"/> limit is past, at this play time, which is <see cref="NextPlayAt"/>. Of several with the same moment
    /// it is that of the quest that was taken first.
    /// </summary>
    public void SettlePlayAt(double playSeconds) => SettlePlayAt(playSeconds, latest);

    /// <summary>
    /// One <see cref="LimitCounts.PlaySeconds"/> limit is past, at this play time, recording <paramref name="at"/> as the world time
    /// at which the step came about.
    /// </summary>
    public void SettlePlayAt(double playSeconds, double at)
    {
        latest = at;
        latestPlay = playSeconds;
        if (NextPlayAt is not double its || its > playSeconds) return;
        foreach (Quest quest in open)
        {
            if (quest.IsHeld) continue;
            foreach (Quest.Runs runs in quest.Running)
            {
                if (runs.Limit.Counts != LimitCounts.PlaySeconds || runs.Until != its) continue;
                Come(quest, runs.Limit, at, playAt: its);
                return;
            }
        }
    }

    /// <summary>
    /// Holds back a single quest (for example while a prompt waits for the player). Its waits, losses and limits pause while other quests continue.
    /// Calling <see cref="Release"/> later shifts its running limits forward by the held duration.
    /// </summary>
    public void Hold(Quest quest, string reason, double at, double? playAt = null)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (quest.Owner != this) throw new ArgumentException($"'{quest.Name}' does not belong to these quests.", nameof(quest));
        if (!quest.IsOpen) throw new InvalidOperationException($"'{quest.Name}' is over or broken and can't be held.");
        if (quest.IsHeld) throw new InvalidOperationException($"'{quest.Name}' is already held by '{quest.HeldBy}'.");
        if (!double.IsFinite(at)) throw new ArgumentOutOfRangeException(nameof(at));
        if (playAt is double play && !double.IsFinite(play)) throw new ArgumentOutOfRangeException(nameof(playAt));
        latest = at;
        if (playAt is double p) latestPlay = p;
        quest.HeldBy = reason;
        quest.HeldAt = at;
        quest.HeldPlayAt = playAt ?? latestPlay;
        moved = true;
    }

    /// <summary>
    /// Releases a quest previously held with <see cref="Hold"/>, shifting all of its running <see cref="LimitCounts.Hours"/> and
    /// <see cref="LimitCounts.PlaySeconds"/> limits forward by the duration it was held and scheduling its open waits to be checked at the next look.
    /// </summary>
    public void Release(Quest quest, double at, double? playAt = null)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (quest.Owner != this) throw new ArgumentException($"'{quest.Name}' does not belong to these quests.", nameof(quest));
        if (!double.IsFinite(at)) throw new ArgumentOutOfRangeException(nameof(at));
        if (playAt is double play && !double.IsFinite(play)) throw new ArgumentOutOfRangeException(nameof(playAt));
        if (!quest.IsHeld) return;
        latest = at;
        if (playAt is double p) latestPlay = p;
        double hoursShift = quest.HeldAt is double heldAt ? Math.Max(0, at - heldAt) : 0;
        double playShift = quest.HeldPlayAt is double heldPlayAt ? Math.Max(0, (playAt ?? latestPlay) - heldPlayAt) : 0;
        for (int i = 0; i < quest.Running.Count; i++)
        {
            Quest.Runs runs = quest.Running[i];
            double shift = runs.Limit.Counts == LimitCounts.PlaySeconds ? playShift : hoursShift;
            if (shift > 0) quest.Running[i] = runs with { Until = runs.Until + shift };
        }
        quest.ClearHold();
        foreach (Quest.Open waits in quest.Waiting) waits.Asks = true;
        foreach (Quest.Held held in quest.Needs) held.Asks = !held.IsLet;
        (asks, moved) = (true, true);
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
    /// For a developer: has something come about in a quest as if it were so, a limit be past now, or a part be lost in the world, if the game says how
    /// (<see cref="QuestPart.Loses"/>). Then have the clock look (<see cref="Time.Clock.Look"/>), for whatever follows from it.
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
        {
            if (quest.HeldAs(step) is { What: string what } held)
            {
                if (held.Part.Loses is null) return $"Nothing says how '{step}' could be lost.";
                if (held.Part.Loses(quest, what) is string cant) return cant;
                asks = held.Asks = true;
                return null;
            }
            string lost = string.Join(", ", quest.Needs.Where(static one => one is { IsLet: false, What: not null, Part.Loses: not null }).Select(static one => one.Part.Name));
            return $"'{name}' doesn't wait for '{step}' now, but for: {string.Join(", ", quest.Waiting.Select(static one => one.Wait.Name).Concat(quest.Running.Select(static one => one.Limit.Name)))}.{(lost.Length > 0 ? $" It can lose: {lost}." : "")}";
        }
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
        if (quest.HeldBy is string heldBy) yield return $"  held: {heldBy}{(quest.HeldAt is double heldAt ? $" since {when(heldAt)}" : "")}";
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
            yield return $"  waits for '{waits.Wait.Name}' since {when(waits.Since)}{(waits.Wait.Retriggers && !waits.Armed ? " (waiting to reset)" : "")}{(waits.Wait.Needs.Length > 0 ? $": {waits.Wait.Needs}" : "")}";
            yield return $"    asked {(waits.Wait.On.Count == 0 ? "at every look" : $"when told of: {string.Join(", ", waits.Wait.On)}{(waits.Asks ? ", and so at the next look" : "")}")}";
        }
        foreach (Quest.Runs runs in quest.Running)
            yield return runs.Limit.Counts == LimitCounts.PlaySeconds
                ? $"  '{runs.Limit.Name}' comes at {runs.Until:0.##}s of play, and runs since {runs.Since:0.##}s: {runs.Limit.Why}"
                : $"  '{runs.Limit.Name}' comes {when(runs.Until)}, and runs since {when(runs.Since)}: {runs.Limit.Why}";
        foreach (Quest.Held held in quest.Needs)
            yield return held switch
            {
                { What: null } => $"  has nobody and nothing for '{held.Part.Name}'",
                { IsLet: false } => $"  has '{held.What}' for '{held.Part.Name}' since {when(held.Since)}{(held.Part.Shared ? ", and others may too" : "")}",
                { GivenBack: double back } => $"  had '{held.What}' for '{held.Part.Name}' since {when(held.Since)}, given back {when(back)}",
                _ => $"  had '{held.What}' for '{held.Part.Name}' since {when(held.Since)}, still to be given back: {held.StillToDo}",
            };
        if (quest.Facts.Count > 0)
            foreach (string key in quest.Facts.Keys.OrderBy(static key => key, StringComparer.Ordinal))
                yield return $"  fact '{key}' = {quest.Facts[key]}";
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
                Waits = [.. quest.Waiting.Select(static waits => new QuestWaits(waits.Wait.Name, waits.Since, waits.Asks) { Armed = waits.Armed })],
                Limits = [.. quest.Running.Select(static runs => new QuestRuns(runs.Limit.Name, runs.Until, runs.Since) { Counts = runs.Limit.Counts })],
                Came = [.. quest.Before],
                Parts = [.. quest.Parts],
                Facts = quest.CopyFacts(),
                End = quest.End,
                EndedAt = quest.EndedAt,
                Fault = quest.Fault,
                Asker = quest.Asker,
                AskedAt = quest.AskedAt,
                Answer = quest.Answer,
                AnsweredAt = quest.AnsweredAt,
                HeldBy = quest.HeldBy,
                HeldAt = quest.HeldAt,
                HeldPlayAt = quest.HeldPlayAt,
            }),
            .. unread,
        ]);
    }

    /// <summary>
    /// Puts them back as they were, and tells nobody anything. For one whose kind is gone, or no longer has what the quest waits for or needs, the game is
    /// asked (<see cref="IQuestRules.Changed"/>). If it says nothing, that quest is left out with a warning, and a save goes on having it as it was.
    /// </summary>
    public void Restore(QuestsState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (busy) throw new InvalidOperationException("A step of a quest is under way.");
        all.Clear();
        open.Clear();
        owing.Clear();
        unread.Clear();
        hear.Clear();
        (taken, always, asks, moved, latestPlay) = (saved.Taken, 0, false, true, 0);
        foreach (QuestState its in saved.Quests)
        {
            QuestState state = its;
            if (WhyNot(state) is string first && rules?.Changed(state, first) is QuestState mended) state = mended with { Name = its.Name };
            if (WhyNot(state) is string why)
            {
                unread.Add(its);
                warn($"The quest '{state.Name}' is left out: {why}");
                continue;
            }
            QuestKind kind = kinds[state.Kind];
            Quest quest = new(state.Name, kind, state.Began)
            {
                End = state.End, EndedAt = state.EndedAt, Fault = state.Fault, Rules = rules, Owner = this,
                Asker = state.Asker, AskedAt = state.AskedAt, Answer = state.Answer, AnsweredAt = state.AnsweredAt,
                HeldBy = state.HeldBy, HeldAt = state.HeldAt, HeldPlayAt = state.HeldPlayAt,
            };
            if (state.Facts is not null)
                foreach ((string key, string value) in state.Facts)
                    if (!string.IsNullOrWhiteSpace(key) && value is not null)
                        quest.RestoreFact(key, value);
            foreach (QuestWaits waits in state.Waits)
            {
                quest.Waiting.Add(new(kind.WaitOf(waits.Name)!, waits.Since) { Asks = waits.Asks, Armed = waits.Armed });
                asks |= waits.Asks;
            }
            foreach (QuestRuns runs in state.Limits) quest.Running.Add(new(kind.LimitOf(runs.Name)!, runs.Until, runs.Since));
            quest.Before.AddRange(state.Came);
            foreach (QuestHolds holds in state.Parts)
            {
                bool isLet = holds.GivenBack is not null || holds.StillToDo is not null || !quest.IsOpen;
                quest.Needs.Add(new(kind.PartOf(holds.Part)!, holds.What, holds.Since) { GivenBack = holds.GivenBack, StillToDo = holds.StillToDo, IsLet = isLet, Asks = holds.Asks });
                asks |= holds.Asks && !isLet;
            }
            all.Add(quest);
            if (quest.IsOpen) Begin(quest);
            if (quest.HasToGiveBack) owing.Add(quest);
        }
    }

    private string? WhyNot(QuestState state)
    {
        if (!kinds.TryGetValue(state.Kind, out QuestKind? kind)) return $"there is no kind '{state.Kind}'.";
        foreach (QuestWaits waits in state.Waits) if (kind.WaitOf(waits.Name) is null) return $"'{state.Kind}' has no wait '{waits.Name}'.";
        foreach (QuestRuns runs in state.Limits) if (kind.LimitOf(runs.Name) is null) return $"'{state.Kind}' has no limit '{runs.Name}'.";
        foreach (QuestHolds holds in state.Parts) if (kind.PartOf(holds.Part) is null) return $"'{state.Kind}' has no part '{holds.Part}'.";
        // One that is under way counts on what its kind needs from the start.
        if (state.End is null && state.Fault is null)
            foreach (QuestPart part in kind.Parts) if (part.AtFirst && !state.Parts.Any(holds => holds.Part == part.Name)) return $"'{state.Kind}' needs '{part.Name}', and the quest has never had it.";
        return null;
    }

    private bool IsSo(Quest quest, Wait wait)
    {
        (busy, checking) = (true, true);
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
            (busy, checking) = (false, false);
        }
    }

    /// <summary>Whether something that the quest needs is lost, and then what comes of that has come about.</summary>
    private bool Loses(Quest quest, double at)
    {
        for (int i = 0; i < quest.Needs.Count; i++)
        {
            Quest.Held held = quest.Needs[i];
            if (held.IsLet || !held.Asks && held.Part.On.Count > 0) continue;
            held.Asks = false;
            QuestStep comes;
            string? another = null;
            (busy, checking) = (true, true);
            try
            {
                if (!IsLost(quest, held)) continue;
                comes = WhatThen(quest, held.Part, held.What, out another);
            }
            catch (Exception broke)
            {
                Break(quest, $"whether '{held.Part.Name}' is lost, and what comes of that, couldn't be told: {broke.Message}");
                return false;
            }
            finally
            {
                (busy, checking) = (false, false);
            }
            Come(quest, comes, at, held, another);
            return true;
        }
        return false;
    }

    private static bool IsLost(Quest quest, Quest.Held held) => held.What is string what ? held.Part.IsLost?.Invoke(quest, what) == true : !held.Part.MayLack;

    /// <summary>What becomes of the quest when this part is lost: the first that holds, or nothing.</summary>
    private QuestStep WhatThen(Quest quest, QuestPart part, string? lost, out string? another)
    {
        another = null;
        foreach (QuestLoss loss in part.Losses)
        {
            if (loss.IsSo?.Invoke(quest) == false) continue;
            if (loss.Another is null) return loss;
            another = Find(quest, part, loss.Another, lost);
            if (another is not null) return loss;
        }
        return new QuestLoss(part.LostForGood) { Ends = quest.Kind.Nothing };
    }

    /// <summary>Whatever the quest has let go of is given back, as far as that can be done now. Each once, however it comes out.</summary>
    private void GiveBack(Quest quest, double at)
    {
        bool before = busy;
        busy = true;
        bool left = false;
        for (int i = 0; i < quest.Needs.Count; i++)
        {
            Quest.Held held = quest.Needs[i];
            if (!held.IsLet || held.GivenBack is not null) continue;
            try
            {
                held.StillToDo = held.What is string what ? held.Part.GivesBack?.Invoke(quest, what) : null;
            }
            catch (Exception broke)
            {
                // Nobody knows how much of it has been done, so it isn't tried again.
                held.StillToDo = null;
                warn($"The quest '{quest.Name}' couldn't give back '{held.What}': {broke.Message}");
            }
            if (held.StillToDo is null) held.GivenBack = at;
            else left = true;
        }
        busy = before;
        if (!left) owing.Remove(quest);
        else if (!owing.Contains(quest)) owing.Add(quest);
    }

    /// <summary>A step comes about. All that becomes of the quest is written down first, and then the game does what it has to.</summary>
    /// <param name="quest">Which.</param>
    /// <param name="step">What comes about.</param>
    /// <param name="at">When.</param>
    /// <param name="lost">What is lost with it, or null.</param>
    /// <param name="another">Who or what takes the place of that, or null.</param>
    /// <param name="playAt">Current play time in seconds, or null to use the latest known.</param>
    private void Come(Quest quest, QuestStep step, double at, Quest.Held? lost = null, string? another = null, double? playAt = null)
    {
        double currentPlay = playAt ?? latestPlay;
        if (quest.RoundAt != at || quest.RoundPlayAt != currentPlay) (quest.RoundAt, quest.RoundPlayAt, quest.Rounds) = (at, currentPlay, 0);
        if (++quest.Rounds > MostAtOnce)
        {
            Break(quest, $"it goes round for ever at one moment, and has come to '{step.Name}' again.");
            return;
        }
        (busy, doing) = (true, quest);
        // What it needs from now on is there first, so that the rest can go by it. It goes again if something breaks before anything is written down.
        // A quest that is over with this needs nobody any more.
        int had = quest.Needs.Count;
        bool written = false, over = step.Ends is not null;
        try
        {
            // Whatever may break comes before anything is written down.
            if (another is not null && !over) quest.Needs.Add(new(lost!.Part, another, at));
            if (!over) foreach (string name in step.Holds)
            {
                QuestPart part = quest.Kind.PartOf(name) ?? throw new InvalidOperationException($"there is no part '{name}'.");
                if (quest.HeldAs(name) is null || lost?.Part == part && another is null || Goes(step.Lets, name)) quest.Needs.Add(new(part, Find(quest, part, part.Fits, null), at));
            }
            List<Quest.Runs> starts = [];
            List<Wait> opens = [];
            List<Wait> closes = [];
            List<Limit> stops = [];
            foreach (string name in step.Closes) closes.Add(quest.Kind.WaitOf(name) ?? throw new InvalidOperationException($"there is no wait '{name}'."));
            foreach (string name in step.Stops) stops.Add(quest.Kind.LimitOf(name) ?? throw new InvalidOperationException($"there is no limit '{name}'."));
            foreach (string name in step.Starts)
            {
                Limit limit = quest.Kind.LimitOf(name) ?? throw new InvalidOperationException($"there is no limit '{name}'.");
                double until = limit.Until(quest);
                if (!double.IsFinite(until)) throw new InvalidOperationException($"'{name}' can't be until {until}.");
                double origin = limit.Counts == LimitCounts.PlaySeconds ? currentPlay : at;
                // One that is past already is due now, and not at a moment that has gone by.
                starts.Add(new(limit, Math.Max(until, origin), origin));
            }
            string? asker = step.Offers?.Invoke(quest);
            if (step.Offers is not null && string.IsNullOrWhiteSpace(asker)) throw new InvalidOperationException("there is nobody to ask for it.");
            string? takesUp = step.TakenUpBy?.Invoke(quest);
            if (step.TakenUpBy is not null && (string.IsNullOrWhiteSpace(takesUp) || quest.Asker is null)) throw new InvalidOperationException("there is nobody to take it up, or nobody has asked.");
            foreach (string name in step.Opens) opens.Add(quest.Kind.WaitOf(name) ?? throw new InvalidOperationException($"there is no wait '{name}'."));
            written = true;

            if (step is Wait fired)
            {
                if (fired.Retriggers)
                {
                    if (quest.WaitsFor(fired.Name) is Quest.Open openWait) openWait.Armed = false;
                }
                else if (!fired.Repeats)
                {
                    quest.Waiting.RemoveAll(waits => waits.Wait == step);
                }
            }
            quest.Running.RemoveAll(runs => runs.Limit == step);
            quest.Before.RemoveAll(came => came.Name == step.Name);
            quest.Before.Add(new(step.Name, at));
            foreach (Wait wait in closes) quest.Waiting.RemoveAll(waits => waits.Wait == wait);
            foreach (Limit limit in stops) quest.Running.RemoveAll(runs => runs.Limit == limit);
            foreach (Quest.Runs its in starts)
            {
                quest.Running.RemoveAll(runs => runs.Limit == its.Limit);
                quest.Running.Add(its);
            }
            foreach (Wait wait in opens) if (quest.WaitsFor(wait.Name) is null) quest.Waiting.Add(new(wait, at));
            // They are asked in the order in which the kind has them, whenever they were opened.
            if (opens.Count > 0) quest.Waiting.Sort((one, other) => Place(quest, one).CompareTo(Place(quest, other)));
            if (lost is not null) lost.IsLet = true;
            for (int i = 0; i < had; i++) if (over || Goes(step.Lets, quest.Needs[i].Part.Name)) quest.Needs[i].IsLet = true;
            // What has come about may be what another of them waits for.
            foreach (Quest.Open waits in quest.Waiting) waits.Asks = true;
            foreach (Quest.Held held in quest.Needs) held.Asks = !held.IsLet;
            (asks, moved) = (true, true);
            // Whoever is asked anew can answer anew.
            if (asker is not null) (quest.Asker, quest.AskedAt, quest.Answer, quest.AnsweredAt) = (asker, at, QuestAnswer.None, null);
            if (takesUp is not null) quest.Asker = takesUp;
            if (step.Ends is string end)
            {
                (quest.End, quest.EndedAt) = (end, at);
                quest.ClearHold();
                quest.Waiting.Clear();
                quest.Running.Clear();
                Leave(quest);
            }
            if (quest.HasToGiveBack) GiveBack(quest, at);
            for (int i = had; i < quest.Needs.Count; i++) if (quest.Needs[i].What is string what) quest.Needs[i].Part.Then?.Invoke(quest, what);
            step.Then?.Invoke(quest);
        }
        catch (Exception broke)
        {
            if (!written) quest.Needs.RemoveRange(had, quest.Needs.Count - had);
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
        quest.ClearHold();
        Leave(quest);
        warn($"The quest '{quest.Name}' has broken and stands still: {why}");
        // Nobody waits for ever at the mill for a quest that goes no further.
        foreach (Quest.Held held in quest.Needs) held.IsLet = true;
        if (quest.HasToGiveBack) GiveBack(quest, latest);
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
        foreach (QuestPart part in quest.Kind.Parts)
        {
            foreach (string on in part.On)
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
        foreach (QuestPart part in quest.Kind.Parts) foreach (string on in part.On) hear[on].Remove(quest);
        if (Always(quest)) always--;
    }

    private static bool Always(Quest quest)
    {
        foreach (Wait wait in quest.Kind.Waits) if (wait.On.Count == 0) return true;
        foreach (QuestPart part in quest.Kind.Parts) if (part.IsLost is not null && part.On.Count == 0) return true;
        return false;
    }

    private static bool Goes(IReadOnlyList<string> on, string what)
    {
        for (int i = 0; i < on.Count; i++) if (on[i] == what) return true;
        return false;
    }
}
