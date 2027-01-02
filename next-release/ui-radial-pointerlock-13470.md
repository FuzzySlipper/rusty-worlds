## What a game has to change

Nothing. The new `openKeys` parameter on `CommandsPage.Write` defaults to `null`. Games that release pointer lock when opening the radial menu (such as desktop Servo/Chromium hosts) can pass the opening action's browser key codes (`openKeys`) to `CommandsPage.Write` and keep the radial open across `InputClearReason.PointerLockLoss` so holding `Q` or holding `E` lets the player sweep with the mouse and choose on release.

## What looks, behaves or costs differently

- `src/ui/worlds-commands.ts` now supports `ArrowLeft`/`ArrowRight` slice cycling and `Digit1`–`Digit8` selection (including hold-to-confirm for minded entries) when the unlocked UI page owns keyboard input, alongside releasing any `openKeys` opener key (`keyup` -> `act: "let-go"`).

## What is new

- Optional `openKeys?: readonly string[]` field on `CommandsFacts` and optional `openKeys` parameter on `CommandsPage.Write` (`worlds-commands.v1` projection payload).
