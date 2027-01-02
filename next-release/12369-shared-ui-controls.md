## What a game has to change

- Nothing. Existing game UI keeps working unchanged until a game switches its imports to `worlds/{range,cycler,stepper,scrollbar,select-list,tooltip}.js` and styles the default `worlds-*` classes (or passes its own `classes` / `labels` options).

## What is new

- Shared zero-dependency page controls in `src/ui/` (copied into `<game>/ui/worlds/` by `RustyWorlds`): `range.ts` (`mountRangeInput`), `cycler.ts` (`createCycler`), `stepper.ts` (`createStepper`), `scrollbar.ts` (`mountScrollbar`), `select-list.ts` (`mountSelectList`), and `tooltip.ts` (`mountTooltips`).
- Each control is element-scoped, game-styled (customizable `classes` and `labels` with `worlds-*` defaults), works with mouse, keyboard, and controller, uses `data-tooltip` rather than native `title` for Servo compatibility, and preserves the closed-picker rule so typing or pressing `Home`/`End` on a closed action picker (`data-no-step` or `blockClosedTyping`) never mutates a selection or binding.
