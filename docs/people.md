# People

Design guide for people in Worlds and Crossroads (works alongside [noticing](noticing.md)). Early direction and open tradeoffs are noted below; leave room for implementation judgment as games adopt pieces of it.

**The idea:** a person is an [actor](actors.md) with a life: a home, work, a day, people of their own and somebody they serve. Where they are at any hour follows from that life and from what has happened to them. What they do about something follows from what they know, never from what is true. Word goes from one to another as fast as somebody carries it, and what they feel has reasons they can name.

An early rough feel was giving everyone a day and a name without turning the whole thing into a heavy colony simulation, so a village feels alive without eating the machine. Treat that as a starting feel rather than a rule: if a lighter rules-based simulation turns out easier to tune than hand-crafted schedules, follow what works better in practice.

What you would notice first:

- **In Dagger** people run from a fight in the street, and one of them runs for the watch. On other days they walk to somewhere and no longer just about. A family turns against you once somebody has told them what you did, and not in the same moment.
- **In Wandering** people remember you a little, and the innkeeper's news is about something that happened. When a stranger is hurt in the street, somebody helps, one goes for help, and the rest go in.
- **In the new game** a commander acts on the report he has. It may be an hour old, and wrong.

## Why

- **Nearly nobody reacts to anything.** In Dagger nobody runs from a fight in the street, and a townsman whom you strike goes on as before. What follows is a report, and later perhaps the family's revenge. The report reaches the watch by itself, without anybody going there. Only householders whom you wake at night shout at you. In Wandering everyone within 20 metres runs in for an hour, but only from a blow of yours, and nobody knows afterwards who it was.
- **News has no source.** In Dagger a town has heard something or it hasn't. You can't learn from whom, and it is always right. Within some eight squares of the map it is known at once, and beyond that it goes at a courier's speed. You can meet those couriers, rob them, or carry a dispatch yourself, and that is the part worth keeping. A local family knows of a wrong at once, wherever its members are. In Wandering the innkeeper's news is a few fixed lines about nothing that has happened.
- **Feelings are for you alone, and have no reasons.** Dagger keeps a number for each person and one for each family. What it was about is mostly lost. No two townspeople like or hate each other. In Wandering nobody remembers you.
- **Where somebody is has one good rule in each game, and a few exceptions beside it.** Wandering copied part of Dagger's, so every mend has to be made twice. In Dagger, sleeping hours stand in a list of their own, and somebody whose house is full is simply nowhere. In Wandering, going by the code, a shopkeeper serves you at midnight while the timetable has them in bed.
- **The new game needs all of this from the start,** and at three sizes. Its planner wants a shot that two newspapers blame on the wrong man, and a commander who decides on the best report he has.

## A person

