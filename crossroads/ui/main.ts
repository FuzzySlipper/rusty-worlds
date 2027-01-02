import { createLiveDebugHttpTransport, mountDeveloperShell, mountLiveDebugPanel, mountTunablesPanel, type DeveloperShellPanel } from '@rusty-engine/live-debug';
import { addOptionsMenu } from '@rusty-engine/options-menu';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { mountControls, CONTROLS_CONTRACT, CONTROLS_INTENT } from './controls.js';
import { mountTabbed } from './menu.js';
import { mountHands } from './hands.js';
import { mountNight } from './night.js';
import { mountRing } from './ring.js';
import { mountWordsConsole, WORDS_CONTRACT, WORDS_INTENT, type WordsFacts } from './worlds/words-console.js';
import { linkHere } from './worlds/words-line.js';
import { mountDeveloperMenu } from './worlds/worlds-developer.js';
import { mountPack, PACK_CONTRACT, PACK_INTENT, type PackFacts } from './worlds/worlds-pack.js';
import { COMMANDS_CONTRACT, COMMANDS_INTENT, mountCommands, type CommandsFacts } from './worlds/worlds-commands.js';
import { keepPart } from './worlds/worlds-kept.js';
import { makePicture } from './worlds/worlds-pictures.js';
import { HOTBAR_CONTRACT, HOTBAR_INTENT, mountHotbar, type HotbarFacts } from './worlds/worlds-hotbar.js';
import { type CompassFacts, mountCompass } from './worlds/worlds-compass.js';
import { MAP_CONTRACT, MAP_INTENT, type MapFacts, mountMap } from './worlds/worlds-map.js';
import { LOADING_CONTRACT, LOADING_INTENT, type LoadingFacts, mountLoading } from './worlds/worlds-loading.js';
import { type JournalFacts, JOURNAL_CONTRACT, JOURNAL_INTENT, mountJournal } from './worlds/worlds-journal.js';
import { mountTalk, TALK_CONTRACT, TALK_INTENT, type TalkFacts } from './worlds/worlds-talk.js';
import { mountEscape, type EscapeLayer } from './worlds/worlds-escape.js';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';

