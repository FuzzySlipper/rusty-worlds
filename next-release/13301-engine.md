## What a game has to change

- Rusty Worlds is built on Engine `0.1.0-dev.b81924fe4b1e`, up from `886c6481395c`. Take the same one or a newer one.
- A stand-in for `IVoxelBodiesService` that is written by hand needs one more method, `ReadCell`. The Engine's own `VoxelUpkeep.Strike` calls it, where it called `ReadCells` before, so a stand-in under it has to answer it.
- `AnimationMorphWeightsRequest` has a third value, which says how much of each weight counts beside what the clips give. Whoever makes one with two values changes nothing. Whoever takes one apart, or looks at one in a stand-in, has one more (rusty-engine #13223).

## What looks, behaves or costs differently

- A clip that moves morph targets now does so. Before, its weights were left out. A target that the game weighs itself takes the game's weight, as before (rusty-engine #13223).
- Whoever steps on finely broken ground, such as a crater in cubes of 12.5 cm, no longer stops the game. On `886c6481395c`, and so with 0.1.124-dev and 0.1.125-dev, a character's step there could throw `UnsupportedBackendQuery`: wherever the solid cubes of one chunk can't be merged into 512 boxes or fewer (rusty-engine #13269).
- In a desktop window, a pack, a chest or a map that frees the cursor stays open. On `886c6481395c` the page was told that another game had started each time the cursor was freed or caught, so Crossroads' open chest vanished and came back by itself, and its pack didn't open. The page now hears null only when another game runs, or the same one from its start (rusty-engine #13303).
- The ring fights, the skirmishes and fights at a door go exactly as they did, and Crossroads' street and its falling wall look and cost the same. The Engine's gains are for cubes of three or four centimetres, for places with very many of them, and for settings that Crossroads leaves off: a game with such cubes should measure its own.

## What is new

- Tests that switch the timing on can run beside any others, also when those call the Engine just then: the limit that 0.1.125-dev still named is gone. Only a test that looks at `EngineCalls.Listener` itself has to be alone (#13301, rusty-engine #13293).
- `VoxelUpkeepRules.ScaledForVoxelSize` gives the rules for loose pieces by their size in cubic metres, for small cubes, and `VoxelBodies.ReadCell` reads one cube without copying all of them.
