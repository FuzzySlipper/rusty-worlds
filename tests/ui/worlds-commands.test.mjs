import assert from 'node:assert/strict';
import test from 'node:test';
import { mountCommands } from '../../local/ui/worlds-commands.js';
import { page } from './part.mjs';

const line = (words, more = {}) => ({ words, whyNot: '', opens: false, key: words, ...more });
const facts = (more = {}) => ({ title: 'Commands', hasBack: false, lines: [line('pack'), line('rest', { whyNot: 'Too near.' }), null, line('own', { opens: true, key: null })], pointed: -1, said: '', keys: '', buttons: [3], ...more });

/** A ring with its middle at 500, 500 and as wide as 400, which the mouse comes to from far to the left. */
function ring(options = {}) {
  const around = page(), asked = [], opened = [];
  const commands = mountCommands(around.root, { ask: (request) => asked.push(request), opened: (open) => opened.push(open), ...options });
  commands.element.find('ring')[0].box = { left: 300, top: 300, width: 400, height: 400 };
  const at = (name, x, y, more) => commands.element.send(name, { clientX: x, clientY: y, ...more });
  return { ...around, commands, opened, at, take: () => asked.splice(0), lines: () => commands.element.find('line') };
}

test('it points in the direction of the mouse, and one that lies still points nowhere', () => {
  const { commands, at, take } = ring();
  commands.show(facts());
  at('pointermove', 500, 500, { buttons: 0 });
  at('pointermove', 502, 500, { buttons: 0 });
  assert.deepEqual(take(), []);
  at('pointermove', 510, 400, { buttons: 0 });
  at('pointermove', 512, 380, { buttons: 0 });
  assert.deepEqual(take(), [{ act: 'point', line: 0, words: 'pack' }]);
  at('pointermove', 640, 500, { buttons: 0 });
  assert.deepEqual(take(), [{ act: 'point', line: 1, words: 'rest' }]);
});

test('the stick has pointed elsewhere since, and the mouse says nothing before it moves again', () => {
  const { commands, at, take } = ring();
  commands.show(facts());
  at('pointermove', 500, 500, { buttons: 0 });
  at('pointermove', 500, 400, { buttons: 0 });
  commands.show(facts({ pointed: 0 }));
  take();
  commands.show(facts({ pointed: 3 }));
  at('pointermove', 501, 400, { buttons: 0 });
  assert.deepEqual(take(), []);
  at('pointermove', 501, 390, { buttons: 0 });
  assert.deepEqual(take(), [{ act: 'point', line: 0, words: 'pack' }]);
});

test('a click anywhere in its direction chooses a line, and one in the middle goes back', () => {
  const { commands, at, take } = ring();
  commands.show(facts());
  at('pointerdown', 380, 505);
  at('pointerup', 380, 505);
  assert.deepEqual(take(), [{ act: 'choose', line: 3, words: 'own' }]);
  at('pointerdown', 505, 505);
  at('pointerup', 505, 505);
  assert.deepEqual(take(), [{ act: 'back' }]);
});

test('whoever holds a key and points with the mouse keeps that key', () => {
  const { commands, at, heard, take } = ring();
  commands.show(facts());
  at('pointermove', 500, 500, { buttons: 0 });
  at('pointermove', 500, 400, { buttons: 0 });
  for (const button of [0, 2]) {
    at('pointerdown', 500, 400, { button });
    at('pointerup', 500, 400, { button });
  }
  assert.deepEqual(heard(), []);
  take();
  // The button they held for a blow since before the ring. The game's page has to hear that it came up, and the ring has nothing of it.
  at('pointerup', 500, 400, { button: 0 });
  assert.deepEqual([heard(), take()], [['pointerup 0'], []]);
});

