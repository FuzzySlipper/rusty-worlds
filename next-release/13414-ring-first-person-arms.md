## What looks, behaves or costs differently

- Crossroads' Ring now renders real `fp-view-68` first-person combat arms (`ring-arms.glb`), a mounted sword (`ring-sword.glb`), and 7 baked combat clips (`ring-sword-clips.glb`: idle, right-to-left slash, left-to-right slash, overhead cleave, guard ramp, guard recoil jolt, and turned-aside recovery) on `RenderLayer.Viewmodel` directly via Engine's `Ue5FirstPersonRig.Arms`, `FirstPersonArms`, and `WeaponMount`, while keeping box fallback for `InBoxes` and empty-handed fighting (`#13414`).
