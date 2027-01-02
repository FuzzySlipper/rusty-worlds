/**
 * Shared skinnable CSS custom-property token contract (`--worlds-*`) and layered base styles for
 * Rusty Worlds UI screens and controls.
 *
 * Games reskin the entire Worlds UI without forking any TypeScript logic by overriding `--worlds-*`
 * tokens (via `installWorldsTheme`, `setTokens`, or a game stylesheet) and supplying optional SVG /
 * image art hooks (cursors, equipment silhouettes, icons).
 *
 * Servo compatibility notes built into the base layer:
 * - No reliance on `::backdrop` (modal scrims use explicit backdrop elements or spread shadows).
 * - Servo does not match `:focus-visible` after scripted focus, so `setWorldsNavigationMode`
 *   marks `.keyed-navigation` / `.controller-navigation` and base rules light both.
 * - Reduced motion is controlled both by `@media (prefers-reduced-motion: reduce)` and explicit
 *   `[data-worlds-motion="reduced"]` (setting `--worlds-motion-scale: 0`).
 * - High contrast mode (`[data-worlds-contrast="high"]`) strengthens ink/surface/border contrast
 *   and focus outlines without hiding structural cues (colour is never the only signal).
 */

export type WorldsMotionMode = 'normal' | 'reduced';
export type WorldsContrastMode = 'normal' | 'high';
export type WorldsNavigationMode = 'pointer' | 'keyboard' | 'controller';
export type WorldsPresetName = 'neutral' | 'tavern' | 'stone' | 'frontier';

export type WorldsTokenMap = Readonly<Record<string, string>>;

/** Default neutral `--worlds-*` design tokens (WCAG AA compliant on dark slate surfaces). */
export const WORLDS_THEME_TOKENS: WorldsTokenMap = Object.freeze({
  // Surfaces
  '--worlds-bg': '#10161c',
  '--worlds-bg-panel': 'rgb(16 22 28 / .94)',
  '--worlds-bg-elevated': '#1c242c',
  '--worlds-bg-slot': '#232b32',
  '--worlds-bg-slot-empty': '#161c22',
  '--worlds-bg-recessed': '#0d1218',
  '--worlds-bg-scrim': 'rgb(6 10 14 / .62)',
  '--worlds-bg-parchment': '#e6dcc0',
  '--worlds-bg-parchment-deep': '#d2c49e',

  // Inks / foregrounds
  '--worlds-ink': '#f2eee4',
  '--worlds-ink-strong': '#ffffff',
  '--worlds-ink-muted': '#b5b1a7',
  '--worlds-ink-dark': '#221d17',
  '--worlds-ink-dark-muted': '#584934',

  // Accents & semantic feedback (always paired with text/icon cues, never colour alone)
  '--worlds-accent': '#d8a657',
  '--worlds-accent-bright': '#f4cf86',
  '--worlds-accent-soft': 'rgb(216 166 87 / .22)',
  '--worlds-accent-border': '#8a6a3a',
  '--worlds-danger': '#d96b52',
  '--worlds-danger-soft': 'rgb(217 107 82 / .20)',
  '--worlds-warning': '#e6b85c',
  '--worlds-warning-soft': 'rgb(230 184 92 / .18)',
  '--worlds-success': '#7eb074',
  '--worlds-success-soft': 'rgb(126 176 116 / .20)',
  '--worlds-info': '#7fb0cf',
  '--worlds-info-soft': 'rgb(127 176 207 / .18)',

  // Borders & radii
  '--worlds-border': '#3f4a54',
  '--worlds-border-subtle': '#2b343d',
  '--worlds-border-strong': '#647280',
  '--worlds-border-accent': '#d8a657',
  '--worlds-border-width': '1px',
  '--worlds-radius-sm': '4px',
  '--worlds-radius-md': '6px',
  '--worlds-radius-lg': '10px',
  '--worlds-radius-pill': '999px',

  // Elevation & focus
  '--worlds-shadow-sm': '0 2px 8px rgb(0 0 0 / .38)',
  '--worlds-shadow-md': '0 10px 28px rgb(0 0 0 / .56)',
  '--worlds-shadow-lg': '0 20px 56px rgb(0 0 0 / .72)',
  '--worlds-shadow-glow': '0 0 12px rgb(216 166 87 / .42)',
  '--worlds-focus-ring': '#f4cf86',
  '--worlds-focus-offset': '2px',
  '--worlds-text-shadow': '0 1px 2px rgb(0 0 0 / .72)',

  // Typography & scale
  '--worlds-font-body': "system-ui, -apple-system, 'Segoe UI', sans-serif",
  '--worlds-font-display': "Georgia, 'Times New Roman', serif",
  '--worlds-font-serif': "Georgia, 'Times New Roman', serif",
  '--worlds-font-mono': "ui-monospace, SFMono-Regular, Menlo, monospace",
  '--worlds-text-scale': '1',
  '--worlds-line-height': '1.45',
  '--worlds-font-size-xs': 'calc(0.76rem * var(--worlds-text-scale))',
  '--worlds-font-size-sm': 'calc(0.86rem * var(--worlds-text-scale))',
  '--worlds-font-size-md': 'calc(0.96rem * var(--worlds-text-scale))',
  '--worlds-font-size-lg': 'calc(1.16rem * var(--worlds-text-scale))',
  '--worlds-font-size-xl': 'calc(1.42rem * var(--worlds-text-scale))',

  // Spacing scale
  '--worlds-space-1': '4px',
  '--worlds-space-2': '8px',
  '--worlds-space-3': '12px',
  '--worlds-space-4': '16px',
  '--worlds-space-5': '22px',
  '--worlds-space-6': '30px',

  // Motion
  '--worlds-motion-scale': '1',
  '--worlds-motion-fast': 'calc(90ms * var(--worlds-motion-scale))',
  '--worlds-motion-normal': 'calc(160ms * var(--worlds-motion-scale))',
  '--worlds-motion-slow': 'calc(240ms * var(--worlds-motion-scale))',
  '--worlds-motion-ease': 'cubic-bezier(0.2, 0.8, 0.2, 1)',

  // Canonical z-index layer contract
  '--worlds-z-hud': '10',
  '--worlds-z-compass': '12',
  '--worlds-z-talk': '20',
  '--worlds-z-panel': '30',
  '--worlds-z-hotbar': '40',
  '--worlds-z-radial': '50',
  '--worlds-z-menu': '60',
  '--worlds-z-modal': '70',
  '--worlds-z-loading': '80',
  '--worlds-z-console': '90',
  '--worlds-z-tooltip': '100',
  '--worlds-z-drag-ghost': '110',
  '--worlds-z-cursor': '200',

  // Cursor visual tokens
  '--worlds-cursor-size': '30px',
  '--worlds-cursor-color': '#f5ebd1',
  '--worlds-cursor-outline': '#120f0b',
  '--worlds-cursor-accent': '#e5b864',
  '--worlds-cursor-danger': '#e05d44',
  '--worlds-cursor-success': '#7cc46f',
  '--worlds-cursor-glow': 'drop-shadow(0 2px 3px rgb(0 0 0 / .75))',

  // Custom-drawn range slider tokens (Servo 0.7.0 + Chromium identical styling)
  '--worlds-slider-width': '11.5rem',
  '--worlds-slider-height': '24px',
  '--worlds-slider-track-height': '8px',
  '--worlds-slider-track': '#0d1218',
  '--worlds-slider-track-border': '#647280',
  '--worlds-slider-fill': 'linear-gradient(90deg, #8a6a3a 0%, #d8a657 70%, #f4cf86 100%)',
  '--worlds-slider-thumb': 'radial-gradient(circle at 35% 30%, #fff4d6 0%, #f4cf86 45%, #b5843b 100%)',
  '--worlds-slider-thumb-border': '#0d1218',
  '--worlds-slider-thumb-size': '18px',

  // Hotbar & compact CRPG inventory socket tokens
  '--worlds-hotbar-slot-size': '56px',
  '--worlds-hotbar-gap': '6px',
  '--worlds-pack-slot-size': '54px',
  '--worlds-pack-gap': '6px',

  // Portrait & ornamental divider hooks
  '--worlds-portrait-size': '64px',
  '--worlds-ornament-divider-height': '10px',

  // Vitals HUD semantic gauge tones
  '--worlds-vital-health': '#c94a4a',
  '--worlds-vital-stamina': '#4ea86d',
  '--worlds-vital-sustenance': '#d49a42',
  '--worlds-vital-warmth': '#4a8bc9',
  '--worlds-vital-air': '#62b6d9',
  '--worlds-vital-mana': '#7a6ad4',

  // Overland Travel HUD (worlds-travel.ts)
  '--worlds-travel-surface': 'rgb(14 19 25 / .88)',
  '--worlds-travel-surface-strong': 'rgb(12 16 22 / .95)',
  '--worlds-travel-route-active': '#f4cf86',
  '--worlds-travel-route-preview': '#9fd3e8',
  '--worlds-travel-friendly': '#7eb074',
  '--worlds-travel-neutral': '#d8a657',
  '--worlds-travel-hostile': '#d96b52',
  '--worlds-travel-marker-bg': 'rgb(16 22 28 / .90)',
  '--worlds-travel-marker-border': '#8a6a3a',
});

/**
 * Built-in theme presets proving zero-fork skinnability across game aesthetics:
 * - `tavern`: Crossroads' warm weathered slate, aged brass, and parchment reference skin.
 * - `stone`: Dark-fantasy stone & antique gold (aligned with Dagger's palette).
 * - `frontier`: Sun-washed timber, sage & linen (aligned with Wandering's tone).
 */
