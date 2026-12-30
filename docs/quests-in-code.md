# Quests, in code

For whoever builds it. What it is for the player, and [what Patch has decided](quests.md#what-patch-has-decided), stands on [the page about quests](quests.md) (#13130). [The first piece](#built-a-matter-that-runs-its-course) is built (#13212). Of the rest nothing is, unless it says that it exists today, and its names may change in the building.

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

**By typing,** in every game that registers `QuestsDebugModule`: `quests.list`, `quests.why venison`, and `quests.make venison "it is brought"`. They say and do what is so, and not what the player knows. After the last the game doesn't save itself any more.

### Still to come

| | With which step of the trial |
| --- | --- |
| `Follows`, a wait that stops being so. `Shut`, and stopping a limit | The first quest that needs it |
| `Counts`, whether a limit goes by the hours or by seconds of play. Telling with a thing: `Tell("goods moved", bin)` | 2 |
| `Offer`, `GiveBack`, `IsKnown`, and `IQuestRules` with what the asker gets and what follows once they know | 2 |
| `Part`, `Lacks`, `Let`, and what becomes of a quest when a part is lost | 4 |
| Asking the game about a quest whose kind has changed. Until then it is left out with a warning, and the save keeps it | 4 |

```csharp
/// <summary>Somebody, somewhere or something it needs: who fits, how it is held, and what becomes of it afterwards.</summary>
public sealed record Part(string Name, Func<Finding, string?> Finds, Afterwards Afterwards)
{
    /// <summary>Whether another quest may have it too.</summary>
    public bool Shared { get; init; }
}
```

`IQuestRules` is what the game is asked: what becomes of a quest when a part is lost (`Loss.Another`, `Loss.Opens`, `Loss.Over`, with `Over` if it says nothing), what the asker gets, and what follows once they know.

### Rules it keeps

1. **A look goes through the open waits in their order until one has come about.** Then the clock lets happen whatever is due at that moment and has it look again, until nothing more comes. So something else that is due may come in between two steps of one quest. The errand did so before, and the order is the same however the time is cut. A round that never ends is a fault with the quest's name in it, and stops that quest only: a thousand steps of one quest at one moment, with those of any quest that it has taken at that moment.
2. **What follows is marked as done before it is carried out,** so a save or a fault in the middle never has it done twice.
3. **Time that passes inside of a step** (a lesson, a ride) lets limits fall due, but they are dealt with when the step is over.
4. **A question to the player holds back that quest,** and no other. Its limits wait for the answer. Whether hours may pass meanwhile is the game's, by `Clock`'s rules.
5. **Ending is one act:** the end is written down, every part goes back with its `Afterwards`, errands end by `SetOut.EndFor`, claims on places and things go. If something can't be given back just now, because its place isn't loaded or a door is blocked, that is kept as still to do, and the quest is over all the same.
6. **Done and known are two facts** of one quest. What follows from the second is asked for once, when `Knowledge.GoesBy` of whoever asked says so.
7. **Nothing is asked in a step in which nothing was told.** What nobody tells, such as daylight, is asked when the clock looks, which it does only when something has happened.

### What a save needs

For each quest: its name and kind, which waits are open and which have come about, each limit with what it counts and its moment, each part with who or what it is and since when it is held, the name under which a thing is followed, what was agreed on, its end and since when, whether that is known, and what is still to be given back. Restoring tells nobody anything. For a kind that the game no longer has, or that has changed, it asks the game: go on, or end it at no cost.

### Finding what can never come

`QuestKind.Check` goes over all kinds, in a test and without a world: a wait that is never opened, a name in `On` that no part of the game ever tells, a limit that nothing starts or from which nothing follows, a step with which the quest is over and that still opens or starts something, a kind with no way to an end, an end that is named and that nothing leads to, and one that isn't named. Dagger's lead asked for the second. Once there are parts, it finds one that nothing says how to give back, too. Whether something that is waited for can ever be so it can't tell.

## Following a thing

What it is for stands on [the first page](quests.md#following-a-thing). It has nothing of quests in it and goes in a file beside the containers. A quest's part says that it wants its thing followed, and hears of its end from there. That is one of the ways in which a part is lost.

```csharp
/// <summary>What has become of whatever somebody cares about, by its own name.</summary>
public sealed class Histories(IHistoryRules rules, int keeps = 20) : IFollowsItems
{
    /// <summary>From now on it is written down. The name is given once and never again, such as "the smith's ring, 12".</summary>
    public void Follow(string name, EntityId item, in Happened first);
    public void Follow(string name, string thing, in Happened first);

    /// <summary>All that is known of it, also when it no longer exists. Null for a name that was never followed.</summary>
    public History? Of(string name);

    /// <summary>It has been made into something else, and that is followed in its place.</summary>
    public void Becomes(string name, EntityId item, in Happened how);
}

/// <summary>One line of a history.</summary>
/// <param name="What">In the game's own word: "sold", "put down", "burnt".</param>
/// <param name="In">Who or what has it now. Null at its end.</param>
/// <param name="Said">Who did it, who has it and where that was, in words, for the ledger may have forgotten them by the time somebody asks.</param>
public sealed record Happened(string What, double At, Spot? Where, ActorId? By, Holder? In, string Said);
```

- **The history goes by who or what has the thing (`Holder`), and not by the item's number.** That number is a new one every time a chest is opened again or a save is loaded, because `IContentRules.Read` makes the items anew. The game writes the name beside the item, as it writes how worn it is, and says it again when it reads. For a container that no `HoldsThings` shows, the game says whose it is.
- **So the name isn't lost while a chest sleeps, and nobody has to open it to know that it went.** What a sleeping chest holds is only a text. When the chest is taken away, every history whose last line names it gets its end.
- **A piece of a kind that lies in stacks** has its name with the stack, as `ItemMarks` has whose it is. Those already see to it that stacks with different marks never join. A stack with a name has one piece in it and is never joined or split.
- **What happened is said with the change,** and not guessed afterwards: `containers.Edit(why)`, and `Why` on a `Deal`. It has the word and who did it. A change that says nothing is still written down, as "went from here to there".
- **A net under it all.** When a container is read or written, its names are held against the histories. One that should be there and isn't ends as "lost, and nothing said how", with a warning. In a test that is a fault. It also catches whatever a game does through the Engine's own edit.
- **It is told after the change has gone through,** so a deal that is refused, or only tried, writes nothing.
- **Its length:** the first line and the last nineteen, and how many are missing between them. An end is always the last line. Once it has ended and no quest holds it, the first and the last five are kept. A game can forget a history by its name, and Worlds never does.
- **Loading an older save** brings back the history that it had then.
- **Asking** is `Of(name)` and nothing more. What a spell says is told to the player as an account in `Knowledge`, from the spell and with its hour. The history itself never goes there.
- **By typing:** `history` lists what is followed, and `history "smith's ring"` tells all of one, with `last` for the last line only. It is a developer's command, because it says what is true.

### Every way out today

Read at `89083632`, in Worlds and Crossroads. **Two things are in the way in all of them.** `IFollowsItems.Left` says "to nowhere" both for what has been used up and for what was only put away until somebody looks again. And it hears of single things only, never of stacks.

| How a thing goes | Where | Who hears of it today | What it would have to tell |
| --- | --- | --- | --- |
| **It has an end of its own** | | | |
| Eaten, baked, paid, sold to a buyer who isn't anybody | `Goes` to `Party.Nobody`, `Contents.UseUp`, `Use`, `UseStack` and `UseUnique` of an edit | `Left`, to nowhere. The deal's `Handover` says how many of what | The word for it, and who did it |
| Burnt down | `Lights`, by `Contents.IsUsedUp` | The game, by `Lights.Told`: which, where, when, and whether anything is left | That it has burnt, and what is left of it |
| Worn out | `WearsOut` | Whoever used it | A line, and no end: it is broken and still there |
| Made into something else, or taken from a heap to be worn or lit | A deal with nobody in the middle, `Wearing.PutOn` | Nobody hears that the two belong together | What it has become. The name goes along |
| Thrown out by the shop when it fills up again | `HoldsThings.Fills`, for example bread that has gone off in Crossroads | As if it were used up | That it was thrown out, and by which shop |
| Gone with a wagon that belongs to nobody | A `Flow` with `Portion.Everything`, as in `DailyBread` | `Flow.Told` hears how many times it was done | That the wagon took it along, and where to |
| **What it was in goes** | | | |
| Something put down is taken up, or is empty | `Things.Remove`, by `Contents.GoIfEmpty` | Nobody | For a thing that is followed itself: who took it. What was in it has gone elsewhere by then |
| A chest is broken to pieces | `Breaks` with `Leaves.Nothing`, by `Things.Remove` | `Left`, to nowhere, and only if somebody had opened it. What was in it is gone with it | That it was broken, by whom, and what lay in it. A game may want it to lie on the floor instead |
| A place begins anew | `Things.Forget`. `ParishMemory` does it for the ruin | Nobody. `Contents.Find` is there for a game that looks beforehand | Which place, for all that lay there or was in something there |
| Another village stands there | `VillageTrade.Forget`: `ContainerEdit.Empty`, then `Things.Forget` | `Left`, to nowhere | That it went with the village |
| A body is cleared away | `Roster.ClearBody` and `ClearOldest` | `Going` with `Parting.Cleared`, only if the body is here, and whoever is bound to them by `Ties` | Whose body it was, and where it lay |
| Somebody is taken out of the world | `Roster.Remove`, `ForgetHerd` | `Removed`, with a reason | The same reason |
| Somebody made on the spot finds no room to come | `Roster`, by `NoRoom` | The game, by who it was | That whoever had it never came |
| **It is only out of sight** | | | |
| Put away until somebody looks | `ItemContainers.Retire`, by `HoldsThings.Sleep` and whenever a place goes | `Left`, to nowhere, as if it were used up | That it was put away. No line is written |
| The same by a game's own hand | `Packs.Close` in `crossroads/Village` empties the pack and removes it | As if all of it were used up | It has to use `Retire` |
| Joined to others of its kind | `ContainerEdit`, wherever it places or rearranges stacks | `IItemDetails.CanJoin` is asked beforehand | Nothing. A stack with a name says no |
| **A save** | | | |
| Something put down whose place the save doesn't say | `Things.Restore` leaves it out | A warning | An end: "couldn't be loaded" |
| A thing that can't be made or read any more | `Things` leaves it out, and what was kept of it stays in the save | A warning | A line for each name in it, and no end: "couldn't be loaded" |
| Whatever the game itself doesn't write | Crossroads chooses for the islands which things a save has | Nobody | The net finds it after loading |
| **Past everything** | | | |
| The Engine's own edit | `ContainerEdit.Inventory`, and the store itself | Nobody | The game says it, or the net finds it |

- **Not there today:** nothing in Worlds takes a thing away because it fell into water or because a house burnt. `Falling` knows of no water, only of floors and other things. In Crossroads a burnt shop's counter is away until the house stands again. If a game has a river carry things off, it says so as with every other end.
- **A thing that turns into a number loses itself.** In `crossroads/Parish` a hammer that is taken up is removed, and a count goes up by one. Whatever is followed has to stay a thing.
- **A place that begins anew has its things a second time,** also those that you have carried off. Only the first has the name.
- **The three games have ways of their own.** They weren't looked at for this. Each game goes through its own before it follows anything, and the net shows which were forgotten.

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

If somebody wrote it anew for Worlds, it would be this. It was written before the first piece was built, so it opens and ends in `Then` what now stands beside it. `guild`, `caves`, `foes`, `says` and the like are the game's.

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
| The order of tasks in the file | The order of the waits. Dagger goes through all of them once in a pass, without anything else in between. Here the clock comes in after each. Whether a script counts on that is for the fifth step to find out |
| `end quest`, with two more passes afterwards | `End` after the round. Steps that had begun, and a last question, come to their end first (#8420) |
| Actions that never run twice, such as pay | What is marked as done stays marked when a wait is shut |
| `Clock` | A limit that counts world time. Its length is worked out as today |
| `Person`, `Place`, `Item`, `Foe` | Parts. What fits is Dagger's own search |
| The nearly ninety kinds of step | Stay Dagger's: conditions inside of `IsSo`, and actions inside of `Then` |

This was read and thought through for one script, and not tried. The fifth step of the trial tries its like. The first thing to look for in Dagger would be scripts that lean on a task seeing what a later one did in the pass before.

## Checks

- **The venison** before and after: every moment at which it is asked, taken or lost, and the whole save beside it. Done for 150 stretches of days made up at random, each in one go and cut in three ways with saves and loads: 600 runs, the same to the last digit.
- **Time:** each quest in one go, by the hour, by the minute and cut at random, with a save and a load after every step. The same waits come about at the same moments in the same order.
- **Giving back:** for every end, and for a quest that breaks in the middle, nobody and nothing is held any more, and everybody goes where the day has them.
- **Loss:** each part of each quest in Crossroads is lost once in every state it can be in. It always comes to an end that the game has named.
- **Not knowing:** what `quests` prints never says anything that isn't in the player's record. One run with the flour in the bin, and one without, print the same until somebody tells.
- **Following:** each row of [the table](#every-way-out-today) once, with a single thing and with a piece of a stack, awake and asleep, and with a save before and after. The history always ends with the right word, and the net has caught nothing. For one that is taken past it on purpose, it has.
- **Length:** a thing that changes hands a thousand times still has its first line, its last nineteen, and the right number between them.
- **Cost:** a thousand open quests, with nothing told in a step, and with one thing told that a hundred of them wait for. Neither takes new memory. Measured on 2026-12-30 on a busy machine: a step takes about half a microsecond in all, and telling one thing with the look after it about 40. And a pack of a hundred things that nobody follows, moved with and without `Histories`.

## Fixes that must not be lost

Each becomes a test before a game switches. Dagger's history and tasks were read at `472627d4d`. For the rows with a star, only the title and the present code were looked at. A mend whose message says nothing of quests may be missing here.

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
