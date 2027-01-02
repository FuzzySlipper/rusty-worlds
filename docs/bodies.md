# From Asset Studio into a game: a person

Everybody in Crossroads has a real body: on the island, in the village with the raiders and with the robber on the moor, in the street at night,
along the wagon's road and the causeway, by the two timber houses, in the parish, and in the ring. The street by day is drawn in small cubes, with figures of small cubes in it. When it is
drawn in boxes, its people have their bodies too. They show how a game gets its people: a body, its clothes and its motions are made in Asset Studio,
from files that stay in the game's repository, and the game's code only says who somebody is and what they do. There are ten bodies for all of them,
handed out so that those who stand near each other differ. The robber alone wears a hat, so that one sees from afar whom the guard pays for.

These are still boxes on purpose: the animals and the rat in the ring, those who try to get at you in the dens of `walking`, the one who shows in
`field` where a journey has got to, and the dead one in `containers` who is only there to be searched.

| File | What it is |
| --- | --- |
| `crossroads/Bodies/bank.json` | Single `motion-bank/1` source of truth (`"rig": "ue5-core-82"`): the 4 skeleton frames, 10 bodies, cast bindings, LOD budgets, pack lists, and domain activities |
| `crossroads/Bodies/recipes/*.json` | One recipe for each body: its shape, clothes, hair and colours, as Studio's Parahuman editor saves them |
| `crossroads/Bodies/motions/*.motion.json` | One spec for each core procedural motion (`stand`, `walk`, `sit`, `lie`, `raise`), made with Motion Studio's handles |
| `crossroads/Bodies/motions/fights/*.motion.json` | The same for the ring: guard, blows, spells, flinching, staggering, kneeling and falling |
| `crossroads/Bodies/packs/*.pack.json` | `motion-pack/1` clip bundles (`base`, per-frame `sit-*`, `village`, and `fights`), baked onto every one of the four frames |
| `crossroads/Bodies/build-bank.mjs` | Runs `studio motion build-bank` on `bank.json` and applies narrow, documented workarounds for current Asset Studio gaps |
| `crossroads/content/people/` | Compiled `bank.runtime.json`, near/far `ue5-core-82` body GLBs, `motions/<frame>-<pack>.glb` + `.marks.json`, and [LICENSES.md](../crossroads/content/people/LICENSES.md) |
| `crossroads/Bodies/moves.json` | Crossroads' per-move gameplay rules (`goes`, `goesLeft`, `seat`, `laid`, `steps`, `fights`, `once`) mapped to clip names in `bank.runtime.json` |
| `crossroads/Bodies/Bodies.cs` | Loads `bank.runtime.json` via `RustyWorlds.Presentation.MotionBank` (with all 16 `Ue5HumanoidRig` `Follow` + `Counter` limb twists and rig-agnostic `MotionBankHandFrame`) and draws every person |
| `crossroads/Bodies/Manners.cs` | Says what people do with their hands and heads who stand or sit together |
| `crossroads/Bodies/Fighting.cs` | What a fight says about a body: the move, and where the hands are (via `MotionBankHandFrame`) |
| `crossroads/Ring/FightingBody.cs` | Says that for an enemy in the ring |

## A new body

1. Make it in Studio's Parahuman editor and save its recipe as `recipes/<name>.json`. Set `frame.basis` to `gnm`, and `pose` to
   `{ "name": "bind", "rotations": {} }`.
2. Add it to `bodies` and `cast` in `crossroads/Bodies/bank.json` under one of the four `frames` (`tall-man`, `short-man`, `short-woman`, `tall-woman`).
   If the recipe introduces a new `outfit.top` or `outfit.bottom` piece name, add `"garment.<name>"` to `lod.near.keepCovered` in `bank.json`.
3. Rebuild the motion bank:

   ```bash
   STUDIO=/path/to/asset-studio node crossroads/Bodies/build-bank.mjs
   ```

   `studio motion build-bank` exports every body on canonical `ue5-core-82`, builds near (36,000 tris, 1024 px, 8 face morphs) and far (`plainFar`: 6,000 tris, 256 px, 0 morphs) LODs, verifies `sameFrame` rest-skeleton signatures across every body sharing a frame (and between near and far LODs), bakes all four packs (`base`, `sit`, `village`, `fights`) onto all four frames, and emits `content/people/bank.runtime.json` and `LICENSES.md`.
   With `--motions-only` it skips body exports and only rebuilds clip packs.
   Near by, the top and the trousers or skirt are kept whole under what covers them (`keepCovered`), because an arm that goes up shows what was hidden under it. Look at
   a new body in its widest moves, with an arm up and in a deep step. If the legs come through a tunic there, give its hem some `outfit.hemFlare`.