export const WORLDS_PRESET_THEMES: Readonly<Record<WorldsPresetName, WorldsTokenMap>> = Object.freeze({
  neutral: WORLDS_THEME_TOKENS,
  tavern: Object.freeze({
    ...WORLDS_THEME_TOKENS,
    '--worlds-bg': '#121519',
    '--worlds-bg-panel': 'rgb(20 22 25 / .95)',
    '--worlds-bg-elevated': '#232528',
    '--worlds-bg-slot': '#272a2e',
    '--worlds-bg-slot-empty': '#181a1d',
    '--worlds-bg-recessed': '#101215',
    '--worlds-bg-scrim': 'rgb(9 10 12 / .68)',
    '--worlds-bg-parchment': '#e8dcc0',
    '--worlds-bg-parchment-deep': '#d4c39b',
    '--worlds-ink': '#f3ecda',
    '--worlds-ink-muted': '#bbb29c',
    '--worlds-accent': '#d9a44b',
    '--worlds-accent-bright': '#f7d58b',
    '--worlds-accent-soft': 'rgb(217 164 75 / .24)',
    '--worlds-accent-border': '#8f6b32',
    '--worlds-border': '#4a4339',
    '--worlds-border-subtle': '#312d27',
    '--worlds-border-strong': '#78674c',
    '--worlds-cursor-color': '#f8eed3',
    '--worlds-cursor-accent': '#e7b65c',
  }),
  stone: Object.freeze({
    ...WORLDS_THEME_TOKENS,
    '--worlds-bg': '#151712',
    '--worlds-bg-panel': 'rgb(21 23 18 / .96)',
    '--worlds-bg-elevated': '#25261f',
    '--worlds-bg-slot': '#2b291f',
    '--worlds-bg-slot-empty': '#181913',
    '--worlds-bg-recessed': '#0f100c',
    '--worlds-bg-scrim': 'rgb(5 6 4 / .74)',
    '--worlds-bg-parchment': '#e8d9b5',
    '--worlds-bg-parchment-deep': '#d0bd90',
    '--worlds-ink': '#f2e3ba',
    '--worlds-ink-muted': '#b9ae8c',
    '--worlds-ink-dark': '#35210f',
    '--worlds-accent': '#d4b56b',
    '--worlds-accent-bright': '#f4d983',
    '--worlds-accent-soft': 'rgb(212 181 107 / .22)',
    '--worlds-accent-border': '#897445',
    '--worlds-border': '#6d603f',
    '--worlds-border-subtle': '#3d3625',
    '--worlds-border-strong': '#9c8653',
    '--worlds-radius-sm': '2px',
    '--worlds-radius-md': '3px',
    '--worlds-radius-lg': '4px',
  }),
  frontier: Object.freeze({
    ...WORLDS_THEME_TOKENS,
    '--worlds-bg': '#18201b',
    '--worlds-bg-panel': 'rgb(24 34 28 / .94)',
    '--worlds-bg-elevated': '#243129',
    '--worlds-bg-slot': '#2a382f',
    '--worlds-bg-slot-empty': '#16201a',
    '--worlds-bg-recessed': '#101813',
    '--worlds-bg-scrim': 'rgb(10 15 12 / .58)',
    '--worlds-bg-parchment': '#ece5d1',
    '--worlds-bg-parchment-deep': '#d6ccb1',
    '--worlds-ink': '#f2efe6',
    '--worlds-ink-muted': '#b4bfb2',
    '--worlds-accent': '#8fb87f',
    '--worlds-accent-bright': '#b9e0a6',
    '--worlds-accent-soft': 'rgb(143 184 127 / .22)',
    '--worlds-accent-border': '#58784e',
    '--worlds-border': '#415548',
    '--worlds-border-subtle': '#2b3a30',
    '--worlds-border-strong': '#6a8772',
    '--worlds-focus-ring': '#c8e8b8',
    '--worlds-cursor-accent': '#9ed08b',
  }),
});

function tokenBlock(tokens: WorldsTokenMap): string {
  return Object.entries(tokens)
    .map(([name, value]) => `  ${name}: ${value};`)
    .join('\n');
}

