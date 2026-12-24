# Places

A proposal from the Worlds lead, 2026-12-24, for Patch to read. Nothing here is built, and neither game changes until he agrees. One question for him is at [the end](#for-patch-to-decide).

**The idea:** everywhere you can be is a place: the open land, a town, a house, a cave, a ship. A place has a name, lies inside another place, says what it is like, and remembers what has changed in it. There is one way to get from one to another.

As with [actors](actors.md), nothing depends on what kind of place it is. A cellar and a cave differ in what they are like, and a game can mix that freely.

## Why

- **Dagger has the better crossing.** If going through a door fails, you are put back where you were. But whoever sends you somewhere has to remember the rest: forget the way back, leave the ship, close the map. Loading a save and coming ashore go other ways.
- **Dagger has several answers to "where am I".** Out in the wilds, one of them is the last town you were in, and that decides whose region it is.
- **Wandering has no word for a place.** You are in the open world or in "a separate space", and its code asks which about sixty times. Caves, towers, towns and ruins are each found in their own way.
- **Arriving isn't equally safe.** In Wandering a journey waits for the ground, but waking after a defeat and leaving a ruin don't.
- **Both ask what kind of place it is when they want to know what it is like.** Dagger does so about 160 times: "not outdoors" stands for "has a roof", "is dark" and "no horses".

## Two ways to lie inside another place

| | What it means | Examples today |
| --- | --- | --- |
| **Joined** | It is part of the same ground. You walk in, and nothing loads | Wandering's towns, caves and towers; Dagger's towns in the land |
| **Apart** | It has a space of its own, behind a door. It may be bigger than it looks from outside | Dagger's houses and dungeons; Wandering's ruins |

Both are places, and both answer every question in the same way. A game can change one into the other without the rest noticing. That matters for Wandering, which wants fewer doors with a wait behind them.

## Where am I?

**There is one answer: the innermost place.** Through it come the ones around it: the cellar, in the inn, in the town, in the region. The wilds are a place too, so you are always somewhere.

## What is it like here?

A place says what it is like. What it doesn't say, it takes from the place around it.

| Question | Who asks |
| --- | --- |
| Is there a roof? Is there rock overhead? | Rain, cold, sleep, sound |
| How dark is it? | Sneaking, lamps, creatures that fear light |
| Is there law here, and whose? | Guards, theft, prices |
| May I camp, ride, dig, fly? | The player's actions |
| Which region, climate and depth? | Weather, creatures, music, loot |
| Whose is it? | Trespass, beds, chests |

- **Ask what it is like, never what kind it is.** If code has to know whether this is a dungeon, a question is missing.
- **Some answers differ from spot to spot.** A porch has a roof and the yard doesn't, so a question can be about a spot as well as a place.
- **The questions are the game's.** Worlds passes them up from place to place, and knows only the few it uses itself.

## Getting from one to another

Every way uses the same steps: a door, a lever, a journey's end, a spell, release from prison, a ship, waking after a defeat, loading a save, a developer's command.

1. **Ask.** May they leave, and may they come in?
2. **Make it ready while you are still where you were:** the place, and the ground around everyone who is coming.
3. **Find each of them a clear spot,** on the floor and in nothing solid. Someone who was crouching still is.
4. **Move everyone at once:** the player, their company, what they ride or pull, and whoever follows.
5. **Let the old place go.**

If any step fails, you are still where you were, and whoever asked is told why. No time passes in the world meanwhile.

Walking into a joined place needs none of this. Only the answer to "where am I" changes, and the same things are told about it.

## Six rules

1. **One list of what is told when someone leaves or arrives.** The game writes it in one place. Nobody who sends the player somewhere has to remember it.
2. **A door knows its other side.** You leave by the door you use and come out at its other side, so no way back has to be remembered. A spell that takes you back keeps a spot of its own.
3. **A place remembers only what has changed,** by the name of the thing: a door opened, a lever pulled, a hammer taken, a hole dug. The game says when it is forgotten, such as when a ruin fills up again.
4. **People and bodies are in the ledger, not in the place.** The ledger says which place they are in, so nobody is remembered twice.
5. **A spot always names its place.** Each place has coordinates of its own. One owner knows where the loaded ones lie in the scene, so when the scene's origin moves, nothing else has to be told.
6. **Several places can be ready at once,** and the game says which. Ready means that you could stand there. Whether the people in it are awake is decided for each of them, as actors says.

## How it plays out

- **You run into a house with a wolf at your heels.** Dagger's wolf stays outside today. It could come in a moment after you, if the game says that wolves use doors.
- **You are beaten in a ruin and wake at home.** The ground at home is ready before you stand on it, your company is with you, and the ruin still has the door you broke.
- **A spell sends you to a town that can't be made ready.** You stay where you are and are told, and nothing has changed.
- **You sleep on a porch.** The rain passes you by, but the cold doesn't, because the porch has a roof and no walls.
- **You ride away from town.** You are in the wilds now, and the town's law ends where the town does.

## What each game would change

- **Dagger's crossing is the starting point.** The ship, the court, the return spell and loading go through it as well. The wilds become a place of their own. Its questions about the kind of place become questions about what it is like, a few at a time.
- **Wandering gets a name for each place.** Its separate spaces become places apart. Every arrival waits for its ground and checks for room. Its ruins can remember what you did there, which it already wants (#9265).
- **The games keep** how land, towns, caves and dungeons are made, which places are joined and which apart, what each is like, who may enter, how much is loaded, and the loading screen.
- **Actors change nothing.** They already name the place someone is in, and move someone whole when it is ready.

## Fixes that must not be lost

Each becomes a test in Worlds before any game switches.

| What was fixed | Where |
| --- | --- |
| You stand on the floor after every arrival, indoors too | Dagger #9694 |
| You never arrive under a hillside | Dagger #9824 |
| You never arrive on a roof when you meant the street | Dagger #10838 |
| Someone who was crouching arrives crouching, with their feet on the floor | Dagger #10868 |
| Those still loaded in the old town don't stop a spell from taking you away | Dagger #11258 |
| Nothing attacks you while the ground is still loading | Dagger #10885 |
| Enemies stand on the floor before their first step, and saved ones where they stood | Dagger #11459, #12156 |
| Getting unstuck puts you near where you were, not at the middle of the world | Wandering #11274 |
| A far arrival is made ready before you are moved, without stopping the game | Wandering #11390 |
| An arrival hundreds of kilometres away gets there | Wandering #11489 |
| The way into a cave can be walked out again | Wandering #10889 |
| Arriving at a town that isn't built yet still puts you in its street | Wandering #11514 |
| A place's lights go with it | Wandering #10178 |
| What was still burning when you left is burnt when you come back | Wandering #10384 |

## What Crossroads has to show

A village with a house that is joined to it, a cellar behind a door, a cave you walk into, and a ruin apart.

- **Every way in is safe.** By door, spell, defeat and loading, standing and crouching, alone and with company, you end on the floor and in nothing solid.
- **Every way of failing leaves you where you were:** a place that never gets ready, no floor, no room, a door that says no. Your company is with you, and the clock hasn't moved.
- **Joined or apart makes no difference.** The same house is built both ways, and roof, darkness, law and camping give the same answers.
- **Someone follows.** A wolf close behind comes through the door after you, one far off doesn't, and a guard can't fit through.
- **It remembers.** You open a door, take a hammer and leave. A week passes, you save and load, and it is as you left it.
- **Crossing with things in the air.** An arrow is flying and the scene's origin moves in the same step as you go through a door.

## What it should cost

Walking into a joined place isn't felt at all. Asking where you are and what it is like there uses no new memory, because it happens many times a step. How long a door takes depends on what has to be loaded, and that stays each game's own. Nothing has been measured.

## Left out

- **Loading the ground and drawing the far distance.** The Engine and the games do that.
- **A place that moves, such as a ship under sail.** That needs the same design as riding.
- **Locks, opening hours and who may enter.** The game answers the question; the design for things you can use will cover the door itself.
- **Maps of places,** and what the player has discovered.

## For Patch to decide

1. **May enemies follow you through a door?** I found none that do in either game, so slipping into a Dagger house or out of a Wandering ruin ends any chase. *Suggested: yes, for those close behind you, a moment later. Each game says which kinds use doors.* It would make fleeing harder, so it is a change you would feel.
