# Rusty Worlds design

This is the shared design guide for Worlds. It describes intent and direction
rather than rigid rules, leaving room for judgment during implementation, and it
does not track progress: Den project `rusty-worlds` holds the tasks and their
state.

## What it is for

Generic problems used to be found and fixed inside a game. Two things went wrong:

- **The work sat beside the wrong tests.** Fixing how a crowd passes a door in
  Dagger meant working next to a suite that takes over half an hour, nearly all
  of it about Daggerfall.
- **The other game got a copy.** Copies change as soon as they land, so every
  later fix had to be carried across by hand.

Worlds moves that work to one place with a small scene and quick tests, and the
games depend on the result.

## Who owns what

| Layer | Owns | Example: a pack at a shut door |
| --- | --- | --- |
| Rusty Engine | Route search, grid derivation, link checks, rendering, input, inventory and stat storage, persistence | No route passes through solid collision |
| Rusty Worlds | Behaviour built on that | The pack waits, keeps apart, and goes through when the door opens |
| Game | Content, rules, tuning, world, saves, look | Which doors exist, who may open them, how fast a rat runs |

Games keep calling the Engine directly. Worlds avoids wrapping it: a second copy
of an Engine type is one more thing to change at every Engine move. When the
Engine lacks something, ask for it there; if a temporary workaround is needed in
the meantime, keep it narrow and linked to the Engine task so it can be removed
later.

## What belongs here

A system can live in Worlds when a planned project will use it. That is a
judgement, not a rule to be satisfied. Any one of these is reason enough:

- one game has it, and the other is going to;
- a later game of this kind will need it;
- it is easier to test outside either game.

Worlds takes the common core of it, not everything one game does with it. Both
games branch out from that core, and its faults are mended here once.

Where shared behaviour would contradict what a game intends, the game must be
able to change or replace it. So:

- a system takes its rules and tuning from the game, as typed inputs;
- a game can replace one part with its own class without copying the rest;
- what a thing means in one game stays in that game. Where games differ, each
  supplies its own rule or replaces the part that differs.

When code moves here from a game, that game switches to the Worlds version and
its old copy is deleted, unless it deliberately keeps its own behaviour.

## How a system is shaped

- **Plain C# owners with explicit inputs.** The game constructs a system, hands
  it what it needs and calls it from its own update. Worlds has no loop,
  scheduler, registry or session.
- **Small inputs.** A system asks for the few facts it uses, not for a whole
  actor, door or item class. That is what lets two games with different actor
  models share it.
- **State that can be read and restored.** Each game composes its own save.
  Worlds writes no files and has no save format.
- **Nothing allocated per actor per step.** Cost is measured with many actors
  when a system arrives and when it changes.

## Repository layout

| Path | Holds |
| --- | --- |
| `src/RustyWorlds` | The systems. May use the Engine's stats, inventory, entity and spatial services |
| `src/RustyWorlds.Presentation` | Anything that draws. Systems never reference it |
| `src/RustyWorlds.Land` | Steps that make land from a seed. Plain C# without the Engine, in a package of its own |
| `src/ui` | Shared TypeScript controls |
| `crossroads/` | The reference game and its content |
| `tests/` | Quick tests over the real Engine, without a window |

The systems, what draws them and the TypeScript ship in one package, so there is
one version to move. The land has its own package under the same number, because
a tool or a game may want it without the rest, and most games don't want it.

## Crossroads

Crossroads is a small playable place that shows every Worlds system at work. It
is a separate product on the public API, so whatever it can do, a game can do.

- **Scenes have names.** Each starts from a known state, can be reset, and runs
  either headless in a test or in a window to look at.
- **It grows only with the systems.** A scene arrives with the system that needs
  it. It has no story, no art programme and no content of its own beyond what a
  scene requires.
- **It overrides something in each system**, which proves that a game can.
- **First person** comes from `rusty-fptester`, the existing small reference for
  movement and held actions.

A failure found in a game is brought here by its facts: the collision, the
bodies and where they stand, their goals, the grids, and what changed in what
order. If it can't be shown without the game's own world, it probably belongs in
the game.

## The package and its versions

- **One package for games, `RustyWorlds`,** built against one exact Engine version.
  Every Engine move needs a new Worlds release, even if nothing in Worlds
  changed. A library built against another version can start and then fail with
  a missing method, so NU1608 is an error in every consumer.
- **Versions count upwards** (`0.1.7-dev`, `0.1.8-dev`). Commit hashes don't
  sort, and NuGet compares versions to decide what is a downgrade. The `-dev` is
  needed because every Engine version is a prerelease, and a plain version that
  depends on one fails to pack here (NU5104).
