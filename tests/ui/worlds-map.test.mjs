import assert from 'node:assert/strict';
import test from 'node:test';
import { mountMap, outline } from '../../local/ui/worlds-map.js';
import { page } from './part.mjs';

const point = (id, x, y, more = {}) => ({ id, kind: 'place', name: id, x, y, first: false, ...more });
const facts = (more = {}) => ({
  map: 'field', name: 'The field', others: true, asked: 0, revision: 1, shapes: null, seen: null, centre: { x: 0, y: 0 }, cross: { x: 0, y: 0 }, across: 100, dragged: false,
  here: { x: 0, y: 0, yaw: 0 }, points: [point('mill', 10, 0)], chosen: null, own: false, asks: false, writing: null, said: '', keys: '', ...more,
});

/** The sheet is 400 by 200 pixels, so that a metre is 2 of them. */
function map() {
  const around = page(), asked = [], opened = [], types = [];
  const it = mountMap(around.root, { ask: (request) => asked.push(request), opened: (open) => opened.push(open), types: (on) => types.push(on) });
  const sheet = it.element.find('sheet')[0];
  sheet.box = { left: 100, top: 50, width: 400, height: 200 };
  const take = () => asked.splice(0).map(({ number, map: which, ...rest }) => rest);
  return { ...around, it, sheet, opened, types, take, asked, land: () => it.element.find('land')[0].attributes.viewBox, part: (name) => it.element.find(name)[0] };
}
/** Everything has been said about what the page has. */
const ready = (it, take, more) => { it.show(facts({ shapes: [], ...more })); take(); it.show(facts(more)); };

test('a click means the spot it is on, or what lies there', () => {
  const { it, sheet, take, part } = map();
  ready(it, take);
  sheet.send('pointerdown', { clientX: 320, clientY: 130 });
  sheet.send('pointerup', { clientX: 320, clientY: 130, buttons: 0 });
  assert.deepEqual(take(), [{ act: 'spot', x: 10, y: -10 }]);
  const pip = part('point').children[0];
  assert.deepEqual([part('point').style.left, part('point').style.top], ['220.0px', '100.0px']);
  // The pointer trembles a little, and the sheet has caught it.
  pip.send('pointerdown', { clientX: 320, clientY: 150 });
  sheet.send('pointermove', { clientX: 323, clientY: 151 });
  sheet.send('pointerup', { clientX: 323, clientY: 151, buttons: 0 });
  assert.deepEqual(take(), [{ act: 'point', id: 'mill' }]);
});

test('a pull moves the map with the pointer, and it stays there until the game has it so', () => {
  const { it, sheet, take, land, asked } = map();
  ready(it, take);
  assert.equal(land(), '-100 -50 200 100');
  sheet.send('pointerdown', { clientX: 200, clientY: 100 });
  sheet.send('pointermove', { clientX: 240, clientY: 100 });
  assert.equal(land(), '-120 -50 200 100');
  it.show(facts({ dragged: true, asked: 1 }));
  assert.equal(land(), '-120 -50 200 100');
  sheet.send('pointerup', { clientX: 240, clientY: 100, buttons: 0 });
  const [drag, dropped] = asked;
  assert.deepEqual([drag.act, dropped.act, dropped.x, dropped.y], ['drag', 'dropped', -20, 0]);
  // What the game says of the time before that doesn't throw it back.
  it.show(facts({ dragged: true, asked: drag.number }));
  assert.equal(land(), '-120 -50 200 100');
  it.show(facts({ centre: { x: -15, y: 0 }, asked: dropped.number }));
  assert.equal(land(), '-115 -50 200 100');
});

test('a pull ends when the game says so, and when nobody hears the button come up', () => {
  const { it, sheet, take, land, window } = map();
  ready(it, take);
  sheet.send('pointerdown', { clientX: 200 });
  sheet.send('pointermove', { clientX: 240 });
  it.show(facts({ dragged: true }));
  // They went back.
  it.show(facts());
  assert.equal(land(), '-100 -50 200 100');
  take();
  sheet.send('pointermove', { clientX: 260 });
  sheet.send('pointerup', { clientX: 260, buttons: 0 });
  assert.deepEqual(take(), []);
  for (const end of [() => sheet.send('pointermove', { clientX: 300, buttons: 0 }), () => window.listeners.blur(), () => sheet.send('pointercancel')]) {
    sheet.send('pointerdown', { clientX: 200 });
    sheet.send('pointermove', { clientX: 240 });
    end();
    assert.deepEqual(take().map((one) => one.act), ['drag', 'dropped']);
    sheet.send('pointermove', { clientX: 300, buttons: 0 });
    assert.deepEqual(take(), []);
  }
});

