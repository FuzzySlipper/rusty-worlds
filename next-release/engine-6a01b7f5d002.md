## What a game has to change

- **The Engine moves from `0.1.0-dev.71fcb709d50b` to `0.1.0-dev.6a01b7f5d002`.** No call of the Engine's or of Worlds' changes. What follows
  counts for a game that comes from `71fcb709d50b`; one from an older pair reads the notes of the releases in between as well. (#12907)
- **A game that tuned how loud a sound is behind houses, or who hears it there,** tries that again: near ways come out shorter than before. For
  places more than 16 m apart it allows for ways that are still too long, by about 1.5 m as a rule and by 13 m in one of a hundred.
  (rusty-engine #12898)

## What looks, behaves or costs differently

- **A sound behind houses is no longer much too quiet.** Between two points within 16 m of each other the way round is now within 0.4 m of the
  shortest in 99 of 100 cases among houses, and at most 1.6 m too long in the Engine's measurement. It was up to 24.5 m. A point's way is also the
  same whoever else is asked about in the call. (rusty-engine #12898)
- **After a door has moved in a street, sounds take the new way after 0.12 to 0.17 s,** where it took 0.84 s. `Truncated` is set for that long.
  (rusty-engine #12904)
- **Four hearers in one call still cost about 0.4 ms among houses, and at most about 1.1 ms.** Asking about fewer in a call costs less and gives
  the same answers. The Engine's `docs/recorded-audio.md` has a table. (rusty-engine #12898)
- **In the first few frames of a world with clouds, a new strength of the sky's light shows in the next frame,** without a new sky too.
  (rusty-engine #12900)
