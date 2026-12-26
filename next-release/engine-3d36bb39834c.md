## What a game has to change

- **The Engine moves from `0.1.0-dev.5c7fb338950d` to `0.1.0-dev.3d36bb39834c`.** No call of the Engine's or of Worlds' changes. What follows
  counts for a game that comes from `5c7fb338950d`; one from an older pair reads the notes of 0.1.52-dev and 0.1.55-dev as well. (#12893)

## What looks, behaves or costs differently

- **Sounds round corners get a little louder or quieter,** for `Audio.QueryArrival` and for what is played. The way through a doorway, a gateway or
  over a low wall is measured up to several metres shorter, so such a sound is louder. A sound behind a wall that stands across a chunk's edge may
  be quieter, where its way led through the wall. A loudness tuned to the old lengths may want another look. (rusty-engine #12885)
- **Asking how a sound arrives round a wall costs much less.** For a point within 16 m on open ground or through a gateway it is about 0.1 to 0.5 ms,
  where it was 8 to 29 ms. Among houses it can be about 3 ms. (rusty-engine #12885)
- **A click asks for the pointer once,** also when the page calls `focusGameplay()` for the same click. The options menu could open by itself before.
  (rusty-engine #12883)
- **An edited world costs the physics what changed,** and no longer a look at every chunk. (rusty-engine #12875)
- **On Windows** a repaint of the page no longer makes a new shared texture each time, which could stand the window still for up to 0.8 s. Closing a
  window with a Servo page no longer crashes the game. A closed window goes from the screen at once. (rusty-engine #12866, #12881, #12889)
- **The first start with this pair makes its shaders again** and can stand for up to a minute. That is not a hang.