/** Shared CSS rules driven purely by `--worlds-*` custom properties. */
export const WORLDS_BASE_CSS = `
:root {
${tokenBlock(WORLDS_THEME_TOKENS)}
}

/* Reduced motion: both explicit setting and OS preference zero out transitions and animations. */
[data-worlds-motion="reduced"] {
  --worlds-motion-scale: 0;
}
@media (prefers-reduced-motion: reduce) {
  :root:not([data-worlds-motion="normal"]) {
    --worlds-motion-scale: 0;
  }
}

/* High contrast mode: stronger ink/surface contrast and bold focus/border clarity. */
[data-worlds-contrast="high"] {
  --worlds-bg: #050708;
  --worlds-bg-panel: #080b0d;
  --worlds-bg-elevated: #14191e;
  --worlds-bg-slot: #181f26;
  --worlds-bg-slot-empty: #0c1014;
  --worlds-bg-recessed: #000000;
  --worlds-bg-scrim: rgb(0 0 0 / .84);
  --worlds-ink: #ffffff;
  --worlds-ink-muted: #e2dfd6;
  --worlds-accent: #ffd166;
  --worlds-accent-bright: #ffe69a;
  --worlds-border: #b8b3a6;
  --worlds-border-strong: #ffffff;
  --worlds-border-width: 2px;
  --worlds-focus-ring: #fff08a;
  --worlds-danger: #ff7c61;
  --worlds-success: #93e884;
  --worlds-warning: #ffda6b;
}

/* Servo does not match :focus-visible after scripted focus; keyed/controller modes highlight :focus directly. */
:where(.keyed-navigation, .controller-navigation) :focus {
  outline: 2px solid var(--worlds-focus-ring);
  outline-offset: var(--worlds-focus-offset);
}
:where(.worlds-focusable):focus-visible {
  outline: 2px solid var(--worlds-focus-ring);
  outline-offset: var(--worlds-focus-offset);
}

/* Shared scrollbar styling */
.worlds-scrollable {
  scrollbar-width: none;
}
.worlds-scrollable::-webkit-scrollbar {
  display: none;
}
.worlds-scrollbar {
  position: absolute;
  top: 0;
  right: 2px;
  width: 9px;
  z-index: 2;
  border-radius: var(--worlds-radius-pill);
  background: rgb(255 255 255 / .08);
  pointer-events: auto;
}
.worlds-scrollbar-thumb {
  width: 100%;
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-accent-border);
  transition: background-color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-scrollbar-thumb:hover,
.worlds-scrollbar-thumb.is-dragging {
  background: var(--worlds-accent);
}

/* Shared tooltip styling */
.worlds-tooltip {
  position: fixed;
  z-index: var(--worlds-z-tooltip);
  max-width: min(26rem, calc(100vw - 16px));
  padding: 7px 11px;
  box-sizing: border-box;
  background: var(--worlds-bg-recessed);
  color: var(--worlds-ink);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-sm);
  box-shadow: var(--worlds-shadow-md);
  font-family: var(--worlds-font-body);
  font-size: var(--worlds-font-size-sm);
  line-height: 1.38;
  pointer-events: none;
  white-space: pre-line;
}

/* Shared surface helper for parchment reading surfaces (Dagger-aligned hook). */
[data-worlds-surface="parchment"] {
  background: var(--worlds-bg-parchment);
  color: var(--worlds-ink-dark);
  text-shadow: none;
}

/* Shared custom cursor layer (worlds-cursor.ts) */
.worlds-cursor {
  position: fixed;
  left: 0;
  top: 0;
  z-index: var(--worlds-z-cursor);
  pointer-events: none;
  user-select: none;
  will-change: transform;
  filter: var(--worlds-cursor-glow);
  transform-origin: 0 0;
}
.worlds-cursor[hidden] {
  display: none !important;
}
.worlds-cursor__art {
  display: block;
  width: var(--worlds-cursor-size);
  height: var(--worlds-cursor-size);
  transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-cursor.is-down .worlds-cursor__art {
  transform: scale(0.9);
}

/* Global OS cursor hiding while the custom cursor owns pointer rendering */
.worlds-cursor-active,
.worlds-cursor-active * {
  cursor: none !important;
}

/* Shared ornamental header divider (replaceable via background-image or tokens) */
.worlds-ornament-divider {
  width: 100%;
  height: var(--worlds-ornament-divider-height, 10px);
  flex: 0 0 auto;
  position: relative;
  pointer-events: none;
  background-image: var(
    --worlds-ornament-divider-image,
    linear-gradient(90deg, transparent 0%, var(--worlds-border-subtle) 16%, var(--worlds-accent-border) 50%, var(--worlds-border-subtle) 84%, transparent 100%)
  );
  background-position: center;
  background-repeat: no-repeat;
  background-size: var(--worlds-ornament-divider-size, 100% 1px);
}

/* Shared visually-hidden utility (screen-reader safe; never display: none) */
.worlds-sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  padding: 0;
  margin: -1px;
  overflow: hidden;
  clip-path: inset(50%);
  white-space: nowrap;
  border: 0;
}

/* Game Menu (worlds-game-menu.ts) */
.worlds-game-menu[hidden],
.worlds-game-menu [hidden] {
  display: none !important;
}
.worlds-game-menu {
  position: fixed;
  inset: 0;
  z-index: var(--worlds-z-menu);
  display: flex;
  justify-content: center;
  align-items: center;
  padding: var(--worlds-space-4);
  box-sizing: border-box;
  font-family: var(--worlds-font-body);
  font-size: var(--worlds-font-size-md);
  line-height: var(--worlds-line-height);
  color: var(--worlds-ink);
  pointer-events: auto;
  user-select: none;
}
.worlds-game-menu__scrim {
  position: absolute;
  inset: 0;
  background: var(--worlds-bg-scrim);
  pointer-events: auto;
}
.worlds-game-menu__frame {
  position: relative;
  z-index: 1;
  width: min(62rem, 94vw);
  max-height: min(90vh, 52rem);
  display: flex;
  flex-direction: column;
  gap: var(--worlds-space-3);
  padding: var(--worlds-space-4) var(--worlds-space-5);
  box-sizing: border-box;
  background: var(--worlds-bg-panel);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-lg);
  box-shadow: var(--worlds-shadow-lg);
  overflow: hidden;
  transition: opacity var(--worlds-motion-normal) var(--worlds-motion-ease),
              transform var(--worlds-motion-normal) var(--worlds-motion-ease);
}
.worlds-game-menu.is-main .worlds-game-menu__frame {
  width: min(29rem, 92vw);
}
.worlds-game-menu__head {
  display: flex;
  align-items: center;
  gap: var(--worlds-space-3);
  padding-bottom: var(--worlds-space-2);
  border-bottom: 1px solid var(--worlds-border-subtle);
}
.worlds-game-menu__heading {
  flex: 1;
  min-width: 0;
}
.worlds-game-menu__title {
  margin: 0;
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-xl);
  font-weight: 700;
  color: var(--worlds-accent-bright);
  letter-spacing: .02em;
  text-shadow: var(--worlds-text-shadow);
}
.worlds-game-menu__subtitle {
  margin: 2px 0 0;
  font-size: var(--worlds-font-size-sm);
  color: var(--worlds-ink-muted);
}
.worlds-game-menu__badge {
  padding: 2px 8px;
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  color: var(--worlds-warning);
  background: var(--worlds-warning-soft);
  border: 1px solid var(--worlds-warning);
  border-radius: var(--worlds-radius-pill);
}
.worlds-game-menu__body {
  position: relative;
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  padding-right: 14px;
}
.worlds-game-menu__actions {
  display: flex;
  flex-direction: column;
  gap: var(--worlds-space-2);
}
.worlds-game-menu__btn {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--worlds-space-2);
  width: 100%;
  padding: 10px 14px;
  box-sizing: border-box;
  font: inherit;
  font-weight: 600;
  text-align: left;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-md);
  transition: background-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              border-color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-game-menu__btn:hover:not(:disabled),
.worlds-game-menu__btn:focus:not(:disabled) {
  background: var(--worlds-bg-elevated);
  border-color: var(--worlds-border-accent);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-game-menu__btn.is-primary {
  background: var(--worlds-accent-soft);
  border-color: var(--worlds-accent);
  color: var(--worlds-ink-strong);
}
.worlds-game-menu__btn.is-danger:hover:not(:disabled),
.worlds-game-menu__btn.is-danger:focus:not(:disabled) {
  background: var(--worlds-danger-soft);
  border-color: var(--worlds-danger);
}
.worlds-game-menu__btn:disabled {
  opacity: .55;
}
.worlds-game-menu__btn-small {
  padding: 5px 12px;
  width: auto;
  justify-content: center;
  font-size: var(--worlds-font-size-sm);
}
.worlds-game-menu__tabs {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  border-bottom: 1px solid var(--worlds-border-subtle);
  padding-bottom: 8px;
}
.worlds-game-menu__tab {
  padding: 6px 14px;
  font: inherit;
  font-size: var(--worlds-font-size-sm);
  font-weight: 600;
  color: var(--worlds-ink-muted);
  background: var(--worlds-bg-recessed);
  border: var(--worlds-border-width) solid var(--worlds-border-subtle);
  border-radius: var(--worlds-radius-sm);
  transition: color var(--worlds-motion-fast) var(--worlds-motion-ease),
              border-color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-game-menu__tab:hover,
.worlds-game-menu__tab:focus {
  color: var(--worlds-ink);
  border-color: var(--worlds-border-strong);
}
.worlds-game-menu__tab[aria-selected="true"] {
  color: var(--worlds-ink-strong);
  background: var(--worlds-accent-soft);
  border-color: var(--worlds-accent);
}
.worlds-game-menu__settings-list {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.worlds-game-menu__group-heading {
  margin: 10px 0 2px;
  padding-bottom: 4px;
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-xs);
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: .08em;
  color: var(--worlds-accent);
  border-bottom: 1px solid var(--worlds-border-subtle);
}
.worlds-game-menu__group-heading:first-child {
  margin-top: 0;
}
.worlds-game-menu__setting-row {
  display: grid;
  grid-template-columns: minmax(11rem, 1fr) auto;
  gap: 8px 16px;
  align-items: center;
  padding: 10px 12px;
  background: var(--worlds-bg-recessed);
  border: 1px solid var(--worlds-border-subtle);
  border-radius: var(--worlds-radius-md);
}
.worlds-game-menu__setting-row.is-disabled {
  opacity: .68;
}
.worlds-game-menu__setting-label {
  display: flex;
  flex-direction: column;
  gap: 3px;
}
.worlds-game-menu__setting-head {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 6px;
}
.worlds-game-menu__setting-name {
  font-weight: 600;
  color: var(--worlds-ink);
}
.worlds-game-menu__setting-desc {
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}
.worlds-setting-meta {
  display: inline-flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 4px;
}
.worlds-setting-meta__badge {
  display: inline-block;
  padding: 1px 6px;
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  line-height: 1.3;
  border-radius: var(--worlds-radius-pill);
  border: 1px solid var(--worlds-border);
  background: var(--worlds-bg-slot);
  color: var(--worlds-ink-muted);
}
.worlds-setting-meta__badge.is-cost {
  color: var(--worlds-info);
  background: var(--worlds-info-soft);
  border-color: var(--worlds-info);
}
.worlds-setting-meta__badge.is-pending {
  color: var(--worlds-warning);
  background: var(--worlds-warning-soft);
  border-color: var(--worlds-warning);
}
.worlds-setting-meta__refused,
.worlds-setting-meta__refused.is-refused {
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  color: var(--worlds-danger);
}
.worlds-game-menu__reset-btn {
  padding: 3px 8px;
  font: inherit;
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  color: var(--worlds-ink-muted);
  background: var(--worlds-bg-slot-empty);
  border: 1px solid var(--worlds-border-subtle);
  border-radius: var(--worlds-radius-sm);
  transition: color var(--worlds-motion-fast) var(--worlds-motion-ease),
              border-color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-game-menu__reset-btn:hover,
.worlds-game-menu__reset-btn:focus {
  color: var(--worlds-ink-strong);
  border-color: var(--worlds-border-accent);
}
/* Accessible Toggle Switch (worlds-game-menu.ts) */
.worlds-toggle {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  padding: 4px 10px 4px 6px;
  font: inherit;
  font-size: var(--worlds-font-size-sm);
  font-weight: 600;
  color: var(--worlds-ink-muted);
  background: var(--worlds-bg-slot-empty);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-pill);
  transition: background-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              border-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-toggle:hover:not(.is-disabled),
.worlds-toggle:focus:not(.is-disabled) {
  border-color: var(--worlds-border-accent);
  color: var(--worlds-ink);
}
.worlds-toggle.is-on,
.worlds-toggle[aria-checked="true"] {
  background: var(--worlds-accent-soft);
  border-color: var(--worlds-accent);
  color: var(--worlds-ink-strong);
}
.worlds-toggle.is-disabled {
  opacity: .52;
}
.worlds-toggle__track {
  position: relative;
  display: inline-block;
  width: 34px;
  height: 18px;
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-bg-recessed);
  border: 1px solid var(--worlds-border-strong);
  box-sizing: border-box;
  transition: background-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              border-color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-toggle.is-on .worlds-toggle__track,
.worlds-toggle[aria-checked="true"] .worlds-toggle__track {
  background: var(--worlds-accent);
  border-color: var(--worlds-accent-bright);
}
.worlds-toggle__thumb {
  position: absolute;
  top: 2px;
  left: 2px;
  width: 12px;
  height: 12px;
  border-radius: 50%;
  background: var(--worlds-ink-muted);
  transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease),
              background-color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-toggle.is-on .worlds-toggle__thumb,
.worlds-toggle[aria-checked="true"] .worlds-toggle__thumb {
  transform: translateX(16px);
  background: var(--worlds-bg-recessed);
}
.worlds-toggle__label {
  min-width: 2.2em;
  text-align: left;
}
/* Horizontal Quality Presets Bar (worlds-game-menu.ts) */
.worlds-presets {
  display: inline-flex;
  flex-wrap: wrap;
  gap: 6px;
}
.worlds-presets__btn {
  padding: 5px 12px;
  font: inherit;
  font-size: var(--worlds-font-size-sm);
  font-weight: 600;
  color: var(--worlds-ink-muted);
  background: var(--worlds-bg-slot);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
  transition: background-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              border-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-presets__btn:hover:not(.is-disabled),
.worlds-presets__btn:focus:not(.is-disabled) {
  color: var(--worlds-ink-strong);
  border-color: var(--worlds-border-accent);
  background: var(--worlds-bg-elevated);
}
.worlds-presets__btn.is-active,
.worlds-presets__btn[aria-pressed="true"] {
  color: var(--worlds-ink-strong);
  background: var(--worlds-accent-soft);
  border-color: var(--worlds-accent);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-presets__btn.is-disabled {
  opacity: .52;
}
/* Interactive Keybind Row & Clash Banner (worlds-game-menu.ts) */
.worlds-keybind {
  display: inline-flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
}
.worlds-keybind__slot {
  min-width: 6.2rem;
  padding: 5px 10px;
  font-family: var(--worlds-font-mono);
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  text-align: center;
  color: var(--worlds-accent-bright);
  background: var(--worlds-bg-slot);
  border: var(--worlds-border-width) solid var(--worlds-border-strong);
  border-bottom-width: 2px;
  border-radius: var(--worlds-radius-sm);
  transition: background-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              border-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              color var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-keybind__slot:hover:not(.is-disabled),
.worlds-keybind__slot:focus:not(.is-disabled) {
  border-color: var(--worlds-border-accent);
  background: var(--worlds-bg-elevated);
}
.worlds-keybind__slot.is-empty {
  color: var(--worlds-ink-muted);
  border-color: var(--worlds-border-subtle);
  background: var(--worlds-bg-slot-empty);
}
.worlds-keybind__slot.is-missing {
  color: var(--worlds-warning);
  border-color: var(--worlds-warning);
  background: var(--worlds-warning-soft);
}
.worlds-keybind__slot.is-listening {
  color: var(--worlds-ink-strong);
  background: var(--worlds-accent-soft);
  border-color: var(--worlds-accent-bright);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-keybind__slot.is-disabled {
  opacity: .52;
}
.worlds-keybind__manner {
  padding: 4px 8px;
  font: inherit;
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot-empty);
  border: 1px solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
}
.worlds-keybind__manner:hover,
.worlds-keybind__manner:focus {
  border-color: var(--worlds-border-accent);
}
.worlds-keybind-clash {
  display: flex;
  flex-direction: column;
  gap: var(--worlds-space-2);
  padding: 10px 14px;
  background: var(--worlds-warning-soft);
  border: var(--worlds-border-width) solid var(--worlds-warning);
  border-radius: var(--worlds-radius-md);
}
.worlds-keybind-clash__message {
  margin: 0;
  font-size: var(--worlds-font-size-sm);
  font-weight: 600;
  color: var(--worlds-ink-strong);
}
.worlds-keybind-clash__actions {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.worlds-game-menu__setting-control {
  display: flex;
  align-items: center;
  gap: 8px;
  justify-content: flex-end;
}
/* Custom-drawn skinnable range slider (renders identically in Servo 0.7.0 and Chromium) */
.worlds-game-menu__range,
.worlds-slider {
  position: relative;
  display: inline-flex;
  align-items: center;
  width: var(--worlds-slider-width, 11.5rem);
  height: var(--worlds-slider-height, 24px);
  padding: 0 9px;
  box-sizing: border-box;
  touch-action: none;
  user-select: none;
  outline: none;
}
.worlds-slider.is-disabled {
  opacity: .52;
  pointer-events: auto;
}
.worlds-slider__track {
  position: relative;
  width: 100%;
  height: var(--worlds-slider-track-height, 8px);
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-slider-track, var(--worlds-bg-recessed));
  border: 1px solid var(--worlds-slider-track-border, var(--worlds-border-strong));
  box-shadow: inset 0 1px 3px rgb(0 0 0 / .62);
  box-sizing: border-box;
}
.worlds-slider__fill {
  position: absolute;
  left: 0;
  top: 0;
  bottom: 0;
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-slider-fill, var(--worlds-accent));
  pointer-events: none;
}
.worlds-slider__thumb {
  position: absolute;
  top: 50%;
  width: var(--worlds-slider-thumb-size, 18px);
  height: var(--worlds-slider-thumb-size, 18px);
  transform: translate(-50%, -50%);
  border-radius: 50%;
  background: var(--worlds-slider-thumb, var(--worlds-accent-bright));
  border: 2px solid var(--worlds-slider-thumb-border, var(--worlds-bg-recessed));
  box-shadow: var(--worlds-shadow-sm), 0 0 0 1px var(--worlds-accent-border);
  box-sizing: border-box;
  pointer-events: none;
  transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease),
              box-shadow var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-slider:hover:not(.is-disabled) .worlds-slider__thumb,
.worlds-slider:focus:not(.is-disabled) .worlds-slider__thumb,
.worlds-slider.is-dragging .worlds-slider__thumb {
  transform: translate(-50%, -50%) scale(1.12);
  box-shadow: var(--worlds-shadow-glow), 0 0 0 2px var(--worlds-focus-ring);
}
.worlds-slider:focus:not(.is-disabled) .worlds-slider__track {
  border-color: var(--worlds-border-accent);
}
.worlds-game-menu__range-value {
  min-width: 3.4em;
  text-align: right;
  font-family: var(--worlds-font-mono);
  font-size: var(--worlds-font-size-sm);
  color: var(--worlds-accent-bright);
}
.worlds-game-menu__select {
  min-width: 11rem;
  padding: 5px 10px;
  font: inherit;
  font-size: var(--worlds-font-size-sm);
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot);
  border: 1px solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
}
.worlds-game-menu__slots {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.worlds-game-menu__slot {
  display: grid;
  grid-template-columns: 1fr auto;
  gap: 6px 12px;
  align-items: center;
  padding: 10px 14px;
  background: var(--worlds-bg-recessed);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-md);
}
.worlds-game-menu__slot.is-empty {
  border-style: dashed;
  color: var(--worlds-ink-muted);
}
.worlds-game-menu__slot-title {
  margin: 0;
  font-weight: 700;
  color: var(--worlds-ink-strong);
  display: flex;
  align-items: center;
  gap: 8px;
}
.worlds-game-menu__slot-tag {
  padding: 1px 6px;
  font-size: var(--worlds-font-size-xs);
  font-weight: 700;
  border-radius: var(--worlds-radius-sm);
  background: var(--worlds-info-soft);
  color: var(--worlds-info);
  border: 1px solid var(--worlds-info);
}
.worlds-game-menu__slot-tag.is-manual {
  background: var(--worlds-accent-soft);
  color: var(--worlds-accent-bright);
  border-color: var(--worlds-accent);
}
.worlds-game-menu__slot-meta {
  margin: 2px 0 0;
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}
.worlds-game-menu__slot-acts {
  display: flex;
  gap: 6px;
}
.worlds-game-menu__controls-group {
  margin-bottom: var(--worlds-space-3);
}
.worlds-game-menu__controls-title {
  margin: 0 0 6px;
  font-size: var(--worlds-font-size-sm);
  text-transform: uppercase;
  letter-spacing: .06em;
  color: var(--worlds-accent);
}
.worlds-game-menu__controls-row {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 12px;
  padding: 6px 10px;
  border-bottom: 1px solid var(--worlds-border-subtle);
  font-size: var(--worlds-font-size-sm);
}
.worlds-game-menu__kbd {
  display: inline-block;
  padding: 2px 7px;
  font-family: var(--worlds-font-mono);
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  color: var(--worlds-accent-bright);
  background: var(--worlds-bg-slot);
  border: 1px solid var(--worlds-border-strong);
  border-bottom-width: 2px;
  border-radius: var(--worlds-radius-sm);
}
.worlds-game-menu__foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--worlds-space-3);
  padding-top: var(--worlds-space-2);
  border-top: 1px solid var(--worlds-border-subtle);
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}
.worlds-game-menu__confirm {
  position: fixed;
  inset: 0;
  z-index: var(--worlds-z-modal);
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--worlds-bg-scrim);
}
.worlds-game-menu__confirm-box {
  width: min(28rem, 90vw);
  padding: var(--worlds-space-4) var(--worlds-space-5);
  box-sizing: border-box;
  background: var(--worlds-bg-panel);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-md);
  box-shadow: var(--worlds-shadow-lg);
  display: flex;
  flex-direction: column;
  gap: var(--worlds-space-3);
}
.worlds-game-menu__confirm-title {
  margin: 0;
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-lg);
  color: var(--worlds-ink-strong);
}
.worlds-game-menu__confirm-body {
  margin: 0;
  color: var(--worlds-ink-muted);
  font-size: var(--worlds-font-size-sm);
}
.worlds-game-menu__confirm-acts {
  display: flex;
  justify-content: flex-end;
  gap: 8px;
}

/* Shared cycler, stepper, select-list defaults inside Worlds screens */
:where(.worlds-cycler, .worlds-stepper) {
  display: inline-flex;
  align-items: center;
  gap: 6px;
}
:where(.worlds-cycler-step, .worlds-stepper-step) {
  width: 2em;
  height: 2em;
  padding: 0;
  font: inherit;
  font-weight: 700;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot);
  border: 1px solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
}
:where(.worlds-cycler-step, .worlds-stepper-step):hover:not(:disabled),
:where(.worlds-cycler-step, .worlds-stepper-step):focus:not(:disabled) {
  background: var(--worlds-bg-elevated);
  border-color: var(--worlds-border-accent);
}
:where(.worlds-cycler-step, .worlds-stepper-step):disabled {
  opacity: .42;
}
:where(.worlds-cycler-value) {
  min-width: 8.5em;
  padding: 4px 10px;
  text-align: center;
  font-weight: 600;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot-empty);
  border: 1px solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
}
:where(.worlds-stepper input[type="number"]) {
  width: 4em;
  padding: 4px 6px;
  text-align: center;
  font: inherit;
  font-weight: 600;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot-empty);
  border: 1px solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
}
.worlds-select-list {
  position: fixed;
  z-index: var(--worlds-z-modal);
  margin: 0;
  padding: 4px;
  box-sizing: border-box;
  overflow-y: auto;
  background: var(--worlds-bg-panel);
  color: var(--worlds-ink);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-md);
  box-shadow: var(--worlds-shadow-lg);
  font-family: var(--worlds-font-body);
  font-size: var(--worlds-font-size-sm);
}
.worlds-select-list::backdrop {
  background: transparent;
}
.worlds-select-group {
  padding: 5px 8px 2px;
  font-size: var(--worlds-font-size-xs);
  font-weight: 700;
  letter-spacing: .05em;
  text-transform: uppercase;
  color: var(--worlds-accent);
}
.worlds-select-option {
  padding: 6px 10px;
  border-radius: var(--worlds-radius-sm);
}
.worlds-select-option:hover,
.worlds-select-option:focus {
  background: var(--worlds-bg-elevated);
  outline: none;
}
.worlds-select-option[aria-selected="true"] {
  background: var(--worlds-accent-soft);
  color: var(--worlds-ink-strong);
  font-weight: 600;
}
.worlds-select-option[aria-disabled="true"] {
  opacity: .48;
}

/* Character Sheet (worlds-character.ts) */
.worlds-character[hidden],
.worlds-character [hidden] {
  display: none !important;
}
.worlds-character {
  position: fixed;
  inset: 0;
  z-index: var(--worlds-z-panel);
  display: flex;
  justify-content: center;
  align-items: center;
  padding: var(--worlds-space-4);
  box-sizing: border-box;
  background: var(--worlds-bg-scrim);
  color: var(--worlds-ink);
  font-family: var(--worlds-font-body);
  font-size: var(--worlds-font-size-md);
  line-height: var(--worlds-line-height);
  pointer-events: auto;
  user-select: none;
}
.worlds-character__panel {
  width: min(64rem, 94vw);
  max-height: min(90vh, 52rem);
  display: flex;
  flex-direction: column;
  gap: var(--worlds-space-3);
  padding: var(--worlds-space-4) var(--worlds-space-5);
  box-sizing: border-box;
  background: var(--worlds-bg-panel);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-lg);
  box-shadow: var(--worlds-shadow-lg);
  overflow: hidden;
}
.worlds-character__head {
  display: flex;
  align-items: center;
  gap: var(--worlds-space-3);
  padding-bottom: var(--worlds-space-2);
  border-bottom: 1px solid var(--worlds-border-subtle);
}
.worlds-character__portrait {
  width: var(--worlds-portrait-size, 64px);
  height: var(--worlds-portrait-size, 64px);
  flex: 0 0 auto;
  border-radius: var(--worlds-radius-md);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  background: var(--worlds-bg-recessed);
  box-shadow: var(--worlds-shadow-sm);
  overflow: hidden;
  box-sizing: border-box;
}
.worlds-character__portrait-img {
  width: 100%;
  height: 100%;
  display: block;
  object-fit: cover;
  pointer-events: none;
}
.worlds-character__identity {
  flex: 1;
  min-width: 0;
}
.worlds-character__name {
  margin: 0;
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-xl);
  color: var(--worlds-accent-bright);
}
.worlds-character__meta {
  margin: 2px 0 0;
  font-size: var(--worlds-font-size-sm);
  color: var(--worlds-ink-muted);
}
.worlds-character__body {
  position: relative;
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  padding-right: 14px;
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--worlds-space-3);
}
@media (max-width: 960px) {
  .worlds-character__body {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
@media (max-width: 680px) {
  .worlds-character__body {
    grid-template-columns: 1fr;
  }
}
.worlds-character__card {
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding: var(--worlds-space-3);
  background: var(--worlds-bg-recessed);
  border: 1px solid var(--worlds-border-subtle);
  border-radius: var(--worlds-radius-md);
}
.worlds-character__card-title {
  margin: 0;
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-md);
  color: var(--worlds-accent);
  border-bottom: 1px solid var(--worlds-border-subtle);
  padding-bottom: 4px;
}
.worlds-character__vital {
  display: flex;
  flex-direction: column;
  gap: 3px;
}
.worlds-character__vital-head {
  display: flex;
  justify-content: space-between;
  font-size: var(--worlds-font-size-sm);
}
.worlds-character__bar {
  height: 8px;
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-bg-slot-empty);
  border: 1px solid var(--worlds-border-subtle);
  overflow: hidden;
}
.worlds-character__bar-fill {
  height: 100%;
  background: var(--worlds-accent);
  transition: width var(--worlds-motion-normal) var(--worlds-motion-ease);
}
.worlds-character__bar.is-health .worlds-character__bar-fill { background: var(--worlds-danger); }
.worlds-character__bar.is-stamina .worlds-character__bar-fill { background: var(--worlds-success); }
.worlds-character__bar.is-warn .worlds-character__bar-fill { background: var(--worlds-warning); }
.worlds-character__bar.is-info .worlds-character__bar-fill { background: var(--worlds-info); }
.worlds-character__stat-row {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 8px;
  padding: 4px 6px;
  border-radius: var(--worlds-radius-sm);
  border-bottom: 1px solid var(--worlds-border-subtle);
  font-size: var(--worlds-font-size-sm);
}
.worlds-character__stat-value {
  font-family: var(--worlds-font-mono);
  font-weight: 700;
  color: var(--worlds-ink-strong);
}
.worlds-character__stat-mod.is-pos { color: var(--worlds-success); }
.worlds-character__stat-mod.is-neg { color: var(--worlds-danger); }
.worlds-character__gear-slot {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 8px 10px;
  background: var(--worlds-bg-slot);
  border: 1px solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
  color: var(--worlds-ink);
  font: inherit;
  text-align: left;
}
.worlds-character__gear-slot.is-empty {
  background: var(--worlds-bg-slot-empty);
  border-style: dashed;
  color: var(--worlds-ink-muted);
}
.worlds-character__gear-slot:hover,
.worlds-character__gear-slot:focus {
  border-color: var(--worlds-border-accent);
}
.worlds-character__effect {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: 7px 9px;
  border-radius: var(--worlds-radius-sm);
  border: 1px solid var(--worlds-border-subtle);
  background: var(--worlds-bg-slot-empty);
  font-size: var(--worlds-font-size-sm);
}
.worlds-character__effect.is-buff {
  border-left: 3px solid var(--worlds-success);
}
.worlds-character__effect.is-ailment {
  border-left: 3px solid var(--worlds-danger);
}
.worlds-character__effect.is-need {
  border-left: 3px solid var(--worlds-warning);
}
.worlds-character__effect-head {
  display: flex;
  justify-content: space-between;
  gap: 8px;
  font-weight: 600;
}
.worlds-character__effect-note {
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}
.worlds-character__foot {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: var(--worlds-space-3);
  padding-top: var(--worlds-space-2);
  border-top: 1px solid var(--worlds-border-subtle);
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}

/* Uniform Square Hotbar Sockets (worlds-hotbar.ts) */
.worlds-hotbar .rows {
  display: flex;
  flex-direction: column;
  gap: var(--worlds-hotbar-gap, 6px);
  align-items: flex-start;
}
.worlds-hotbar .row {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.worlds-hotbar .places {
  display: flex;
  flex-wrap: nowrap;
  align-items: center;
  justify-content: flex-start;
  gap: var(--worlds-hotbar-gap, 6px);
}
.worlds-hotbar .place {
  position: relative;
  flex: 0 0 var(--worlds-hotbar-slot-size, 56px);
  width: var(--worlds-hotbar-slot-size, 56px);
  height: var(--worlds-hotbar-slot-size, 56px);
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  overflow: hidden;
  padding: 4px;
  background: var(--worlds-bg-slot);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
  color: var(--worlds-ink);
  transition: border-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              box-shadow var(--worlds-motion-fast) var(--worlds-motion-ease),
              transform var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-hotbar .place.empty {
  background: var(--worlds-bg-slot-empty);
  border-color: var(--worlds-border-subtle);
}
.worlds-hotbar .place.chosen,
.worlds-hotbar .place.active,
.worlds-hotbar .place.under {
  border-color: var(--worlds-border-accent);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-hotbar .place.takes {
  border-color: var(--worlds-success);
}
.worlds-hotbar .place.cannot {
  border-color: var(--worlds-danger);
}
.worlds-hotbar .place.is-pulsing {
  transform: scale(0.94);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-hotbar .place .label {
  position: absolute;
  top: 3px;
  left: 4px;
  font-family: var(--worlds-font-mono);
  font-size: var(--worlds-font-size-xs);
  line-height: 1;
  color: var(--worlds-accent-bright);
  text-shadow: var(--worlds-text-shadow);
  z-index: 2;
  pointer-events: none;
}
.worlds-hotbar .place .picture {
  width: 72%;
  height: 72%;
  object-fit: contain;
  display: block;
}
.worlds-hotbar .place .text {
  font-size: var(--worlds-font-size-xs);
  line-height: 1.1;
  text-align: center;
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.worlds-hotbar .place .count {
  position: absolute;
  right: 4px;
  bottom: 3px;
  font-family: var(--worlds-font-mono);
  font-size: var(--worlds-font-size-xs);
  font-weight: 700;
  line-height: 1;
  padding: 1px 3px;
  border-radius: var(--worlds-radius-sm);
  background: rgb(8 10 12 / .78);
  color: var(--worlds-ink-strong);
  z-index: 2;
  pointer-events: none;
}
.worlds-hotbar .place .cooldown {
  position: absolute;
  left: 0;
  right: 0;
  bottom: 0;
  background: rgb(6 10 14 / .62);
  pointer-events: none;
  z-index: 1;
}
.worlds-hotbar.is-compact .place {
  padding: 3px;
}
.worlds-hotbar.is-compact .place.pictured .picture {
  width: 78%;
  height: 78%;
}
.worlds-hotbar.is-compact .place.pictured .text,
.worlds-hotbar.is-compact .place.drawn .text {
  display: none;
}

/* High-Density Unnumbered CRPG Inventory Grid (worlds-pack.ts) */
.worlds-pack.no-marks .place .mark {
  display: none !important;
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .places {
  display: grid;
  gap: var(--worlds-pack-gap, 6px);
  align-content: start;
  justify-content: start;
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place {
  position: relative;
  width: var(--worlds-pack-slot-size, 54px);
  height: var(--worlds-pack-slot-size, 54px);
  aspect-ratio: 1 / 1;
  box-sizing: border-box;
  padding: 3px;
  display: flex;
  align-items: center;
  justify-content: center;
  overflow: hidden;
  background: var(--worlds-bg-slot);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.empty {
  background: var(--worlds-bg-slot-empty);
  border-color: var(--worlds-border-subtle);
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.chosen {
  border-color: var(--worlds-border-accent);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place .picture {
  width: 82%;
  height: 82%;
  object-fit: contain;
  display: block;
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place .about,
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.pictured .text,
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.drawn .text {
  display: none;
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place .text {
  font-size: var(--worlds-font-size-xs);
  line-height: 1.1;
  text-align: center;
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place .count {
  position: absolute;
  right: 3px;
  bottom: 2px;
  font-family: var(--worlds-font-mono);
  font-size: var(--worlds-font-size-xs);
  font-weight: 700;
  line-height: 1;
  padding: 1px 3px;
  border-radius: var(--worlds-radius-sm);
  background: rgb(8 10 12 / .8);
  color: var(--worlds-ink-strong);
  pointer-events: none;
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place[data-rarity]::after {
  content: '';
  position: absolute;
  top: 2px;
  right: 2px;
  width: 7px;
  height: 7px;
  border-radius: 50%;
  pointer-events: none;
  background: var(--worlds-border-strong);
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place[data-rarity="uncommon"]::after {
  background: var(--worlds-success);
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place[data-rarity="rare"]::after {
  background: var(--worlds-info);
}
.worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place[data-rarity="unique"]::after {
  background: var(--worlds-accent-bright);
  box-shadow: 0 0 6px var(--worlds-accent);
}

/* Radial Menu Ornament Layers (worlds-commands.ts) */
.worlds-commands .ring-bezel {
  position: absolute;
  inset: 0;
  border-radius: 50%;
  border: 2px solid var(--worlds-accent-border);
  box-shadow: inset 0 0 18px rgb(0 0 0 / .45), var(--worlds-shadow-md);
  background-position: center;
  background-repeat: no-repeat;
  background-size: contain;
  pointer-events: none;
}
.worlds-commands .ring-medallion {
  position: absolute;
  left: 50%;
  top: 50%;
  width: 32%;
  height: 32%;
  transform: translate(-50%, -50%);
  border-radius: 50%;
  background: var(--worlds-bg-panel);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  box-shadow: var(--worlds-shadow-md);
  background-position: center;
  background-repeat: no-repeat;
  background-size: contain;
  pointer-events: none;
}
.worlds-commands .ring-pointer {
  position: absolute;
  inset: 0;
  pointer-events: none;
  transform-origin: 50% 50%;
  transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-commands .ring-pointer[hidden] {
  display: none !important;
}
.worlds-commands .ring-pointer::after {
  content: '';
  position: absolute;
  left: 50%;
  top: 28%;
  width: 0;
  height: 0;
  transform: translate(-50%, -50%);
  border-left: 7px solid transparent;
  border-right: 7px solid transparent;
  border-bottom: 11px solid var(--worlds-accent-bright);
  filter: drop-shadow(0 0 4px rgb(0 0 0 / .7));
}

/* Gameplay Vitals HUD (worlds-vitals.ts) */
@keyframes worlds-vital-pulse {
  0%, 100% {
    opacity: 1;
  }
  50% {
    opacity: .62;
  }
}
.worlds-vitals[hidden],
.worlds-vitals [hidden] {
  display: none !important;
}
.worlds-vitals {
  position: fixed;
  z-index: var(--worlds-z-hud);
  pointer-events: none;
  user-select: none;
  font-family: var(--worlds-font-body);
  font-size: var(--worlds-font-size-sm);
  line-height: 1.3;
  color: var(--worlds-ink);
}
.worlds-vitals.is-bottom-left {
  left: var(--worlds-space-4);
  bottom: var(--worlds-space-4);
}
.worlds-vitals.is-top-left {
  left: var(--worlds-space-4);
  top: var(--worlds-space-4);
}
.worlds-vitals.is-bottom-center {
  left: 50%;
  bottom: var(--worlds-space-4);
  transform: translateX(-50%);
}
.worlds-vitals__frame {
  display: flex;
  align-items: center;
  gap: var(--worlds-space-3);
  padding: var(--worlds-space-2) var(--worlds-space-3);
  background: var(--worlds-bg-panel);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-md);
  box-shadow: var(--worlds-shadow-md);
}
.worlds-vitals.is-compact .worlds-vitals__frame {
  padding: 6px 10px;
  gap: var(--worlds-space-2);
}
.worlds-vitals__portrait {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 3px;
  flex: 0 0 auto;
}
.worlds-vitals__portrait-img {
  width: 44px;
  height: 44px;
  display: block;
  object-fit: cover;
  border-radius: var(--worlds-radius-sm);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  background: var(--worlds-bg-recessed);
}
.worlds-vitals.is-compact .worlds-vitals__portrait-img {
  width: 34px;
  height: 34px;
}
.worlds-vitals__caption {
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-accent-bright);
  text-shadow: var(--worlds-text-shadow);
}
.worlds-vitals__content {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 12.5rem;
}
.worlds-vitals.is-compact .worlds-vitals__content {
  min-width: 10rem;
  gap: 4px;
}
.worlds-vitals__gauges {
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.worlds-vitals.is-compact .worlds-vitals__gauges {
  gap: 4px;
}
.worlds-vitals__gauge {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.worlds-vitals__gauge-head {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 8px;
}
.worlds-vitals__label {
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  color: var(--worlds-ink);
  text-shadow: var(--worlds-text-shadow);
}
.worlds-vitals__value {
  font-family: var(--worlds-font-mono);
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  color: var(--worlds-ink-muted);
  text-shadow: var(--worlds-text-shadow);
}
.worlds-vitals__track {
  position: relative;
  height: 9px;
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-bg-recessed);
  border: 1px solid var(--worlds-border);
  overflow: hidden;
  box-sizing: border-box;
}
.worlds-vitals.is-compact .worlds-vitals__track {
  height: 7px;
}
.worlds-vitals__fill {
  height: 100%;
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-accent);
  transition: width var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-vitals__gauge[data-tone="health"] .worlds-vitals__fill {
  background: var(--worlds-vital-health, var(--worlds-danger));
}
.worlds-vitals__gauge[data-tone="stamina"] .worlds-vitals__fill {
  background: var(--worlds-vital-stamina, var(--worlds-success));
}
.worlds-vitals__gauge[data-tone="sustenance"] .worlds-vitals__fill {
  background: var(--worlds-vital-sustenance, var(--worlds-warning));
}
.worlds-vitals__gauge[data-tone="warmth"] .worlds-vitals__fill {
  background: var(--worlds-vital-warmth, var(--worlds-info));
}
.worlds-vitals__gauge[data-tone="air"] .worlds-vitals__fill {
  background: var(--worlds-vital-air, var(--worlds-info));
}
.worlds-vitals__gauge[data-tone="mana"] .worlds-vitals__fill {
  background: var(--worlds-vital-mana, var(--worlds-accent));
}
.worlds-vitals__gauge.is-draining .worlds-vitals__track {
  border-color: var(--worlds-accent-bright);
}
.worlds-vitals__gauge.is-low .worlds-vitals__track,
.worlds-vitals__gauge.is-exhausted .worlds-vitals__track {
  border-color: var(--worlds-danger);
}
.worlds-vitals__gauge.is-low .worlds-vitals__fill,
.worlds-vitals__gauge.is-exhausted .worlds-vitals__fill {
  animation: worlds-vital-pulse calc(1100ms * var(--worlds-motion-scale)) ease-in-out infinite;
}
.worlds-vitals__gauge.is-exhausted .worlds-vitals__fill {
  filter: saturate(0.45) brightness(0.85);
}
[data-worlds-motion="reduced"] .worlds-vitals__gauge.is-low .worlds-vitals__fill,
[data-worlds-motion="reduced"] .worlds-vitals__gauge.is-exhausted .worlds-vitals__fill {
  animation: none;
}
@media (prefers-reduced-motion: reduce) {
  :root:not([data-worlds-motion="normal"]) .worlds-vitals__gauge.is-low .worlds-vitals__fill,
  :root:not([data-worlds-motion="normal"]) .worlds-vitals__gauge.is-exhausted .worlds-vitals__fill {
    animation: none;
  }
}
.worlds-vitals__effects {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
}
.worlds-vitals__effect {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 2px 7px;
  font-size: var(--worlds-font-size-xs);
  font-weight: 600;
  border-radius: var(--worlds-radius-pill);
  border: 1px solid var(--worlds-border);
  background: var(--worlds-bg-slot);
  color: var(--worlds-ink);
}
.worlds-vitals__effect.is-buff {
  border-color: var(--worlds-success);
  background: var(--worlds-success-soft);
  color: var(--worlds-ink-strong);
}
.worlds-vitals__effect.is-ailment {
  border-color: var(--worlds-danger);
  background: var(--worlds-danger-soft);
  color: var(--worlds-ink-strong);
}
.worlds-vitals__effect.is-need {
  border-color: var(--worlds-warning);
  background: var(--worlds-warning-soft);
  color: var(--worlds-ink-strong);
}
.worlds-vitals__effect-badge {
  font-family: var(--worlds-font-mono);
  font-size: var(--worlds-font-size-xs);
  opacity: .88;
}

/* Overland Travel HUD (worlds-travel.ts) */
.worlds-travel[hidden],
.worlds-travel [hidden] {
  display: none !important;
}
.worlds-travel {
  position: fixed;
  inset: 0;
  z-index: var(--worlds-z-panel);
  pointer-events: none;
  color: var(--worlds-ink);
  font-family: var(--worlds-font-body);
  font-size: var(--worlds-font-size-sm);
  line-height: var(--worlds-line-height);
  user-select: none;
}
.worlds-travel__canvas-hit {
  position: fixed;
  inset: 0;
  pointer-events: auto;
  touch-action: none;
  cursor: crosshair;
}
.worlds-travel__canvas-hit.is-dragging {
  cursor: grabbing;
}
.worlds-travel__route-svg {
  position: fixed;
  inset: 0;
  width: 100%;
  height: 100%;
  pointer-events: none;
  overflow: visible;
}
.worlds-travel__route-line {
  fill: none;
  stroke-linecap: round;
  stroke-linejoin: round;
  vector-effect: non-scaling-stroke;
}
.worlds-travel__route-line.is-active {
  stroke: var(--worlds-travel-route-active);
  stroke-width: 3.5;
  stroke-dasharray: 10 6;
  filter: drop-shadow(0 2px 4px rgb(0 0 0 / .85));
}
.worlds-travel__route-line.is-preview {
  stroke: var(--worlds-travel-route-preview);
  stroke-width: 2.6;
  stroke-dasharray: 5 6;
  opacity: .92;
  filter: drop-shadow(0 2px 4px rgb(0 0 0 / .85));
}
.worlds-travel__route-goal.is-active {
  fill: var(--worlds-travel-route-active);
  stroke: var(--worlds-bg-recessed);
  stroke-width: 2;
}
.worlds-travel__route-goal.is-preview {
  fill: var(--worlds-travel-route-preview);
  stroke: var(--worlds-bg-recessed);
  stroke-width: 2;
}
.worlds-travel__markers {
  position: fixed;
  inset: 0;
  pointer-events: none;
}
.worlds-travel__party-pin {
  position: absolute;
  transform: translate(-50%, -100%);
  display: inline-flex;
  align-items: center;
  gap: 5px;
  padding: 3px 8px;
  background: var(--worlds-travel-surface-strong);
  border: 2px solid var(--worlds-accent-bright);
  border-radius: var(--worlds-radius-pill);
  box-shadow: var(--worlds-shadow-glow), var(--worlds-shadow-md);
  color: var(--worlds-ink-strong);
  font-weight: 700;
  font-size: var(--worlds-font-size-xs);
  pointer-events: none;
}
.worlds-travel__party-arrow {
  display: inline-block;
  width: 0;
  height: 0;
  border-left: 5px solid transparent;
  border-right: 5px solid transparent;
  border-bottom: 9px solid var(--worlds-accent-bright);
}
.worlds-travel__party-icon {
  width: 18px;
  height: 18px;
  object-fit: contain;
}
.worlds-travel__marker {
  position: absolute;
  transform: translate(-50%, -100%);
  pointer-events: auto;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 4px 8px;
  background: var(--worlds-travel-marker-bg);
  color: var(--worlds-ink);
  border: var(--worlds-border-width) solid var(--worlds-travel-marker-border);
  border-radius: var(--worlds-radius-sm);
  box-shadow: var(--worlds-shadow-sm);
  font: inherit;
  font-size: var(--worlds-font-size-xs);
  white-space: nowrap;
  cursor: pointer;
  transition: border-color var(--worlds-motion-fast) var(--worlds-motion-ease),
              transform var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-travel__marker:hover,
.worlds-travel__marker:focus,
.worlds-travel__marker.is-selected,
.worlds-travel__marker.is-highlighted {
  border-color: var(--worlds-accent-bright);
  box-shadow: var(--worlds-shadow-glow), var(--worlds-shadow-md);
  z-index: 4;
}
.worlds-travel__marker.is-party[data-disposition="hostile"] {
  border-color: var(--worlds-travel-hostile);
}
.worlds-travel__marker.is-party[data-disposition="friendly"] {
  border-color: var(--worlds-travel-friendly);
}
.worlds-travel__marker.is-stale {
  opacity: .68;
  border-style: dashed;
}
.worlds-travel__marker-icon {
  width: 22px;
  height: 22px;
  object-fit: contain;
  flex: none;
}
.worlds-travel__marker-dot {
  width: 9px;
  height: 9px;
  border-radius: 50%;
  background: var(--worlds-accent);
  flex: none;
}
.worlds-travel__marker[data-disposition="hostile"] .worlds-travel__marker-dot {
  background: var(--worlds-travel-hostile);
}
.worlds-travel__marker[data-disposition="friendly"] .worlds-travel__marker-dot {
  background: var(--worlds-travel-friendly);
}
.worlds-travel__marker-label {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  line-height: 1.15;
}
.worlds-travel__marker-name {
  font-weight: 700;
  color: var(--worlds-ink-strong);
}
.worlds-travel__marker-sub {
  font-family: var(--worlds-font-mono);
  font-size: calc(0.68rem * var(--worlds-text-scale));
  color: var(--worlds-ink-muted);
}
.worlds-travel__top {
  position: fixed;
  top: var(--worlds-space-3);
  left: var(--worlds-space-3);
  right: var(--worlds-space-3);
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: var(--worlds-space-3);
  padding: 10px 14px;
  background: var(--worlds-travel-surface-strong);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-md);
  box-shadow: var(--worlds-shadow-md);
  pointer-events: auto;
}
.worlds-travel__info {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 11rem;
}
.worlds-travel__title {
  margin: 0;
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-lg);
  color: var(--worlds-accent-bright);
  letter-spacing: .02em;
}
.worlds-travel__meta {
  display: flex;
  flex-wrap: wrap;
  gap: 6px 10px;
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}
.worlds-travel__clock {
  font-family: var(--worlds-font-mono);
  color: var(--worlds-ink-strong);
  font-weight: 600;
}
.worlds-travel__controls {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 12px 18px;
}
.worlds-travel__speed-group,
.worlds-travel__pace-group {
  display: flex;
  align-items: center;
  gap: 6px;
}
.worlds-travel__control-label {
  font-size: var(--worlds-font-size-xs);
  text-transform: uppercase;
  letter-spacing: .06em;
  color: var(--worlds-ink-muted);
  font-weight: 700;
}
.worlds-travel__speed-bar,
.worlds-travel__pace-bar {
  display: inline-flex;
  gap: 4px;
}
.worlds-travel__pace-hint {
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
  max-width: 16rem;
}
.worlds-travel__chip {
  padding: 5px 10px;
  font: inherit;
  font-size: var(--worlds-font-size-xs);
  font-weight: 700;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
  cursor: pointer;
}
.worlds-travel__chip:hover,
.worlds-travel__chip:focus {
  border-color: var(--worlds-accent-bright);
  color: var(--worlds-ink-strong);
}
.worlds-travel__chip.is-active,
.worlds-travel__chip[aria-pressed="true"] {
  background: var(--worlds-accent-soft);
  border-color: var(--worlds-accent-bright);
  color: var(--worlds-ink-strong);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-travel__gauges {
  display: flex;
  align-items: center;
  gap: 10px;
}
.worlds-travel__gauge {
  min-width: 7rem;
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.worlds-travel__gauge-head {
  display: flex;
  justify-content: space-between;
  gap: 8px;
  font-size: var(--worlds-font-size-xs);
}
.worlds-travel__gauge-label {
  color: var(--worlds-ink-muted);
  font-weight: 600;
}
.worlds-travel__gauge-value {
  font-family: var(--worlds-font-mono);
  color: var(--worlds-ink-strong);
}
.worlds-travel__gauge-track {
  height: 7px;
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-bg-recessed);
  border: 1px solid var(--worlds-border);
  overflow: hidden;
}
.worlds-travel__gauge-fill {
  height: 100%;
  background: var(--worlds-accent);
  transition: width var(--worlds-motion-fast) var(--worlds-motion-ease);
}
.worlds-travel__gauge[data-tone="stamina"] .worlds-travel__gauge-fill {
  background: var(--worlds-vital-stamina);
}
.worlds-travel__gauge[data-tone="health"] .worlds-travel__gauge-fill {
  background: var(--worlds-vital-health);
}
.worlds-travel__gauge[data-tone="sustenance"] .worlds-travel__gauge-fill {
  background: var(--worlds-vital-sustenance);
}
.worlds-travel__gauge.is-low .worlds-travel__gauge-track {
  border-color: var(--worlds-danger);
}
.worlds-travel__rail {
  position: fixed;
  top: 90px;
  bottom: 132px;
  width: min(17.5rem, 23vw);
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: 10px;
  box-sizing: border-box;
  background: var(--worlds-travel-surface);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-md);
  box-shadow: var(--worlds-shadow-md);
  overflow-y: auto;
  pointer-events: auto;
}
.worlds-travel__rail.is-left {
  left: var(--worlds-space-3);
}
.worlds-travel__rail.is-right {
  right: var(--worlds-space-3);
}
.worlds-travel__rail-title {
  padding-bottom: 4px;
  border-bottom: 1px solid var(--worlds-border-subtle);
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-xs);
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: .08em;
  color: var(--worlds-accent-bright);
}
.worlds-travel__landmarks,
.worlds-travel__spotted {
  display: flex;
  flex-direction: column;
  gap: 5px;
}
.worlds-travel__landmark {
  display: grid;
  grid-template-columns: 1.4rem 1fr auto;
  align-items: center;
  gap: 6px;
  padding: 6px 8px;
  text-align: left;
  font: inherit;
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot);
  border: 1px solid var(--worlds-border-subtle);
  border-radius: var(--worlds-radius-sm);
  cursor: pointer;
}
.worlds-travel__landmark:hover,
.worlds-travel__landmark:focus,
.worlds-travel__landmark.is-selected {
  border-color: var(--worlds-accent-bright);
  background: var(--worlds-accent-soft);
  color: var(--worlds-ink-strong);
}
.worlds-travel__landmark-badge {
  color: var(--worlds-accent-bright);
  text-align: center;
}
.worlds-travel__landmark-name {
  font-weight: 600;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.worlds-travel__landmark-dist {
  font-family: var(--worlds-font-mono);
  color: var(--worlds-ink-muted);
}
.worlds-travel__empty {
  margin: 4px 0;
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
  font-style: italic;
}
.worlds-travel__party-card {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 8px;
  background: var(--worlds-bg-recessed);
  border: 1px solid var(--worlds-border);
  border-left: 3px solid var(--worlds-travel-neutral);
  border-radius: var(--worlds-radius-sm);
}
.worlds-travel__party-card[data-disposition="friendly"] {
  border-left-color: var(--worlds-travel-friendly);
}
.worlds-travel__party-card[data-disposition="hostile"] {
  border-left-color: var(--worlds-travel-hostile);
}
.worlds-travel__party-card.is-stale {
  opacity: .72;
}
.worlds-travel__party-card-head {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 5px;
}
.worlds-travel__party-card-icon {
  width: 22px;
  height: 22px;
  object-fit: contain;
}
.worlds-travel__party-card-name {
  color: var(--worlds-ink-strong);
  font-size: var(--worlds-font-size-xs);
}
.worlds-travel__disposition-badge {
  display: inline-block;
  padding: 1px 6px;
  border-radius: var(--worlds-radius-pill);
  font-size: calc(0.68rem * var(--worlds-text-scale));
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: .05em;
  border: 1px solid var(--worlds-travel-neutral);
  color: var(--worlds-travel-neutral);
  background: var(--worlds-warning-soft);
}
.worlds-travel__disposition-badge[data-disposition="friendly"] {
  border-color: var(--worlds-travel-friendly);
  color: var(--worlds-travel-friendly);
  background: var(--worlds-success-soft);
}
.worlds-travel__disposition-badge[data-disposition="hostile"] {
  border-color: var(--worlds-travel-hostile);
  color: var(--worlds-travel-hostile);
  background: var(--worlds-danger-soft);
}
.worlds-travel__party-card-meta,
.worlds-travel__party-card-detail {
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}
.worlds-travel__party-card-status {
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink);
}
.worlds-travel__party-card-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  margin-top: 2px;
}
.worlds-travel__mini-btn {
  padding: 3px 8px;
  font: inherit;
  font-size: calc(0.72rem * var(--worlds-text-scale));
  font-weight: 700;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot);
  border: 1px solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
  cursor: pointer;
}
.worlds-travel__mini-btn:hover:not(:disabled),
.worlds-travel__mini-btn:focus:not(:disabled) {
  border-color: var(--worlds-accent-bright);
  color: var(--worlds-ink-strong);
}
.worlds-travel__mini-btn[data-tone="danger"] {
  border-color: var(--worlds-danger);
}
.worlds-travel__mini-btn[data-tone="primary"] {
  border-color: var(--worlds-accent);
  background: var(--worlds-accent-soft);
}
.worlds-travel__bottom {
  position: fixed;
  left: var(--worlds-space-3);
  right: var(--worlds-space-3);
  bottom: var(--worlds-space-3);
  display: grid;
  grid-template-columns: 1fr auto;
  grid-template-areas:
    "route actions"
    "status status"
    "keys keys";
  gap: 8px 16px;
  align-items: center;
  padding: 10px 16px;
  background: var(--worlds-travel-surface-strong);
  border: var(--worlds-border-width) solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-md);
  box-shadow: var(--worlds-shadow-lg);
  pointer-events: auto;
}
.worlds-travel__route-card {
  grid-area: route;
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
.worlds-travel__route-head {
  display: flex;
  align-items: center;
  gap: 8px;
}
.worlds-travel__route-kind {
  padding: 1px 7px;
  border-radius: var(--worlds-radius-pill);
  font-size: calc(0.68rem * var(--worlds-text-scale));
  font-weight: 700;
  text-transform: uppercase;
  letter-spacing: .06em;
  background: var(--worlds-accent-soft);
  border: 1px solid var(--worlds-accent);
  color: var(--worlds-accent-bright);
}
.worlds-travel__route-kind.is-preview {
  background: var(--worlds-info-soft);
  border-color: var(--worlds-info);
  color: var(--worlds-travel-route-preview);
}
.worlds-travel__route-dest {
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-md);
  color: var(--worlds-ink-strong);
}
.worlds-travel__route-stats {
  display: flex;
  flex-wrap: wrap;
  gap: 6px 12px;
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink);
}
.worlds-travel__route-pill {
  padding: 1px 6px;
  border-radius: var(--worlds-radius-sm);
  border: 1px solid var(--worlds-border);
  background: var(--worlds-bg-recessed);
  font-family: var(--worlds-font-mono);
}
.worlds-travel__route-costs,
.worlds-travel__route-cond,
.worlds-travel__route-idle {
  margin: 0;
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}
.worlds-travel__progress {
  height: 6px;
  border-radius: var(--worlds-radius-pill);
  background: var(--worlds-bg-recessed);
  border: 1px solid var(--worlds-border);
  overflow: hidden;
}
.worlds-travel__progress-fill {
  height: 100%;
  background: var(--worlds-accent-bright);
}
.worlds-travel__refusal {
  margin: 0;
  font-size: var(--worlds-font-size-xs);
  font-weight: 700;
  color: var(--worlds-danger);
}
.worlds-travel__status {
  grid-area: status;
  margin: 0;
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-accent-bright);
}
.worlds-travel__actions {
  grid-area: actions;
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
.worlds-travel__btn {
  padding: 8px 14px;
  font: inherit;
  font-weight: 700;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
  cursor: pointer;
}
.worlds-travel__btn:hover:not(:disabled),
.worlds-travel__btn:focus:not(:disabled) {
  border-color: var(--worlds-accent-bright);
  color: var(--worlds-ink-strong);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-travel__btn.is-primary {
  background: var(--worlds-accent-soft);
  border-color: var(--worlds-accent-bright);
  color: var(--worlds-ink-strong);
}
.worlds-travel__btn:disabled {
  opacity: .5;
}
.worlds-travel__keys {
  grid-area: keys;
  margin: 0;
  font-size: calc(0.72rem * var(--worlds-text-scale));
  color: var(--worlds-ink-muted);
}
.worlds-travel__encounter-scrim {
  position: fixed;
  inset: 0;
  z-index: var(--worlds-z-modal);
  display: flex;
  align-items: center;
  justify-content: center;
  padding: var(--worlds-space-4);
  background: var(--worlds-bg-scrim);
  pointer-events: auto;
}
.worlds-travel__encounter {
  width: min(34rem, 92vw);
  display: flex;
  flex-direction: column;
  gap: var(--worlds-space-3);
  padding: var(--worlds-space-5);
  background: var(--worlds-bg-panel);
  border: 2px solid var(--worlds-border-accent);
  border-radius: var(--worlds-radius-lg);
  box-shadow: var(--worlds-shadow-lg);
}
.worlds-travel__encounter.is-forced {
  border-color: var(--worlds-travel-hostile);
}
.worlds-travel__encounter-head {
  display: flex;
  align-items: center;
  gap: 12px;
}
.worlds-travel__encounter-icon {
  width: 52px;
  height: 52px;
  object-fit: contain;
  flex: none;
}
.worlds-travel__encounter-title-wrap {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 3px;
}
.worlds-travel__encounter-title {
  margin: 0;
  font-family: var(--worlds-font-display);
  font-size: var(--worlds-font-size-xl);
  color: var(--worlds-accent-bright);
}
.worlds-travel__encounter-speaker,
.worlds-travel__encounter-dist,
.worlds-travel__encounter-note {
  margin: 0;
  font-size: var(--worlds-font-size-xs);
  color: var(--worlds-ink-muted);
}
.worlds-travel__encounter-summary {
  margin: 0;
  color: var(--worlds-ink);
}
.worlds-travel__encounter-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
.worlds-travel__encounter-btn {
  flex: 1 1 10rem;
  padding: 9px 12px;
  font: inherit;
  font-weight: 700;
  color: var(--worlds-ink);
  background: var(--worlds-bg-slot);
  border: var(--worlds-border-width) solid var(--worlds-border);
  border-radius: var(--worlds-radius-sm);
  cursor: pointer;
}
.worlds-travel__encounter-btn:hover:not(:disabled),
.worlds-travel__encounter-btn:focus:not(:disabled) {
  border-color: var(--worlds-accent-bright);
  color: var(--worlds-ink-strong);
  box-shadow: var(--worlds-shadow-glow);
}
.worlds-travel__encounter-btn[data-tone="danger"] {
  border-color: var(--worlds-travel-hostile);
  background: var(--worlds-danger-soft);
}
.worlds-travel__encounter-btn[data-tone="primary"] {
  border-color: var(--worlds-accent-bright);
  background: var(--worlds-accent-soft);
  color: var(--worlds-ink-strong);
}
.worlds-travel__encounter-btn:disabled {
  opacity: .5;
}
`;

