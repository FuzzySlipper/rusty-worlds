## What a game has to change

Nothing. Every new module and option is additive and backwards-compatible with existing games.

## What looks, behaves or costs differently

- `worlds-pack.ts` and `worlds-hotbar.ts` position drag ghosts with GPU-composited `transform: translate3d(...)` instead of `left`/`top`, and cancel active drags cleanly on `Escape`, `Tab`, right-click mid-drag, window `blur`, `visibilitychange`, `mouseleave`, `pointercancel`, `lostpointercapture`, or released button state (`buttons === 0`). Pressing `Escape` during an active drag cancels the drag first without closing the screen.
- `worlds-pack.ts` adds Shift+click inline stack-split dialog support (via shared `stepper.ts`, enabled by default and toggleable with `enableSplitDialog: false`), `data-tooltip`, `data-rarity`, `data-equip-slot`, and optional header `currency` display.
- `worlds-journal.ts` now mounts shared `worlds-scrollbar` on its list and quest panes; existing book/note/letter behaviour is unchanged.

## What is new

- `src/ui/worlds-theme.ts`: Complete `--worlds-*` CSS custom-property token contract, layered Servo-safe base CSS, built-in theme presets (`neutral`, `tavern`, `stone`, `frontier`), High Contrast mode, Reduced Motion mode, independent `--worlds-text-scale`, and `setWorldsNavigationMode` (`.keyed-navigation` / `.controller-navigation`).
- `src/ui/worlds-cursor.ts`: Custom GPU-composited in-app skinned cursor (`mountCursor`) hiding the native OS cursor (`cursor: none`) with 12 semantic states (`default`, `pointer`, `grab`, `grabbing`, `interact`, `talk`, `inspect`, `attack`, `target`, `text`, `disabled`, `invalid`), override stack, custom SVG/URL art swaps, and clean pointer-lock / blur / modal lifecycle handoff.
- `src/ui/worlds-game-menu.ts`: Skinnable Escape / Pause / Game Menu (`mountGameMenu`) with Resume, Save/Load slot cards, tabbed Settings built on all 6 shared controls (`range`, `cycler`, `stepper`, `scrollbar`, `select-list`, `tooltip`), Controls & Help view, destructive confirmation modals defaulting focus to Cancel, and clean `back()` Escape stack.
- `src/ui/worlds-character.ts`: Skinnable RPG Character Sheet (`mountCharacter`) displaying identity, vitals, attributes/derived stats with tooltips, worn equipment slots (`data-equip-slot`), and active ailments/buffs/needs with duration and remedy hints.
- `worlds-commands.ts`: Optional SVG annular wedge ring (`useWedges`), `renderIcon` hook, `description`/`hotkey` centre readout, `cursor` override port, and `isBusyDrag` guard.
- `worlds-hotbar.ts`: Optional `count`, `cooldown`, `active`, `tooltip`, `clearOnDropOff`, `cursor` override port, `onDragState`, and `pulse(row, place)` activation feedback.
- `worlds-journal.ts`: Optional Quest Journal mode (`quests`, `trackedQuestId`, `onPinQuest`, `onSelectQuest`) with Active/Completed/Failed/All filters, live search, sort toggle, tracked pin, objective checklist, and chronicle entries.
- `IPackWords` (`PackPage.cs`): Optional default interface methods `Tooltip`, `Rarity`, and `Currency`.
- `docs/ui-design-system.md`: Token contract, Servo constraints, Dagger alignment, and adopted industry RPG UI standards.
