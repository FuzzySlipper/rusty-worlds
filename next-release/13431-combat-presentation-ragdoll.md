## What a game has to change

Nothing.

## What is new

- Added `MotionSequence`, `ClipStep`, `MotionFrame`, and `CombatTiming` in `RustyWorlds.Presentation` for zero-allocation third-person clip chaining, priority hit-reaction interrupts (`Flinch`, `Stagger -> Fall` with `HoldEnd`), 3-equal-thirds combat strike mapping (`BlowTimes` / `Attack` / `HandState`), and alternating combo clip selection.
- Added `HeldProp`, `PropGrip`, and `PropAttachment` in `RustyWorlds.Presentation` for zero-allocation joint-attached props and weapons via `MeshJointAttachment`, rig-agnostic anatomical grips from `MotionBankHandFrame`, `WeaponMount` / `MotionBankSocket` interop, multi-stance grip blending, and grounded weapon drops.
- Added `HumanoidRagdollRig`, `HumanoidRagdoll`, `HumanoidRagdollTuning`, and `RagdollRegion` in `RustyWorlds.Presentation` for canonical 11-bone `ue5-core-82` humanoid ragdolls on Rusty Engine's `IDynamicsService` with directional hit impulses, active drive/blend hooks, and zero-allocation pose readouts.
