import test from 'node:test';
import assert from 'node:assert/strict';
import {
  DEFAULT_CURSOR_ART,
  detectCursorState,
  mountCursor,
} from '../../local/ui/worlds-cursor.js';
import { createDom, makeEvent } from './controls-dom.mjs';

test('mountCursor hides OS cursor, tracks via translate3d, detects semantic states, and honors overrides', () => {
  const { document, window, body: root } = createDom();
  let locked = false;
  const cursor = mountCursor(root, { isPointerLocked: () => locked });

  assert.equal(document.documentElement.classList.contains('worlds-cursor-active'), true);
  assert.equal(cursor.element.hidden, true);
  assert.equal(Object.keys(DEFAULT_CURSOR_ART).length, 12);

  document._dispatch(root, makeEvent('pointermove', { clientX: 100, clientY: 200, buttons: 0 }));
  assert.equal(cursor.element.hidden, false);
  assert.equal(cursor.state(), 'default');
  assert.match(cursor.element.style.transform, /^translate3d\(/);

  const btn = document.createElement('button');
  root.append(btn);
  document._dispatch(btn, makeEvent('pointermove', { clientX: 120, clientY: 210, buttons: 0 }));
  assert.equal(cursor.state(), 'pointer');

  const npc = document.createElement('button');
  npc.setAttribute('data-cursor', 'talk');
  root.append(npc);
  assert.equal(detectCursorState(npc), 'talk');
  document._dispatch(npc, makeEvent('pointermove', { clientX: 140, clientY: 220, buttons: 0 }));
  assert.equal(cursor.state(), 'talk');

  const disabledBtn = document.createElement('button');
  disabledBtn.setAttribute('aria-disabled', 'true');
  root.append(disabledBtn);
  assert.equal(detectCursorState(disabledBtn), 'disabled');

  cursor.setOverride('drag', 'grabbing');
  assert.equal(cursor.state(), 'grabbing');
  cursor.setOverride('drag', 'invalid');
  assert.equal(cursor.state(), 'invalid');
  cursor.setOverride('drag', null);
  assert.equal(cursor.state(), 'talk');

  locked = true;
  document._dispatch(document.documentElement, makeEvent('pointerlockchange', { bubbles: true }));
  assert.equal(cursor.element.hidden, true);
  assert.equal(document.documentElement.classList.contains('worlds-cursor-active'), false);

  locked = false;
  document._dispatch(document.documentElement, makeEvent('pointerlockchange', { bubbles: true }));
  assert.equal(document.documentElement.classList.contains('worlds-cursor-active'), true);
  document._dispatch(root, makeEvent('pointermove', { clientX: 300, clientY: 400, buttons: 0 }));
  assert.equal(cursor.element.hidden, false);
  assert.equal(cursor.position().x, 300);
  assert.equal(cursor.position().y, 400);

  window.dispatchEvent(makeEvent('blur'));
  assert.equal(cursor.element.hidden, true);

  cursor.setOverride('drag', 'grabbing');
  cursor.reset();
  assert.equal(cursor.state(), 'default');

  cursor.dispose();
  assert.equal(document.documentElement.classList.contains('worlds-cursor-active'), false);
});

test('mountCursor renders raster imageUrl cursors, supports setArt(state, art) and setArt(map), and detects custom sliders', () => {
  const { document, body: root } = createDom();
  const cursor = mountCursor(root, {
    art: {
      default: { imageUrl: '/art/cursor-default.png', hotspot: [6, 4], size: 36 },
    },
  });

  document._dispatch(root, makeEvent('pointermove', { clientX: 50, clientY: 60, buttons: 0 }));
  const artHost = cursor.element.children[0];
  assert.equal(artHost.style.width, '36px');
  assert.equal(artHost.style.height, '36px');
  assert.equal(artHost.children.length, 1);
  const img = artHost.children[0];
  assert.equal(img.tagName, 'IMG');
  assert.equal(img.getAttribute('src'), '/art/cursor-default.png');
  assert.equal(img.getAttribute('draggable'), 'false');
  assert.equal(img.getAttribute('alt'), '');
  assert.equal(img.style.width, '100%');
  assert.equal(img.style.height, '100%');
  assert.equal(img.style.display, 'block');
  assert.equal(img.style.pointerEvents, 'none');
  assert.equal(cursor.element.style.transform, 'translate3d(44.0px, 56.0px, 0)');

  // 2-arg setArt(state, art) switches to another raster PNG cursor cleanly.
  cursor.setArt('default', { imageUrl: '/art/cursor-brass.png', hotspot: [2, 2], size: 32 });
  assert.equal(artHost.children[0].getAttribute('src'), '/art/cursor-brass.png');
  assert.equal(artHost.style.width, '32px');

  // Switching back to SVG art clears the <img> child and renders SVG markup.
  cursor.setArt('default', { svg: '<svg viewBox="0 0 16 16"></svg>', hotspot: [1, 1], size: 28 });
  assert.equal(artHost.children.length, 0);
  assert.equal(artHost.innerHTML, '<svg viewBox="0 0 16 16"></svg>');

  // Custom [role="slider"] maps to grab cursor, disabled maps to disabled.
  const slider = document.createElement('div');
  slider.setAttribute('role', 'slider');
  root.append(slider);
  assert.equal(detectCursorState(slider), 'grab');
  slider.setAttribute('aria-disabled', 'true');
  assert.equal(detectCursorState(slider), 'disabled');

  cursor.dispose();
});
