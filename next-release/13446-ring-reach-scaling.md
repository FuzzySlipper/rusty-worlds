## What a game has to change

Nothing.

## What looks, behaves or costs differently

- Crossroads' `Bodies` now exposes each loaded body's upright wrist reach (`Bodies.ReachOf(who)`) and arm-reach ratio against the `tall-man` reference frame (`Bodies.ReachScaleOf(who)`, exact `1.0` for `tall-man` and proportional for shorter frames such as `short-man`, `tall-woman`, and `short-woman`).
- Third-person Ring fighters (`FightingBody.Show` / `Away` and `RingLook.Holds.Of`) now scale swing hand targets by `Bodies.ReachScaleOf(who)` so shorter frames grip their weapons squarely in their closed fists through `Blow.Above` overhead apex, `Blow.FromRight`, `Blow.Thrust`, and `Guard` with zero floating hilt, while `tall-man` Ring fights and timings remain bit-for-bit unchanged and steady-state per-step allocations stay at zero bytes.
- Added the `ring.foe-pose` live-debug command to `RingDebugModule` so any motion-bank body/cast frame can be posed deterministically at third-person Ring combat states (`above-apex`, `from-right`, `thrust`, `guard`, `ready`) for visual inspection.
