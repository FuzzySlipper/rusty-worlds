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
    number: { title: 'Take grain', unit: 'how many', least: 1, most: 20, value: 10, whole: true, minded: false, typed: null, verb: 'Take', types: true, ...more },
  });

  commands.show(numFacts());
  assert.deepEqual(typingChanges, [true]);
  const input = commands.element.find('amount-input')[0];
  const ok = commands.element.find('ok')[0];
  const okText = ok.find('text')[0];
  const okNote = ok.find('note')[0];
  assert.equal(input.value, '10');
  assert.equal(okText.textContent, 'Take 10');
  assert.equal(okNote.hidden, true);
  assert.equal(input.focused, true);

  // Plus/minus buttons step; Escape steps back to amounts.
  commands.element.find('plus')[0].send('click');
  commands.element.find('minus')[0].send('click');
  assert.deepEqual(asked.splice(0), [{ act: 'number-step', step: 1 }, { act: 'number-step', step: -1 }]);

  // Typing 7, clearing the field, and pressing Enter never falls back to 7 and keeps the field blank.
  input.value = '7';
  input.send('input');
  commands.show(numFacts({ value: 7, typed: '7' }));
  input.value = '';
  input.send('input');
  commands.show(numFacts({ value: null, typed: '' }));
  assert.equal(input.value, '');
  input.send('keydown', { key: 'Enter', repeat: false });
  assert.deepEqual(asked.splice(0), [
    { act: 'number-set', value: 7, typed: '7' },
    { act: 'number-set', value: null, typed: '' },
    { act: 'number-confirm', value: null, typed: '', held: false },
  ]);

  // Typing out-of-range 0 or 25 sends the exact unclamped value and keeps the displayed text untouched.
  input.value = '0';
  input.send('input');
  commands.show(numFacts({ value: 0, typed: '0' }));
  assert.equal(input.value, '0');
  input.send('keydown', { key: 'Enter', repeat: false });
  assert.deepEqual(asked.splice(0), [
    { act: 'number-set', value: 0, typed: '0' },
    { act: 'number-confirm', value: 0, typed: '0', held: false },
  ]);

  input.value = '25';
  input.send('input');
  commands.show(numFacts({ value: 25, typed: '25' }));
  assert.equal(input.value, '25');
  commands.element.find('ok')[0].send('pointerdown', { button: 0, pointerId: 1 });
  assert.deepEqual(asked.splice(0), [
    { act: 'number-set', value: 25, typed: '25' },
    { act: 'number-confirm', value: 25, typed: '25', held: false },
  ]);

  // Valid typed amount confirms the exact displayed quantity.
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

