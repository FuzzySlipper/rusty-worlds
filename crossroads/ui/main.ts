import { createLiveDebugHttpTransport, mountLiveDebugPanel, mountTunablesPanel } from '@rusty-engine/live-debug';
import { addOptionsMenu } from '@rusty-engine/options-menu';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { mountRing } from './ring.js';
import { mountWordsConsole } from './worlds/words-console.js';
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
    if (envelope?.stream !== 'crossroads') return;
    const facts = envelope.value as unknown as CrossroadsFacts;
    notice.show(facts.worlds);
    words.textContent = facts.notice;
    typedIn = facts.typing;
    ring.show(facts.panel);
    time.textContent = facts.time;
    use.textContent = facts.use;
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
      menu.dispose();
      panel.remove();
    },
  };
};
