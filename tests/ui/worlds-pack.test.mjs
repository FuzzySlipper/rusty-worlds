import assert from 'node:assert/strict';
import test from 'node:test';
import { mountPack } from '../../local/ui/worlds-pack.js';
import { createDom, makeEvent } from './controls-dom.mjs';

/** As much of a browser's page as the pack touches. */
class Part {
  hidden = false; textContent = ''; title = ''; children = []; parentElement = null; listeners = {}; attributes = {}; style = {}; captured = null;
  constructor(document) {
    this.ownerDocument = document;
    const names = new Set();
    this.classList = { add: (...xs) => { for (const x of xs) if (x) names.add(x); }, contains: (name) => names.has(name), remove: (...xs) => { for (const x of xs) names.delete(x); }, toggle: (name, on) => (on === undefined ? (names.has(name) ? (names.delete(name), false) : (names.add(name), true)) : (on ? names.add(name) : names.delete(name), Boolean(on))) };
    Object.defineProperty(this, 'className', { set: (text) => { names.clear(); for (const name of text.split(' ')) names.add(name); }, get: () => [...names].join(' ') });
  }
  append(...parts) { for (const part of parts) { part.parentElement = this; this.children.push(part); } }
  remove() { this.parentElement.children = this.parentElement.children.filter((one) => one !== this); this.parentElement = null; }
  setAttribute(name, value) { this.attributes[name] = value; }
  removeAttribute(name) { delete this.attributes[name]; }
  addEventListener(name, act) { (this.listeners[name] ??= []).push(act); }
  setPointerCapture(id) { this.captured = id; }
  hasPointerCapture(id) { return this.captured === id; }
  releasePointerCapture() { this.captured = null; }
  send(name, more = {}) {
    const event = { target: this, stopped: false, preventDefault() { this.stopped = true; }, ...more };
    for (let one = this; one; one = one.parentElement) for (const act of one.listeners[name] ?? []) act(event);
    return event;
  }
  find(name) { return [...(this.classList.contains(name) ? [this] : []), ...this.children.flatMap((child) => child.find(name))]; }
}

function page(options = {}) {
  const window = { listeners: {}, now: 1000, addEventListener: (name, act) => { window.listeners[name] = act; }, removeEventListener: (name) => { delete window.listeners[name]; }, setTimeout: () => 1, clearTimeout: () => {}, performance: { now: () => window.now } };
  let under = null;
  const document = { defaultView: window, listeners: {}, addEventListener: (name, act) => { (document.listeners[name] ??= []).push(act); }, removeEventListener: (name, act) => { document.listeners[name] = (document.listeners[name] ?? []).filter((one) => one !== act); }, documentElement: { addEventListener: () => {}, removeEventListener: () => {} }, createElement: () => new Part(document), elementFromPoint: () => under };
  const root = new Part(document), asked = [], had = [], opened = [], presses = [];
  const pack = mountPack(root, { ask: (request) => (request.act === 'have' ? had : asked).push(request), opened: (open) => opened.push(open), ...options });
  const places = (side) => pack.element.find('side')[side].find('place');
  return {
    window, pack, asked, had, opened, places,
    // Which press it was is told apart by a test of its own.
    take: () => asked.splice(0).map(({ press, ...one }) => { if (press !== undefined) presses.push(press); return one; }), presses,
    down: (part, more) => part.send('pointerdown', { pointerId: 1, button: 0, buttons: 1, clientX: 100, clientY: 100, ...more }),
    move: (part, x, more = {}, over = null) => { under = over; return part.send('pointermove', { pointerId: 1, buttons: 1, clientX: x, clientY: 100, ...more }); },
    up: (part, over = null) => { under = over; return part.send('pointerup', { pointerId: 1, button: 0, buttons: 0, clientX: 0, clientY: 0, timeStamp: window.now }); },
  };
}

