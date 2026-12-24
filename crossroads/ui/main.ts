import type { RustyApplicationUiMount } from '@rusty-engine/product-ui';
import { worldsNotice, type WorldsNoticeFacts } from './worlds/worlds-notice.js';

const STYLE = `
  .crossroads { position: fixed; inset: 0; pointer-events: none; color: #f2eee4; font: 15px/1.5 system-ui, sans-serif; text-shadow: 0 1px 3px #000; }
  .crossroads .worlds-notice { position: absolute; top: 24px; left: 28px; padding-left: 12px; border-left: 3px solid #d8a657; }
  .crossroads .keys { position: absolute; bottom: 24px; left: 28px; margin: 0; }
  .crossroads .aim { position: absolute; top: 50%; left: 50%; width: 4px; height: 4px; border-radius: 50%; background: #f2eee4; }
`;

/** What `CrossroadsProduct` publishes. */
interface RoomFacts {
  readonly worlds: WorldsNoticeFacts;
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
  const keys = document.createElement('p');
  keys.className = 'keys';
  keys.textContent = 'Click to look around. WASD walks, Space jumps, Esc releases the mouse.';
  panel.append(style, notice.element, aim, keys);
  root.append(panel);

  const unsubscribe = context.projection?.subscribe((envelope) => {
    if (envelope?.stream !== 'crossroads') return;
    notice.show((envelope.value as unknown as RoomFacts).worlds);
  });
  return {
    dispose() {
      unsubscribe?.();
      panel.remove();
    },
  };
};
