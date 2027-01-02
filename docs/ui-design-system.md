# Rusty Worlds Skinnable UI Design System

Status: Active shared UI contract in `src/ui/` (Campaign `#13470`, Milestone M1 `#13472`).

This guide defines the `--worlds-*` skinnable token contract, Servo rendering
constraints, Dagger alignment notes, and the industry RPG UI standards adopted
across Rusty Worlds screens and Crossroads' reference showcase.

## 1. Separation of Concerns

> Logic and interaction invariants live in Rusty Worlds (`src/ui/`). Visual
> identity lives in `--worlds-*` CSS custom properties, surface attributes, and
> optional game-supplied icon/cursor art.

A downstream game (Dagger, Wandering, Chaos & Opportunity) reskins the entire
Worlds UI with **zero TypeScript forks** by:

1. Calling `installWorldsTheme(root, { preset | tokens, contrast, motion, textScale })`
   (or overriding `--worlds-*` variables in its stylesheet).
2. Passing optional semantic artwork hooks:
   - Custom cursor states via `mountCursor(root, { art })` (`default`, `pointer`,
     `grab`, `grabbing`, `interact`, `talk`, `inspect`, `attack`, `target`,
     `text`, `disabled`, `invalid`), using inline SVG (`art.svg`) or raster
     painted PNG art (`art.imageUrl`), plus dynamic updates via
     `cursor.setArt(state, art)` or `cursor.setArt(overrides)`.
   - Item pictures via `IPackWords.Picture` / `Pictures.AddressOf`.
   - Radial slice icons via `mountCommands(root, { renderIcon, useWedges: true })`
     and radial ornament layers `.ring-bezel`, `.ring-medallion`, and
     `.ring-pointer` (driven by `--radial-angle`).
   - Equipment slot silhouettes via `[data-equip-slot="<id>"]`.
   - Character Sheet framed portrait via `CharacterFacts.portrait` /
     `portraitAlt` (`.worlds-character__portrait` / `.worlds-character__portrait-img`).
   - Ornamental header dividers via `.worlds-ornament-divider` beneath the Game
     Menu, Character Sheet, and Journal headers (replaceable with painted
     filigree via `background-image` or `--worlds-ornament-divider-image`).
   - Reading surface hooks via `[data-worlds-surface="parchment"]`.

## 2. Token Architecture (`src/ui/worlds-theme.ts`)

| Group | Key Tokens | Purpose |
| --- | --- | --- |
| Surfaces | `--worlds-bg`, `--worlds-bg-panel`, `--worlds-bg-elevated`, `--worlds-bg-slot`, `--worlds-bg-slot-empty`, `--worlds-bg-recessed`, `--worlds-bg-scrim`, `--worlds-bg-parchment` | Layered dark & parchment panel hierarchy |
| Inks | `--worlds-ink`, `--worlds-ink-strong`, `--worlds-ink-muted`, `--worlds-ink-dark`, `--worlds-ink-dark-muted` | WCAG AA foreground contrast on dark and parchment surfaces |
| Accents & semantics | `--worlds-accent`, `--worlds-accent-bright`, `--worlds-accent-soft`, `--worlds-danger`, `--worlds-warning`, `--worlds-success`, `--worlds-info` | Always paired with icons/glyphs/text (never colour alone) |
| Borders & radii | `--worlds-border`, `--worlds-border-subtle`, `--worlds-border-strong`, `--worlds-border-accent`, `--worlds-radius-sm/md/lg/pill` | Clean frame geometry |
| Elevation & focus | `--worlds-shadow-sm/md/lg/glow`, `--worlds-focus-ring`, `--worlds-focus-offset`, `--worlds-text-shadow` | Depth hierarchy and clear focus visibility |
| Typography & scale | `--worlds-font-body/display/serif/mono`, `--worlds-text-scale`, `--worlds-font-size-xs/sm/md/lg/xl` | Independent text scaling (`0.8`–`1.6`) |
| Motion | `--worlds-motion-scale`, `--worlds-motion-fast/normal/slow`, `--worlds-motion-ease` | Zeroed automatically when reduced motion is active |
| Z-layers | `--worlds-z-hud (10)` → `compass (12)` → `talk (20)` → `panel (30)` → `hotbar (40)` → `radial (50)` → `menu (60)` → `modal (70)` → `loading (80)` → `console (90)` → `tooltip (100)` → `drag-ghost (110)` → `cursor (200)` | Canonical non-colliding stack |
| Cursor | `--worlds-cursor-size`, `--worlds-cursor-color`, `--worlds-cursor-outline`, `--worlds-cursor-accent`, `--worlds-cursor-danger`, `--worlds-cursor-glow` | Skinned vector & raster PNG cursor styling |
| Custom slider | `--worlds-slider-width`, `--worlds-slider-height`, `--worlds-slider-track-height`, `--worlds-slider-track`, `--worlds-slider-track-border`, `--worlds-slider-fill`, `--worlds-slider-thumb`, `--worlds-slider-thumb-border`, `--worlds-slider-thumb-size` | Custom-drawn skinnable range slider (`.worlds-slider`, `.worlds-slider__track`, `.worlds-slider__fill`, `.worlds-slider__thumb`) replacing native `<input type="range">` |
| Sockets & ornaments | `--worlds-hotbar-slot-size`, `--worlds-hotbar-gap`, `--worlds-pack-slot-size`, `--worlds-pack-gap`, `--worlds-portrait-size`, `--worlds-ornament-divider-height`, `--worlds-ornament-divider-image`, `--worlds-ornament-divider-size` | Uniform square hotbar & compact inventory sockets, Character Sheet portrait frame, and header filigree dividers |
| Vitals HUD | `--worlds-vital-health`, `--worlds-vital-stamina`, `--worlds-vital-sustenance`, `--worlds-vital-warmth`, `--worlds-vital-air`, `--worlds-vital-mana` | Semantic gameplay gauge fill colours for `worlds-vitals.ts` (crimson health, emerald stamina, amber sustenance, cobalt warmth/air, violet mana) |

