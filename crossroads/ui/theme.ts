/**
 * Crossroads high-craft CRPG stylesheet ("Pillars of Eternity II: Deadfire x Stoneshard")
 * layered strictly on top of Rusty Worlds' `--worlds-*` tokens and skinnable UI hooks so
 * downstream games can swap or replace Crossroads' skin with zero Worlds forks.
 *
 * Visual craft pillars:
 * - Sculpted hammered-bronze & wrought-iron 9-slice panel frames (`ui-art/panel-frame-9slice.png`)
 *   over carved dark basalt/smoked-leather surfaces (`ui-art/panel-slate-bg.png`).
 * - Aged vellum parchment (`ui-art/parchment-bg.png`) with dark espresso serif ink & crimson
 *   wax-seal badges for Quest Journal details, reading sheets, and the World Map.
 * - Forged filigree compass dividers (`ui-art/header-divider.png`), glowing compass-lantern
 *   title crest (`ui-art/title-crest.png`), and framed oil-painted Wayfarer portrait.
 * - High-density 48-slot unnumbered CRPG inventory grid (`54px x 54px`) and strictly uniform
 *   square hotbar sockets (`56px x 56px`) set inside carved bronze sockets (`ui-art/slot-socket.png`).
 * - Astrolabe bling radial wheel (`ui-art/radial-astrolabe-ring.png`, `ui-art/radial-center-medallion.png`)
 *   with painted gilded circular medallions and glowing molten-gold wedges.
 * - Hammered-iron custom Settings range sliders — zero native browser chrome.
 */
import { EQUIP_SILHOUETTES } from './icons.js';

