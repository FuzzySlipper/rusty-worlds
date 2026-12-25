## What a game has to change

- **The Engine moves from `0.1.0-dev.937f7a62fb64` to `0.1.0-dev.84ed7c179fdd`.** Besides that this release only has the mend for low steps
  (#12755), so whatever else looks or behaves differently comes from the Engine. No code has to change for it unless one of these fits.
  The release pages of `156c30db75d0`, `60f860b22446` and `84ed7c179fdd` say that there are no notes. Their commits have some, and those are
  in here.
- **Never pin four of the pairs in between:** `156c30db75d0`, `60f860b22446` and `c3476ba5ba3d`, whose grids can lead walkers down ledges
  that are too high (rusty-engine #12770), and `f97211515e8a`, whose options menu can end a pause that isn't its own (rusty-engine #12768).
- **A page that calls `context.lifecycle.pause()` itself also has to end that pause itself,** even after the page was loaded again. The
  options menu used to end it and no longer does. A menu of a game's own calls `pauseForMenu()` instead, and `pausedForMenu()` tells the next
  page that it was open. (rusty-engine #12768)
- **A test that hands `addOptionsMenu` its own `context.lifecycle`** gives it two more functions, `pausedForMenu` and `pauseForMenu`. The
  menu calls the second in place of `pause`. (rusty-engine #12768)
- **A test that says a grid leads through no doorway with a low sill** now finds that it does, and has to be turned round. In Dagger that is
  expected of the one in `DaggerfallWildNavigationTests`. (rusty-engine #12770)
- **Whatever counts updates, and not steps or seconds, can run faster.** An update that took longer than a step is followed by the next
  within about a millisecond, where the host used to wait a whole step. (rusty-engine #12766)

## What looks, behaves or costs differently

- **Walking grids lead through doorways with a low sill under an ordinary lintel,** exactly where a body of that size can walk. A sill of
  5 cm under a lintel at 2.0 to 2.2 m used to stop them. (rusty-engine #12770)
- **Some ways are gone from walking grids:** over a thin sill of about 0.2 m or more, which stops a walking body, and down ledges that are
  higher than the grid's `MaximumDrop` but lower than about 0.6 m. A route that relied on one goes another way or isn't found. Make the sill
  lower or deeper, put a ramp there, or set `MaximumDrop` as high as walkers may drop. With a `MaximumDrop` of 0.2 m, stairs as steep as 45
  degrees are found in fewer places. (rusty-engine #12770)
- **Deriving a grid costs the same,** except over a rough floor of smooth voxels: 44 ms for a dungeon that took 37, in the Engine's own
  measurement. (rusty-engine #12770)
- **A game that was paused for its options menu shows that menu in every page that is opened,** also in a new tab, in another browser or on
  another device. It used to stand still with nothing on the page that said why. (rusty-engine #12768)
- **On a busy machine large crowds, many animated characters and blasts no longer hold the game up** or fall behind as they did. On a free
  machine nothing changes. A large charge can still keep the updates 20 to 100 ms apart for a moment, as before. (rusty-engine #12751,
  #12766, #12771)
- **A game with updates of 17 ms gets 58 of them a second,** where it got 30. (rusty-engine #12766)
- **What lies on the ground under water sleeps on** until the water's load on it changes a good deal. (rusty-engine #12541)
- **On Windows the page comes back too after the graphics card was lost,** and not only the world. (rusty-engine #12697)
