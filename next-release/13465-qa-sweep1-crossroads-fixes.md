## What a game has to change

- Nothing. All four fixes live inside Crossroads (`WagonScene`, `YardScene`, `YardFight`, `Stage`) without changing any `RustyWorlds` public API.

## What looks, behaves or costs differently

- Starting wagon road travel (`travel forward`/`back` or `route to-store`/`to-overlook`/`to-start`) now closes any open `Search` screen immediately so screen focus never overlaps the travelling hold; `Stage.Look` also closes an open `Search` screen when the player is held down.
- `Stage.Going` now refreshes its `WalkGrid` whenever a scene replaces its navigation grid (such as switching scenarios inside `YardScene`), preventing stale grid caches from causing stuck `go cart`/`go gate` walks.
- All `YardScene` toggle verbs (`yard-gate`, `scenario`, `away`, `prefer-front`, `tactical`, `yard-view`) now report clear player-facing outcome sentences via `CameOf` both when toggling and when the requested state is already active, eliminating `no-silent-refusals` QA oracle violations.
- `YardFight` now transitions the companion and surviving watch/raider winners out of `YardBout.Fights` to `YardBout.Free` once all hostile fighters have fallen, yielded, or fled.
