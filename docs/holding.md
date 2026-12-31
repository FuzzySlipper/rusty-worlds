# Holding items and switching hands

`RustyWorlds.Holding` owns the transition between what a player has requested, what is shown in their hands, and what is ready to use on the real [`Doing`](fighting-in-code.md#one-state-and-the-animation-after-it) and `Strikes` timeline.

The game owns item identities, models, grips, authored clips or procedural motion, ammunition, spell rules and staged work. Worlds owns the lower, swap, raise, regrip, support-hand and leftover-step math, and never starts, cancels or pays for a deed.

## Quick start

```csharp
HeldHands hands = new(SpecOf);
hands.Equip(Hands.Right, "blade");

// In a waiting world, keep PlayTime running until a swap or regrip finishes.
play.Takes("changing hands", () => hands.IsChanging, canAct: true);

// Each step: step HeldHands BEFORE Strikes.Step so active Doing phases bound
// lowering and work availability identically in short and long steps.
HeldStep step = hands.Step(seconds, doing);
if (step.Right.WorkAvailable > 0) AdvanceReload(step.Right.WorkAvailable);
strikes.Step(seconds);

// Rendering is read-only and optional: safe to skip when hidden or call repeatedly at dt = 0.
HeldSample right = hands.Sample(Hands.Right, doing);
ArmClipFrame? clip = HeldTimeline.ClipAt(doing, Hands.Right, slashClip);
```

## Game inputs and defaults

Every item (and `null` for an empty hand) has a `HeldItemSpec` supplied by `Func<string?, HeldItemSpec>`:

| Field | Default | Meaning |
| --- | --- | --- |
| `Occupies` | `Hands.None` (the hand it sits in) | Which hand(s) carry the item. `Hands.Both` means carrying it requires both hands and yields the off hand; `Hands.Right` with `UsesSupport = true` carries in the right hand while leaving the left hand free to act between deeds. |
| `UsesSupport` | `false` | Whether the left hand rests on a right-hand item as a support hand while otherwise free. |
| `LowerSeconds` | `0.14` | Seconds to lower the item out of view before swapping or stowing (`0.08` on `HeldItemSpec.Empty`). |
| `RaiseSeconds` | `0.22` | Seconds to raise the item into view after swapping or drawing (`0.10` on `HeldItemSpec.Empty`). |
| `RegripSeconds` | `0.14` | Default seconds for `ChangeGrip` or resumed-work regrip (`0` on `HeldItemSpec.Empty`). |
| `SwitchWhen` | `SwitchWhen.AfterContact` | `AfterContact` keeps the item up through wind-up, commitment and contact/release and allows lowering during recovery; `AfterRecovery` waits until `Free`; `BeforeCommit` allows lowering during un-committed `Warning`. |

Optional `HeldHands.HoldOverride` (`Func<Hands, HandState, HeldItemSpec, float?>`) overrides how many seconds a hand waits before lowering for any game-specific interruption rule.

## Carrying, doing and the support hand

Carrying (`HeldItemSpec.Occupies`) and acting (`Attack.Hands`) are separate:

- A **rifle** carried in `Hands.Right` with `UsesSupport = true` does not yield the left hand. A left-hand bolt casts freely before, during recovery of, and after rifle shots. While the left hand casts, `HeldSample.Support` reports `Away`; during the left hand's `Doing` recovery it reports `Returning` with `SupportShare` following `Doing.Of(Hands.Left).Over`, so the hand returns with no extra wait.
- A **two-handed carry** (`Occupies = Hands.Both`, such as a heavy staff) waits for a blocking deed or held-ready spell in the left hand to finish, lowers any off-hand item (`IsYielded = true`), and raises the off-hand item back automatically once the right hand leaves the two-handed carry.
- **`CanAct(hand, doing, needsHands)`** checks both that `hand` is `Ready` and that `doing.IsFree(needsHands)` is true. Changing items never shortens a `Doing` recovery: if a game wants a swap to cut recovery short, it ends the deed itself when `HandStep.Swapped` is true.
- **Queued presses** stay in [`Presses`](actions.md): wire `CanAct` into `Actions.Refuses` with `RefusalKind.NotReady`. For two independently buffered hands, keep one `Presses` instance per hand against the same `Actions`.

## Resumable work, interruption and leftover seconds

Call `BeginWork(hand, needsHands, regripSeconds, delaySeconds)` to start or resume non-combat work (such as a multi-stage reload):

- Requestable during draw or `Doing` recovery; `delaySeconds` covers any extra game-tuned wait (such as a recoil cooldown longer than `Doing`'s recovery) without adding a second combat timer.
- `HandStep.WorkAvailable` is non-zero only after `delaySeconds`, all `needsHands` being free in `Doing`, any off-hand yield, draw completion and `regripSeconds`.
- Switching away (`Select`), `Stow`, or a `Doing` interruption (attack, guard, flinch, stagger, down) immediately interrupts active work. `Select` and `Stow` return `true`, `HeldSample.WorkInterrupted` reflects it immediately, and the next `Step` reports `HandStep.Interrupted = true` with `WorkAvailable = 0` so spare draw time never leaks to an interrupted job.

## Flinch, stagger, down and saves

- **Flinch and stagger:** an ongoing swap continues while active work is interrupted.
- **Down:** transitions pause where they stand and nothing falls out of the hand by itself.
- **Save and restore:** save `HeldHands.State` beside `Doing.State`, `Guard.State` and `Strikes.Save`. Restore in order: ledger, roster, `Doing.State` / `Guard.State`, `Strikes.Restore`, then `HeldHands.Restore(state, hasItem)`. Derived fields (support, yielding) are omitted from the save. If `hasItem` reports that a saved item is no longer carried, `Restore` turns it into an empty hand (`null`) and returns the dropped item id(s).

## Timeline and sprite helpers

`HeldTimeline` is pure and side-effect free:

- `TryPhaseTiming(doing, hand, out PhaseTiming, out float elapsed, out MotionPhase)` reads `Doing`'s real wind-up, strike and recovery durations (both `Strikes`-driven `Attack` and manual `Doing.Begin(BlowTimes)`).
- `ClipAt(doing, hand, ArmClip, cadenceSeconds)` aligns an Engine `ArmClip` so `ClipMarks.Strike` lands on real contact (with optional `cadenceSeconds` for stepped retro sampling).
- `SpriteFrame(timing, elapsed, frameCount, contactFrame)` maps real phases onto a 2D sprite strip with `contactFrame` landing on contact.
- For drawing and putting away weapon-led models, call Engine `HeldTimelines.Transition` directly.

## Gait, landing and blow feedback (`BodyMotion`)

`BodyMotion` (`RustyWorlds.Holding`) feeds `OnFoot`'s resolved deliberate grounded travel (`MoveStep.Travelled`, `Speed`, `Grounded`) and single landing event (`MoveStep.Landed`, `LandingSpeed`) directly into Engine `HeadBob` and `HeldSway`, and layers bounded per-hand blow jolts (`BlowCue`, `BlowOutcome`) and optional impact hitstop (`PlayTime.Changes`) on top without ever touching `Gaze`, strike geometry, use rays or player position.

### Game inputs and defaults

- **`MotionAmounts`:** seven independent channels in `[0, 1]`, all defaulting to `0` (`MotionAmounts.None` — exact `ViewOffset.None`, `HandOffset.None`, `HitstopRate = 1.0`): `EyeBob`, `HandSway`, `LandingDip`, `IdleBreath`, `ViewBlow`, `HandBlow`, `HitstopScale`. `MotionAmounts.Gentle` supplies a small starting preset with `HitstopScale = 0`.
- **`BodyMotionTuning`:** passes Engine `HeadBobTuning`, `SwayTuning`, `WalkLoops` and separate `IdleLoops` directly to Engine tools, plus calming shares for aiming, swinging, using/reloading, guarding, supporting grips, held casts and crouching, and hard caps on hand and view shifts/angles. Default landing threshold is `HeadBob.Landing.Softest = 2.4 m/s`: climbing or descending stairs/slopes while staying grounded emits zero landing events, shallow step-downs below `Softest` stay calm, and steeper drops trigger one shared eye and grip dip.
- **Engine `FpsInput.CameraMotion`:** `FirstPersonView` scales all view motion (`BodyMotion.ViewOffset`: eye bob, landing dip and view blow jolts) by `FpsInput.CameraMotion`, so setting `CameraMotion = 0` holds the view completely still while `RightHand` and `LeftHand` keep their own independent amounts.
- **`ActionCalm`:** plain gameplay facts (`Aiming`, `RightActing`, `LeftActing`, `Using`, `SupportOnItem`, `LeftHeldCast`, `Guarding`, `Crouched`) so a game can adopt `BodyMotion` without replacing its weapon poses. `ActionCalm.From(HeldHands, Doing, ...)` populates it automatically for games using `HeldHands`.
- **`BlowCue` / `BlowOutcome`:** one-shot resolved outcomes (`SwingAir`, `HitFlesh`, `HitSolid`, `HitLoose`, `Blocked`, `Parried`, `Hurt`, `Fired`) tagged with `Hands` (`Right`, `Left`, `Both`, or `None` to move only the view, as while the hands are hidden), camera-local direction and weight. Right and left hands respond independently; a supporting grip on a right-hand item moves with the right hand. A `Hurt` moves both hands as soon as it names one.
- **Direction of a blow:** the way it travels, in camera space: `(0, 0, 1)` comes from in front, `(0, 0, -1)` from behind. A hurt or a block from in front or from the side drives hands and view back, one from behind throws them forward. `Vector3.Zero` is a blow without a direction and counts as one from in front.
- **Shoves:** pass `Step` the way the camera looks (`look:`), and hands and eyes lag behind `MoveStep.ShovedDisplacement`: ahead of you when you are driven back, to the left when you are driven to the right. `HandBlow` and `ViewBlow` say how much. A shove goes the other way than the blow that caused it, because a blow strikes the hands and a shove takes the body away from under them. When both come at once, they partly cancel out. `shown:` names the hands that can be seen, and the others stay still.
- **No false strides or replays:** pushing into a wall, shoves, swimming, moving platforms/supports and origin moves contribute `0` gait; zero-step held frames, skipped drawing, hidden hands, cuts (`Cut()`) and save reloads never advance phase or replay a blow.
- **Optional impact catch:** wire `play.Changes("impact catch", () => motion.HitstopRate)`. When `HitstopScale == 0`, `HitstopRate` is always `1.0` and world timing is untouched.

## Try it in Crossroads

Start scene `hands` (`crossroads/Holding/`):

```bash
cd crossroads && rusty dev --live-debug
```

Then run `start hands` (or pick **hands** from the developer menu). Only `hands` opts into the live feel trial (starting small with **Developer -> Hands & view feel** sliders for every channel, plus an **All zero (off)** button that matches before bit-for-bit); every other scene including `ring` remains off / unchanged. Walk and sprint along the east corridor into the solid north pillar, climb the 3-step east platform and step off to feel the single landing dip, strike the near post, loose west crate and solid pillar with blade/staff/rifle/bolt, and enable **Dummy strikes back** to compare right-hand guard, left-hand ward and unblocked hits. A blow you don't stop pushes you back a third of a metre, and hands and eyes lag behind it. `HoldingView.cs` is an optional read-only presentation adapter drawing simple props on `RenderLayer.Viewmodel`; `hide-hands` hides the viewmodel without changing gameplay.

### Live trial & matched feel-off vs feel-on captures (`hands`)

| All zero (off) — blade contact, zero hand/view recoil | Stronger trial — hitstop catch, hand & view blow jolt, crosshair still pinned on 5 m post |
| --- | --- |
| ![Crossroads hands blade strike with all feel channels at zero](holding-feel-off.png) | ![Crossroads hands blade strike with Stronger trial active and crosshair unchanged](holding-feel-on.png) |

![Developer Hands and view feel sliders starting small in Crossroads hands](holding-feel-panel.png)

Named checks:

- `dotnet test tests/RustyWorlds.Tests --filter "FullyQualifiedName~RustyWorlds.Tests.Holding"`
- `WorldsSource="$PWD" dotnet test tests/Crossroads.Tests --filter "FullyQualifiedName~Crossroads.Tests.Holding"`
