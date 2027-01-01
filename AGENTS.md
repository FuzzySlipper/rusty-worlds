# Rusty Worlds

Rusty Worlds is the shared C# layer between Rusty Engine and first-person
sandbox RPGs. Work that isn't about one game is done here, against a small
reference game called Crossroads, and then rolls down to the games. It must not
become a third game, a wrapper around the Engine, or a place where one game's
content collects.

Den guidance: run `den-tool den get_agent_guidance --project-id _global` and
read `_global/den-operating-contract` before task work. Den project
`rusty-worlds` holds tasks, status and evidence for both Worlds and Crossroads.
Nothing in this repository says where work stands.

Read [docs/design.md](docs/design.md) before adding or changing a system. Design
docs capture shared intent and starting direction, not rigid dictates: use
judgment during implementation and update the docs when real play or testing
shows a better way.

> The Engine guarantees. Worlds behaves. The game decides.

## Boundaries

- **Engine:** route search, grid derivation, link checks, rendering, input,
  inventory and stat storage, persistence. Call it directly. Don't wrap an
  Engine type in a Worlds one. When the Engine lacks something, file a task in
  Den project `rusty-engine` and post it on the Engine's Task requests thread;
  if a small temporary workaround is needed to keep moving, keep it isolated and
  tied to that Engine task so it can be removed once the Engine lands it.
- **Worlds:** behaviour built on top of that, which a planned project will use.
- **A game:** its content, rules, tuning, world, saves and look. Worlds never
  names a game or reads its data. What a thing means in one game stays there.
- Every system takes its rules and tuning from the game, and the game can
  replace one part of it without copying the rest.
- Crossroads uses the same public API as the games. If it needs something
  internal, the API is wrong.

## Moving code in from a game

- Bring the tests along, and rewrite the ones that load a game's data so they
  run in a plain Crossroads scene.
- The move is finished when the game calls the Worlds version and its old copy
  is gone, unless that game deliberately keeps its own behaviour. Say which in
  the task.
- Don't give a game's feature a neutral name to get it in here.

## The feature list

`planning/features` lists every feature of both games and what is meant to move
here. Asset Studio shows it on this project's Features page;
[planning/README.md](planning/README.md) explains the fields.

- Read a feature's record before moving it, and correct what you find wrong.
- When a release first contains it, set `worlds.release`. When a game switches
  over and its old copy is gone, set that game's `usesWorlds`.
- Progress stays in Den. The page reads it from there.

## Checks

- The default check stays under five minutes and needs no game data, GPU or
  window. If a change would break that, change the test.
- A Crossroads test that goes through every scene belongs in
  `tests/Crossroads.Tests/Playing`, which GitHub runs on a machine of its own.
- For behaviour that depends on the Engine, test against the real Engine with
  `EngineTestHost`. A fake is for a service whose answer the test must choose.
- Run the case you are working on first, by name. Don't run a game's whole
  suite to prove a Worlds change: the roll-down runs that game's named cases,
  and the game's own scheduled run covers the rest.
- den-agents is shared and often full. Keep local runs small and let the hosted
  check run the rest.

## Working with the games

- Use the explicit local-source switch to work on Worlds and a game together.
  Never commit a local path, and never find a neighbouring checkout
  automatically.
- Before touching a game's files, check what is in flight there and agree it
  with that game's lead seat.
- Worlds and Crossroads take newer Engine versions first and never wait for a
  game. Each game catches up at its own pace, at a time agreed with its lead
  seat. `docs/design.md` has the rules under "Moving versions".
- Crossroads grows with what Worlds has to prove, and not with one project's
  oddities. `docs/design.md` says how to tell them apart.
- Write what a game has to change into the release's notes while you make the
  change: a file in `next-release/`, as the README says under "Release".

## Code

- Ordinary readable C#: explicit composition, direct typed calls, one clear
  owner for each piece of state. No framework, service locator, reflection
  discovery or generic event bus.
- Code that runs every step doesn't allocate per actor. Measure it in a scene
  with many actors when it moves here and when it changes.
- One owner publishes each navigation grid's blocked cells, because the Engine
  replaces all of them at once.
- Mismatched package versions (NU1608) are a build error everywhere.
- Never pack different contents under a version that already exists. NuGet would
  go on using the old copy without a word. Local builds get their own names.
- No special license handling or provenance paperwork is needed at this stage of
  development. The repository is public for convenient cross-machine testing,
  not public distribution.
- Use "Patch" for the person who owns this project, never "the user" or "the
  owner". "User" means someone using the software.
