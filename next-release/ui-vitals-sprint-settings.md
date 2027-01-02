## What a game has to change

- Nothing; all new APIs and `GameSettingItem` variants are additive and backward-compatible.

## What looks, behaves or costs differently

- `worlds-theme.ts` adds `--worlds-vital-*` gauge tokens and default styling for `.worlds-vitals`, `.worlds-toggle`, `.worlds-presets`, `.worlds-keybind`, `.worlds-keybind-clash`, `.worlds-game-menu__group-heading`, and `.worlds-setting-meta` badges.

## What is new

- `RustyWorlds.Moving.SprintStamina` (`SprintStaminaTuning`, `SprintStaminaState`, `SprintStamina`) provides a reusable sprint stamina pool with drain, post-exertion recovery delay, exhaustion hysteresis (`ResumeShare`), burst `Spend`, `Restore`, `SetMaximum`, and `Save`/`Load` state snapshots.
- `src/ui/worlds-vitals.ts` (`mountVitals`) provides an allocation-light, skinnable gameplay Vitals HUD that reuses DOM nodes per gauge and effect ID for zero DOM thrash at 60 FPS.
- `src/ui/worlds-game-menu.ts` extends `GameSettingItem` with `toggle`, `presets`, and interactive `keybind` controls, optional `group` section headings, `cost`/`pending`/`refused` metadata badges, per-row `modified`/`onReset` buttons, and inline `clash` resolution banners.
- `src/ui/worlds-engine-options.ts` (`buildEngineSettingsTabs`, `codeToEngineControl`, `mouseButtonToEngineControl`) converts an Engine `PageOptions` catalogue directly into `GameSettingsTab[]` with natural RPG tab ordering, preset/option/keybind wiring, clash resolution, and game-tab merging.