Built-in presets proving zero-fork reskinning:
- `neutral`: Default slate/brass baseline.
- `tavern`: Crossroads' warm weathered slate, aged brass, and parchment showcase theme.
- `stone`: Dark-fantasy stone & antique gold (aligned with Dagger's `skin.css`).
- `frontier`: Sun-washed cedar, sage & linen (aligned with Wandering's tone).

## 3. Servo Rendering Constraints Handled Centrally

- **No image CSS cursors in desktop Servo** (Dagger `#10104`): `worlds-cursor.ts` hides the OS cursor (`cursor: none !important`) and renders a GPU-composited (`translate3d`) cursor layer above everything (`z-index: 200`).
- **No `:focus-visible` match after scripted focus**: `setWorldsNavigationMode` toggles `.keyed-navigation` and `.controller-navigation` so focus rings always render on keyboard and controller.
- **No reliable `::backdrop` on modal overlays**: modals render an explicit scrim element (`--worlds-bg-scrim`).
- **Native form gaps**: settings & screens use the 6 shared controls (`range.ts`, `cycler.ts`, `stepper.ts`, `scrollbar.ts`, `select-list.ts`, `tooltip.ts`), and `worlds-game-menu.ts` renders range settings as a custom-drawn ARIA `role="slider"` (`.worlds-slider`) with pointer capture drag, step snapping, and full keyboard + controller support so Servo 0.7.0 never falls back to browser-blue native `<input type="range">` widgets.
- **Servo zero-move SVG repaint**: `worlds-commands.ts` triggers a lightweight repaint nudge (`viewBox` refresh + `data-paint-rev` + single `requestAnimationFrame` settle) whenever a wedge radial transitions from closed to open or changes wedge count, ensuring wedges paint on frame 1 even with zero pointer movement.
- **No native `title` tooltips**: elements expose `data-tooltip` rendered by `mountTooltips` (now mounted automatically inside `mountPack`, with rich auto-generated item tooltips on occupied pack cells and hotbar slots).

## 3.5 Opt-In CRPG Presentation Hooks

- **Hotbar uniform square sockets (`worlds-hotbar.ts`)**: `.worlds-hotbar .places` renders fixed uniform square sockets (`--worlds-hotbar-slot-size`, `--worlds-hotbar-gap`) so multi-row hotbars align column-for-column regardless of row length or empty/filled state. Opt into `compactSlots: true` (`.is-compact`) for icon-first sockets that hide inline `.text` on pictured slots while auto-populating `data-tooltip` (`[label] text`).
- **High-density unnumbered inventory grids (`worlds-pack.ts`)**: opt into `compactGrid: true` (`.is-compact-grid`) for tight square icon sockets (`--worlds-pack-slot-size`) with rarity corner accents and bottom-right stack counts, and `showMarks: false` (`.no-marks`) to suppress numbered column marks. Occupied cells automatically populate rich `data-tooltip` text (`text ×count\nabout`) rendered by the pack's built-in `mountTooltips` instance.
- **Radial ornament layers (`worlds-commands.ts`)**: `.ring-bezel`, `.ring-medallion`, and `.ring-pointer` (rotated via `--radial-angle` whenever `pointed >= 0`) provide `pointer-events: none` styling hooks for painted astrolabe bezels and central medallions.
- **Raster painted cursors (`worlds-cursor.ts`)**: `CursorArt.imageUrl` renders a non-draggable `<img>` filling the cursor host alongside existing inline `svg` support; `setArt(state, art)` and `setArt(overrides)` both update live cursor art seamlessly.
- **Portrait & filigree dividers (`worlds-character.ts`, `worlds-game-menu.ts`, `worlds-journal.ts`)**: supply `CharacterFacts.portrait` / `portraitAlt` to frame a character portrait beside the sheet header, and style `.worlds-ornament-divider` to place painted divider bars beneath panel headers.
- **Skinnable Gameplay Vitals HUD (`worlds-vitals.ts`)**: `mountVitals(root, { position, compact })` renders a fixed, non-blocking (`pointer-events: none`) HUD panel with optional mini portrait/caption (`.worlds-vitals__portrait`), reusable gauge rows (`.worlds-vitals__gauge` with `data-tone`, `.is-low`, `.is-exhausted`, `.is-draining`, and motion-safe pulse), and status chips (`.worlds-vitals__effect` with `.is-buff`, `.is-ailment`, `.is-need` and paired directional glyphs). Existing DOM nodes are reused per gauge and effect ID for zero DOM thrash at 60 FPS.
- **Rich Game Menu settings & Engine options adapter (`worlds-game-menu.ts`, `worlds-engine-options.ts`)**: `GameSettingItem` supports optional `group` section headings (`.worlds-game-menu__group-heading`), metadata badges (`cost`, `pending`, `refused` via `.worlds-setting-meta`), per-row `modified`/`onReset` buttons, accessible `toggle` switches (`role="switch"`, `.worlds-toggle`), horizontal quality `presets` bars (`.worlds-presets`), interactive `keybind` capture rows (`.worlds-keybind`, with Escape cancel, Delete/Backspace unbind, mouse/wheel/controller binding, and Hold/Switch manner toggle), and inline keybind `clash` banners (`.worlds-keybind-clash`). `buildEngineSettingsTabs(pageOptions, options)` bridges `@rusty-engine/options-menu`'s `PageOptions` catalogue directly into `GameSettingsTab[]` with natural RPG tab ordering, preset/option/action conversion, clash resolution (`Swap` / `Take` / `Cancel`), and clean game-tab merging, plus `codeToEngineControl` / `mouseButtonToEngineControl` helpers.

## 4. Adopted Industry RPG UI Standards

- **SkyUI (data density & clarity):** Sortable/filterable inventory & quest lists, compact tabular numerals (`--worlds-font-mono`) for values/weights/currency, clear category tabs, live search.
- **Baldur's Gate 3 (drag, hotbar & comparison ergonomics):** Drag ghost anchored to custom cursor, crisp valid vs invalid drop-zone borders + cursor glyph, Shift+click stack split dialog, numbered hotbar with activation pulse/cooldowns/counts/drag-off clear option, rich hover tooltips.
- **The Witcher 3 & Kingdom Come: Deliverance (radial, character & journal hierarchy):** Warm tactile parchment/brass contrast, calm generous radial wedges with inner deadzone cancel and central hub readout, Active/Completed/Failed quest tabs with tracked objective pin and structured objective checklist + chronicle log.
- **Diablo IV (readability & state feedback):** Strong figure-ground separation, unmistakable active/focused/held/disabled visual states, subtle press/hover transitions.
- **Xbox Accessibility Guidelines & WCAG AA:**
  - Contrast >= 4.5:1 on body text, plus dedicated High Contrast mode (`data-worlds-contrast="high"`).
  - Colour is never the sole indicator (paired with glyphs `✓`, `✗`, `◆`, `▲`, `▼`, `★`, `○` and text reasons).
  - Disabled controls remain reachable for focus so players can read *why* an action is blocked (`docs/screens.md` rule 5).
  - Reduced motion (`data-worlds-motion="reduced"` + `prefers-reduced-motion: reduce`).
  - Destructive confirmations ALWAYS default focus to Cancel (`docs/screens.md` rule 10).
  - Independent text scale (`--worlds-text-scale`) safe at 1080p, 1440p, and 4K.

## 5. Dagger Upstream Alignment

Dagger (`src/ui/skin.css`, `src/ui/skin.ts`) uses stone/parchment/brass framing,
`[data-skin="parchment"]`, equipment slot silhouettes, and a custom copy of
`worlds-pack.ts`. This design system preserves those hook conventions:
- `[data-worlds-surface="parchment"]` mirrors Dagger's parchment reading surface.
- `[data-equip-slot="<id>"]` exposes equipment silhouettes on both `worlds-pack`
  and `worlds-character`.
- `data-tooltip` and `data-rarity` allow Dagger to layer its own item frames and
  comparison tooltips without copying `worlds-pack.ts`.
