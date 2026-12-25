## What a game has to change

- **The Engine moves from `0.1.0-dev.146df6dcb432` to `0.1.0-dev.8dc5093f666f`.** Its release pages in between have the details.
- **A game with explosions:** `BlastHit` begins with `Charge`, and `BlastCharge` ends with `Id`. `BlastSample.Peak`, `Direction` and
  the others like them are in `BlastSample.Front` now. (rusty-engine #12591)
- **A page that presses a button on Enter itself, in a Chromium window,** has to call `preventDefault`. The Engine does it now, and
  otherwise it happens twice. (rusty-engine #12620)
- **What stands under `#if DEBUG` is no longer in a release** made with `rusty build --release`, `--pack` or `--web`. The Engine's
  check that refuses a call made off the call lane is missing there too, so try a game with `rusty dev` first. (rusty-engine #12590)

## What looks, behaves or costs differently

- **Whoever gets into the end of a wall now comes out again, in most cases.** On cells of 0.5 m nobody gets stuck there any more.
  (rusty-engine #12650, #12479)
- **Known fault on cells of 0.8 m or more:** a few walkers still get stuck at a wall's end for good. In our scenes, with bodies of
  0.2 and 0.3 m, that was 10 of 1,968 walks at walls up to 0.4 m thick, where it was 456 in `0.1.17-dev`. At hollow walls 1 m
  thick it was 108 of 656, where it was 117. `0.1.16-dev` didn't have this fault in our scenes. (#12675)
- **Somebody small beside a shut door** is now always reached from the right side, and finds the way round it. Before, that could
  go wrong on cells of 0.8 m and more, since `0.1.12-dev`. (rusty-engine #12650, #12479)
- **A crowd keeps to its own side of a thin wall,** and passes narrow doors faster on a grid without diagonal steps.
  (rusty-engine #12652, #12687)
- **Shutting a door costs far less:** 0.08 ms for one door on 0.25 m cells, where it was 0.51, and 0.12 ms at an angle, where it
  was 1.27. Eight in one step take 0.5 to 1 ms there. On larger cells it is less. Measured among 100 walkers and 40 doors, on a
  machine that wasn't idle. (rusty-engine #12672)
- **Rain and snow before bright ground** are as bright again as before `0.1.17-dev`. (rusty-engine #12635)
- **Sound lags on a busy four-core Linux machine,** as before. The Engine this version is built for has no mend for it.
