import { createLiveDebugHttpTransport, mountLiveDebugPanel } from '@rusty-engine/live-debug';
import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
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

/** Opens and closes the line in which one plays by typing: the key left of the 1, whatever is printed on it. */
const TYPING_KEY = 'Backquote';

/** What `CrossroadsProduct` publishes. */
interface CrossroadsFacts {
  readonly worlds: WorldsNoticeFacts;
  readonly scene: string;
  readonly time: string;
  readonly notice: string;
  readonly use: string;
  /** What lies on the number keys, and why it can't be used now, or ''. */
  readonly hotbar: readonly { readonly text: string; readonly whyNot: string; readonly chosen: boolean }[];
  /** Whether they look around with a controller. */
  readonly controller: boolean;
  readonly scenes: readonly string[];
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
  const byKey =
    'Click to look around. WASD walks, Space jumps, C crouches, Esc releases the mouse. T: the world waits for you or runs. P pauses. ' +
    'Where there is a hotbar, a number does what lies there. The wheel chooses, and its button or 0 does what is chosen. ' +
    'By hand: N one step, H half a second, G until you can act again, B until something happens. The key left of the 1: play by typing. ' +
    'With a controller, look around with its right stick, and its buttons are explained here.';
  const byButton =
    'The left stick walks and the right one looks. A jumps, B crouches, X uses, View opens your pack, the triggers shoot and strike, RB rests. ' +
    'The cross chooses on the hotbar and Y does it. LB lets half a second pass, and Menu pauses.';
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
    focusGame: () => context.ui.focusGameplay(),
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
  // Before anything else gets the key, also while the cursor is in the line.
  const onKeyDown = (event: KeyboardEvent): void => {
    if (event.code !== TYPING_KEY || event.repeat) return;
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
    keys.textContent = facts.controller ? byButton : byKey;
    typing.follow(facts.typing);
    // Keys do nothing in the game now, and what they do would only show through from behind it.
    foot.hidden = use.hidden = facts.typing;
    const names = facts.scenes.map((name, index) => `${index + 1} ${name}${name === facts.scene ? ' (now)' : ''}`);
    scenes.textContent = `Scenes: ${names.join(', ')}. Hold Y and press the number. R starts this one again.`;
  });
  return {
    dispose() {
      unsubscribe?.();
      document.removeEventListener('keydown', onKeyDown, true);
      typing.dispose();
      panel.remove();
    },
  };
};