const thing = (key, count = 1, about = '') => ({ key, text: key, picture: '', count, about });
const own = (...places) => ({ title: 'Your pack', holds: '', columns: 3, hasPlaces: true, sort: '', places, marks: [], whyNot: [] });
const list = (...places) => ({ title: 'Chest', holds: '', columns: 1, hasPlaces: false, sort: '', places, marks: [], whyNot: [] });
let revision = 0;
/** Everything as it is sent when something on the two sides has changed. */
const facts = ({ open = list(thing('apple', 6), thing('coin', 8)), own: mine = own(thing('bread', 2), null, null), ...more } = {}) => ({
  revision: ++revision, sides: { open, own: mine }, onOwn: false, chosen: 0, many: 6, carried: null,
  uses: [{ verb: 'take', words: 'Take 6', whyNot: '', minded: false }], doing: 0, said: '', keys: '', ...more,
});

test('a click names the thing, and so does one on a free place', () => {
  const { pack, places, down, up, take } = page();
  pack.show(facts());
  const coin = places(0)[1];
  assert.equal(down(coin).stopped, true);
  up(coin);
  down(places(1)[2]);
  up(places(1)[2]);
  assert.deepEqual(take(), [{ act: 'choose', own: false, place: 1, key: 'coin' }, { act: 'choose', own: true, place: 2, key: null }]);
});

test('it is a drag only after a little way, and ends where the button comes up', () => {
  const { pack, places, down, move, up, take } = page();
  pack.show(facts());
  const apple = places(0)[0];
  down(apple);
  move(apple, 104);
  up(apple);
  assert.deepEqual(take().map((one) => one.act), ['choose']);
  down(apple);
  move(apple, 110);
  move(apple, 200);
  assert.deepEqual(take(), [{ act: 'pick', own: false, place: 0, key: 'apple' }]);
  // The game answers, and everything is drawn anew under their hand.
  pack.show(facts({ carried: { own: false, key: 'apple', words: 'Apples' }, own: { ...own(thing('bread', 2), null, null), whyNot: ['Something else lies there.', '', ''] } }));
  assert.equal(places(0)[0], apple);
  assert.equal(pack.element.find('held')[0].textContent, 'Apples 6');
  assert.deepEqual(places(1).map((one) => [one.classList.contains('takes'), one.classList.contains('cannot'), one.title]), [[false, true, 'Something else lies there.'], [true, false, ''], [true, false, '']]);
  up(apple, places(1)[1].children[0]);
  assert.deepEqual(take(), [{ act: 'put', own: true, place: 1, key: null, carries: 'apple', dragged: true }]);
  assert.equal(pack.element.find('in-hand')[0].hidden, true);
});

test('a drag that comes to nothing lets go of the thing', () => {
  for (const end of ['beside', 'window', 'taken', 'unheard']) {
    const { window, pack, places, down, move, up, take } = page();
    pack.show(facts());
    const apple = places(0)[0];
    down(apple);
    move(apple, 200);
    take();
    if (end === 'beside') up(apple, pack.element);
    else if (end === 'window') window.listeners.blur();
    else if (end === 'taken') apple.send('lostpointercapture', { pointerId: 1 });
    else move(apple, 210, { buttons: 0 });
    assert.deepEqual(take(), [{ act: 'let-go' }], end);
    up(apple, places(1)[1]);
    assert.deepEqual(take(), [], end);
  }
});

test('nothing goes on when the page closes in the middle of a drag', () => {
  const { pack, places, down, move, up, take, opened } = page();
  pack.show(facts());
  const apple = places(0)[0];
  down(apple);
  move(apple, 200);
  take();
  pack.show(null);
  up(apple, places(1)[1]);
  assert.deepEqual(take(), []);
  pack.show(null);
  assert.deepEqual([opened, pack.element.hidden], [[true, false], true]);
});

test('what was picked up with the keys is put down with a click, also into a list with nothing in it', () => {
  const { pack, places, down, up, take } = page();
  const carried = { own: true, key: 'bread', words: 'Bread' };
  pack.show(facts({ open: list(), carried }));
  const side = pack.element.find('side')[0];
  down(side);
  up(side);
  assert.deepEqual(take(), [{ act: 'put', own: false, place: -1, key: null, carries: 'bread' }]);
  down(places(1)[1]);
  up(places(1)[1]);
  assert.equal(take()[0].act, 'put');
  // With nothing in the hand a press beside the lines is nothing.
  pack.show(facts());
  down(side);
  up(side);
  assert.deepEqual(take(), []);
});

