# Moving on foot

The Engine moves the player's capsule and decides what fits, what is touched and whether there is room to stand up. Worlds does not wrap `ISpatialService.ProposeCharacterStep`: it decides only how fast to ask the Engine to move, which stance to ask for, and what single resolved stance and real movement came back from the Engine's receipt.

Each game keeps its own speeds, grip, jumping, fall damage, swimming, climbing and riding.

## Who owns what

| Layer | Owns |
| --- | --- |
| Rusty Engine | Capsule sweep, headroom check, slope limits, floor snapping, grounding, knockback decay, key switching preference (`PlayerControls.IsSwitched`) |
| Rusty Worlds (`RustyWorlds.Moving`) | Speed and surface-grip preparation, crouch/sprint hold vs switch state, blocked-stand handling, separating deliberate travel from shoves and moving supports, deliberate step counting |
| Game | Speeds (from tuning, character stats, load or active spells), surface grip underfoot, when to step aside (swimming, flying, riding, lying down), footsteps/noise/exertion rules |

## How a step works

A game owns one `OnFoot(MoveTuning, IMoveRules?)` per body and runs each step in three lines:

1. **Controls:** call `Crouch(down, fromHold)`, `ToggleCrouch(waitIfBlocked)`, `Sprint(on)`, `ToggleSprint()`, or `DropSprint()` as input arrives (a key, a controller button, a typed command or a script all take the same path).
2. **`Prepare`:** call `onFoot.Prepare(baselineConfig, motionBefore, wish, grip, seconds, shove, impulse, aside)`. Worlds returns a `MovePlan` with the Engine `CharacterControllerConfig` (ground speeds and surface grip applied), `CrouchRequested`, `ExternalVelocity` (clamped one-step shove), and `ExternalImpulse` (knockback).
3. **Engine step, then `Settle`:** call `engine.Spatial.ProposeCharacterStep(...)` directly with `plan.Config`, `plan.Wish`, `plan.CrouchRequested`, `plan.ExternalVelocity` and `plan.ExternalImpulse`, then pass the receipt to `onFoot.Settle(plan, motionBefore, receipt, seconds)`.

`MoveStep` hands back one authoritative `Stance`, `Body` (`BodySize`), `Feet`, `Eyes`, `StandBlocked`, `StanceChanged`, `StandWaits`, `Grounded`, `Wedged`, `Sprinting`, `Blocked`, `SteppedAside`, `Grip`, `DeliberateDisplacement`, `Travelled`, `Speed`, `PaceShare`, `ShovedDisplacement`, `Shoved`, `CarriedDisplacement`, `Carried`, `StepsEarned`, and the post-step `Motion`.

## Game inputs and defaults

### `MoveTuning`

| Input | Default | What it sets |
| --- | --- | --- |
| `WalkSpeed` | `4.5` m/s | Base walking speed |
| `SprintSpeed` | `null` | Running speed; `null` disables running altogether |
| `CrouchedSpeed` | `null` | Crouched walking speed; `null` walks at `WalkSpeed` |
| `CrouchedSprintSpeed` | `null` | Running speed while crouched; `null` means crouching stops a run |
| `BackwardShare` | `1` | Backward speed as a share of forward speed |
| `StrafeShare` | `1` | Sideways speed as a share of forward speed |
| `StandingEyeBelowTop` | `0.15` m | Eye offset below capsule top when standing |
| `CrouchedEyeBelowTop` | `0.15` m | Eye offset below capsule top when crouched |
| `StrideLength` | `0.9` m | Metres of grounded deliberate travel per footstep (`0` disables counting) |
| `KeepSprintWhenStopped` | `false` | Whether switched running survives coming to a stop |
| `SprintNeedsForward` | `false` | Whether running requires forward movement intent |

### Custom speeds (`IMoveRules`) and grip (`SurfaceGrip`)

- **`IMoveRules.Speeds(in MoveContext)`** replaces `MoveTuning.DefaultSpeeds` when speed depends on the character, load, casting or surface. `MoveSpeeds.Uniform`, `MoveSpeeds.Directional` and `MoveSpeeds.Scaled` are ready-made helpers.
- **`MoveContext.Stance`** is always the Engine's resolved stance before the step, so a body whose stand failed under a low roof never gets standing speed while still crouched.
- **`SurfaceGrip(Acceleration, Braking, Friction, Speed)`** scales the Engine's `CharacterGroundConfig` (defaults all `1`, `SurfaceGrip.Normal` leaves `CharacterGroundConfig` untouched). Optional `Kind` labels the surface (`"wet"`, `"ice"`, `"mud"`).

