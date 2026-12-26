import { createLiveDebugHttpTransport, mountLiveDebugPanel, mountTunablesPanel } from '@rusty-engine/live-debug';
import { addOptionsMenu } from '@rusty-engine/options-menu';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { mountRing } from './ring.js';
import { mountWordsConsole } from './worlds/words-console.js';
import { mountPack, PACK_CONTRACT, PACK_INTENT, type PackFacts } from './worlds/worlds-pack.js';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';

const STYLE = `
  .crossroads { position: fixed; inset: 0; pointer-events: none; color: #f2eee4; font: max(15px, 1.4vh)/1.5 system-ui, sans-serif; text-shadow: 0 1px 3px #000; }
  .crossroads .worlds-notice { position: absolute; top: 24px; left: 28px; padding-left: 12px; border-left: 3px solid #d8a657; }
  .crossroads .foot { position: absolute; bottom: 24px; left: 28px; right: 28px; display: flex; flex-direction: column; }
  .crossroads .foot[hidden] { display: none; }
  .crossroads .foot p { margin: 0; }
  .crossroads .notice { position: absolute; top: calc(24px + 3.2em); left: 28px; margin: 0; white-space: pre-line; }
  .crossroads .time { position: absolute; top: 24px; right: 28px; margin: 0; }
  .crossroads .use { position: absolute; top: calc(50% + 28px); left: 50%; transform: translateX(-50%); margin: 0; white-space: pre; }
  .crossroads .hotbar { align-self: flex-end; max-width: 28em; margin: 0 0 12px; padding: 6px 4px; list-style: none; text-align: right; background: rgb(16 22 28 / .6); border-radius: 4px; }
  .crossroads .hotbar:empty { display: none; }
  .crossroads .hotbar .cannot { color: #a9a69d; }
  .crossroads .hotbar li { border-right: 3px solid transparent; padding: 0 8px; }
  .crossroads .hotbar .chosen { border-right-color: #d8a657; background: rgb(216 166 87 / .35); color: #fff; }
  .crossroads .hotbar .chosen.cannot { color: #e4dccb; }
  .crossroads .aim { position: absolute; top: 50%; left: 50%; width: 4px; height: 4px; border-radius: 50%; background: #f2eee4; }
  .worlds-pack { display: flex; flex-direction: column; justify-content: center; align-items: center; gap: 12px; padding: 24px; box-sizing: border-box; color: #f2eee4; font: max(15px, 1.4vh)/1.4 system-ui, sans-serif; background: rgb(8 12 16 / .45); cursor: default; }
  .worlds-pack[hidden], .worlds-pack [hidden] { display: none !important; }
  .worlds-pack .sides { display: flex; gap: 16px; align-items: flex-start; max-width: 100%; }
  .worlds-pack .side, .worlds-pack .foot { background: rgb(16 22 28 / .92); border: 1px solid #3b444c; border-radius: 6px; padding: 12px; box-sizing: border-box; }
  .worlds-pack .side { width: min(30em, 45vw); }
  .worlds-pack .side.chosen { border-color: #d8a657; }
  .worlds-pack .head { display: flex; align-items: baseline; gap: 10px; margin-bottom: 8px; }
  .worlds-pack .title { flex: 1; margin: 0; font-size: 1.1em; }
  .worlds-pack .holds, .worlds-pack .about, .worlds-pack .keys { color: #a9a69d; font-size: .85em; }
  .worlds-pack .places { display: grid; grid-auto-rows: 1fr; gap: 6px; max-height: 50vh; overflow: auto; }
  .worlds-pack .places[data-nothing]:not([data-nothing=""])::after { content: attr(data-nothing); color: #a9a69d; }
  .worlds-pack .place { display: grid; grid-template-columns: 1fr auto; gap: 0 6px; align-content: start; min-height: 6.2em; padding: 5px 7px; box-sizing: border-box; overflow: hidden; background: #232b32; border: 2px solid transparent; border-radius: 4px; cursor: pointer; }
  .worlds-pack .list .place { min-height: 0; }
  .worlds-pack .place .about { grid-column: 1 / -1; }
  .worlds-pack .place.empty { background: #1a2026; }
  .worlds-pack .place.takes { border-color: #5d7f5a; }
  .worlds-pack .place.cannot { opacity: .45; }
  .worlds-pack .place.carried { opacity: .5; border-style: dashed; border-color: #a9a69d; }
  .worlds-pack .place.chosen { border-color: #d8a657; opacity: 1; }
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
  .worlds-pack .in-hand { transform: translate(12px, 12px); padding: 3px 8px; background: #d8a657; color: #14191d; border-radius: 4px; }
`;

/** The key left of the 1. What is printed on it nobody types in the line, so that it closes it as well. */
const LEFT_OF_ONE = 'Backquote';