4. Say in `cast` in `bank.json` who has it: by their whole name, or by its first part for `"Tam Birch"` and `"raider-3"`. Whoever isn't there has no body, and
   the scene draws them in its own way.

The cheapest way to another person is other clothes, hair and colours on a frame there is already: the same height, build and face shape. Those
bodies have their joints in the same places, so one set of clip packs does for all of them. The ten stand on four frames, and `studio motion build-bank`
stops if a body's `rigSignature` diverges from its frame's reference body.

## A new motion

1. Make it in Motion Studio and save its spec in `motions/` (or `motions/fights/`), or add a Golden Seed from Studio's library into `packs/village.pack.json`.
2. Add the clip entry to the relevant `packs/*.pack.json` and declare its activity in `bank.json` and per-move flags in `moves.json` (`goes`, `seat`, `laid`, `steps`, `fights`, `once`).
3. Run `STUDIO=/path/to/asset-studio node crossroads/Bodies/build-bank.mjs --motions-only`.
   `MotionBankManifest` reads `footContacts` (with `maxSlideMmPerSec`) and `interruptWindows` (with `policy`) directly from `bank.runtime.json` — no separate `.marks.json` parser is needed in game code.
4. Run `BodiesTests`, `FeetTests`, `WorksTests`, and `FightingBodyTests`. They verify every body's feet, hip height, seat/bed/tool/weapon hand accuracy, 0 bytes GC allocation, all 16 `Ue5HumanoidRig` twists, and third-person combat on all four frames.

## Current Asset Studio pipeline gaps (worked around in `build-bank.mjs`)

Shaking out `studio motion build-bank` live on Crossroads surfaced concrete upstream gaps that `crossroads/Bodies/build-bank.mjs` works around in isolation until fixed in Asset Studio:

1. **`motion.bake` on `ue5-core-82` ignores `referenceRig` proportions (`apps/node-worker/src/motion.ts:2249`):** `fitParahumanRestToSkeleton` is called with `{ positionsOnly: isFirstPersonBake }` instead of also enabling `positionsOnly` for `ue5-core-82`. Because `ue5-core-82` bone rest rotations differ from MPFB by 90–136°, `fitParahumanRestToSkeleton` returns `null`, `motion.bake` solves every `kind: "spec"` clip on the default `mpfb-wayfarer` skeleton (`pelvis.Y = 0.8751 m`, straight rest legs), and `retargetCanonicalHumanoid` (`soma-retarget.ts:764`) skips rest-axis alignment (`srcIsParahumanFamily = true`) — introducing both a `framePelvisY / 0.8751` pelvis-height rescale and an ~8° GNM thigh/calf rest-angle error on `Sit`, `Village-Idle`, `Village-Listen`, `Village-Nod`, and `Slam`. Workaround: `build-bank.mjs` bakes GNM procedural specs on each frame's recipe in `mpfb-123` and converts 1:1 via `studio motion retarget --rig ue5-core-82`.
2. **Dropped `.marks.json` fields in `motion_bank.go`:** `runtimeFootContactSpan` (`motion_bank.go:113-119`) omits `maxSlideMmPerSec`, and `runtimeInterruptWindow` (`motion_bank.go:126-131`) omits `policy` when writing `bank.runtime.json`. Workaround: `build-bank.mjs` restores both fields from each pack's `.marks.json`.
3. **Unscaled `strideM` fallback for `in_place` loops (`motion_bank.go:1322-1327`):** When `rootMotion.horizontalDistanceM == 0`, `build-bank` falls back to the unscaled Golden Seed constant (`1.44 m` / `2.3 m`) across all frames regardless of height (`1.56 m` to `1.86 m`). Workaround: `build-bank.mjs` clears unscaled `in_place` `strideM` so `PlantedLegs` measures per-frame stride.
4. **`keepCoveredAuto` omits `"garment."` prefix (`motion_bank.go:1702-1710`):** `parahuman.light_copy` matches mesh names like `"garment.shirt"`, whereas `keepCoveredAuto` passes `"shirt"`. Workaround: `bank.json` sets `"keepCoveredAuto": false` and lists `"garment.*"` explicitly in `lod.near.keepCovered`.
5. **No per-frame `sitOn` seat-height fitting in `build-pack`:** Sitting clips need per-frame `pelvis.height` and knee/hip bend fitted to a `0.48 m` seat. Workaround: per-frame `packs/sit-<frame>.pack.json` specs.
6. **Cache/report clutter & sequential body exports (`motion_bank.go:1016, 1031`):** `build-bank` writes `.bank-cache/` and `bank-report.json` directly into `--out-dir` with no `--cache-dir` flag, and exports all 10 Parahuman bodies sequentially on one worker (~4m50s vs ~2m parallel). Workaround: `build-bank.mjs` removes `.bank-cache/` and `bank-report.json` after a clean build.

