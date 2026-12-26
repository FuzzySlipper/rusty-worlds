## What a game has to change

- **The Engine moves from `0.1.0-dev.84ed7c179fdd` to `0.1.0-dev.03ed50e07f3a`.** It mends the 45-degree ramps that 0.1.32-dev and 0.1.33-dev
  warn of, so a game that waited on 0.1.31-dev can come here straight away. No code has to change for it. (rusty-engine #12794)
- **Derive walking grids again that were saved with a game's content.** They lack the ways below. (rusty-engine #12794)
- **Look for stairs and ramps that were meant to stop somebody.** Characters now climb some that they stopped at. Put something in the way
  where nobody is to pass. (rusty-engine #12794, #12798)

## What looks, behaves or costs differently

- **Walking grids lead up the foot of a ramp again,** and characters step onto such feet where some stopped them before: at an upright face
  under a slope, no higher than the step. That goes for a slab that is still falling too, once it isn't too steep to walk. (rusty-engine #12794)
- **Characters climb stairs whose steps are less deep than their own radius,** if they are no higher than the step and deeper than half that
  radius. Grids gain a few ways up such stairs. (rusty-engine #12798)
- **`MaximumDrop` is still kept strictly and measured from one cell to the next,** as since `84ed7c179fdd`. A stair that falls further than that
  within one cell is cut off on the way down. (rusty-engine #12770)
- **Blasts and crowds of loose pieces cost less on a busy machine,** mostly on Windows, and shadows cost less after a large blast. A charge that goes
  off just after a door has opened hurts as soon as a later one. (rusty-engine #12771, #12772, #12784, #12785)
- **Pieces that a current holds against something sleep on** while the current wavers, and pieces asleep in water cost less.
  (rusty-engine #12541)
- **One older fault stays:** a body pressed into a V-shaped groove, under a face too high to step on, can end in an `UnresolvedPenetration`
  error. (rusty-engine #12796)