/** What `CrossroadsProduct` publishes. */
interface CrossroadsFacts {
  readonly worlds: WorldsNoticeFacts;
  readonly time: string;
  readonly notice: string;
  /** What a scene shows beside its words, as JSON, or ''. */
  readonly panel: string;
  readonly use: string;
  /** The pack and what is open beside it, or null when neither is. */
  readonly pack: PackFacts | null;
  /** Whether a list, a chest or the pack is open, which has all the keys and names them itself. */
  readonly open: boolean;
  /** What lies on the number keys, and why it can't be used now, or ''. */
  readonly hotbar: readonly { readonly text: string; readonly whyNot: string; readonly chosen: boolean }[];
  /** What the keys do, by the names they have now, for what the player has in their hands. */
  readonly help: string;
  readonly scenesHelp: string;
  /** The keys that open the line in which one plays by typing. */
  readonly typingKeys: readonly string[];
  readonly typing: boolean;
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
  const keys = document.createElement('p');
  const time = document.createElement('p');
  time.className = 'time';
  const scenes = document.createElement('p');
  const words = document.createElement('p');
  words.className = 'notice';
  const hotbar = document.createElement('ul');
  hotbar.className = 'hotbar';
  let onHotbar = '';
  // One above the other, however many lines each takes.
  const foot = document.createElement('div');
  foot.className = 'foot';
  foot.append(hotbar, scenes, keys);
  panel.append(style, notice.element, words, aim, use, foot, time);
  root.append(panel);

  const typing = mountWordsConsole(root, {
    mountPanel: mountLiveDebugPanel,
    link: createLiveDebugHttpTransport(),
    focusGame: () => {
      if (!context.ui.active()) return;
      context.ui.setInteractionMode('gameplay');
      context.ui.focusGameplay();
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
  let packOpen = false;
  const pack = mountPack(root, {
    ask: (data) => context.intents?.claim(PACK_INTENT, { kind: 'product-payload', contract: PACK_CONTRACT, data: { ...data } }),
    // The keys stay with the game, and only the pointer is free.
    opened: (open) => {
      packOpen = open;
      context.ui.setCursorMode(open ? 'unlocked' : 'pointer-lock');
      // Whoever types or is in the menu has the keyboard there, and gets the game back when they leave it.
      if (!open && context.ui.interactionMode() === 'gameplay' && context.ui.active()) context.ui.focusGameplay();
    },
  });
  const menu = addOptionsMenu(root, { context });
  const ring = mountRing(root, {
    mountSliders: mountTunablesPanel,
    link: createLiveDebugHttpTransport(),
    aim,
    busy: () => menu.isOpen() || typedIn,
    toGame: () => {
      context.ui.setInteractionMode('gameplay');
      context.ui.focusGameplay();
    },
    toPage: () => context.ui.setInteractionMode('interface'),
  });
  let typedIn = false;
  let typingKeys: readonly string[] = [];
  // Before anything else gets the key, also while the cursor is in the line. There one that types something does only that.
  const onKeyDown = (event: KeyboardEvent): void => {
    if (!typingKeys.includes(event.code) || event.repeat || menu.isOpen()) return;
    if (event.code !== LEFT_OF_ONE && event.key.length === 1 && event.target instanceof HTMLInputElement) return;
    event.preventDefault();
    event.stopPropagation();
    void typing.toggle();
  };
  document.addEventListener('keydown', onKeyDown, true);

  const unsubscribe = context.projection?.subscribe((envelope) => {
    // Another game runs from now on, or this one from the start.
    if (envelope === null) pack.show(null);
    if (envelope?.stream !== 'crossroads') return;
    const facts = envelope.value as unknown as CrossroadsFacts;
    notice.show(facts.worlds);
    words.textContent = facts.notice;
    typedIn = facts.typing;
    ring.show(facts.panel);
    time.textContent = facts.time;
    use.textContent = facts.use;
    pack.show(facts.pack);
    aim.hidden = packOpen;
    const lies = JSON.stringify(facts.hotbar);
    if (lies !== onHotbar) {
      onHotbar = lies;
      hotbar.replaceChildren(
        ...facts.hotbar.map((place) => {
          const line = document.createElement('li');
          line.textContent = place.whyNot === '' ? place.text : `${place.text} (${place.whyNot})`;
          line.classList.toggle('cannot', place.whyNot !== '');
          line.classList.toggle('chosen', place.chosen);
          return line;
        }),
      );
    }
    keys.textContent = facts.help;
    scenes.textContent = facts.scenesHelp;
    typingKeys = facts.typingKeys;
    typing.follow(facts.typing);
    // Keys do nothing in the game now, and what they do would only show through from behind it.
    foot.hidden = use.hidden = facts.typing;
    // With something open neither do they, and in a small window its last lines would lie on top of them.
    scenes.hidden = keys.hidden = facts.open;
  });
  return {
    dispose() {
      unsubscribe?.();
      document.removeEventListener('keydown', onKeyDown, true);
      ring.dispose();
      typing.dispose();
      pack.dispose();
      menu.dispose();
      panel.remove();
    },
  };
};