test('the other button takes half, and a second click does what is offered', () => {
  const { window, pack, places, down, up, take, presses } = page();
  pack.show(facts());
  down(places(0)[0], { button: 2, buttons: 2 });
  assert.deepEqual(take(), [{ act: 'pick', own: false, place: 0, key: 'apple', half: true }]);
  const click = (place) => {
    down(places(0)[place]);
    up(places(0)[place]);
    window.now += 100;
  };
  // One on each of two things is no second one, and neither is one a good while later.
  click(1);
  click(0);
  window.now += 1000;
  click(0);
  assert.deepEqual(take().map((one) => one.act), ['choose', 'choose', 'choose']);
  click(0);
  assert.deepEqual(take(), [{ act: 'use', own: false, place: 0, key: 'apple', verb: 'take', words: 'Take 6', carries: null, held: false }]);
  // Clicked twice, those are two presses, and only one that arrives twice is the same.
  click(0);
  window.now += 1000;
  click(0);
  click(0);
  take();
  assert.equal(new Set(presses).size, presses.length);
  assert.ok(presses.length >= 2);
});

test('what is worn has places of its own, which are dragged to and from', () => {
  const { window, pack, down, move, up, take } = page();
  const worn = (holds = null, whyNot = []) => ({ places: [{ id: 'body', name: 'Body', column: 0, row: 0, holds }, { id: 'hand', name: 'Hand', column: 1, row: 2, holds: null }], lines: ['Armour 12'], whyNot });
  const at = () => pack.element.find('gear')[0].find('place');
  pack.show(facts());
  assert.equal(pack.element.find('gear')[0].hidden, true);
  const mine = own(thing('coat', 0), null, null);
  const send = (more, its) => pack.show({ ...facts({ onOwn: true, open: null, own: mine, ...more }), sides: { open: null, own: mine, worn: its } });
  send({}, worn());
  assert.equal(pack.element.find('gear')[0].hidden, false);
  assert.deepEqual(at().map((one) => [one.find('name')[0].textContent, one.style.gridColumn, one.style.gridRow]), [['Body', '1', '1'], ['Hand', '2', '3']]);
  assert.deepEqual(pack.element.find('line').map((one) => one.textContent), ['Armour 12']);
  const coat = pack.element.find('own')[0].find('place')[0];
  down(coat);
  move(coat, 200);
  take();
  send({ carried: { own: true, key: 'coat', words: 'Coat' } }, worn(null, ['', "That doesn't go there."]));
  assert.deepEqual(at().map((one) => [one.classList.contains('takes'), one.classList.contains('cannot')]), [[true, false], [false, true]]);
  move(coat, 210, {}, at()[1]);
  assert.equal(pack.element.find('in-hand')[0].find('why')[0].textContent, "That doesn't go there.");
  up(coat, at()[0]);
  assert.deepEqual(take(), [{ act: 'put', own: true, place: -1, worn: 'body', key: null, carries: 'coat', dragged: true }]);
  // Now it is worn. A click chooses it, a second one takes it off, and only one place is chosen.
  const uses = [{ verb: 'take-off', words: 'Take off', whyNot: '', minded: false }];
  const click = () => {
    down(at()[0]);
    up(at()[0]);
    window.now += 100;
  };
  send({ chosen: 0, uses }, worn(thing('coat', 0)));
  click();
  assert.deepEqual(take(), [{ act: 'choose', own: true, place: -1, worn: 'body', key: 'coat' }]);
  send({ chosen: -1, chosenWorn: 0, uses }, worn(thing('coat', 0)));
  assert.deepEqual([...pack.element.find('own'), ...pack.element.find('gear')].map((one) => one.find('chosen').length), [0, 2]);
  click();
  assert.deepEqual(take(), [{ act: 'use', own: true, place: -1, worn: 'body', key: 'coat', verb: 'take-off', words: 'Take off', carries: null, held: false }]);
  // From there into the pack.
  down(at()[0]);
  move(at()[0], 200);
  up(at()[0], pack.element.find('own')[0].find('place')[2]);
  assert.deepEqual(take(), [{ act: 'pick', own: true, place: -1, worn: 'body', key: 'coat' }, { act: 'put', own: true, place: 2, key: null, carries: 'coat', dragged: true }]);
  // And into one that is a list with nothing in it.
  pack.show({ ...facts({ onOwn: true, chosen: -1, chosenWorn: 0 }), sides: { open: null, own: { ...list(), title: 'Your pack' }, worn: worn(thing('coat', 0)) } });
  down(at()[0]);
  move(at()[0], 200);
  up(at()[0], pack.element.find('own')[0].find('places')[0]);
  assert.deepEqual(take()[1], { act: 'put', own: true, place: -1, key: null, carries: 'coat', dragged: true });
});

