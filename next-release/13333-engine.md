## What a game has to change

- Rusty Worlds is built on Engine `0.1.0-dev.97b47db69248`, up from `b81924fe4b1e`. Take the same one or a newer one.
- `FireCreateRequest` has a fourth value, `Stepping`. Whoever makes one from the session alone, with `with` for the rest, changes nothing. Whoever names every value adds `FireStepping.Updates`, which burns as before.
- A stand-in for `IFireService` that is written by hand needs one more method, `Step`.
- **Nobody can be started, or sent, on the rim of something higher than a step any more.** Beside a barrel, a wall or a stair corner a grid has some cells fewer: those where the body stood with its foot on the edge, and which mostly couldn't be reached anyway. If a game keeps such places as fixed points, it finds them closed (rusty-engine #13319).
