## What a game has to change

- Update `<RustyEnginePackageVersion>` to `0.1.0-dev.cf7adc488fd7` and run `rusty install`.

## What looks, behaves or costs differently

- Crossroads' Ring first-person sword viewmodel (`FirstPersonHand`) now drives Engine's `FirstPersonArms` (`Lead`, `Ride`, `Fact`, `Reach`, `Mount`) and `Ue5FirstPersonRig.Twists` directly with zero steady-state GC allocations and clean recovery across snapshot eviction, `Empty`/`InBoxes` toggles, and scene switches, removing the interim `#13419` workaround.

## What is new

- Ring first-person clip authoring (`build-fp-ring.mjs`) now runs `studio motion validate` before baking, sets `"eyeAnchorM": [0, 0, 0]` in `fps-context.json`, enforces `grip-check --limit-mm 3`, and renders WYSIWYG `fp-view-68` GLB previews directly from `ring-arms.glb` + `ring-sword-clips.glb`.
