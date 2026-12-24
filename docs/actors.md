# Actors

A proposal from the Worlds lead, 2026-12-24, for Patch to read. Nothing here is
built, and neither game changes until he agrees. Three questions for him are at
[the end](#for-patch-to-decide).

**The idea:** the player, an enemy, a deer, a shopkeeper and a hired sword are
all the same kind of thing, an actor. Anything that works on one works on all of
them. They differ in the parts they are made of and the mind that drives them.

## Why

- **Wandering has a separate class for each:** player, hunting creature, grazing
  animal, townsperson. Its weapons only look through the hunting creatures, so
  they can't hit a deer, and the attack that pays out for a kill isn't the one
  weapons use.
- **Dagger already has one kind of actor,** built from parts on the Engine's own
  entity store. But the player is handled apart in many places, and there is a
  separate route for almost every way a person can turn up.
- **Both already remember people the same way,** so that part is a merge, not an
  invention.

## Three layers

| Layer | Answers | Holds |
| --- | --- | --- |
| Ledger | Who are they? | A lasting number, where they came from, what has changed about them |
| Parts | What are they? | Health, body, pack, side, mind and so on |
| Roster | Where are they now? | Who is here, awake or asleep |

### Ledger

- **Three origins,** as in both games now: a place's regular, such as the second
  guard at the west gate; someone named; or someone made on the spot.
- **Only changes are kept.** An untouched villager takes no room in a save and is
  worked out again from the world's seed.
- **Being away from home is one of those changes:** in another place, with the
  player, on the road, out of the story, dead, or gone.
- **A herd is one entry with a count.** An animal gets an entry of its own only
  when something about it is worth keeping.

### Parts

| Part | Comes from |
| --- | --- |
| Health and other numbers, effects, pack, worn gear | The Engine, today |
| Position, facing, movement | The Engine, today |
| Body: its size, and whether it walks, flies, swims, crawls or is rooted | Worlds |
| Side: whom it fights beside | Worlds; the sides themselves are the game's |
| Who may hurt it: anyone, no one, or ask the game | Worlds |
| What it is doing now: standing, walking, striking, falling | Worlds |
| Mind: what it wants to do next | Worlds has the place for it and some minds; games add theirs |
| Family, rank, speech, a glowing crest | The game |

Parts can change while the actor stays the same one. A guard who is promoted, a
wolf that takes fright and a villager who joins you keep their number, wounds and
history.

### Roster

An actor is in one of four states:

- **Awake:** near the player and taking part in every step.
- **Asleep:** here, perhaps in view, but costing nothing each step.
- **Away:** only a line in the ledger, or not even that.
- **Gone:** dead or removed. It never comes back by accident.

## Six rules

1. **One way in, one way out.** The game says who belongs in a place. The roster
   checks the ledger, makes each of them once and sets them on the ground before
   their first step. Coming and going happen between steps, never during one.
2. **One way to be hurt.** A blade, a shot, a spell, a fall and the cold all go
   through it, whoever is hit. It says what happened, and the game does what
   follows: loot, experience, a crime, a quest.
3. **A mind chooses and never acts.** It is shown what the actor can know and
   answers with what it wants: go there, strike, wait. The player's controls are
   one mind; a hunter, a grazing animal and a shopkeeper's day are others.
4. **One position,** in three dimensions, in a named place, with which way is up.
   It is never looked up from the ground below. Some of Wandering's creatures
   live on ceilings.
5. **Pictures and sounds follow the actor.** How it is drawn never decides how it
   fights. A drawn body may lend its shape so that blows land where they look
   like they land.
6. **Waking is told how long it slept.** Each part catches up for itself, and the
   mind may say where the actor would be by now. A shopkeeper woken at ten at
   night is at home, not where you last saw them.

## The player

An actor like any other, with three differences: its mind is the controls, it
never sleeps, and the game decides what its death means.

## How it plays out

- **You shoot a deer.** The shot finds an actor. Its mind learns that it was hurt
  and chooses to run. If it dies, the herd's count drops by one and the game pays
  out the meat, hide and experience.
- **You hire a guard in a tavern.** The same guard gets a new side and a mind that
  follows you. The ledger says they are with you, so the tavern doesn't make
  another one. If they die on the road, that is where they stay.
- **You come back to a village after a month.** Most people are worked out afresh.
  The one you wronged remembers it, and the one you saw die isn't there.
- **You walk back into a ruin after three days.** Its creatures are told so. What
  had been spent has recovered, and nothing hurts you for the time you were away.

## What each game would change

- **Wandering changes most and gains most.** Its creatures, animals and people
  become actors. That is what mends its weapons and kills. Its way of recording
  herds and its handling of time asleep become the shared ones.
- **Dagger keeps its structure.** Its actors, parts, ledger and single way to be
  hurt are the starting point. The many routes in become one, the player joins
  the rest, and classic creature numbers stay in its content and art.
- **What is already built stays.** Walking asks for a few facts about a walker,
  and an actor supplies them. Systems go on asking only for the facts they use,
  so they still work without this. The line in [design.md](design.md) saying
  that Worlds has no actor class would change.

**The games keep** what the numbers are called and how damage is worked out, who
lives where, names and looks, speech, special attacks, and what a death is worth.

## Fixes that must not be lost

Each becomes a test in Worlds before any game switches.

| What was fixed | Where |
| --- | --- |
| Someone who has moved or joined you never also appears at home | Dagger #11015 |
| A guard promoted on the spot is the same guard after saving and coming back | Dagger #11014 |
| Someone removed while others are still being set down doesn't break the arrival | Dagger #11372 |
| Everyone stands on the ground before their first step | Dagger #11459 |
| Someone whose starting gear was taken isn't given it again | Dagger #11105 |
| Blows, arrows and spells spare allies | Dagger #11202 |
| Each step looks actors up and doesn't rebuild the whole list | Dagger #12139 |
| A roof doesn't lift the creature beneath it | Wandering #9734 |
| What was spent stays spent while asleep, and recovers for the time slept | Wandering #10963 |
| A creature in a cave you have left still counts in its herd if it dies | Wandering #10876 |
| A hunted herd stays hunted between sessions | Wandering #10567 |
| A number used again is never mistaken for the one who had it before | Wandering #10926 |

Two more come from faults in Wandering today: any weapon can hit any actor that
may be hurt, and every kill pays out the same way.

## What it should cost

A hundred awake actors step without using new memory, and a thousand asleep cost
next to nothing. That is a target; nothing has been measured. The Engine's store
makes a new list each time it is asked for one, so the roster has to keep hold of
each actor's parts from the moment it arrives.

Crossroads proves it first, with a player, a hunter, a herd and a shopkeeper in
one place. Neither game switches before that.

## Left out

- **Riding, being carried and being seized,** where one actor moves another. That
  needs its own design.
- **Birds, fish and insects that can't be touched.** They are scenery.
- **Time and places** have designs of their own to come. Until then the game gives
  the time slept in seconds and a name for each place.

## For Patch to decide

1. **Does a wounded animal stay wounded if you leave and come back?** In Wandering
   it doesn't today; only deaths are kept. *Suggested: yes, for a few days, with
   each game setting how long.*
2. **Who can be hurt?** This would make it easy for townspeople to be hurt, or for
   creatures to fight each other, in Wandering. *Suggested: neither for now. Only
   the grazing animals change.*
3. **Can old saves end?** What is saved about actors would change in both games,
   and neither converts old saves. *Suggested: yes, once, when each game
   switches.*