test('one kind of things is looked for, and the rest fades where it lies', () => {
  const { pack, places, take } = page();
  pack.show(facts());
  assert.equal(pack.element.find('filters')[0].hidden, true);
  const mine = own({ ...thing('bread', 2), faded: true }, thing('torch', 3), null);
  pack.show(facts({ filters: ['Food', 'Lights'], filter: 1, own: mine }));
  const filters = pack.element.find('filter');
  assert.deepEqual(filters.map((one) => [one.textContent, one.classList.contains('on')]), [['Everything', false], ['Food', false], ['Lights', true]]);
  assert.deepEqual(places(1).map((one) => one.classList.contains('faded')), [true, false, false]);
  filters[1].send('click');
  filters[0].send('click');
  assert.deepEqual(take(), [{ act: 'filter', filter: 0 }, { act: 'filter', filter: -1 }]);
  pack.show(facts({ filters: [], filter: -1 }));
  assert.deepEqual([pack.element.find('filters')[0].hidden, places(1)[0].classList.contains('faded')], [true, false]);
});

test('a bar says how full a side is, for a game that gives the numbers', () => {
  const { pack } = page();
  const bar = (load) => {
    pack.show(facts({ own: { ...own(), holds: 'weighs 6', load } }));
    const its = pack.element.find('own')[0].find('load')[0];
    return [its.hidden, its.find('full')[0].style.width, its.classList.contains('over')];
  };
  assert.deepEqual(bar(undefined), [true, undefined, false]);
  assert.deepEqual(bar({ has: 6, most: 24 }), [false, '25%', false]);
  assert.deepEqual(bar({ has: 30, most: 24 }), [false, '100%', true]);
  assert.deepEqual(bar({ has: 0, most: 0 }), [false, '0%', false]);
  assert.equal(bar(null)[0], true);
});

test('in the menu of a game it covers nothing, and what is dragged lies above everything', () => {
  const { pack, places, down, move, up, take } = page({ inside: true });
  assert.deepEqual([pack.element.attributes['data-rusty-ui-interactive'], pack.element.attributes.role, pack.element.style.position], [undefined, 'group', undefined]);
  assert.equal(pack.element.find('close')[0].hidden, true);
  pack.open();
  pack.close();
  assert.deepEqual(take(), [{ act: 'open' }, { act: 'close' }]);
  const layer = pack.element.find('in-hand-layer')[0], calls = [];
  layer.showPopover = () => calls.push('up');
  layer.hidePopover = () => calls.push('down');
  assert.equal(layer.attributes.popover, 'manual');
  pack.show(facts());
  const apple = places(0)[0];
  // A click raises nothing.
  down(apple);
  up(apple);
  down(apple);
  move(apple, 150);
  move(apple, 200);
  assert.deepEqual(calls, ['up']);
  up(apple, places(1)[1]);
  assert.deepEqual(calls, ['up', 'down']);
  down(apple);
  move(apple, 200);
  pack.show(null);
  assert.deepEqual(calls, ['up', 'down', 'up', 'down']);
  // As a window of its own it is as it was.
  const window = page().pack.element;
  assert.deepEqual([window.attributes['data-rusty-ui-interactive'], window.attributes.role, window.style.position, window.find('in-hand-layer').length, window.find('close')[0].hidden], ['', 'dialog', 'fixed', 0, false]);
});