### Stance, running, pushes and stepping aside

- **Holding vs switching crouch:** `PlayerControls.IsSwitched` reports the player's menu choice while `FpsInputFrame.CrouchHeld` reports the physical key. `OnFoot` owns the live switch state because only it sees whether the Engine had room to stand:
  - Releasing a held crouch (`Crouch(false, fromHold: true)`) under a low roof sets `StandWaits = true`; the body stands automatically on the first step with headroom.
  - Switching crouch (`ToggleCrouch()`) under a low roof drops the refused stand by default (`docs/actions.md`) until the next press. Pass `waitIfBlocked: true` to wait for room instead; pressing again while waiting cancels it.
  - Waiting for headroom sets `AboutTo = false` after the blocked attempt so a waiting world does not spin forever under a low ceiling.
- **Switched running:** ends when the player stops (unless `KeepSprintWhenStopped`), crouches (unless `CrouchedSprintSpeed` is set), steps aside (swimming/flying/riding/lying), or calls `DropSprint()`, and does not resume by itself.
- **Saves (`OnFootState`):** `Read()` and `Restore(...)` save only `Stance` and `StandWaits`. Running is not saved, as with every key.
- **Pushes vs knockback vs deliberate travel:**
  - A one-step shove (`shove`, in metres, such as `Doing.Goes()`) is clamped safely, swept once through the Engine, and stripped from `Motion.ExternalVelocity` in `Settle` so it never feeds into the next step.
  - A knockback `impulse` (in m/s) stays in `Motion.ExternalVelocity` so the Engine decays it over subsequent steps.
  - `Travelled`, `Speed`, `PaceShare`, `StepsEarned` and `Sprinting` count only deliberate planar movement on the ground. Pushing into a solid wall, being shoved sideways, riding a moving platform or moving the scene origin (`MoveOrigin`) earn zero steps.
- **Stepping aside (`aside: true`):** while swimming, flying, riding or lying down, `OnFoot` steps aside, cancels switched running, resets `StrideProgress` and earns no steps, then resumes cleanly on land without a jump in speed or a half-step left over.

## How the games compare

- **Crossroads:** `PlayerBody` uses `OnFoot` directly with `SprintSpeed = null` and `SurfaceGrip.Normal`, preserving digit-for-digit parity with existing walks.
- **Dagger:** supplies character-driven walk/run/crouch speeds and encumbrance via `IMoveRules`, sets `CrouchedSprintSpeed` for crouched running, and uses switched crouch with default `waitIfBlocked: false`.
- **Wandering:** supplies held crouch (`fromHold: true`), `SprintSpeed`, and wet-rock / ice `SurfaceGrip` multipliers.
- **Chaos:** leaves `SprintSpeed = null`, slows walk speed during beam channelling via `IMoveRules`, and feeds `Doing.Goes()` as `shove` so combat pushes sweep once without coasting.

## Checks and trying it in Crossroads

Run the named unit and Crossroads proofs over the real Engine:

```bash
dotnet test tests/RustyWorlds.Tests/RustyWorlds.Tests.csproj --filter "FullyQualifiedName~OnFoot|FullyQualifiedName~InWater"
dotnet test tests/Crossroads.Tests/Crossroads.Tests.csproj -p:WorldsSource=$PWD --filter "FullyQualifiedName~PlayerTests|FullyQualifiedName~WalkingSceneTests|FullyQualifiedName~WaterSceneTests"
```

To try walking, crouching and wall stops interactively in Crossroads:

```bash
scripts/play.sh here room
```

## Wading, swimming, currents and air (`InWater` and `Airway`)

The Engine keeps owning swimming sweeps, buoyancy, water drag and immersion (`CharacterMovementRequest` with `CharacterMovementMode.Swimming`). Worlds connects the game's water facts, river currents and oxygen/drowning rules without wrapping `ProposeCharacterStep` or adding parallel timers.

### Two boundaries and a clean exit