test('the button that opens the ring chooses when it comes up, and goes back when it is pressed anew', () => {
  const { commands, at, heard, take } = ring();
  commands.show(facts());
  at('pointerup', 500, 400, { button: 3 });
  assert.deepEqual([heard(), take()], [['pointerup 3'], [{ act: 'let-go' }]]);
  at('pointerdown', 500, 400, { button: 3 });
  assert.deepEqual([heard(), take()], [[], [{ act: 'back' }]]);
  // It closed the ring, and came up outside. The next time it is held it counts again.
  commands.show(null);
  commands.show(facts());
  at('pointerup', 500, 400, { button: 3 });
  assert.deepEqual(take(), [{ act: 'let-go' }]);
  // They have given it to another button.
  commands.show(facts({ buttons: [1] }));
  at('pointerup', 500, 400, { button: 3 });
  assert.deepEqual(take(), []);
  at('pointerup', 500, 400, { button: 1 });
  assert.deepEqual(take(), [{ act: 'let-go' }]);
});

test('a line is dragged to the hotbar, and let go of anywhere else', () => {
  const dropped = [], let_go = [];
  let on = true;
  const { commands, at, lines, take } = ring({ onto: { over: () => {}, drop: (x, y, carries) => { dropped.push(carries); return on; } }, letGo: () => let_go.push(1) });
  commands.show(facts());
  const pack = lines()[0];
  const drag = () => {
    pack.send('pointerdown', { clientX: 500, clientY: 340 });
    commands.element.send('pointermove', { clientX: 503, clientY: 340 });
    commands.element.send('pointermove', { clientX: 520, clientY: 340 });
    commands.element.send('pointerup', { clientX: 900, clientY: 800, buttons: 0 });
  };
  drag();
  assert.deepEqual([take(), dropped, let_go], [[{ act: 'take', line: 0, words: 'pack' }], ['pack'], []]);
  on = false;
  drag();
  assert.deepEqual(let_go, [1]);
  // What only opens another ring can't lie anywhere, so it stays a click.
  take();
  lines()[3].send('pointerdown', { clientX: 340, clientY: 500 });
  commands.element.send('pointermove', { clientX: 400, clientY: 560 });
  commands.element.send('pointerup', { clientX: 400, clientY: 560, buttons: 0 });
  assert.deepEqual(take(), [{ act: 'choose', line: 3, words: 'own' }]);
  assert.equal(at('pointercancel', 0, 0), undefined);
});

test('the lines stay the same elements while it is drawn anew, and say what the game says', () => {
  const { commands, lines, opened } = ring();
  commands.show(facts());
  const before = lines();
  commands.show(facts({ pointed: 1, said: 'Too near.' }));
  assert.deepEqual(lines(), before);
  assert.deepEqual(lines().map((one) => ['chosen', 'cannot', 'opens', 'empty'].filter((name) => one.classList.contains(name)).join(' ')), ['', 'chosen cannot', 'empty', 'opens']);
  assert.equal(commands.element.find('said')[0].textContent, 'Too near.');
  commands.show(null);
  commands.show(null);
  assert.deepEqual([opened, commands.element.hidden], [[true, false], true]);
});

