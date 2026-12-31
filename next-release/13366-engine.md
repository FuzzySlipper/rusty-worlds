## What a game has to change

- Rusty Worlds is built on Engine `0.1.0-dev.8b14b121db16`, up from `97b47db69248`. This release works with that one only, and the build refuses any other: a game pins both together.
- A stand-in for `ISpatialService` that is written by hand needs one more method, `ReadCollisionNavigationChanges` (rusty-engine #13362).

## What looks, behaves or costs differently

- `engine.Fire.Step` no longer waits for the fire when a tenth of a second ends in the middle of a step (rusty-engine #13352). A game may step it by any length.
- A fire that is stepped comes out a little differently than before, mostly by tenths of a second, because the Engine now shares large ones out among several threads (rusty-engine #13356). Whoever compares fires with recorded ones to the last digit records them again. People, fights and saves in Crossroads' scenes come out as before.
- A burning piece that is cut loose no longer goes out for a moment (rusty-engine #13364).