- **A number is used once,** even if that release was bad. NuGet keeps one copy
  of each version on a machine and never looks again, so changed contents under
  an old number are silently ignored. Local and check builds get names of their
  own, such as `0.1.8-local.<time>`.
- **Releases are files on GitHub,** each with its SHA-256 and the Engine version
  it was built for. They are public and need no login.
- **A game pins three lines** in `Directory.Build.props`: the Engine version,
  the Worlds version and the Worlds hash. If the package isn't in the machine's
  cache, the game's own restore downloads and checks it. There is no separate
  install step.
- **`RustyWorlds.Land` comes with every release,** with the same number and a hash
  of its own. It uses no Engine. `RustyWorlds` doesn't depend on it, so a game that
  makes no land has nothing to change for it. A game that isn't ready for a newer
  Engine can still take newer land: `WorldsLandVersion` names that release. That
  holds only as long as neither package depends on the other. A change that makes
  one need the other takes `WorldsLandVersion` away again.
- **The TypeScript travels in the package.** A build target copies it into an
  ignored folder in the game's UI source, and the game compiles it with its own
  code. Every way of building or testing the UI goes through that copy.

### Moving versions

Worlds runs ahead of the games.

- **Worlds and Crossroads go first,** with newer Engine versions as well as with
  features. They never wait for a game. Crossroads is where something is proven.
- **Each game catches up at its own pace:** before a big switch, or when it needs
  something newer. In between it keeps its pins. Going at the same time as the
  other game is cheaper, but neither waits for the other.
- **Every release says what a game has to change,** and what will look, behave
  or cost differently, so that catching up is a list to work through.
- **What the games need is tested here.** Their awkward cases are stand-in tests
  (`tests/RustyWorlds.Tests/*/StandIns`), and a new piece gets them before any
  game switches to it.
- **Catching up is checked in small:** a build, the game's named cases for what
  has changed, the recorded runs of the pieces it has switched, and one look at
  the running game. Its whole suite isn't part of it.
- **A game that is behind and needs a mend in Worlds** gets a release made from
  the one it is on, for the Engine it has. It holds the mend with its test and
  nothing else. The mend goes on `main` too. How such a release is numbered is
  settled when the first one is needed.
- **When a game needs a mend in the Engine,** the Worlds it is on is released again
  for exactly that Engine version, with nothing else in it. So a game never has to
  take new features to get a mend. While both games are on the same versions, they
  choose the new one together.
- **A game compares its recorded runs on one Worlds version** from the first run
  to the last.
- **What a game is pinned to stays available,** and so does what its tags are
  pinned to: `before-worlds` in both games needs Engine `98beca990677`. No
  Worlds release is ever deleted.

Running ahead has a price: until a real game uses a piece, its shape is partly a
guess. So at least one game is always switching to something while Worlds builds
the next.

**Crossroads grows with what Worlds has to prove, and stays as thin as that
allows.** It goes first, so a feature gets the scene it needs, a new one if the
others can't show it. What it shouldn't gather is upkeep for one project's
oddities:

- **Would the test still matter if the project that asked for it were gone?** If
  so, it belongs here. If not, it stays in that project.
- **A stand-in test says which game needs it,** and goes when none does.
- **A scene that proves nothing the others don't** is merged or removed.

Longer play, and how things feel together, belong in a game.

Engine versions are chosen, not followed: many are published each day. Worlds
takes one when it brings something that Worlds or a game needs.

### Working on Worlds and a game together

A game can be pointed at a local Worlds checkout with an explicit switch. Edits
then show up under `rusty dev` as the game's own do. The switch is never
committed: checks and reviews refuse a local path, and nothing looks for a
neighbouring checkout by itself. Building against a local Engine needs local
Worlds source as well, because the packaged one was built for another Engine.

## Checks

| Check | When | What |
| --- | --- | --- |
| The case at hand | While working | One named test or scene |
| Default check | Every push, on GitHub's machines | Build, all quick tests, UI tests, and a build of Crossroads from the package rather than the source. Under five minutes, no game data |
| Rendered check, `scripts/drawn.py` | Every push, not waited for | Simple facts about a few frames of Crossroads through `rusty dev`, because builds and logic tests can pass while something is drawn backwards |
| Roll-down | Each version move | Each game builds and runs its few named cases for the systems it uses |
| The game's full run | On that game's own schedule | Whatever the named cases missed |

Nobody waits for the last one. What it finds becomes a fix here or in the game,
depending on whose behaviour is wrong.

## The first systems

### Walking

One walker finds its way over a grid the Engine derived, waits at a shut door,
keeps its body out of other bodies, chases a target and takes its turn in melee.

