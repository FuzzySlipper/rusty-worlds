## What a game has to change

- Update `<RustyEnginePackageVersion>` to `0.1.0-dev.3dd7038263da` when adopting this release. If a game or test suite implements `IAnimationService` directly, add `ReadAssetExtras(RenderResource)`. No breaking changes in Worlds APIs (`MotionBankArm`, `MotionBankRigMap`, and `MotionBankFaceMorphs` remain backwards-compatible).

## What looks, behaves or costs differently

- Bumps Rusty Engine from `0.1.0-dev.8b14b121db16` to `0.1.0-dev.3dd7038263da`, bringing Engine `#13381` (`Ue5HumanoidRig`, `RigTwist`, `JointTwistKind.Counter`, `Ue5FirstPersonRig`, `WeaponMount`, and `IAnimationService.ReadAssetExtras`), `#13367` (fire cell reach), `#13372`, `#13373`, and `#13409`.
- `MotionBankRigMap` now sources its canonical `ue5-core-82` bone, limb, eye, face morph, and twist names directly from Engine's `Ue5HumanoidRig` instead of duplicating literals, while continuing to tolerate legacy `mpfb-123`, partial, and custom creature rigs cleanly.
- `MotionBankBodyLevel.SetPose` preserves `JointTwistKind.Counter` and `Share` when remapping twists across multi-part assemblies with zero steady-state allocations.

## What is new

- `MotionBankRigMap.Root`, `MotionBankRigMap.Twists`, and zero-allocation `MotionBankRigMap.CopyTwists(Span<JointTwist>)` expose all resolved `Ue5HumanoidRig.Twists` present on a mesh (all 16 twists — 8 `Counter` upper-arm/thigh twists and 8 `Follow` forearm/calf twists — on `ue5-core-82`).
- `MotionBankArm.UpperTwist01` and `MotionBankArm.UpperTwist02` expose optional upper-arm `JointTwistKind.Counter` twists alongside existing forearm `Twist01`/`Twist02`, and `MotionBankArm.CopyTwists` writes forearm twists first followed by any upper-arm counter-twists.
