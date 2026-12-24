# Places

A proposal from the Worlds lead, 2026-12-24. Both game leads have looked for holes in it, and what they found is worked in. Patch has approved a trial in Crossroads, and neither game changes until he agrees. What he has decided so far is at [the end](#what-patch-has-decided).

**The idea:** everywhere you can be is a place: the open land, a town, a house, a cave, a ship. A place has a name, lies inside another place, says what it is like, and remembers what has changed in it. There is one way to get from one to another.

As with [actors](actors.md), nothing depends on what kind of place it is. A cellar and a cave differ in what they are like, and a game can mix that freely.

## Why

- **Dagger has the better crossing.** If going through a door fails, you are put back where you were. But undoing it is a dozen steps that can fail too, and whoever sends you somewhere has to remember the rest: forget the way back, leave the ship, close the map. Loading a save and coming ashore go other ways.
- **Dagger has several answers to "where am I".** Out in the wilds, one of them is the last town you were in, and that decides whose region it is.
- **Wandering has half a dozen partial answers and no word for a place.** You are in the open world or in "a separate space", and its code asks which about sixty times. Caves, towers, towns and ruins are each found in their own way.
- **Arriving isn't equally safe.** In Wandering a journey waits for the ground, but waking after a defeat doesn't, and leaving a separate ruin doesn't check that there is room for you.
- **Both ask what kind of place it is when they want to know what it is like.** Dagger does so about 160 times: "not outdoors" stands for "has a roof", "is dark" and "no horses".

## Two ways to lie inside another place

| | What it means | Examples today |
| --- | --- | --- |
| **Joined** | It is part of the same ground. You walk in, and nothing loads | Wandering's towns, caves, towers and most of its ruins |
| **Apart** | It has a space of its own, behind a door. It may be bigger than it looks from outside | Dagger's houses and dungeons; Wandering's older ruins |

Dagger's towns are in between. They lie in the land and you walk in, but at the edge everything changes hands as it does at a door, and whoever was chasing you is left behind. They should become joined.

Both are places, and both answer every question in the same way. A game can change one into the other without the rest noticing.

## Where am I?

**There is one answer: the innermost place.** Through it come the ones around it: the cellar, in the inn, in the town, in the region. The wilds are a place too, so you are always somewhere.

- **Places can overlap,** such as a cave under a town. Each has a shape with a height and a depth, and where two still hold the same spot, the game says which comes first.
- **It changes when you cross an edge.** It isn't searched for each time someone asks.

## What is it like here?

A place says what it is like. What it doesn't say, it takes from the place around it.

| Question | Who asks |
| --- | --- |
| Is there a roof? Is there rock overhead? | Rain, cold, sleep, sound |
| How dark is it? How deep? | Sneaking, lamps, fog, creatures that fear light |
| Is there law here, and whose? | Guards, theft, prices |
| May I camp, ride, dig, fly? | The player's actions |
| Which region and climate? | Weather, creatures, music, loot |
| Which town is nearest? | Quests, rumours, notice boards |
| Whose is it? | Trespass, beds, chests |

- **Ask what it is like, never what kind it is.** If code has to know whether this is a dungeon, a question is missing.
- **Many answers belong to a spot, not a place.** A porch has a roof and the yard doesn't. A roof can also be a tree's crown or something you built, so the game looks up from the spot to see. That works only where the ground is loaded.
- **Some are a matter of degree.** On the way down into a cave the light fades and the music changes little by little, not at a line.
- **"None" is an answer.** The open sea belongs to no region.
- **The questions are the game's.** Worlds passes them up from place to place, and knows only the few it uses itself.

## Getting from one to another

Every way uses the same steps: a door, a lever, a journey's end, a spell, release from prison, a ship, waking after a defeat, loading a save, a developer's command.

1. **Ask.** May they leave, and may they come in?
2. **Make it ready while you are still where you were:** the place, and the ground around everyone who is coming.
3. **Find each of them a clear spot,** on the floor and in nothing solid. Someone who was crouching still is. The game says who must fit now and who may come after: a hireling without room stays with you unseen until there is some.
4. **Move everyone at once:** the player, their company, what they ride or pull, and whoever follows.
5. **Let the old place go.**

If any step fails, you are still where you were, and whoever asked is told why. They wait for that answer before they do what depends on it: the court closes your case once you are out, not before.

**The game says what waiting is like.** Dagger holds the world behind a loading screen. Wandering lets you go on playing until a far place is ready, which can take a minute. Then time passes where you are, as it does in play, and if you are beaten or go elsewhere meanwhile, the first trip is off. The move itself takes no time either way, and nothing can attack you between leaving and arriving.

Walking into a joined place needs none of this. Only the answer to "where am I" changes, and the same things are told about it.

## Six rules

1. **One list of what is told when someone leaves or arrives.** The game writes it in one place. Nobody who sends the player somewhere has to remember it.
2. **A door knows its other side,** and which way you face there. You leave by the door you use and come out at its other side, so no way back has to be remembered. A spell that takes you back keeps a spot of its own, and so does a ship, whose deck has no door to the land.
3. **A place remembers only what has changed,** by the name of the thing: a door opened, a lever pulled, a hammer taken, a hole dug. The wilds are too big for one memory, so they are remembered in squares, each a joined place of its own. Crossing from one square to the next, or into any joined place, is no departure: whoever holds you still does, and your company walks on. The game says when each is forgotten, such as when a ruin fills up again.
4. **People and bodies are in the ledger, not in the place.** The ledger says which place they are in, so nobody is remembered twice.
5. **A spot always names its place,** and so does a point that somebody only remembers, such as where a hunter last saw you. Each place has coordinates of its own. One owner knows where the loaded ones lie in the scene. When the scene's origin moves, that owner moves what the Engine was given as bare positions, such as lights and nets of paths, so no other part of the game keeps a list for it.
6. **Several places can be ready at once,** and the game says which. That is what makes a failed crossing simple, because nothing has to be put back. Ready means that you could stand there. Whether the people in it are awake is decided for each of them, as actors says.

**The far part of a land can be made ready beside the near one.** That was tried on the real Engine, with ground at 0 and at 300 km. Before you move, the far ground is already there to stand and walk on, a few centimetres off. Once the scene's origin has moved it is exact, and the near ground is still loaded. So a far journey needs neither a held world nor a way of putting you back.

## What the trial taught

- **Whoever remembers a point has to move it with the scene's origin.** That includes the part that keeps bodies apart: it remembered where each one stood, and after every move of the origin a crowd at rest began to push again. Someone who stands still keeps their spot exactly as it was given, so going far away and back rounds nothing off.
- **People far away can't stop the origin from moving.** The Engine keeps bodies within 16 km of it and refuses a move for anyone further off. So it isn't asked about them, and the ledger stands them where they belong again.
- **A trip that replaces another clears only its own note.** If you faint on a journey, the faint is written down first. The journey then ends, and must not wipe the note of the faint, or a save made at that moment forgets it.
- **Too low to stand isn't the same as inside something.** In a low passage you arrive at its nearer end, and not behind the wall.
- **Ask about the innermost place.** A spot in a cellar, named by the land around it, was raised to the street above.
- **A map in typed play belongs to one ground.** On other ground it begins anew.
- **A game with one scene for everything** gives each place apart coordinates that overlap nothing else that can be loaded with it.
- **Someone stuck deep inside something is freed before the next step.** The Engine refuses to move a body that begins there.

## How it plays out

- **You run into a house with a wolf at your heels.** Dagger's wolf stays outside today. It could come in a moment after you, if the game says that wolves use doors.
- **You are beaten in a ruin and wake at home.** The ground at home is ready before you stand on it, your company is with you, and the ruin still has the door you broke.
- **A spell sends you to a town that can't be made ready.** You stay where you are and are told, and nothing has changed.
- **You sleep on a porch.** The rain passes you by, but the cold doesn't, because the porch has a roof and no walls.
- **You ride away from town.** You are in the wilds now, and the town's law ends where the town does.

## What each game would change

- **Dagger's crossing is the starting point.** The ship, the court, the return spell and loading go through it as well. The largest change is that walking into a town stops being a crossing, and that the wilds become a place of their own, with their own memory. Its questions about the kind of place become questions about what it is like, a few at a time.
- **Wandering gets a name for each place.** Its separate spaces become places apart. Every arrival waits for its ground and checks for room. What it already keeps, such as every hole you dig, stays as it is, and doors, loot and cleared rooms can join it, which it already wants (#9265).
- **The games keep** how land, towns, caves and dungeons are made, which places are joined and which apart, what each is like, who may enter, how much is loaded, and the loading screen.
- **Actors change nothing.** They already name the place someone is in, and move someone whole when it is ready.

## Fixes that must not be lost

Each becomes a test in Worlds before any game switches.

| What was fixed | Where |
| --- | --- |
| You stand on the floor after every arrival, indoors too | Dagger #9694 |
| You never arrive under a hillside, and neither do people met on the road | Dagger #9824, #11212 |
| You never arrive on a roof when you meant the street | Dagger #10838 |
| Someone who was crouching arrives crouching, with their feet on the floor | Dagger #10868 |
| You come out of a door facing away from it | Dagger #9910 |
| A hireling is set down only on clear floor, or later | Dagger #11109 |
| A far arrival is reckoned from the new place, so your spot stays exact | Dagger e0ecc4172 |
| If the ground of a new place can't be loaded, the world stays held until you stand on ground again | Dagger #10333 |
| Those still loaded in the old town don't stop a spell from taking you away | Dagger #11258 |
| Nothing attacks you while the ground is still loading | Dagger #10885 |
| Enemies stand on the floor before their first step, and saved ones where they stood | Dagger #11459, #12156 |
| Getting unstuck puts you near where you were, not at the middle of the world | Wandering d1d65a39 |
| A far arrival is made ready before you are moved, without stopping the game | Wandering #11390 |
| An arrival hundreds of kilometres away gets there | Wandering #11489 |
| A cave is walked down into and out of again, with no wait | Wandering #10889 |
| Arriving at a town that isn't built yet still puts you in its street | Wandering #11514 |
| The land you left is hidden and not unloaded while you are in a ruin | Wandering #10130 |
| One cave's water and furnishings don't replace another's | Wandering #11361 |
| A place's lights go with it | Wandering ea676d59 |
| A fire waits while you are away, and what it had already burnt stays burnt | Wandering #10384 |

## What Crossroads has to show

A village with a house that is joined to it, a cellar behind a door, a cave you walk into that runs under the village, and a ruin apart.

- **Every way in is safe.** By door, spell, defeat and loading, standing and crouching, alone and with company, you end on the floor and in nothing solid.
- **Every way of failing leaves you where you were:** a place that never gets ready, no floor, no room, a door that says no. Your company is with you, and whoever sent you hasn't done what depended on it.
- **A far part of the same land** is made ready while you play on, and a second trip asked for meanwhile replaces the first.
- **Joined or apart makes no difference.** The same house is built both ways, and roof, darkness, law and camping give the same answers.
- **One above the other.** In the cave you are in the cave, and in the street above it you are in the village.
- **Someone follows.** A wolf close behind comes through the door after you, one far off doesn't, and a guard who can't fit through comes later or not at all.
- **It remembers.** You open a door, take a hammer and leave. A week passes, you save and load, and it is as you left it.
- **Crossing with things in the air.** An arrow is flying and the scene's origin moves in the same step as you go through a door.

## What it should cost

Walking into a joined place isn't felt at all. Asking where you are and what it is like there uses no new memory, because it happens many times a step. How long a door takes depends on what has to be loaded, and that stays each game's own. Nothing has been measured.

## Left out

- **Loading the ground and drawing the far distance.** The Engine and the games do that.
- **A place that moves, such as a ship under sail.** That needs the same design as riding.
- **Locks, opening hours and who may enter.** The game answers the question; [things you can use](things.md) covers the door itself.
- **Maps of places,** and what the player has discovered.

## What Patch has decided

On 2026-12-24:

1. **Enemies may follow you through a door,** those close behind you, a moment later. Each game says who does it and how far. In Wandering, creatures already follow you out of caves and towers, because those are joined to the land. Through a door nobody follows in either game today, so this makes fleeing harder, houses stop being safe, and guards can come in after a thief.
2. **In Dagger's wilds, the land you are really in decides whose law it is.** Today it is the last town's. Crossing a border on foot can then start or end a hunt for you.