export const CROSSROADS_SKIN_CSS = `
  /* Crossroads CRPG token overrides */
  :root {
    --worlds-radius-sm: 2px;
    --worlds-radius-md: 3px;
    --worlds-radius-lg: 3px;
    --worlds-pack-slot-size: 54px;
    --worlds-pack-gap: 5px;
    --worlds-hotbar-slot-size: 56px;
    --worlds-hotbar-gap: 6px;
    --worlds-ornament-divider-height: 38px;
    --worlds-ornament-divider-image: url("product-content/ui-art/header-divider.png");
    --worlds-ornament-divider-size: contain;
    --worlds-cursor-size: 38px;
  }

  /* 4K & high-DPI proportional scaling so modals/menus stay lush and readable at 3840x2160 */
  @media (min-width: 2400px) {
    :root {
      --worlds-font-size-xs: calc(0.92rem * var(--worlds-text-scale));
      --worlds-font-size-sm: calc(1.08rem * var(--worlds-text-scale));
      --worlds-font-size-md: calc(1.22rem * var(--worlds-text-scale));
      --worlds-font-size-lg: calc(1.48rem * var(--worlds-text-scale));
      --worlds-font-size-xl: calc(1.88rem * var(--worlds-text-scale));
      --worlds-pack-slot-size: 72px;
      --worlds-pack-gap: 7px;
      --worlds-hotbar-slot-size: 74px;
      --worlds-hotbar-gap: 8px;
      --worlds-ornament-divider-height: 48px;
    }
    .worlds-game-menu__frame { width: min(86rem, 90vw); max-height: min(88vh, 72rem); padding: 26px 32px; }
    .worlds-game-menu.is-main .worlds-game-menu__frame { width: min(38rem, 88vw); }
    .worlds-character__panel { width: min(86rem, 90vw); max-height: min(88vh, 72rem); padding: 26px 32px; }
    .worlds-journal .panel { width: min(86rem, 90vw); height: min(88vh, 70rem); }
    .worlds-map .panel { width: min(94rem, 90vw); height: min(88vh, 72rem); }
    .worlds-game-menu__btn { padding: 13px 18px; }
    .worlds-game-menu__crest { width: 82px; height: 82px; }
    .worlds-character__portrait { width: 120px; height: 160px; }
    .worlds-ornament-divider { height: 48px !important; }
  }

  /* Forged 9-slice hammered-bronze & wrought-iron window framing over dark carved basalt */
  .worlds-game-menu__frame,
  .worlds-character__panel,
  .worlds-pack .side,
  .worlds-map .panel,
  .worlds-journal .panel,
  .worlds-game-menu__confirm-box,
  .worlds-pack-split .split-box {
    background:
      radial-gradient(ellipse at 50% 0%, rgba(217, 164, 75, 0.11) 0%, transparent 56%),
      linear-gradient(180deg, rgba(16, 13, 10, 0.42) 0%, rgba(10, 8, 6, 0.72) 100%),
      url("product-content/ui-art/panel-slate-bg.png") repeat,
      #16120e;
    background-clip: padding-box;
    border: 20px solid transparent;
    border-image-source: url("product-content/ui-art/panel-frame-9slice.png");
    border-image-slice: 116;
    border-image-width: 28px;
    border-image-outset: 0px;
    border-image-repeat: stretch;
    border-radius: 0;
    box-shadow:
      inset 0 0 26px rgba(0, 0, 0, 0.72),
      0 22px 58px rgba(0, 0, 0, 0.85);
  }

  /* Slimmer forged metalwork frame on horizontal dock bars */
  .worlds-pack .foot,
  .worlds-hotbar .panel,
  .worlds-talk {
    background:
      radial-gradient(ellipse at 50% 0%, rgba(217, 164, 75, 0.09) 0%, transparent 65%),
      linear-gradient(180deg, rgba(16, 13, 10, 0.48) 0%, rgba(10, 8, 6, 0.78) 100%),
      url("product-content/ui-art/panel-slate-bg.png") repeat,
      #16120e;
    background-clip: padding-box;
    border: 13px solid transparent;
    border-image-source: url("product-content/ui-art/panel-frame-9slice.png");
    border-image-slice: 116;
    border-image-width: 18px;
    border-image-outset: 0px;
    border-image-repeat: stretch;
    border-radius: 0;
    box-shadow:
      inset 0 0 18px rgba(0, 0, 0, 0.7),
      0 14px 36px rgba(0, 0, 0, 0.82);
  }

  /* Ornamental filigree compass divider */
  .worlds-ornament-divider {
    height: 36px !important;
    margin: -6px 0 -2px;
    background-image: url("product-content/ui-art/header-divider.png");
    background-position: center;
    background-repeat: no-repeat;
    background-size: contain;
    filter: brightness(1.18) drop-shadow(0 2px 5px rgba(0, 0, 0, 0.85));
    opacity: 0.98;
  }

  /* Sculpted title crest in Escape / Game Menu */
  .worlds-game-menu__head {
    border-bottom: none;
    padding-bottom: 2px;
  }
  .worlds-game-menu__crest {
    width: 68px;
    height: 68px;
    padding: 0;
    box-sizing: border-box;
    border-radius: 0;
    background: none;
    border: none;
    box-shadow: none;
    object-fit: contain;
    flex: none;
    filter: drop-shadow(0 3px 9px rgba(0, 0, 0, 0.88));
  }

  /* Hammered bronze/iron bevelled RPG buttons, tabs & filter plates (zero Electron pills) */
  .worlds-game-menu__btn,
  .worlds-game-menu__tab,
  .worlds-pack [role=button],
  .worlds-hotbar [role=button],
  .worlds-journal .button,
  .worlds-map .button,
  .worlds-talk .button,
  .worlds-commands .button,
  :where(.worlds-cycler-step, .worlds-stepper-step) {
    background: linear-gradient(180deg, #2d2720 0%, #1c1814 54%, #14110e 100%);
    border: 1px solid #6e5736;
    border-top-color: #9e7e4c;
    border-bottom-color: #3a2d1b;
    border-radius: 2px;
    color: var(--worlds-ink);
    box-shadow:
      inset 0 1px 0 rgba(255, 232, 178, 0.16),
      inset 0 -2px 0 rgba(0, 0, 0, 0.52),
      0 2px 5px rgba(0, 0, 0, 0.52);
    text-shadow: 0 1px 2px rgba(0, 0, 0, 0.85);
  }
  .worlds-pack [role=button],
  .worlds-hotbar [role=button],
  .worlds-journal .button,
  .worlds-map .button,
  .worlds-talk .button,
  .worlds-commands .button {
    padding: 5px 12px;
    font-weight: 600;
  }
  .worlds-game-menu__btn {
    padding: 9px 15px;
    font-family: var(--worlds-font-display);
    letter-spacing: .02em;
  }
  .worlds-game-menu__btn-small {
    padding: 5px 12px;
    font-family: var(--worlds-font-body);
  }
  .worlds-game-menu__btn:hover:not(:disabled),
  .worlds-game-menu__btn:focus:not(:disabled),
  .worlds-game-menu__tab:hover,
  .worlds-game-menu__tab:focus,
  .worlds-pack [role=button]:hover,
  .worlds-hotbar [role=button]:hover,
  .worlds-journal .button:hover,
  .worlds-map .button:hover,
  .worlds-talk .button:hover,
  .worlds-commands .button:hover,
  :where(.worlds-cycler-step, .worlds-stepper-step):hover:not(:disabled) {
    background: linear-gradient(180deg, #3c3224 0%, #272017 55%, #1c1610 100%);
    border-color: var(--worlds-accent-bright);
    color: var(--worlds-ink-strong);
    box-shadow:
      inset 0 1px 0 rgba(255, 238, 194, 0.34),
      0 0 12px rgba(217, 164, 75, 0.32);
  }
  .worlds-game-menu__btn.is-primary,
  .worlds-game-menu__tab[aria-selected="true"],
  .worlds-pack .filter.on,
  .worlds-journal .mode-tab.on,
  .worlds-journal .quest-filters .filter.on {
    background: linear-gradient(180deg, rgba(217, 164, 75, 0.42) 0%, rgba(145, 98, 34, 0.44) 55%, rgba(92, 60, 18, 0.56) 100%);
    border-color: var(--worlds-accent-bright);
    color: #fff6dc;
    box-shadow:
      inset 0 1px 0 rgba(255, 240, 198, 0.42),
      0 0 12px rgba(217, 164, 75, 0.32);
  }
  .worlds-game-menu__btn.is-danger {
    border-color: #6d3428;
  }
  .worlds-game-menu__btn.is-danger:first-of-type { margin-top: 4px; }
  .worlds-game-menu__btn.is-danger:hover:not(:disabled),
  .worlds-game-menu__btn.is-danger:focus:not(:disabled) {
    background: linear-gradient(180deg, #5a2219 0%, #3d140e 100%);
    border-color: var(--worlds-danger);
    box-shadow: inset 0 1px 0 rgba(255, 190, 175, 0.25), 0 0 10px rgba(217, 107, 82, 0.38);
  }
  .worlds-game-menu__badge {
    border-radius: 2px;
    font-family: var(--worlds-font-display);
    letter-spacing: .04em;
    text-transform: uppercase;
  }
  .worlds-game-menu__tabs {
    border-bottom: 1px solid rgba(158, 126, 76, 0.34);
    padding-bottom: 8px;
  }
  .worlds-game-menu__setting-row,
  .worlds-game-menu__slot {
    background: linear-gradient(180deg, rgba(16, 14, 12, 0.72), rgba(11, 10, 9, 0.84));
    border: 1px solid rgba(114, 92, 58, 0.5);
    border-radius: 2px;
    box-shadow: inset 0 1px 3px rgba(0, 0, 0, 0.65);
  }
  .worlds-game-menu__slot.is-empty {
    border-style: solid;
    border-color: rgba(114, 92, 58, 0.28);
    background: rgba(10, 9, 8, 0.52);
  }
  :where(.worlds-cycler-value, .worlds-stepper input[type="number"]),
  .worlds-game-menu__select {
    background: linear-gradient(180deg, #0c0b09, #181511);
    border: 1px solid #6b5431;
    border-radius: 2px;
    box-shadow: inset 0 2px 4px rgba(0, 0, 0, 0.75);
  }

  /* Custom-drawn forged wrought-iron & molten-brass Settings range sliders (ZERO browser-blue!) */
  .worlds-slider__track {
    height: 10px;
    border-radius: 2px;
    background: linear-gradient(180deg, #070605 0%, #171410 100%);
    border: 1px solid #6e5736;
    box-shadow:
      inset 0 2px 4px rgba(0, 0, 0, 0.9),
      0 1px 0 rgba(255, 224, 166, 0.14);
  }
  .worlds-slider__fill {
    border-radius: 1px;
    background: linear-gradient(180deg, var(--worlds-accent-bright) 0%, var(--worlds-accent) 55%, var(--worlds-accent-border) 100%);
    box-shadow: inset 0 1px 0 rgba(255, 248, 220, 0.5);
  }
  .worlds-slider__thumb {
    width: 16px;
    height: 16px;
    border-radius: 2px;
    transform: translate(-50%, -50%) rotate(45deg);
    background: linear-gradient(135deg, #fff3cc 0%, var(--worlds-accent-bright) 38%, var(--worlds-accent) 68%, #6d4714 100%);
    border: 2px solid #171109;
    box-shadow:
      0 0 0 1px var(--worlds-accent-bright),
      0 2px 6px rgba(0, 0, 0, 0.85);
  }
  .worlds-slider:hover:not(.is-disabled) .worlds-slider__thumb,
  .worlds-slider:focus:not(.is-disabled) .worlds-slider__thumb,
  .worlds-slider.is-dragging .worlds-slider__thumb {
    transform: translate(-50%, -50%) rotate(45deg) scale(1.14);
    box-shadow:
      0 0 0 2px var(--worlds-focus-ring),
      0 0 12px rgba(244, 207, 134, 0.65);
  }

  /* Character Sheet: framed oil-painted portrait, engraved cards & sculpted metallic vital bars */
  .worlds-character__head {
    border-bottom: none;
    padding-bottom: 2px;
    align-items: center;
  }
  .worlds-character__portrait {
    width: 96px;
    height: 128px;
    border: 3px solid var(--worlds-accent-border);
    border-top-color: var(--worlds-accent-bright);
    border-radius: 2px;
    background: #100d0a;
    box-shadow:
      inset 0 0 0 1px rgba(255, 232, 178, 0.36),
      0 6px 18px rgba(0, 0, 0, 0.88);
  }
  .worlds-character__portrait-img {
    object-position: center top;
  }
  .worlds-character__card {
    background: linear-gradient(180deg, rgba(16, 14, 12, 0.78), rgba(10, 9, 8, 0.88));
    border: 1px solid rgba(114, 92, 58, 0.52);
    border-top: 2px solid var(--worlds-accent-border);
    border-radius: 2px;
    box-shadow: inset 0 1px 4px rgba(0, 0, 0, 0.7);
  }
  .worlds-character__card-title {
    letter-spacing: .04em;
    text-transform: uppercase;
    font-size: var(--worlds-font-size-sm);
    color: var(--worlds-accent-bright);
    border-bottom-color: rgba(158, 126, 76, 0.34);
  }
  .worlds-character__bar {
    height: 12px;
    border-radius: 2px;
    background: linear-gradient(180deg, #070605, #171410);
    border: 1px solid #6b5431;
    box-shadow: inset 0 2px 4px rgba(0, 0, 0, 0.88);
  }
  .worlds-character__bar-fill {
    box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.35), inset 0 -1px 0 rgba(0, 0, 0, 0.45);
  }
  .worlds-character__bar.is-health .worlds-character__bar-fill {
    background: linear-gradient(180deg, #d85742 0%, #9b2a1c 60%, #6c180f 100%);
  }
  .worlds-character__bar.is-stamina .worlds-character__bar-fill {
    background: linear-gradient(180deg, #8ec578 0%, #4e8742 60%, #305a28 100%);
  }
  .worlds-character__bar.is-warn .worlds-character__bar-fill {
    background: linear-gradient(180deg, #ecc063 0%, #b57c25 60%, #7d4e12 100%);
  }
  .worlds-character__bar.is-info .worlds-character__bar-fill {
    background: linear-gradient(180deg, #86bddc 0%, #4b7da0 60%, #2e536e 100%);
  }
  .worlds-character__gear-slot {
    position: relative;
    padding-left: 52px;
    background: linear-gradient(180deg, #252019, #171410);
    border: 1px solid #6b5431;
    border-radius: 2px;
    box-shadow: inset 0 1px 0 rgba(255, 232, 178, 0.14), 0 2px 4px rgba(0, 0, 0, 0.55);
  }
  .worlds-character__gear-slot.is-empty {
    border-style: solid;
    border-color: rgba(107, 84, 49, 0.42);
    background: rgba(12, 10, 9, 0.72);
  }
  .worlds-character__gear-slot::before {
    content: "";
    position: absolute;
    left: 10px;
    top: 50%;
    transform: translateY(-50%);
    width: 32px;
    height: 32px;
    background: var(--equip-art, none) center / contain no-repeat;
    opacity: .88;
  }
  .worlds-character__gear-slot[data-equip-slot="body"] { --equip-art: ${EQUIP_SILHOUETTES.body}; }
  .worlds-character__gear-slot[data-equip-slot="right-hand"] { --equip-art: ${EQUIP_SILHOUETTES['right-hand']}; }
  .worlds-character__gear-slot[data-equip-slot="left-hand"] { --equip-art: ${EQUIP_SILHOUETTES['left-hand']}; }
  .worlds-character__effect {
    background: rgba(14, 12, 10, 0.78);
    border-color: rgba(114, 92, 58, 0.4);
    border-radius: 2px;
  }

  /* Rich tooltips */
  .worlds-tooltip {
    background:
      linear-gradient(180deg, rgba(24, 20, 15, 0.96), rgba(13, 11, 9, 0.98)),
      url("product-content/ui-art/panel-slate-bg.png") repeat;
    border: 2px solid var(--worlds-accent-border);
    border-top-color: var(--worlds-accent-bright);
    border-radius: 2px;
    box-shadow:
      inset 0 0 12px rgba(0, 0, 0, 0.65),
      0 10px 28px rgba(0, 0, 0, 0.85);
    color: var(--worlds-ink);
  }

  /* HUD chrome */
  .crossroads {
    position: fixed;
    inset: 0;
    pointer-events: none;
    color: var(--worlds-ink);
    font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.45 var(--worlds-font-body);
    text-shadow: var(--worlds-text-shadow);
  }
  .crossroads .worlds-notice {
    position: absolute;
    top: calc(22px + var(--down, 0em));
    left: 26px;
    padding: 5px 14px;
    border: 1px solid rgba(143, 107, 50, 0.52);
    border-left: 3px solid var(--worlds-accent-bright);
    background: linear-gradient(90deg, rgba(16, 13, 10, 0.86), rgba(16, 13, 10, 0.35));
    border-radius: 2px;
    font-family: var(--worlds-font-display);
    letter-spacing: .02em;
    box-shadow: 0 4px 12px rgba(0, 0, 0, 0.55);
  }
  .crossroads .quest-tracker {
    position: absolute;
    top: calc(68px + var(--down, 0em));
    right: 26px;
    max-width: min(21rem, 28vw);
    padding: 9px 14px;
    background: linear-gradient(270deg, rgba(16, 13, 10, 0.88), rgba(16, 13, 10, 0.48));
    border: 1px solid rgba(143, 107, 50, 0.46);
    border-right: 3px solid var(--worlds-accent-bright);
    border-radius: 2px;
    text-align: right;
    box-shadow: 0 6px 18px rgba(0, 0, 0, 0.6);
  }
  .crossroads .quest-tracker[hidden] { display: none; }
  .crossroads .quest-tracker__label {
    font-size: var(--worlds-font-size-xs);
    font-weight: 700;
    letter-spacing: .07em;
    text-transform: uppercase;
    color: var(--worlds-accent-bright);
  }
  .crossroads .quest-tracker__title {
    margin: 2px 0 0;
    font-family: var(--worlds-font-display);
    font-weight: 700;
    font-size: var(--worlds-font-size-sm);
    color: var(--worlds-ink-strong);
  }
  .crossroads .quest-tracker__obj {
    margin: 2px 0 0;
    font-size: var(--worlds-font-size-xs);
    color: var(--worlds-ink-muted);
  }
  .crossroads .foot { position: absolute; bottom: 24px; left: 28px; right: 28px; display: flex; flex-direction: column; }
  .crossroads .foot[hidden] { display: none; }
  .crossroads .foot p { margin: 0; }
  .crossroads .notice {
    position: absolute;
    top: calc(24px + var(--down, 0em) + 3.4em);
    left: 26px;
    max-width: min(44ch, calc(100% - 56px));
    margin: -4px -8px;
    padding: 6px 11px;
    white-space: pre-line;
    background: rgba(16, 13, 10, 0.72);
    border: 1px solid rgba(143, 107, 50, 0.42);
    border-radius: 2px;
  }
  .crossroads .notice:empty { display: none; }
  .crossroads:has(~ .ring:not([hidden])) .notice { right: calc(min(430px, 45vw) + 32px); }
  .crossroads .time {
    position: absolute;
    top: calc(22px + var(--down, 0em));
    right: 26px;
    margin: 0;
    padding: 4px 12px;
    background: linear-gradient(180deg, rgba(22, 18, 14, 0.88), rgba(12, 10, 8, 0.9));
    border: 1px solid var(--worlds-accent-border);
    border-radius: 2px;
    font-family: var(--worlds-font-display);
    font-size: var(--worlds-font-size-sm);
    color: var(--worlds-accent-bright);
    box-shadow: 0 4px 12px rgba(0, 0, 0, 0.55);
  }
  .crossroads .saving {
    position: absolute;
    top: calc(24px + var(--down, 0em) + 2.2em);
    right: 26px;
    margin: 0;
    color: var(--worlds-accent);
    font-size: var(--worlds-font-size-xs);
    font-weight: 600;
  }
  .crossroads .use {
    position: absolute;
    top: calc(50% + 30px);
    left: 50%;
    transform: translateX(-50%);
    margin: 0;
    padding: 5px 14px;
    background: linear-gradient(180deg, rgba(24, 19, 14, 0.88), rgba(12, 10, 8, 0.92));
    border: 1px solid var(--worlds-accent-border);
    border-radius: 2px;
    white-space: pre;
    font-weight: 600;
    color: var(--worlds-ink-strong);
    box-shadow: 0 4px 14px rgba(0, 0, 0, 0.72);
  }
  .crossroads .use:empty { display: none; }
  .crossroads .aim {
    position: absolute;
    top: 50%;
    left: 50%;
    width: 6px;
    height: 6px;
    transform: translate(-50%, -50%) rotate(45deg);
    border: 1px solid rgba(16, 13, 10, 0.95);
    background: var(--worlds-accent-bright);
    box-shadow: 0 0 6px rgba(217, 164, 75, 0.68);
  }

  /* Gameplay bottom-right active hotbar strip dressed with carved bronze sockets */
  .crossroads .hotbar {
    align-self: flex-end;
    max-width: 30em;
    margin: 0 0 10px;
    padding: 6px;
    list-style: none;
    text-align: right;
    background:
      linear-gradient(180deg, rgba(18, 15, 12, 0.86), rgba(10, 9, 8, 0.92)),
      url("product-content/ui-art/panel-slate-bg.png") repeat;
    border: 2px solid var(--worlds-accent-border);
    border-radius: 2px;
    box-shadow: inset 0 1px 0 rgba(255, 232, 178, 0.16), 0 8px 24px rgba(0, 0, 0, 0.72);
  }
  .crossroads .hotbar:empty, .crossroads .hotbar[hidden] { display: none; }
  .crossroads .hotbar li {
    display: flex;
    align-items: center;
    justify-content: flex-end;
    gap: 8px;
    padding: 4px 8px;
    border-right: 3px solid transparent;
    border-radius: 2px;
    transition: background-color var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .crossroads .hotbar .cannot { color: var(--worlds-ink-muted); opacity: .78; }
  .crossroads .hotbar .chosen {
    border-right-color: var(--worlds-accent-bright);
    background: rgba(217, 164, 75, 0.22);
    color: var(--worlds-ink-strong);
    font-weight: 600;
  }
  .crossroads .hotbar .chosen.cannot { color: var(--worlds-warning); }
  .crossroads .hotbar .picture {
    width: 2.1em;
    height: 2.1em;
    padding: 3px;
    box-sizing: border-box;
    background: url("product-content/ui-art/slot-socket.png") center / 100% 100% no-repeat;
    order: 1;
    object-fit: contain;
  }

  /* Pack, 48-Slot Unnumbered Compact CRPG Grid, Transfer & Worn Gear */
  .worlds-pack {
    display: flex;
    flex-direction: column;
    justify-content: safe center;
    overflow: auto;
    align-items: center;
    gap: 10px;
    padding: 18px 20px 10.5em;
    box-sizing: border-box;
    color: var(--worlds-ink);
    font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body);
    background: var(--worlds-bg-scrim);
  }
  .worlds-pack[hidden], .worlds-pack [hidden] { display: none !important; }
  .worlds-pack .sides { display: flex; gap: 14px; align-items: flex-start; justify-content: center; max-width: 100%; }
  .worlds-pack .side, .worlds-pack .foot {
    padding: 10px 12px;
    box-sizing: border-box;
  }
  .worlds-pack .side.chosen {
    box-shadow:
      inset 0 0 24px rgba(217, 164, 75, 0.14),
      0 0 18px rgba(217, 164, 75, 0.28),
      0 22px 58px rgba(0, 0, 0, 0.85);
  }
  .worlds-pack .side { width: auto; max-width: 47vw; }
  .worlds-pack .side.list { width: min(32em, 44vw); }
  .worlds-pack .gear { width: min(14.5em, 22vw); }
  .worlds-pack .gear .place {
    min-height: 7.4em;
    position: relative;
    background: url("product-content/ui-art/slot-socket.png") center / 100% 100% no-repeat;
    border: none;
    border-radius: 0;
  }
  .worlds-pack .gear .place.empty::after {
    content: "";
    position: absolute;
    inset: 22% 18% 12%;
    background: var(--equip-art, none) center / contain no-repeat;
    pointer-events: none;
  }
  .worlds-pack [data-equip-slot="body"] { --equip-art: ${EQUIP_SILHOUETTES.body}; }
  .worlds-pack [data-equip-slot="right-hand"] { --equip-art: ${EQUIP_SILHOUETTES['right-hand']}; }
  .worlds-pack [data-equip-slot="left-hand"] { --equip-art: ${EQUIP_SILHOUETTES['left-hand']}; }
  .worlds-pack .gear .name { grid-row: 1; color: var(--worlds-accent-bright); font-size: var(--worlds-font-size-xs); font-weight: 700; letter-spacing: .04em; text-transform: uppercase; }
  .worlds-pack .gear .place.pictured .name { grid-column: 2; }
  .worlds-pack .gear .beside { margin-top: 10px; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-sm); }
  .worlds-pack .gear .line { margin: 0; }
  .worlds-pack.inside { padding: 0; background: none; justify-content: flex-start; gap: 8px; }
  .worlds-pack.inside .side { width: auto; flex: 1; }
  .worlds-pack.inside .gear { flex: none; width: 13.5em; }
  .worlds-pack.inside .foot { width: 100%; }
  .worlds-pack .filters { display: flex; flex-wrap: wrap; gap: 6px; }
  .worlds-pack .place.faded { opacity: .28; }
  .worlds-pack .load {
    height: 8px;
    margin: -2px 0 8px;
    background: linear-gradient(180deg, #070605, #171410);
    border: 1px solid #6b5431;
    border-radius: 2px;
    overflow: hidden;
    box-shadow: inset 0 1px 3px rgba(0, 0, 0, 0.85);
  }
  .worlds-pack .full { height: 100%; background: linear-gradient(90deg, #4b803f, #96c77c); transition: width var(--worlds-motion-normal) var(--worlds-motion-ease); }
  .worlds-pack .load.over .full { background: linear-gradient(90deg, var(--worlds-warning), var(--worlds-danger)); }
  .worlds-pack .head {
    display: flex;
    align-items: baseline;
    gap: 10px;
    margin-bottom: 8px;
    padding-bottom: 5px;
    border-bottom: 1px solid rgba(158, 126, 76, 0.34);
  }
  .worlds-pack .title { flex: 1; margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-lg); color: var(--worlds-accent-bright); letter-spacing: .02em; }
  .worlds-pack .currency { font-family: var(--worlds-font-mono); font-size: var(--worlds-font-size-sm); font-weight: 700; color: var(--worlds-accent-bright); }
  .worlds-pack .holds, .worlds-pack .about, .worlds-pack .keys { color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }

  /* List/gear cell defaults (non-compact views only) */
  .worlds-pack .side.list .places,
  .worlds-pack .side.gear .places { display: grid; grid-auto-rows: max-content; gap: 6px; max-height: 54vh; overflow: auto; }
  .worlds-pack .places[data-nothing]:not([data-nothing=""])::after { content: attr(data-nothing); color: var(--worlds-ink-muted); }
  .worlds-pack .side.list .place,
  .worlds-pack .side.gear .place {
    display: grid;
    grid-template-columns: 1fr auto;
    gap: 2px 7px;
    align-content: start;
    padding: 6px 8px;
    box-sizing: border-box;
    overflow: hidden;
    background: linear-gradient(180deg, #221d17, #16130f);
    border: 1px solid #5f4b2f;
    border-radius: 2px;
  }
  .worlds-pack .side.list .place.pictured { grid-template-columns: 2.8em 1fr; column-gap: 8px; }
  .worlds-pack .side.list .place .picture, .worlds-pack .side.list .place.pictured .count { grid-row: 1 / span 2; }
  .worlds-pack .side.list .place .picture { width: 2.8em; height: 2.8em; }
  .worlds-pack .side.list .place.pictured .text { grid-area: 1 / 2; font-weight: 600; }
  .worlds-pack .side.list .place.pictured .about { grid-area: 2 / 2; }

  /* 48-Slot Unnumbered Compact CRPG Socket Grid (BG3 / Pillars 2 / Stoneshard style) */
  .worlds-pack.no-marks .place .mark { display: none !important; }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .places {
    display: grid;
    grid-auto-rows: var(--worlds-pack-slot-size, 54px);
    gap: var(--worlds-pack-gap, 5px);
    max-height: 58vh;
    overflow-y: auto;
    overflow-x: hidden;
    padding: 2px;
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place {
    position: relative;
    width: var(--worlds-pack-slot-size, 54px);
    height: var(--worlds-pack-slot-size, 54px);
    min-height: var(--worlds-pack-slot-size, 54px);
    box-sizing: border-box;
    padding: 4px;
    display: flex;
    align-items: center;
    justify-content: center;
    overflow: hidden;
    background: url("product-content/ui-art/slot-socket.png") center / 100% 100% no-repeat;
    border: none;
    border-radius: 0;
    box-shadow: inset 0 0 0 1px rgba(0, 0, 0, 0.35);
    transition: box-shadow var(--worlds-motion-fast) var(--worlds-motion-ease),
                filter var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.empty {
    background: url("product-content/ui-art/slot-socket.png") center / 100% 100% no-repeat;
    border: none;
    border-style: none;
    opacity: 0.9;
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place:hover:not(.cannot) {
    filter: brightness(1.12);
    box-shadow: inset 0 0 0 2px var(--worlds-accent-bright), 0 0 10px rgba(244, 207, 134, 0.42);
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place .picture {
    width: 80%;
    height: 80%;
    object-fit: contain;
    display: block;
    filter: drop-shadow(0 2px 3px rgba(0, 0, 0, 0.88));
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place .count {
    position: absolute;
    right: 4px;
    bottom: 3px;
    padding: 1px 4px;
    background: rgba(10, 8, 6, 0.9);
    border: 1px solid #8f6b32;
    border-radius: 2px;
    font-family: var(--worlds-font-mono);
    font-weight: 700;
    font-size: 11px;
    line-height: 1.15;
    color: var(--worlds-accent-bright);
    text-shadow: 0 1px 2px rgba(0, 0, 0, 0.95);
    pointer-events: none;
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place .count:empty { display: none; }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.takes {
    box-shadow: inset 0 0 0 2px #7eb074, 0 0 10px rgba(126, 176, 116, 0.45);
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.takes:hover {
    box-shadow: inset 0 0 0 2px var(--worlds-accent-bright), 0 0 14px rgba(126, 176, 116, 0.65);
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.cannot {
    opacity: .52;
    box-shadow: inset 0 0 0 2px var(--worlds-danger);
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.carried {
    opacity: .42;
    box-shadow: inset 0 0 0 2px var(--worlds-accent);
  }
  .worlds-pack.is-compact-grid .side:not(.list):not(.gear) .place.chosen {
    opacity: 1;
    box-shadow: inset 0 0 0 2px var(--worlds-accent-bright), 0 0 14px rgba(247, 213, 139, 0.62);
  }
  .worlds-pack .foot {
    display: grid;
    grid-template-columns: auto 1fr auto;
    gap: 5px 12px;
    align-items: center;
    width: min(64em, 94vw);
    padding: 8px 14px;
  }
  .worlds-pack .said { grid-column: 1 / -1; margin: 0; color: var(--worlds-warning); font-weight: 600; }
  .worlds-pack .said:empty { display: none; }
  .worlds-pack .keys { grid-column: 1 / -1; min-height: 0; margin: 0; }
  .worlds-pack .amount, .worlds-pack .uses { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
  .worlds-pack .amount .picture { width: 1.9em; height: 1.9em; }
  .worlds-pack .many { min-width: 2em; text-align: center; font-family: var(--worlds-font-mono); }
  .worlds-pack .use.doing { border-color: var(--worlds-accent-bright); background: var(--worlds-accent-soft); }
  .worlds-pack .use.minded { color: var(--worlds-warning); }
  .worlds-pack .use.holding { background: var(--worlds-accent-border); color: var(--worlds-ink-strong); }
  .worlds-pack .use.cannot { color: var(--worlds-ink-muted); opacity: .65; }
  .worlds-pack .close { grid-column: 3; }

  /* Inline split dialog */
  .worlds-pack-split .split-box {
    display: flex;
    flex-direction: column;
    gap: 12px;
    min-width: 18rem;
    padding: 16px 20px;
  }
  .worlds-pack-split .split-title { margin: 0; font-family: var(--worlds-font-display); color: var(--worlds-accent-bright); }
  .worlds-pack-split .split-acts { display: flex; justify-content: flex-end; gap: 8px; }

  /* Drag ghosts (pack, hotbar, radial) */
  .worlds-pack .in-hand, .worlds-hotbar .in-hand, .worlds-commands .in-hand {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    padding: 5px 10px;
    background: linear-gradient(180deg, rgba(28, 22, 16, 0.96), rgba(14, 11, 8, 0.98));
    color: var(--worlds-ink-strong);
    border: 2px solid var(--worlds-accent-bright);
    border-radius: 2px;
    box-shadow: 0 12px 28px rgba(0, 0, 0, 0.85), 0 0 14px rgba(247, 213, 139, 0.35);
    font-weight: 700;
  }
  .worlds-pack .in-hand.is-invalid-drop,
  .worlds-hotbar .in-hand.off-bar {
    border-color: var(--worlds-danger);
    background: rgba(46, 15, 12, 0.95);
    box-shadow: 0 10px 24px rgba(0, 0, 0, 0.85), 0 0 14px rgba(217, 107, 82, 0.55);
  }
  .worlds-pack .in-hand .why:not(:empty) { display: block; color: var(--worlds-danger); font-size: var(--worlds-font-size-xs); }
  .worlds-pack .in-hand .picture, .worlds-hotbar .in-hand .picture { width: 2.8em; height: 2.8em; object-fit: contain; }

  /* Strictly Uniform Square Hotbar Dock (column-aligned across BOTH rows!) */
  .worlds-hotbar, .worlds-commands { color: var(--worlds-ink); font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body); }
  .worlds-hotbar[hidden], .worlds-hotbar [hidden], .worlds-commands[hidden], .worlds-commands [hidden] { display: none !important; }
  .worlds-hotbar { display: flex; flex-direction: column; justify-content: flex-end; align-items: center; padding: 10px 12px; box-sizing: border-box; z-index: var(--worlds-z-hotbar); }
  .worlds-hotbar.open { background: var(--worlds-bg-scrim); }
  .worlds-hotbar .panel {
    width: fit-content;
    max-width: 96vw;
    max-height: 100%;
    overflow: auto;
    box-sizing: border-box;
    padding: 8px 14px 10px;
  }
  .worlds-hotbar .rows {
    display: flex;
    flex-direction: column;
    gap: var(--worlds-hotbar-gap, 6px);
    align-items: flex-start;
  }
  .worlds-hotbar .row {
    display: flex;
    flex-direction: row;
    align-items: center;
    gap: 10px;
    margin-top: 0;
  }
  .worlds-hotbar .name {
    flex: 0 0 9.6em;
    margin: 0;
    text-align: right;
    font-family: var(--worlds-font-display);
    font-size: var(--worlds-font-size-xs);
    font-weight: 700;
    text-transform: uppercase;
    letter-spacing: .05em;
    color: var(--worlds-ink-muted);
  }
  .worlds-hotbar .row.chosen .name { color: var(--worlds-accent-bright); }
  .worlds-hotbar .places {
    flex: 0 0 auto;
    display: flex;
    flex-wrap: nowrap;
    align-items: center;
    justify-content: flex-start;
    gap: var(--worlds-hotbar-gap, 6px);
  }
  .worlds-hotbar .place,
  .worlds-hotbar.is-compact .place {
    position: relative;
    flex: 0 0 var(--worlds-hotbar-slot-size, 56px);
    width: var(--worlds-hotbar-slot-size, 56px);
    height: var(--worlds-hotbar-slot-size, 56px);
    min-height: var(--worlds-hotbar-slot-size, 56px);
    padding: 4px;
    box-sizing: border-box;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    overflow: hidden;
    background: url("product-content/ui-art/slot-socket.png") center / 100% 100% no-repeat;
    border: none;
    border-radius: 0;
    font-size: var(--worlds-font-size-xs);
    line-height: 1.15;
    box-shadow: inset 0 0 0 1px rgba(0, 0, 0, 0.35);
    transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease),
                box-shadow var(--worlds-motion-fast) var(--worlds-motion-ease),
                filter var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .worlds-hotbar .place.empty,
  .worlds-hotbar.is-compact .place.empty {
    background: url("product-content/ui-art/slot-socket.png") center / 100% 100% no-repeat;
    border: none;
    border-style: none;
    opacity: 0.9;
  }
  .worlds-hotbar .place:hover:not(.cannot) {
    filter: brightness(1.12);
    box-shadow: inset 0 0 0 2px var(--worlds-accent-bright), 0 0 10px rgba(244, 207, 134, 0.42);
  }
  .worlds-hotbar .place.is-pulsing { transform: scale(1.06); box-shadow: inset 0 0 0 2px var(--worlds-accent-bright), var(--worlds-shadow-glow); }
  .worlds-hotbar .place.pictured,
  .worlds-hotbar.is-compact .place.pictured {
    display: flex;
    align-items: center;
    justify-content: center;
  }
  .worlds-hotbar .place .picture,
  .worlds-hotbar.is-compact .place.pictured .picture {
    width: 78%;
    height: 78%;
    object-fit: contain;
    display: block;
    filter: drop-shadow(0 2px 3px rgba(0, 0, 0, 0.88));
  }
  .worlds-hotbar .place .count {
    position: absolute;
    right: 4px;
    bottom: 3px;
    padding: 1px 4px;
    background: rgba(10, 8, 6, 0.9);
    border: 1px solid #8f6b32;
    border-radius: 2px;
    font-family: var(--worlds-font-mono);
    font-weight: 700;
    font-size: 10px;
    color: var(--worlds-accent-bright);
  }
  .worlds-hotbar .place .cooldown { position: absolute; inset: auto 0 0 0; background: rgba(0, 0, 0, 0.58); pointer-events: none; }
  .worlds-hotbar .place .label {
    position: absolute;
    top: 4px;
    left: 5px;
    padding: 0 3px;
    background: rgba(10, 8, 6, 0.86);
    border: 1px solid rgba(143, 107, 50, 0.58);
    border-radius: 2px;
    color: var(--worlds-accent-bright);
    font-family: var(--worlds-font-mono);
    font-weight: 700;
    font-size: 10px;
    line-height: 1.25;
  }
  .worlds-hotbar .place.takes { box-shadow: inset 0 0 0 2px #7eb074, 0 0 10px rgba(126, 176, 116, 0.45); }
  .worlds-hotbar .place.cannot { opacity: .48; box-shadow: inset 0 0 0 2px var(--worlds-danger); }
  .worlds-hotbar .place.carried { opacity: .45; box-shadow: inset 0 0 0 2px var(--worlds-accent); }
  .worlds-hotbar .place.chosen, .worlds-hotbar .place.under, .worlds-hotbar .place.active {
    opacity: 1;
    box-shadow: inset 0 0 0 2px var(--worlds-accent-bright), 0 0 14px rgba(247, 213, 139, 0.65);
  }
  .worlds-hotbar .held:not([hidden]) { display: flex; align-items: center; gap: 6px; }
  .worlds-hotbar .held .picture { width: 1.9em; height: 1.9em; object-fit: contain; }
  .worlds-hotbar .about:not([hidden]) { display: flex; flex-wrap: wrap; gap: 4px 8px; align-items: center; margin-bottom: 6px; }
  .worlds-hotbar .said { flex: 1; min-height: 1.3em; margin: 0; color: var(--worlds-warning); }
  .worlds-hotbar .keys { flex: 0 0 100%; margin: 0; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }
  .worlds-hotbar:not(.open) [role=button], .worlds-hotbar:not(.open) .keys { display: none; }

  /* Ornamental Astrolabe Radial Menu ("Bling" Pass) */
  .worlds-commands {
    background: radial-gradient(circle at 50% 48%, rgba(18, 13, 8, 0.46) 0%, rgba(7, 6, 5, 0.78) 100%);
    z-index: var(--worlds-z-radial);
    font: calc(clamp(12px, 1.9vh, 15px) * var(--worlds-text-scale)) / 1.25 var(--worlds-font-body);
  }
  .worlds-commands .ring {
    position: absolute;
    left: 50%;
    top: calc(50% - 4.4em);
    transform: translate(-50%, -50%);
    width: min(56vh, 66vw);
    height: min(56vh, 66vw);
    max-height: calc(100vh - 16em);
    max-width: calc(100vh - 16em);
    border-radius: 50%;
    background: radial-gradient(circle, rgba(16, 13, 10, 0.9) 0%, rgba(14, 11, 8, 0.78) 68%, rgba(10, 8, 6, 0.34) 95%, transparent 100%);
    border: none;
    box-shadow: none;
    pointer-events: auto;
  }
  .worlds-hotbar[hidden] ~ .worlds-commands .ring {
    top: 50%;
    width: min(58vh, 68vw);
    height: min(58vh, 68vw);
    max-height: calc(100vh - 11em);
    max-width: calc(100vh - 11em);
  }
  .worlds-commands .ring-bezel {
    position: absolute;
    inset: -18% !important;
    border: none;
    border-radius: 0;
    box-shadow: none;
    background: url("product-content/ui-art/radial-astrolabe-ring.png") center / 100% 100% no-repeat;
    filter: drop-shadow(0 12px 28px rgba(0, 0, 0, 0.9));
    pointer-events: none;
    z-index: 2;
  }
  .worlds-commands .wedges {
    z-index: 1;
  }
  .worlds-commands .wedges .wedge {
    fill: rgba(34, 28, 21, 0.70);
    stroke: rgba(184, 137, 64, 0.42);
    stroke-width: 1.0;
    transition: fill var(--worlds-motion-fast) var(--worlds-motion-ease),
                stroke var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .worlds-commands .wedges .wedge.empty { fill: rgba(16, 13, 10, 0.28); stroke: rgba(143, 107, 50, 0.16); }
  .worlds-commands .wedges .wedge.chosen { fill: rgba(229, 169, 62, 0.36); stroke: #ffdfa0; stroke-width: 2.1; }
  .worlds-commands .wedges .wedge.cannot { fill: rgba(26, 21, 19, 0.52); stroke: rgba(106, 93, 78, 0.28); }
  .worlds-commands .wedges .wedge.minded { fill: rgba(194, 105, 40, 0.28); stroke: #e8a84a; }
  .worlds-commands .ring-pointer {
    z-index: 3;
  }
  .worlds-commands .ring-pointer::after {
    content: '';
    position: absolute;
    left: 50%;
    top: 29.5%;
    width: 0;
    height: 0;
    transform: translate(-50%, -50%);
    border-left: 9px solid transparent;
    border-right: 9px solid transparent;
    border-bottom: 16px solid var(--worlds-accent-bright);
    filter: drop-shadow(0 0 8px rgba(247, 213, 139, 0.92)) drop-shadow(0 2px 3px rgba(0, 0, 0, 0.9));
  }
  .worlds-commands .ring-medallion {
    width: 37%;
    height: 37%;
    border: none;
    border-radius: 0;
    box-shadow: none;
    background: url("product-content/ui-art/radial-center-medallion.png") center / 100% 100% no-repeat;
    filter: drop-shadow(0 5px 18px rgba(0, 0, 0, 0.92));
    z-index: 4;
  }
  .worlds-commands .ring.picking .line { opacity: .24; pointer-events: none; }
  .worlds-commands .line {
    z-index: 5;
    display: inline-flex;
    flex-direction: column;
    align-items: center;
    gap: 2px;
    width: max-content;
    min-width: 4.4em;
    max-width: 8.2em;
    padding: 2px 4px;
    box-sizing: border-box;
    text-align: center;
    line-height: 1.15;
    background: transparent;
    border: none;
    border-radius: 2px;
    text-shadow: 0 2px 5px rgba(0, 0, 0, 0.96), 0 0 8px rgba(0, 0, 0, 0.85);
    transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease),
                opacity var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .worlds-commands .line .icon {
    width: 3.2em;
    height: 3.2em;
    filter: drop-shadow(0 3px 7px rgba(0, 0, 0, 0.92));
  }
  .worlds-commands .line .number {
    display: inline-block;
    min-width: 1.35em;
    padding: 0 5px;
    font-family: var(--worlds-font-mono);
    font-size: .72em;
    font-weight: 700;
    color: var(--worlds-accent-bright);
    background: rgba(12, 10, 8, 0.9);
    border: 1px solid #8f6b32;
    border-radius: 2px;
  }
  .worlds-commands .line .text {
    font-family: var(--worlds-font-display);
    font-size: .92em;
    font-weight: 600;
    color: #f3e6c8;
  }
  .worlds-commands .line .note { color: var(--worlds-warning); font-size: .74em; font-weight: 700; }
  .worlds-commands .line.empty { min-width: 0; width: .45em; height: .45em; padding: 0; border-radius: 50%; opacity: .35; }
  .worlds-commands .line.opens .text::after { content: " ›"; color: var(--worlds-accent-bright); }
  .worlds-commands .line.cannot { color: var(--worlds-ink-muted); opacity: .52; }
  .worlds-commands .line.cannot .icon { opacity: .48; filter: grayscale(0.6) drop-shadow(0 2px 4px rgba(0,0,0,0.8)); }
  .worlds-commands .line.minded .text { color: var(--worlds-warning); }
  .worlds-commands .line.chosen {
    transform: translate(-50%, -50%) scale(1.1) !important;
    background: transparent;
    border-color: transparent;
    opacity: 1;
  }
  .worlds-commands .line.chosen .icon {
    filter: brightness(1.18) drop-shadow(0 0 12px rgba(247, 213, 139, 0.88)) drop-shadow(0 3px 6px rgba(0, 0, 0, 0.9));
  }
  .worlds-commands .line.chosen .text {
    color: #fff8e2;
    font-weight: 700;
    text-shadow: 0 0 10px rgba(247, 213, 139, 0.65), 0 2px 4px rgba(0, 0, 0, 0.95);
  }
  .worlds-commands .line.holding { background: rgba(217, 164, 75, 0.24); border: 1px solid var(--worlds-accent-bright); }
  .worlds-commands .middle {
    z-index: 5;
    width: 24%;
    height: 24%;
    padding: 10px;
    box-sizing: border-box;
    border-radius: 50%;
    border: none;
    background: transparent;
    box-shadow: none;
    text-align: center;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 3px;
  }
  .worlds-commands .title {
    margin: 0;
    font-family: var(--worlds-font-display);
    font-size: 1.2em;
    color: var(--worlds-accent-bright);
    text-shadow: 0 2px 6px rgba(0, 0, 0, 0.95);
  }
  .worlds-commands .desc { margin: 0; font-size: var(--worlds-font-size-xs); color: #efe3c8; }
  .worlds-commands .said { min-height: 1.2em; margin: 0; color: var(--worlds-warning); font-size: var(--worlds-font-size-xs); }
  .worlds-commands .said:empty { min-height: 0; }
  .worlds-commands .back { color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }
  .worlds-commands .amount-picker { display: flex; flex-direction: column; align-items: center; gap: 6px; margin-top: 2px; }
  .worlds-commands .amount-range { color: var(--worlds-ink-muted); font-size: .82em; }
  .worlds-commands .amount-row, .worlds-commands .amount-acts { display: flex; align-items: center; justify-content: center; gap: 6px; }
  .worlds-commands .amount-input { width: 4.5em; padding: 3px 6px; text-align: center; font: inherit; font-weight: 700; color: var(--worlds-ink-dark); background: var(--worlds-bg-parchment); border: 2px solid var(--worlds-accent); border-radius: 2px; }
  .worlds-commands .keys { position: absolute; top: 10px; left: 20%; right: 20%; margin: 0; text-align: center; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-sm); }

  /* Compass */
  @media (max-width: 1260px) {
    .crossroads:has(> .worlds-compass:not([hidden])) { --down: 4.2em; }
  }
  .crossroads .worlds-compass { position: absolute; top: 16px; left: 50%; transform: translateX(-50%); width: min(36em, 42vw); z-index: var(--worlds-z-compass); }
  .worlds-compass[hidden], .worlds-compass [hidden] { display: none !important; }
  .worlds-compass .band { height: 3.6em; border-top: 1px solid rgba(247, 213, 139, 0.58); -webkit-mask-image: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent); mask-image: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent); }
  .worlds-compass .tick { top: 0; width: 1px; height: 6px; background: rgba(242, 238, 228, 0.52); }
  .worlds-compass .wind { top: 2px; font-size: .78em; color: var(--worlds-ink-muted); font-family: var(--worlds-font-display); }
  .worlds-compass .wind.main { font-weight: 700; color: var(--worlds-ink-strong); }
  .worlds-compass .middle { top: 0; width: 2px; height: 11px; background: var(--worlds-accent-bright); }
  .worlds-compass .mark { top: 1.45em; display: flex; flex-direction: column; align-items: center; white-space: nowrap; }
  .worlds-compass .name { font-size: .78em; line-height: 1.3; }
  .worlds-compass .pip, .worlds-map .pip { width: 8px; height: 8px; box-sizing: border-box; background: var(--worlds-ink); border: 1px solid var(--worlds-bg-recessed); border-radius: 50%; }
  .worlds-compass .home .pip, .worlds-map .home .pip { background: var(--worlds-accent-bright); border-radius: 1px; }
  .worlds-compass .way .pip, .worlds-map .way .pip { background: var(--worlds-info); transform: rotate(45deg); border-radius: 1px; }
  .worlds-compass [class="mark mark"] .pip, .worlds-map [class^="point mark"] .pip { background: var(--worlds-danger); }

  /* Map (aged vellum parchment canvas inside hammered bronze frame) */
  .worlds-map { display: flex; justify-content: center; align-items: center; z-index: var(--worlds-z-panel); color: var(--worlds-ink); font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body); background: var(--worlds-bg-scrim); }
  .worlds-map[hidden], .worlds-map [hidden] { display: none !important; }
  .worlds-map .panel { display: flex; flex-direction: column; gap: 8px; width: min(72em, 94vw); height: min(92vh, 60em); box-sizing: border-box; padding: 14px 18px; }
  .worlds-map .head { display: flex; align-items: center; gap: 8px; }
  .worlds-map .title { flex: 1; margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-lg); color: var(--worlds-accent-bright); }
  .worlds-map .sheet {
    flex: 1;
    min-height: 0;
    background: url("product-content/ui-art/parchment-bg.png") repeat;
    border: 2px solid var(--worlds-accent-border);
    border-radius: 2px;
    box-shadow: inset 0 0 28px rgba(72, 46, 18, 0.36);
  }
  .worlds-map .shape.heath { fill: #b5a184; }
  .worlds-map .shape.meadow { fill: #a5ad7c; }
  .worlds-map .shape.low, .worlds-map .low { fill: #8a7a5f; }
  .worlds-map .shape.wall, .worlds-map .wall { fill: #453d33; }
  .worlds-map .floor { fill: rgba(232, 220, 192, 0.72); }
  .worlds-map .tiles { shape-rendering: crispEdges; }
  .worlds-map .tiles.beneath { opacity: .3; }
  .worlds-map .point { display: flex; align-items: center; color: var(--worlds-ink-dark); }
  .worlds-map .point .pip { flex: none; width: 12px; height: 12px; }
  .worlds-map .point .name { position: absolute; left: 16px; max-width: 16em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; padding: 0 5px; font-size: .88em; background: rgba(232, 220, 192, 0.9); border: 1px solid rgba(105, 74, 36, 0.4); border-radius: 2px; }
  .worlds-map .point.chosen .name { background: #fff8e8; font-weight: 700; }
  .worlds-map .point.chosen .pip { outline: 2px solid var(--worlds-ink-dark); }
  .worlds-map .here { width: 18px; height: 30px; background: var(--worlds-danger); clip-path: polygon(50% 0, 100% 100%, 50% 78%, 0 100%); }
  .worlds-map .cross { width: 22px; height: 22px; background: linear-gradient(#14191d, #14191d) 50% / 1px 100% no-repeat, linear-gradient(#14191d, #14191d) 50% / 100% 1px no-repeat; }
  .worlds-map .north { position: absolute; top: 8px; right: 12px; color: var(--worlds-ink-dark); font-family: var(--worlds-font-display); font-weight: 700; }
  .worlds-map .north::before { content: "↑ "; }
  .worlds-map .waits { color: var(--worlds-ink-dark); font-size: 1.2em; }
  .worlds-map .foot { display: grid; grid-template-columns: 1fr auto; gap: 4px 12px; align-items: center; min-height: 4.4em; align-content: start; }
  .worlds-map .said { min-height: 1.3em; margin: 0; }
  .worlds-map .acts, .worlds-map .writing, .worlds-map .ready { display: flex; gap: 6px; align-items: center; }
  .worlds-map .text { width: 18em; padding: 4px 8px; font: inherit; color: var(--worlds-ink-dark); background: var(--worlds-bg-parchment); border: 1px solid var(--worlds-accent); border-radius: 2px; }
  .worlds-map .word { min-width: 6em; text-align: center; color: var(--worlds-ink-muted); }
  .worlds-map .keys { grid-column: 1 / -1; margin: 0; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }

  /* Quest Journal & Codex (vellum parchment folio + crimson wax seals) */
  .worlds-journal { display: flex; justify-content: center; align-items: center; z-index: var(--worlds-z-panel); color: var(--worlds-ink); font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body); background: var(--worlds-bg-scrim); }
  .worlds-journal[hidden], .worlds-journal [hidden] { display: none !important; }
  .worlds-journal .panel { display: flex; flex-direction: column; gap: 8px; width: min(64em, 94vw); height: min(90vh, 52em); box-sizing: border-box; padding: 14px 18px; }
  .worlds-journal .head { display: flex; align-items: center; gap: 8px; padding-bottom: 2px; border-bottom: none; }
  .worlds-journal .title { flex: 1; margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-xl); color: var(--worlds-accent-bright); letter-spacing: .02em; }
  .worlds-journal .mode-tabs { display: flex; gap: 6px; }
  .worlds-journal .tabs { margin-bottom: 6px; }
  .worlds-journal .quests { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 10px; }
  .worlds-journal .quest-toolbar { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
  .worlds-journal .quest-filters { display: flex; flex-wrap: wrap; gap: 5px; }
  .worlds-journal .quest-search { flex: 1; min-width: 10rem; padding: 5px 10px; font: inherit; font-size: var(--worlds-font-size-sm); color: var(--worlds-ink); background: linear-gradient(180deg, #0b0a08, #171410); border: 1px solid #6b5431; border-radius: 2px; }
  .worlds-journal .quest-split { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(15rem, 35%) 1fr; gap: 12px; }
  @media (max-width: 780px) { .worlds-journal .quest-split { grid-template-columns: 1fr; } }
  .worlds-journal .quest-list {
    position: relative;
    overflow-y: auto;
    padding: 10px 14px 10px 10px;
    background: linear-gradient(180deg, rgba(14, 12, 10, 0.8), rgba(10, 9, 8, 0.88));
    border: 1px solid rgba(114, 92, 58, 0.52);
    border-radius: 2px;
  }
  .worlds-journal .quest-detail {
    position: relative;
    overflow-y: auto;
    padding: 16px 20px;
    background:
      linear-gradient(180deg, rgba(255, 248, 228, 0.14), rgba(164, 130, 78, 0.12)),
      url("product-content/ui-art/parchment-bg.png") repeat,
      #dfd1ae;
    color: #24180d;
    text-shadow: none;
    border: 2px solid #7d5f34;
    border-radius: 2px;
    box-shadow: inset 0 0 28px rgba(72, 46, 18, 0.34), 0 4px 14px rgba(0, 0, 0, 0.55);
  }
  .worlds-journal .quest-item {
    padding: 8px 10px;
    margin-bottom: 6px;
    background: linear-gradient(180deg, #221d17, #17130f);
    border: 1px solid rgba(110, 87, 54, 0.45);
    border-radius: 2px;
  }
  .worlds-journal .quest-item.chosen { border-color: var(--worlds-accent-bright); background: rgba(217, 164, 75, 0.22); }
  .worlds-journal .quest-item.tracked { border-left: 3px solid var(--worlds-accent-bright); }
  .worlds-journal .quest-item-title { font-family: var(--worlds-font-display); font-weight: 700; color: var(--worlds-ink-strong); }
  .worlds-journal .quest-item-meta { font-size: var(--worlds-font-size-xs); color: var(--worlds-ink-muted); margin-top: 2px; }
  .worlds-journal .quest-detail-head {
    display: flex;
    align-items: center;
    gap: 10px;
    justify-content: space-between;
    padding-bottom: 8px;
    border-bottom: 1px solid rgba(105, 74, 36, 0.42);
  }
  .worlds-journal .quest-detail-title { margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-lg); color: #3a1d0b; }
  .worlds-journal .quest-detail .pin {
    background: linear-gradient(180deg, #3c2916, #24170b);
    color: #f7e4b8;
    border-color: #7d5f34;
  }
  .worlds-journal .quest-detail .pin.on {
    background: linear-gradient(180deg, #91251c, #5d140e);
    border-color: #d49e54;
    color: #fff2d4;
  }
  .worlds-journal .quest-meta-chips { display: flex; flex-wrap: wrap; gap: 6px; margin: 10px 0; }
  .worlds-journal .quest-chip {
    padding: 2px 9px;
    font-size: var(--worlds-font-size-xs);
    font-weight: 600;
    border-radius: 2px;
    background: rgba(84, 56, 26, 0.14);
    border: 1px solid rgba(105, 74, 36, 0.45);
    color: #3a2613;
  }
  .worlds-journal .quest-chip.status {
    border-color: #d49e54;
    color: #fce9c8;
    background: linear-gradient(180deg, #91251c, #5d140e);
    font-weight: 700;
    letter-spacing: .04em;
    text-transform: uppercase;
    box-shadow: 0 2px 4px rgba(0, 0, 0, 0.35);
  }
  .worlds-journal .quest-summary { margin: 8px 0 12px; color: #2a1c0f; font-family: var(--worlds-font-serif); font-size: 1.04em; line-height: 1.5; }
  .worlds-journal .quest-detail h4,
  .worlds-journal .quest-detail .under { color: #5c3314; border-bottom: 1px solid rgba(105, 74, 36, 0.28); padding-bottom: 2px; }
  .worlds-journal .quest-objectives { list-style: none; padding: 0; margin: 6px 0 14px; display: flex; flex-direction: column; gap: 6px; color: #24180d; }
  .worlds-journal .objective.status-completed { color: #1f5c2e; font-weight: 600; }
  .worlds-journal .objective.status-failed { color: #8c2218; text-decoration: line-through; }
  .worlds-journal .objective.status-optional { color: #5e4429; font-style: italic; }
  .worlds-journal .chronicle-entry {
    margin: 0 0 7px;
    padding: 7px 11px;
    background: rgba(68, 44, 18, 0.09);
    border-left: 3px solid #8a5e27;
    font-family: var(--worlds-font-serif);
    font-size: var(--worlds-font-size-sm);
    color: #362413;
  }
  .worlds-journal .button { padding: 4px 11px; font-weight: 600; font-size: var(--worlds-font-size-sm); }
  .worlds-journal .button.cannot { opacity: .45; }
  .worlds-journal .list, .worlds-journal .nothing, .worlds-journal .reading, .worlds-journal .writing { flex: 1; min-height: 0; }
  .worlds-journal .list { position: relative; overflow: auto; padding-right: 14px; }
  .worlds-journal .nothing { margin: 0; color: var(--worlds-ink-muted); }
  .worlds-journal .under { margin: 10px 0 4px; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-xs); font-weight: 700; text-transform: uppercase; letter-spacing: .06em; color: var(--worlds-accent-bright); }
  .worlds-journal .line { padding: 6px 10px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; background: linear-gradient(180deg, #221d17, #17130f); border: 1px solid rgba(110, 87, 54, 0.45); border-radius: 2px; margin-bottom: 4px; }
  .worlds-journal .line.chosen { border-color: var(--worlds-accent-bright); background: rgba(217, 164, 75, 0.22); }
  .worlds-journal .reading, .worlds-journal .writing { display: flex; flex-direction: column; gap: 8px; }
  .worlds-journal .by { margin: 0; font-style: italic; color: var(--worlds-ink-muted); }
  .worlds-journal .sheet {
    flex: 1;
    min-height: 0;
    padding: 18px 22px;
    color: #24180d;
    background: url("product-content/ui-art/parchment-bg.png") repeat;
    border: 2px solid #7d5f34;
    box-shadow: inset 0 0 28px rgba(72, 46, 18, 0.34);
    margin: 4px;
    border-radius: 2px;
    font: 1.12em / 1.58 var(--worlds-font-serif);
    text-shadow: none;
  }
  .worlds-journal .pages { display: flex; align-items: center; justify-content: center; gap: 16px; }
  .worlds-journal .at { min-width: 5em; text-align: center; font-family: var(--worlds-font-mono); }
  .worlds-journal .text { flex: 1; min-height: 5em; resize: none; padding: 8px 10px; font: inherit; color: #24180d; background: url("product-content/ui-art/parchment-bg.png") repeat; border: 2px solid #7d5f34; border-radius: 2px; }
  .worlds-journal .letters { display: flex; flex-direction: column; gap: 4px; align-items: center; }
  .worlds-journal .row { display: flex; gap: 4px; }
  .worlds-journal .letter { min-width: 1.2em; padding: 2px 7px; text-align: center; border-width: 2px; }
  .worlds-journal .letter.chosen { border-color: var(--worlds-accent-bright); }
  .worlds-journal .letter.on { background: var(--worlds-accent-border); }
  .worlds-journal .foot { display: flex; flex-direction: column; gap: 6px; }
  .worlds-journal .said { min-height: 1.3em; margin: 0; color: var(--worlds-warning); }
  .worlds-journal .acts { display: flex; flex-wrap: wrap; gap: 6px; }
  .worlds-journal .keys { min-height: 2.2em; margin: 0; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }

  /* Loading & Console */
  .worlds-loading { z-index: var(--worlds-z-loading); box-sizing: border-box; display: flex; justify-content: center; align-items: center; color: var(--worlds-ink); font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body); background: var(--worlds-bg); }
  .worlds-words { z-index: var(--worlds-z-console); }
  .worlds-loading[hidden] { display: none !important; }
  .worlds-words:not([hidden]):not(.passive) ~ .worlds-loading { padding-left: calc(clamp(22rem, 36vw, 38rem) + 32px); }
  .worlds-loading:has(~ .worlds-developer:not([hidden])) { padding-right: calc(clamp(26rem, 38%, 40rem) + 16px); }
  .worlds-loading .panel { display: flex; flex-direction: column; gap: 10px; width: min(28em, 100%); margin: 0 10px; }
  .worlds-loading .title, .worlds-loading .says { margin: 0; }
  .worlds-loading .title { font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-xl); color: var(--worlds-accent-bright); }
  .worlds-loading .says { color: var(--worlds-ink-muted); }
  .worlds-loading .trouble { margin: 0; color: var(--worlds-warning); }
  .worlds-loading .go-on { align-self: flex-start; padding: 6px 14px; background: var(--worlds-bg-slot); border: 1px solid var(--worlds-accent); border-radius: 2px; }
  .worlds-loading .bar { height: 8px; overflow: hidden; background: #0a0908; border: 1px solid #6b5431; border-radius: 2px; }
  .worlds-loading .done { height: 100%; background: linear-gradient(90deg, var(--worlds-accent-border), var(--worlds-accent-bright)); }
  .worlds-loading .moving .done { width: 30%; animation: worlds-loading 1.2s ease-in-out infinite alternate; }
  @keyframes worlds-loading { from { transform: translateX(0); } to { transform: translateX(233%); } }

  /* Talking Panel */
  .worlds-talk[hidden], .worlds-talk [hidden] { display: none !important; }
  .worlds-talk .head { display: flex; align-items: center; gap: 8px; }
  .worlds-talk .title { flex: 1; margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-lg); color: var(--worlds-accent-bright); }
  .worlds-talk .button { padding: 3px 10px; font-size: .9em; }
  .worlds-talk .topics { display: flex; flex-direction: column; gap: 5px; }
  .worlds-talk .topic { display: grid; grid-template-columns: auto 1fr auto; gap: 2px 8px; align-items: baseline; padding: 6px 9px; background: linear-gradient(180deg, #221d17, #17130f); border: 1px solid rgba(110, 87, 54, 0.48); border-radius: 2px; }
  .worlds-talk .topic:hover { background: #2d261d; border-color: var(--worlds-accent-border); }
  .worlds-talk .topic.chosen { border-color: var(--worlds-accent-bright); background: rgba(217, 164, 75, 0.22); }
  .worlds-talk .topic.cannot { opacity: .62; }
  .worlds-talk .number { min-width: 1.5em; text-align: center; padding: 0 4px; font-family: var(--worlds-font-mono); font-size: .82em; font-weight: 700; color: var(--worlds-accent-bright); background: #0e0c0a; border: 1px solid #6b5431; border-radius: 2px; }
  .worlds-talk .said { min-height: 1.3em; margin: 0; color: var(--worlds-warning); font-size: var(--worlds-font-size-sm); }
  .worlds-talk .said:empty { display: none; }
  .worlds-talk .keys { margin: 0; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }
  .worlds-talk {
    position: fixed;
    left: calc(clamp(22rem, 36vw, 38rem) + 32px);
    bottom: 16px;
    width: min(30rem, calc(100vw - clamp(22rem, 36vw, 38rem) - 48px));
    max-height: 55vh;
    overflow: auto;
    display: flex;
    flex-direction: column;
    gap: 8px;
    box-sizing: border-box;
    padding: 13px 15px;
    color: var(--worlds-ink);
    font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body);
    z-index: var(--worlds-z-talk);
  }
  @media (max-width: 900px) { .worlds-talk { left: 16px; right: 16px; width: auto; bottom: 12.5rem; } }
  .worlds-talk .topic.asked .text { color: var(--worlds-ink-muted); }
  .worlds-talk .asked-mark { color: var(--worlds-success); font-weight: 700; font-size: .9em; }
  .worlds-talk .why { grid-column: 2 / -1; color: var(--worlds-warning); font-size: var(--worlds-font-size-xs); }

  /* Real Engine Settings Controls (Group Headings, Toggles, Presets, Keybind Slots, Meta Badges) */
  .worlds-game-menu__group-heading {
    margin: 14px 0 4px;
    padding: 0 2px 5px;
    font-family: var(--worlds-font-display);
    font-size: var(--worlds-font-size-sm);
    font-weight: 700;
    letter-spacing: .07em;
    text-transform: uppercase;
    color: var(--worlds-accent-bright);
    border-bottom: 1px solid rgba(158, 126, 76, 0.42);
    text-shadow: 0 1px 3px rgba(0, 0, 0, 0.85);
  }
  .worlds-game-menu__group-heading:first-child { margin-top: 2px; }
  .worlds-setting-meta {
    display: inline-flex;
    align-items: center;
    gap: 5px;
    margin-left: 6px;
  }
  .worlds-setting-meta__badge {
    padding: 1px 6px;
    border-radius: 2px;
    font-family: var(--worlds-font-mono);
    font-size: 10px;
    font-weight: 700;
    letter-spacing: .04em;
    text-transform: uppercase;
    border: 1px solid rgba(143, 107, 50, 0.58);
    background: rgba(14, 11, 8, 0.85);
    color: var(--worlds-accent-bright);
  }
  .worlds-setting-meta__badge.is-cost {
    border-color: rgba(196, 132, 54, 0.62);
    background: rgba(112, 66, 18, 0.34);
    color: #f6cf84;
  }
  .worlds-setting-meta__badge.is-pending {
    border-color: rgba(114, 168, 206, 0.62);
    background: rgba(34, 72, 102, 0.42);
    color: #cde8fa;
  }
  .worlds-setting-meta__refused {
    color: var(--worlds-danger);
    font-size: var(--worlds-font-size-xs);
    font-weight: 600;
  }
  .worlds-game-menu__reset-btn {
    padding: 4px 9px;
    background: linear-gradient(180deg, #2b241c 0%, #191511 100%);
    border: 1px solid #6e5736;
    border-radius: 2px;
    color: var(--worlds-ink-muted);
    font-family: var(--worlds-font-body);
    font-size: var(--worlds-font-size-xs);
    font-weight: 600;
    cursor: pointer;
  }
  .worlds-game-menu__reset-btn:hover,
  .worlds-game-menu__reset-btn:focus {
    border-color: var(--worlds-accent-bright);
    color: #fff6dc;
    box-shadow: 0 0 8px rgba(217, 164, 75, 0.3);
  }

  /* Sculpted wrought-iron & molten-gold Toggle switch */
  .worlds-toggle {
    display: inline-flex;
    align-items: center;
    gap: 10px;
    padding: 5px 12px 5px 8px;
    background: linear-gradient(180deg, #27211a 0%, #171410 100%);
    border: 1px solid #6e5736;
    border-top-color: #9e7e4c;
    border-bottom-color: #3a2d1b;
    border-radius: 2px;
    color: var(--worlds-ink);
    box-shadow:
      inset 0 1px 0 rgba(255, 232, 178, 0.14),
      0 2px 5px rgba(0, 0, 0, 0.52);
  }
  .worlds-toggle:hover:not(.is-disabled),
  .worlds-toggle:focus:not(.is-disabled) {
    border-color: var(--worlds-accent-bright);
    box-shadow: 0 0 10px rgba(217, 164, 75, 0.34);
  }
  .worlds-toggle__track {
    position: relative;
    width: 38px;
    height: 18px;
    border-radius: 2px;
    background: linear-gradient(180deg, #070605 0%, #191510 100%);
    border: 1px solid #6b5431;
    box-shadow: inset 0 2px 4px rgba(0, 0, 0, 0.9);
  }
  .worlds-toggle.is-on .worlds-toggle__track,
  .worlds-toggle[aria-checked="true"] .worlds-toggle__track {
    background: linear-gradient(180deg, rgba(217, 164, 75, 0.55) 0%, rgba(132, 86, 26, 0.72) 100%);
    border-color: var(--worlds-accent-bright);
    box-shadow: inset 0 1px 3px rgba(0, 0, 0, 0.55), 0 0 8px rgba(244, 207, 134, 0.36);
  }
  .worlds-toggle__thumb {
    position: absolute;
    top: 2px;
    left: 2px;
    width: 12px;
    height: 12px;
    border-radius: 1px;
    background: linear-gradient(180deg, #8e8270 0%, #52483c 100%);
    border: 1px solid #1a140e;
    box-shadow: 0 1px 3px rgba(0, 0, 0, 0.85);
    transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .worlds-toggle.is-on .worlds-toggle__thumb,
  .worlds-toggle[aria-checked="true"] .worlds-toggle__thumb {
    transform: translateX(20px);
    background: linear-gradient(180deg, #fff4d2 0%, var(--worlds-accent-bright) 52%, #a67120 100%);
    box-shadow: 0 0 6px rgba(255, 224, 152, 0.72);
  }
  .worlds-toggle__label {
    min-width: 3.4em;
    text-align: left;
    font-family: var(--worlds-font-display);
    font-size: var(--worlds-font-size-xs);
    font-weight: 700;
    letter-spacing: .04em;
    text-transform: uppercase;
    color: var(--worlds-ink-muted);
  }
  .worlds-toggle.is-on .worlds-toggle__label,
  .worlds-toggle[aria-checked="true"] .worlds-toggle__label {
    color: #fff3d2;
  }

  /* Hammered-bronze Graphics Quality Preset Bar */
  .worlds-presets {
    display: inline-flex;
    flex-wrap: wrap;
    gap: 6px;
  }
  .worlds-presets__btn {
    padding: 6px 13px;
    background: linear-gradient(180deg, #2d2720 0%, #1c1814 54%, #14110e 100%);
    border: 1px solid #6e5736;
    border-top-color: #9e7e4c;
    border-bottom-color: #3a2d1b;
    border-radius: 2px;
    color: var(--worlds-ink);
    font-family: var(--worlds-font-display);
    font-size: var(--worlds-font-size-xs);
    font-weight: 700;
    letter-spacing: .04em;
    text-transform: uppercase;
    box-shadow: inset 0 1px 0 rgba(255, 232, 178, 0.16), 0 2px 5px rgba(0, 0, 0, 0.55);
  }
  .worlds-presets__btn:hover:not(.is-disabled),
  .worlds-presets__btn:focus:not(.is-disabled) {
    background: linear-gradient(180deg, #3c3224 0%, #272017 55%, #1c1610 100%);
    border-color: var(--worlds-accent-bright);
    color: #fff8e2;
    box-shadow: inset 0 1px 0 rgba(255, 238, 194, 0.34), 0 0 10px rgba(217, 164, 75, 0.36);
  }
  .worlds-presets__btn.is-active,
  .worlds-presets__btn[aria-pressed="true"] {
    background: linear-gradient(180deg, rgba(217, 164, 75, 0.45) 0%, rgba(145, 98, 34, 0.5) 55%, rgba(92, 60, 18, 0.62) 100%);
    border-color: var(--worlds-accent-bright);
    color: #fff8e2;
    box-shadow: inset 0 1px 0 rgba(255, 240, 198, 0.42), 0 0 12px rgba(217, 164, 75, 0.38);
  }

  /* Engraved Keybinding Slots & Clash Banner */
  .worlds-keybind {
    display: inline-flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 6px;
  }
  .worlds-keybind__slot {
    min-width: 6.4em;
    padding: 5px 10px;
    background: linear-gradient(180deg, #161310 0%, #0d0b09 100%);
    border: 1px solid #755b35;
    border-top-color: #9e7e4c;
    border-radius: 2px;
    color: #f6e8c8;
    font-family: var(--worlds-font-mono);
    font-size: var(--worlds-font-size-xs);
    font-weight: 700;
    box-shadow: inset 0 2px 4px rgba(0, 0, 0, 0.78), 0 1px 2px rgba(0, 0, 0, 0.5);
  }
  .worlds-keybind__slot:hover:not(.is-disabled),
  .worlds-keybind__slot:focus:not(.is-disabled) {
    background: linear-gradient(180deg, #32281c 0%, #1d1710 100%);
    border-color: var(--worlds-accent-bright);
    color: #fff8e2;
    box-shadow: 0 0 10px rgba(244, 207, 134, 0.42);
  }
  .worlds-keybind__slot.is-empty {
    color: var(--worlds-ink-muted);
    border-color: rgba(114, 92, 58, 0.42);
    background: rgba(10, 9, 8, 0.62);
  }
  .worlds-keybind__slot.is-missing {
    border-color: var(--worlds-danger);
    color: #ffbeb0;
    background: rgba(94, 28, 20, 0.42);
  }
  .worlds-keybind__slot.is-listening {
    border-color: #ffe39e;
    background: linear-gradient(180deg, rgba(217, 164, 75, 0.46), rgba(128, 82, 22, 0.58));
    color: #fffbe8;
    box-shadow: 0 0 14px rgba(255, 222, 138, 0.65);
  }
  .worlds-keybind__manner {
    padding: 5px 9px;
    background: linear-gradient(180deg, #2b241c 0%, #181410 100%);
    border: 1px solid #6e5736;
    border-radius: 2px;
    color: var(--worlds-accent-bright);
    font-family: var(--worlds-font-display);
    font-size: var(--worlds-font-size-xs);
    font-weight: 700;
    letter-spacing: .04em;
    text-transform: uppercase;
  }
  .worlds-keybind-clash {
    padding: 10px 14px;
    background: linear-gradient(180deg, rgba(84, 30, 20, 0.85), rgba(48, 16, 11, 0.92));
    border: 1px solid var(--worlds-danger);
    border-left: 3px solid var(--worlds-accent-bright);
    border-radius: 2px;
    box-shadow: 0 6px 18px rgba(0, 0, 0, 0.65);
  }

  /* Main Gameplay Vitals HUD (Pillars of Eternity II x Stoneshard forged bronze & basalt plate) */
  .crossroads .worlds-vitals.is-bottom-left {
    left: 22px;
    bottom: 20px;
  }
  /* Lift passive lower-left text log cleanly above the bottom-left Vitals HUD */
  .worlds-words.passive {
    bottom: 152px !important;
    left: 22px !important;
  }
  .worlds-vitals__frame {
    align-items: center;
    gap: 13px;
    padding: 8px 14px 9px 10px;
    background:
      radial-gradient(ellipse at 18% 0%, rgba(217, 164, 75, 0.14) 0%, transparent 62%),
      linear-gradient(180deg, rgba(20, 16, 12, 0.78) 0%, rgba(10, 8, 6, 0.92) 100%),
      url("product-content/ui-art/panel-slate-bg.png") repeat,
      #14100c;
    background-clip: padding-box;
    border: 13px solid transparent;
    border-image-source: url("product-content/ui-art/panel-frame-9slice.png");
    border-image-slice: 116;
    border-image-width: 18px;
    border-image-outset: 0px;
    border-image-repeat: stretch;
    border-radius: 0;
    box-shadow:
      inset 0 0 18px rgba(0, 0, 0, 0.78),
      0 12px 30px rgba(0, 0, 0, 0.84);
  }
  .worlds-vitals__portrait {
    gap: 3px;
  }
  .worlds-vitals__portrait-img {
    width: 54px;
    height: 64px;
    object-fit: cover;
    object-position: center top;
    border: 2px solid var(--worlds-accent-border);
    border-top-color: var(--worlds-accent-bright);
    border-radius: 2px;
    background: #0d0a08;
    box-shadow:
      inset 0 0 0 1px rgba(255, 232, 178, 0.34),
      0 4px 12px rgba(0, 0, 0, 0.86);
  }
  .worlds-vitals__caption {
    font-family: var(--worlds-font-display);
    font-size: 11px;
    font-weight: 700;
    letter-spacing: .06em;
    text-transform: uppercase;
    color: var(--worlds-accent-bright);
    text-shadow: 0 1px 3px rgba(0, 0, 0, 0.95);
  }
  .worlds-vitals__content {
    min-width: 14.5rem;
    gap: 6px;
  }
  .worlds-vitals__gauges {
    gap: 6px;
  }
  .worlds-vitals__label {
    font-family: var(--worlds-font-display);
    font-size: 11px;
    font-weight: 700;
    letter-spacing: .05em;
    text-transform: uppercase;
    color: #efe2c4;
  }
  .worlds-vitals__value {
    font-family: var(--worlds-font-mono);
    font-size: 11px;
    font-weight: 700;
    color: #d8c7a3;
  }
  .worlds-vitals__track {
    height: 11px;
    border-radius: 2px;
    background: linear-gradient(180deg, #060504 0%, #17130f 100%);
    border: 1px solid #755b35;
    border-top-color: #42331e;
    border-bottom-color: #9e7e4c;
    box-shadow:
      inset 0 2px 5px rgba(0, 0, 0, 0.92),
      0 1px 0 rgba(255, 224, 166, 0.14);
  }
  .worlds-vitals__fill {
    border-radius: 1px;
    box-shadow:
      inset 0 1px 0 rgba(255, 255, 255, 0.36),
      inset 0 -2px 2px rgba(0, 0, 0, 0.45);
  }
  .worlds-vitals__gauge[data-tone="health"] .worlds-vitals__fill {
    background: linear-gradient(180deg, #e05842 0%, #a1291b 58%, #69160d 100%);
  }
  .worlds-vitals__gauge[data-tone="stamina"] .worlds-vitals__fill {
    background: linear-gradient(180deg, #86cf70 0%, #488c3e 58%, #295922 100%);
  }
  .worlds-vitals__gauge[data-tone="sustenance"] .worlds-vitals__fill {
    background: linear-gradient(180deg, #f0c25d 0%, #b87c22 58%, #7c4d10 100%);
  }
  .worlds-vitals__gauge[data-tone="warmth"] .worlds-vitals__fill {
    background: linear-gradient(180deg, #82bede 0%, #467ba1 58%, #294e69 100%);
  }
  .worlds-vitals__gauge[data-tone="air"] .worlds-vitals__fill {
    background: linear-gradient(180deg, #74d9ee 0%, #2e8eab 58%, #1a586e 100%);
  }
  .worlds-vitals__gauge.is-draining .worlds-vitals__track {
    border-color: #ffe094;
    box-shadow:
      inset 0 2px 4px rgba(0, 0, 0, 0.88),
      0 0 10px rgba(244, 207, 134, 0.52);
  }
  .worlds-vitals__gauge.is-draining .worlds-vitals__fill {
    filter: brightness(1.14);
  }
  .worlds-vitals__gauge.is-low .worlds-vitals__track,
  .worlds-vitals__gauge.is-exhausted .worlds-vitals__track {
    border-color: #e05842;
    box-shadow:
      inset 0 2px 4px rgba(0, 0, 0, 0.88),
      0 0 10px rgba(224, 88, 66, 0.55);
  }
  .worlds-vitals__effects {
    gap: 5px;
    margin-top: 1px;
  }
  .worlds-vitals__effect {
    padding: 1px 7px;
    border-radius: 2px;
    font-family: var(--worlds-font-display);
    font-size: 10px;
    font-weight: 700;
    letter-spacing: .04em;
    text-transform: uppercase;
    box-shadow: 0 2px 5px rgba(0, 0, 0, 0.65);
  }
  .worlds-vitals__effect.is-buff {
    border-color: #c89d4c;
    background: linear-gradient(180deg, rgba(84, 128, 60, 0.72), rgba(44, 74, 30, 0.86));
    color: #fff6dc;
  }
  .worlds-vitals__effect.is-ailment {
    border-color: #d96b52;
    background: linear-gradient(180deg, rgba(138, 34, 24, 0.82), rgba(84, 18, 12, 0.92));
    color: #ffe8e0;
  }
  .worlds-vitals__effect.is-need {
    border-color: #d8a657;
    background: linear-gradient(180deg, rgba(132, 86, 26, 0.78), rgba(78, 48, 12, 0.9));
    color: #fff3d4;
  }
  @media (min-width: 2400px) {
    .worlds-vitals__portrait-img { width: 70px; height: 84px; }
    .worlds-vitals__content { min-width: 19rem; gap: 8px; }
    .worlds-vitals__track { height: 14px; }
    .worlds-vitals__label, .worlds-vitals__value { font-size: 14px; }
    .worlds-words.passive { bottom: 196px !important; }
  }

  /* =====================================================================
   * Mount & Blade Overland Travel HUD — Crossroads CRPG Skin
   * ("Pillars of Eternity II: Deadfire x Stoneshard")
   * Pure CSS skin layered over Rusty Worlds' worlds-travel.ts — zero forks.
   * ===================================================================== */
  :root {
    --worlds-travel-surface: rgba(18, 14, 10, 0.88);
    --worlds-travel-surface-strong: rgba(16, 12, 9, 0.94);
    --worlds-travel-route-active: #f7d58b;
    --worlds-travel-route-preview: #98cfe6;
    --worlds-travel-friendly: #88bf72;
    --worlds-travel-neutral: #d9a44b;
    --worlds-travel-hostile: #df6149;
    --worlds-travel-marker-bg: rgba(20, 16, 12, 0.92);
    --worlds-travel-marker-border: #9e7e4c;
  }

  body[data-travel-open="true"] .worlds-developer__opener {
    display: none !important;
  }

  /* Forged 9-slice hammered-bronze framing over carved basalt on top bar, side rails, and bottom dock */
  .worlds-travel__top,
  .worlds-travel__bottom {
    background:
      radial-gradient(ellipse at 50% 0%, rgba(217, 164, 75, 0.14) 0%, transparent 58%),
      linear-gradient(180deg, rgba(20, 16, 12, 0.62) 0%, rgba(10, 8, 6, 0.88) 100%),
      url("product-content/ui-art/panel-slate-bg.png") repeat,
      #14100c;
    background-clip: padding-box;
    border: 14px solid transparent;
    border-image-source: url("product-content/ui-art/panel-frame-9slice.png");
    border-image-slice: 116;
    border-image-width: 20px;
    border-image-outset: 0px;
    border-image-repeat: stretch;
    border-radius: 0;
    box-shadow:
      inset 0 0 22px rgba(0, 0, 0, 0.78),
      0 14px 36px rgba(0, 0, 0, 0.82);
  }
  .worlds-travel__top {
    top: 10px;
    left: 12px;
    right: 12px;
    padding: 7px 14px;
  }
  .worlds-travel__bottom {
    left: 12px;
    right: 12px;
    bottom: 10px;
    padding: 8px 14px;
  }
  .worlds-travel__rail {
    top: 108px;
    bottom: 168px;
    width: min(17.8rem, 22vw);
    background:
      linear-gradient(180deg, rgba(20, 16, 12, 0.66) 0%, rgba(10, 8, 6, 0.86) 100%),
      url("product-content/ui-art/panel-slate-bg.png") repeat,
      #14100c;
    background-clip: padding-box;
    border: 11px solid transparent;
    border-image-source: url("product-content/ui-art/panel-frame-9slice.png");
    border-image-slice: 116;
    border-image-width: 16px;
    border-image-outset: 0px;
    border-image-repeat: stretch;
    border-radius: 0;
    box-shadow:
      inset 0 0 18px rgba(0, 0, 0, 0.76),
      0 12px 30px rgba(0, 0, 0, 0.8);
  }
  .worlds-travel__rail.is-left { left: 12px; }
  .worlds-travel__rail.is-right { right: 12px; }
  .worlds-travel__rail-title {
    font-family: var(--worlds-font-display);
    font-size: 11px;
    letter-spacing: .1em;
    color: var(--worlds-accent-bright);
    border-bottom: 1px solid rgba(158, 126, 76, 0.44);
    padding-bottom: 5px;
    margin-bottom: 2px;
  }

  /* Engraved title, clock & weather pills */
  .worlds-travel__title {
    font-family: var(--worlds-font-display);
    font-size: 1.15rem;
    letter-spacing: .04em;
    color: #fff3d2;
    text-shadow: 0 2px 6px rgba(0, 0, 0, 0.9);
  }
  .worlds-travel__clock {
    padding: 1px 7px;
    background: linear-gradient(180deg, #1b1610, #0e0c09);
    border: 1px solid #8f6b32;
    border-radius: 2px;
    color: var(--worlds-accent-bright);
  }
  .worlds-travel__weather {
    color: #e9d9b6;
    font-weight: 600;
  }

  /* Hammered bronze speed & pace chips + primary command buttons */
  .worlds-travel__chip,
  .worlds-travel__mini-btn,
  .worlds-travel__btn,
  .worlds-travel__encounter-btn {
    white-space: nowrap;
    background: linear-gradient(180deg, #2f2820 0%, #1d1914 55%, #14110e 100%);
    border: 1px solid #755b35;
    border-top-color: #a68550;
    border-bottom-color: #3a2d1b;
    border-radius: 2px;
    color: #f3e8cf;
    box-shadow:
      inset 0 1px 0 rgba(255, 232, 178, 0.16),
      0 2px 5px rgba(0, 0, 0, 0.58);
    text-shadow: 0 1px 2px rgba(0, 0, 0, 0.85);
    font-family: var(--worlds-font-display);
    letter-spacing: .03em;
  }
  .worlds-travel__chip:hover,
  .worlds-travel__mini-btn:hover:not(:disabled),
  .worlds-travel__btn:hover:not(:disabled),
  .worlds-travel__encounter-btn:hover:not(:disabled) {
    background: linear-gradient(180deg, #403425 0%, #292117 55%, #1d1711 100%);
    border-color: var(--worlds-accent-bright);
    color: #fff8e2;
    box-shadow:
      inset 0 1px 0 rgba(255, 238, 194, 0.34),
      0 0 12px rgba(217, 164, 75, 0.38);
  }
  .worlds-travel__chip.is-active,
  .worlds-travel__chip[aria-pressed="true"],
  .worlds-travel__btn.is-primary,
  .worlds-travel__mini-btn[data-tone="primary"],
  .worlds-travel__encounter-btn[data-tone="primary"] {
    background: linear-gradient(180deg, rgba(217, 164, 75, 0.52) 0%, rgba(145, 98, 34, 0.58) 55%, rgba(92, 60, 18, 0.72) 100%);
    border-color: #ffe094;
    color: #fffaf0;
    box-shadow:
      inset 0 1px 0 rgba(255, 244, 210, 0.45),
      0 0 12px rgba(217, 164, 75, 0.42);
  }
  .worlds-travel__mini-btn[data-tone="danger"],
  .worlds-travel__encounter-btn[data-tone="danger"] {
    background: linear-gradient(180deg, rgba(168, 52, 36, 0.72) 0%, rgba(102, 26, 18, 0.85) 100%);
    border-color: #e0654d;
    color: #fff0ea;
    box-shadow: 0 0 10px rgba(217, 82, 62, 0.38);
  }

  /* Sculpted miniature gauges in top bar */
  .worlds-travel__gauge-track {
    height: 9px;
    border-radius: 2px;
    background: linear-gradient(180deg, #060504, #17130f);
    border: 1px solid #755b35;
    box-shadow: inset 0 2px 4px rgba(0, 0, 0, 0.9);
  }
  .worlds-travel__gauge[data-tone="health"] .worlds-travel__gauge-fill {
    background: linear-gradient(180deg, #e05842 0%, #9b2a1c 100%);
  }
  .worlds-travel__gauge[data-tone="stamina"] .worlds-travel__gauge-fill {
    background: linear-gradient(180deg, #86cf70 0%, #488c3e 100%);
  }
  .worlds-travel__gauge[data-tone="sustenance"] .worlds-travel__gauge-fill {
    background: linear-gradient(180deg, #f0c25d 0%, #b57c22 100%);
  }

  /* Aged-vellum route parchment card inside bottom dock */
  .worlds-travel__route-card {
    padding: 7px 12px;
    background:
      linear-gradient(180deg, rgba(235, 222, 190, 0.95) 0%, rgba(214, 196, 154, 0.94) 100%),
      url("product-content/ui-art/parchment-bg.png") center / cover no-repeat;
    border: 2px solid #8a6a3a;
    border-top-color: #c29a58;
    border-radius: 2px;
    box-shadow:
      inset 0 0 18px rgba(72, 48, 22, 0.24),
      0 4px 14px rgba(0, 0, 0, 0.52);
    color: #261b11;
    text-shadow: none;
  }
  .worlds-travel__route-dest {
    color: #26170b;
    font-family: var(--worlds-font-display);
    font-size: 1rem;
  }
  .worlds-travel__route-stats,
  .worlds-travel__route-costs,
  .worlds-travel__route-cond,
  .worlds-travel__route-idle {
    color: #3f2c1b;
    font-weight: 600;
  }
  .worlds-travel__route-pill {
    background: rgba(58, 40, 20, 0.14);
    border: 1px solid rgba(102, 72, 34, 0.52);
    color: #2c1e12;
  }
  .worlds-travel__route-kind {
    background: #6c4314;
    border-color: #3f2408;
    color: #fff3d2;
  }
  .worlds-travel__route-kind.is-preview {
    background: #23495e;
    border-color: #16303f;
    color: #e6f6fc;
  }
  .worlds-travel__progress {
    background: rgba(44, 30, 16, 0.22);
    border-color: #7c5c32;
  }
  .worlds-travel__progress-fill {
    background: linear-gradient(90deg, #b57c22, #e5a93e);
  }
  .worlds-travel__refusal {
    color: #8f1d14;
  }

  /* Overhead 3D landmark & painted party pins */
  .worlds-travel__marker {
    padding: 2px 7px 2px 3px;
    background: linear-gradient(180deg, rgba(24, 19, 14, 0.94), rgba(12, 10, 8, 0.96));
    border: 2px solid #9e7e4c;
    border-radius: 2px;
    box-shadow:
      inset 0 1px 0 rgba(255, 232, 178, 0.18),
      0 6px 16px rgba(0, 0, 0, 0.85);
  }
  .worlds-travel__marker-icon {
    width: 26px;
    height: 26px;
    filter: drop-shadow(0 2px 3px rgba(0, 0, 0, 0.85));
  }
  .worlds-travel__marker:not(.is-party):not(.is-selected):not(:hover) .worlds-travel__marker-sub {
    display: none;
  }
  .worlds-travel__marker-name {
    font-family: var(--worlds-font-display);
    font-size: 11px;
    letter-spacing: .03em;
    color: #fff4d6;
  }
  .worlds-travel__marker.is-party[data-disposition="hostile"] {
    background: linear-gradient(180deg, rgba(58, 18, 14, 0.94), rgba(32, 10, 8, 0.96));
    border-color: #df6149;
    box-shadow: 0 0 12px rgba(223, 97, 73, 0.48), 0 6px 16px rgba(0, 0, 0, 0.85);
  }
  .worlds-travel__marker.is-party[data-disposition="friendly"] {
    border-color: #93c47d;
  }
  .worlds-travel__party-pin {
    padding: 4px 10px 4px 6px;
    background: linear-gradient(180deg, rgba(26, 40, 62, 0.95), rgba(14, 22, 36, 0.97));
    border: 2px solid #ffe094;
    border-radius: 2px;
    box-shadow: 0 0 14px rgba(244, 207, 134, 0.58), 0 6px 18px rgba(0, 0, 0, 0.9);
  }
  .worlds-travel__party-icon {
    width: 28px;
    height: 28px;
    filter: drop-shadow(0 2px 3px rgba(0, 0, 0, 0.9));
  }
  .worlds-travel__party-label {
    font-family: var(--worlds-font-display);
    letter-spacing: .04em;
    color: #fff7e0;
  }

  /* Landmark & spotted party rail entries */
  .worlds-travel__landmark {
    background: linear-gradient(180deg, #252019, #16130f);
    border: 1px solid #5f4b2f;
    border-radius: 2px;
  }
  .worlds-travel__landmark.is-selected,
  .worlds-travel__landmark:hover {
    background: linear-gradient(180deg, rgba(217, 164, 75, 0.28), rgba(132, 86, 26, 0.34));
    border-color: var(--worlds-accent-bright);
  }
  .worlds-travel__party-card {
    background: linear-gradient(180deg, rgba(22, 18, 14, 0.9), rgba(12, 10, 8, 0.94));
    border: 1px solid #6b5431;
    border-radius: 2px;
    box-shadow: inset 0 1px 0 rgba(255, 232, 178, 0.12), 0 3px 10px rgba(0, 0, 0, 0.65);
  }
  .worlds-travel__party-card-icon {
    width: 30px;
    height: 30px;
    filter: drop-shadow(0 2px 3px rgba(0, 0, 0, 0.85));
  }

  /* Forged bronze & aged-vellum Encounter decision modal */
  .worlds-travel__encounter {
    background:
      linear-gradient(180deg, rgba(235, 222, 190, 0.96) 0%, rgba(212, 192, 148, 0.96) 100%),
      url("product-content/ui-art/parchment-bg.png") center / cover no-repeat;
    background-clip: padding-box;
    border: 20px solid transparent;
    border-image-source: url("product-content/ui-art/panel-frame-9slice.png");
    border-image-slice: 116;
    border-image-width: 26px;
    border-image-outset: 0px;
    border-image-repeat: stretch;
    border-radius: 0;
    color: #24180d;
    text-shadow: none;
    box-shadow:
      inset 0 0 28px rgba(72, 46, 18, 0.28),
      0 26px 72px rgba(0, 0, 0, 0.88);
  }
  .worlds-travel__encounter.is-forced {
    box-shadow:
      inset 0 0 34px rgba(126, 22, 16, 0.34),
      0 0 42px rgba(217, 74, 52, 0.45),
      0 26px 72px rgba(0, 0, 0, 0.9);
  }
  .worlds-travel__encounter-icon {
    width: 72px;
    height: 72px;
    filter: drop-shadow(0 4px 8px rgba(0, 0, 0, 0.52));
  }
  .worlds-travel__encounter-title {
    color: #241409;
    font-family: var(--worlds-font-display);
    text-shadow: none;
  }
  .worlds-travel__encounter-speaker,
  .worlds-travel__encounter-dist,
  .worlds-travel__encounter-note {
    color: #4f3520;
    font-weight: 700;
  }
  .worlds-travel__encounter-summary {
    color: #2a1c10;
    font-family: var(--worlds-font-serif);
    font-size: 1rem;
    line-height: 1.5;
  }
  .worlds-travel__encounter .worlds-travel__disposition-badge {
    background: #3d2814;
    border-color: #6b4b26;
    color: #f7e4bc;
  }
  .worlds-travel__encounter .worlds-travel__disposition-badge[data-disposition="hostile"] {
    background: #7c1f16;
    border-color: #b83a2c;
    color: #ffe8e2;
  }
  .worlds-travel__encounter .worlds-travel__disposition-badge[data-disposition="friendly"] {
    background: #284b22;
    border-color: #5a8c4e;
    color: #e8fae0;
  }

  /* Active & preview route strokes — explicit fill:none + no SVG filter/vector-effect for Servo 0.7.0 compatibility */
  .worlds-travel__route-line {
    fill: none !important;
    fill-opacity: 0 !important;
    vector-effect: none !important;
    stroke-linecap: round;
    stroke-linejoin: round;
    filter: none !important;
  }
  .worlds-travel__route-line.is-active {
    stroke: #f7d58b !important;
    stroke-width: 5 !important;
    stroke-dasharray: 18 12;
  }
  .worlds-travel__route-line.is-preview {
    stroke: #98e0ff !important;
    stroke-width: 4 !important;
    stroke-dasharray: 12 12;
  }
  .worlds-travel__keys {
    color: #cbbba0;
  }
  @media (min-width: 2400px) {
    .worlds-travel__marker-icon, .worlds-travel__party-card-icon { width: 32px; height: 32px; }
    .worlds-travel__encounter-icon { width: 92px; height: 92px; }
    .worlds-travel__rail { width: min(22rem, 21vw); top: 114px; bottom: 204px; }
  }
`;