test('minded Number… OK captures pointer, cancels on early outside release/cancel/lost capture, and fires once on sustained hold', () => {
  const around = page(), asked = [];
  let now = 1000, nextId = 1;
  const timers = new Map();
  around.window.performance = { now: () => now };
  around.window.setTimeout = (fn, ms) => { const id = nextId++; timers.set(id, { fn, at: now + ms }); return id; };
  around.window.clearTimeout = (id) => timers.delete(id);
  const advance = (ms) => {
    now += ms;
    for (const [id, t] of [...timers]) if (t.at <= now) { timers.delete(id); t.fn(); }
  };

  const commands = mountCommands(around.root, { ask: (req) => asked.push(req) });
  const mindedNum = (more = {}) => facts({
    title: 'Take apple',
    hasBack: true,
    number: { title: 'Take apple', unit: 'how many', least: 1, most: 10, value: 5, whole: true, minded: true, typed: null, verb: 'Take', types: true, ...more },
  });

  commands.show(mindedNum());
  const picker = commands.element.find('amount-picker')[0];
  const ok = commands.element.find('ok')[0];
  const input = commands.element.find('amount-input')[0];
  assert.equal(ok.find('text')[0].textContent, 'Take 5');
  assert.equal(ok.find('note')[0].textContent, '! Hold');
  assert.equal(ok.find('note')[0].hidden, false);
  input.value = '3';
  input.send('input');
  assert.equal(ok.find('text')[0].textContent, 'Take 3');
  assert.equal(ok.find('note')[0].textContent, '! Hold');
  input.value = '5';
  input.send('input');
  asked.splice(0);
  ok.box = { left: 460, top: 520, width: 60, height: 28 };

  // 1. Press minded OK -> captures pointer; drag onto adjacent picker background & release before 350 ms -> NEVER sends held: true!
  ok.send('pointerdown', { button: 0, pointerId: 7, clientX: 490, clientY: 534 });
  assert.equal(ok.captured, 7);
  assert.ok(ok.classList.contains('holding'));
  advance(100);
  picker.send('pointerup', { button: 0, pointerId: 7, clientX: 420, clientY: 534 });
  assert.equal(ok.captured, null);
  assert.ok(!ok.classList.contains('holding'));
  advance(400);
  assert.deepEqual(asked.splice(0), []);

  // 2. Captured pointermove/pointerup outside OK rect before 350 ms cancels immediately and never fires held: true.
  ok.send('pointerdown', { button: 0, pointerId: 8, clientX: 490, clientY: 534 });
  assert.equal(ok.captured, 8);
  advance(100);
  ok.send('pointermove', { button: 0, pointerId: 8, clientX: 420, clientY: 534 });
  assert.equal(ok.captured, null);
  ok.send('pointerup', { button: 0, pointerId: 8, clientX: 420, clientY: 534 });
  advance(400);
  assert.deepEqual(asked.splice(0), []);

  // 3. pointercancel and lostpointercapture both cancel before threshold and never fire held: true.
  ok.send('pointerdown', { button: 0, pointerId: 9, clientX: 490, clientY: 534 });
  advance(100);
  ok.send('pointercancel', { pointerId: 9 });
  assert.equal(ok.captured, null);
  advance(400);
  assert.deepEqual(asked.splice(0), []);

  ok.send('pointerdown', { button: 0, pointerId: 10, clientX: 490, clientY: 534 });
  advance(100);
  ok.send('lostpointercapture', { pointerId: 10 });
  assert.ok(!ok.classList.contains('holding'));
  advance(400);
  assert.deepEqual(asked.splice(0), []);

  // 4. Short click released inside OK (< 350 ms) sends held: false only (never held: true).
  ok.send('pointerdown', { button: 0, pointerId: 11, clientX: 490, clientY: 534 });
  advance(100);
  ok.send('pointerup', { button: 0, pointerId: 11, clientX: 490, clientY: 534 });
  advance(400);
  assert.deepEqual(asked.splice(0), [{ act: 'number-confirm', value: 5, typed: '5', held: false }]);

  // 5. Invalid typed value (0 or blank) refuses immediately without starting a hold.
  input.value = '0';
  input.send('input');
  asked.splice(0);
  ok.send('pointerdown', { button: 0, pointerId: 12, clientX: 490, clientY: 534 });
  assert.equal(ok.captured, null);
  assert.deepEqual(asked.splice(0), [{ act: 'number-confirm', value: 0, typed: '0', held: false }]);

  // 6. Sustained press inside OK for >= 350 ms fires held: true ONCE, and subsequent pointerup does not fire again.
  input.value = '5';
  input.send('input');
  asked.splice(0);
  ok.send('pointerdown', { button: 0, pointerId: 13, clientX: 490, clientY: 534 });
  assert.equal(ok.captured, 13);
  advance(360);
  assert.deepEqual(asked.splice(0), [{ act: 'number-confirm', value: 5, typed: '5', held: true }]);
  assert.equal(ok.captured, null);
  ok.send('pointerup', { button: 0, pointerId: 13, clientX: 490, clientY: 534 });
  assert.deepEqual(asked.splice(0), []);

  commands.dispose();
});

test('neighbouring two-line radial labels separate automatically so places 1 and 2 never overlap at 960x540', () => {
  const around = page();
  around.window.innerWidth = 960;
  around.window.innerHeight = 540;
  const commands = mountCommands(around.root, { ask: () => {} });
  const ringEl = commands.element.find('ring')[0];
  ringEl.box = { left: 302, top: 92, width: 356, height: 356 };

  const neighbourFacts = facts({
    title: 'Neighbour',
    lines: [
      line('Talk to the neighbour', { label: '1', key: null }),
      line('Ask for the spare key', { label: '2', key: null }),
      null, null, null, null, null, null,
    ],
  });
  commands.show(neighbourFacts);
  const placeLines = commands.element.find('line');
  // Simulate 2-line wide labels that would overlap on a tight 356px circle (142x74 each).
  placeLines[0].box = { left: 0, top: 0, width: 142, height: 74 };
  placeLines[1].box = { left: 0, top: 0, width: 142, height: 74 };
  commands.show(neighbourFacts);

  const pos = (el) => {
    const leftPct = parseFloat(el.style.left);
    const topPct = parseFloat(el.style.top);
    const cx = ringEl.box.left + (leftPct / 100) * ringEl.box.width;
    const cy = ringEl.box.top + (topPct / 100) * ringEl.box.height;
    return { cx, cy, left: cx - el.box.width / 2, right: cx + el.box.width / 2, top: cy - el.box.height / 2, bottom: cy + el.box.height / 2 };
  };
  const a = pos(placeLines[0]), b = pos(placeLines[1]);
  const clearsX = b.left >= a.right + 5.9 || a.left >= b.right + 5.9;
  const clearsY = b.top >= a.bottom + 5.9 || a.top >= b.bottom + 5.9;
  assert.ok(clearsX || clearsY, `Expected places 1 and 2 not to overlap, got a=${JSON.stringify(a)}, b=${JSON.stringify(b)}`);
  assert.ok(a.top >= 0 && b.right <= 960, `Expected labels within 960x540 viewport, got a=${JSON.stringify(a)}, b=${JSON.stringify(b)}`);
  commands.dispose();
});