- **Swimming boundary (calm rest level):** `InWater.Prepare` decides `Dry` vs. `Wading` vs. `Swimming` from calm `WaterFact.Surface - WaterFact.Bed > SwimTuning.WadeDepth` (`1.2` m default), ignoring ice (`OnIce`) and caves beneath rivers (`UnderBed`), so passing wave troughs never jitter someone off their feet. While swimming, `OnFoot` steps aside (`aside: true`) and earns zero footsteps.
- **Airway boundary (live surface with slack):** `InWater.Settle` checks mouth height (`feet.Y + body.Height - AirwayBelowTop`, default `0.22` m below capsule top) against `WaterFact.LiveSurface` (`WaveSurface ?? Surface`) with two-sided hysteresis (`AirwaySlack = 0.06` m): airways submerge below `surface - AirwaySlack` and clear again above `surface + AirwaySlack`, preventing air flicker at the surface. Crouching under shallow water can submerge airways even while wading.
- **Current ramp and single carry handoff:** moving water (`|Current| > StillWaterSpeed`) builds exposure (`CurrentGraceSeconds = 1` s at `CurrentGraceShare = 0.2`, then smoothstep over `CurrentRampSeconds = 2.5` s; drains at `CurrentRecoverRate = 2`× outside moving water; set grace and ramp to `0` for immediate wave carry as on Crossroads' island). Current is applied once as `ExternalVelocity`, and `StrokeInCurrent` (or `ISwimRules.StrokeInCurrent`) scales the swimmer's stroke as current takes hold. Stepping onto a bank transfers the last water carry once into `ControlledVelocity` and clears `ExternalVelocity`. Dry steps take a zero-allocation fast path that leaves `CharacterMotion` untouched.

### Air and drowning over `RustyWorlds.Living`

`Airway` wires `SwimStep.AirwaysSubmerged` into existing `Bodies`, `Condition`, `GaugeKind`, `GaugeMark`, `Harm` and `Clock` paths:

| Input (`AirRules`) | Default | What it sets |
| --- | --- | --- |
| `Air` / `Depleted` | required | The game's oxygen `GaugeKind` and zero mark (never assumed to be named `"breath"`, which Chaos uses for exertion) |
| `DrainRate` / `RecoverRate` | `1` / `4` per clock unit | Air lost while submerged (`0` = unlimited) and regained above water |
| `InstantRefill` | `false` | `true` refills immediately on surfacing (Dagger style); `false` recovers at `RecoverRate` (Wandering style) |
| `NeedsAir` | `null` (always `true`) | Return `false` for ghosts, amphibious species or water-breathing spells (ending underwater starts from full air) |
| `Consequence` / `ConsequenceOf` | `AirConsequence.None` | `None`, `Gradual(EffectKind)` (periodic drowning effect ended with `Ending.CauseGone` on surfacing), or `Immediate(cause)` (`Blow.Everything` through `Harm` so protected actors go `Down` and live) |
| `MayAdvanceUnseen` | refuses while submerged | Refuses unseen fast-forward with `"You can't pass time while under water."` unless the game permits it |

- **Real boundary & save invariance:** `WaterSaveState` and `AirwayState` preserve current exposure and submerged state across pause, save/reload and pending colliders; because all draining, recovery and drowning harm run on `Bodies` and `Clock`, saving before depletion and advancing in one long stretch matches short steps for remaining air, harm times and fate without firing a second pulse.
- **`AirRead.Showing`:** `true` only while air is draining or recovering, so the HUD stays quiet when dry and full.

### Trying it in Crossroads

Start the `water` scene (`scripts/play.sh here water` or the Crossroads browser page): walk down the terraced bank (`WASD`) to wade and swim, compare the still west pool against the flowing east channel, hold `C` to dive under the stone arch and `Space` to rise, let the 15-second air gauge run out, and switch between gradual, immediate and no drowning harm (plus Protected and Water Breathing) on the developer menu's **Water & air** page.

## Wall climbing (`ClimbHolds`, `IClimbHoldQuery`, `RayClimbHoldQuery` and `Climbing`)

The Engine keeps owning rail attachment and capsule sweeps (`CharacterMovementRequest.Climb` / `CharacterMovementMode.Climbing`). Worlds provides the geometry-agnostic vertical profile check, ray-backed hold query, and climb state machine without wrapping `ProposeCharacterStep` or assuming voxels, blocks, or game-specific skill curves.

- **Profile analysis (`ClimbHolds`):** `ClimbHolds.Read(ReadOnlySpan<ClimbSample>, in ClimbHoldTuning)` evaluates ordered face samples with zero allocations for steepness (`SteepestHoldUp`), downward-normal and box-collider overhang lean (`OverhangDown`, `OverhangLeanPerMetre` over `LeanOverMetres`), loose-surface stops (`Grip <= 0`), ledge/slope top-outs, and poorest hold grip along the run.
- **Hold-query seam (`IClimbHoldQuery` & `RayClimbHoldQuery`):** `RayClimbHoldQuery` casts rays through Engine `ISpatialService.CastRay` into a `stackalloc` `ClimbSample` buffer and classifies surface grip via a game-supplied `IClimbSurfaceGrip` or `Func<SpatialHit, float>`. Games with specialised fast paths (such as Wandering's overworld integer grid) can implement `IClimbHoldQuery` directly.
- **Climbing state machine (`Climbing`, `ClimbTuning`, `IClimbRules`, `ClimbStamina`, `ClimbSaveState`):**
  1. Call `RequestClimb()` (deliberate toggle: opens the take-hold window when detached, or lets go when attached) or `Release()`.
  2. Call `climbing.Prepare(feet, body, forward, verticalIntent, seconds, motionBefore, jumpPressed, aside)` -> `ClimbPlan`, pass `aside: climbPlan.Climbing` to `OnFoot.Prepare`, and hand `climbPlan.Movement` directly to `engine.Spatial.ProposeCharacterStep`. Walking steps (`ClimbGrip.None`) take a zero-raycast, zero-allocation fast path.
  3. Pass the Engine's receipt to `climbing.Settle(climbPlan, receipt, verticalIntent, seconds)` -> `ClimbStep` (`Attached`, `Grabbed`, `Released`, `Exertion`, `Grip`, `Stop`, `TopsOut`, `ClimbedMetres`, `VerticalDelta`).
  4. Optional `ClimbStamina` handles grip-scaled climbing/hanging drain, ground-only recovery, and take-hold reserve; games with shared stamina or `Bodies` gauges leave `stamina` null and consume `ClimbStep.Exertion` / `Grip` directly, while `IClimbRules` overrides eligibility, speed, effective grip, and drain scaling. `Read()`/`Restore(ClimbSaveState)` resume mid-wall climbs across save/reload without dropping the climber.

```bash
dotnet test tests/RustyWorlds.Tests/RustyWorlds.Tests.csproj --filter "FullyQualifiedName~Climbing"
```

## First-person view (`FirstPersonView`)

The Engine owns the camera handle, interpolation, field-of-view/sensitivity/inversion/camera-motion options (`FpsInput` and `IPlayerOptionsService`) and rendering. Worlds does not wrap `Camera` or `ICameraViewService`: `FirstPersonView` computes one authoritative `Gaze` and builds the `CameraDescriptor` and `CameraSampleRequest` a game passes directly to `engine.CameraView.UpdateCameraSample`.

### Core guarantees

- **One gaze for everything that aims:** `EyesFromFeet` / `EyesFromCentre` and `GazeAt` derive the eyes from the resolved stance (`OnFoot`), stairs, swimming/diving (`InWater`) and penetration recovery (`BodyRecovery`). Pointing, use prompts, strikes, shots, spells, throwing and held-object carrying all read `Gaze` — never the drawn camera pose.
- **Bounded visual motion that keeps the crosshair honest:** purely visual motion (`ViewOffset`: eye-local metres plus pitch/yaw/roll degrees) is scaled by Engine `FpsInput.CameraMotion` (`0` = steady eyes, bit-for-bit identical to `Gaze`), bounded by `ViewTuning.MaxVisualOffsetMetres` (`0.05` m default), `MaxVisualAngleDegrees` (`0.25°` radial default, so the centre crosshair stays on a 0.30 m target at arm's length and at 30 m) and `MaxVisualRollDegrees` (`3°` default), and shrunk automatically against solid walls/low ceilings (`ViewClearance.Barriers`, `Reaching.Look` with `VisualClearanceMargin = 0.08` m) and the water surface (`ViewClearance.WaterSurfaceY`) so visual motion never clips the eye into geometry or across the water surface.
- **Host-time look vs. world-time show:** `ApplyLook` runs on host time via `FpsInput.IntegrateLook` (respecting Engine sensitivity and inversion even on a zero-step redraw in a held/paused world, and applying `ViewTuning.AimTurnScale` while zoomed). `Advance(worldSeconds)` runs on world time only, and `Sample(..., worldHeld: true)` holds the visual offset still so a waiting world never sways while you look around.
- **Separate world and held-item lenses (`ViewLens` and `ViewFraming`):** `Lens(FpsInput)` resolves `WorldFovDegrees` (from Engine `FpsInput.FieldOfView(WorldFovDegrees)` plus tangent-space `AimWorldScale` narrowing) separately from `HandFovDegrees` (`CameraDescriptor.ViewmodelFovYDegrees`: `0` follows world, fixed degrees such as Chaos's `55.1°` against `75°` world default, or aimed transition via `AimHandFovDegrees`). `ViewFraming` gives pure frustum half-extents at hand depth while hand placement stays in the game.
- **Explicit discontinuity cuts (`Cut()`):** `Sample` emits `Cut = 1` only when explicitly told (`Place`, `MoveOrigin`, penetration recovery, `Cut()`) or when entering/leaving `FlyingView` (one path back to the ground, preserving facing). Stairs, crouching, swimming/diving, shoves and fast falls never trigger a cut.

### Game inputs and defaults (`ViewTuning`)

| Input | Default | What it sets |
| --- | --- | --- |
| `StandingEyeBelowTop` / `CrouchedEyeBelowTop` | `0.15` m | Eye offset below capsule top for each resolved stance |
| `WorldFovDegrees` | `75°` | Default world vertical FOV when the player hasn't changed the Engine option |
| `HandFovDegrees` | `0°` | Fixed held-item vertical FOV (`0` follows world; Chaos uses `55.1°`) |
| `NearPlane` / `FarPlane` | `0.05` / `120` m | Perspective clip planes (overridable per place via `FarPlaneOverride`) |
| `SampleDelaySeconds` | `1/60` s | Presentation delay for ground `CameraInterpolation.Position` samples |
| `MaxVisualOffsetMetres` | `0.05` m | Maximum purely visual eye displacement (`0` for strictly steady eyes) |
| `MaxVisualAngleDegrees` | `0.25°` | Maximum radial purely visual pitch/yaw deflection (`0` keeps gaze direction exact) |
| `MaxVisualRollDegrees` | `3°` | Maximum purely visual roll around the sight axis |
| `VisualClearanceMargin` | `0.08` m | Minimum clearance kept from walls, low ceilings and water surface |
| `AimWorldScale` | `1` | Tangent half-width world zoom scale at full aim (`< 1` narrows like Wandering) |
| `AimHandFovDegrees` | `0°` | Held-item FOV at full aim (`0` keeps `HandFovDegrees` or unzoomed world FOV) |
| `AimTransitionSeconds` | `0.15` s | World-time aim zoom transition duration (`0` snaps immediately) |
| `AimTurnScale` | `1` | Look turning speed multiplier at full aim |

### Checks and trying it in Crossroads

```bash
dotnet test tests/RustyWorlds.Tests/RustyWorlds.Tests.csproj --filter "FullyQualifiedName~FirstPersonViewTests"
dotnet test tests/Crossroads.Tests/Crossroads.Tests.csproj -p:WorldsSource=$PWD --filter "FullyQualifiedName~PlayerViewTests|FullyQualifiedName~PlayerTests|FullyQualifiedName~PlayerRecoveryTests"
```

In Crossroads (`hands` and `field`): open **Developer -> View & lenses** to compare the `75°` / `55.1°` Chaos lens pair across narrow (`55°`) and wide (`100°`) world lenses and toggle the play-time visual eye-motion demo on/off against Engine **Options -> Camera motion**; in `field`, use **Developer -> Open-ground travel -> Map view (camera cut)** (or `fly.over` / `fly.back`) to cut between the valley map view and the ground while preserving facing.

Matched captures from the same standing gaze in `hands` (`75°` world lens, fixed `55.1°` Chaos hand lens, aimed at the 5 m far post — purely visual eye motion OFF vs ON, crosshair stays on target while the horizon rolls and sways):

| Visual eye motion OFF (`view.motion-demo off`) | Visual eye motion ON (`view.motion-demo on`) |
| --- | --- |
| ![Crossroads hands with visual eye motion off](moving-motion-off.png) | ![Crossroads hands with visual eye motion on](moving-motion-on.png) |
