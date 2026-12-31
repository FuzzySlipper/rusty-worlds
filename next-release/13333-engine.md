## What a game has to change

- Rusty Worlds is built on Engine `0.1.0-dev.97b47db69248`, up from `b81924fe4b1e`. Take the same one or a newer one.
- `FireCreateRequest` has a fourth value, `Stepping`. Whoever makes one from the session alone, with `with` for the rest, changes nothing. Whoever names every value adds `FireStepping.Updates`, which burns as before.
- A stand-in for `IFireService` that is written by hand needs one more method, `Step`.
- **From the top of something higher than a step no way leads down any more.** Beside a barrel, a bed or a stair corner a grid has some cells fewer: those where the body stood with its foot on the edge (rusty-engine #13319). Whoever is put on a bed or a table stays there. A game that starts somebody there, or moves them out of a wall onto it, sets them on the floor beside it: `WalkGrid.StandIn` with `WalkGrid.Joined` finds the nearest floor a way leads from, once the grid is the new one. Crossroads' villages had one such place, where a burnt house stands again around somebody. A fixed point on such an edge is closed.

## What looks, behaves or costs differently

- A crowd that comes through a door stands about less and is with the player sooner. In 96 fights of six rats at a door, each fought on both Engines, they stood still for 21 % of the time instead of 25 %, and the longest stop was 1.7 s instead of 2.2 s. They pass each other as often and as far apart as before, and turn back as often. Most of it comes from the crowd no longer holding anybody off a wall that is gone (rusty-engine #13312).
- Whoever a door is shut on, or something solid is put down on, comes out of it over some steps, at twice their speed or 2 m/s, and not at once. Until then they stand in it (rusty-engine #13318).
- Something that burns is still listed as burning after an edit near it (rusty-engine #13325).
- A fight in a ring around the player, a skirmish in the open and a house fire go exactly as before.

## What is new

- A fire can go by the game's own steps instead of the Engine's updates: `FireStepping` in `FireCreateRequest`, and `Fire.Step` (rusty-engine #13324). Crossroads doesn't use it yet.
