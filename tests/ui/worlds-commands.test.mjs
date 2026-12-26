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
