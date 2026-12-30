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

## Try it in Crossroads

Start scene `hands` (`crossroads/Holding/`):

```bash
cd crossroads && rusty dev --live-debug
```

Then run `start hands` (or pick **hands** from the developer menu). `HoldingView.cs` is an optional read-only presentation adapter example drawing simple props on `RenderLayer.Viewmodel`; `hide-hands` hides the viewmodel without changing gameplay.

Named checks:

- `dotnet test tests/RustyWorlds.Tests --filter "FullyQualifiedName~RustyWorlds.Tests.Holding"`
- `WorldsSource="$PWD" dotnet test tests/Crossroads.Tests --filter "FullyQualifiedName~Crossroads.Tests.Holding"`
