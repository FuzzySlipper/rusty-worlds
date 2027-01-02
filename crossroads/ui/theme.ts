/**
 * Crossroads high-craft reference RPG stylesheet layered exclusively on `--worlds-*` custom-property
 * tokens so downstream games (Dagger, Wandering, Chaos & Opportunity) can reskin with zero forks.
 *
 * Aesthetic direction: "Tavern Brass, Weathered Slate & Warm Parchment"
 * - Crisp serif display titles (`Georgia`), clean readable body sans, tabular monospace numerals.
 * - Bevelled brass borders, warm recessed iron/slate sockets, parchment reading surfaces with dark ink.
 * - Subtle ornamental radial wedges, equipment slot silhouettes, and WCAG AA contrast throughout.
 * - Fully responsive across 1080p, 1440p, and 4K, respecting `--worlds-text-scale`, High Contrast,
 *   and Reduced Motion (`--worlds-motion-scale`).
 */
import { EQUIP_SILHOUETTES } from './icons.js';

export const CROSSROADS_SKIN_CSS = `
  /* 4K & high-DPI proportional scaling so modals/menus stay lush and readable at 3840x2160 */
  @media (min-width: 2400px) {
    :root { --worlds-font-size-xs: calc(0.95rem * var(--worlds-text-scale)); --worlds-font-size-sm: calc(1.1rem * var(--worlds-text-scale)); --worlds-font-size-md: calc(1.25rem * var(--worlds-text-scale)); --worlds-font-size-lg: calc(1.5rem * var(--worlds-text-scale)); --worlds-font-size-xl: calc(1.9rem * var(--worlds-text-scale)); }
    .worlds-game-menu__frame { width: min(88rem, 90vw); max-height: min(88vh, 72rem); padding: 28px 34px; }
    .worlds-game-menu.is-main .worlds-game-menu__frame { width: min(40rem, 88vw); }
    .worlds-character__panel { width: min(88rem, 90vw); max-height: min(88vh, 72rem); padding: 28px 34px; }
    .worlds-journal .panel { width: min(86rem, 90vw); height: min(88vh, 70rem); }
    .worlds-map .panel { width: min(94rem, 90vw); height: min(88vh, 72rem); }
    .worlds-pack .side { width: min(44em, 44vw); }
    .worlds-pack .foot { width: min(90em, 92vw); }
    .worlds-game-menu__btn { padding: 14px 18px; }
    .worlds-game-menu__crest { width: 62px; height: 62px; }
  }

  /* Game menu polish */
  .worlds-game-menu__btn { padding: 8px 14px; }
  .worlds-game-menu__btn.is-primary {
    background: linear-gradient(180deg, rgb(217 164 75 / .34), rgb(164 114 42 / .28));
    border-color: var(--worlds-accent-bright);
  }
  .worlds-game-menu__btn.is-danger:first-of-type { margin-top: 4px; }
  .worlds-journal .tabs { margin-bottom: 6px; }

  /* Character sheet equipment silhouettes */
  .worlds-character__gear-slot { position: relative; padding-left: 50px; }
  .worlds-character__gear-slot::before {
    content: "";
    position: absolute;
    left: 10px;
    top: 50%;
    transform: translateY(-50%);
    width: 30px;
    height: 30px;
    background: var(--equip-art, none) center / contain no-repeat;
    opacity: .85;
  }
  .worlds-character__gear-slot[data-equip-slot="body"] { --equip-art: ${EQUIP_SILHOUETTES.body}; }
  .worlds-character__gear-slot[data-equip-slot="right-hand"] { --equip-art: ${EQUIP_SILHOUETTES['right-hand']}; }
  .worlds-character__gear-slot[data-equip-slot="left-hand"] { --equip-art: ${EQUIP_SILHOUETTES['left-hand']}; }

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
    padding: 3px 12px;
    border-left: 3px solid var(--worlds-accent);
    background: linear-gradient(90deg, rgb(14 16 19 / .62), transparent);
    border-radius: 0 var(--worlds-radius-sm) var(--worlds-radius-sm) 0;
    font-family: var(--worlds-font-display);
    letter-spacing: .015em;
  }
  .crossroads .quest-tracker {
    position: absolute;
    top: calc(68px + var(--down, 0em));
    right: 26px;
    max-width: min(20rem, 28vw);
    padding: 8px 12px;
    background: linear-gradient(270deg, rgb(16 18 22 / .78), rgb(16 18 22 / .36));
    border-right: 3px solid var(--worlds-accent);
    border-radius: var(--worlds-radius-sm) 0 0 var(--worlds-radius-sm);
    text-align: right;
  }
  .crossroads .quest-tracker[hidden] { display: none; }
  .crossroads .quest-tracker__label {
    font-size: var(--worlds-font-size-xs);
    font-weight: 700;
    letter-spacing: .06em;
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
    top: calc(24px + var(--down, 0em) + 3.2em);
    left: 26px;
    max-width: min(44ch, calc(100% - 56px));
    margin: -4px -8px;
    padding: 5px 10px;
    white-space: pre-line;
    background: rgb(16 18 22 / .56);
    border: 1px solid var(--worlds-border-subtle);
    border-radius: var(--worlds-radius-sm);
  }
  .crossroads .notice:empty { display: none; }
  .crossroads:has(~ .ring:not([hidden])) .notice { right: calc(min(430px, 45vw) + 32px); }
  .crossroads .time {
    position: absolute;
    top: calc(22px + var(--down, 0em));
    right: 26px;
    margin: 0;
    padding: 2px 10px;
    background: rgb(14 16 19 / .58);
    border: 1px solid var(--worlds-border-subtle);
    border-radius: var(--worlds-radius-pill);
    font-family: var(--worlds-font-mono);
    font-size: var(--worlds-font-size-sm);
    color: var(--worlds-accent-bright);
  }
  .crossroads .saving {
    position: absolute;
    top: calc(24px + var(--down, 0em) + 2em);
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
    padding: 4px 12px;
    background: rgb(16 18 22 / .72);
    border: 1px solid var(--worlds-accent-border);
    border-radius: var(--worlds-radius-pill);
    white-space: pre;
    font-weight: 600;
    color: var(--worlds-ink-strong);
  }
  .crossroads .use:empty { display: none; }
  .crossroads .aim {
    position: absolute;
    top: 50%;
    left: 50%;
    width: 6px;
    height: 6px;
    transform: translate(-50%, -50%) rotate(45deg);
    border: 1px solid rgb(16 18 22 / .9);
    background: var(--worlds-ink);
    box-shadow: 0 0 6px rgb(217 164 75 / .5);
  }

  /* Compact bottom-right active hotbar strip */
  .crossroads .hotbar {
    align-self: flex-end;
    max-width: 30em;
    margin: 0 0 10px;
    padding: 6px;
    list-style: none;
    text-align: right;
    background: var(--worlds-bg-panel);
    border: var(--worlds-border-width) solid var(--worlds-accent-border);
    border-radius: var(--worlds-radius-md);
    box-shadow: var(--worlds-shadow-md);
  }
  .crossroads .hotbar:empty, .crossroads .hotbar[hidden] { display: none; }
  .crossroads .hotbar li {
    display: flex;
    align-items: center;
    justify-content: flex-end;
    gap: 8px;
    padding: 3px 9px;
    border-right: 3px solid transparent;
    border-radius: var(--worlds-radius-sm);
    transition: background-color var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .crossroads .hotbar .cannot { color: var(--worlds-ink-muted); opacity: .78; }
  .crossroads .hotbar .chosen {
    border-right-color: var(--worlds-accent);
    background: var(--worlds-accent-soft);
    color: var(--worlds-ink-strong);
    font-weight: 600;
  }
  .crossroads .hotbar .chosen.cannot { color: var(--worlds-warning); }
  .crossroads .hotbar .picture { width: 1.75em; height: 1.75em; order: 1; }

  /* Ornamental menu crest */
  .worlds-game-menu__crest {
    width: 48px;
    height: 48px;
    padding: 3px;
    box-sizing: border-box;
    border-radius: 50%;
    background: var(--worlds-bg-recessed);
    border: 1px solid var(--worlds-accent-border);
    box-shadow: var(--worlds-shadow-sm);
    object-fit: contain;
    flex: none;
  }
  .worlds-game-menu__frame,
  .worlds-character__panel,
  .worlds-pack .side,
  .worlds-pack .foot,
  .worlds-map .panel,
  .worlds-journal .panel,
  .worlds-hotbar .panel {
    background:
      linear-gradient(180deg, rgb(255 244 214 / .04) 0%, transparent 18%),
      var(--worlds-bg-panel);
    box-shadow:
      inset 0 1px 0 rgb(247 213 139 / .16),
      var(--worlds-shadow-lg);
  }

  /* Pack, Transfer & Worn Gear */
  .worlds-pack {
    display: flex;
    flex-direction: column;
    justify-content: safe center;
    overflow: auto;
    align-items: center;
    gap: 12px;
    padding: 24px 24px 11.5em;
    box-sizing: border-box;
    color: var(--worlds-ink);
    font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body);
    background: var(--worlds-bg-scrim);
  }
  .worlds-pack[hidden], .worlds-pack [hidden] { display: none !important; }
  .worlds-pack .sides { display: flex; gap: 16px; align-items: flex-start; max-width: 100%; }
  .worlds-pack .side, .worlds-pack .foot {
    border: var(--worlds-border-width) solid var(--worlds-border);
    border-radius: var(--worlds-radius-lg);
    padding: 13px;
    box-sizing: border-box;
  }
  .worlds-pack .side.chosen { border-color: var(--worlds-accent); }
  .worlds-pack .side { width: min(35em, 45vw); }
  .worlds-pack .gear { width: min(14.5em, 22vw); }
  .worlds-pack .gear .place { min-height: 7.4em; position: relative; }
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
  .worlds-pack .filter.on { border-color: var(--worlds-accent); background: var(--worlds-accent-soft); color: var(--worlds-ink-strong); }
  .worlds-pack .place.faded { opacity: .28; }
  .worlds-pack .load { height: 7px; margin: -2px 0 9px; background: var(--worlds-bg-recessed); border: 1px solid var(--worlds-border-subtle); border-radius: var(--worlds-radius-pill); overflow: hidden; }
  .worlds-pack .full { height: 100%; background: linear-gradient(90deg, var(--worlds-success), #a4ce8a); transition: width var(--worlds-motion-normal) var(--worlds-motion-ease); }
  .worlds-pack .load.over .full { background: linear-gradient(90deg, var(--worlds-warning), var(--worlds-danger)); }
  .worlds-pack .head { display: flex; align-items: baseline; gap: 10px; margin-bottom: 8px; }
  .worlds-pack .title { flex: 1; margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-lg); color: var(--worlds-accent-bright); }
  .worlds-pack .currency { font-family: var(--worlds-font-mono); font-size: var(--worlds-font-size-sm); font-weight: 700; color: var(--worlds-accent); }
  .worlds-pack .holds, .worlds-pack .about, .worlds-pack .keys { color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }
  .worlds-pack .places { display: grid; grid-auto-rows: 1fr; gap: 6px; max-height: 50vh; overflow: auto; }
  .worlds-pack .places[data-nothing]:not([data-nothing=""])::after { content: attr(data-nothing); color: var(--worlds-ink-muted); }
  .worlds-pack .place {
    display: grid;
    grid-template-columns: 1fr auto;
    gap: 2px 7px;
    align-content: start;
    min-height: 6.2em;
    padding: 6px 8px;
    box-sizing: border-box;
    overflow: hidden;
    background: var(--worlds-bg-slot);
    border: 2px solid var(--worlds-border-subtle);
    border-radius: var(--worlds-radius-md);
    transition: border-color var(--worlds-motion-fast) var(--worlds-motion-ease),
                background-color var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .worlds-pack .place:hover:not(.cannot) { background: var(--worlds-bg-elevated); border-color: var(--worlds-border-strong); }
  .worlds-pack .list .places { grid-auto-rows: max-content; }
  .worlds-pack .list .place { min-height: 0; }
  .worlds-pack .place.pictured { grid-template-columns: 3.2em 1fr; }
  .worlds-pack .place .picture { grid-area: 1 / 1; width: 3.2em; height: 3.2em; }
  .worlds-pack .place.pictured .mark { grid-area: 1 / 2; }
  .worlds-pack .place.pictured .text { grid-row: 2; grid-column: 1 / -1; font-weight: 600; font-size: .92em; line-height: 1.25; }
  .worlds-pack .place.pictured .count {
    grid-area: 1 / 1;
    place-self: end;
    padding: 0 5px;
    background: rgb(14 16 19 / .9);
    border: 1px solid var(--worlds-accent-border);
    border-radius: var(--worlds-radius-sm);
    font-family: var(--worlds-font-mono);
    font-weight: 700;
    font-size: var(--worlds-font-size-xs);
    line-height: 1.3;
    color: var(--worlds-accent-bright);
  }
  .worlds-pack .list .place.pictured { grid-template-columns: 2.8em 1fr; column-gap: 8px; }
  .worlds-pack .list .place .picture, .worlds-pack .list .place.pictured .count { grid-row: 1 / span 2; }
  .worlds-pack .list .place .picture { width: 2.8em; height: 2.8em; }
  .worlds-pack .list .place.pictured .text { grid-area: 1 / 2; }
  .worlds-pack .list .place.pictured .about { grid-area: 2 / 2; }
  .worlds-pack .place .about { grid-column: 1 / -1; }
  .worlds-pack .place .mark { grid-column: 1 / -1; min-height: 1.25em; color: var(--worlds-accent); font-size: var(--worlds-font-size-xs); font-weight: 700; }
  .worlds-pack .place .mark:empty { display: none; }
  .worlds-pack .place .about.why { color: var(--worlds-danger); font-weight: 600; }
  .worlds-pack .place.empty { background: var(--worlds-bg-slot-empty); border-style: dashed; border-color: var(--worlds-border-subtle); }
  .worlds-pack .place.takes { border-color: var(--worlds-success); background: var(--worlds-success-soft); }
  .worlds-pack .place.takes:hover { border-color: var(--worlds-accent-bright); background: rgb(126 176 116 / .32); box-shadow: var(--worlds-shadow-glow); }
  .worlds-pack .place.cannot { opacity: .45; border-color: var(--worlds-danger); }
  .worlds-pack .place.carried { opacity: .45; border-style: dashed; border-color: var(--worlds-ink-muted); }
  .worlds-pack .place.chosen { border-color: var(--worlds-accent-bright); opacity: 1; box-shadow: var(--worlds-shadow-glow); }
  .worlds-pack .place[data-rarity="uncommon"] { border-bottom-color: var(--worlds-success); }
  .worlds-pack .place[data-rarity="rare"] { border-bottom-color: var(--worlds-info); }
  .worlds-pack .place[data-rarity="unique"] { border-bottom-color: var(--worlds-accent-bright); }
  .worlds-pack .foot { display: grid; grid-template-columns: auto 1fr auto; gap: 6px 12px; align-items: center; width: min(68em, 94vw); padding: 10px 14px; }
  .worlds-pack .said { grid-column: 1 / -1; margin: 0; color: var(--worlds-warning); font-weight: 600; }
  .worlds-pack .said:empty { display: none; }
  .worlds-pack .keys { grid-column: 1 / -1; min-height: 0; margin: 0; }
  .worlds-pack .amount, .worlds-pack .uses { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
  .worlds-pack .amount .picture { width: 1.9em; height: 1.9em; }
  .worlds-pack .many { min-width: 2em; text-align: center; font-family: var(--worlds-font-mono); }
  .worlds-pack [role=button] {
    padding: 4px 11px;
    background: var(--worlds-bg-slot);
    border: 1px solid var(--worlds-border);
    border-radius: var(--worlds-radius-sm);
    font-weight: 600;
  }
  .worlds-pack [role=button]:hover { background: var(--worlds-bg-elevated); border-color: var(--worlds-accent); }
  .worlds-pack .use.doing { border-color: var(--worlds-accent); background: var(--worlds-accent-soft); }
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
    padding: 18px 22px;
    background: var(--worlds-bg-panel);
    border: var(--worlds-border-width) solid var(--worlds-accent);
    border-radius: var(--worlds-radius-md);
    box-shadow: var(--worlds-shadow-lg);
  }
  .worlds-pack-split .split-title { margin: 0; font-family: var(--worlds-font-display); color: var(--worlds-accent-bright); }
  .worlds-pack-split .split-acts { display: flex; justify-content: flex-end; gap: 8px; }

  /* Drag ghosts (pack, hotbar, radial) */
  .worlds-pack .in-hand, .worlds-hotbar .in-hand, .worlds-commands .in-hand {
    display: inline-flex;
    align-items: center;
    gap: 7px;
    padding: 5px 10px;
    background: var(--worlds-bg-panel);
    color: var(--worlds-ink-strong);
    border: 2px solid var(--worlds-accent-bright);
    border-radius: var(--worlds-radius-md);
    box-shadow: var(--worlds-shadow-lg);
    font-weight: 700;
  }
  .worlds-pack .in-hand.is-invalid-drop,
  .worlds-hotbar .in-hand.off-bar {
    border-color: var(--worlds-danger);
    background: rgb(42 16 14 / .94);
  }
  .worlds-pack .in-hand .why:not(:empty) { display: block; color: var(--worlds-danger); font-size: var(--worlds-font-size-xs); }
  .worlds-pack .in-hand .picture, .worlds-hotbar .in-hand .picture { width: 2.8em; height: 2.8em; }

  /* Hotbar tray */
  .worlds-hotbar, .worlds-commands { color: var(--worlds-ink); font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body); }
  .worlds-hotbar[hidden], .worlds-hotbar [hidden], .worlds-commands[hidden], .worlds-commands [hidden] { display: none !important; }
  .worlds-hotbar { display: flex; flex-direction: column; justify-content: flex-end; align-items: center; padding: 12px; box-sizing: border-box; z-index: var(--worlds-z-hotbar); }
  .worlds-hotbar.open { background: var(--worlds-bg-scrim); }
  .worlds-hotbar .panel { width: min(64em, 96vw); max-height: 100%; overflow: auto; box-sizing: border-box; padding: 10px 14px; border: var(--worlds-border-width) solid var(--worlds-accent-border); border-radius: var(--worlds-radius-lg); }
  .worlds-hotbar .row { display: flex; align-items: center; gap: 8px; margin-top: 6px; }
  .worlds-hotbar .name { flex: 0 0 6.5em; margin: 0; font-size: var(--worlds-font-size-xs); font-weight: 700; text-transform: uppercase; letter-spacing: .04em; color: var(--worlds-ink-muted); }
  .worlds-hotbar .row.chosen .name { color: var(--worlds-accent-bright); }
  .worlds-hotbar .places { flex: 1; display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0, 1fr); gap: 6px; }
  .worlds-hotbar .place { position: relative; min-height: 4em; padding: 4px 6px; box-sizing: border-box; overflow: hidden; background: var(--worlds-bg-slot); border: 2px solid var(--worlds-border-subtle); border-radius: var(--worlds-radius-sm); font-size: var(--worlds-font-size-xs); line-height: 1.25; transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease), border-color var(--worlds-motion-fast) var(--worlds-motion-ease); }
  .worlds-hotbar .place.is-pulsing { transform: scale(1.06); border-color: var(--worlds-accent-bright); box-shadow: var(--worlds-shadow-glow); }
  .worlds-hotbar .place.pictured { display: grid; grid-template-columns: auto 1fr; gap: 2px 6px; align-items: center; align-content: center; }
  .worlds-hotbar .place .picture { grid-row: 1 / span 2; width: 2.5em; height: 2.5em; align-self: center; }
  .worlds-hotbar .place .count { position: absolute; right: 4px; bottom: 2px; font-family: var(--worlds-font-mono); font-weight: 700; color: var(--worlds-accent-bright); }
  .worlds-hotbar .place .cooldown { position: absolute; inset: auto 0 0 0; background: rgb(0 0 0 / .55); pointer-events: none; }
  .worlds-hotbar .label { display: block; color: var(--worlds-accent); font-family: var(--worlds-font-mono); font-weight: 700; font-size: var(--worlds-font-size-xs); }
  .worlds-hotbar .place.empty { background: var(--worlds-bg-slot-empty); border-style: dashed; }
  .worlds-hotbar .place.takes { border-color: var(--worlds-success); background: var(--worlds-success-soft); }
  .worlds-hotbar .place.cannot { opacity: .45; border-color: var(--worlds-danger); }
  .worlds-hotbar .place.carried { opacity: .48; border-style: dashed; }
  .worlds-hotbar .place.chosen, .worlds-hotbar .place.under, .worlds-hotbar .place.active { border-color: var(--worlds-accent-bright); opacity: 1; box-shadow: var(--worlds-shadow-glow); }
  .worlds-hotbar .held:not([hidden]) { display: flex; align-items: center; gap: 6px; }
  .worlds-hotbar .held .picture { width: 1.9em; height: 1.9em; }
  .worlds-hotbar .about:not([hidden]) { display: flex; flex-wrap: wrap; gap: 4px 8px; align-items: center; }
  .worlds-hotbar .said { flex: 1; min-height: 1.3em; margin: 0; color: var(--worlds-warning); }
  .worlds-hotbar .keys { flex: 0 0 100%; margin: 0; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }
  .worlds-hotbar:not(.open) [role=button], .worlds-hotbar:not(.open) .keys { display: none; }
  .worlds-hotbar [role=button] { padding: 3px 10px; background: var(--worlds-bg-slot); border: 1px solid var(--worlds-border); border-radius: var(--worlds-radius-sm); }

  /* Ornamental Radial Wheel */
  .worlds-commands { background: var(--worlds-bg-scrim); z-index: var(--worlds-z-radial); font: calc(clamp(12px, 2.0vh, 15px) * var(--worlds-text-scale)) / 1.3 var(--worlds-font-body); }
  .worlds-commands .ring {
    position: absolute;
    left: 50%;
    top: calc(50% - 4.2em);
    transform: translate(-50%, -50%);
    width: min(74vh, 86vw);
    height: min(74vh, 86vw);
    max-height: calc(100vh - 10.5em);
    max-width: calc(100vh - 10.5em);
    border-radius: 50%;
    background: radial-gradient(circle, var(--worlds-bg-recessed) 0%, var(--worlds-bg-panel) 54%, rgb(24 20 15 / .96) 100%);
    border: 2px solid var(--worlds-accent-border);
    box-shadow: inset 0 0 36px rgb(0 0 0 / .65), var(--worlds-shadow-lg);
    pointer-events: auto;
  }
  .worlds-hotbar[hidden] ~ .worlds-commands .ring { top: 51%; max-height: calc(100vh - 5em); max-width: calc(100vh - 5em); }
  .worlds-commands .wedges .wedge {
    fill: rgba(42, 46, 54, 0.56);
    stroke: rgba(217, 164, 75, 0.28);
    stroke-width: 0.9;
    transition: fill var(--worlds-motion-fast) var(--worlds-motion-ease),
                stroke var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .worlds-commands .wedges .wedge.empty { fill: rgba(16, 18, 22, 0.26); stroke: transparent; }
  .worlds-commands .wedges .wedge.chosen { fill: rgba(217, 164, 75, 0.26); stroke: #f7d58b; stroke-width: 1.9; }
  .worlds-commands .wedges .wedge.cannot { fill: rgba(28, 24, 24, 0.42); stroke: rgba(130, 124, 114, 0.24); }
  .worlds-commands .wedges .wedge.minded { fill: rgba(226, 178, 92, 0.18); stroke: #e2b25c; }
  .worlds-commands .ring.picking .line { opacity: .26; pointer-events: none; }
  .worlds-commands .line {
    display: inline-flex;
    flex-direction: column;
    align-items: center;
    gap: 4px;
    width: max-content;
    min-width: 5.2em;
    max-width: 8.6em;
    padding: 4px 6px;
    box-sizing: border-box;
    text-align: center;
    line-height: 1.2;
    background: transparent;
    border: 1.5px solid transparent;
    border-radius: var(--worlds-radius-md);
    text-shadow: 0 1px 4px rgba(0, 0, 0, 0.9);
    transition: transform var(--worlds-motion-fast) var(--worlds-motion-ease),
                opacity var(--worlds-motion-fast) var(--worlds-motion-ease);
  }
  .worlds-commands .line .icon { width: 2.15em; height: 2.15em; filter: drop-shadow(0 1px 3px rgba(0, 0, 0, 0.85)); }
  .worlds-commands .line .icon svg { width: 100%; height: 100%; display: block; }
  .worlds-commands .line .number { display: inline-block; min-width: 1.35em; padding: 0 5px; font-family: var(--worlds-font-mono); font-size: .74em; font-weight: 700; color: var(--worlds-accent-bright); background: rgba(12, 14, 17, 0.82); border: 1px solid var(--worlds-border); border-radius: 3px; }
  .worlds-commands .line .note { color: var(--worlds-warning); font-size: .76em; font-weight: 700; }
  .worlds-commands .line.empty { min-width: 0; width: .45em; height: .45em; padding: 0; border-radius: 50%; opacity: .35; }
  .worlds-commands .line.opens .text::after { content: " ›"; color: var(--worlds-accent); }
  .worlds-commands .line.cannot { color: var(--worlds-ink-muted); opacity: .58; }
  .worlds-commands .line.cannot .icon { opacity: .48; }
  .worlds-commands .line.minded .text { color: var(--worlds-warning); }
  .worlds-commands .line.chosen { transform: translate(-50%, -50%) scale(1.06) !important; background: transparent; border-color: transparent; opacity: 1; }
  .worlds-commands .line.chosen .icon { filter: brightness(1.22) drop-shadow(0 0 6px rgba(247, 213, 139, 0.72)); }
  .worlds-commands .line.chosen .text { color: var(--worlds-ink-strong); font-weight: 700; }
  .worlds-commands .line.holding { background: var(--worlds-accent-soft); border-color: var(--worlds-accent-bright); }
  .worlds-commands .middle { width: 28%; height: 28%; padding: 14px; box-sizing: border-box; border-radius: 50%; border: 1.5px solid var(--worlds-accent-border); background: radial-gradient(circle, rgba(24, 27, 32, 0.96) 0%, rgba(14, 16, 19, 0.94) 100%); box-shadow: inset 0 0 18px rgba(0, 0, 0, 0.65); text-align: center; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 4px; }
  .worlds-commands .title { margin: 0; font-family: var(--worlds-font-display); font-size: 1.25em; color: var(--worlds-accent-bright); }
  .worlds-commands .desc { margin: 0; font-size: var(--worlds-font-size-xs); color: var(--worlds-ink); }
  .worlds-commands .said { min-height: 1.3em; margin: 0; color: var(--worlds-warning); font-size: var(--worlds-font-size-xs); }
  .worlds-commands .said:empty { min-height: 0; }
  .worlds-commands .back { color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }
  .worlds-commands .amount-picker { display: flex; flex-direction: column; align-items: center; gap: 6px; margin-top: 2px; }
  .worlds-commands .amount-range { color: var(--worlds-ink-muted); font-size: .82em; }
  .worlds-commands .amount-row, .worlds-commands .amount-acts { display: flex; align-items: center; justify-content: center; gap: 6px; }
  .worlds-commands .amount-input { width: 4.5em; padding: 3px 6px; text-align: center; font: inherit; font-weight: 700; color: var(--worlds-ink-dark); background: var(--worlds-bg-parchment); border: 2px solid var(--worlds-accent); border-radius: var(--worlds-radius-sm); }
  .worlds-commands .button { padding: 3px 10px; background: var(--worlds-bg-slot); border: 1px solid var(--worlds-border); border-radius: var(--worlds-radius-sm); font-size: .9em; }
  .worlds-commands .button:hover { border-color: var(--worlds-accent); }
  .worlds-commands .keys { position: absolute; top: 10px; left: 20%; right: 20%; margin: 0; text-align: center; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-sm); }

  /* Compass */
  @media (max-width: 1260px) {
    .crossroads:has(> .worlds-compass:not([hidden])) { --down: 4.2em; }
  }
  .crossroads .worlds-compass { position: absolute; top: 16px; left: 50%; transform: translateX(-50%); width: min(36em, 42vw); z-index: var(--worlds-z-compass); }
  .worlds-compass[hidden], .worlds-compass [hidden] { display: none !important; }
  .worlds-compass .band { height: 3.6em; border-top: 1px solid rgb(247 213 139 / .55); -webkit-mask-image: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent); mask-image: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent); }
  .worlds-compass .tick { top: 0; width: 1px; height: 6px; background: rgb(242 238 228 / .5); }
  .worlds-compass .wind { top: 2px; font-size: .78em; color: var(--worlds-ink-muted); font-family: var(--worlds-font-display); }
  .worlds-compass .wind.main { font-weight: 700; color: var(--worlds-ink-strong); }
  .worlds-compass .middle { top: 0; width: 2px; height: 11px; background: var(--worlds-accent-bright); }
  .worlds-compass .mark { top: 1.45em; display: flex; flex-direction: column; align-items: center; white-space: nowrap; }
  .worlds-compass .name { font-size: .78em; line-height: 1.3; }
  .worlds-compass .pip, .worlds-map .pip { width: 8px; height: 8px; box-sizing: border-box; background: var(--worlds-ink); border: 1px solid var(--worlds-bg-recessed); border-radius: 50%; }
  .worlds-compass .home .pip, .worlds-map .home .pip { background: var(--worlds-accent-bright); border-radius: 1px; }
  .worlds-compass .way .pip, .worlds-map .way .pip { background: var(--worlds-info); transform: rotate(45deg); border-radius: 1px; }
  .worlds-compass [class="mark mark"] .pip, .worlds-map [class^="point mark"] .pip { background: var(--worlds-danger); }

  /* Map */
  .worlds-map { display: flex; justify-content: center; align-items: center; z-index: var(--worlds-z-panel); color: var(--worlds-ink); font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body); background: var(--worlds-bg-scrim); }
  .worlds-map[hidden], .worlds-map [hidden] { display: none !important; }
  .worlds-map .panel { display: flex; flex-direction: column; gap: 8px; width: min(72em, 94vw); height: min(92vh, 60em); box-sizing: border-box; padding: 14px; border: var(--worlds-border-width) solid var(--worlds-accent-border); border-radius: var(--worlds-radius-lg); }
  .worlds-map .head { display: flex; align-items: center; gap: 8px; }
  .worlds-map .title { flex: 1; margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-lg); color: var(--worlds-accent-bright); }
  .worlds-map .button { padding: 4px 11px; background: var(--worlds-bg-slot); border: 1px solid var(--worlds-border); border-radius: var(--worlds-radius-sm); }
  .worlds-map .sheet { flex: 1; min-height: 0; background: var(--worlds-bg-parchment-deep); border: 1px solid var(--worlds-accent-border); border-radius: var(--worlds-radius-sm); }
  .worlds-map .shape.heath { fill: #b5a184; }
  .worlds-map .shape.meadow { fill: #a5ad7c; }
  .worlds-map .shape.low, .worlds-map .low { fill: #8a7a5f; }
  .worlds-map .shape.wall, .worlds-map .wall { fill: #453d33; }
  .worlds-map .floor { fill: var(--worlds-bg-parchment); }
  .worlds-map .tiles { shape-rendering: crispEdges; }
  .worlds-map .tiles.beneath { opacity: .3; }
  .worlds-map .point { display: flex; align-items: center; color: var(--worlds-ink-dark); }
  .worlds-map .point .pip { flex: none; width: 12px; height: 12px; }
  .worlds-map .point .name { position: absolute; left: 16px; max-width: 16em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; padding: 0 5px; font-size: .88em; background: rgb(232 220 192 / .88); border-radius: 3px; }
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
  .worlds-map .text { width: 18em; padding: 4px 8px; font: inherit; color: var(--worlds-ink-dark); background: var(--worlds-bg-parchment); border: 1px solid var(--worlds-accent); border-radius: var(--worlds-radius-sm); }
  .worlds-map .word { min-width: 6em; text-align: center; color: var(--worlds-ink-muted); }
  .worlds-map .keys { grid-column: 1 / -1; margin: 0; color: var(--worlds-ink-muted); font-size: var(--worlds-font-size-xs); }

  /* Journal & Quest Tracker */
  .worlds-journal { display: flex; justify-content: center; align-items: center; z-index: var(--worlds-z-panel); color: var(--worlds-ink); font: calc(max(14px, 1.35vh) * var(--worlds-text-scale)) / 1.4 var(--worlds-font-body); background: var(--worlds-bg-scrim); }
  .worlds-journal[hidden], .worlds-journal [hidden] { display: none !important; }
  .worlds-journal .panel { display: flex; flex-direction: column; gap: 10px; width: min(62em, 94vw); height: min(90vh, 52em); box-sizing: border-box; padding: 14px 18px; border: var(--worlds-border-width) solid var(--worlds-accent-border); border-radius: var(--worlds-radius-lg); }
  .worlds-journal .head { display: flex; align-items: center; gap: 8px; padding-bottom: 8px; border-bottom: 1px solid var(--worlds-border-subtle); }
  .worlds-journal .title { flex: 1; margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-xl); color: var(--worlds-accent-bright); }
  .worlds-journal .mode-tabs { display: flex; gap: 6px; }
  .worlds-journal .mode-tab.on { background: var(--worlds-accent-soft); border-color: var(--worlds-accent); color: var(--worlds-ink-strong); }
  .worlds-journal .quests { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 10px; }
  .worlds-journal .quest-toolbar { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
  .worlds-journal .quest-filters { display: flex; flex-wrap: wrap; gap: 5px; }
  .worlds-journal .quest-filters .filter.on { background: var(--worlds-accent-soft); border-color: var(--worlds-accent); color: var(--worlds-ink-strong); }
  .worlds-journal .quest-search { flex: 1; min-width: 10rem; padding: 5px 10px; font: inherit; font-size: var(--worlds-font-size-sm); color: var(--worlds-ink); background: var(--worlds-bg-recessed); border: 1px solid var(--worlds-border); border-radius: var(--worlds-radius-sm); }
  .worlds-journal .quest-split { flex: 1; min-height: 0; display: grid; grid-template-columns: minmax(15rem, 36%) 1fr; gap: 12px; }
  @media (max-width: 780px) { .worlds-journal .quest-split { grid-template-columns: 1fr; } }
  .worlds-journal .quest-list, .worlds-journal .quest-detail { position: relative; overflow-y: auto; padding: 10px 16px 10px 10px; background: var(--worlds-bg-recessed); border: 1px solid var(--worlds-border-subtle); border-radius: var(--worlds-radius-md); }
  .worlds-journal .quest-item { padding: 8px 10px; margin-bottom: 6px; background: var(--worlds-bg-slot); border: 1.5px solid transparent; border-radius: var(--worlds-radius-sm); }
  .worlds-journal .quest-item.chosen { border-color: var(--worlds-accent-bright); background: var(--worlds-accent-soft); }
  .worlds-journal .quest-item.tracked { border-left: 3px solid var(--worlds-accent-bright); }
  .worlds-journal .quest-item-title { font-weight: 700; color: var(--worlds-ink-strong); }
  .worlds-journal .quest-item-meta { font-size: var(--worlds-font-size-xs); color: var(--worlds-ink-muted); margin-top: 2px; }
  .worlds-journal .quest-detail-head { display: flex; align-items: center; gap: 10px; justify-content: space-between; }
  .worlds-journal .quest-detail-title { margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-lg); color: var(--worlds-accent-bright); }
  .worlds-journal .pin.on { background: var(--worlds-accent-soft); border-color: var(--worlds-accent-bright); color: var(--worlds-accent-bright); }
  .worlds-journal .quest-meta-chips { display: flex; flex-wrap: wrap; gap: 6px; margin: 8px 0; }
  .worlds-journal .quest-chip { padding: 2px 8px; font-size: var(--worlds-font-size-xs); border-radius: var(--worlds-radius-pill); background: var(--worlds-bg-slot); border: 1px solid var(--worlds-border); color: var(--worlds-ink-muted); }
  .worlds-journal .quest-chip.status { border-color: var(--worlds-accent); color: var(--worlds-accent-bright); background: var(--worlds-accent-soft); font-weight: 700; }
  .worlds-journal .quest-summary { margin: 8px 0; color: var(--worlds-ink); }
  .worlds-journal .quest-objectives { list-style: none; padding: 0; margin: 6px 0 12px; display: flex; flex-direction: column; gap: 5px; }
  .worlds-journal .objective.status-completed { color: var(--worlds-success); }
  .worlds-journal .objective.status-failed { color: var(--worlds-danger); text-decoration: line-through; }
  .worlds-journal .objective.status-optional { color: var(--worlds-ink-muted); font-style: italic; }
  .worlds-journal .chronicle-entry { margin: 0 0 6px; padding: 6px 10px; background: var(--worlds-bg-slot-empty); border-left: 2px solid var(--worlds-accent-border); font-size: var(--worlds-font-size-sm); color: var(--worlds-ink-muted); }
  .worlds-journal .button { padding: 4px 11px; background: var(--worlds-bg-slot); border: 1px solid var(--worlds-border); border-radius: var(--worlds-radius-sm); font-weight: 600; font-size: var(--worlds-font-size-sm); }
  .worlds-journal .button:hover { border-color: var(--worlds-accent); }
  .worlds-journal .button.cannot { opacity: .45; }
  .worlds-journal .list, .worlds-journal .nothing, .worlds-journal .reading, .worlds-journal .writing { flex: 1; min-height: 0; }
  .worlds-journal .list { position: relative; overflow: auto; padding-right: 14px; }
  .worlds-journal .nothing { margin: 0; color: var(--worlds-ink-muted); }
  .worlds-journal .under { margin: 10px 0 4px; font-size: var(--worlds-font-size-xs); font-weight: 700; text-transform: uppercase; letter-spacing: .05em; color: var(--worlds-accent); }
  .worlds-journal .line { padding: 6px 10px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; background: var(--worlds-bg-slot); border: 2px solid transparent; border-radius: var(--worlds-radius-sm); margin-bottom: 4px; }
  .worlds-journal .line.chosen { border-color: var(--worlds-accent-bright); background: var(--worlds-accent-soft); }
  .worlds-journal .reading, .worlds-journal .writing { display: flex; flex-direction: column; gap: 8px; }
  .worlds-journal .by { margin: 0; font-style: italic; color: var(--worlds-ink-muted); }
  .worlds-journal .sheet { flex: 1; min-height: 0; padding: 0; color: var(--worlds-ink-dark); background: var(--worlds-bg-parchment); box-shadow: 0 0 0 1.2em var(--worlds-bg-parchment); margin: 1.2em; border-radius: 2px; font: 1.12em / 1.58 var(--worlds-font-serif); text-shadow: none; }
  .worlds-journal .pages { display: flex; align-items: center; justify-content: center; gap: 16px; }
  .worlds-journal .at { min-width: 5em; text-align: center; font-family: var(--worlds-font-mono); }
  .worlds-journal .text { flex: 1; min-height: 5em; resize: none; padding: 8px 10px; font: inherit; color: var(--worlds-ink-dark); background: var(--worlds-bg-parchment); border: 1px solid var(--worlds-accent); border-radius: var(--worlds-radius-sm); }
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
  .worlds-loading .go-on { align-self: flex-start; padding: 6px 14px; background: var(--worlds-bg-slot); border: 1px solid var(--worlds-accent); border-radius: var(--worlds-radius-sm); }
  .worlds-loading .bar { height: 7px; overflow: hidden; background: var(--worlds-bg-recessed); border: 1px solid var(--worlds-border-subtle); border-radius: var(--worlds-radius-pill); }
  .worlds-loading .done { height: 100%; background: var(--worlds-accent); border-radius: var(--worlds-radius-pill); }
  .worlds-loading .moving .done { width: 30%; animation: worlds-loading 1.2s ease-in-out infinite alternate; }
  @keyframes worlds-loading { from { transform: translateX(0); } to { transform: translateX(233%); } }

  /* Talking Panel */
  .worlds-talk[hidden], .worlds-talk [hidden] { display: none !important; }
  .worlds-talk .head { display: flex; align-items: center; gap: 8px; }
  .worlds-talk .title { flex: 1; margin: 0; font-family: var(--worlds-font-display); font-size: var(--worlds-font-size-lg); color: var(--worlds-accent-bright); }
  .worlds-talk .button { padding: 3px 10px; background: var(--worlds-bg-slot); border: 1px solid var(--worlds-border); border-radius: var(--worlds-radius-sm); font-size: .9em; }
  .worlds-talk .topics { display: flex; flex-direction: column; gap: 5px; }
  .worlds-talk .topic { display: grid; grid-template-columns: auto 1fr auto; gap: 2px 8px; align-items: baseline; padding: 6px 9px; background: var(--worlds-bg-slot); border: 2px solid transparent; border-radius: var(--worlds-radius-sm); }
  .worlds-talk .topic:hover { background: var(--worlds-bg-elevated); }
  .worlds-talk .topic.chosen { border-color: var(--worlds-accent); background: var(--worlds-accent-soft); }
  .worlds-talk .topic.cannot { opacity: .62; }
  .worlds-talk .number { min-width: 1.5em; text-align: center; padding: 0 4px; font-family: var(--worlds-font-mono); font-size: .82em; font-weight: 700; color: var(--worlds-accent-bright); background: var(--worlds-bg-recessed); border: 1px solid var(--worlds-border); border-radius: 3px; }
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
    background: var(--worlds-bg-panel);
    border: var(--worlds-border-width) solid var(--worlds-border);
    border-left: 3px solid var(--worlds-accent);
    border-radius: var(--worlds-radius-md);
    box-shadow: var(--worlds-shadow-lg);
    z-index: var(--worlds-z-talk);
  }
  @media (max-width: 900px) { .worlds-talk { left: 16px; right: 16px; width: auto; bottom: 12.5rem; } }
  .worlds-talk .topic.asked .text { color: var(--worlds-ink-muted); }
  .worlds-talk .asked-mark { color: var(--worlds-success); font-weight: 700; font-size: .9em; }
  .worlds-talk .why { grid-column: 2 / -1; color: var(--worlds-warning); font-size: var(--worlds-font-size-xs); }
`;
