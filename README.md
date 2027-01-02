# Rusty Worlds

Rusty Worlds is a C# library of shared systems for first-person sandbox RPGs,
built on [Rusty Engine](https://github.com/FuzzySlipper/rusty-engine). It sits
between the Engine and games such as
[Rusty Dagger](https://github.com/FuzzySlipper/rusty-dagger) and
[Rusty Wandering](https://github.com/FuzzySlipper/rusty-wandering).

When a problem in a game isn't really about that game, it is fixed here, in a
small scene with quick tests, and then rolls down to every game that uses it.

**Crossroads** is the reference game. It lives in this repository as a separate
product that uses the same public API as the other games, so a system can be
seen, played and tested without loading any of them.

- [docs/design.md](docs/design.md): what belongs here, how a system is shaped,
  and how it reaches the games.
- [docs/actors.md](docs/actors.md): one kind of actor for both games, on trial in Crossroads.
- [docs/time.md](docs/time.md): one clock and one way to pass time, on trial in Crossroads.
- [docs/places.md](docs/places.md): everywhere you can be, and one way to get there, on trial in Crossroads.
- [docs/things.md](docs/things.md): things you can use, doors, searching, and whose a thing is, to be tried in Crossroads.
- [docs/playing-in-words.md](docs/playing-in-words.md): playing Crossroads by typing, with nothing drawn, for scripts and small models. `scripts/play.sh` runs it.
- [docs/agent-qa.md](docs/agent-qa.md): trainer-ready guide to the two-channel agent QA loop (player-blind observations and actions on Channel 1, runner-only ground truth, invariant oracles, and repro replay on Channel 2).
- [docs/developer-tools.md](docs/developer-tools.md): drawing what is hidden over the game and asking about anybody near or far, and later jumping about and time speeds, for whoever makes a game. Being tried in Crossroads.
- [docs/actions.md](docs/actions.md): keys, controllers, the hotbar and using what is in your pack, all from one list of actions. Being built for a trial in Crossroads.
- [docs/screens.md](docs/screens.md): what every screen does the same way, from moving round it to maps and books, and which keys work it, under each game's own look. Being built for a trial in Crossroads.
- [docs/land.md](docs/land.md): making land with rivers and lakes from a seed, a package of its own.
- [docs/fighting.md](docs/fighting.md): a blow from its warning to the wound, the same for everyone, near you and far away. A proposal.
- [docs/fighting-in-code.md](docs/fighting-in-code.md): where a game hooks into fighting, and what becomes of Dagger's own code for it. Part of the same proposal.
- [docs/holding.md](docs/holding.md): switching hands and held items on the real action timeline, with support hands, regrip, leftover step time and timeline helpers.
- [docs/casting.md](docs/casting.md): casting, blasts, places that burn for a while, and keeping a spell up.
- [docs/people.md](docs/people.md): where people are at an hour, what they do about what they know, how word travels, and what they feel and why. Being tried in Crossroads.
- [docs/bodies.md](docs/bodies.md): how a person's body, clothes and motions get from Asset Studio into a game, with Crossroads as the example.
- [docs/towns.md](docs/towns.md): what a town says about itself, whoever made it, and making up new towns from blocks. Agreed, and to be tried in Crossroads.
- [docs/noticing.md](docs/noticing.md): how anybody comes to notice something, and what they then know of it, near you and far away. What its trial needs is built.
- [docs/minds.md](docs/minds.md): how enemies choose what to do, lose heart and fight together, near you and without you. Agreed. The choice itself is built (`Chooser`), and the ring in Crossroads uses it. The rest isn't built yet.
- [docs/minds-in-code.md](docs/minds-in-code.md): what that builds on, what a save needs and which fixes must not be lost.
- [docs/battles.md](docs/battles.md): one battle between two small armies as the player lives it, what that asks for, and the early direction. Early trials come first.
- [docs/goods.md](docs/goods.md): trading, prices and money, stores that fill and empty, wearing things and wearing them out, and what is promised.
- [docs/quests.md](docs/quests.md): what somebody wants and you said you would see to, how it is asked, settled and let go again, and how a thing is followed until its end. Agreed. A matter that runs its course is built, and the rest isn't yet.
- [docs/quests-in-code.md](docs/quests-in-code.md): what that builds on, one of Dagger's scripts in the new form, by which ways a thing can leave the world today, and which fixes must not be lost.
- [docs/journeys.md](docs/journeys.md): a wagon that travels on whether or not anybody watches, on trial in Crossroads.
- [docs/travel.md](docs/travel.md): the player's own road trip alongside the clock, with the record and step-down placement contract, on trial in Crossroads.
- [docs/far-fights.md](docs/far-fights.md): a small fight that goes on without you, on trial in Crossroads, and what that shows for a game with distant battles.
- [docs/sites.md](docs/sites.md): a fire, a broken gate or a repair that goes on while you are away, and what you find when you come back. Agreed, and to be tried in Crossroads.
- [docs/weather.md](docs/weather.md): which weather comes when and where, seeing it coming, and what it does to everybody out in it.
- [docs/effects.md](docs/effects.md): how effects wear off, and what hours that pass do to a body, on trial in Crossroads.
- [docs/saving.md](docs/saving.md): when a game saves by itself, and in which slot, on trial in Crossroads.
- [docs/small-cubes.md](docs/small-cubes.md): the street of Crossroads in small cubes, how to compare them with plain boxes, and how to change a model.
- [planning/](planning/README.md): every feature of both games, and which are meant
  to move here.
- [AGENTS.md](AGENTS.md): how to work in this repository.

Tasks and progress are in Den project `rusty-worlds`. The design was worked out
on the crew board, in the
[planning thread](https://board.dragonden.stream/t/den-01MAK3360BPJ120PQ8RS38C5Z8).

## Run Crossroads

A Linux x64 machine needs:

- glibc 2.43 or later, which the published Engine is built for: Ubuntu 26.04
  has it, 24.04 doesn't
- Git, `curl` and `tar`
- the .NET 10 SDK
- Node.js 22 or later, with npm
- a Vulkan driver, to draw the room
- the ALSA library, which the Engine loads even for a silent game
  (`libasound2t64` on Ubuntu)

Nothing else, and no other checkout. TypeScript isn't on the list because the
first build gets it from npm, at the version `package-lock.json` pins.

```bash
curl -fsSL https://raw.githubusercontent.com/FuzzySlipper/rusty-engine/main/scripts/install-rusty.sh | bash
export PATH="$HOME/.local/bin:$PATH"
git clone https://github.com/FuzzySlipper/rusty-worlds
cd rusty-worlds/crossroads
rusty install
rusty dev --live-debug
```

Open the address it prints. `--live-debug` is what lets you
[play by typing](docs/playing-in-words.md), in the page or from a tool.
`rusty install` gets the Engine that Crossroads pins, and the first build
downloads the Worlds release it pins.

Crossroads is a set of small named scenes. The key left of the 1 opens the
[developer menu](docs/developer-tools.md#the-menu), where you start one with a
click. R starts the current one again. From a tool, `scene.list`,
`scene.start <name>` and `scene.reset` do the same. A test makes a `Stage` with
a scene's name.

Tab lets the view fly about without you, for looking a place over: the wheel
sets how fast, E has you stand under it, and Tab brings it back. From a tool,
`fly.over` looks at a spot from a height. It can also
[stay behind somebody](docs/developer-tools.md#following-somebody).

The street is drawn in [small cubes](docs/small-cubes.md). That page says how to
compare them with plain boxes, and how to change a model.

### As a page, drawn by the browser

```bash
rusty build --web .runtime/web-preview --live-debug
```

makes a folder that any static file host can serve, over `https` or from
`localhost`. The whole game runs in the browser and is drawn by the graphics
card of the machine it is on, so a busy machine that serves it does no harm. The
build needs the .NET workload `wasm-tools`, and takes minutes and many cores.
Asset Studio's tab Crossroads builds it and shows it, with a button for each
scene.

```bash
scripts/every-scene-starts.mjs http://localhost:8080/
```

starts every scene on it once and fails if one doesn't start. Do that after every
build of the page: it is a trimmed build, and what is missing in it no other check
sees. It takes about a minute on a graphics card, needs Playwright, and says how to
tell it where that is.

`scene.start` and `scene.reset`, which those buttons send, show the loading
screen there until the scene is drawn. Everywhere else they have the scene at
once, for whatever tool asks.

Every scene, the developer menu and the line to type in work there. A page has no
threads, though. So what is otherwise made in the background holds the game up for
a moment, which is most of all to be seen on the island.

### On Windows, in a window of its own

It needs Git, the .NET 10 SDK, Node.js 22 or later, and a graphics driver with
Vulkan. In PowerShell:

```powershell
irm https://raw.githubusercontent.com/FuzzySlipper/rusty-engine/main/scripts/install-rusty.ps1 | iex
git clone https://github.com/FuzzySlipper/rusty-worlds
cd rusty-worlds\crossroads
rusty install
rusty dev --live-debug --output window
```

The first start gets what the window needs, and takes a while longer.
`--output window` does the same on Linux.

The [fresh-machine](.github/workflows/fresh-machine.yml) workflow runs these
commands on a machine with only this list whenever Crossroads' pins or this page
change.

## Work on Worlds

`WorldsSource` points one build at a local checkout instead of the release:

```bash
cd crossroads && WorldsSource="$(git rev-parse --show-toplevel)" rusty dev --live-debug
```

Edits under `src/` then reach the running game as the game's own do. The value
is the full path of a checkout. It is never committed, and a check refuses it.

```bash
scripts/check.sh
```

runs everything GitHub runs on a push. There its five parts, `worlds`,
`crossroads`, `scenes`, `towns` and `playing`, run on five machines at once.
With one of these words it runs only that part. `scenes` and `playing` hold
Crossroads' tests in `Scenes` and `Playing` (many of which go through every
scene), `towns` holds the town and settlement folders, and `crossroads` runs
the rest along with delivery and staging. A new test is in one of the parts by
the folder it lies in, and `crossroads` fails if one is in none. For one case
at a time:

```bash
dotnet test tests/RustyWorlds.Tests --filter <name>
```

```bash
WorldsSource="$PWD" dotnet test tests/Crossroads.Tests --filter <name>
```

```bash
WorldsSource="$PWD" scripts/drawn.py
```

looks whether anything is drawn the wrong way round, which no other test sees. It
starts Crossroads, takes a few pictures of
[a scene made for it](crossroads/Checks/DrawnScene.cs), in perspective and
without it, and compares simple facts: what is near hides what is far, a shader
knows where the camera is, a picture isn't mirrored, and what glows stays bright
in the dark while what is only lit doesn't. Then it has each of them be wrong
once and says whether it noticed. It takes seconds once Crossroads is built,
needs Python 3, and draws in software, so it leaves the graphics card alone;
`--card` uses that. `--keep <folder>` leaves the pictures there. GitHub runs it
on every push as `drawn`, and nobody has to wait for it.

`scripts/pack.sh` makes a package under a name of its own and prints the
settings that make a game's build use it.

## Release

```bash
gh workflow run release.yml
```

checks `main`, packs it and publishes the next `v0.1.N-dev`. Its page says what a
game has to change, what looks, behaves or costs differently, and what is new.
That comes from `next-release/`: whoever lands something a game could notice
adds a file there, named after the task, with points under those three headings.
`scripts/release-notes.sh` shows the result.

Then copy the four lines from the release page, the land's with them, into
`crossroads/Directory.Build.props` and delete the files the release had, in one
commit:

```bash
git ls-tree -r --name-only v0.1.N-dev next-release/ | xargs git rm
```

A bad release is followed by a new one: its number is never
used again, and neither it nor its tag is deleted.

## Use it in a game

1. Copy [crossroads/RustyWorlds.props](crossroads/RustyWorlds.props) beside the
   game's `Directory.Build.props`. Put the three pins from a release page in
   that file, and import the copy below them.
2. Add the two reference lines at the top of `RustyWorlds.props` to each project
   that calls Worlds.
3. Ignore `worlds/` in the game's UI source folder in Git. Each UI build fills it
   with Worlds' TypeScript, which the game imports and compiles as its own.
   Before UI tests that run without a build, fill it with
   `dotnet msbuild <game project> -restore -t:CopyRustyWorldsUi`.

## Make land

`RustyWorlds.Land` is a package of its own: steps that make land with mountains,
rivers, lakes and a climate from a seed, and a recipe for small worlds that calls
them in order. It needs neither the Engine nor the rest of Worlds, and a game that
doesn't make land never sees it. Every release has it, under the same number.

1. Copy [crossroads/RustyWorlds.Land.props](crossroads/RustyWorlds.Land.props)
   beside the project's `Directory.Build.props`. Put `WorldsVersion` and
   `WorldsLandSha256` from a release page in that file, and import the copy below
   them. If the project uses `RustyWorlds` too, `RustyWorlds.props` comes first,
   and `WorldsVersion` is there already. To take newer land without moving the
   Engine and the rest, name its release in `WorldsLandVersion` as well.
2. Add the two reference lines at the top of `RustyWorlds.Land.props` to each
   project that makes land.

```csharp
LandFields fields = SmallWorld.Make(seed: 7, size: 8192);
LandMap map = SmallWorld.Map(fields, seed: 7);
Ground here = map.At(120, -340);
```

`LandFields` is what a game saves. `LandMap` answers for any point: how high it
is, its climate and rock, and the river or lake there. Neither reads or writes a
file. [docs/land.md](docs/land.md) goes through the steps and shows how to write a
recipe with a coast of your own.