test('what somebody would mind has to be held', () => {
  const { window, pack, take } = page();
  pack.show(facts({ uses: [{ verb: 'take', words: "Take 6 (the neighbour's)", whyNot: '', minded: true }] }));
  const button = pack.element.find('use')[0];
  button.send('pointerdown', { pointerId: 1, button: 0 });
  window.now += 100;
  button.send('click');
  button.send('pointerdown', { pointerId: 1, button: 0 });
  window.now += 400;
  button.send('click');
  assert.deepEqual(take().map((one) => one.held), [false, true]);
});

test('a button that says something else by the time it comes up does nothing', () => {
  const minded = (more = {}) => facts({ uses: [{ verb: 'take', words: "Take 6 (the neighbour's)", whyNot: '', minded: true }], ...more });
  for (const other of [{ chosen: 1 }, { uses: [{ verb: 'take', words: "Take 5 (the neighbour's)", whyNot: '', minded: true }] }, { carried: { own: false, key: 'coin', words: 'Coins' } }]) {
    const { window, pack, take } = page();
    pack.show(minded());
    const button = pack.element.find('use')[0];
    button.send('pointerdown', { pointerId: 1, button: 0 });
    window.now += 400;
    pack.show(minded(other));
    button.send('click');
    assert.deepEqual(take(), []);
    // Nor when it says the same again after a moment.
    button.send('pointerdown', { pointerId: 1, button: 0 });
    pack.show(minded());
    pack.show(minded(other));
    window.now += 400;
    button.send('click');
    assert.deepEqual(take(), []);
    // The next press counts again, and so does one during which something else has changed.
    button.send('pointerdown', { pointerId: 1, button: 0 });
    pack.show(minded({ ...other, said: 'Something' }));
    window.now += 400;
    button.send('click');
    assert.deepEqual(take().map((one) => one.held), [true]);
  }
});

test('what lies there is sent once, and a page that lacks it asks', () => {
  const { pack, places, had, take, opened } = page();
  const all = facts();
  pack.show(all);
  assert.deepEqual(had, [{ act: 'have', revision: all.revision }]);
  pack.show({ ...all, sides: null, chosen: 1 });
  assert.deepEqual([places(0).map((one) => one.classList.contains('chosen')), places(0)[1].find('text')[0].textContent, had.length], [[false, true], 'coin', 1]);
  // Something else lies there now, and that was told to somebody else.
  pack.show({ ...all, sides: null, revision: all.revision + 1 });
  assert.deepEqual(take(), [{ act: 'want' }]);
  // One that is loaded again knows nothing of it, and shows nothing until it does.
  pack.show(null);
  pack.show({ ...all, sides: null });
  assert.deepEqual([take(), pack.element.hidden, opened], [[{ act: 'want' }], true, [true, false]]);
  pack.show(all);
  assert.deepEqual([pack.element.hidden, opened], [false, [true, false, true]]);
});

test('elements stay the same ones, so a press that has begun counts', () => {
  const { pack, places } = page();
  pack.show(facts());
  const [before, use] = [places(1), pack.element.find('use')[0]];
  pack.show(facts({ own: own(null, thing('bread', 2), null, null, null, null), chosen: 1, uses: [] }));
  assert.deepEqual(places(1).slice(0, 3), before);
  assert.deepEqual([places(1).length, use.hidden, places(0)[1].classList.contains('chosen'), places(0)[0].classList.contains('chosen')], [6, true, true, false]);
  pack.show(facts({ open: null }));
  assert.equal(pack.element.find('side')[0].hidden, true);
  assert.equal(pack.element.find('use')[0], use);
});

