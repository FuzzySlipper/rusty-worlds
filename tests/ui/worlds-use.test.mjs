import assert from 'node:assert/strict';
import test from 'node:test';
import { mountUse } from '../../local/ui/worlds-use.js';
import { page } from './part.mjs';

function menu(options = {}) {
  const around = page(), asked = [], opened = [];
  let now = 1000, nextId = 1;
  const timers = new Map();
  around.window.performance = { now: () => now };
  around.window.setTimeout = (fn, ms) => {
    const id = nextId++;
    timers.set(id, { fn, at: now + (ms ?? 0) });
    return id;
  };
  around.window.clearTimeout = (id) => { timers.delete(id); };
  const advance = (ms) => {
    now += ms;
    for (const [id, entry] of [...timers]) {
      if (entry.at <= now) {
        timers.delete(id);
        entry.fn();
      }
    }
  };
  const use = mountUse(around.root, {
    ask: (req) => asked.push(req),
    opened: (open) => opened.push(open),
    ...options,
  });
  return {
    ...around,
    use,
    opened,
    advance,
    take: () => asked.splice(0),
    lines: () => use.element.find('line'),
  };
}

const sample = (more = {}) => ({
  thing: 'chest',
  title: 'Chest',
  chosen: 0,
  lines: [
    { label: '1', verb: 'open', words: 'Open', whyNot: '', minded: false },
    { label: '2', verb: 'steal', words: 'Take coin', whyNot: '', minded: true },
    { label: '3', verb: 'unlock', words: 'Unlock', whyNot: 'You have no key.', minded: false },
  ],
  said: '',
  keys: '1–3 or click: do it.',
  ...more,
});

test('shows numbered lines, dimmed reasons, clicks choose, and back closes', () => {
  const { use, opened, lines, take } = menu();
  assert.equal(use.back(), false);
  use.show(sample());
  assert.deepEqual([use.element.hidden, opened], [false, [true]]);
  assert.equal(use.element.find('title')[0].textContent, 'Chest');
  assert.deepEqual(lines().map((one) => one.find('number')[0].textContent), ['1', '2', '3']);
  assert.deepEqual(lines().map((one) => one.classList.contains('cannot')), [false, false, true]);
  assert.equal(lines()[2].find('note')[0].textContent, 'You have no key.');
  assert.equal(lines()[1].find('note')[0].textContent, '! Hold');

  // Clicking line 0 asks to choose it with thing + verb + words.
  lines()[0].send('pointerdown', { button: 0 });
  lines()[0].send('click');
  assert.deepEqual(take(), [{ act: 'choose', thing: 'chest', line: 0, verb: 'open', words: 'Open', held: false }]);

  // Dimmed line is still clickable so the game can explain or refuse.
  lines()[2].send('pointerdown', { button: 0 });
  lines()[2].send('click');
  assert.deepEqual(take(), [{ act: 'choose', thing: 'chest', line: 2, verb: 'unlock', words: 'Unlock', held: false }]);

  // Right click, backdrop click, Close button, and back().
  use.element.send('pointerdown', { button: 2 });
  use.element.send('pointerdown', { button: 0 });
  use.element.find('close')[0].send('click');
  assert.equal(use.back(), true);
  assert.deepEqual(take(), [{ act: 'back' }, { act: 'close' }, { act: 'close' }, { act: 'back' }]);

  use.show(null);
  assert.deepEqual([use.element.hidden, opened, use.back()], [true, [true, false], false]);
  use.dispose();
});

test('minded actions require holding, and rule-9 change mid-hold spoils the press', () => {
  const { use, lines, advance, take } = menu();
  use.show(sample());
  const steal = lines()[1];

  // Short click sends held: false.
  steal.send('pointerdown', { button: 0 });
  advance(100);
  steal.send('click');
  assert.deepEqual(take().map((one) => one.held), [false]);

  // Held press >= 350ms sends held: true.
  steal.send('pointerdown', { button: 0 });
  advance(400);
  steal.send('click');
  assert.deepEqual(take().map((one) => one.held), [true]);

  // If the line changes while held, the click is ignored so the wrong thing is never done.
  steal.send('pointerdown', { button: 0 });
  advance(400);
  use.show(sample({
    lines: [
      { label: '1', verb: 'open', words: 'Open', whyNot: '', minded: false },
      { label: '2', verb: 'burn', words: 'Burn chest', whyNot: '', minded: true },
    ],
  }));
  steal.send('click');
  assert.deepEqual(take(), []);
  use.dispose();
});

test('rows keep the same DOM nodes across redraws and Enter enforces hold on minded actions', () => {
  let busy = false;
  const { document, window, use, lines, advance, take } = menu({ busy: () => busy });
  use.show(sample());
  const before = [...lines()];
  use.show(sample({ chosen: 0 }));
  assert.deepEqual(lines(), before);
  assert.equal(lines()[0].classList.contains('chosen'), true);

  const down = (more = {}) => {
    let prevented = false;
    document.listeners.keydown({ key: 'Enter', repeat: false, defaultPrevented: false, target: use.element, preventDefault: () => { prevented = true; }, stopPropagation() {}, ...more });
    return prevented;
  };
  const up = () => document.listeners.keyup({ key: 'Enter', target: use.element });

  // Unminded line executes on tap (held: false) immediately on keydown.
  assert.equal(down(), true);
  assert.deepEqual(take(), [{ act: 'choose', thing: 'chest', line: 0, verb: 'open', words: 'Open', held: false }]);
  up();

  // Minded line: a single Enter tap sends held: false on keyup (refused by UsePage), NEVER held: true on keydown.
  use.show(sample({ chosen: 1 }));
  assert.equal(down(), true);
  assert.deepEqual(take(), []);
  assert.equal(lines()[1].classList.contains('holding'), true);
  advance(100);
  up();
  assert.equal(lines()[1].classList.contains('holding'), false);
  assert.deepEqual(take(), [{ act: 'choose', thing: 'chest', line: 1, verb: 'steal', words: 'Take coin', held: false }]);

  // Minded line: holding Enter for 350ms without changing choice sends held: true, and keyup sends nothing more.
  down();
  down({ repeat: true });
  advance(400);
  assert.deepEqual(take(), [{ act: 'choose', thing: 'chest', line: 1, verb: 'steal', words: 'Take coin', held: true }]);
  up();
  assert.deepEqual(take(), []);

  // Moving selection while holding Enter spoils the hold so nothing is sent.
  down();
  advance(150);
  use.show(sample({ chosen: 0 }));
  advance(300);
  up();
  assert.deepEqual(take(), []);

  // Window blur cancels an in-progress Enter hold.
  use.show(sample({ chosen: 1 }));
  down();
  window.listeners.blur();
  advance(400);
  up();
  assert.deepEqual(take(), []);

  busy = true;
  down();
  advance(400);
  up();
  assert.deepEqual(take(), []);
  use.dispose();
});