test('a notch of the wheel is a step about what the pointer is on, and small turns add up', () => {
  const { it, sheet, take } = map();
  ready(it, take);
  sheet.send('wheel', { deltaY: -120, deltaMode: 0, clientX: 340, clientY: 150 });
  assert.deepEqual(take(), [{ act: 'zoom', steps: 1, about: true, x: 20, y: 0 }]);
  for (let i = 0; i < 3; i++) sheet.send('wheel', { deltaY: 15, deltaMode: 0, clientX: 300, clientY: 150 });
  assert.deepEqual(take(), []);
  sheet.send('wheel', { deltaY: 15, deltaMode: 0, clientX: 300, clientY: 150 });
  assert.deepEqual(take(), [{ act: 'zoom', steps: -1, about: true, x: 0, y: 0 }]);
});

test('what is drawn is said to be there once, and asked for by a page that has only just come', () => {
  const { it, take, part } = map();
  it.show(facts());
  it.show(facts());
  assert.deepEqual(take(), [{ act: 'want' }]);
  const field = { kind: 'meadow', line: false, points: [0, 0, 5, 0, 5, 5] };
  it.show(facts({ shapes: [field] }));
  it.show(facts({ shapes: [field] }));
  assert.deepEqual(take(), [{ act: 'have', revision: 1, seen: 0 }]);
  assert.equal(part('meadow').attributes.points, '0 0 5 0 5 5');
  it.show(facts({ map: 'other', shapes: [], points: [] }));
  assert.equal(part('meadow'), undefined);
});

test('a drawing asked for while another scene loads still comes, and until then the map says that it is coming', () => {
  const { it, take, part } = map();
  const field = { kind: 'meadow', line: false, points: [0, 0, 5, 0, 5, 5] };
  // The page has only just come, and what it asks for is lost with everything else that is done while something loads.
  it.show(facts());
  assert.deepEqual([take(), part('waits').hidden], [[{ act: 'want' }], false]);
  it.show(null);
  // They are where they were, with the map open: it asks again, and says meanwhile that something is missing.
  it.show(facts());
  assert.deepEqual([take(), part('waits').hidden, part('meadow')], [[{ act: 'want' }], false, undefined]);
  it.show(facts({ shapes: [field] }));
  assert.deepEqual([take(), part('waits').hidden], [[{ act: 'have', revision: 1, seen: 0 }], true]);
  assert.ok(part('meadow'));
});

test('a map that draws itself grows by its new pieces', () => {
  const { it, take, part } = map();
  const seen = (since, upTo, tiles) => ({ fine: 0.5, side: 2, storey: 0, since, upTo, tiles });
  it.show(facts({ shapes: [], seen: seen(0, 4, [{ x: 0, y: 0, storey: 0, squares: '..# ' }, { x: 0, y: 0, storey: -1, squares: '....' }]) }));
  assert.deepEqual(take(), [{ act: 'have', revision: 1, seen: 4 }]);
  const pieces = () => it.element.find('tiles');
  assert.deepEqual(pieces().map((one) => one.classList.contains('beneath')), [false, true]);
  assert.equal(part('floor').attributes.d, 'M0 0h2v1h-2z');
  it.show(facts({ seen: seen(4, 6, [{ x: 0, y: 0, storey: 0, squares: '..##' }]) }));
  assert.equal(pieces().length, 2);
  assert.equal(outline('..##', 2, '#'), 'M0 1h2v1h-2z');
  assert.deepEqual(take(), [{ act: 'have', revision: 1, seen: 6 }]);
  // Something got lost on the way.
  it.show(facts({ seen: seen(9, 9, []) }));
  assert.deepEqual(take(), [{ act: 'want' }]);
});