test('a place has its number whatever lies there, and says why something in the hand has no place in it', () => {
  const { pack, places, down, move } = page();
  const mine = (whyNot = []) => ({ ...own(thing('bread', 2, 'weighs 2'), null, thing('ring')), sort: 'Sort from 2 on', marks: ['1', '2 rest', ''], whyNot });
  pack.show(facts({ own: mine() }));
  const said = (name) => places(1).map((place) => place.find(name)[0].textContent);
  assert.deepEqual(said('mark'), ['1', '2 rest', '']);
  assert.deepEqual(pack.element.find('sort').map((one) => one.textContent), ['Sort', 'Sort from 2 on']);
  assert.deepEqual(said('about'), ['weighs 2', '', '']);
  // With the keys they stand on the place, and it says so there.
  const against = ['Something else lies there.', '', 'Something else lies there.'];
  const carried = { own: false, key: 'apple', words: 'Apples' };
  pack.show(facts({ own: mine(against), carried, onOwn: true, chosen: 0 }));
  assert.deepEqual(said('about'), ['Something else lies there.', '', '']);
  // With the pointer it stands beside what they drag.
  const apple = places(0)[0];
  pack.show(facts({ own: mine() }));
  down(apple);
  move(apple, 200);
  pack.show(facts({ own: mine(against), carried }));
  const beside = () => pack.element.find('in-hand')[0].find('why')[0].textContent;
  assert.equal(beside(), '');
  move(apple, 210, {}, places(1)[2]);
  assert.equal(beside(), 'Something else lies there.');
  move(apple, 220, {}, places(1)[1]);
  assert.equal(beside(), '');
});

test('back() steps back once when open and returns false when closed', () => {
  const { pack, take } = page();
  assert.equal(pack.back(), false);
  pack.show(facts());
  assert.equal(pack.back(), true);
  assert.deepEqual(take(), [{ act: 'back' }]);
  pack.show(null);
  assert.equal(pack.back(), false);
});

test('compactGrid and showMarks: false enable unnumbered square sockets with rich auto-tooltips', () => {
  const { document, body: root } = createDom({ innerWidth: 1024, innerHeight: 768 });
  const pack = mountPack(root, { ask: () => {}, compactGrid: true, showMarks: false });
  assert.equal(pack.element.classList.contains('is-compact-grid'), true);
  assert.equal(pack.element.classList.contains('no-marks'), true);

  const mine = {
    ...own(
      { ...thing('bread', 3, 'Warm rye loaf'), rarity: 'common' },
      { ...thing('dagger', 1, 'Sharp steel'), tooltip: 'Custom tooltip text', rarity: 'rare' },
      null,
    ),
    columns: 4,
    marks: ['1', '2', '3'],
  };
  pack.show(facts({ own: mine }));

  const ownSide = pack.element.querySelectorAll('.side')[1];
  const ownPlacesEl = ownSide.querySelector('.places');
  assert.equal(ownPlacesEl.style.gridTemplateColumns, 'repeat(4, var(--worlds-pack-slot-size, 54px))');

  const cells = ownSide.querySelectorAll('.place');
  // Marks are blank & hidden when showMarks is false.
  for (const cell of cells) {
    const mark = cell.querySelector('.mark');
    assert.equal(mark.textContent, '');
    assert.equal(mark.hidden, true);
  }

  // Occupied cells auto-build rich data-tooltip when tooltip is omitted, and preserve explicit tooltip.
  assert.equal(cells[0].getAttribute('data-tooltip'), 'bread ×3\nWarm rye loaf');
  assert.equal(cells[1].getAttribute('data-tooltip'), 'Custom tooltip text');
  assert.equal(cells[2].getAttribute('data-tooltip'), null);

  // Built-in mountTooltips renders a live tooltip on pointerover and cleans up on dispose().
  cells[0].box = { left: 100, top: 100, width: 54, height: 54, right: 154, bottom: 154 };
  document._dispatch(cells[0], makeEvent('pointerover', { bubbles: true }));
  const tip = pack.element.querySelector('.worlds-tooltip');
  assert.ok(tip);
  assert.equal(tip.hidden, false);
  assert.equal(tip.textContent, 'bread ×3\nWarm rye loaf');

  pack.dispose();
  assert.equal(tip.parentElement, null);
});