## In the game's code

The game names somebody and a move, and never a body, a clip, a bone or a file:

```csharp
bodies.Show(id, "Ada", Move.Sit, seat, yaw, clock.Played);
```

It says so anew for every picture, with the world's own time. So people stand still while the world waits, and a walk goes as far as somebody
really went, at any speed.

It can say which way they look too. The head turns that far over whatever they do, and past what a neck can do all of them turns.

Somebody on a chair is shown with the seat and how far they are into it (`Seated`), so they sit down and get up in their own time. For that there is one motion each way: it leads on from standing and goes over into sitting, while the seat says where the body is and the feet stay where they are. In a town one stands before a seat for a moment, backs up to it and sits
down. Nobody walks off before they are up. Whoever is talked to stays seated and looks up.

A bed goes the same way, with the bed and how far they are into it (`Bedded`), and two motions for each side of it. They stand beside it, back up to the edge, sit down, swing their legs in and
lie, and in the morning it goes the other way round. The motion leads the whole body here. The bed only says where the hips lie and how high they are at least, and the feet hold on to the floor until the body sits.
They sit further out than they lie, so that their legs are before the bed, and get to its middle while the legs are up. Arms that they prop themselves up on are kept above it.
Which side it is comes from where they stand. Whoever is spoken to at night gets up first.

Whoever was hit lies on the ground, which is shown like a bed without height (`Bedded.IsGround`), and gets up from it with a motion of their own. If somebody helps them, the first who does stands at
their feet, a little to the side, and pulls them up by the hand (`Raising`). Both motions begin at the same moment, and `Clasp` leads the two right hands to the middle between where the motions
have them, or as near to that as both arms reach. So they meet whoever the two are. Neither goes anywhere until that is over. A save doesn't keep it: after loading both stand.

What people do with something that goes by a clock of its own is led by that clock, and never the other way round. The bar of the pump by the two houses goes up and down (`Pumping`), those who have it are as far along their motion as the bar is (`into`), and `Bodies.Pumps` puts both hands on it. The two sides are half a stroke apart. A bucket (`Pail`) hangs from the right hand, and the rules of the fire say when its water leaves it. The motion is timed so that both arms are ahead just then, and `Bodies.Carries` has the left hand tip it. The time for the throw goes off what they have at the well, so they come as often as before.

Whoever runs because they are afraid leans further ahead and holds their arms close: `Flees(id)`, said anew for every picture like `Speaks`. That motion has the same stride as the ordinary run,
so one can go over into the other in the middle of a step. Its arms hold quite still, so half of the ordinary run swings them. A town says it of whoever runs home from a shot, the village of whoever runs from raiders.

There are two walks. `stroll` is for whoever is on their feet in a town, and `walk` for those who fight, whose steps belong to the fights and stay as they are.

Talking, listening, nodding and waving lie over standing or sitting: a talk and a wave have the arms and the back, and listening has only the head. `Manners` says who does what. Two who
have stood near each other for a moment speak by turns. One in three who comes is waved to. Whoever the player talks to has eyes for nobody else.

## Somebody who fights

In the ring the weapon itself meets you, so it is drawn exactly where the fight has it. The body follows the fight and is never asked anything:

```csharp
bodies.Show(id, "enemy-sword", new Fighting(Move.Above, into) { Right = sword, Left = nothing }, feet, yaw, now);
```

- The fight says how far along the move is. A blow's motion has one second for drawing back, one for the strike and one for the recovery, and each
  is played as fast as that part of the fight goes. So the times stay the fight's, whatever a slider does.
