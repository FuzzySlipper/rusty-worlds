## What a game has to change

- **The Engine moves from `0.1.0-dev.3d36bb39834c` to `0.1.0-dev.71fcb709d50b`.** No call of the Engine's or of Worlds' changes. What follows
  counts for a game that comes from `3d36bb39834c`; one from an older pair reads the notes of the releases in between as well. (#12902)
- **A game that asks `Audio.QueryArrival` and lets the answer decide something** asks again while `Truncated` is set. It is now also set for a
  moment after a door, an edited voxel or ground that streams in has changed the way of a sound. An answer without it is the one that the finished
  air gives, on any machine. `docs/recorded-audio.md` of the Engine says how far and for how many places that holds, so a game doesn't wait
  without an end. (rusty-engine #12899)

## What looks, behaves or costs differently

- **Asking who hears a sound among houses costs about half:** four hearers in one call about 0.35 ms, in one of ten 0.9 ms or more. (rusty-engine #12898)
- **When the sky and the strength of its light change in one update,** the ground no longer flashes in the old sky's light at the new strength. In
  the first few frames of a world with clouds, a new strength without a new sky can still show a few frames late. (rusty-engine #12900)
- **A host stops even if its listener can't be woken at once.** On Windows one that listens on 0.0.0.0 never did. (rusty-engine #12887)
