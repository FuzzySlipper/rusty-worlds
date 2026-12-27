## What a game has to change

- **The Engine moves from `0.1.0-dev.71dfdee69b52` to `0.1.0-dev.41f9afdaea77`.** Don't take `0.1.0-dev.ebee68009a98` between them: its loader of voxel
  ground has faults. No call of Worlds' changes. What follows counts for a game that comes from `71dfdee69b52`; one from an older pair reads the notes
  of the releases in between as well. (#12971)
- **Code that names every member of a `CrowdGoal` by position** gets a new one at the end, `AtFullSpeed`: false for what it was. `CrowdGoal.Go` and
  the other ways to make a goal need nothing. (rusty-engine #12959)

## What looks, behaves or costs differently

- **A game's very first start on a PC no longer freezes the window** while the graphics driver compiles for the first picture. Until it is there the
  window shows the game's page over black, with a small turning ring in the bottom right corner. A page with an opaque loading screen covers the
  ring. The game's updates go on all the while, as they did. (rusty-engine #12942)
- **At such a first start, what needs traced rays comes later than the first picture:** reflections on water and glass by up to half a minute, and
  other traced light later than the setting that asks for it. (rusty-engine #12942)
- **On a page that Servo draws, a mouse button let go of in another window** no longer presses what came up under it. (rusty-engine #12924)
- **Voxel ground that comes in costs less.** A change of residency prepares its chunks on several threads. With traced light, what rays need of many new
  meshes is made over a few frames, the nearest first, so that a jump far away no longer pays for all of it in one. (rusty-engine #12952)
- **With traced light, two long halts at the first time are gone:** when the sun goes or comes, and when the anti-aliasing is changed.
  (rusty-engine #12952)

## What is new

- **A loader for voxel ground,** `VoxelStreamer`: it keeps the ground loaded round one or more places, and `GroundIsIn` answers whether everything near a
  point is there with its colliders. It is true over a pit as well, so a game still looks itself for ground to set somebody down on. A game that calls `ApplyResidency` itself has nothing to change. Worlds doesn't use it. (rusty-engine #12962)
- **Whoever goes for somebody in a crowd can get close enough to strike.** `CrowdGoal.Go` and `GoAndFace` take `whom`, the body they go there for,
  and neither go round it nor brake for it. With `atFullSpeed` they don't slow down over the last metre either. Goals without the two come out as
  before, to the last bit. Worlds uses no crowds yet. (rusty-engine #12959)