- Legs, hips, back and head come from the motion. The hands are put where the fight has them, and the elbows follow.
- `Grip` says where a hand is and which way the weapon goes on from it. Where the arm is too short, `TooFar` says what gives way: the whole body
  comes after the hand, the hand lets go, or the arm is only stretched out that way. Make the motion lean and turn far enough and none of them is
  seen much.
- An elbow hangs, unless `ElbowUp` says that it is out to the side, as when a bow is drawn.
- A spell is `Bolt`, short and with one hand, or `Fireball`, long and with both hands over the head. It has the same three parts, and leaves the hand at
  the end of the first. The hands come from the motion, so leave `Right` and `Left` empty. A clock with nothing between letting go and recovering
  leaves the second part out. `HoldsSpell` is for one that is ready and waits. A broken one is a stagger or a fall like any other.
- Only while he staggers or lies on the floor is it the other way round, and his weapon goes along with his arm. Nothing counts then.
- `FightingBodyTests` fight against all six kinds. A fist may be a centimetre from where the fight has it, and the fight has to go the same to the
  last digit with and without a body.
- On the ring's page "They are drawn as" changes between people and the boxes they once were.

The motions for the ring are in a pack of their own, `fights` in `bank.json`, baked for all four frames (`tall-man`, `short-man`, `short-woman`, `tall-woman`). Every body brings its frame's packs along into every scene through `MotionBank`: the Engine has each model only once, and one that is on show already takes no more motions. So the ring opens cleanly from any scene that has already shown those bodies.

Four of them are for whoever loses heart: `shies`, `run`, `runsLooking` and `kneel`. Both runs go as fast as he really gets on and step for step alike, so he can look back in the middle of
one. Kneeling has three parts of a second each, for letting go and going down, for kneeling, and for getting up. In these his arms are the motion's own, and his weapon goes along with his hand.

## Feet that stay on the ground

A walk that is only played slides: the clip has its own speed and its own turns, and the game has others. So the clip has the hips, back and arms, and
the legs are bent so that each foot stays where it was put down until its turn comes. On Crossroads' ten bodies a foot that is down moves half a
millimetre at the most from one picture to the next. With the clip alone it is up to 9, and with the clip it had before up to 27.

Three parts of Worlds do it, for any body with thighs, calves, feet and balls. The game keeps its bodies, clips and tables. In Crossroads everybody has them who stands, walks or sits. Whoever lies or fights in the ring doesn't.

| Part | What it does |
| --- | --- |
| `Steps` (`RustyWorlds.Footwork`) | Says where both feet are, how far each is lifted and rolled, and where the body is. It knows no Engine and no model, so a test can walk somebody without a picture |
| `PlantedLegs` (`RustyWorlds.Presentation`) | Measures a model once, in the clip it stands in and the one it walks in, and turns `Steps` into two leg chains and four turns for the Engine's `SetPose` |
| `HipsInClip` (`RustyWorlds.Presentation`) | Where the hips are all through a clip, looked up once. Asking the Engine for them in every picture cost three times as much as all the rest |

```csharp
// Once for each model:
PlantedLegs legs = PlantedLegs.Of(engine.Animation, mesh, new("thigh_l", "calf_l", "foot_l", "ball_l"), new("thigh_r", "calf_r", "foot_r", "ball_r"), "Standing-Idle", "Walk");
HipsInClip standing = legs.HipsIn(engine.Animation, mesh, "Standing-Idle"), walking = legs.HipsIn(engine.Animation, mesh, "Walk");

// Once for each person:
Steps steps = new(legs.Stride, new StepsTuning());

// In every picture:
steps.Step(feet, yaw, seconds, toGo);
OfFeet<Vector3> hips = HipsInClip.Mix(standing.At(along), walking.At(steps.Phase), steps.Walks);
// The clips: standing, and over it the walk at steps.Phase with the weight steps.Walks.
Transform placed = new(steps.Feet, upright, Vector3.One);
placed = placed with { Translation = placed.Translation - Vector3.UnitY * legs.Lower(steps, placed, hips) };
legs.Pose(steps, placed, hips, 1, chains, turns);
```

- **The body is drawn where `Steps.Feet` says,** and not where the game has it. A game moves people at their full speed from one step to the next.
  `Steps` gathers speed and brakes, and is up to 40 cm behind for it and never ahead. Set `Gathers = null` for a body that mustn't trail.
