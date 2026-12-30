## What a game has to change

- Nothing. `RustyWorlds.Holding` is opt-in and existing games continue unchanged until they adopt `HeldHands`.

## What looks, behaves or costs differently

- `HeldHands.Step` and `HeldHands.Sample` allocate 0 bytes per step and keep pose sampling strictly side-effect free.

## What is new

- `RustyWorlds.Holding` (`HeldHands`, `HeldItemSpec`, `HeldTimeline`) manages requested, shown and ready items across both hands on the real `Doing` and `Strikes` timeline, with lower/swap/raise/regrip transitions, support-hand tracking, resumable work delays and leftover-step accounting, `IsChanging` for waiting worlds, minimal save/restore with missing-item reporting, and pure `PhaseTiming`/`ArmClip`/sprite frame helpers (#13170).
- Crossroads scene `hands` (`crossroads/Holding/`) proves switching during wind-up, contact, mid-return, mid-draw re-selection, guard and held-ready spell switches, rifle + left-hand bolt support return, paused two-stage priming with one spend, partway saves, and hidden-view/zero-step/single-step invariance, with `HoldingView` as an optional read-only presentation adapter example.
