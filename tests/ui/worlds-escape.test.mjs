import assert from 'node:assert/strict';
import test from 'node:test';
import { mountEscape } from '../../local/ui/worlds-escape.js';

function harness({ active = true, interactionMode = 'gameplay', cursorMode = 'pointer-lock', paused = false } = {}) {
  const docListeners = new Map();
  const winListeners = new Map();
  const add = (map) => (name, fn) => {
    if (!map.has(name)) map.set(name, []);
    map.get(name).push(fn);
  };
  const remove = (map) => (name, fn) => {
    const list = map.get(name);
    if (!list) return;
    map.set(name, list.filter((one) => one !== fn));
  };
  const window = { addEventListener: add(winListeners), removeEventListener: remove(winListeners) };
  const document = {
    defaultView: window,
    pointerLockElement: null,
    addEventListener: add(docListeners),
    removeEventListener: remove(docListeners),
  };
  const root = { ownerDocument: document };
  const state = { active, interactionMode, cursorMode, paused };
  let inputObserver = null;
  const ui = {
    active: () => state.active,
    interactionMode: () => state.interactionMode,
    cursorMode: () => state.cursorMode,
  };
  const input = {
    subscribe(fn) {
      inputObserver = fn;
      return () => { inputObserver = null; };
    },
  };
  const fireDoc = (name, extra = {}) => {
    let prevented = false, stoppedImmediate = false;
    const event = {
      defaultPrevented: false,
      isComposing: false,
      repeat: false,
      preventDefault() { prevented = true; this.defaultPrevented = true; },
      stopImmediatePropagation() { stoppedImmediate = true; },
      ...extra,
    };
    for (const fn of [...(docListeners.get(name) ?? [])]) {
      fn(event);
      if (stoppedImmediate) break;
    }
    return { prevented, stoppedImmediate };
  };
  const fireWin = (name) => {
    for (const fn of [...(winListeners.get(name) ?? [])]) fn({});
  };
  const fireInput = (fact) => inputObserver?.({ fact });
  return { root, document, state, ui, input, fireDoc, fireWin, fireInput, docListeners };
}

test('Escape closes only the topmost open layer, one press at a time, and falls through once nothing is open', () => {
  const { root, fireDoc } = harness();
  const closed = [];
  let top = true, mid = true, bottom = true;
  const esc = mountEscape(root, {
    layers: [
      { back: () => { if (!top) return false; top = false; closed.push('top'); return true; } },
      { back: () => { if (!mid) return false; mid = false; closed.push('mid'); return true; } },
      { back: () => { if (!bottom) return false; bottom = false; closed.push('bottom'); return true; } },
    ],
  });

  // First press closes top only; held repeats do not close mid or reach options menu.
  assert.deepEqual(fireDoc('keydown', { key: 'Escape' }), { prevented: true, stoppedImmediate: true });
  assert.deepEqual(closed, ['top']);
  assert.deepEqual(fireDoc('keydown', { key: 'Escape', repeat: true }), { prevented: true, stoppedImmediate: true });
  assert.deepEqual(closed, ['top']);

  // Lifting Escape lets the next press close mid.
  fireDoc('keyup', { key: 'Escape' });
  assert.deepEqual(fireDoc('keydown', { key: 'Escape' }), { prevented: true, stoppedImmediate: true });
  assert.deepEqual(closed, ['top', 'mid']);
  fireDoc('keyup', { key: 'Escape' });

  // Next press closes bottom.
  assert.deepEqual(fireDoc('keydown', { key: 'Escape' }), { prevented: true, stoppedImmediate: true });
  assert.deepEqual(closed, ['top', 'mid', 'bottom']);
  fireDoc('keyup', { key: 'Escape' });

  // Nothing left open: Escape is NOT prevented, so the Engine's options menu hears it.
  assert.deepEqual(fireDoc('keydown', { key: 'Escape' }), { prevented: false, stoppedImmediate: false });
  esc.dispose();
});