- **`toGo`** is how far somebody still goes. With it the last steps are short ones. Without it they step past their place and back.
- **Give everything for `SetPose` at once.** The Engine replaces all chains and turns of a body with each call, so a head that turns goes behind the four turns.
- **When the scene's origin moves,** call `MoveOrigin` with the same way as everything else. Otherwise they are taken for put somewhere else, and stand still for a moment.
- Whoever gets further than anybody can walk is put there and stands. So a jump in time needs nothing.
- Whoever hurries takes more steps, and from some length on not longer ones. The body goes down by an eighth of a leg at the most. A foot that is still out of reach then, as after a
  sharp turn at a run, comes off the ground. It is a fast walk all the same, and a run needs a clip of its own, as below.
- A sill or a step is not a slope: the feet are put on the floor and the body rises softly.
- It makes no garbage. A hundred people cost about 1.2 ms in a picture with their legs planted, and .2 ms with the clips alone, in a debug build on one core.
  Whoever is far off can go without.

### Running

Give `Steps` a run as well, and whoever is faster than `StepsTuning.RunsFrom` breaks into it. They walk again below `WalksFrom`, and between the two they go on with what they do.

```csharp
Stride run = legs.RunIn(engine.Animation, mesh, "Run");
HipsInClip running = legs.HipsIn(engine.Animation, mesh, "Run");
Steps steps = new(legs.Stride, new StepsTuning(), run);

// The run lies over the walk at steps.RunPhase with the weight steps.Runs, and the hips are mixed the same way:
hips = HipsInClip.Mix(hips, running.At(steps.RunPhase), steps.Runs);
```

- **In a run the clip has the feet,** and it goes on just as far as the body does. Both feet are off the ground for a third of the time, and nothing could hold them there.
  A foot that is down moves by some millimetres from one picture to the next.
- The clip has to run on the spot, like a walk. It may begin anywhere in the stride: `RunPhase` has the same foot on its way as the walk has.
- Without a run nothing changes.

### Larger and smaller bodies

A body may be drawn larger or smaller than its model, but the same in every direction. Give `Steps` the stride `legs.Stride.Scaled(large)`, and the run scaled as well, and place the model with
`new Transform(steps.Feet, upright, new Vector3(large))`. `Lower` and `Pose` take the size from there. Longer legs take longer steps in the same time.

## Sitting down, working, and what one does by turns

`RustyWorlds.Settling` has what lies between a place in a town and a move:

- **`Settled`** is how far somebody is into a seat or out of it: `Out`, `GetsIn`, `In`, `GetsOut`. The game gives it a `Passage`, the seconds for each way,
  and says in every step whether they want the seat and whether they stand ready before it. Nobody is on a seat from one step to the next, and
  whoever is called gets up first. `Put` gives it what a save had. The game shows `Into` with its own clip or by going over from standing to sitting.
- **`Repertoire`** is what somebody does by turns at one activity, such as listening, listening and nodding. A piece is played to its end, none follows itself if there is
  another, and two beside each other don't do it in step. Nothing in it needs saving.
- **`AtWork`** is somebody at an anvil, behind a counter or on watch. `Work` says what is done there: a `Repertoire`, and a `Passage` if one has to get into the place. In every step
  the game says whether they are to be there, whether they stand ready, and whether something keeps them from it, such as somebody who speaks to them. Then they stop, wait as
  `Pauses`, and go on a moment after they are left alone, with whatever they do most often there. Give a `Piece` its `Stops`, the parts of it in which it can be broken off, and nobody stops with a hammer on its way
  down. A motion's `.marks.json` says where that is, as `interruptWindows`. Read those of the clip into `InterruptWindow`s, which have the same names, and `InterruptWindow.StopsOf` makes the `Stops` of
  them: all of the motion but what is marked `commit_then_ack`. A piece with an empty list is done to its end. Where a motion has no such marks the game says it. They go on only once they stand ready again, so say that they don't while they are still turned to
  somebody. While they are in and don't pause, show the clip of `Does` at `Into`.
  Whoever has a tool in their hands takes it away from the iron or the wood before they turn to anybody, which takes half a second in Crossroads.
  Nobody may turn while they get in or out: they would take their things from beside the anvil. If they are to go while they face somebody, turn them back first, and only then say that they aren't to be there.
