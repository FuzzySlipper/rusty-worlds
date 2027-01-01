## What a game has to change

Nothing.

## What looks, behaves or costs differently

- Crossroads' `FieldOfWar` scene now attaches Near and Mid soldier weapons (muskets with bayonets, officer sabres, artillery sponge-rammers, and regimental flags) directly to each soldier's `hand_r` joint via `HeldProp`, `PropGrip.FromHandFrame`, and Engine `MeshJointAttachment` bindings (with clean detachment and grounded weapon drops onto terrain on `SoldierAct.Fall` while fallen bodies lay flat in `Fall -> Lie`).
- Line infantry now drive their `Load -> Aim -> Fire/Recoil -> Load` volley drill through zero-allocation `MotionSequence` chains synced to volley timing, and the 40-man melee pocket cycles varied alternating `Ready` / `Thrust` / `Cut-Right` / `Cut-Above` / `Guard` combat combos (`CombatTiming.SelectCombo`) with priority `Flinch` and `Stagger` hit-reaction interrupts instead of looping a static `Ready` pose.
