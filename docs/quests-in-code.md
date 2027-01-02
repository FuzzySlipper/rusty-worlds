# Quests, in code

For whoever builds it. The player-facing design and [design direction](quests.md#design-direction) are on [the page about quests](quests.md) (#13130). Built are [a matter that runs its course](#built-a-matter-that-runs-its-course) (#13212), [asking and answering](#built-asking-and-answering) (#13213), [whom and what a quest needs](#built-whom-and-what-it-needs) (#13215), and [closing, repeating, facts, play-time limits and prompt holds](#built-closing-repeating-facts-play-time-limits-and-prompt-holds) (#13459). Of the rest nothing is built unless it says it exists today, and its names may change in the building.

## What is there already, and what a quest does with it

| | Today | With this |
| --- | --- | --- |
| `Clock`, `Due`, `LooksAgain` | One order for what is due, and whatever waits for more than time is asked again when something has happened | All quests together are one `Due` line and one `LooksAgain` line |
| `PlayTime` | Counts seconds of play | A limit may count by it |
| `SetOut` | What somebody has set out to do, with an end. `EndFor(name)` ends it for everybody | Holds the people. The quest's name is the errand's name |
| `Knowledge`, `Talk` | Who knows what of which matter, and from whom | The quest's name is the matter. Whether the one who asked knows, and what stands in the journal, are read from there |
| `Conversations` | A list of things one can ask or say | Asking, yes, no, giving back and "it is done" are topics of the game's |
| `Feelings` | Liking and fear, each with a reason | Is told once, when it is settled and known |
| `Contents.Do`, `Deal` | Goods change hands all or not at all | The pay, and what you were given for the way |
| `Promises` | Who owes what to whom, and when that is due | Only for pay that is kept for you. A quest's limit isn't a promise as well, or two lists would have the same moment |
| `Ledger`, posts, `Roster` | Who is alive, who holds a post, one door in and out | Say who fits, and that somebody is lost |
| `Journeys`, `RoadMeetings` | Who is on the road, and meeting them | Whoever is sent goes on one |
| `IFollowsItems` | Hears where every single thing goes that leaves a container. `WearsOut` and `Lights` use it | [Following a thing](#following-a-thing) hears by it too, once it says more than today |
| `Journal` | Texts under headings, with an `IJournalRules` that finds them | The game writes the quest's page from what the player knows |
| The errand in `crossroads/Village` | Had a `Due` for its deadline, a `LooksAgain` for the rest and three fields in the save | Is a quest now, and comes out as it did |

New are one list of open quests, who or what is held for them, and the histories of what is followed.

## The parts

**A kind** is what the game writes, by hand or in a loop over its own data. **A quest** is one of them under way.

### Built: a matter that runs its course

It is in `src/RustyWorlds/Questing`, with the keeper's venison in `crossroads/Village/KeepersVenison.cs` as the one that uses it. In short:

```csharp
public sealed record QuestKind(string Name, IReadOnlyList<string> Ends, IReadOnlyList<Wait> Waits)
{
    public IReadOnlyList<Limit> Limits { get; init; }
}

/// <summary>What waits and limits have in common: what becomes of the quest, by name, and what the game does then.</summary>
public abstract record QuestStep
{
    public string Name { get; init; }
    public IReadOnlyList<string> Opens { get; init; }   // waits that begin
    public IReadOnlyList<string> Starts { get; init; }  // limits that begin to run
    public string? Ends { get; init; }                  // the end it comes to
    public Action<Quest>? Then { get; init; }
}

public sealed record Wait(string name, Func<Quest, bool> isSo, Action<Quest>? then) : QuestStep
{
    public bool AtFirst { get; init; } = true;
    public IReadOnlyList<string> On { get; init; }      // what has to be told for it to be asked again; empty: at every look
    public string Needs { get; init; }                  // what it takes, in words for a developer
    public Func<Quest, string?>? Brings { get; init; }  // has the world be so, when a developer makes it come about
}

public sealed record Limit(string name, Func<Quest, double> until, string why) : QuestStep;
```

```csharp
new QuestKind("the keeper's venison", ["kept", "too late"],
[
    new("she asks", _ => hours.IsAbout && nights > 0, _ => tell("asked")) { Opens = ["it is brought"], Starts = ["noon"] },
    new("it is brought", _ => hours.AtTheStall && canDeliver, _ => { deliver(); tell("kept"); }) { AtFirst = false, Ends = "kept" },
])
{
    Limits = [new("noon", _ => noonOfTheDayAfterTomorrow, "she cooks it then") { Ends = "too late", Then = _ => tell("too late") }],
};
```

- **What becomes of a quest stands beside `Then`, and not in it.** `Check` can't look into code. So `Then` is only what the game does, and nothing in it can end a quest.
- **All of that is written down first, in one go.** Then comes `Then`, which already sees the new limit or the end. If `Then` breaks, the quest stands as written down and goes no further. If a limit can't be worked out, nothing is written down.
- **What a limit leads to stands on the limit.** So it comes at its place among what is due at that moment, before anybody looks. One that is past already when it begins comes at once.
- **An end that depends on something** is two waits.
- **`Quests` owns them all:** `Take`, `Tell`, `Look`, `NextAt`, `SettleAt`, `Why`, `Make`, `Read`, `Restore`. A quest's name is its kind and a number, "flour, 12", and is never used again.

```csharp
// On the clock's list. The game says where it stands among what is due at the same moment.
new Due("what quests wait for", () => quests.NextAt, quests.SettleAt),
new LooksAgain("quests", quests.Look),

// Wherever the game says already what has happened. Outside of the clock's own time it has the clock look, too.
quests.Tell("goods moved");
clock.Look();
```

**About one thing only:** a wait can say which thing it is about, with `Of = quest => "bin"`. After `quests.Tell("goods moved", "wagon")` it isn't asked, and after `Tell("goods moved", "bin")` it is. `Tell` without a thing asks everybody who waits for that. The name is the game's, as everywhere here.

**By typing,** in every game that registers `QuestsDebugModule`: `quests.list`, `quests.why venison`, and `quests.make venison "it is brought"`. They say and do what is so, and not what the player knows. After the last the game doesn't save itself any more.

### Built: asking and answering

A quest that somebody asks for has an asker, and what the player has said to it. It is in the same folder, and [the flour wagon](quests.md#how-it-plays-out) in `crossroads/Flour` uses it: the scene `flour`.

```csharp
public abstract record QuestStep
{
    public Func<Quest, string>? Offers { get; init; }   // who asks for it then, by the name Knowledge has for them
}

public enum QuestAnswer { None, Later, Yes, No, GivenBack }

/// <summary>What the game decides about quests that somebody asks for.</summary>
public interface IQuestRules
{
    bool Knows(string asker, Quest quest);              // whether they know that it is done: from Knowledge
}

quest.Asker; quest.AskedAt; quest.Answer; quest.AnsweredAt; quest.IsKnown;
string? no = quests.Answers(quest, QuestAnswer.Yes, clock.Now);   // null, or why they can't say that
```

This is the flour's kind, with what it does left out:

```csharp
new QuestKind("flour", ["kept", "without you", "too late", "nobody waits for it"],
[
    new("she misses it", _ => true, null) { Offers = _ => "baker", Starts = ["she bakes"], Opens = ["it is in the bin", "the smith goes", "she is dead"] },
    new("it is in the bin", _ => sacks >= 3, ...) { On = ["sacks moved"], Opens = ["she knows it, and you gave your word", "she knows it, and you hadn't given your word"] },
    new("she knows it, and you gave your word", quest => quest.IsKnown && quest.Answer == QuestAnswer.Yes, ...) { Ends = "kept" },
    new("she knows it, and you hadn't given your word", quest => quest.IsKnown && quest.Answer != QuestAnswer.Yes, ...) { Ends = "without you" },
    new("the smith goes", quest => (quest.Answer is QuestAnswer.No or QuestAnswer.GivenBack || noWordAndNotTheFirstTime) && smithCanGo, _ => smithSetsOut()),
    new("she is dead", _ => dead, null) { On = ["somebody died"], Ends = "nobody waits for it" },
])
{ Limits = [new("she bakes", _ => tomorrowAtHalfPastEight, "she bakes with what there is") { Ends = "too late" }] };
```

The game takes it at half past nine, on a day with neither bread nor flour. That is when she asks.

- **An answer ends nothing.** What follows from a yes or a no is a wait that asks for `quest.Answer`. So a no can have somebody else go, and the quest runs on.
- **Yes can only be given back.** After no, later or giving back the player can still say yes, for as long as it goes on. `Answers` says in a sentence what can't be said, and changes nothing then.
- **How they ask is the game's:** in a talk, on a board, or by letter. Saying yes, no and later are topics of `Conversations`. The flour's are in `FlourAsking.cs`.
- **What the player knows is the game's to keep.** A quest can be over without their having heard. The flour's save has which ones she has told them of and which ends they have learned (`HeardOf`), and its page in the journal goes by that alone.
- **`IsKnown` is asked and never kept.** The game answers from `Knowledge.GoesBy`, with the quest's name as the matter. So nothing has to be told twice, and it is right after a load as well.
- **What nobody tells needs a moment of its own.** A look comes only when something has happened, so "at noon, if she has had a no" is asked at noon only if the clock has something due at noon. So the flour's clock has a line for noon, which also sends the brother off when she asks nobody else.
- **Pay isn't in it.** The baker owes four coins from the moment she knows, and she counts them out when you ask. That is one number in the flour's save.

### Built: whom and what it needs

A quest says whom and what it needs as `Parts`. Each is found among what there is, held until the quest lets go of it, and given back once.

```csharp
public sealed record QuestPart(string name, Func<Quest, IEnumerable<string>> fits, Func<Quest, string, string?>? givesBack)
{
    public bool AtFirst { get; init; } = true;          // or only once a step says so, with Holds
    public bool Shared { get; init; }                   // whether another quest may have it too
    public bool MayLack { get; init; }                  // whether the quest goes without it when nobody fits
    public Action<Quest, string>? Then { get; init; }   // what the game does once it is held
    public Func<Quest, string, bool>? IsLost { get; init; }
    public IReadOnlyList<string> On { get; init; }      // what has to be told for that to be asked again
    public IReadOnlyList<QuestLoss> Losses { get; init; }
    public Func<Quest, string, string?>? Loses { get; init; }  // has it be lost, for a developer
}

/// <summary>One thing that can become of a quest when something it needs is lost.</summary>
public sealed record QuestLoss(string name, Func<Quest, bool>? isSo, Action<Quest>? then) : QuestStep
{
    public Func<Quest, IEnumerable<string>>? Another { get; init; }
}

public abstract record QuestStep
{
    public IReadOnlyList<string> Holds { get; init; }   // parts that it needs from then on
    public IReadOnlyList<string> Lets { get; init; }    // parts that it doesn't need any longer
    public Func<Quest, string>? TakenUpBy { get; init; }  // who goes on asking for it
}
```

This is part of a letter that somebody is to take to the smith's sister, shortened. The whole of it is `crossroads/Letter/LetterDay.cs`, the scene `letter`. `alive`, `kin`, `goes home` and the like are the game's.

```csharp
new QuestKind("letter", ["kept", "brought back", "gone for good", "nobody asks for it any more"], [...])
{
    Nothing = "nobody asks for it any more",
    Parts =
    [
        new("asker", _ => alive("smith"), null) { Shared = true, On = ["somebody died"], IsLost = (_, who) => isDead(who),
            Losses = [new("his wife asks now") { Another = _ => alive("wife"), TakenUpBy = quest => quest["asker"]! }] },
        new("receiver", _ => alive("sister"), null) { Shared = true, On = ["somebody died"], IsLost = (_, who) => isDead(who),
            Losses = [new("it is for her daughter now") { Another = _ => alive("daughter") }, new("it has to go back") { Opens = ["it is brought back"] }] },
        new("letter", _ => [newLetter()], (_, letter) => { histories.LetGo(letter); return null; }) { On = ["the letter moved"], Then = (_, letter) => histories.Await(letter),
            IsLost = (_, letter) => histories.Of(letter)!.IsOver, Losses = [new("it is gone") { Opens = ["he hears of it"] }] },
    ],
};
```

- **What fits is the game's, and who is still free is known here.** `fits` names everybody who would do, the best first, and the quest takes the first that no other has for itself. `Shared` is for somebody who only has to be there to talk. `quests.NeededBy("mill")` says who has something.
- **If nobody fits, it isn't begun.** `TryTake` returns null then and says for which part. `Take` throws, and is for a quest that needs nobody or whose people are always there.
- **What it asks first is what it has lost,** and only then what it waits for. So a wait can count on everybody whom the quest needs.
- **When a part is lost, the first of its `Losses` that holds comes about.** One with `Another` holds if there is somebody. It can't also be an end, because nobody takes a place in a quest that is over. If none holds, the quest comes to the end that the kind calls `Nothing`.
- **Whoever takes somebody's place takes up what was agreed on.** With `TakenUpBy` the asker is another, and the player's yes still stands. With `Offers` they are asked anew.
- **A part that a step needs only later** has `AtFirst = false`, and the step names it in `Holds`. If there is nobody then, that is a loss like any other.
- **Giving back comes once for everything that was held,** however the quest ends, also when it breaks, when a step lets go of a part, and when somebody is replaced. It comes too for somebody who is dead, so the game has to look. It comes before `Then`, which already sees everybody free.
- **If it can't be done just now,** `givesBack` says why in a sentence and has done nothing. The quest is over all the same. It keeps what is still to be done, also in a save, and tries again at every look. Nobody else can have it until then.
- **Who it was can still be read afterwards:** `quest["receiver"]`, and `quest.Parts` with everybody it has ever needed.
- **`quests.why`** says who is held and since when, and `quests.make letter receiver` has her be lost in the world, if the game says how.
- **A kind that has changed since a save** is put to the game: `IQuestRules.Changed` returns the quest as it goes on, or over at no cost. What it still holds is given back at the next look then. If the game says nothing, the quest is left out with a warning, and the save keeps it. A part that a kind needs from the start and that the saved quest has never had is such a change as well.

### Built: closing, repeating, facts, play-time limits and prompt holds

Added to `src/RustyWorlds/Questing` (#13459) with zero breaking changes to existing kinds or saves:

```csharp
public abstract record QuestStep
{
    public IReadOnlyList<string> Closes { get; init; }  // open waits closed when this step comes about (applied before Opens)
    public IReadOnlyList<string> Stops { get; init; }   // running limits stopped when this step comes about (applied before Starts)
}

public sealed record Wait : QuestStep
{
    public bool Repeats { get; init; }     // stays open after firing (guarded by MostAtOnce = 1000)
    public bool Retriggers { get; init; }  // edge-triggered: fires once while armed, re-arms once IsSo becomes false
}

public enum LimitCounts { Hours, PlaySeconds }

public sealed record Limit : QuestStep
{
    public LimitCounts Counts { get; init; } = LimitCounts.Hours;
}
```

- **Branch cancellation (`Closes` / `Stops`):** a step can shut open waits and stop running limits before applying its own `Opens` and `Starts`. `QuestKind.Check` verifies every named wait and limit exists, rejects `Closes`/`Stops` on an ending step (ending already shuts everything), and treats a `Limit` that closes waits or stops limits as doing real work.
- **Repeating and edge-triggered waits (`Repeats` / `Retriggers`):** `Repeats` keeps a wait open after it comes about (for wave triggers or counters); `Retriggers` fires once when `IsSo` turns true, stays open disarmed (`QuestWaits.Armed = false`, persisted in saves so reload mid-window never double-fires), and re-arms once `IsSo` becomes false.
- **Durable per-quest facts (`Quest.Fact`, `SetFact`, `ClearFact`, `Facts`):** string key-value storage saved on `QuestState.Facts` (omitted when empty) and printed sorted by key in `Quests.Why`. Mutating facts inside read-only predicates (`Wait.IsSo`, `Wait.Of`, `QuestPart.IsLost`, `QuestLoss.IsSo`) throws `InvalidOperationException`.
- **Play-time limits (`LimitCounts.PlaySeconds`):** tracked separately via `quests.NextPlayAt` and settled via `quests.SettlePlayAt(playSeconds)` (or `SettlePlayAt(playSeconds, at)`), so sleep and fast travel advance `Hours` limits without touching `PlaySeconds` limits.
- **Quest-scoped prompt holds (`Quests.Hold` / `Quests.Release`):** `quests.Hold(quest, reason, at, playAt)` pauses waits, losses, and both `Hours` and `PlaySeconds` limits on that single quest (including when called from `Step.Then`) while other quests keep running. `quests.Release(quest, at, playAt)` shifts all running `Hours` and `PlaySeconds` limits forward by the held duration and re-checks waits. `HeldBy`, `HeldAt`, and `HeldPlayAt` persist in `QuestState` so mid-prompt saves shift deadlines identically after reload.

### Still to come

| | With which step of the trial |
| --- | --- |
| [Three things](#what-the-fifth-step-found) for scripts that a compiler turns into kinds | A switch of Dagger's, if there is ever one |

### Rules it keeps

1. **A look goes through the open waits in their order until one has come about.** Then the clock lets happen whatever is due at that moment and has it look again, until nothing more comes. So something else that is due may come in between two steps of one quest. The errand did so before, and the order is the same however the time is cut. A round that never ends is a fault with the quest's name in it, and stops that quest only: a thousand steps of one quest at one moment, with those of any quest that it has taken at that moment.
2. **What follows is marked as done before it is carried out,** so a save or a fault in the middle never has it done twice.
3. **Time that passes inside of a step** (a lesson, a ride) lets limits fall due, but they are dealt with when the step is over.
4. **A question to the player holds back that quest,** and no other. Its limits wait for the answer. Whether hours may pass meanwhile is the game's, by `Clock`'s rules.
5. **Ending is one act:** the end is written down, every part goes back by its own `givesBack`, in which the game ends errands (`SetOut.EndFor`) and claims on places and things. If something can't be given back just now, because its place isn't loaded or a door is blocked, that is kept as still to do, and the quest is over all the same.
6. **Done and known are two facts** of one quest. What follows from the second is a wait for `IsKnown`, and comes about once, when `Knowledge.GoesBy` of whoever asked says so.
7. **Nothing is asked in a step in which nothing was told.** What nobody tells, such as daylight, is asked when the clock looks, which it does only when something has happened.

### What a save needs

For each quest: its name and kind, which waits are open and which have come about, each limit with what it counts and its moment, each part with who or what it is, since when it is held and when it was given back or why it still has to be, who asked and what was answered, and its end and since when. Restoring tells nobody anything. For a kind that the game no longer has, or that has changed, it asks the game: go on, or end it at no cost.

### Finding what can never come

`QuestKind.Check` goes over all kinds, in a test and without a world: a wait that is never opened, a name in `On` that no part of the game ever tells, a limit that nothing starts or from which nothing follows, a step with which the quest is over and that still opens or starts something, a kind with no way to an end, an end that is named and that nothing leads to, and one that isn't named. Dagger's lead asked for the second. Of parts it finds one that nothing needs, one that can come to nothing in a kind without such an end, and what is said of a loss that can't be. Whether something that is waited for can ever be so it can't tell.

## Following a thing

What it is for stands on [the first page](quests.md#following-a-thing). It has nothing of quests in it: it is `Histories` in `RustyWorlds.Containers`, beside the containers, and a game without quests uses it in the same way.

```csharp
Histories histories = new(rules, saved?.Histories);
ItemContainers containers = new(store, definitions) { Histories = histories };
Contents contents = new(things, ledger, roster, containers, content);

contents.Follow("the smith's ring", lot, new("given", smith));
contents.Do(new Deal(new Goes(you, pedlar, ring), new Goes(pedlar, you, coin, 5)) { Cause = new("sold", you) }, out _);

History ring = histories.Of("the smith's ring")!;
// ring.Last: What "sold", At, In the pedlar, InName "the pedlar", Where, WhereName "at the inn", By you. ring.IsOver is false.
```

The game's `IHistoryRules` says what somebody, a chest or a spot is called. That is written into the line, because by the time somebody asks they may be long gone. What a line looks like as a sentence is the game's too. Worlds has only the entries.

- **The history goes by who or what has the thing (`Holder`), and not by the item's number.** That number is a new one every time a chest is opened again or a save is loaded. **The game writes the name beside the item**, as it writes how worn it is: `histories.NameOf(item)` when it writes, `histories.Set(item, name)` when it reads. Both exist for a stack too. For a container that no `HoldsThings` shows, the game sets `Container.Holder`.
- **The saved histories have to be there before anything is read that has a name.** So they go into the constructor, or `Restore` comes first. After a load nothing is held to be missing until the first `Contents.Step`, because until then not everything is where it belongs.
- **The name isn't lost while a chest sleeps, and nobody has to open it to know that it went.** What a sleeping chest holds is only a text. When the chest is taken away, every history whose last line names it gets its end.
- **A piece of a kind that lies in stacks** has its name with its stack. `Follow` takes one piece out of the heap. A stack with a name has one piece in it and never joins others or is split.
- **Something that lies there from the beginning** can be followed in its `HoldsThings.Fills`. That runs when somebody first looks. A look changes nothing, so as long as nobody has touched what is in there, no save has the history either, and it begins anew with the next look. `Await` keeps both from then on.
- **What happened is said with the change** by a `Cause`: `containers.Edit(cause)`, `Deal.Cause`, or `Goes.Cause` for one part of a deal. It has one word, who did it, and what else there is to say. Taking, stealing, putting in, putting down and giving are said by Worlds itself. A change that says nothing is still written down, as "went", with where it is now. `Things.Remove` and `Things.Forget` take a `Cause` too, for a chest that sinks or a place that burns down.
- **An end always has a name.** `Became` has those of Worlds, and a game may say any other. When nothing is said, it is "used up" for the thing itself and "cleared away" for what it was in.
- **A net under it all.** When a container is written, read or changed, and before every save, its names are held against the histories. One that should be there and isn't, and is in nothing else that is open, ends as "lost, and nothing said how", with a warning and with where it was last. That is a fault of the program.
- **It is told after the change has gone through,** so a deal that is refused, or only tried, writes nothing.
- **Its length:** the first line and the last nineteen, and how many are missing between them (`Missing`). An end is always the last line. Once it is over and nobody waits for it (`Await`, `LetGo`), the first and the last five are kept. A game can `Forget` a history, and Worlds never does.
- **Loading an older save** brings back the history that it had then.
- **Asking** is `Of(name)` and nothing more. What a spell says is told to the player as an account of its own, from the spell and with its hour. The history itself never goes there.
- **By typing:** `HistoryDebugModule` has `history.list`, `history.of "the smith's ring"` and `history.last "the smith's ring"`. They are a developer's commands, because they say what is true.
- **What can't be followed yet is a thing that is no item,** such as a chest, a wagon or a bag that lies there. What lies in them can.

**What it costs.** As long as nothing is followed, a change asks once whether anything is. With something followed, each piece that moves is looked up once, however many are followed. Measured on one move of a hammer: about 2 µs with nothing followed, and the same 13 µs in a pack of a hundred whether those hundred are followed or not. Being followed itself adds about 1 µs and 1.3 kB for its line. In a save a history of twenty lines is about 4 kB of text.

### What a game does

1. Give `ItemContainers` its `Histories`, and save `histories.Read()`.
2. Write each name beside its item, and read it again.
3. Say a `Cause` where a word of your own is better than those of Worlds.
4. Put somebody's pack away with `ItemContainers.Retire`, and not by emptying it. Emptied, all of it is used up.
5. Go through your own ways to take things out of the world, each in a test: `histories.WhatIsWrongAfter("the smith's ring", () => river.Takes(boat), "sunk in the river")` says what is wrong, or null.

A game that gives no `Histories` changes nothing and has none of this.

### Every way out

Each is gone through in a test of Worlds with a single thing and with one out of a heap, where both can be. `WaysOutTests` reads the built Worlds for whatever calls something that takes items, things or people out of the world, and fails for a caller that isn't on its list. So a new way out can't be added without a word for it.

| How a thing goes | Where | What the history says |
| --- | --- | --- |
| **It has an end of its own** | | |
| Eaten, baked, paid, sold to a buyer who isn't anybody | `Goes` to `Party.Nobody`, `Contents.UseUp`, `Use`, `UseStack` and `UseUnique` of an edit | The deal's own word, or **used up**, and who did it |
| Burnt down | `Lights`, by `Contents.IsUsedUp` | **Burnt** |
| Worn out | `WearsOut` | "worn out", and no end: it is broken and still there |
| Made into something else | `ContainerEdit.Becomes` | "made into something else". The name goes along |
| Taken from a heap to be worn or lit | `Wearing.PutOn` | It stays the same one, and its name goes along |
| Put in place of everything that was there, such as a shop's new goods | `HoldsThings.Fills` | **Thrown out** |
| Gone with a wagon that belongs to nobody | A `Flow` | The word of its deal, or **used up** |
| **What it was in goes** | | |
| A chest is broken to pieces | `Breaks` with `Leaves.Nothing` | **Broken to pieces**, and by whom, also if nobody ever opened it |
| A thing is taken away by the game | `Things.Remove` | Its `Cause`, or **cleared away** |
| A place begins anew | `Things.Forget` | Its `Cause`, or **gone with its place** |
| A body is cleared away, or somebody dies where nobody is | `Roster.ClearBody`, `ClearOldest`, and the end of somebody away | **Cleared away**, with whose body it was |
| Somebody is taken out of the world | `Roster.Remove`, `ForgetHerd` | **Taken out of the world** |
| Somebody made on the spot finds no room to come | `Roster`, by `NoRoom` | **Never came** |
| **It is only out of sight** | | |
| Put away until somebody looks | `ItemContainers.Retire`, by `HoldsThings.Sleep` and whenever a place goes | Nothing |
| **A save** | | |
| Something whose place the save doesn't say, so that nothing is kept of it | `Things.Restore` leaves it out | **Couldn't be loaded** |
| A thing that can't be made or read any more, and stays in the save | `Things` leaves it out | "couldn't be loaded", and no end |
| Whatever the game itself doesn't write | | The net: **lost, and nothing said how** |
| **Past everything** | | |
| The Engine's own edit | `ContainerEdit.Inventory`, and the store itself | The net. Whoever uses the calls of `ContainerEdit` instead has their word told |

- **`IFollowsItems` tells the two apart as well.** `Left` to nowhere is only for what is really gone. What is put away until somebody looks again comes to `PutAway`, which a game's own follower may take up. If it doesn't, it hears `Left` as before.
- **Nothing in Worlds takes a thing away because it fell into water or because a house burnt.** A game that has a river carry things off says so as with every other end.
- **A thing that turns into a number loses itself.** In `crossroads/Parish` a hammer that is taken up is removed, and a count goes up by one. Whatever is followed has to stay a thing.
- **A place that begins anew has its things a second time,** also those that you have carried off. Only the first has the name.
- **The games' own ways weren't looked at.** Each goes through its own before it follows anything, and the net shows which were forgotten.

**To see it:** Crossroads' street by day. Take the ring from the table in the house, or the key from the well, and sell it or put it down. Then ask the well about it, sleep in the inn's bed until morning, and ask again. `words/scripts/lost-ring.txt` does it by typing.

## A real script in the new form

"Giant Killing" (`M0B00Y16`) is one of Dagger's: a guild wants a giant killed in a cave. If you wound him, his friends come, up to six of them. In one game out of three a merchant sits in the cave who asks to be taken to a shop. When the time is up, it is over. I chose it because it has a limit, foes that are sent, somebody who is moved, a branch, and a step that is asked again and again. Shortened, it says:

```text
start timer _qtime_ · place foe _giant_ at _mondung_ · pick one of _victim_ _S.09_ _S.09_
_S.02_       injured _giant_ · start task _giantWaveWhileInDungeon_ · say 1030
_S.03_       killed 1 _giant_ · say 1031
_clickqgiver_ clicked npc _questgiver_
_clearclick_ when _clickqgiver_ and not _S.03_ · say 1003 · clear _clickqgiver_ _clearclick_
_success_    when _clickqgiver_ and _S.03_ · give pc _gold_
_victim_     place npc _villager_ at _mondung_
_S.10_       clicked npc _villager_ · prompt 1040 yes _yes_ no _no_
_yes_        pc at _store_ set _S.13_ · hide npc _villager_ · add _villager_ face
_S.13_       drop _villager_ face · change repute +15 · place npc _villager_ at _store_ · start task _escortComplete_
_S.14_       when _yes_ and not _escortComplete_ and _qtime_ · say 1042
_S.17_       when _success_ and _escortComplete_
_S.18_       when _qtime_ or … _S.17_ … · end quest
_spawnGiants_ create foe _giantFriends_ every 3 minutes 6 times with 50% success
```

If somebody wrote it anew for Worlds, it would be this. It was written before the first piece was built, so it opens and ends in `Then` what now stands beside it, and its parts are called and written differently. One of its kind as it is really written today is `crossroads/Village/RobberOnTheMoor.cs`. `guild`, `caves`, `foes`, `says` and the like are the game's.

```csharp
new QuestKind("giant killing",
[
    new Part("steward", at => guild.StewardAt(at.Place), Afterwards.GoesOn) { Shared = true },
    new Part("cave", at => caves.Free(at), Afterwards.LetGo),
    new Part("giant", at => foes.PutsUp("giant", at["cave"]), Afterwards.Stays),
    new Part("merchant", at => at.Dice(1, 3) ? people.WhoTrades(at) : Part.None, Afterwards.GoesHome),
    new Part("shop", at => at["merchant"] is null ? Part.None : towns.ShopOf(at["merchant"]), Afterwards.LetGo) { Shared = true },
],
[
    new Wait("he is hurt", it => foes.IsHurt(it["giant"]), it => { says(1030); it.Open("a friend comes"); }),
    new Wait("a friend comes", it => it.Due(everyMinutes: 3, times: 6), it => { if (it.Dice(1, 2) && player.IsAt(it["cave"])) foes.SetsOut("giant", it["cave"]); }) { AtFirst = false },
    new Wait("he is dead", it => foes.IsDead(it["giant"]), _ => says(1031)),

    // Talking to the steward is a topic of the guild's. It asks quest.Has("he is dead") and pays, or says 1003.
    new Wait("paid", it => it.IsKnown, it => { if (!it.Has("she comes along") || it.Has("she is there")) it.End("done"); }),

    new Wait("she comes along", it => talk.SaidYes(it["merchant"]), it => company.Joins(it["merchant"])),
    new Wait("she is there", it => it.Has("she comes along") && player.IsAt(it["shop"]), it => { says(1044); it.Let("merchant"); if (it.Has("paid")) it.End("done"); }),
    new Wait("too late", it => it.IsPast("time"), it => { if (it.Has("she comes along")) says(1042); it.End("too late"); }),
])
{
    Limits = [new Limit("time", it => it.Began + fair.ThereAndBack(it["cave"], it["shop"]), Counts.World, "the guild gives it to somebody else then")],
}
```

**It goes,** and shows four things that the parts have to have:

- **Somebody may be missing on purpose** (`Part.None`). A lost part and one that was never there are two things.
- **A wait can count,** so many times at such a distance. Those moments are due on the clock, or a rest would bring six giants at once or none. Dagger has them wait while you travel (#9862), so a game can say that a moment waits for you to be there.
- **Clicking the steward too early** isn't a step that has to be cleared again. It is something you can say, and the answer is worked out.
- **In the script the limit ends it without a word,** unless she is with you. Here a limit has a reason, and `Check` asks for something that follows. What the player is told then is the game's to add.

**Dagger needn't write it anew.** Its compiler can turn each task into a wait, and each script into a kind. That is how its scripts stay as they are:

| In a script | Here |
| --- | --- |
| A task with a trigger | A wait. `when`, weather and standing are read again on every pass, so they are waits with `Follows` |
| `variable`, `start task`, `setvar` | A wait that only `Open` brings about |
| `clear`, `unset` | `Shut`, and it may come about again, or never |
| The order of tasks in the file | The order of the waits. Dagger goes through all of them once in a pass, without anything else in between. Here the look begins again at the first, and the clock comes in after each. [Some scripts count on the difference](#what-the-fifth-step-found) |
| `end quest`, with two more passes afterwards | `Ends`, which today ends it at once. [For scripts it would have to come later](#what-the-fifth-step-found), so that steps that had begun, and a last question, come to their end first (#8420) |
| Actions that never run twice, such as pay | What is marked as done stays marked when a wait is shut |
| `Clock` | A limit that counts world time. Its length is worked out as today |
| `Person`, `Place`, `Item`, `Foe` | Parts. What fits is Dagger's own search |
| The nearly ninety kinds of step | Stay Dagger's: conditions inside of `IsSo`, and actions inside of `Then` |

### What the fifth step found

**A quest written by hand needs nothing new.** The scene `robber` in Crossroads is of the same kind as the script above, and runs on the shared part as it was. Four things were learned in writing it:

- **Whatever goes with an end stands in one step with it.** If he pays in one step and the quest ends in the next, nightfall can come in between, and you have the money and are too late as well. That is why he pays in three waits, one for each way it can stand with her.
- **A wait that counts keeps its count with the game.** A limit starts anew after each try, and what it opens is a wait for the player to be there.
- **A limit has no two ends.** Nightfall opens two waits, one for when he has paid and one for when he hasn't.
- **What waits for where somebody is** has nobody to tell it. The game looks at that one place in each step, and at the quest only when it has changed.

**Scripts that a compiler turns into kinds would need three things more.** The logic of all 271 scripts was played beside Dagger's in a simulation, each 300 times with triggers at random: which tasks come about, and what is done once each. It isn't the real game, and no text, place or foe was in it.

| What a script counts on | How many come out differently without it | What it would take |
| --- | --- | --- |
| What stands after `end quest`, and the tasks after it in the same pass, are still done | 54 | An end that comes when all else is quiet. Then it is 4 |
| A pass goes on after the task that has just come about, and doesn't begin again at the first | The other 4 | A look that goes on from there. Then it is none |
| Nothing comes in between two tasks of one pass | 38, if something is due in that very moment | A quest that can say that its round is over before the clock goes on |

One script never comes to rest in the simulation (`L0B50Y11`), in Dagger's way no less than in ours.

None of this is built, as nothing needs it unless Dagger ever switches.

## Checks

- **The venison** before and after: every moment at which it is asked, taken or lost, and the whole save beside it. Done for 150 stretches of days made up at random, each in one go and cut in three ways with saves and loads: 600 runs, the same to the last digit.
- **The flour** each way it can go: cleared, three sacks carried, a no, a no and going all the same, a word taken back, slept through, never answered, a log of the player's own, and the baker, the smith or the carter dead. Each in one go and cut at random, with a save and a load after every piece: the same story, the same record of who knows what, and the same goods.
- **Time:** each quest in one go, by the hour, by the minute and cut at random, with a save and a load after every step. The same waits come about at the same moments in the same order.
- **Giving back:** for every end, and for a quest that breaks in the middle, nobody and nothing is held any more, and everybody goes where the day has them.
- **Loss:** each part of each quest in Crossroads is lost once in every state it can be in. It always comes to an end that the game has named.
- **Not knowing:** what `quests` prints never says anything that isn't in the player's record. One run with the flour in the bin, and one without, print the same until somebody tells.
- **Following:** each row of [the table](#every-way-out-today) once, with a single thing and with a piece of a stack, awake and asleep, and with a save before and after. The history always ends with the right word, and the net has caught nothing. For one that is taken past it on purpose, it has.
- **Length:** a thing that changes hands a thousand times still has its first line, its last nineteen, and the right number between them.
- **Cost:** a thousand open quests, with nothing told in a step, and with one thing told that a hundred of them wait for. Neither takes new memory, also when each of them holds two people who can be lost. Measured on 2026-12-30 on a busy machine: a step takes about half a microsecond in all, and telling one thing with the look after it about 40. And a pack of a hundred things that nobody follows, moved with and without `Histories`.

## Fixes that must not be lost

Good regression cases to keep covered with tests as games switch over. Dagger's history and tasks were read at `472627d4d`. For the rows with a star, only the title and the present code were looked at. A mend whose message says nothing of quests may be missing here.

| What was fixed | Where |
| --- | --- |
| **Steps and limits** | |
| Steps begun just before the end come to their end, a last question included, also over a save | Dagger #8420 |
| A step that a limit sets off can do whatever another can | Dagger 7485c98db |
| If a limit asks you something, that quest's later limits wait for the answer | Dagger #8173 |
| Time that a step passes counts once, and a limit reached in it comes once, afterwards | Dagger #8173 |
| A step that can't be done holds up only itself, is reported once, and never counts as done | Dagger #9702 |
| Whatever you have switched off, such as films, counts as seen | Dagger #9703 |
| "Never tried yet" is kept as that, and not as a special time | Dagger c2cbf3b6f |
| Whoever comes again every night does so every night, and not only the first | Dagger #11395 |
| A quest that began another hears once how it ended, and none can begin itself in a circle | Dagger 5c2cc73cd * |
| A rest stops for a quest's question, and says why | Dagger #8173, #9835 |
| Time on the map stands still while a quest's message, offer or question waits | Dagger #10935 |
| Foes that a quest sends wait while you travel. Limits don't | Dagger #9862 |
| **Asking and settling** | |
| An offer can be answered where it is made, and the talk goes on | Dagger #10899, #8343 |
| Its buttons don't change under your finger | Dagger #9798 |
| An answer belongs to one question, outlasts a save, and can't be given twice | Dagger 167f2ef13 * |
| What can't be offered is refused in words | Dagger #11521 |
| What follows waits for the last of the pay, and comes once | Dagger 010a52bee * |
| You hear of a reward only once you can open it | Dagger e69391ac4 |
| Doing a step again doesn't lose what you had been given | Dagger c2273b3d8 |
| A bounty that you took can be earned, is paid at a place that is named, and runs out where you can see it | Dagger #11137 |
| A bounty is for one trouble, and not for the next with the same number | Dagger #11137 |
| An escort ends where the one you guard gets to, and says whether they arrived or were lost | Dagger #11182 |
| **People and places** | |
| Whoever was moved goes home when the quest ends or lets go of them, unless another has them | Dagger #11090 |
| Nobody dead is chosen, and no empty office | Dagger #11047 |
| A known person is that same person, never a copy, and isn't brought back to life by it | Dagger #11047 * |
| If two quests have marked one person, each takes back only its own | Dagger bfb3ef26f * |
| Whatever is due in a place that isn't loaded is there when you arrive, also after a save | Dagger #9695 |
| Whoever is set down has room for their own body | Dagger #11349 |
| A claim on a house outlasts unloading and a save | Dagger a0677636a * |
| No quest shuts you out of your own house, or stops you from selling it | Dagger f53596c25 * |
| A quest that ends its own quarrel doesn't end a larger one | Dagger 0c9435f1b |
| Asking whether somebody belongs to a quest makes nothing new in a step | Dagger #12139 * |
| **Things** | |
| What a quest needs can't leave your pack in any way unless the quest allows it, and you see why | Dagger #10830 |
| It stays that thing when it is split, put together, moved or saved | Dagger 96bab0fc1 |
| When a quest ends, its things go, and what has become yours stays | Dagger 9f4d57bfb, cf0a457d0 |
| A heap that a quest has emptied goes. One with other things in it stays | Dagger 134abbdb3 * |
| **The journal** | |
| A quest that is over can still be read, in the words it had | Dagger #8420, #10901 |
| What is written has the date on which it was written | Dagger #9910, #10901 |
| Those that are over stand apart from the open ones, and there is a most of them | Dagger #9589 |
| The screen of your death is above whatever a quest says | Dagger #8343 |
| A quest that doesn't exist is refused by its name | Dagger #8175 |

**Only Dagger's,** and staying there: joining a guild by an invitation, the convoy's guards in a whole region, the night curse that doesn't kill a beginner, and all that was mended in reading its scripts.

### Left for the switch to fix

These were found in Dagger's code or told by its lead. Only the last has a task.

- If somebody a quest needs has died, they are left out without a word, and the quest isn't told.
- Too late, failed, and ended without pay are kept as one and the same.
- Nothing was found that stops two quests from wanting one named person in two places.
- An offer that fails uses up the chance to ask that person, and the player sees the program's own words.
- The house for an offer isn't kept until you say yes.
- A save made in the middle of a quest is refused if the script has been changed since. That was read and not tried.
- Whoever lives in a dungeon can't be chosen until that place is known.
- A story quest that is begun by itself breaks, because it counts on what earlier ones left behind.
- Its lead also says that people are left standing where a quest put them. #11090 mended that for ends and for letting go. Whether there is another way into it has to be looked at.
- A foe that is killed in a place that isn't loaded takes the height of the floor you stand on (#12419).

## How Dagger's figures were counted

All of them at `472627d4d`, by a small script over the files and not by hand. Whoever counts again can do the same:

- **More than 200 quests:** the files in `content/worldrpg/packs/daggerfall.quests/quests`. There are 271, among them some that are only begun by name or by another quest.
- **405 time limits:** the blocks of those files with `"kind": "clock"`. 252 of the 271 have at least one.
- **240 whose own step ends the quest:** the block with `"kind": "task"` that has the same name as the limit, and in it a line that begins with `end quest`. A limit that ends the quest by way of another step isn't among them, as in "Giant Killing".
- **220 without a word:** neither that step nor any other whose `when` line names the limit has a line with `say`, `saying` or `prompt`. In 5 the step itself has one, and in 15 another step does. The journal still says that the quest has ended.
- **Nearly ninety kinds of step:** the names in `DaggerfallQuestTaskOperationKind`, in `DaggerfallQuestTasks.cs`. There are 90, and the last, `Unsupported`, isn't one. Conditions and actions are counted together. The feature list says about 80 actions.

## Not looked at

Dagger's own code for foes, guards, items put in places, and summoning was looked at only from outside. How a prison sentence passes for a quest wasn't followed to its end. The ways out of the world were read in the code and not tried. Patch's posts were searched for by the word "quest".
