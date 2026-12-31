## What a game has to change

- Rusty Worlds is built on Engine `0.1.0-dev.8b14b121db16`, up from `97b47db69248`. This release works with that one only, and the build refuses any other: a game pins both together.
- A stand-in for `ISpatialService` that is written by hand needs one more method, `ReadCollisionNavigationChanges` (rusty-engine #13362).
