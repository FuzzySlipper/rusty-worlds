## What a game has to change

Nothing. Every fix is backwards-compatible with `v0.1.148-dev`.

## What looks, behaves or costs differently

- `worlds-cursor.ts` replaces CSS `var(--worlds-cursor-..., #hex)` inside default inline SVG presentation attributes with literal hex colors so custom cursors render cleanly in Servo as well as Chromium (Servo does not resolve `var()` inside SVG `fill`/`stroke`/`stop-color` attributes).
- `worlds-game-menu.ts` implements `ArrowDown`, `ArrowUp`, `Home`, and `End` roving keyboard focus across menu actions (matching its footer hint), focuses the primary action when opened, and stops duplicating inline setting `description` text as `data-tooltip` (preventing overlapping tooltips over adjacent rows while preserving restriction tooltips on disabled items).
- `worlds-theme.ts` styles `.worlds-game-menu__range` with explicit track and thumb pseudo-elements (`::-webkit-slider-runnable-track`, `::-webkit-slider-thumb`, `::-moz-range-track`, `::-moz-range-thumb`) so range sliders adopt `--worlds-accent-bright` instead of Servo's default electric blue.

## What is new

Nothing.