const STYLE = `
  .crossroads { position: fixed; inset: 0; pointer-events: none; color: #f2eee4; font: max(15px, 1.4vh)/1.5 system-ui, sans-serif; text-shadow: 0 1px 3px #000; }
  .crossroads .worlds-notice { position: absolute; top: calc(24px + var(--down, 0em)); left: 28px; padding-left: 12px; border-left: 3px solid #d8a657; }
  .crossroads .foot { position: absolute; bottom: 24px; left: 28px; right: 28px; display: flex; flex-direction: column; }
  .crossroads .foot[hidden] { display: none; }
  .crossroads .foot p { margin: 0; }
  .crossroads .notice { position: absolute; top: calc(24px + var(--down, 0em) + 3.2em); left: 28px; max-width: calc(100% - 56px); margin: -4px -8px; padding: 4px 8px; white-space: pre-line; background: rgb(16 22 28 / .5); border-radius: 4px; }
  .crossroads .notice:empty { display: none; }
  /* The ring has its sliders at the right, and what it says goes on below instead of under them. */
  .crossroads:has(~ .ring:not([hidden])) .notice { right: calc(min(430px, 45vw) + 32px); }
  .crossroads .time { position: absolute; top: calc(24px + var(--down, 0em)); right: 28px; margin: 0; }
  .crossroads .saving { position: absolute; top: calc(24px + var(--down, 0em) + 1.8em); right: 28px; margin: 0; color: #d8a657; }
  .crossroads .use { position: absolute; top: calc(50% + 28px); left: 50%; transform: translateX(-50%); margin: 0; white-space: pre; }
  .crossroads .hotbar { align-self: flex-end; max-width: 28em; margin: 0 0 12px; padding: 6px 4px; list-style: none; text-align: right; background: rgb(16 22 28 / .6); border-radius: 4px; }
  .crossroads .hotbar:empty, .crossroads .hotbar[hidden] { display: none; }
  .crossroads .hotbar .cannot { color: #a9a69d; }
  .crossroads .hotbar li { border-right: 3px solid transparent; padding: 0 8px; }
  .crossroads .hotbar .chosen { border-right-color: #d8a657; background: rgb(216 166 87 / .35); color: #fff; }
  .crossroads .hotbar .chosen.cannot { color: #e4dccb; }
  .crossroads .aim { position: absolute; top: 50%; left: 50%; width: 4px; height: 4px; border-radius: 50%; background: #f2eee4; }
  .crossroads .hotbar .pictured { display: flex; align-items: center; justify-content: flex-end; gap: 6px; }
  .crossroads .hotbar .picture { width: 1.5em; height: 1.5em; order: 1; }
  .worlds-pack { display: flex; flex-direction: column; justify-content: safe center; overflow: auto; align-items: center; gap: 12px; padding: 24px; box-sizing: border-box; color: #f2eee4; font: max(15px, 1.4vh)/1.4 system-ui, sans-serif; background: rgb(8 12 16 / .45); cursor: default; }
  .worlds-pack[hidden], .worlds-pack [hidden] { display: none !important; }
  .worlds-pack .sides { display: flex; gap: 16px; align-items: flex-start; max-width: 100%; }
  .worlds-pack .side, .worlds-pack .foot { background: rgb(16 22 28 / .92); border: 1px solid #3b444c; border-radius: 6px; padding: 12px; box-sizing: border-box; }
  .worlds-pack .side { width: min(30em, 45vw); }
  .worlds-pack .gear { width: min(13em, 22vw); }
  .worlds-pack .gear .place { min-height: 7.6em; }
  .worlds-pack .gear .name { grid-row: 1; color: #d8a657; font-size: .8em; line-height: 1.25; }
  .worlds-pack .gear .place.pictured .name { grid-column: 2; }
  .worlds-pack .gear .beside { margin-top: 10px; color: #a9a69d; font-size: .85em; }
  .worlds-pack .gear .line { margin: 0; }
  .worlds-pack.inside { padding: 0; background: none; justify-content: flex-start; gap: 8px; }
  .worlds-pack.inside .side { width: auto; flex: 1; }
  .worlds-pack.inside .gear { flex: none; width: 13em; }
  .worlds-pack.inside .foot { width: 100%; }
  .worlds-pack .filters { display: flex; flex-wrap: wrap; gap: 6px; }
  .worlds-pack .filter.on { border-color: #d8a657; }
  .worlds-pack .place.faded { opacity: .3; }
  .worlds-pack .load { height: 5px; margin: -2px 0 8px; background: #1a2026; border-radius: 3px; overflow: hidden; }
  .worlds-pack .full { height: 100%; background: #7d9b6a; }
  .worlds-pack .load.over .full { background: #c0573c; }
  .worlds-pack .side.chosen { border-color: #d8a657; }
  .worlds-pack .head { display: flex; align-items: baseline; gap: 10px; margin-bottom: 8px; }
  .worlds-pack .title { flex: 1; margin: 0; font-size: 1.1em; }
  .worlds-pack .holds, .worlds-pack .about, .worlds-pack .keys { color: #a9a69d; font-size: .85em; }
  .worlds-pack .places { display: grid; grid-auto-rows: 1fr; gap: 6px; max-height: 50vh; overflow: auto; }
  .worlds-pack .places[data-nothing]:not([data-nothing=""])::after { content: attr(data-nothing); color: #a9a69d; }
  .worlds-pack .place { display: grid; grid-template-columns: 1fr auto; gap: 0 6px; align-content: start; min-height: 6.2em; padding: 5px 7px; box-sizing: border-box; overflow: hidden; background: #232b32; border: 2px solid transparent; border-radius: 4px; cursor: pointer; }
  .worlds-pack .list .places { grid-auto-rows: max-content; }
  .worlds-pack .list .place { min-height: 0; }
  .worlds-pack .place.pictured { grid-template-columns: 3em 1fr; }
  .worlds-pack .place .picture { grid-area: 1 / 1; width: 3em; height: 3em; }
  .worlds-pack .place.pictured .mark { grid-area: 1 / 2; }
  .worlds-pack .place.pictured .text { grid-row: 2; grid-column: 1 / -1; }
  .worlds-pack .place.pictured .count { grid-area: 1 / 1; place-self: end; padding: 0 4px; background: rgb(16 22 28 / .85); border-radius: 3px; font-weight: 600; line-height: 1.25; }
  .worlds-pack .list .place.pictured { grid-template-columns: 2.6em 1fr; column-gap: 8px; }
  .worlds-pack .list .place .picture, .worlds-pack .list .place.pictured .count { grid-row: 1 / span 2; }
  .worlds-pack .list .place .picture { width: 2.6em; height: 2.6em; }
  .worlds-pack .list .place.pictured .text { grid-area: 1 / 2; }
  .worlds-pack .list .place.pictured .about { grid-area: 2 / 2; }
  @media (max-height: 900px) {
    .worlds-pack .places { max-height: 40vh; }
    .worlds-pack.inside .places { max-height: 42vh; }
    .worlds-pack .side:not(.list) .places { grid-auto-rows: minmax(max-content, 1fr); }
    .worlds-pack .gear .place { min-height: 6.4em; }
  }
  @media (max-height: 800px) {
    .worlds-pack .side:not(.list) .place .picture { width: 2.3em; height: 2.3em; }
    .worlds-pack .side:not(.list) .place.pictured .about { font-size: .75em; line-height: 1.3; }
  }
  .worlds-pack .amount .picture { width: 1.9em; height: 1.9em; }
  .worlds-pack .place .about { grid-column: 1 / -1; }
  .worlds-pack .place .mark { grid-column: 1 / -1; min-height: 1.25em; color: #d8a657; font-size: .8em; line-height: 1.25; }
  .worlds-pack .place .mark:empty { display: none; }
  .worlds-pack .place .about.why { color: #e8b9a0; }
  .worlds-pack .in-hand .why:not(:empty) { display: block; color: #7a1f10; font-size: .85em; }
  .worlds-pack .place.empty { background: #1a2026; }
  .worlds-pack .place.takes { border-color: #5d7f5a; }
  .worlds-pack .place.cannot { opacity: .45; }
  .worlds-pack .place.carried { opacity: .5; border-style: dashed; border-color: #a9a69d; }
  .worlds-pack .place.chosen { border-color: #d8a657; opacity: 1; }
  .worlds-pack .place.faded.chosen { opacity: .5; }
  .worlds-pack .foot { display: grid; grid-template-columns: auto 1fr auto; gap: 8px 12px; align-items: center; width: min(62em, 92vw); }
  .worlds-pack .said { grid-column: 1 / -1; min-height: 1.4em; margin: 0; color: #e8b9a0; }
  .worlds-pack .keys { grid-column: 1 / -1; min-height: 2.8em; margin: 0; }
  .worlds-pack .amount, .worlds-pack .uses { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; }
  .worlds-pack .many { min-width: 2em; text-align: center; }
  .worlds-pack [role=button] { padding: 3px 10px; background: #2f3942; border: 1px solid #4a545d; border-radius: 4px; cursor: pointer; }
  .worlds-pack .use.doing { border-color: #d8a657; }
  .worlds-pack .use.minded { color: #e8b9a0; }
  .worlds-pack .use.holding { background: #6b4a2a; }
  .worlds-pack .use.cannot { color: #a9a69d; }
  .worlds-pack .close { grid-column: 3; }
  .worlds-pack .in-hand, .worlds-hotbar .in-hand, .worlds-commands .in-hand { transform: translate(12px, 12px); padding: 3px 8px; background: #d8a657; color: #14191d; border-radius: 4px; }
  .worlds-pack .in-hand.pictured, .worlds-hotbar .in-hand.pictured { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
  .worlds-pack .in-hand .picture, .worlds-hotbar .in-hand .picture { width: 3.2em; height: 3.2em; }
  .worlds-pack { padding-bottom: 11.5em; }
  .worlds-hotbar, .worlds-commands { color: #f2eee4; font: max(15px, 1.4vh)/1.4 system-ui, sans-serif; cursor: default; }
  .worlds-hotbar[hidden], .worlds-hotbar [hidden], .worlds-commands[hidden], .worlds-commands [hidden] { display: none !important; }
  .worlds-hotbar { display: flex; flex-direction: column; justify-content: flex-end; align-items: center; padding: 12px; box-sizing: border-box; }
  .worlds-hotbar.open { background: rgb(8 12 16 / .45); }
  .worlds-hotbar .panel { width: min(62em, 96vw); max-height: 100%; overflow: auto; box-sizing: border-box; padding: 8px 12px; background: rgb(16 22 28 / .94); border: 1px solid #3b444c; border-radius: 6px; }
  .worlds-hotbar .row { display: flex; align-items: center; gap: 8px; margin-top: 6px; }
  .worlds-hotbar .name { flex: 0 0 6em; margin: 0; font-size: .85em; font-weight: 400; color: #a9a69d; }
  .worlds-hotbar .row.chosen .name { color: #f2eee4; }
  .worlds-hotbar .places { flex: 1; display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0, 1fr); gap: 5px; }
  .worlds-hotbar .place { min-height: 3.6em; padding: 2px 5px; box-sizing: border-box; overflow: hidden; background: #232b32; border: 2px solid transparent; border-radius: 4px; cursor: pointer; font-size: .85em; line-height: 1.25; }
  .worlds-hotbar .place.pictured { display: grid; grid-template-columns: auto 1fr; gap: 0 5px; align-content: start; }
  .worlds-hotbar .place .picture { grid-row: 1 / span 2; width: 2.8em; height: 2.8em; }
  .worlds-hotbar .held:not([hidden]) { display: flex; align-items: center; gap: 6px; }
  .worlds-hotbar .held .picture { width: 1.9em; height: 1.9em; }
  .worlds-hotbar .label { display: block; color: #a9a69d; font-size: .85em; }
  .worlds-hotbar .place.empty { background: #1a2026; }
  .worlds-hotbar .place.takes { border-color: #5d7f5a; }
  .worlds-hotbar .place.cannot { opacity: .45; }
  .worlds-hotbar .place.carried { opacity: .5; border-style: dashed; border-color: #a9a69d; }
  .worlds-hotbar .place.chosen, .worlds-hotbar .place.under { border-color: #d8a657; opacity: 1; }
  .worlds-hotbar .about:not([hidden]) { display: flex; flex-wrap: wrap; gap: 4px 8px; align-items: center; }
  .worlds-hotbar .said { flex: 1; min-height: 1.4em; margin: 0; color: #e8b9a0; }
  .worlds-hotbar .keys { flex: 0 0 100%; margin: 0; color: #a9a69d; font-size: .85em; }
  .worlds-hotbar:not(.open) [role=button], .worlds-hotbar:not(.open) .keys { display: none; }
  .worlds-hotbar [role=button] { padding: 3px 10px; background: #2f3942; border: 1px solid #4a545d; border-radius: 4px; cursor: pointer; }
  /* Where the band would lie on the lines at the top, they begin below it. */
  @media (max-width: 1260px) {
    .crossroads:has(> .worlds-compass:not([hidden])) { --down: 4.2em; }
  }
  .crossroads .worlds-compass { position: absolute; top: 18px; left: 50%; transform: translateX(-50%); width: min(34em, 40vw); }
  .worlds-compass[hidden], .worlds-compass [hidden] { display: none !important; }
  .worlds-compass .band { height: 3.6em; border-top: 1px solid rgb(242 238 228 / .5); -webkit-mask-image: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent); mask-image: linear-gradient(90deg, transparent, #000 12%, #000 88%, transparent); }
  .worlds-compass .tick { top: 0; width: 1px; height: 6px; background: rgb(242 238 228 / .5); }
  .worlds-compass .wind { top: 2px; font-size: .8em; color: #d5d1c6; }
  .worlds-compass .wind.main { font-weight: 700; color: #fff; }
  .worlds-compass .middle { top: 0; width: 2px; height: 10px; background: #d8a657; }
  .worlds-compass .mark { top: 1.45em; display: flex; flex-direction: column; align-items: center; white-space: nowrap; }
  .worlds-compass .name { font-size: .8em; line-height: 1.3; }
  .worlds-compass .pip, .worlds-map .pip { width: 8px; height: 8px; box-sizing: border-box; background: #d5d1c6; border: 1px solid #14191d; border-radius: 50%; }
  .worlds-compass .home .pip, .worlds-map .home .pip { background: #d8a657; border-radius: 1px; }
  .worlds-compass .way .pip, .worlds-map .way .pip { background: #8fb0c9; transform: rotate(45deg); border-radius: 1px; }
  .worlds-compass .pip { flex: none; }
  .worlds-compass [class="mark mark"] .pip, .worlds-map [class^="point mark"] .pip { background: #cf6f56; }
  .worlds-map { display: flex; justify-content: center; align-items: center; color: #f2eee4; font: max(15px, 1.4vh)/1.4 system-ui, sans-serif; background: rgb(8 12 16 / .45); cursor: default; }
  .worlds-map[hidden], .worlds-map [hidden] { display: none !important; }
  .worlds-map .panel { display: flex; flex-direction: column; gap: 8px; width: min(70em, 94vw); height: min(92vh, 60em); box-sizing: border-box; padding: 12px; background: rgb(16 22 28 / .96); border: 1px solid #3b444c; border-radius: 6px; }
  .worlds-map .head { display: flex; align-items: center; gap: 8px; }
  .worlds-map .title { flex: 1; margin: 0; font-size: 1.1em; }
  .worlds-map .button { padding: 3px 10px; background: #2f3942; border: 1px solid #4a545d; border-radius: 4px; cursor: pointer; }
  .worlds-map .sheet { flex: 1; min-height: 0; background: #c9bd9c; border-radius: 4px; cursor: crosshair; }
  .worlds-map .sheet.pulled { cursor: grabbing; }
  .worlds-map .shape.heath { fill: #b5a184; }
  .worlds-map .shape.meadow { fill: #a5ad7c; }
  .worlds-map .shape.low, .worlds-map .low { fill: #8a7a5f; }
  .worlds-map .shape.wall, .worlds-map .wall { fill: #453d33; }
  .worlds-map .floor { fill: #e6dcc0; }
  .worlds-map .tiles { shape-rendering: crispEdges; }
  .worlds-map .tiles.beneath { opacity: .3; }
  .worlds-map .point { display: flex; align-items: center; color: #221d17; cursor: pointer; }
  .worlds-map .point .pip { flex: none; width: 12px; height: 12px; }
  .worlds-map .point .name { position: absolute; left: 16px; max-width: 16em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; padding: 0 4px; font-size: .9em; background: rgb(230 220 192 / .8); border-radius: 3px; }
  .worlds-map .point.chosen .name { background: #f2eee4; font-weight: 600; }
  .worlds-map .point.chosen .pip { outline: 2px solid #14191d; }
  .worlds-map .here { width: 18px; height: 30px; background: #a02f1e; clip-path: polygon(50% 0, 100% 100%, 50% 78%, 0 100%); }
  .worlds-map .cross { width: 22px; height: 22px; background: linear-gradient(#14191d, #14191d) 50% / 1px 100% no-repeat, linear-gradient(#14191d, #14191d) 50% / 100% 1px no-repeat; }
  .worlds-map .north { position: absolute; top: 6px; right: 10px; color: #221d17; font-weight: 700; }
  .worlds-map .north::before { content: "↑ "; }
  .worlds-map .waits { color: #221d17; font-size: 1.2em; }
  .worlds-map .foot { display: grid; grid-template-columns: 1fr auto; gap: 4px 12px; align-items: center; min-height: 4.6em; align-content: start; }
  .worlds-map .said { min-height: 1.4em; margin: 0; }
  .worlds-map .acts, .worlds-map .writing, .worlds-map .ready { display: flex; gap: 6px; align-items: center; }
  .worlds-map .text { width: 18em; padding: 3px 8px; font: inherit; color: #14191d; background: #f2eee4; border: 1px solid #d8a657; border-radius: 4px; }
  .worlds-map .word { min-width: 6em; text-align: center; color: #d5d1c6; }
  .worlds-map .keys { grid-column: 1 / -1; margin: 0; color: #a9a69d; font-size: .85em; }
  .worlds-journal { display: flex; justify-content: center; align-items: center; color: #f2eee4; font: max(15px, 1.4vh)/1.4 system-ui, sans-serif; background: rgb(8 12 16 / .45); cursor: default; }
  .worlds-journal[hidden], .worlds-journal [hidden] { display: none !important; }
  .worlds-journal .panel { display: flex; flex-direction: column; gap: 8px; width: min(46em, 94vw); height: min(92vh, 48em); box-sizing: border-box; padding: 12px; background: rgb(16 22 28 / .96); border: 1px solid #3b444c; border-radius: 6px; }
  .worlds-journal .head { display: flex; align-items: center; gap: 8px; }
  .worlds-journal .title { flex: 1; margin: 0; font-size: 1.1em; }
  .worlds-journal .button { padding: 3px 10px; background: #2f3942; border: 1px solid #4a545d; border-radius: 4px; cursor: pointer; }
  .worlds-journal .button.cannot { opacity: .45; }
  .worlds-journal .list, .worlds-journal .nothing, .worlds-journal .reading, .worlds-journal .writing { flex: 1; min-height: 0; }
  .worlds-journal .list { overflow: auto; }
  .worlds-journal .nothing { margin: 0; color: #a9a69d; }
  .worlds-journal .under { margin: 10px 0 4px; font-size: .85em; font-weight: 400; color: #a9a69d; }
  .worlds-journal .line { padding: 5px 9px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; background: #232b32; border: 2px solid transparent; border-radius: 4px; margin-bottom: 4px; cursor: pointer; }
  .worlds-journal .line.chosen { border-color: #d8a657; }
  .worlds-journal .reading, .worlds-journal .writing { display: flex; flex-direction: column; gap: 8px; }
  .worlds-journal .by { margin: 0; font-style: italic; color: #a9a69d; }
  .worlds-journal .sheet { flex: 1; min-height: 0; padding: 0; color: #221d17; background: #e6dcc0; box-shadow: 0 0 0 1.2em #e6dcc0; margin: 1.2em; border-radius: 1px; font: 1.15em/1.55 Georgia, 'Times New Roman', serif; text-shadow: none; }
  .worlds-journal .pages { display: flex; align-items: center; justify-content: center; gap: 16px; }
  .worlds-journal .at { min-width: 5em; text-align: center; }
  .worlds-journal .text { flex: 1; min-height: 5em; resize: none; padding: 8px 10px; font: inherit; color: #14191d; background: #f2eee4; border: 1px solid #d8a657; border-radius: 4px; }
  .worlds-journal .letters { display: flex; flex-direction: column; gap: 4px; align-items: center; }
  .worlds-journal .row { display: flex; gap: 4px; }
  .worlds-journal .letter { min-width: 1.2em; padding: 2px 7px; text-align: center; border-width: 2px; }
  .worlds-journal .letter.chosen { border-color: #d8a657; }
  .worlds-journal .letter.on { background: #6b4a2a; }
  .worlds-journal .foot { display: flex; flex-direction: column; gap: 6px; }
  .worlds-journal .said { min-height: 1.4em; margin: 0; color: #e8b9a0; }
  .worlds-journal .acts { display: flex; flex-wrap: wrap; gap: 6px; }
  .worlds-journal .keys { min-height: 2.8em; margin: 0; color: #a9a69d; font-size: .85em; }
  .worlds-loading { z-index: 3; box-sizing: border-box; display: flex; justify-content: center; align-items: center; color: #f2eee4; font: max(15px, 1.4vh)/1.4 system-ui, sans-serif; background: #10161c; cursor: default; }
  .worlds-words { z-index: 4; }
  .worlds-loading[hidden] { display: none !important; }
  /* Beside the line in which one types (when expanded) and the developer menu, which lie over it. */
  .worlds-words:not([hidden]):not(.passive) ~ .worlds-loading { padding-left: calc(clamp(22rem, 36vw, 38rem) + 32px); }
  .worlds-loading:has(~ .worlds-developer:not([hidden])) { padding-right: calc(clamp(26rem, 38%, 40rem) + 16px); }
  .worlds-loading .panel { display: flex; flex-direction: column; gap: 10px; width: min(28em, 100%); margin: 0 10px; }
  .worlds-loading .title, .worlds-loading .says { margin: 0; }
  .worlds-loading .title { font-size: 1.4em; font-weight: 600; }
  .worlds-loading .says { color: #a9a69d; }
  .worlds-loading .trouble { margin: 0; }
  .worlds-loading .go-on { align-self: flex-start; padding: 6px 14px; background: #2f3942; border: 1px solid #d8a657; border-radius: 3px; cursor: pointer; }
  .worlds-loading .go-on:hover { background: #3d4954; }
  .worlds-loading .trouble[hidden], .worlds-loading .go-on[hidden] { display: none; }
  .worlds-loading .bar { height: 6px; overflow: hidden; background: #2f3942; border-radius: 3px; }
  .worlds-loading .done { height: 100%; background: #d8a657; border-radius: 3px; }
  .worlds-loading .moving .done { width: 30%; animation: worlds-loading 1.2s ease-in-out infinite alternate; }
  @keyframes worlds-loading { from { transform: translateX(0); } to { transform: translateX(233%); } }
  .worlds-commands { background: rgb(8 12 16 / .35); z-index: 2; font: clamp(12px, 2.2vh, 15px)/1.3 system-ui, sans-serif; }
  .worlds-commands .ring { position: absolute; left: 50%; top: calc(50% - 4.5em); transform: translate(-50%, -50%); width: min(76vh, 88vw); height: min(76vh, 88vw); max-height: calc(100vh - 11em); max-width: calc(100vh - 11em); border-radius: 50%; background: rgb(16 22 28 / .93); border: 1px solid #3b444c; pointer-events: auto; }
  .worlds-hotbar[hidden] ~ .worlds-commands .ring { top: 52%; max-height: calc(100vh - 4.8em); max-width: calc(100vh - 4.8em); }
  .worlds-commands .ring.picking .line { opacity: .28; pointer-events: none; }
  .worlds-commands .line { display: inline-flex; flex-direction: column; align-items: center; gap: 2px; width: max-content; min-width: 5em; max-width: 8.6em; padding: 4px 7px; box-sizing: border-box; text-align: center; line-height: 1.2; background: #232b32; border: 2px solid transparent; border-radius: 6px; cursor: pointer; }
  .worlds-commands .line .number { display: inline-block; min-width: 1.35em; padding: 0 4px; font-size: .78em; font-weight: 700; color: #f0c987; background: rgb(16 22 28 / .85); border: 1px solid #4a545d; border-radius: 3px; line-height: 1.25; }
  .worlds-commands .line .note { color: #e8b9a0; font-size: .78em; font-weight: 600; line-height: 1.2; }
  .worlds-commands .line.empty { min-width: 0; width: .5em; height: .5em; padding: 0; border-radius: 50%; }
  .worlds-commands .line.opens .text::after { content: " ›"; }
  .worlds-commands .line.cannot { color: #a9a69d; opacity: .7; }
  .worlds-commands .line.minded .text { color: #e8b9a0; }
  .worlds-commands .line.chosen { border-color: #d8a657; opacity: 1; }
  .worlds-commands .line.holding { background: #6b4a2a; border-color: #f0c987; }
  .worlds-commands .middle { width: 34%; text-align: center; display: flex; flex-direction: column; align-items: center; gap: 4px; }
  .worlds-commands .title { margin: 0; font-size: 1.1em; color: #f0c987; }
  .worlds-commands .said { min-height: 1.4em; margin: 0; color: #e8b9a0; font-size: .88em; }
  .worlds-commands .said:empty { min-height: 0; }
  .worlds-commands .back { color: #a9a69d; font-size: .85em; }
  .worlds-commands .amount-picker { display: flex; flex-direction: column; align-items: center; gap: 6px; margin-top: 2px; }
  .worlds-commands .amount-range { color: #a9a69d; font-size: .82em; }
  .worlds-commands .amount-row, .worlds-commands .amount-acts { display: flex; align-items: center; justify-content: center; gap: 6px; }
  .worlds-commands .amount-input { width: 4.5em; padding: 3px 6px; text-align: center; font: inherit; font-weight: 600; color: #14191d; background: #f2eee4; border: 2px solid #d8a657; border-radius: 4px; }
  .worlds-commands .button { padding: 3px 10px; background: #2f3942; border: 1px solid #4a545d; border-radius: 4px; cursor: pointer; font-size: .9em; }
  .worlds-commands .button.ok { display: inline-flex; flex-direction: column; align-items: center; line-height: 1.2; }
  .worlds-commands .button.ok .note { color: #e8b9a0; font-size: .78em; font-weight: 600; line-height: 1.2; }
  .worlds-commands .button:hover { border-color: #d8a657; }
  .worlds-commands .button.minded { color: #e8b9a0; }
  .worlds-commands .button.holding { background: #6b4a2a; border-color: #f0c987; }
  .worlds-commands .keys { position: absolute; top: 10px; left: 22%; right: 22%; margin: 0; text-align: center; color: #d5d1c6; font-size: .9em; }
  .worlds-talk[hidden], .worlds-talk [hidden] { display: none !important; }
  .worlds-talk .head { display: flex; align-items: center; gap: 8px; }
  .worlds-talk .title { flex: 1; margin: 0; font-size: 1.08em; color: #f0c987; }
  .worlds-talk .button { padding: 3px 10px; background: #2f3942; border: 1px solid #4a545d; border-radius: 4px; cursor: pointer; font-size: .9em; }
  .worlds-talk .button:hover { border-color: #d8a657; }
  .worlds-talk .topics { display: flex; flex-direction: column; gap: 5px; }
  .worlds-talk .topic { display: grid; grid-template-columns: auto 1fr auto; gap: 2px 8px; align-items: baseline; padding: 6px 9px; background: #232b32; border: 2px solid transparent; border-radius: 4px; cursor: pointer; }
  .worlds-talk .topic:hover { background: #2c353e; }
  .worlds-talk .topic.chosen { border-color: #d8a657; background: #2d343b; }
  .worlds-talk .topic.cannot { opacity: .62; }
  .worlds-talk .topic.cannot.chosen { opacity: .92; }
  .worlds-talk .number { min-width: 1.5em; text-align: center; padding: 0 4px; font-size: .85em; font-weight: 700; color: #f0c987; background: rgb(16 22 28 / .85); border: 1px solid #4a545d; border-radius: 3px; }
  .worlds-talk .said { min-height: 1.3em; margin: 0; color: #e8b9a0; font-size: .92em; }
  .worlds-talk .said:empty { display: none; }
  .worlds-talk .keys { margin: 0; color: #a9a69d; font-size: .84em; }
  /* Conversation topics sit beside the lower-left text panel so earlier answers remain visible and scrollable. */
  .worlds-talk { position: fixed; left: calc(clamp(22rem, 36vw, 38rem) + 32px); bottom: 16px; width: min(29rem, calc(100vw - clamp(22rem, 36vw, 38rem) - 48px)); max-height: 55vh; overflow: auto; display: flex; flex-direction: column; gap: 8px; box-sizing: border-box; padding: 12px 14px; color: #f2eee4; font: max(15px, 1.4vh)/1.4 system-ui, sans-serif; background: rgb(16 22 28 / .94); border: 1px solid #3b444c; border-left: 3px solid #d8a657; border-radius: 6px; cursor: default; z-index: 2; }
  @media (max-width: 900px) {
    .worlds-talk { left: 16px; right: 16px; width: auto; bottom: 12.5rem; }
  }
  .worlds-talk .topic.asked .text { color: #c7c4ba; }
  .worlds-talk .asked-mark { color: #9fc28e; font-weight: 700; font-size: .9em; }
  .worlds-talk .why { grid-column: 2 / -1; color: #e8b9a0; font-size: .85em; }
`;