- **Hands at work** are Crossroads' own, in `Bodies/Works.cs`. A `Station` says for each kind of place which tools there are, where they lie, and where the hands are through each motion, because a motion knows
  nothing of how high a counter is or how long an arm. Between two such moments a hand goes from one to the other, and `Bodies` bends the arms with the same chains that plant the feet. So a hammer meets
  the iron and a cloth lies on the wood, on every body. A tool that nobody has lies at its place. For a place of your own write down its moves, tools and moments, and copy `WorksTests`: it measures how
  far a tool jumps when it is taken up, how deep it goes into the wood, and how fast the hands are, and that the feet stay where they are. Where a place lets one stop is written down with it, in its own time, and
  `Station.Within` takes away from that what the marks of the motion don't allow.
  An axe is held in `Both` hands: the right one goes along a curve through its moments, higher for whoever is tall, and the left one stays on the same handle. A saw stays where it is while whoever has it turns a little
  to somebody, and so do both hands. When one turns away further they let go, and the saw stays in its cut until they turn back (`LetsGo`). Where no house has a block or a trestle to work on, the station brings it along as `Stands`, and the town puts it there.
- **`Hauling`** is somebody who fetches a crate or a sack, carries it somewhere and puts it down, once and again for as long as the game says that there is one more. A `Load` says how long taking it up and
  putting it down take, and when it is in their hands. Have them walk to the load while they are at `Comes`, and to where it belongs at `Carries`, and say when they stand there. Draw the load in their hands while they
  have it (`Has`), and otherwise where it lies. Let them stand there for about a second before you say so, or their last step still slides while they bend. The game counts the loads. Whoever has one brings it to its place before they go anywhere else, so ask `IsBusy` before you send them.
  Crossroads' own part is in `Bodies/Haulage.cs`: where the crates lie, and where one is held through one motion of lifting, which played backwards puts it down again. Whoever is called to something urgent puts
  theirs down where they are, whoever falls lets go of it, and it is fetched from there later. `HaulageTests` measures whether it leaves the ground without a jump, stays level and stays between both hands.
- **`Giving`** is for two who meet, and one of them gives the other something. Keep one for the two of them. `Gift.Stand` says where they stand face to face, and you look up whether anybody can stand there and
  send them. Call `Step` with whether each of them is there. They reach out when both are, and when `Step` returns true, the thing is the taker's and `wants` has to be false from then on. Until that step it is the
  giver's. Play the motion of reaching out by `Into`, which goes backwards when one of them is called away or spoken to, and turn or walk nobody while `IsBusy`. Whoever waits in vain for `Waits` seconds gives it
  up: `GaveUp` stays true until you no longer want it. A save needs `Stage`, `Into`, `Waited` and `GaveUp`, which `Put` takes back. For the hands, lead both to one point between the two, so that the thing stays where it is while it changes hands.
  Send them to those very spots and not to the nearest cell of a grid, or they stand too far apart for their arms. With two motions of the same length in which the hand is out in the middle, the thing goes over in the
  middle of both.
  Crossroads' own part is in `Bodies/Present.cs` and `Towns/Bringing.cs`: at noon the baker takes a loaf from the counter and brings it to the smith, who comes to meet them, sits down with it and eats it. What
  somebody has in their hand stays before them while they walk, turn and sit. `PresentTests` measures it from everybody to everybody: the loaf doesn't move while it changes hands.
- **Blows** outside the ring are Crossroads' own, in `Bodies/Weapon.cs`. A `Weapon` is what is seen of a sword, a cudgel, a knife, a hammer or bare fists, and which motions strike with it by turns. The motions
  are the ring's own, baked for every body. `Blowing` stretches each to the seconds that the village's rules give a blow for winding up and coming back, so the blade is out in the step in which it hits. The
  hands go along the paths that the ring has for a man, turned to the length of each arm, the weapon hangs on the right hand and its fingers close round the handle. A blow that is broken off eases out instead of
  jumping back. `WeaponTests` measures all five weapons on all ten bodies: that it is in the right hand and its handle amid the bent fingers, and how fast the hand is at most.
- **`Face`** is what a face does by itself: when somebody blinks, how far their mouth is open and how round it is while they speak, and that their eyes are shut while they sleep. Keep one for everybody whose
  face can be seen, call `Step` with whether they sleep and whether they speak, and put `Shut`, `Open` and `Round` on the shapes your faces have for that. Each goes from 0 to 1. Take less of `Open` if your
  shape for it is a yawn. From a few metres away nobody sees a face, so leave out whoever is far, and give them all the time at once when they come near again.
- **`Exchange`** says which of two speaks now, from their numbers and the time alone, so both sides agree without being told.