test('names never lie on each other, and the chosen one is always there', () => {
  const { it } = map();
  const name = () => it.element.find('point').filter((one) => !one.find('name')[0].hidden).map((one) => one.find('name')[0].textContent);
  const points = [point('mill', 10, 0), point('barn', 12, 1), point('home', 11, 2, { first: true }), point('far', 90, 0)];
  it.show(facts({ points }));
  assert.deepEqual(name(), ['home', 'far']);
  it.show(facts({ points, chosen: 'barn' }));
  assert.deepEqual(name(), ['barn', 'far']);
});

test('with a keyboard they type on a mark, and nothing typed is for the game', () => {
  const { it, take, types, part, root } = map();
  ready(it, take);
  part('mark').send('click');
  assert.deepEqual(take(), [{ act: 'mark' }]);
  it.show(facts({ writing: { ready: 'Danger', was: 'Old', types: true, most: 120 } }));
  const text = part('text');
  assert.deepEqual([types, text.focused, text.value], [[true], true, 'Old']);
  text.value = 'Left is water';
  it.show(facts({ writing: { ready: 'Danger', was: 'Old', types: true, most: 120 } }));
  assert.equal(text.value, 'Left is water');
  const heard = [];
  root.addEventListener('keydown', (event) => heard.push(event.key));
  for (const key of ['q', 'Enter', 'ArrowDown', 'Escape']) text.send('keydown', { key, type: 'keydown' });
  assert.deepEqual(heard, []);
  assert.deepEqual(take(), [{ act: 'mark', words: 'Left is water' }, { act: 'word', steps: 1 }, { act: 'back' }]);
  it.show(facts());
  assert.deepEqual([types, text.focused], [[true, false], false]);
});

test('a word that stands ready takes the place of what was written, until they type again', () => {
  const { it, take, part } = map();
  ready(it, take);
  const writes = (now) => it.show(facts({ writing: { ready: now, was: 'Danger', types: true, most: 120 } }));
  writes('Look here');
  const text = part('text');
  const last = () => take().at(-1);
  part('write').send('click');
  assert.deepEqual(last(), { act: 'mark', words: 'Danger' });
  part('next').send('click');
  // They are quicker than the game. It has the word already, and an empty line means that one.
  part('write').send('click');
  assert.deepEqual(take(), [{ act: 'word', steps: 1 }, { act: 'mark', words: '' }]);
  writes('Way on');
  assert.equal(text.value, 'Way on');
  text.value = 'Way on, left';
  text.send('input');
  writes('Way on');
  assert.equal(text.value, 'Way on, left');
  part('write').send('click');
  assert.deepEqual(last(), { act: 'mark', words: 'Way on, left' });
  // The one that stands there already can be taken too.
  part('word').send('click');
  assert.equal(text.value, 'Way on');
  part('write').send('click');
  assert.deepEqual(last(), { act: 'mark', words: '' });
});

test('with a controller the words stand ready and nothing takes the focus', () => {
  const { it, types, part, take } = map();
  ready(it, take);
  it.show(facts({ writing: { ready: 'Danger', was: 'Old', types: false, most: 120 } }));
  assert.deepEqual([types, part('text').hidden, part('word').textContent], [[], true, 'Danger']);
  // What was there before isn't seen, and so it isn't what is written.
  part('write').send('click');
  assert.deepEqual(take(), [{ act: 'mark', words: '' }]);
});

test('taking a mark out is asked first, and what is asked is on the button', () => {
  const { it, part } = map();
  it.show(facts());
  assert.equal(part('remove').hidden, true);
  it.show(facts({ chosen: 'mill', own: true }));
  assert.deepEqual([part('remove').hidden, part('remove').textContent], [false, 'Take it out']);
  it.show(facts({ chosen: 'mill', own: true, asks: true, said: "Take out 'x'?" }));
  assert.equal(part('remove').textContent, 'Yes, take it out');
});

test('it is said once that it opens and closes', () => {
  const { it, opened } = map();
  it.show(facts());
  it.show(facts());
  it.show(null);
  it.show(null);
  assert.deepEqual(opened, [true, false]);
});