| Part of a life | What it says | Where it is kept |
| --- | --- | --- |
| Home | The house they live in and the bed that is theirs | Worked out from the seed, as today. Only a move is saved |
| Work | The [post](actors.md#a-post-is-not-a-person) they hold, if any. The post says where and at what hours | The post, as today |
| Day | What they do at which hours when nothing else comes up | A list of the game's, for their kind of work, with their own habits |
| People of their own | Household, kin, friends, and in what way | Worked out from the seed. A marriage or a quarrel is saved |
| Whom they serve | A master, a town, a company, one of the powers | The post says it for as long as they hold it. A loyalty that isn't paid for is their own |
| What is theirs | Their things | [Things](things.md#whose-it-is) says it already |

- **There is no second list of people.** The ledger has the number, what became of someone and where they are. The life hangs on the same number, and only what has changed about it is saved. An untouched villager still takes no room.
- **The game says what lives there are:** trades, names, families, how old, how many. Worlds asks for one person's life and doesn't care where it comes from. Dagger starts from the people its data puts somewhere and gives them families. Wandering starts from houses and fills them.
- **What can be worked out isn't written down.** Who lives in this house, whose master this is and which posts stand empty are answers. That way they can't disagree with each other. Underworlds does it like that.
- **Any part may be missing.** A beggar has no home, a hermit no kin, an animal only a den and a day.

## Where are they, and what are they doing?

**One question, answered in one way:** given this person, this hour and this weather, where are they, what are they doing there, and until when? Both games have that rule, and Wandering's part about rain was copied from Dagger's.

There is a list of reasons to be somewhere. The first that applies wins:

| | Reason | For example | Saved? |
| --- | --- | --- | --- |
| 1 | What became of them | Dead, or down where they fell | Yes, in the ledger already |
| 2 | They are with somebody or on their way | With you, on a journey, in a cell | Yes, in the ledger already |
| 3 | Something they have set out to do | Going for the guard, waiting for you about a quest | Yes |
| 4 | Fear | In the inn until it has been quiet for an hour | Yes |
| 5 | Hurt | In bed until half healed | No, it follows from the wound |
| 6 | Weather | Indoors, a few minutes after the rain began | No |
| 7 | A special day | The harvest feast | No |
| 8 | Their day | Behind the counter from eight | No |

- **The order and the lines are the game's.** This is only how it might look. A game that has no feasts leaves the line out. One with prayers at noon puts one in.
- **Every reason says when it ends,** or what ends it. "Until it has been quiet for an hour" is fine. "Until somebody remembers to send her home" isn't. When its cause is gone, it ends too: nobody waits for a quest that is over.
- **It doesn't matter who asks or when.** Early or late, and how long somebody stays out in the rain, come from their own number and the day. So you may sleep a week, or come from the other side, and it is the same.
- **Nobody is in two places, and no two on one spot.** Every place says how many it holds. When it is full, the rest do the next best thing.
- **Asking never hands out a place, it only looks up who has one.** The inn's ten chairs are given out in two ways, and both are over before anybody asks:
  - **For the usual day, to the whole town at once.** For each part of the day, and again when the weather turns, everybody is counted whose day would bring them there, whether or not somebody is looking at them. Their own numbers say who comes first. It is as if nobody had been called away: whoever is keeps their chair, and it stays empty.
  - **To whoever comes in addition,** because their house is gone or they are on the run. They ask at that moment, in the order of the game's list, and get what is free. If two ask at the same moment, their numbers decide. What they got is saved with their reason to be there. Those chairs are missing from the next part of the day, and one that is given up is free from then on.
- **When the house is gone,** the game's list says who takes them in: kin, the inn, the temple, the next village. If nobody does, they leave, and are on the road. The [place](places.md) says whether one can still live in it. The same goes for work: a smith without a forge has no post, and an idle day.

**Near you they walk there. Far away they are there.** The answer is the same, and only the legs differ.

- What they do about it near you is walking, opening doors and sitting down, which Worlds has. Whoever set out a few minutes before you came is met on the way.
- When hours pass at once, each is set where the answer has them, before you see it, as [time](time.md) has it.
- Nobody vanishes or appears before your eyes, except through a door.
- **Not all in one instant.** The town's changes at eight o'clock are spread over the next seconds, a few a step. A change of the ground makes nobody look for a new way whose own way it doesn't touch. In Port Lee both together stopped the game for a third to half a second (rusty-wandering #12696).

**While they stand,** they keep the way their place faces, never into a wall or a corner. By default they glance about a little and turn to you when you talk to them.

### The list, in code

The list and its answer are `RustyWorlds.Days`. What puts somebody on an errand after a shot is [below](#the-answers-in-code).

```csharp
Reasons reasons = null!;            // The two need each other.
SetOut setOut = new(over => reasons.Settle(clock.Now, over.Select(one => one.Entry.Who)));
reasons = new(towns,
    Reason.WhatBecame(ledger),    // Dead, or down.
    Reason.WithSomebody(ledger),  // In company, or on the way.
    setOut.AsReason(),            // Going for the guard.
    new Reason("no home any more", ShelterOf),
    new Reason("their day", DayOf) { IsUsual = true });

// When a part of the day begins.
reasons.Begin("village", people, clock.Now, day);
// Who, what, where and until when. It only looks up.
Being? being = reasons.Now(mara, clock.Now);
```

- **A line is a question about a person and a moment.** It answers with a `Stay`: what they do, where, and until when. Without an `Until` it is refused.
- **`Where` or `InTown`.** `Where` is a spot, or somebody's company. `InTown` is a list of wishes, and which place they get is shared out by the [town](towns.md#what-a-town-says-in-code). If none is free, `Being.Seat` is null. Give the list a last wish that always works, such as a spot in the open.
- **A line with `IsUsual` is part of their usual day.** Its places are shared out for the whole town at once. It goes by who they are, the hour and the weather, and by nothing that has happened since, because a loaded game asks it again.
- **Every other line calls somebody away.** Their usual place stays theirs and empty, and what they want there they ask for in addition. Only the dead and the gone leave their place to somebody else (`Stay.KeepsPlace`).
- **What somebody falls back on is said once.** With a line for those without a home, the usual day names their own bed and nothing else. If it names a guest's bed as well, whoever loses their house takes up two.

**When the game says something**

| What happened | What it says |
| --- | --- |
| A part of the day begins, or the weather turns | `Begin`, for each town that is played, always in the same order |
| A game is loaded | `Resume` with the same people, before anything else |
| Somebody sets out, is back, dies or lives again | `Settle`, with all of whom it is true at that moment |
| Errands are over | `Settle`, in what `SetOut` is given above. It gets all that end at one moment together, so that the turn decides who comes first |
| A house burns or stands again, or an inn has more beds | `Town.Say`, then `SettleAll` |

- **Settling is what hands out and gives back.** First everybody gives up what they don't need any more, then whoever needs a place asks, by their turn and their number. If something has become free, those who had asked in vain ask as well. Whoever has what they need keeps it, so it does no harm to say it once too often. If it is forgotten, a bed stays taken.
- **What was asked for in addition is given up for the next errand.** Whoever sleeps at the inn because their house is gone, and goes for the guard, may find the bed taken when they are back.
- **A place is known for the present only.** Whoever goes to bed half an hour before the others has no bed yet, and `Being.Seat` is null. Give them a part of the day of their own, or let them walk home first.
- **The list looks after everything somebody asks for in addition.** So a game that has one doesn't call `Town.Ask` for the same people itself.
- **What they have set out to do is saved** (`SetOut.Read`). What was begun last comes first, and the one before it goes on when it is over. Put it on the clock's list with `new Due("what they set out to do", () => setOut.NextAt, setOut.SettleAt)`. When a quest is over, `setOut.EndFor("the smith's quest")` ends it for everybody and says how many that were. `setOut.EndAll(who)` is for whoever has died.
- **Asking about anybody** shows which reason has them, and which would come next.

## What they do about something

A shot in the street, a theft, a fire, a friend on the ground. Somebody who learns of it, by whatever way, gives an **answer**.

| Kind of answer | Near you | Far away |
| --- | --- | --- |
| Let it be | They go on with their day | The same |
| Look | They turn, or go to the window or the spot | They learn more, if there is more to learn |
| Get away | They run, and stay in for a while | They are indoors until then |
| Help | They go to whoever is down | Whoever it is gets up sooner |
| Tell | They go to somebody and say it | It is said, after as long as the way takes |
| Take up arms | They get what they have and stand by their own | They count among those who fight |
| Shut up shop | The shutter comes down | The post is shut until then |
| Go and see to it | They set out on an errand | The same, as a [journey](journeys.md) |

- **The game chooses, and can add kinds.** Its list says which answers fit: by what happened and to whom, how near, how sure they are, who they are and how they feel about those concerned. Nobody but the smith's brother runs towards the shot. How likely each answer is are the game's numbers.
- **They go by what they know.** If they were told that the pedlar did it, they shun the pedlar.
- **Not all the same, and not all at once.** Each has their own dice for each happening, and their own moment of fright. So the same people who know the same always do the same.
- **They see what others do.** If somebody is running for the guard already, they needn't. The game says how many it takes: one or two who tell, three who help. The rest get out of the way.
- **An answer is a reason to be somewhere,** and goes on the list above. It ends, and then the day goes on. That is why it works far away and while hours pass, without anybody walking.
- **Whoever answers leaves what they were doing.** A watch that runs to a fire leaves its gate open, and somebody else may be waiting for that.
- **It can be stopped.** Whoever holds up the girl who runs for the guard keeps him from hearing of it, until somebody else tells him.
- **It passes when the danger is near.** Somebody with a wolf before them doesn't ask this list. Their [mind](actors.md#seven-rules) sees to that, as it does today, and hands back when it is over.
- **What the protected are spared stays so.** Wandering's townspeople, and whoever else a game marks, can be knocked down, whatever they answer, and never die by chance.

**Agreed signs** are the game's: two strokes of the bell mean that a delivery has come. That somebody heard two strokes belongs to noticing. What it means to them, and to a stranger, is a line in a list. So a bell says that something came, and never how much.

### The answers, in code

`RustyWorlds.Answering` has it. An answer is called a `Response` there. The game has a list of them, says what each is worth to whom, and what they do for it is a `Stay` like any other.

```csharp
Response[] list =
[
    new("runs home", one => 3 * (1 - Courage(one.Who)), one => new("runs home", Ends.On(one.At + anHour)) { InTown = AtHome(one.Who) }),
    // Only whoever knows that somebody is hurt. Two are enough.
    new("helps", one => one.Learned.Account.Who is null ? 0 : 4 * Courage(one.Who), GoesToThem) { Takes = 2 },
    new("lets it be", _ => 1, _ => null),
];
Responses responses = new(rules, list, setOut, decided => reasons.Settle(decided[0].At, decided.Select(one => one.Who)));

// Somebody has seen it, heard it or been told:
responses.Learns(mara, learned, clock.Now);
// On the clock's list, after whoever arrives and before whoever leaves:
new Due("what they do about it", () => responses.NextAt, responses.SettleAt),
```

- **What they know stays in the [record](noticing.md).** A `Concern` has what they take to be so at that moment, and what others do whom they can see. Whatever else a game asks for in there, such as where the player is, makes near and far differ.
- **Every happening is a matter of its own,** such as "shot 12". Its name is also the errand's name in `SetOut`.
- **They decide when the fright is over** (`IResponseRules.Fright`), by what they have learned until then. If they learn something at which one is frightened for less long, they decide sooner. So a guard can wait half a minute for somebody to come after a bang, and go at once when somebody does.
- **They think again** when the game says that they have learned enough more (`Again`). What they were at then ends.
- **Down or dead:** say `EndAll` to both `SetOut` and `Responses`.
- **Asking about anybody** shows what each answer was worth to them, what their dice said and what they went by. Give the `Responses` to the `Inspector`.
- **Two things are the game's own:** how somebody comes to know of it, and what comes of it when they arrive. Near the player their senses and their legs say so. Far away a rule does: who was in the open with nothing in between, and how long the way is. Whoever is on the way when the player leaves takes as long as is left of it.

**To see it:** go to a village on the island and type `shot`, or take "A shot at the well" on the developer menu. With `fire` it is you who fires. `crossroads/Towns/TownAnswers.cs` has what they do about it, and `TownTalk.cs` what they say.

## How word travels

**Somebody has to carry it.** There are three ways, and each has its speed.

| Way | How fast | Can it be stopped? |
| --- | --- | --- |
| **Talk** between people who spend time together: a household in the evening, guests at the inn, a customer at the counter | As fast as people meet. Between places, as fast as people travel there anyway | Hardly |
| **Somebody or something sent:** a girl to the guard, a rider, a letter, a wire | As fast as the way takes, or at once by wire | Yes. Hold up the rider, cut the wire, or be there first |
| **Something that keeps it:** a board, a watch book, a newspaper, a loudspeaker in the square | Whoever comes by learns it, from the moment it is there | Tear it down, or write something else |

Gossip in a village, Dagger's news from the next town, word of a storm in Wandering and a dispatch to a commander are then one rule at four sizes.

- **What is told is an account:** what happened, when and where, who did it, and who says so. As a rule it is made from what the teller knows. It never gets better on the way. It may lose something: "the tall pedlar" becomes "a stranger". The record of it is the one on the [noticing](noticing.md) page, and one shot stays one shot, however many tell of it.
- **It can be wrong,** because somebody guessed, put two things together wrongly, or lied, and never because a die said so. Whoever is told can't tell the difference.
- **A lie is an account that differs from what the teller knows.** The guest says that the pedlar fired. What he knows himself doesn't change, and it is noted that he said this, and to whom. The guard now has an account of the same shot, with the pedlar in it, from the guest. Why somebody lies is the game's to say.
- **An account keeps its first source.** Whoever passes it on passes on that it began with the guest. So two papers that quote each other are still one voice, a lie as well as a true word, and whoever asks both where they have it can find that out.
- **What happened last counts, and not what was heard last.** Bells at 09:28 count for more than a note from 09:25 that comes in at 09:29. How two accounts are weighed is on the [noticing](noticing.md#rules) page: what they hardly believe never outweighs what they are certain of.
- **A correction changes what they do next.** It doesn't undo what they have done.
- **People choose whom they tell.** To their own they tell all, to acquaintances some, to strangers what everybody knows. The game says what is worth telling and what is kept back. When somebody keeps something back, you can see that they do.
- **Creatures can tell too,** if the game says so. A scout that has smelled food brings its den to the trail.
- **You are part of it.** You can be the one who tells, whispers, lies or carries the letter, and they go by that as by anyone's word.
- **A post passes on at once, and a memory doesn't.** When the captain falls, his second gives the orders from the next minute. What the captain alone had seen, the second doesn't know, unless it was told or stands in the watch book.

### Talk, in code

`RustyWorlds.Telling` has it. It keeps nothing of what anybody knows, for that stands in the [record](noticing.md).

```csharp
Talk talk = new(rules, knowledge, (who, learned, at) => responses.Learns(who, learned, at));

// Whoever is at one place is in one company. The game says who comes and who goes.
talk.Joins("mara", "the last house", clock.Now);
talk.Leaves("mara");
// On the clock's list, after whoever arrives and before those who decide what to do about it:
new Due("what they tell each other", () => talk.NextAt, talk.SettleAt),

// The messenger is there.
talk.Tell("brother", "guard", clock.Now, "shot 12");
// The guard writes it down, and Mara comes by.
talk.Tell("guard", "the board", clock.Now);
talk.Reads("mara", "the board", clock.Now);
```

- **Everybody in a company says what they know after a while** (`ITalkRules.Until`), and again when they have learned something more. Whoever knows nothing costs nothing.
- **The game says what one says to another** (`ITalkRules.Says`): the account they have, the same with something left out, nothing, or something else.
- **Something else is a lie.** `Talk` sees that by itself, because it isn't in what they know. It gets a number of its own and begins with them, and told again it is the same lie. `Talk.Lies` has them all.
- **`KeepsBack`** says that they leave something out on purpose. `Tell` counts it, so the player can be shown that there is something.
- **Say only what is worth telling.** If somebody knows five accounts of one shot, have them tell the best. Otherwise everybody soon has all five.
- **Paper is a holder like a person.** A board that is torn down is `Knowledge.Forget`.
- **A messenger needs nothing of their own here.** Their errand is a `SetOut` entry, near the player their legs say when they are there, and far away the length of the way does. A rider or a letter between places goes on a [journey](journeys.md). `Tell` is for the moment at which they arrive.

## What they feel, and why

A feeling goes from one person to **anybody**: you, a neighbour, a family, a town, one of the powers. It has reasons, and the feeling is what they come to together.

> **Mara, about the guard Ostler: cool.** He let her brother's killer go (her mother told her, in spring, weighs much, doesn't fade). He carried her water when she was ill (last week, weighs little, gone in a month).

- **Each reason keeps** what it was, in a few words, when, how they know of it, how much it weighs, and how fast it fades. Some never do. So a grudge can outlast the memory of the evening itself, and somebody can say why they won't serve you.
- **They feel about what they know.** Nobody resents what they haven't heard of. If your theft is blamed on the pedlar, the pedlar has the trouble.
- **It spreads as word does.** Whoever loves the smith minds what you did to the smith, a little less, from the day they hear of it. How much less is the game's.
- **It can be settled:** paid for, made good, forgiven, or fought out. The reason stays and no longer weighs, so somebody can still remind you of it.
- **Liking and fear are two things,** and each reason weighs on one or on both. A town can hate its lord and still do as he says.
- **Whoever knows nothing of you** goes by what their side thinks of yours, and by what is said about you in town.
- **Few are told.** Many small reasons about one person are told as one: "you have often been kind". The weighty ones stay by themselves. Underneath each is kept, so that it can fade, be settled or be put right by itself.
- **There is one owner.** Whether somebody attacks you, stands by you or lets you be is in the ledger today as one word. That word then follows from the feeling, by limits the game sets.

### Feelings, in code

`RustyWorlds.Minding` has it. It asks the [record](noticing.md) what somebody knows, and keeps only the reasons that come of it.

```csharp
Feelings feelings = new(rules, knowledge, (who, toward, attitude, at) => ledger.Hold(Of(who), Of(toward), attitude));

// Somebody has seen it, heard it or been told. Say it wherever you say it to the Responses:
feelings.Learns("mara", "shot 12", clock.Now);
// Something was between the two, and nobody has to hear of it first:
feelings.Feels("mara", "water in spring", new Felt("ostler", "he carried her water", Liking: 2, Fades: aMonth), clock.Now);
// Paid for, made good, forgiven or fought out:
feelings.Settle("mara", "ostler", "he has paid for it", clock.Now);
// On the clock's list, after what they tell each other and before what they do about it:
new Due("what they feel", () => feelings.NextAt, feelings.SettleAt),
```

- **The game says what a thing they know does to them** (`IFeelingRules.Feels`): about whom, in which words, how much it weighs for liking and for fear, and after how long it is gone. To have it spread, look at how they feel about whoever it was done to (`Feelings.Of`).
- **What they feel before anything has happened** is `Usual`: about those of their house, about a stranger. It is worked out and not kept.
- **`Limits` says from where on somebody is a foe or a friend.** Only what has happened makes them one, so a kindness never makes a foe of somebody whose side dislikes yours. Hold nothing in the ledger about the same two beside this.
- **They go by what they know now.** If they were wrong about who it was, the reason goes over to the other one.
- **Being told again changes nothing,** also after it has faded or was settled, until they have forgotten the matter itself.
- **`Why`** has the reasons, the weightiest first, in words that they can say. Of more than `Most` the least are told as one. Each is kept until it has faded and they have forgotten the matter, so give small things a time after which they are gone. Give the `Feelings` to the `Inspector`, and it shows them with when each is gone.
- **Down for good or gone:** `Forget`. **A save** needs `Read` and `Restore`, after the record's.
- **What it costs,** measured with 300 people who have three reasons each: about 4 millionths of a second for a new reason and 0.3 for asking about one of them, with no new memory for asking. Nothing is done in a step in which nobody learns anything. A save has 120 KB of it.

**To see it:** `fire` in a village on the island, wait for the notice, and talk to them. The developer menu says what each feels about you and why, and `town.feels` prints it. `crossroads/Towns/TownFeelings.cs` has the numbers.

## Talking, coming along, taking over

**Talking** is a list of things one can ask or say, like the [uses of a thing](things.md#what-can-be-done-with-it). Each has its words, when it is offered, why it isn't now, and what comes of it.

- **Somebody knows a thing or doesn't, and sticks to it.** Where the smith lives, a neighbour knows and a traveller may not. What they have seen or heard comes from what they know, and with it "who told you?"
- **Whether they say it** goes by how they feel about you, and by what they keep back.
- Tone, skill, faces and every word are the game's. Dagger keeps its manners, and Wandering its few warm lines.

[In code](#talking-in-code) it is `RustyWorlds.Conversing`.

**Somebody who comes along** is the same person with a new master and a mind that follows you. Following, waiting, keeping out of the way, coming through doors and catching up are in Worlds. New is why they stay: a wage, a promise, a liking, or fear. The reasons are looked at on the day a wage is due and whenever something happens between you. When none is left, they say so and go home, or turn on you if you gave them cause. Meanwhile their post at home has somebody standing in.

**Taking over.** A post names a usual holder and sometimes somebody standing in. New is that it can pass on for good, on a day the game sets, to somebody it names: first kin, then somebody of the town, then somebody who has to travel there first. That is the same for a shop, a captain and, in the new game, a crown. Who has a claim, and what a throne means, are each game's.

### Talking, in code

`RustyWorlds.Conversing` has the list and no window. A game shows it among the uses of somebody, or in a window of its own.

```csharp
Conversations talk = new(rules,
[
    new(new Verb("ask", "Asks what they know of the shot."), _ => anyShot ? "What do you know of the shot?" : null, spoken => WhatTheySay(spoken.Who)),
    new(new Verb("who-told", "Asks from whom they have it."), _ => anyShot ? "From whom do you have it?" : null, spoken => FromWhom(spoken.Who)) { After = "ask" },
    new(new Verb("sorry", "Says that you are sorry."), _ => "Say that you are sorry", spoken => Settles(spoken.Who)) { WhyNot = _ => isFighting ? "Not now." : null },
]);

// Among the uses of a person, or as a list for a window:
talk.Offer(new Spoken("mara", "player", clock.Now), uses);
// One of them is chosen. Show the words, and do what else has to come of it in the answer:
Said? said = talk.Ask(new Spoken("mara", "player", clock.Now), "ask");
```

- **Not offered, or not now.** Without words there is nothing of the kind to ask. With `WhyNot` it stands in the list and says why it can't be asked.
- **One question after another.** `After` names what has to have been answered in the same conversation. That is over after `Lasts` without a word, when an answer `Ends` it, or when the game says so (`Part`).
- **They needn't let themselves be asked.** `Refuses` is what somebody says instead, because they are in a hurry or want nothing to do with whoever asks. Then nothing else comes of it.
- **The same question gets the same answer** as long as they know and feel the same. So work the answer out from the [record](noticing.md) and from what they [feel](#feelings-in-code), and throw no dice for it. When they tell something, pass it on with `Talk.Tell`: whoever asked knows it from then on, and from whom.
- **What was said** is kept, some ten lines for every two (`With`), for a game that wants to refer to it. It needs `Read` and `Restore`. Give the `Conversations` to the `Inspector`, and it shows what each was asked and what they said (`About.Says`).
- Tone and skill have no place of their own yet: a game with several tones works them into its words, its `Refuses` and its answers.

**To see it:** `fire` in a village on the island, and ask the people there: Use at somebody, or `ask kaya`, `who-told kaya` and `mind kaya` by typing. Ask again the next day, and a week later. `town.heard` prints what you have been told and from whom. `crossroads/Towns/TownAsking.cs` has the list.

### Coming along, in code

`RustyWorlds.Actors.Companions` coordinates a leader's small party on the same `ActorId` identities over `Ledger`, `Roster`, `Sides`, and optionally `Locations`, `ClearSpots`, `Contents`, and `Yields` (#13400).

```csharp
Companions companions = new(player, ledger, roster, sides, rules, locations, clearSpots, contents, yields);

companions.Join(guard, clock.Now, CompanionOrder.Follow);
companions.OrderStay(scout, clock.Now, at: gateSpot);
companions.OrderGuard(knight, clock.Now, actor: player);
companions.GiveItem(guard, ItemDefinitionId.Parse("bandage"), 1, new Cause("supplied", player));

// Wire into ICrossingRules.Party / ICrossingRules.Moved so restricted companions wait outside on commit
// and failed crossings never mutate companion state:
//   Party: companions.FilterCrossingParty(trip, along);
//   Moved: companions.OnCrossingMoved(trip, arrivals);
```

- **Orders and identity:** `Follow`, `Stay`, and `Guard` (an actor or a fixed `Spot`) keep the actor's existing `ActorId`, update `Roster` whereabouts (`Whereabouts.InCompanyOf` or `Whereabouts.At`), align `Side` while in service, and restore prior side and protection when dismissed or leaving voluntarily (`ICompanionRules.DepartureReason`).
- **Friendly fire and betrayal:** `NoteFriendlyFire` tracks hits and damage across saves; `ICompanionRules.OnFriendlyFire` chooses `Tolerate`, `Warn`, `Leave`, or `TurnHostile` (persisting `Attitude.Hostile` in `Ledger`).
- **Pack handover:** `GiveItem`, `TakeItem`, and `Exchange` run atomically through `Contents` + `Deal`, respecting capacity limits, `Container.LetsGo` (`ContainerStop.Kept`), full-pack swaps, and `Histories`.
- **Safe regrouping and crossings:** `Step` and `TryRegroup` regroup separated or stuck followers onto clear floor via `ClearSpots` without teleporting across walls or into blocked space. Restricted companions (`ICompanionRules.MayCross == false`) are held back cleanly at the entrance on commit and rejoin automatically when the leader returns to shared ground.
- **Mortality and defeat extraction:** `ICompanionRules.Mortality` chooses `Mortal` (dies and leaves service, staying dead in `Ledger`) or `Protected` (downs and recovers in service). `TryPlanExtraction` / `BeginExtraction` hand a surviving rescuer's `DefeatPlan` straight to `DefeatRecovery`.
- **Minds and saves:** `Evaluate` and `CompanionMind` run with zero per-step allocations, skip yielded actors (`Yields`), and expose `LeaderDown` for `Courage`. Save and restore with `Companions.Read()` / `Restore(CompanionsState)`.

## Few or many

| | A village | A town of hundreds | A country |
| --- | --- | --- | --- |
| **Who they are** | Everybody by name | Everybody can be asked, and is somebody when you do | A number, with how many of each trade. Somebody becomes a person when you meet them, or when something hangs on them |
| **Where they are** | Worked out for everyone | Worked out for those near you, and for whomever somebody asks about. Only scarce places are given out for the whole town | Not at all. The number says how many work, eat, fight or flee |
| **Who has heard** | Each by themselves | Those it concerns by themselves. For the others the town's talk: how far has this got? | The town knows it, or the paper, or the commander |
| **What they do about it** | Each by themselves | Those it concerns, each by themselves. For the others the talk says what it leads to: half of them stay in tonight | The town as one: it shuts its gates |

- **Whom it concerns** is easy to say: who was there, their kin and friends, whoever holds a post that has to do with it, and whom they tell by name. That should be some twenty people and not two hundred.
- **For everyone else a town's talk is one line:** what, since when, and how far it has got. Whether this one woman has heard is worked out when it matters, from that line and her own number. The answer is then hers and stays the same. The same goes for whether she is one of those who stay in. So a town doesn't change because you walk through it.
- **Whoever becomes a person comes out of the number,** and is always the same one in the same house. If you leave and nothing has changed about them, they go back into it. If something has, they stay a person. A herd is counted like that today.
- **When many die far away,** those whom somebody knows are asked for one by one, with the same chance as everyone. The rest are taken off the number. That is settled when it happens, so it doesn't matter whom you look for first. If the game protects them, they are down and not dead.

### Many, in code

Who they are is a [herd](actors.md) in the ledger: so many, each with a number that is theirs for good. What is said among them is `Rumours`, in `RustyWorlds.Telling`. The place they live in is a holder in the record of what people know, as a notice is.

```csharp
Rumours rumours = new(rules, knowledge, (who, learned, at) => feelings.Learns(who, learned.Account.Matter, at));

// Somebody comes home and tells it. The one whom Talk tells what somebody has learned passes it on, and the place begins to talk about it:
talk.Tell("tam birch", "the farms", clock.Now);
if (who == "the farms") rumours.Learns(who, learned, at);
// You meet one of the three hundred. They have heard by now what they would have:
rumours.ComesOut("nan ford", "the farms", clock.Now);
// They are gone again. If nothing of their own has happened, nothing is kept of them:
rumours.GoesBack("nan ford", clock.Now);
// On the clock's list, after what people tell each other:
new Due("what is said on the farms", () => rumours.NextAt, rumours.SettleAt),
```

- **How something gets about** is the game's `Spread`: after how long half of them have heard, how many ever will, and for how long they talk about it. `HowFar` says how many have by now, as a share.
- **Whether and when one of them hears of it** (`HearsAt`) follows from the line and from their name. It changes nothing, and is the same whether you ask early, late or never.
- **What they do about it** goes the same way: `IsAmong("nan ford", "stays in", 0.5)` is always the same answer for the same one, and true for half of them.
- **Whom it concerns** (`Concerns`): they are told by name. They hear of it for certain, before half of the others have and while it is still talked about, and are somebody from then on.
- **Whoever has come out of the number** hears the rest when it comes to them, on the clock, and `learnt` says so. For whoever has just come out, that is told with the moment at which it was, so call `Feelings.SettleAt` afterwards.
- **Back into the number** goes only who knows nothing but what is said at home, and has nothing still to hear that concerns them. Look first at whatever else the game has of them: whether they are hurt, whom they mind, what you have between you.
- **When nobody talks about it any more,** whoever is only a number knows nothing of it. Whoever is somebody keeps it for as long as they remember things.
- **What it costs,** measured: 0.5 thousandths of a second for somebody to come out of the number where 200 places have twenty things each to talk about, 0.1 millionths for asking whether one of them has heard of one thing, and nothing in a step.
- **Not there yet:** many who die far away.

**To see it:** in a village on the island. Three hundred people live on the farms round about, and by day one after another comes in, stands about the well and goes home with what they have heard. `fire`, and wait until the next day: kin of whoever was hit come to see how they are, and want nothing to do with you. Half of the others who have heard stay away for a day. `town.folk` prints what is said on the farms and how many have heard of it. `crossroads/Towns/TownFolk.cs` has the numbers.

## How it plays out

A summer evening in a street with a shop, an inn and a house. Just after nine a guest of the inn quarrels with the shopkeeper and shoots.

| Time | What happens |
| --- | --- |
| 21:04 | The shot. The shopkeeper goes down. Mara is at the well and sees who it was. Her brother, indoors, hears a bang. Their grandmother sleeps |
| 21:04 | Mara runs home. Her brother looks out of the window. The innkeeper sees Mara run, and goes to the shopkeeper to help |
| 21:05 | Mara tells her brother, and he goes for the guard. Mara doesn't have to |
| 21:07 | The guard has heard the bang, and is on his way to it. He meets the brother, and now he has a name, from somebody who has it from Mara |
| 21:30 | The guests at the inn know that somebody was shot, by "a stranger" |
| 22:00 | The grandmother wakes and is told |
| Next morning | The counter is kept by a cousin. He knows of it and won't serve strangers |
| A week later | The shopkeeper is back, and remembers who helped. The next village talks of a killing. A traveller had heard of a shot and of a man on the ground, and drew his own conclusion |

If you had held up the brother at the well, the guard would have come all the same, for the bang. He would have looked for the gun and had no name. If you had been miles away, the same people would have done the same with what they knew. Only two things are found out differently near you and far away, as in a [fight](far-fights.md): who saw or heard it, and to the second how long somebody took to get there.

**In Crossroads this plays in the village on the [island](#the-answers-in-code)** and not in the street, because twelve people there have a home and a day. This is one day of it, in which you fire at the well at ten:

| Time | What happens |
| --- | --- |
| 10:00 | Kaya goes down. Cora, Joss and the guard, Holm, see who it was. Lorn sees only Kaya, and runs home. Ada and Finn hear a bang |
| 10:05 | Bram sees Kaya lie there, and helps |
| 10:22 | Edda has told Dell at home, and Dell runs for the guard |
| 11:01 | The guard has seen to it, and puts up a notice at the well with what he knows. Ines reads it on her way to work |
| Before noon | Holm has told Kaya who it was, and she is against you from then on. Lorn is ashamed of having run away, and tells you it was only a bang. Joss saw you, and looks away. Cora says it to your face |
| Noon | At table Holm tells it to those who sit with him. To neighbours the others don't say who it was. Kaya tells Lorn, who lives with her and is now against you as well |
| The next day | Nine of the twelve know that it was you, and mind it. Kaya and Lorn turn away when you talk to them, and say why. Seven others still answer |
| A week later | Only Kaya and Lorn still mind, and Lorn answers again |
| A month later | Only Kaya does. She was shot, and that doesn't fade |

- **Hold up whoever runs for the guard** by talking to them. They stop for a minute, or until you talk to them again or go. The guard comes all the same, for the bang, and has no name.
- **Tear down the notice,** and whoever hasn't read it knows only what they are told.
- **The developer menu shows how word went,** each below whoever they have it from. `town.word` prints the same.
- **Save in the middle of it,** and they go on from there: whoever runs runs on, whoever you hold up still wants to get past you, and at noon they tell the same at table.
- **Help up whoever lies there,** and they hold it less against you, for as long as they remember the help. **Say that you are sorry** (`sorry kaya`), and it is settled. Whoever minds it much won't hear of it on the same day, unless you have helped them. Whoever doesn't know that it was you asks what for.
- **Not in it yet:** asking them for more than this one thing, and the next village.

The times are those of a world in which a second is a second. In Wandering a day takes 20 minutes, so a run down the street is half an hour on its clock. That does no harm: ways are counted in seconds of play, as [journeys](journeys.md) are, and talk in hours of the world.

## Design direction

Starting defaults and tradeoffs for this system (each game can tune or override them):

1. **A family holds something against you only once somebody has told them.** You can get away before word does, or talk to them first, and an unseen deed stays unseen. Whoever lives in the same house typically hears of it the same evening.
2. **What people tell each other may be wrong.** Word can lose detail on the way, and somebody can guess wrongly or lie. Games like Dagger can still keep courts bound to witnesses rather than rumour.
3. **Wandering's people come to know you, in a small way.** They recognize you again, remember a kindness or a fright, and tell news of what actually happened, without turning into full feuds unless the game wants that.
4. **Fear is separate from liking.** So a town can obey a lord it hates, and somebody can give way to you and still tell on you later.
5. **Deliberate messages have somebody physical you can meet and stop** (a rider, a letter, someone running for the guard), while general gossip spreads abstractly at travel speed so roads aren't flooded with messengers.
6. **Changes have traceable causes.** People move, fall out, lose their work, or take over a shop because something happened that someone can explain. Autonomous life-sim events (marriage, children, aging) are left out of the base layer, though any game can layer them on later.

**Shared baselines:** where a game protects townspeople, they are downed rather than killed by chance; standing people avoid facing corners and turn when talked to; beds and work spots tie into their daily routine.

**Scope note:** who lives in a town stays with each game, and of succession Worlds only provides the small shared piece (a post, who holds it, and when it passes on).

## Where noticing ends and this begins

The two pages share one record, which is described in [noticing](noticing.md).

| Noticing | People |
| --- | --- |
| How somebody comes to know something by their own senses, also that something is missing which they expected | What was expected: she comes home at six, the wagon at nine |
| The record: what, where, when it happened, since when they know it, how sure they are, and seen, heard, found or told by whom | Who tells whom, when, by which way, and what is kept back or made up |
| How it fades, is wrong and is forgotten | What people do about it |
| Which of two accounts somebody goes by, and why | What they feel, with a few words of its own that outlast the record |
| Who keeps it: a person, a board, a letter, a town's talk | Who reads it, and who carries it |

**There is one door between them.** Telling hands over an account, who tells it, to whom and at which moment. The hearer then has a record of their own, "told by", with no more in it than the account.

- **The account is made here,** and isn't simply the teller's record. It is a copy of that, or a copy with something left out, or for a lie one with something else in it. The teller's own record stays as it is.
- **It says which happening it is about,** by its number: the guest's false account belongs to the same shot as Mara's true one. A story about something that never happened has no such number.
- **It has a number of its own and its first source.** A true account began with whoever saw it, and a false one with whoever made it up. Both stay with it through every telling.
- **The hearer sees neither number.** A developer does, and can follow a lie back to the guest and read beside it what he knew.

It needs nobody to have a body, so it is the same far away and while hours pass.

## Who owns what

| | |
| --- | --- |
| **Worlds** | The list of reasons to be somewhere and its answer. Seats and the full inn. Early and late. Answers and how they are spread over people and moments. Telling, carriers and a town's talk. Feelings with reasons. The list of things to say. Staying and leaving. A post that passes on. Persons who come out of a number and go back into it |
| **Each game** | Who lives there, names, trades, days, feasts. Every number. Which answers there are and who gives them. What is worth telling and what is kept back. What a feeling leads to. Every word that is said |
| **Dagger alone** | Families, courts, introductions, feuds, guilds, the law, quests, its board of powers |
| **Wandering alone** | When its people find the weather bad enough to go in, its explorers' rounds, its traditions |
| **The new game alone** | Its powers and what they want, orders, papers and what they make of a report, morale |

What the pieces that aren't designed yet will want from here:

- **Quests:** find somebody who fits, keep them in reach, say something through them, and hear when they die, leave or change their mind. Keeping them in reach is the third line of the list.
- **Trade:** who keeps the counter now, and how they feel about you.
- **The law:** who saw it and will say so, and a guard who has been told.
- **Families and guilds:** ties with a name and a weight, and who takes over.

## When hours pass, and saving

- **The hours are cut at nothing.** Where somebody is follows from the time alone. What they set out to do, what is told and what a carrier brings have a moment each on the [clock's](time.md) list. All tellings in the world share one line there, which knows the earliest, as journeys do. So one night in one go, in pieces and with a save comes out the same.
- **At one moment,** whoever arrives arrives first. Then people see one another, then they tell, then they decide, then they leave. Otherwise it would matter who is asked first.
- **Saved are:** what somebody has set out to do, what they fear and until when, moves, ties that have changed, places somebody was given in addition, feelings that aren't what the seed gave them, a town's talk, carriers under way, and posts that have passed on. The [ledger](actors.md) keeps those that belong to one person.
- **Not saved:** where the day has somebody, who sits on which chair on a usual evening, whether one of hundreds has heard. That is worked out again and has to come out the same.
- **A game that changes its days in a new version** changes where people are after loading, and nothing else.

## What each game would change

**Dagger**

- **Its schedule is the starting point,** together with Wandering's. The order of its reasons stays: with you, on the road, held by a quest, in office, the day. New lines for it are fear, hurt, and something they have set out to do.
- **People react.** Who flees, who helps and who stays to watch are its own numbers, and it can begin with everybody going in.
- **A report is carried.** Today it reaches the watch by itself, and guards come after 5 to 10 seconds. Somebody goes for them now, unless a guard saw it. Dagger may keep its seconds where nobody can be seen going, so that a crime in an empty lane isn't free.
- **Its news keeps its speed and what slows it:** war, monsters, plague. It gets a source, and people who have heard or haven't. The eight squares in which all is known at once can stay as they are, or become small. That is one number.
- **Its two numbers for feelings become one owner,** with reasons. Families pass a wrong on by word. Its introductions, feuds, their prices and their hired hunters stay its own and read from there.
- **A house that is full** no longer makes somebody nowhere. They go to the next on the list.
- **Every number stays Dagger's own,** so that the rules of the original remain possible. Its lead asked for that.
- **At a house door people still vanish** unless the house is loaded. That is as it is today, and belongs to [places](places.md).

**Wandering**

- **Its finer day,** with yard, work, midday, errand, stroll and evening, is the shape of the shared one. When it finds the weather bad stays its own.
- **Fear says of what.** People run in from a blow as today, and also from a creature or a blast, and they know who struck if they saw it. How many run and for how long stays as it is.
- **The shopkeeper asks the same question as everyone.** At night nobody serves, or somebody opens up if you knock. That is its lead's to say.
- **They remember you,** a little.
- **News is about something:** a storm down the coast, a flood, an explorer who has come in. Its three explorers can carry it, because they walk from town to town anyway.
- What its people do to each other stays small. There is little villainy there by design, and no wars.

**The new game** begins with the first of the two steps below: its Bram answers by what he has been told and no longer by where the wagon really is.

## What Crossroads has to show

Two small steps. Before the second comes the scene to play from [noticing](noticing.md#getting-past-to-play), in the same street: you alone, getting past a guard, a sleeper and a dog.

### First, the clerk's true and useless note

It is there to be played, as the scene `note`. It runs on the [causeway](far-fights.md), without the gun and with four people: the driver, the clerk, the storekeeper and the factor at the depot. The gate was shut before the wagon came.

| Time | What happens | What the factor knows |
| --- | --- | --- |
| 09:25:00 | The clerk counts nothing in the store and writes it down. The gate keeps his note inside and the grain outside | Nothing new |
| 09:28:00 | The gate opens. The clerk and the wagon pass each other | Nothing new |
| 09:28:20 | Fourteen sacks arrive. The storekeeper rings twice, the agreed sign for a delivery | A delivery came at 09:28:20. Not how much |
| 09:28:43 | The note is on the board. It says none, and that was true at 09:25 | The store was empty at 09:25 |
| 09:29:00 | He must decide whether to send a second wagon | He doesn't send it: the bells are newer than the note, though he read the note last |

**Then with the bell rope cut.** He sends it, on the best he has. In both runs the store holds fourteen, the clerk has written one true note, and the storekeeper can say why the two don't agree. Only his order is written down. No second wagon is needed.

Each is run with you watching, with you far away, with a save after the bells, and with the hour passing at once. Noticing wants the same scene, so it is built once. What has to agree is the moment of his order **and his reason.** The grain alone would come out right even if he knew everything by magic.

**To play it:** you begin beside the factor, and it takes five minutes. Ask anybody what they know and from whom. The storekeeper stands right behind the yard's low wall, and so does the bell, so you can talk over it and cut the rope over it while the gate is shut. "Who knows of it", among your commands, shows whom each piece of news has reached and through whom. In words it is `follow`. Lying down lets half a minute pass at once.

**What building it has shown:**

- **Telling needs nothing of its own for this.** The bell, the note and the board are holders in the same record as people are. Ringing is telling the bell, and the bell telling whoever hears it. Who tells whom, when, and what is kept back will need more, and that begins with the night in the street.
- **A note stays behind, and its writer doesn't.** On his way the clerk sees the wagon at the gate and hears the bells. So he knows better than his own note by the time he pins it up. Nobody asks him, and he says as much when you do.
- **An answer needs the reason kept beside the order.** The factor is asked later, when he may know more. What he says of his decision is what he went by then.
- **You are a holder too.** What they tell you, you know from them, and it shows when you follow the news. The factor can't be told anything by you yet.

### Then, a night in the street

`street` has a shop with a counter, an inn, a house, a gate and doors that people use. It gets a household of three, one of them a heavy sleeper, a shopkeeper with a cousin, an innkeeper, a guest, a guard and a dog. What happens is told in the [table above](#how-it-plays-out).

- **The day.** At every hour everyone is where the list has them, watched and unwatched, in one go, in pieces and over a save. Two want the last chair at the inn, and it is always the same one who gets it: whichever of them is asked about first, with the other one near, far or never asked about, and after loading.
- **The shot.** Everybody's record and everybody's answer come out as in the table. A test names the first line that differs.
- **The brother is held up.** The guard comes for the bang, and has no name.
- **The guest tells it first,** and says that it was the pedlar. The guard then has a false account of the same shot, from the guest, and goes after the pedlar. The guest still knows that it was himself. In the morning Mara is asked, and the guard has two accounts with two sources.
- **You ask them the next day,** each by themselves, what they saw or heard and from whom they have the rest.
- **A week later** the shopkeeper still minds, one kindness has faded, and the cousin has given the counter back.
- **The house can't be lived in.** The three ask at the inn, where two beds are free, and the third goes to the shop. The same two sleep at the inn whoever is asked about first, also when a guest is called away that evening, and after loading.
- **Three hundred more** who are only a number, twenty of whom become somebody in turn. What it costs is measured on a machine with nothing else running.

What isn't tried there: a whole country, a crown that passes on, and two powers that act on different reports. That is for the new game once these hold.

## What it should cost

These are reckoned and not measured.

- **Where people are:** somebody's day changes some eight times. In a town of three hundred where a day takes 20 minutes of play, as in Wandering, that is two changes a second. Between them nobody asks. So in most steps this costs nothing. Giving out the scarce places asks all three hundred one short question, six or eight times a day. Rain and a shot are the hard cases, when nearly everybody changes within some ten seconds. That is thirty a second.
- **Ways to go** are the dear part, as Port Lee has shown. At most a few are looked for in one step, and the rest begin a moment later. The aim is that no step of a town takes longer than 2 thousandths of a second for its people's plans.
- **A happening in the street** asks those near and those it concerns, once each. With fifty people that is fifty short questions, spread over the seconds of their fright.
- **Talk** in a town is one line for each thing talked about. Two hundred towns with twenty things each are 4,000 lines, and only the next one due is looked at.
- **In a save,** a hundred people who feel something about somebody, with three reasons each, are 300 short lines.
- **No new memory in a step** in which nothing happens to anybody.

## Fixes that must not be lost

Good regression cases to cover with tests as games switch over. More of them, about walking and doors, are in [actors](actors.md#fixes-that-must-not-be-lost) and [things](things.md#fixes-that-must-not-be-lost).

| What was fixed | Where |
| --- | --- |
| No two people stand nearer than 0.85 m to each other out of doors | Wandering #11639 |
| Time in light rain doesn't count towards how long somebody stays out in a storm | Wandering #11639 |
| When the inn is full, the others go home | Wandering #11639 |
| They come out of the door they went in by | Wandering #11640 |
| Changing blocks of a town leaves those who still live there the same people | Wandering #11407, #11708 |
| No more than about a third of a village just strolls in working hours | Wandering #11709 |
| A day in two towns, and a month of explorers, come out the same each time | Wandering #12616 |
| Those who ran in stay in for their hour, also if you leave and come back | Wandering #12612 |
| Somebody on their feet serves at the counter, or nobody does | Wandering #12612 |
| There are never two of one explorer, and none jumps before your eyes | Wandering #12613 |
| Going round somebody turns nobody. Talking does, and nobody faces a wall | Wandering #12804, Dagger #12803 |
| Moving water makes nobody look for a new way, and errands are spread over time | Wandering #12696 |
| Somebody hidden by the hour comes back as the same person | Dagger #11157 |
| Whoever is first met at work still belongs to their home | Dagger #11104 |
| After a rest nobody is there twice or lost | Dagger #11108 |
| If the doorway is blocked, somebody you can see stays, and doesn't vanish | Dagger #11139 |
| A grudge reaches kin who haven't been made yet, and only once | Dagger #11103 |
| Disliking you isn't a feud | Dagger #11107 |
| Working in one public house doesn't make a family | Dagger #11048 |
| News that has arrived stays known, whatever happens to the roads later | Dagger #11052 |
| News that was held up goes on once the road is open | Dagger #11136 |
| Intercepting bad news doesn't create goodwill, and earlier goodwill holds until the news comes | Dagger #11159 |
| A guard who saw the crime and joins the chase is the same person | Dagger #11014 |
| Somebody a quest has moved goes home when it lets go | Dagger #11090 |
| A hireling who finds no room isn't lost, and tries again | Dagger #11109 |
| A step costs no more in a town that knows many people | Dagger #12139 |

## Left out

- **A life that goes on by itself:** falling in love, having children, growing old, getting rich. A game can add moments of its own on the clock, and nothing here stands in the way. See [design direction](#design-direction).
- **Needs** such as hunger that drive people from hour to hour. The day has a meal in it because the list says so.
- **Real conversations between people.** You see two who stand together, and what one knew the other knows.
- **What a crowd does as a crowd,** such as a panic in a gate. That belongs to walking.
- **How a power decides.** It gets reports with a source and a time, and says what it does.
- **Animals.** They have a den, a day and fear, by the same list. In Wandering, wild animals stay apart from people. What they do to each other is with [actors](actors.md).

## Credits

Much of how word travels was built first in Underworlds: that a story is one story however many repeat it, that people act on the words and not on the truth, that what is kept back shows, and that a missing person is missed by those who expected them. Three chains of events from the planning of the new game were held against this page: the clerk's note, a shot with two newspapers, and a convoy saved by the rain.