/** The key left of the 1. What is printed on it nobody types, so that it opens and closes also from within a line. */
const LEFT_OF_ONE = 'Backquote';

/** What `CrossroadsProduct` publishes. */
interface CrossroadsFacts {
  readonly worlds: WorldsNoticeFacts;
  readonly time: string;
  readonly notice: string;
  /** What a scene shows beside its words, as JSON, or ''. */
  readonly panel: string;
  /** That the game is saved, and what for, or that it couldn't be. Mostly ''. */
  readonly saving: string;
  readonly use: string;
  /** An open conversation's questions beside the lower-left text panel, or null when closed. */
  readonly talk: TalkFacts | null;
  /** The pack and what is open beside it, or null when neither is. */
  readonly pack: PackFacts | null;
  /** Whether that is a tab of a menu, to try it out. */
  readonly packInMenu: boolean;
  /** Whether the six-controls showcase test page is open. */
  readonly controlsPage: boolean;
  /** The ring of commands, or null while it is closed. */
  readonly commands: CommandsFacts | null;
  /** The places of the hotbar and of their own ring, while something can be put there. */
  readonly filling: HotbarFacts | null;
  /** Which way they face and what lies where, or null in a scene without a compass. */
  readonly compass: CompassFacts | null;
  /** The map they have open. */
  readonly map: MapFacts | null;
  /** The journal, or a book or a notice that they read. */
  readonly journal: JournalFacts | null;
  /** What is loading, between two scenes. */
  readonly loading: LoadingFacts | null;
  /** The lower-left text log and typing panel. */
  readonly words: WordsFacts | null;
  /** Whether a list, a chest, the ring or the pack is open, which has all the keys and names them itself. */
  readonly open: boolean;
  /** What lies on the number keys, or null while that isn't shown. */
  readonly hotbar: {
    readonly revision: number;
    /** Null once this page has said that it has that revision. */
    readonly lies: readonly OnHotbar[] | null;
    /** Counted from 0, and -1 for none. */
    readonly chosen: number;
    /** Why each can't be used now, or ''. */
    readonly whyNot: readonly string[];
  } | null;
  /** The keys that open the line in which one plays by typing. */
  readonly typingKeys: readonly string[];
  /** The keys that open the developer menu. */
  readonly menuKeys: readonly string[];
  readonly typing: boolean;
}