test('releasing an opener key over the unlocked page sends let-go, and arrows / Digit1-8 navigate and choose slices', () => {
  const { document, commands, take } = ring();
  const key = (type, code, name) => document.listeners[type]({ code, key: name, repeat: false, defaultPrevented: false, target: null, preventDefault() {}, stopPropagation() {} });
  commands.show(facts({ openKeys: ['KeyQ'], pointed: 0 }));
  key('keyup', 'KeyE', 'e');
  assert.deepEqual(take(), []);
  key('keyup', 'KeyQ', 'q');
  assert.deepEqual(take(), [{ act: 'let-go' }]);
  key('keydown', 'ArrowRight', 'ArrowRight');
  assert.deepEqual(take(), [{ act: 'point', line: 1, words: 'rest' }]);
  commands.show(facts({ openKeys: ['KeyQ'], pointed: 1 }));
  key('keydown', 'ArrowRight', 'ArrowRight');
  assert.deepEqual(take(), [{ act: 'point', line: 3, words: 'own' }]);
  commands.show(facts({ openKeys: ['KeyQ'], pointed: 3 }));
  key('keydown', 'ArrowLeft', 'ArrowLeft');
  assert.deepEqual(take(), [{ act: 'point', line: 1, words: 'rest' }]);
  key('keydown', 'Digit1', '1');
  assert.deepEqual(take(), [{ act: 'choose', line: 0, words: 'pack' }]);
  commands.dispose();
});

test('radial renders ornament hooks, rotates ring-pointer on pointed slice, and nudges SVG wedges on open / count change', () => {
  const rafQueue = [];
  let nextRaf = 1;
  const around = page();
  around.window.requestAnimationFrame = (fn) => {
    const id = nextRaf++;
    rafQueue.push({ id, fn });
    return id;
  };
  around.window.cancelAnimationFrame = (id) => {
    const idx = rafQueue.findIndex((item) => item.id === id);
    if (idx >= 0) rafQueue.splice(idx, 1);
  };

  const commands = mountCommands(around.root, { ask: () => {}, useWedges: true });
  const ringEl = commands.element.find('ring')[0];
  const bezel = ringEl.find('ring-bezel')[0];
  const medallion = ringEl.find('ring-medallion')[0];
  const pointer = ringEl.find('ring-pointer')[0];
  const svg = ringEl.find('wedges')[0];

  assert.ok(bezel && medallion && pointer && svg);
  assert.equal(bezel.style.pointerEvents, 'none');
  assert.equal(medallion.style.pointerEvents, 'none');
  assert.equal(pointer.style.pointerEvents, 'none');
  assert.equal(pointer.hidden, true);

  // Closed -> open triggers Servo repaint nudge and settles on animation frame.
  commands.show(facts({ pointed: -1 }));
  assert.equal(pointer.hidden, true);
  assert.equal(svg.getAttribute('data-paint-rev'), '1');
  assert.equal(svg.getAttribute('viewBox'), '-100 -100 200 200');
  assert.equal(svg.style.opacity, '0.999');
  assert.equal(rafQueue.length, 1);

  rafQueue.shift().fn();
  assert.equal(svg.style.opacity, '1');
  assert.equal(svg.style.transform, '');

  // Pointing at slice 1 of 4 rotates pointer to 90deg; pointing at null slice hides it.
  commands.show(facts({ pointed: 1 }));
  assert.equal(pointer.hidden, false);
  assert.equal(pointer.style.transform, 'rotate(90.00deg)');
  // Same wedge count while already open does not spam extra repaint revs.
  assert.equal(svg.getAttribute('data-paint-rev'), '1');

  commands.show(facts({ pointed: 2 }));
  assert.equal(pointer.hidden, true);

  // Changing wedge count triggers another repaint rev.
  commands.show(facts({ lines: [line('a'), line('b')], pointed: 1 }));
  assert.equal(svg.getAttribute('data-paint-rev'), '2');
  assert.equal(pointer.hidden, false);
  assert.equal(pointer.style.transform, 'rotate(180.00deg)');

  commands.show(null);
  assert.equal(pointer.hidden, true);
  commands.dispose();
});
