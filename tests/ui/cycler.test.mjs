import assert from 'node:assert/strict';
import test from 'node:test';
import { createCycler } from '../../local/ui/cycler.js';
import { createDom, makeEvent } from './controls-dom.mjs';

test('cycler steps forward/backward with wrap-around, skips unavailable options, and uses data-tooltip for restrictions', () => {
  const { document } = createDom();
  const changed = [];
  const cycler = createCycler(
    'Career',
    [
      { id: 'mage', label: 'Mage' },
      { id: 'knight', label: 'Knight', available: false, restriction: 'Requires heavy armour training' },
      { id: 'scout', label: 'Scout', restriction: 'Starts with a compass' },
    ],
    'mage',
    (id) => changed.push(id),
    { document },
  );

  assert.equal(cycler.element.className, 'worlds-cycler');
  assert.equal(cycler.element.getAttribute('role'), 'group');
  assert.equal(cycler.element.getAttribute('aria-label'), 'Career');
  assert.equal(cycler.element.getAttribute('data-cycler'), 'Career');
  assert.equal(cycler.value(), 'mage');
  assert.equal(cycler.output.textContent, 'Mage');
  assert.equal(cycler.output.getAttribute('data-tooltip'), null);
  assert.equal(cycler.output.title, '', 'Never writes native title attribute.');

  // Next skips unavailable Knight and lands on Scout with data-tooltip.
  cycler.next.click();
  assert.equal(cycler.value(), 'scout');
  assert.equal(cycler.output.textContent, 'Scout');
  assert.equal(cycler.output.getAttribute('data-tooltip'), 'Starts with a compass');
  assert.equal(cycler.output.title, '');
  assert.deepEqual(changed, ['scout']);

  // Next wraps back to Mage and clears data-tooltip.
  cycler.next.click();
  assert.equal(cycler.value(), 'mage');
  assert.equal(cycler.output.getAttribute('data-tooltip'), null);
  assert.deepEqual(changed, ['scout', 'mage']);

  // Previous wraps backwards past unavailable Knight to Scout.
  cycler.previous.click();
  assert.equal(cycler.value(), 'scout');
  assert.deepEqual(changed, ['scout', 'mage', 'scout']);

  // Programmatic set() updates state & restriction tooltip without invoking onChange.
  cycler.set('knight');
  assert.equal(cycler.value(), 'knight');
  assert.equal(cycler.output.getAttribute('data-tooltip'), 'Requires heavy armour training');
  assert.deepEqual(changed, ['scout', 'mage', 'scout']);

  // Unknown id in set() is ignored.
  cycler.set('missing');
  assert.equal(cycler.value(), 'knight');

  cycler.dispose();
});

test('cycler locks buttons on zero or single available choice, but allows stepping off an unavailable current option', () => {
  const { document } = createDom();

  // Zero available options: buttons must be disabled and step() must do nothing.
  const noneAvailable = createCycler(
    'Realm',
    [
      { id: 'a', label: 'A', available: false, restriction: 'Locked' },
      { id: 'b', label: 'B', available: false, restriction: 'Locked' },
    ],
    'a',
    () => { assert.fail('onChange must not run when nothing is available'); },
    { document },
  );
  assert.equal(noneAvailable.previous.disabled, true);
  assert.equal(noneAvailable.next.disabled, true);
  assert.equal(noneAvailable.step(1), false);
  assert.equal(noneAvailable.value(), 'a');

  // Empty options list.
  const empty = createCycler('Empty', [], '', () => {}, { document });
  assert.equal(empty.previous.disabled, true);
  assert.equal(empty.next.disabled, true);
  assert.equal(empty.value(), '');

  // Single available option, currently selected -> disabled.
  const single = createCycler(
    'Mode',
    [
      { id: 'only', label: 'Only' },
      { id: 'off', label: 'Off', available: false },
    ],
    'only',
    () => {},
    { document },
  );
  assert.equal(single.previous.disabled, true);
  assert.equal(single.next.disabled, true);

  // Single available option, currently on unavailable -> enabled so player can step onto the valid one, then locks.
  const changed = [];
  const offCurrent = createCycler(
    'Mode',
    [
      { id: 'off', label: 'Off', available: false, restriction: 'Not allowed' },
      { id: 'valid', label: 'Valid' },
    ],
    'off',
    (id) => changed.push(id),
    { document },
  );
  assert.equal(offCurrent.previous.disabled, false);
  assert.equal(offCurrent.next.disabled, false);
  offCurrent.next.click();
  assert.equal(offCurrent.value(), 'valid');
  assert.deepEqual(changed, ['valid']);
  assert.equal(offCurrent.previous.disabled, true);
  assert.equal(offCurrent.next.disabled, true);
});

test('cycler honors closed-picker typing rule, custom classes/labels, and dispose', () => {
  const { document } = createDom();
  const changed = [];
  const cycler = createCycler(
    'World width',
    [
      { id: 'small', label: '4 km' },
      { id: 'medium', label: '8 km' },
      { id: 'large', label: '16 km' },
    ],
    'small',
    (id) => changed.push(id),
    {
      document,
      classes: { root: 'game-cycler', step: 'game-step', value: 'game-val' },
      labels: { previous: 'Smaller', next: 'Larger', previousGlyph: '<', nextGlyph: '>' },
    },
  );

  assert.equal(cycler.element.className, 'game-cycler');
  assert.equal(cycler.previous.className, 'game-step');
  assert.equal(cycler.output.className, 'game-val');
  assert.equal(cycler.previous.getAttribute('aria-label'), 'Smaller');
  assert.equal(cycler.next.getAttribute('aria-label'), 'Larger');
  assert.equal(cycler.previous.textContent, '<');
  assert.equal(cycler.next.textContent, '>');

  // Typing keys while focused never changes the selection.
  cycler.next.focus();
  for (const key of ['l', 'm', '8', 'Home', 'End', 'ArrowRight']) {
    cycler.next.dispatchEvent(makeEvent('keydown', { bubbles: true, key, code: key.length === 1 ? `Key${key.toUpperCase()}` : key }));
  }
  assert.equal(cycler.value(), 'small');
  assert.deepEqual(changed, []);

  // Synthetic/controller button click (detail: 0) steps cleanly.
  cycler.next.click({ detail: 0 });
  assert.equal(cycler.value(), 'medium');
  assert.deepEqual(changed, ['medium']);

  // After dispose, clicks no longer step.
  cycler.dispose();
  cycler.next.click();
  cycler.previous.click();
  assert.equal(cycler.value(), 'medium');
  assert.deepEqual(changed, ['medium']);
});
