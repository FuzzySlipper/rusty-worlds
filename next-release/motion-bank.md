## What is new

- **Shared Motion Bank loader (`RustyWorlds.Motion.MotionBankManifest` and `RustyWorlds.Presentation.MotionBank`):** games can now load Asset Studio's compiled `bank.runtime.json` (`motion-bank-runtime/1`) directly instead of maintaining per-game clip tables, stride scanners, or hand-coded bone/socket bindings.
  - `MotionBankManifest` parses and validates frames, bodies, cast bindings, pre-measured strides, foot contacts, interrupt windows (`Stops`), prop sockets, stations, activities, and interactions (`ToGift()`).
  - `MotionBank` opens and caches shared per-frame `AnimationClipPack`s, near/far animated meshes, `PlantedLegs` refined with bank foot-contact timing, canonical `ue5-core-82` (and `mpfb-123`-compatible) joint/twist/face-morph maps, and zero-allocation prop finger overrides.
  - Existing game code does not need to change until a game migrates its bodies and clips onto a `bank.json` build.