export interface WorldsThemeOptions {
  readonly preset?: WorldsPresetName;
  readonly tokens?: WorldsTokenMap;
  readonly contrast?: WorldsContrastMode;
  readonly motion?: WorldsMotionMode;
  readonly textScale?: number;
  /** Optional extra CSS appended after the base layer. */
  readonly extraCss?: string;
}

export interface MountedWorldsTheme {
  readonly style: HTMLStyleElement;
  setPreset(preset: WorldsPresetName): void;
  setTokens(overrides: WorldsTokenMap): void;
  setContrast(mode: WorldsContrastMode): void;
  setMotion(mode: WorldsMotionMode): void;
  setTextScale(scale: number): void;
  setNavigationMode(mode: WorldsNavigationMode): void;
  dispose(): void;
}

/** Updates `.keyed-navigation` and `.controller-navigation` classes so Servo renders focus rings. */
export function setWorldsNavigationMode(root: HTMLElement, mode: WorldsNavigationMode): void {
  root.classList.toggle('keyed-navigation', mode === 'keyboard' || mode === 'controller');
  root.classList.toggle('controller-navigation', mode === 'controller');
}

/** Installs the shared `--worlds-*` token layer and base stylesheet onto `root`. */
export function installWorldsTheme(
  root: HTMLElement,
  options: WorldsThemeOptions = {},
): MountedWorldsTheme {
  const doc = root.ownerDocument;
  const docEl = doc.documentElement ?? root;
  const style = doc.createElement('style');
  style.setAttribute('data-worlds-theme', '');
  style.textContent = options.extraCss
    ? `${WORLDS_BASE_CSS}\n${options.extraCss}`
    : WORLDS_BASE_CSS;
  (doc.head ?? root).append(style);

  const appliedKeys = new Set<string>();
  const clearKeys = (): void => {
    for (const key of appliedKeys) docEl.style?.removeProperty?.(key);
    appliedKeys.clear();
  };
  const applyTokens = (overrides: WorldsTokenMap): void => {
    for (const [name, value] of Object.entries(overrides)) {
      if (!name.startsWith('--')) continue;
      docEl.style?.setProperty?.(name, value);
      appliedKeys.add(name);
    }
  };

  if (options.preset && options.preset !== 'neutral') {
    applyTokens(WORLDS_PRESET_THEMES[options.preset]);
  }
  if (options.tokens) applyTokens(options.tokens);

  const setContrast = (mode: WorldsContrastMode): void => {
    docEl.setAttribute('data-worlds-contrast', mode);
  };
  const setMotion = (mode: WorldsMotionMode): void => {
    docEl.setAttribute('data-worlds-motion', mode);
  };
  const setTextScale = (scale: number): void => {
    const clamped = Number.isFinite(scale) ? Math.min(1.6, Math.max(0.8, scale)) : 1;
    docEl.style?.setProperty?.('--worlds-text-scale', String(Number(clamped.toFixed(3))));
    appliedKeys.add('--worlds-text-scale');
  };

  if (options.contrast) setContrast(options.contrast);
  if (options.motion) setMotion(options.motion);
  if (options.textScale !== undefined) setTextScale(options.textScale);

  return {
    style,
    setPreset(preset) {
      clearKeys();
      applyTokens(WORLDS_PRESET_THEMES[preset]);
    },
    setTokens: applyTokens,
    setContrast,
    setMotion,
    setTextScale,
    setNavigationMode(mode) {
      setWorldsNavigationMode(root, mode);
    },
    dispose() {
      clearKeys();
      docEl.removeAttribute('data-worlds-contrast');
      docEl.removeAttribute('data-worlds-motion');
      root.classList.remove('keyed-navigation', 'controller-navigation');
      style.remove();
    },
  };
}