test('minded slices show badges and Hold note, enforce 350 ms hold on click and Enter, and spoil on rule-9 change', () => {
  let now = 1000;
  let nextTimer = 1;
  const timers = new Map();
  const around = page(), asked = [];
  around.window.performance = { now: () => now };
  around.window.setTimeout = (fn, ms) => { const id = nextTimer++; timers.set(id, { fn, at: now + ms }); return id; };
  around.window.clearTimeout = (id) => timers.delete(id);
  const advance = (ms) => {
    now += ms;
    for (const [id, item] of [...timers]) if (item.at <= now) { timers.delete(id); item.fn(); }
  };

  const commands = mountCommands(around.root, { ask: (req) => asked.push(req) });
  commands.element.find('ring')[0].box = { left: 300, top: 300, width: 400, height: 400 };
  const mindedFacts = (more = {}) => facts({
    title: 'Chest',
    lines: [line('Open', { label: '1', minded: true, key: null }), line('Kick', { label: '2', minded: false, key: null })],
    pointed: 0,
    ...more,
  });

  commands.show(mindedFacts());
  const openLine = commands.element.find('line')[0];
  assert.equal(openLine.find('number')[0].textContent, '1');
  assert.equal(openLine.find('note')[0].textContent, '! Hold');
  assert.ok(openLine.classList.contains('minded'));

  // Quick click sends held: false.
  openLine.send('pointerdown', { clientX: 500, clientY: 340, button: 0 });
  assert.ok(openLine.classList.contains('holding'));
  now += 100;
  commands.element.send('pointerup', { clientX: 500, clientY: 340, button: 0 });
  assert.deepEqual(asked.splice(0), [{ act: 'choose', line: 0, words: 'Open', held: false }]);

  // Held click >= 350 ms sends held: true.
  openLine.send('pointerdown', { clientX: 500, clientY: 340, button: 0 });
  now += 400;
  commands.element.send('pointerup', { clientX: 500, clientY: 340, button: 0 });
  assert.deepEqual(asked.splice(0), [{ act: 'choose', line: 0, words: 'Open', held: true }]);

  // Rule-9 change mid-hold spoils the click.
  openLine.send('pointerdown', { clientX: 500, clientY: 340, button: 0 });
  commands.show(mindedFacts({ lines: [line('Shut', { label: '1', minded: true, key: null }), line('Kick', { label: '2', key: null })] }));
  now += 400;
  commands.element.send('pointerup', { clientX: 500, clientY: 340, button: 0 });
  assert.deepEqual(asked.splice(0), []);

  // Enter tap sends held: false; Enter hold >= 350 ms sends held: true.
  commands.show(mindedFacts());
  around.document.listeners.keydown({ key: 'Enter', repeat: false, defaultPrevented: false, target: null, preventDefault() {}, stopPropagation() {} });
  assert.ok(openLine.classList.contains('holding'));
  advance(100);
  around.document.listeners.keyup({ key: 'Enter' });
  assert.deepEqual(asked.splice(0), [{ act: 'choose', line: 0, words: 'Open', held: false }]);

  around.document.listeners.keydown({ key: 'Enter', repeat: false, defaultPrevented: false, target: null, preventDefault() {}, stopPropagation() {} });
  advance(360);
  assert.deepEqual(asked.splice(0), [{ act: 'choose', line: 0, words: 'Open', held: true }]);
  around.document.listeners.keyup({ key: 'Enter' });
  assert.deepEqual(asked.splice(0), []);
});

test('inline Number… picker takes keyboard focus when typing, steps and confirms, and stays unfocused on controller', () => {
  const around = page(), asked = [], typingChanges = [];
  const commands = mountCommands(around.root, { ask: (req) => asked.push(req), types: (on) => typingChanges.push(on) });
  const numFacts = (more = {}) => facts({
    title: 'Take grain',
    hasBack: true,
    number: { title: 'Take grain', unit: 'how many', least: 1, most: 14, value: 7, whole: true, minded: false, typed: '', types: true, ...more },
  });

  commands.show(numFacts());
  assert.deepEqual(typingChanges, [true]);
  const input = commands.element.find('amount-input')[0];
  assert.equal(input.value, '7');
  assert.equal(input.focused, true);

  // Plus/minus buttons step; Escape steps back to amounts.
  commands.element.find('plus')[0].send('click');
  commands.element.find('minus')[0].send('click');
  assert.deepEqual(asked.splice(0), [{ act: 'number-step', step: 1 }, { act: 'number-step', step: -1 }]);

  // Typing a number and pressing Enter confirms it.
  input.value = '6';
  input.send('input');
  input.send('keydown', { key: 'Enter', repeat: false });
  assert.deepEqual(asked.splice(0), [
    { act: 'number-set', value: 6, typed: '6' },
    { act: 'number-confirm', value: 6, typed: '6', held: false },
  ]);

  // Escape in the input sends back (returning to the amounts ring).
  input.send('keydown', { key: 'Escape' });
  assert.deepEqual(asked.splice(0), [{ act: 'back' }]);

  // Controller mode (`types: false`) leaves focus alone and releases typing mode.
  commands.show(numFacts({ types: false }));
  assert.deepEqual(typingChanges, [true, false]);
  assert.equal(input.focused, false);

  // Closing the ring cleans up cleanly.
  commands.show(null);
  assert.equal(commands.element.hidden, true);
});
