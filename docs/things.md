# Things you can use

A proposal from the Worlds lead, 2026-12-24. Neither game lead has looked for holes in it yet. Nothing here is built, and neither game changes until Patch agrees. What he has to decide is at [the end](#what-patch-has-to-decide).

**The idea:** a door, a chest, a lever, a boat, a body on the floor and a shopkeeper are all things you can use. Each says what can be done with it now, and why not. One key does the first of those. A typed word, a townsperson and a creature go the same way. A thing can also belong to someone, and people act on that.

As with [actors](actors.md) and [places](places.md), nothing depends on what kind of thing it is, only on what it is made of.

## Why

- **Wandering has a rule for everything.** You face a shopkeeper within 3.5 metres and press R. You board a boat with E from 4 metres, and no words tell you so. A dungeon lets you in from 10 metres, whichever way you look. Doors and chests can be placed, but not opened.
- **Dagger has one key and one list, but every kind is built in.** Adding notice boards meant changes in 25 files. Levers are found in another way, so no words show for them.
- **A lesson learned in one place stays there.** Enemies in Dagger no longer see through a shut door. Its use key and the witnesses to a theft were never told. Going by the code, you can open a chest behind a shut door, and be seen stealing through one. Nobody has tried it in play yet.
- **Stealing is written twice in Dagger, and differs.** If you are caught at the counter you get nothing. If you are caught at the shelf you keep it.
- **Nothing belongs to anyone.** Dagger knows whether a house is yours, and marks what you took elsewhere as stolen, but not whose it was. Wandering knows who lives in which house and who works in which shop, and nothing about their things.

## What a thing is made of

| Part | What it means | Examples |
| --- | --- | --- |
| **Can be pointed at** | Where it stands, where it is seen and reached, and from which side | Everything here |
| **Opens** | Shut, opening, open, shutting | Door, gate, chest, cupboard |
| **Held shut** | By a lock, a bar on one side, magic or a mechanism; more than one can hold it | Strongbox, tower gate |
| **Holds things** | A container, as Worlds has it | Chest, shelf, body, sled, boat |
| **Can be taken** | It goes into your pack | Bag on the floor, hammer on a bench |
| **Can be broken** | How much it stands before it gives way | Door, barrel |
| **Leads somewhere** | It knows its other side, as places has it | House door, dungeon entrance, ship's ladder |
| **Sets something off** | It starts something elsewhere | Lever, bell |
| **Belongs to someone** | See [below](#whose-it-is) | Nearly everything in a town |
| **The game's own** | Whatever else a game wants | Notice board, altar, bed |

- **A missing part is something it doesn't do.** A barrel holds things and can be broken. A chest also opens, and may be locked. Code asks for the part, never whether it is a chest.
- **An actor can be used too.** You talk to a shopkeeper, help up someone who is down, and search a body. Its use follows from how it is now, so nobody is talked to and searched at once.

## What can be done with it

Each use says five things: its words, such as "Open" or "Pick the lock"; why it can't be done now, if it can't; how long it takes; whether somebody would mind; and what happens.

- **It is the same list of actions as in [playing in words](playing-in-words.md).** The key, a controller button, the prompt, a screen, a typed line and a test all ask for one of them. That part is built in Crossroads.
- **The use key does the first use.** The thing puts its uses in order, and the game can change that order.
- **The first use is never one that somebody would mind.** You don't pick a lock or a pocket by a slip of the finger.
- **Holding the key shows the others:** knock, pick the lock, break it open, look inside. Dagger's crouching stays as the short way to the quiet one.
- **A use can take time.** Picking a lock takes as long as it takes, the world goes on meanwhile, and being hit ends it. In a waiting world, time passes for just that long.

## Eight rules

1. **The words and the deed ask the same question.** A door that won't let you in doesn't say "Enter".
2. **You use what the words named.** If it has gone or changed since, nothing happens and you are told. You never get the next best thing instead.
3. **What you aim at wins.** Someone standing near doesn't come before the chest you look at. The game's own order decides only when two are about equally in your sight.
4. **A wall, a floor and a shut door stop everything:** a hand, a blow, a look, a sound and a path. All of them ask in one place, so a fix for one is a fix for all.
5. **A refusal says why, costs nothing and changes nothing.** "Locked. They open at eight."
6. **Anyone can use a thing,** if the game says they are able. A bandit opens the door and a wolf can't. The thing knows who it was, so a door opened by a guard doesn't count as opened by you.
7. **What happened is told once:** who did what to which thing, how loud it was, and whether somebody would mind. Quests, creatures that listen, witnesses and whoever plays by typing all hear of it there.
8. **One broken thing never stops the game.** It is left out, with a warning.

## Doors

- **A door never shuts on anyone.** It stops, and goes on when they have moved. No check for this was found in either game.
- **Who may come in is asked each time,** from the hour, your standing and whose house it is. What was true on your last visit doesn't count.
- **A bar holds from one side.** That is Wandering's tower gate: from inside you open it, from outside you are told that it is barred. Once it stands open, anyone can use it.
- **There are many ways past a lock:** a key, picking, force, a spell, waiting until morning, or knocking. Worlds knows which of them were tried, and whether trying again makes sense. The odds are each game's own.
- **People look after their own doors.** A shopkeeper opens in the morning and locks up at night, and someone who comes home shuts the door behind them. Their own lock doesn't stop them, but someone else's does.
- **A door into a house that is loaded separately looks and works like any other.** Only what happens behind it differs, and that belongs to [places](places.md).

## Searching and taking

- **Opening shows what is there and moves nothing.** Taking uses the containers Worlds already has. Whether the world waits meanwhile is one line in the game's list of what holds time.
- **What is inside is decided once,** the first time someone opens it, and is the same after a load. The game says whether it fills up again, and when.
- **What doesn't fit stays where it is.** In Wandering a find that doesn't fit is lost for good today, and dropping something destroys it. Both become things lying there.
- **An empty bag is gone, and an empty chest stays.** What rested on a thing you took falls down.
- **A find can still come to you by itself.** Then the game uses it for you when you get near, by the same rules.

## Whose it is

A thing can belong to a person, a household, a shop, a town, you, or nobody. In the wilds, nobody is the usual answer.

- **What isn't said is taken from what is around it.** A cup is whoever's the table is, and the table is whoever's the house is. So a house needs one line and not a hundred, and only exceptions are kept in a save.
- **A shop's goods belong to the shop, not to its keeper.** When the keeper is arrested, the cousin at the counter can sell them.
- **A thing stays its owner's when it is taken.** There is no mark for "stolen". A ring is stolen when you have it, it belongs to a woman called Mara, and she didn't give it to you. So she can know it when she sees it, and a guard can take it back to her.
- **It changes hands** by a gift, a sale, a loan, an inheritance, or a court.
- **You ask the owner, not the thing.** May I come in, sit here, sleep here, take this? The game gives the answer: a well is free to all, a bed is yours once you have paid, and a cupboard is never yours.
- **You are told before you touch it.** The words say "Open" on your own chest and "Open (Mara's)" on hers. Dagger tells you only once it is open.
- **Worlds only says what was done:** who took what, whose it was, and who noticed. Whether anyone noticed is asked of the one system for noticing. The law, the price and the grudge stay in the game.
- **People ask the same questions for themselves.** Which bed is mine? Where are my tools? May I sit here? That is what a town that lives its own life needs, whether or not the player can steal.

## How it plays out

- **You come to a shop at night.** It says "Locked. They open at eight." Holding the key offers to knock, to pick the lock or to break it. Breaking it is loud, and the street hears.
- **You run into a house with a bandit and a wolf behind you, and shut the door.** The wolf can't open it. The bandit can, unless you bar it. Then he has to break it down.
- **A guard stands beside the smith's chest.** You look at the chest, so the words are about the chest: "Open (the smith's)". You can do it. Whether the guard notices is his affair.
- **You find a cache in Wandering and your pack is nearly full.** You take what fits. The rest is still there next week.
- **You help yourself to bread at the inn where you are staying.** Nobody minds, because the innkeeper said yes when you took the room.
- **A shopkeeper dies in Dagger.** The shop's goods are still the shop's. His ring goes to his household, and they know that you have it.

## What each game would change

- **Dagger's use key is the starting point,** with its picking, its words and its doors. Each kind it has built in becomes a thing made of parts, a few at a time. Levers join the same list. Stealing is written once, and the mark for stolen goods becomes an owner.
- **Wandering gets the use key it has planned** (#11308): E uses, F climbs. Shopkeepers, boats, dungeon entrances, tower gates, doors and caches all answer to it. The sled and the stores it plans are things that hold things. Who lives and works where already says whose most things are.
- **The games keep** which things there are, every word, the reach, the odds, the noise, opening hours, who has hands, what is free to all, and what follows when somebody minds. A town in Wandering can stay a place where nearly everything is free.

## Fixes that must not be lost

Each becomes a test in Worlds before any game switches.

| What was fixed | Where |
| --- | --- |
| A door or board set in a wall is seen from its open side, and not hidden by its own wall | Dagger #9694 |
| A thing on the floor is looked for just above the floor, a body at its middle, a person above their feet | Dagger #10105, #9909, #10282 |
| A body is searched where it lies, not where it was struck | Dagger #11350 |
| Nobody is talked to through someone nearer, but you can aim between a bat's wings | Dagger #11203, #11349 |
| Someone dead is searched and not talked to | Dagger #10119 |
| A thing with a bad position warns once and doesn't end the game | Dagger #11612 |
| The words for a shut guild don't say "Enter" | Dagger #10119 |
| Hours and standing are asked at each use | Dagger #9797 |
| The thing decides what use does, with no modes to switch, and plain use never tries a lock | Dagger #11413 |
| A door doesn't stand in the way of reaching itself | Dagger #10408 |
| A turned door blocks its own doorway, and not the wall beside it | Dagger #9917 |
| A shut door stops sight, sound and paths, however far open it stood when the ground was measured | Dagger #11460 |
| Things are put down only once their floor is there | Dagger #10105 |
| Opening something for the first time works for everything that can be inside | Dagger #10845 |
| A chest opens again after a load, even when another has the same name | Dagger #10119 |
| However the last thing leaves a bag, the empty bag goes | Dagger 134abbdb3 |
| What rested on a thing you took falls | Dagger #10944 |
| Something a quest needs can't leave your pack in any way | Dagger #10830 |
| Who saw you is settled before a door takes you away from them | Dagger #11048 |
| Every way to an action goes through the same check | Wandering #9811, #11275 |
| Whether you are near enough is asked at each use, not remembered | Wandering #9473 |
| Nothing reaches through rock | Wandering #10985 |
| A refusal shows where you are looking, and leaves the amount you chose as it was | Wandering #11784 |
| What comes to you by itself is told too, also when it doesn't fit | Wandering #11782 |
| Every prompt can be answered with keys, mouse and controller | Wandering #11785 |

## What Crossroads has to show

A street with a shop, a house, an inn and a gate that is barred from inside. In them are a chest, a barrel, a lever, a bed, a well and a bag on the floor.

- **One key, every thing.** Each of them is used by key, by controller, by a typed word and by a townsperson, and the same happens.
- **Words and deed agree,** for every thing in every state: open, shut, locked, barred, empty, too far, someone else's.
- **It changes under your hand.** Between the words and the key the door is locked, the chest is emptied, or the body is cleared away. Nothing wrong happens, and you are told.
- **Nothing goes through a shut door:** no hand, no look, no witness, no path. Open it and they all do.
- **A crowd at a door.** It shuts on nobody, and nobody ends up inside it.
- **A day in the street.** The shop opens and shuts, people go home and lock up, and somebody new stands at the counter with the same goods.
- **Taken and given back.** You take a ring, the owner knows it, it is sold, it is found again, and the game is saved and loaded at each step.
- **A game adds a thing of its own** in one place, without a change to Worlds.

## What it should cost

What you are pointing at is worked out at every step, so only things nearby are asked, and it uses no new memory. Dagger once looked at every door of a city at each step. Ending that, together with two smaller savings, took about 9 ms off. Nothing here has been measured.

## Left out

- **How well somebody notices.** That gets a page of its own.
- **What a lever sets off,** one step after another. It stands on this, but the chain is a design of its own.
- **Prices, buying and selling.** Trade uses whose it is and changes it.
- **Carrying and throwing things, and building.** A thing you build can be made of these parts.
- **Riding, and boats under way.** Getting on is a use. What comes after isn't.

## What Patch has to decide

1. **Pressing the key does the plain thing, and holding it shows the rest.** Dagger's crouching stays as a short way to the quiet one. Suggested: yes, in both games.
2. **The words say whose a thing is before you touch it.** Suggested: yes, in both games. It makes stealing by mistake nearly impossible, and it tells you more than your character might know.
3. **If you are caught taking something in Dagger, you have it and they saw you,** at the counter as at the shelf. Today the counter gives you nothing. Suggested: yes, one rule.
4. **How long does a stolen thing stay its owner's?** Suggested: until it is given back, or a fence buys it. The other choice is that the game lets it be forgotten after a while.
5. **People use things from the start:** their own doors, shops and beds. Suggested: doors and shops first, because both games need them. Beds and tools come with people's daily routines.
