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
dotnet test tests/RustyWorlds.Tests/RustyWorlds.Tests.csproj --filter "FullyQualifiedName~OnFoot"
dotnet test tests/Crossroads.Tests/Crossroads.Tests.csproj -p:WorldsSource=$PWD --filter "FullyQualifiedName~PlayerTests|FullyQualifiedName~WalkingSceneTests"
```

To try walking, crouching and wall stops interactively in Crossroads:

```bash
scripts/play.sh here room
```