test('window blur resets held Escape state', () => {
  const { root, fireDoc, fireWin } = harness();
  let layers = 2;
  const esc = mountEscape(root, {
    layers: [{ back: () => layers > 0 && (--layers >= 0) }],
  });
  fireDoc('keydown', { key: 'Escape' });
  assert.equal(layers, 1);
  fireWin('blur');
  // Repeat after blur shouldn't be swallowed by stale held state, and a fresh press closes the second layer.
  assert.deepEqual(fireDoc('keydown', { key: 'Escape', repeat: true }), { prevented: false, stoppedImmediate: false });
  assert.deepEqual(fireDoc('keydown', { key: 'Escape' }), { prevented: true, stoppedImmediate: true });
  assert.equal(layers, 0);
  esc.dispose();
});

test('pointerlockchange closes an open overlay before the options menu listener hears it', () => {
  const { root, ui, state, fireDoc, docListeners } = harness();
  let overlayOpen = true;
  let optionsOpened = 0;
  const esc = mountEscape(root, {
    layers: [{ back: () => { if (!overlayOpen) return false; overlayOpen = false; return true; } }],
    ui,
  });
  // Simulate addOptionsMenu registering its pointerlockchange listener AFTER mountEscape.
  docListeners.get('pointerlockchange').push(() => { optionsOpened++; });

  const first = fireDoc('pointerlockchange');
  assert.deepEqual([first.stoppedImmediate, overlayOpen, optionsOpened], [true, false, 0]);

  // Now nothing is open: pointerlockchange reaches the options menu listener.
  const second = fireDoc('pointerlockchange');
  assert.deepEqual([second.stoppedImmediate, optionsOpened], [false, 1]);

  // In interface mode or free cursor mode, pointerlockchange does not touch gameplay overlays.
  overlayOpen = true;
  state.interactionMode = 'interface';
  fireDoc('pointerlockchange');
  assert.equal(overlayOpen, true);
  esc.dispose();
});

test('controller button-1 steps back, and paused suppresses Escape, pointerlockchange and controller', () => {
  const { root, ui, input, state, fireDoc, fireInput } = harness();
  let steps = 3;
  const esc = mountEscape(root, {
    layers: [{ back: () => steps > 0 && (--steps >= 0) }],
    paused: () => state.paused,
    ui,
    input,
  });

  fireInput({ kind: 'controller-button', button: 'button-1', edge: 'pressed' });
  fireInput({ kind: 'controller-button', button: 'button-1', edge: 'released' });
  fireInput({ kind: 'controller-button', button: 'button-0', edge: 'pressed' });
  assert.equal(steps, 2);

  state.paused = true;
  assert.deepEqual(fireDoc('keydown', { key: 'Escape' }), { prevented: false, stoppedImmediate: false });
  assert.deepEqual(fireDoc('pointerlockchange'), { prevented: false, stoppedImmediate: false });
  fireInput({ kind: 'controller-button', button: 'button-1', edge: 'pressed' });
  assert.equal(steps, 2);
  esc.dispose();
});

test('pointerlockchange bounce right after Escape closes the last screen does not open the options menu', () => {
  let time = 1000;
  const { root, document, ui, fireDoc, docListeners } = harness();
  document.defaultView.performance = { now: () => time };
  let packOpen = true;
  let optionsOpened = 0;
  const esc = mountEscape(root, {
    layers: [{ back: () => { if (!packOpen) return false; packOpen = false; return true; } }],
    ui,
  });
  docListeners.get('pointerlockchange').push(() => { optionsOpened++; });

  // Escape closes pack; immediately afterwards Chromium drops the freshly re-acquired pointer lock.
  assert.deepEqual(fireDoc('keydown', { key: 'Escape' }), { prevented: true, stoppedImmediate: true });
  assert.equal(packOpen, false);
  time += 30;
  fireDoc('keyup', { key: 'Escape' });
  time += 20;
  const bounce = fireDoc('pointerlockchange');
  assert.deepEqual([bounce.stoppedImmediate, optionsOpened], [true, 0]);

  // A subsequent real Escape or pointerlockchange after the bounce reaches the options menu.
  time += 50;
  const realDrop = fireDoc('pointerlockchange');
  assert.deepEqual([realDrop.stoppedImmediate, optionsOpened], [false, 1]);
  esc.dispose();
});
