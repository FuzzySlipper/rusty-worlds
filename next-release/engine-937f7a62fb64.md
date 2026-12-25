## What a game has to change

- **The Engine moves from `0.1.0-dev.8f59179b0910` to `0.1.0-dev.937f7a62fb64`.** That is all this release holds: nothing in Worlds has
  changed, so whatever looks or behaves differently comes from the Engine. Sixteen pairs lie in between, and most of their release pages say
  that nothing has to be changed. Those of `f8e31bceb3fb`, `588dab07f143`, `fe0e6b34b696`, `6b2b4fc6c319` and `faae46687f92` have details.
- **Never pin one of the six pairs before it:** `6b2b4fc6c319`, `ffad583bc82a`, `4d55233a6f5c`, `faae46687f92`, `b6a8b5371897` or
  `766ad96d1c29`. In them a game's blasts can stop for the rest of the session. (rusty-engine #12666)
- **Code that takes a `BlastHit` apart by position** names one value more at the end, `Before`. It is 0 unless the game makes its
  `BlastExposure` with `tells`, to hear of a front sooner. (rusty-engine #12666)
- **Ghost plates are gone from the Engine,** and nothing takes their place. A scene snapshot that holds one no longer opens.
  (rusty-engine #12709)
- **A test's stand-in for `IPresentationService`** loses the four methods for ghost plates, and one for `IGraphicsService` needs one more,
  `SetCubeRelief`. (rusty-engine #12709, #12707)
- **Code that makes a renderer settings record by position** gives one value more at the end: `SurfaceRelief` for
  `RendererSettingsRequest`, `OceanRefusal` for `RendererSettingsReadout`. (rusty-engine #12707, #12721)
- **A game that waits for a batch of `ReadResourcePreparation`:** none waits any more for a material that nothing draws yet. Wait for the
  batch of the call that makes something draw with it. (rusty-engine #12660)

## What looks, behaves or costs differently

- **A level's first start on a machine is much quicker,** as only what it draws with is compiled: 4.4 s where it took 14 on an RTX 3080, in
  the Engine's own measurement. Later starts are quicker as well. (rusty-engine #12660)
- **A lost graphics card is replaced, and the picture comes back.** Where none comes within 20 seconds the game ends and says why. That
  replaces what the notes of `0.1.20-dev` said about it. (rusty-engine #12697, #12712)
- **Water without a normal map or ripple texture looks calmer from afar,** and foam along a shore is a thin line, not a row of dots.
  (rusty-engine #12719)
- **Ground seen at a flat angle has no light grey pixels in it any more.** (rusty-engine #12720)
- **Interiors and walls under roofs may look a little different where bounced light is on,** mostly without dark patches.
  (rusty-engine #12695)
- **In a press nobody in the Engine's crowds gets into the end of a wall,** and through a doorway they keep off its sides, so a few less
  come through in a crush. On cells of 0.25 m everybody finds the way up a stair. (rusty-engine #12681, #12710)
- **A door that shuts costs the same however large the walking grid is:** about 0.15 ms, where it took 2.2 in a grid of 74,000 columns.
  (rusty-engine #12507)
- **An edit of a voxel place no longer waits for threads that got no turn** on a busy machine. (rusty-engine #12733)
- **A key that changes the set of keys, pressed in the very update in which a screen takes the keyboard,** now ends for
  `PlayerControls.OnEdge` too, so the set doesn't stay. (rusty-engine #12689)
- **Tab reaches all of the options menu in the desktop window.** (rusty-engine #12753)

## What is new

- **A game can read whether the device draws a sea:** `RendererSettingsReadout.OceanRefusal`. (rusty-engine #12721)
- **Walls of small cubes can show finer relief:** `Graphics.SetCubeRelief`. (rusty-engine #12707)
