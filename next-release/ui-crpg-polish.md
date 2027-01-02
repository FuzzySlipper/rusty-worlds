## What a game has to change

- Nothing. All new options (`compactSlots`, `compactGrid`, `showMarks`, `portrait`, `portraitAlt`, `CursorArt.imageUrl`) and ornament hooks are opt-in and backward-compatible. Games that styled `.worlds-game-menu__range` via browser-specific range pseudo-elements can now skin the custom slider directly via `--worlds-slider-*` CSS custom properties.

## What looks, behaves or costs differently

- Range settings in `mountGameMenu` now render a custom-drawn skinnable `role="slider"` (`.worlds-game-menu__range.worlds-slider` with `.worlds-slider__track`, `.worlds-slider__fill`, `.worlds-slider__thumb`) instead of a bare native `<input type="range">`, eliminating Servo 0.7.0's default browser-blue range widget while supporting pointer-capture drag, step snapping, controller D-pad stepping, and full keyboard navigation (`ArrowLeft`/`ArrowRight`/`ArrowUp`/`ArrowDown`/`PageUp`/`PageDown`/`Home`/`End`).
- `mountHotbar` renders fixed uniform square sockets (`--worlds-hotbar-slot-size`, `--worlds-hotbar-gap`) so multi-row hotbars align column-for-column across different row lengths and empty/filled states, and auto-populates `data-tooltip` on occupied slots when `place.tooltip` is omitted.
- `mountPack` automatically builds rich `data-tooltip` text (`text ×count\nabout`) on occupied cells when `tooltip` is omitted and mounts `mountTooltips` internally (disposed with the pack).
- `mountCommands` with `useWedges: true` now performs a lightweight SVG repaint nudge when transitioning from closed to open or changing wedge count so Servo 0.7.0 paints SVG wedges on the first frame even with zero pointer motion.

## What is new

- `HotbarOptions.compactSlots` (`.worlds-hotbar.is-compact`) for icon-first square hotbar sockets that center item pictures, place hotkey/count badges in corners, and hide inline `.text` on pictured slots.
- `PackOptions.compactGrid` (`.worlds-pack.is-compact-grid`) and `PackOptions.showMarks` (`.worlds-pack.no-marks`, defaulting to `true`) for high-density unnumbered CRPG square inventory grids with rarity corner accents and hover tooltips.
- Skinnable radial ornament layers inside `.worlds-commands .ring`: `.ring-bezel`, `.ring-medallion`, and `.ring-pointer` (rotated via `--radial-angle` whenever a slice is pointed at).
- Raster painted cursor art support via `CursorArt.imageUrl` alongside `CursorArt.svg`, plus a 2-argument `cursor.setArt(state, art)` overload.
- Optional framed character portrait (`CharacterFacts.portrait` and `portraitAlt`, rendering `.worlds-character__portrait` / `.worlds-character__portrait-img`) and `.worlds-ornament-divider` decorative header divider hooks in Game Menu, Character Sheet, and Journal.