interface OnHotbar {
  readonly text: string;
  readonly empty: boolean;
  readonly picture: string;
}

export const mountProductUi: RustyApplicationUiMount = (root, context) => {
  const document = root.ownerDocument;
  const panel = document.createElement('div');
  panel.className = 'crossroads';
  const style = document.createElement('style');
  style.textContent = STYLE;
  const notice = worldsNotice(document);
  const aim = document.createElement('div');
  aim.className = 'aim';
  const use = document.createElement('p');
  use.className = 'use';
  const time = document.createElement('p');
  time.className = 'time';
  const saving = document.createElement('p');
  saving.className = 'saving';
  const words = document.createElement('p');
  words.className = 'notice';
  const hotbar = document.createElement('ul');
  hotbar.className = 'hotbar';
  let onHotbar = '';
  const kept = keepPart<readonly OnHotbar[]>((data) => context.intents?.claim('crossroads.hotbar', { kind: 'product-payload', contract: 'crossroads.hotbar.v1', data: { ...data } }));
  // The hotbar sits at the bottom right; all help text lives on the first page of the developer menu.
  const foot = document.createElement('div');
  foot.className = 'foot';
  foot.append(hotbar);
  panel.append(style, notice.element, words, aim, use, foot, time, saving);
  root.append(panel);

  const host = createLiveDebugHttpTransport(), link = linkHere(host);
  const typing = mountWordsConsole(root, {
    ask: (data) => context.intents?.claim(WORDS_INTENT, { kind: 'product-payload', contract: WORDS_CONTRACT, data: { ...data } }),
    link,
    input: context.input,
    focusGame: (clicked) => {
      if (!context.ui.active() || !clicked && developer.takesBack()) return;
      context.ui.setInteractionMode('gameplay');
      if (!clicked) context.ui.focusGameplay();
    },
    leaveGame: () => context.ui.setInteractionMode('interface'),
    time: {
      runs: 'world runs',
      waits: 'world waits',
      pass: [
        { label: 'One step', line: 'wait step' },
        { label: '½ s', line: 'wait 0.5' },
        { label: 'Until ready', line: 'wait ready' },
        { label: 'Until news', line: 'wait news' },
      ],
    },
  });
  // The keys stay with the game, and only the pointer is free while any of these is there.
  const shown = new Set<string>();
  let free = false;
  // What is said while one talks stands in the log, and the topics lie beside it. Everything else needs the room.
  let loads = false;
  const cover = (): void => typing.setCovered(loads || [...shown].some((name) => name !== 'talk'));
  const follow = (): void => {
    cover();
    if (free === shown.size > 0) return;
    free = shown.size > 0;
    typing.setUnlocked(free);
    context.ui.setCursorMode(free ? 'unlocked' : 'pointer-lock');
    // The game gets keys only while the picture has the focus, and what is open covers it. A page that is loaded while something is
    // open has never been clicked, so this gives it the keys too. With the pointer free nothing takes hold of it.
    // Whoever types or is in the menu has the keyboard there, and gets the game back when they leave it.
    if (context.ui.interactionMode() === 'gameplay' && context.ui.active()) context.ui.focusGameplay();
  };
  const opened = (name: string) => (open: boolean): void => {
    if (open) shown.add(name);
    else shown.delete(name);
  };
  const filling = mountHotbar(root, {
    ask: (data) => context.intents?.claim(HOTBAR_INTENT, { kind: 'product-payload', contract: HOTBAR_CONTRACT, data: { ...data } }),
    opened: opened('filling'),
  });
  const pack = mountPack(root, {
    ask: (data) => context.intents?.claim(PACK_INTENT, { kind: 'product-payload', contract: PACK_CONTRACT, data: { ...data } }),
    opened: opened('pack'),
    onto: filling,
  });
  const tabbed = mountTabbed(root, {
    ask: (data) => context.intents?.claim(PACK_INTENT, { kind: 'product-payload', contract: PACK_CONTRACT, data: { ...data } }),
    opened: opened('menu'),
  });
  const controls = mountControls(root, {
    input: context.input,
    opened: (open) => {
      opened('controls')(open);
      if (open) {
        context.ui.setInteractionMode('interface');
      } else if (!developer.hasKeys() && !typing.hasKeys() && !menu.isOpen() && context.ui.active()) {
        context.ui.setInteractionMode('gameplay');
        context.ui.focusGameplay();
      }
      follow();
    },
    close: () => {
      context.intents?.claim(CONTROLS_INTENT, {
        kind: 'product-payload',
        contract: CONTROLS_CONTRACT,
        data: { open: false },
      });
    },
  });
  // What is typed on the page is no key of the game.
  const types = (typing: boolean): void => {
    if (typing) context.ui.setInteractionMode('interface');
    else if (context.ui.active()) {
      context.ui.setInteractionMode('gameplay');
      context.ui.focusGameplay();
    }
  };
  const commands = mountCommands(root, {
    ask: (data) => context.intents?.claim(COMMANDS_INTENT, { kind: 'product-payload', contract: COMMANDS_CONTRACT, data: { ...data } }),
    opened: opened('commands'),
    types,
    busy: () => menu.isOpen() || typing.hasKeys() || developer.hasKeys(),
    onto: filling,
    letGo: () => context.intents?.claim(HOTBAR_INTENT, { kind: 'product-payload', contract: HOTBAR_CONTRACT, data: { act: 'let-go' } }),
  });
  const compass = mountCompass(panel, { label: 'What lies where' });
  const map = mountMap(root, {
    ask: (data) => context.intents?.claim(MAP_INTENT, { kind: 'product-payload', contract: MAP_CONTRACT, data: { ...data } }),
    opened: opened('map'),
    types,
  });
  const journal = mountJournal(root, {
    ask: (data) => context.intents?.claim(JOURNAL_INTENT, { kind: 'product-payload', contract: JOURNAL_CONTRACT, data: { ...data } }),
    opened: opened('journal'),
    types,
  });
  const talk = mountTalk(root, {
    ask: (data) => context.intents?.claim(TALK_INTENT, { kind: 'product-payload', contract: TALK_CONTRACT, data: { ...data } }),
    opened: opened('talk'),
    scrollLog: (lines) => typing.scroll(lines),
    busy: () => menu.isOpen() || typing.hasKeys() || developer.hasKeys(),
  });
  // It lies over all of these, and the line in which one types over it.
  const loading = mountLoading(root, {
    ask: (data) => context.intents?.claim(LOADING_INTENT, { kind: 'product-payload', contract: LOADING_CONTRACT, data: { ...data } }),
    opened: opened('loading'),
    // It goes only with the first picture, when nothing has to be said any more.
    covers: (there) => {
      loads = there;
      cover();
    },
  });
  // Mounted before the options menu so Escape and pointer-lock release close whatever is open on top first.
  const escapeLayers: EscapeLayer[] = [];
  const escape = mountEscape(root, {
    layers: escapeLayers,
    paused: () => menu.isOpen(),
    ui: context.ui,
    input: context.input,
  });
  const menu = addOptionsMenu(root, { context });
  const hands = mountHands();
  const night = mountNight(root);
  const ring = mountRing(root, {
    mountSliders: (sliders) => mountTunablesPanel(sliders, { transport: link }),
    link,
    aim,
    under: words,
    over: foot,
    busy: () => menu.isOpen() || typedIn || developer.hasKeys(),
    toGame: () => {
      context.ui.setInteractionMode('gameplay');
      context.ui.focusGameplay();
    },
    toPage: () => context.ui.setInteractionMode('interface'),
    closeLook: () => context.intents?.claim('crossroads.back', { kind: 'product-payload', contract: 'crossroads.back.v1', data: {} }),
  });
  const developer = mountDeveloperMenu<DeveloperShellPanel>(root, {
    mountShell: mountDeveloperShell,
    mountConsole: mountLiveDebugPanel,
    link,
    // The other two need a host behind the page.
    panels: link === host ? [{ kind: 'view', title: 'View', options: { viewport: context.viewport } }, { kind: 'scene', title: 'Objects' }, { kind: 'metrics', title: 'Drawing' }] : [{ kind: 'scene', title: 'Objects' }],
    focusGame: (clicked) => {
      if (!context.ui.active()) return;
      context.ui.setInteractionMode('gameplay');
      if (!clicked) context.ui.focusGameplay();
    },
    leaveGame: () => context.ui.setInteractionMode('interface'),
  });
  // Topmost to bottommost: whichever overlay currently has keyboard focus closes first, then developer menu, text line,
  // ring sliders, and every open game screen.
  escapeLayers.push(
    { back: () => typing.hasKeys() && typing.back() },
    { back: () => developer.hasKeys() && developer.close() },
    controls,
    { back: () => developer.close() },
    { back: () => typing.back() },
    { back: () => ring.backSliders() },
    journal,
    map,
    filling,
    commands,
    talk,
    tabbed,
    pack,
    { back: () => ring.backLook() },
  );
  let typedIn = false;
  let typingKeys: readonly string[] = [], menuKeys: readonly string[] = [];
  // Before anything else gets the key, also while the cursor is in the line. There one that types something does only that.
  const onKeyDown = (event: KeyboardEvent): void => {
    const opens = menuKeys.includes(event.code) ? developer : typingKeys.includes(event.code) ? typing : null;
    if (opens === null || event.repeat || menu.isOpen()) return;
    if (event.code !== LEFT_OF_ONE && event.key.length === 1 && (event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement)) return;
    event.preventDefault();
    event.stopPropagation();
    void opens.toggle();
  };
  document.addEventListener('keydown', onKeyDown, true);

  const unsubscribe = context.projection?.subscribe((envelope) => {
    // Another game runs from now on, or this one from the start.
    if (envelope === null) {
      pack.show(null);
      tabbed.show(null, '');
      controls.reset();
      commands.show(null);
      filling.show(null);
      map.show(null);
      journal.show(null);
      talk.show(null);
      loading.show(null);
      typing.show(null);
      compass.show(null);
      follow();
    }
    if (envelope?.stream !== 'crossroads') return;
    const facts = envelope.value as unknown as CrossroadsFacts;
    notice.show(facts.worlds);
    words.textContent = facts.notice;
    typedIn = facts.typing;
    const atNight = facts.panel.startsWith('{"scene":"night"');
    const atHands = facts.panel.startsWith('{"scene":"hands"');
    ring.show(atNight || atHands ? '' : facts.panel);
    night.show(atNight ? facts.panel : '');
    hands.show(atHands ? facts.panel : '');
    time.textContent = facts.time;
    saving.textContent = facts.saving;
    use.textContent = facts.use;
    talk.show(facts.talk);
    pack.show(facts.packInMenu ? null : facts.pack);
    tabbed.show(facts.packInMenu ? facts.pack : null, facts.notice);
    controls.show(facts.controlsPage);
    commands.show(facts.commands);
    filling.show(facts.filling);
    compass.show(facts.compass);
    map.show(facts.map);
    journal.show(facts.journal);
    loading.show(facts.loading, () => context.projection?.shown(envelope) ?? Promise.resolve());
    typing.show(facts.words);
    // Said once for all of them, so that from the ring to the pack the pointer stays as it is.
    follow();
    aim.hidden = free;
    const row = facts.hotbar;
    hotbar.hidden = row === null;
    const all = row && kept.take(row.revision, row.lies);
    // An empty place is there only while it is chosen.
    const places = all?.map((place, i) => ({ ...place, whyNot: row!.whyNot[i] ?? '', chosen: i === row!.chosen })).filter((place) => !place.empty || place.chosen);
    const lies = JSON.stringify(places);
    if (places && lies !== onHotbar) {
      onHotbar = lies;
      hotbar.replaceChildren(
        ...places.map((place) => {
          const line = document.createElement('li');
          makePicture(line).show(place.picture);
          const says = document.createElement('span');
          says.textContent = place.whyNot === '' ? place.text : `${place.text} (${place.whyNot})`;
          line.append(says);
          line.classList.toggle('cannot', place.whyNot !== '');
          line.classList.toggle('chosen', place.chosen);
          return line;
        }),
      );
    }
    ({ typingKeys, menuKeys } = facts);
    // Keys do nothing in the game now, and what they do would only show through from behind it.
    foot.hidden = use.hidden = facts.typing;
  });
  return {
    dispose() {
      unsubscribe?.();
      document.removeEventListener('keydown', onKeyDown, true);
      escape.dispose();
      ring.dispose();
      night.dispose();
      hands.dispose();
      typing.dispose();
      developer.dispose();
      pack.dispose();
      tabbed.dispose();
      controls.dispose();
      commands.dispose();
      filling.dispose();
      map.dispose();
      journal.dispose();
      talk.dispose();
      loading.dispose();
      compass.dispose();
      menu.dispose();
      panel.remove();
    },
  };
};
