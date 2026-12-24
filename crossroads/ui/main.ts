import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';

const STYLE = `
  .crossroads { position: fixed; inset: 0; pointer-events: none; color: #f2eee4; font: 15px/1.5 system-ui, sans-serif; text-shadow: 0 1px 3px #000; }
  .crossroads .worlds-notice { position: absolute; top: 24px; left: 28px; padding-left: 12px; border-left: 3px solid #d8a657; }
  .crossroads .foot { position: absolute; bottom: 24px; left: 28px; right: 28px; }
  .crossroads .foot p { margin: 0; }
  .crossroads .notice { position: absolute; top: 72px; left: 28px; margin: 0; white-space: pre-line; }
  .crossroads .time { position: absolute; top: 24px; right: 28px; margin: 0; }
  .crossroads .use { position: absolute; top: calc(50% + 28px); left: 50%; transform: translateX(-50%); margin: 0; white-space: pre; }
  .crossroads .aim { position: absolute; top: 50%; left: 50%; width: 4px; height: 4px; border-radius: 50%; background: #f2eee4; }
`;

/** What `CrossroadsProduct` publishes. */
interface CrossroadsFacts {
  readonly worlds: WorldsNoticeFacts;
  readonly scene: string;
  readonly time: string;
  readonly notice: string;
  readonly use: string;
  readonly scenes: readonly string[];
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
  keys.textContent =
    'Click to look around. WASD walks, Space jumps, C crouches, Esc releases the mouse. T: the world waits for you or runs. P pauses. ' +
    'By hand: N one step, H half a second, G until you can act again, B until something happens.';
  const time = document.createElement('p');
  time.className = 'time';
  const scenes = document.createElement('p');
  // One above the other, however many lines each takes.
  const foot = document.createElement('div');
  foot.className = 'foot';
  foot.append(scenes, keys);
  const words = document.createElement('p');
  words.className = 'notice';
  panel.append(style, notice.element, words, aim, use, foot, time);
  root.append(panel);

  const unsubscribe = context.projection?.subscribe((envelope) => {
    if (envelope?.stream !== 'crossroads') return;
    const facts = envelope.value as unknown as CrossroadsFacts;
    notice.show(facts.worlds);
    words.textContent = facts.notice;
    time.textContent = facts.time;
    use.textContent = facts.use;
    const names = facts.scenes.map((name, index) => `${index + 1} ${name}${name === facts.scene ? ' (now)' : ''}`);
    scenes.textContent = `Scenes: ${names.join(', ')}. R starts this one again.`;
  });
  return {
    dispose() {
      unsubscribe?.();
      panel.remove();
    },
  };
};
