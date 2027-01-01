# Places

Shared places and crossings design guide in Worlds and Crossroads (#12506). [Starting direction](#design-direction) is at the end.

**The idea:** everywhere you can be is a place: the open land, a town, a house, a cave, a ship. A place has a name, lies inside another place, says what it is like, and remembers what has changed in it. There is one way to get from one to another.

As with [actors](actors.md), nothing depends on what kind of place it is. A cellar and a cave differ in what they are like, and a game can mix that freely.

## Why

- **Dagger has the better crossing.** If going through a door fails, you are put back where you were. But undoing it is some fifteen steps that can fail too, and whoever sends you somewhere has to remember the rest: forget the way back, leave the ship, close the map. Loading a save goes another way, and coming ashore moves you once more afterwards.
- **Dagger has several answers to "where am I".** Out in the wilds, one of them is the last town you were in. That decides whose region it is, and what you drop on a hillside is written down under that town.
- **Wandering has half a dozen partial answers and no word for a place.** You are in the open world or in "a separate space", and its code asks which about sixty times. Caves, towers, towns and ruins are each found in their own way.
- **Arriving isn't equally safe.** In Wandering a journey waits for the ground, but waking after a defeat doesn't, and leaving a separate ruin doesn't check that there is room for you.
- **Both ask what kind of place it is when they want to know what it is like.** Dagger does so about 160 times, not counting where places are made: "not outdoors" stands for "has a roof", "is dark" and "no horses".

## Two ways to lie inside another place

| | What it means | Examples today |
| --- | --- | --- |
| **Joined** | It is part of the same ground. You walk in, and nothing loads | Wandering's towns, caves, towers and most of its ruins |
| **Apart** | It has a space of its own, behind a door. It may be bigger than it looks from outside | Dagger's houses and dungeons; Wandering's older ruins |

Dagger's towns are in between. They lie in the land and you walk in, but on the way in everything changes hands as it does at a door, and whoever was chasing you is left behind. On the way out nothing changes, and you are still in that town until you walk into another. They should become joined.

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

The design held: both games' places fit, and no trip that fails has anything to put back. These are the things we didn't know before.

### Getting there

- **Whoever remembers a point has to move it with the scene's origin.** That includes the part that keeps bodies apart: it remembered where each one stood, and after every move of the origin a crowd at rest began to push again. Someone who stands still keeps their spot exactly as it was given, so going far away and back rounds nothing off.
- **People far away can't stop the origin from moving.** The Engine keeps bodies within 16 km of it and refuses a move for anyone further off. So it isn't asked about them, and the ledger stands them where they belong again.
- **A trip that replaces another clears only its own note.** If you faint on a journey, the faint is written down first. The journey then ends, and must not wipe the note of the faint, or a save made at that moment forgets it.
- **Too low to stand isn't the same as inside something.** In a low passage you arrive at its nearer end, and not behind the wall.
- **Ask about the innermost place.** A spot in a cellar, named by the land around it, was raised to the street above.
- **A map in typed play belongs to one ground.** On other ground it begins anew.
- **A game with one scene for everything** gives each place apart coordinates that overlap nothing else that can be loaded with it.
- **Someone stuck deep inside something is freed before the next step.** The Engine refuses to move a body that begins there.

### Doors, and who follows

- **No way back has to be remembered,** not even in a save. A door knows both of its sides, so you come out with your back to it.
- **The two sides of a door have one lock.** It can be asked and turned while the other side isn't loaded, so a door bolted from within says so in the street.
- **The ways through a place have to follow its doors.** In Crossroads they didn't at first. A closet was shut, and whoever was sent into it walked up against the door and stood there.
- **The ways are made for one size of body.** Somebody taller needs ways of their own, or the game checks each step for them. That is how a guard finds that a cellar is too low.
- **Whoever doesn't fit tries again** every second, until there is room or the game says they have waited long enough.
- **People on ground that stays loaded behind you aren't seen.** They go on with what they do, and in the scene they may even stand where you do.
- **An arrow ends with the ground it flies over.** Where that ground stays loaded, it flies on and hits when it would have.

### What a place remembers

- **A thing belongs to the innermost place it is in,** however it got there: put down, dropped, or pushed over a threshold by a door. A hammer left in the village would otherwise be forgotten with the heath.
- **Forgetting takes that one place and no other.** What you put down there is gone. What you carried away from it stays yours, and the place has another like it: two hammers.
- **A place isn't forgotten while its ground is loaded.** The game looks when the ground is loaded again. What the player remembers of the place goes at the same moment.
- **A save must know what was not time away.** Two things went wrong here, and any game that forgets places after a time can get them wrong too:
  - It has to say when you were last in each place, also for one that is still loaded behind the door you have just come out of. Without that, a save made on the doorstep began the month anew.
  - The ground you were on when you saved was never away, however long you had been there. Loading mustn't judge it. Without that, whoever spent a month in a ruin and loaded a save there found it as new around them.

### What it can't do yet

- **Doors and other things you use work in one physics scene at a time.** A game that gives a place apart a scene of its own can't use doors in there yet. Wandering's older ruins are like that.
- **Something changed from afar that has never been loaded isn't forgotten** until it has been loaded once.

## How it plays out

- **You run into a house with a wolf at your heels.** Dagger's wolf stays outside today. It could come in a moment after you, if the game says that wolves use doors.
- **You are beaten in a ruin and wake at home.** The ground at home is ready before you stand on it, your company is with you, and the ruin still has the door you broke.
- **A spell sends you to a town that can't be made ready.** You stay where you are and are told, and nothing has changed.
- **You sleep on a porch.** The rain passes you by, but the cold doesn't, because the porch has a roof and no walls.
- **You ride away from town.** You are in the wilds now, and the town's law ends where the town does.

## What each game would change

This is checked against both games' code as of 2026-12-24. The places in the code are on #12553.

**Dagger's crossing is the starting point.** The largest change is that walking into a town stops being a crossing, and that the wilds become a place of their own, with their own memory.

- **Loading a save and the second half of coming ashore** go through the one crossing. So do a dungeon's teleporters and falling through the ground, which this page didn't name. The other ways, such as the court, the return spell and waking as a vampire, use it already.
- **Whoever asks waits for the answer.** Today the court closes your case before it moves you, and doesn't look whether that worked.
- **Every arrival checks for room.** Today it only looks for a floor. This page used to ask that of Wandering alone.
- **Houses and dungeons get room of their own in the scene.** They all lie at its middle today, and the land goes before they come. Two places can't be ready at once like that.
- **Doors know both their sides.** Today you come out where you went in, whichever door you use.
- **The questions about the kind of place** become questions about what it is like, a few at a time.

**Wandering gets a name for each place.** Its separate spaces become places apart. That is the older ruins, and also the rooms its developers test in.

- **"Ready" has to mean more.** Today a far journey waits until the game knows what the land there looks like. It doesn't wait for ground to stand on, because the land is loaded around one point only. Having the far part ready beside the near one is the largest piece of work here.
- **Every arrival waits and checks for room.** Waking after a defeat doesn't wait, and leaving a ruin doesn't check. The check knows about blocks only, not houses, trees or what you have built, and always asks for somebody standing.
- **A defeat calls off a trip.** Choose a far site on the map and be beaten while it is made ready: today you wake at home, and are then taken to the site all the same.
- **A ruin apart begins to remember.** Today it is thrown away as you leave. Doors, loot and cleared rooms there are wanted already (#9265).
- **What it keeps, such as every hole you dig, stays as it is.** None of it is kept by squares of land, so forgetting a square needs that first.
- **About half its sixty questions aren't about what a place is like.** They ask where something lies in the scene, whether the land is drawn, or how far a crossing has got. The first two are for whoever knows where loaded places lie, and the last for the crossing itself.

**The games keep** how land, towns, caves and dungeons are made, which places are joined and which apart, what each is like, who may enter, how much is loaded, and the loading screen.

**Actors change nothing.** They already name the place someone is in, and move someone whole when it is ready.

## Fixes that must not be lost

Each is a test in Worlds now.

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
| A fire waits while you are in a ruin apart, and what it had already burnt stays burnt | Wandering #10384 |

Two more turned up while Dagger's code was read for this page. Dagger hasn't fixed them yet, and nobody has seen them happen there. Each is a test in Worlds too:

- **Whoever is arrested after a journey by map comes before the court of the town they are in,** not of the one they left (Dagger #12599). An arrival by map has no way back.
- **When going somewhere fails, your companions still stand beside you,** also when the failure is a fault in the game itself (Dagger #12600).

## What Crossroads has to show

Each of these is a test in the default check now. The scene is called the parish. `scripts/play.sh here parish` lets you walk through it by typing, and `scripts/play.sh watch` plays its scripts in an open window: `parish-doors`, `parish-remembers` and `parish-far` in `words/scripts`.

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

Walking into a joined place isn't felt at all. Asking where you are and what it is like there uses no new memory, because it happens many times a step. How long a door takes depends on what has to be loaded, and that stays each game's own.

Measured on 2026-12-25 on an idle machine, in five runs. These are the medians, from the fastest run to the slowest, and they hold only what Worlds does. A floor in this test is a single box.

| What happens | How long it takes |
| --- | --- |
| Two hundred people each ask after a roof, the dark, the law and camping, in a land with a thousand houses | 0.05 to 0.06 ms |
| Two hundred people walk over a doorstep in the same step | 0.3 ms |
| The player arrives 90 km away with four others, and two hundred people stay behind | 0.8 ms |
| The scene's origin moves, with two hundred people in it | 0.2 ms |
| Ground comes with ten thousand things in it | 24 to 25 ms |
| Ground goes with ten thousand things in it, a tenth of them changed | 9 to 10 ms |
| Seventeen places are forgotten, with a thousand changes in them | 0.1 ms |
| A door opens or shuts, the only one shut among twenty | 0.04 ms |
| A door opens or shuts in a town of a thousand, half of them shut | 0.2 ms |

So walking about, asking and moving people cost next to nothing. **What can be felt is ground that comes with very many things at once.** Ten thousand of them take longer than one picture on the screen lasts, and the slowest tries took 36 ms. That doesn't matter while a door holds the world still. In the wilds, where play goes on, a game should bring ground in smaller pieces. The thousand doors cost more than twenty because every shut door of a town is handed over each time one of them changes, also those far away. That happens only when a door opens or shuts, and in any other step the doors cost nothing that could be measured.

What a game loads for a place, and how play goes on while a far part is made ready, hasn't been measured. That can only be done with a game's own land.

## Recovering a stuck live player (`BodyRecovery`)

Arriving at a place (`ClearSpots`) and freeing a live body already engulfed by a terrain edit, closing door or placed block (`BodyRecovery`) are separate decisions that share the same floor-and-room check in `RustyWorlds.Places`.

- **Strictly triggered by the Engine:** `BodyRecovery.IsUnresolvedPenetration` matches only `Spatial.ProposeCharacterStep` failures carrying diagnostic code `unresolved-character-controller-penetration`. `Recover` requires a matching failure before searching or invoking `Fallback`; omitting `failure` or passing an unrelated Engine exception returns `RecoveryOutcome.Ignored` with position and motion untouched. Waiting for colliders (`collidersPending: true`), being crouched and ordinary wall stops never move anyone.
- **Cheap healthy steps and recent trail:** `NoteHealthy` allocates nothing and makes zero Engine queries. It remembers `LastSound` plus a pre-allocated ring trail of up to **24** distinct spots spaced by `min(0.4 m, max(0.15 m, 1.25 * body.Radius))` (so consecutive recorded capsules overlap along a walked approach and cover ~9 m of path for a 4 m refill from the middle, while pacing back and forth refreshes local slots without evicting the approach trail). Spots stay in **place coordinates** (surviving scene-origin moves). Call `Invalidate` on crossings or teleports so stale places or bodies are never reused. After loading a save (`Restore`), only `LastSound` is present, so it behaves like a 1-spot trail until the body walks again.
- **Connected places (`IRosterRules.Together`):** pass optional `RecoveryRules.Places` (`IRosterRules?`, null by default so games without a roster take no new dependency) to keep remembered spots valid across connected places that share ground. When `Places` is null, only exact place-name matches share ground. When recovering into a connected place, `BodyRecovery` keeps the `Place` and place-local coordinates returned by `toSpot` rather than overwriting `Place` with the stuck place.
- **What is and isn't crossed:**
  - **Never crossed:** shut doors (`ShutDoors`), call-local `CharacterObstacle`s (including doors or gates that shut *after* the body walked past them), walls behind free space (any air gap), separate or touching colliders of another kind/instance (such as a static-mesh wall or ceiling touching a voxel refill), internal seams between touching static-mesh boxes, crouch-only lintels (for a standing body), narrow gaps, or ceilings.
  - **May be exited (same engulfing solid):** when the backward capsule sweep from a proven-clear candidate hits within the starting capsule's own radius (`~0.31 m`), it is an ordinary local exit (nearest permitted wins, `Remembered` wins ties). When the outer face is further away (ground that closed widely over the body — `0.5, 1, 2, 4 m`, standing or crouched), it is treated as the same engulfing solid **only** if all checks pass — continuously solid all the way from the start axis (no air gap), the same collider throughout, no internal seam before the outer face, and (when supplied) inside `closedVolumes`; if any check is in doubt, it counts as a wall.
  - **Distinguishing merged refills (`closedVolumes`):** games that edit voxel terrain can pass the scene-space edited box(es) as `closedVolumes` (`ReadOnlyMemory<ClosedVolume>`) to `Recover(...)`. Any outer face or interior sample outside `closedVolumes` is treated as a pre-existing barrier — preventing crossing touching merged voxel walls, touching merged voxel ceilings, or straight return lines across a wall walked around earlier — while allowing barrier-safe sideways recovery out of the refill even for a stationary or freshly-loaded body under a roof, without waiving wall protection.
  - **Order for wide-solid exits:** (1) clear `Remembered` trail spot within `MaxRememberedDistance = 6 m` (when `closedVolumes` is omitted, a wide-solid return is allowed only when the body's own recorded footprints continuously cover the straight return line with its `BodySize.Radius`, proving no pre-existing wall stood across it), (2) `Above` straight up within `closedVolumes` (up to `MaxUpDistance = 3 m`; wide upward exits require `closedVolumes` so a touching merged voxel ceiling is never crossed when bounds are unknown), and (3) sideways `Nearby` within `closedVolumes` (barrier-safe by default), or when `closedVolumes` is omitted only if the game explicitly sets `RecoveryRules.AllowWideSidewaysExit = true` (`false` by default).
- **Bounded search and floor/room checks:** every candidate rechecks current `BodySize` and headroom (world + shut doors + call-local `CharacterObstacle`s), walkable floor support (`StepUp = 0.45 m`, `MaxFloorDrop = 0.5 m`, `SteepestSlopeRadians = pi/4`), barrier rules above, and the game's `RefusesCandidate` rule.
- **Motion, time and throttling:** moving the body removes only velocity pointing back into the obstacle (`BodyRecovery.AdjustMotion`) and keeps everything else without advancing game time. A game can forbid recovery altogether (`RefusesRecovery`, such as a prison or trap) or provide a `Fallback`. When no candidate is safe, the player stays put, `FirstNotice` is true once, the report states plainly why (including when sideways exit through a wide solid is disallowed by default), and repeated searches are throttled to once per `RetrySeconds` (`1` s) or immediately when `groundRevision` changes.
- **Saves, diagnostics and Crossroads trial:** `Read()` / `Restore(...)` keep place-coordinate state and always revalidate after reload. `RecoveryReport` gives developers the initiating condition, attempted location, body/stance, outcome, source, chosen spot, reason and per-category rejection counts. In Crossroads `parish`, `"The parish"` developer page (and typed `close-ground 0.5|1|2|4|clear`) closes solid ground around the player against cottage walls and across the connected hamlet/cottage threshold.

Named checks over the real Engine:

```bash
dotnet test tests/RustyWorlds.Tests/RustyWorlds.Tests.csproj --filter "FullyQualifiedName~BodyRecovery"
dotnet test tests/Crossroads.Tests/Crossroads.Tests.csproj -p:WorldsSource=$PWD --filter "FullyQualifiedName~PlayerRecoveryTests"
```

## Unified location authority (`Locations`) and defeat recovery (`DefeatRecovery`)

- **One authoritative query (`Locations`):** composes `Atlas`, `Ledger`, `Roster`, optional `Crossings`, and optional `RoadTravel` so any caller asks `Locations.Of(actor)` (zero allocations in steady state) to get in one `Location` struct:
  - `Kind` (`Resident`, `Travelling`, `Away`, `Nowhere`) and `HasLiveBody` (false while on `RoadTravel` or away — including for companions in `WhereKind.Company` of a travelling leader),
  - authoritative `Spot` and `Place` (from `RoadTravel.Where` while travelling, otherwise `Roster.Where`),
  - `InApartPlace`, immediate `ReturnSpot`, and outermost-ground `ContinuationSpot` (tracked atomically by `Crossings` via `Trip.ReturnTo`, `Trip.Through`, or pre-crossing spot, saved via `Locations.Read()` / `Restore(...)`, with a zero-alloc structural `Atlas` fallback when unrecorded).
- **Atomic crossing commit hook (`ICrossingRules.Moved`):** runs once only after every check that can fail (`FindRoom`, `AlsoFits`, `Refuses`, `OriginMove`) succeeds and `Roster.SetDown` + return-spot updates commit, and **before** `Edges` notifications and `IGetsReady.Arrived()` unload the old ground (`Stretch.LetGo`). Games move loose carried goods (`Carrying.CarryAcross`) here so failed crossings never mutate them and the old ground never despawns items out of the player's hands.
- **Zero live-body observation leaks during map travel:** `RosterThings.Locations`, `Things.About(things, in Location)`, `ISightRules.HasLiveBody`, `Locations.ShareLiveGround`, `Locations.SceneBeginningOf`, and `Inspector.Locations` ensure entities and physical sounds near an abandoned departure body never leak while `RoadTravel.IsActive`.
- **World-keeps-moving defeat recovery (`DefeatRecovery`):** coordinates captivity/unconsciousness/prison recovery over `Clock` + `Crossings` + optional `RoadTravel` + `ItemContainers`. `Begin` cancels any competing `Crossings.UnderWay` trip and aborts any active `RoadTravel` trip (`RoadTravel.Abort`), runs `IDefeatRules.OnCaptured` once (with atomic `DefeatRecovery.Strip` helper that respects `Container.LetsGo`, unequips selected worn items, and records `Cause` in `Histories`), advances the single `Clock` via `Clock.Begin`/`Clock.Pass` so ongoing fires, journeys, and deals keep moving deterministically, and relocates cleanly via `Crossings` with retry, `Redirect`, and save/reload safety.

## Left out

- **Loading the ground and drawing the far distance.** The Engine and the games do that.
- **A place that moves, such as a ship under sail.** That needs the same design as riding.
- **Locks, opening hours and who may enter.** The game answers the question; [things you can use](things.md) covers the door itself.
- **Maps of places,** and what the player has discovered.

## Design direction

Starting defaults (each game can tune or override them):

1. **Enemies may follow you through a door,** those close behind you, a moment later. Each game says who does it and how far. In Wandering, creatures already follow you out of caves and towers, because those are joined to the land. Through a door nobody follows in either game today, so this makes fleeing harder, houses stop being safe, and guards can come in after a thief.
2. **In Dagger's wilds, the land you are really in decides whose law it is.** Today it is the last town's. Crossing a border on foot can then start or end a hunt for you.