- **What a walker is:** an id, where its feet are, which way it faces, its body
  size, and whether it is down. Nothing else is needed, so Dagger's actors,
  Wandering's creatures and Wandering's townspeople can all be walkers without
  sharing an actor class.
- **Worlds says where the next step goes; the game takes the step.** Dagger puts
  the walker there. Wandering's creatures are pushed there as physical bodies.
  Falling, sliding, throws and freeing a stuck body stay with whoever moves it.
- **Flyers and swimmers** use the same routes. The game supplies the height they
  keep and whether they may enter or leave water.
- **The game decides what a pursuer does;** Worlds carries it out: chase, retreat,
  circle, flee, or search where the target was last seen.
- **A step or a whole route.** Dagger asks for each step. Wandering plans a route
  and follows it. Both are offered.
- **One derived grid class.** The game gives it a grid id, a box, a body size and
  the point its walkers aim for. A game may keep several, one for each body size
  or space.
- **Several grids go in order of trust.** A walker's own grid comes first, and one
  that knows less of the walls after it. When the first that holds both the
  walker and its goal has no way between them, there is none: a coarser one
  can't overrule it. The others are for ground that the first doesn't hold.
- **One owner of a grid's blocked and costly cells.** Doors, deep water, fords
  and sealed doorways each contribute their part, and the owner publishes them
  together. The Engine replaces the whole set each time, so two writers would
  erase each other. Replacing them doesn't derive the grid again.
- **A shut door closes what a wall in its place would.** Worlds gives the Engine
  the box of its leaf, turned as its house is, and the Engine finds the ground it
  closes for the body the grid is for.
- **The game decides when to derive a grid again,** because only it knows when
  ground has loaded, changed or moved.
- **A walker in a bad place is not a failed route.** Off walkable ground it is
  given a point to stand or walk to, which the game can refuse. In a cell that
  has closed around it, the game says how it gets out.
- **Policies the game can replace:** what to do when no route exists (wait, or go
  as near as possible), whether bodies keep apart and which ones count, how many
  may attack at once, and how waiting ones stand.

Walking doesn't decide whether a blow lands, who is noticed, or what a
townsperson does with the day. Those are systems of their own.

### Feet and seats

Whoever walks was moved by something else already: a crowd, a route, the Engine's
physics. `Steps` says where their feet are for it, and never moves anybody.
`PlantedLegs` bends a body's legs to them through the Engine's own leg chains.
`Settled` takes somebody into a seat and out of it, `Repertoire` has what one does
by turns at an activity, and `Exchange` says which of two speaks.

The game keeps its bodies, its clips and the table of which clip is what. It says
who has which seat, who talks with whom, and what is saved.
[bodies.md](bodies.md) has the design and what a game does to take it.

### Containers

Items move between a pack and anything that holds items: a corpse, a chest, a
wagon, a sled, an outpost's store.

- **The Engine stores the items,** and one Engine edit moves them, so nothing is
  lost or copied half-way. Both sides must be in the same Engine inventory store.
- **The game can add to the same edit,** so taking payment or unequipping an item
  happens together with the move or not at all.
- **The game says how much fits.** Weight, slots and stack sizes are its rules.
- **The game says what happens when not everything fits:** refuse the whole move,
  as Dagger does, or move what fits and say how much, as Wandering does.
- **An item can cost more than one measure,** such as weight and count, and each
  container limits the one it cares about.
- **A move can span several stacks** on either side. The game can choose which
  slots fill or empty first, and gets the result back for its own message.
- **Unique items are optional.** A game whose items are all stacks needs no item
  identities.
- **Contents are read and restored as plain values.** Each game saves them its
  own way.

What is in a loot table and which items exist stay in the games. Rolling the
tables, and whose a thing is, are systems of their own.

### Shared controls

`range`, `cycler`, `stepper`, `scrollbar`, `select-list` and `tooltip`: the small
page controls that exist because the game window's page engine lacks them. Each
keeps to its own element, takes its labels and styling from the game, and works
with a controller.

### Timed effects

An effect has a source, a strength and time left, and undoes exactly what it did
when it ends, is replaced or is cancelled. The game chooses whether time is
counted in rounds or seconds. It also says what a second dose does, once for the
time and once for the strength: keep the longer or stronger, add, start again,
replace, or do nothing. An effect restored from a save carries on; it isn't
applied a second time. [effects.md](effects.md) has the design, on trial in
Crossroads, and what hours that pass do to a body.

### Actors

One kind of actor for the player, creatures, animals and people. [actors.md](actors.md)
has the design. Systems such as walking go on asking only for the facts they
use, so they work with or without it.

### Not decided

How characters improve. Dagger has its skills; Wandering's mix of growth through
use and winter breakthroughs is still being designed. Growth through use may turn
out to be shared.