The game says what stands behind the numbers: which clip, and when somebody is at what.

## What a game does to take this

For a game that has people of these bodies already, as Chaos and Opportunity has in `ChaosBodies`:

1. Take a release that has it. The three parts come with the two packages it uses already.
2. Make a `PlantedLegs` for each model when it is opened, near and far, beside the measured stride. It replaces the measuring.
3. Give each person a `Steps`. Feed it where the town has them, with how far they still have to go, instead of counting how far they went. Draw the body at `Steps.Feet` and `Steps.Yaw`.
   Leave it out for whoever lies.
4. Lay the walk over standing with the weight `Steps.Walks` at `Steps.Phase`, instead of going over to it after a quarter of a second. Lay a run over both the same way, if the
   game has one, with `Steps.Runs` at `Steps.RunPhase`.
5. Send the chains and the four turns together with the two for neck and head.
6. Where the scene's origin moves, call `Steps.MoveOrigin` beside what does it for the remembered feet.
7. Keep a `Settled` for whoever has a seat, and step it with the town. Don't let anybody walk before it is `Out`. While it is `GetsIn` or `GetsOut`, draw them between standing and
   sitting. Sitting feet are planted like standing ones, so the same person fits seats of different heights.
   Save its stage and `Into`, or `Put` it as `In` after loading for whoever is at their seat.
   A bed can have one too, with the longer times its motions need. Those go over the edge from standing beside it to lying, so put the hips of the clip on the bed once they lie, and the feet of the
   clip on the floor while they stand. `Bodies.Lying` in Crossroads does it. Measure whether a foot, a knee or an elbow goes through the bed on the way, for the shortest and the tallest (`BedsTests`): most motions sit down nearer to its middle than one can. Give the bed's top a height that nobody can step onto, or it counts as floor.
8. For people who stand together, let `Exchange` say who speaks and a `Repertoire` what the other one does. In Crossroads `Bodies/Manners.cs` does it.
   It is a game's own, because it decides who knows whom.
9. Give whoever works an `AtWork`, and each kind of work place a `Work` with the clips that fit there. Don't let anybody walk off before `IsAt` is false.
10. Copy a test like `FeetTests`: a foot that is down stays, on every body and at every seat.

The walk, sitting down
and getting up that Crossroads uses are there as `villager.walk_loop`, `villager.sit_down` and `villager.stand_up`. In the last two the hips stay over the origin, because the seat
says where the body is: play them at `Settled.Into`, and not by the clock. Packs that Studio made before 2026-12-31 have everybody who waits on knees bent by 20 degrees, leaning ahead or back.
Make those again, and then look at the hands of whoever waits at their work: they stand a little higher and further back now.

## Near and far

Whoever is more than 18 m from `SeenFrom` has the plainer body, and gets the other one back at 16 m. The Engine has no such levels for bodies
that move, so `Bodies` changes the model itself.

## What is missing

- Kneeling has no motion outside the ring. The gunner on the causeway lifts his rammer, but it doesn't come down.
- Faces blink, talk and sleep, and do nothing else: nobody smiles or frowns yet, though the bodies have shapes for it. In the ring they do nothing at all, and the plainer bodies have no face that could.
- Sleepers lie under a draped wool blanket with a pillow and bedside boots set on the floor, covering their legs and shoes cleanly without duplicating the ten merged Parahuman GLBs (near + far body GLBs total ~23.3 MB across 20 files, so barefoot variants would double body mesh storage and GPU memory). Sleepers still lie still without turning over, and during getting-in/getting-out transitions their merged-mesh boots remain part of the body model.
- At work: the smith's iron cools smoothly from glowing orange to dark iron when paused or unattended, the woodcutter's log splits into two halves under the axe, those at the beans tend the plants between crate carries (`villager.lift_crate` in `packs/village.pack.json` supersedes the older faulty `carry.crate_in` seed), and shopkeepers hand parcels across the counter. A crate that lies on the ground still doesn't block walking routes, and whoever eats the noon loaf only holds it until it is gone.
- Everybody has the same walk and the same two runs, fitted to their body.
- Swords in the ring and village raids use the forged GLB mesh (and first-person ring hands are animated GLB arms), while non-sword weapons (cudgels, knives, hammers, bows, axes) remain box placeholders. (`FieldOfWar` soldiers remain on legacy `mpfb-123` until migrated separately.)
