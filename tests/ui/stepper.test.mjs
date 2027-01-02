import assert from 'node:assert/strict';
import test from 'node:test';
import { createStepper } from '../../local/ui/stepper.js';
import { createDom, makeEvent } from './controls-dom.mjs';

test('stepper bounds values via limit(), steps by mouse clicks, and fires bubbling input events', () => {
  const { document, body } = createDom();
  const stepper = createStepper('Drop quantity', { document });
  body.append(stepper.element);

  assert.equal(stepper.element.className, 'worlds-stepper');
  assert.equal(stepper.down.getAttribute('data-stepper'), 'down');
  assert.equal(stepper.up.getAttribute('data-stepper'), 'up');
  assert.equal(stepper.input.type, 'number');
  assert.equal(stepper.input.getAttribute('aria-label'), 'Drop quantity');

  const heard = [];
  body.addEventListener('input', () => heard.push(stepper.input.value));

  // Initial limit honors initial value.
  stepper.limit(1, 5, 3);
  assert.equal(stepper.value(), 3);
  assert.equal(stepper.down.disabled, false);
  assert.equal(stepper.up.disabled, false);
  assert.deepEqual(heard, ['3']);

  // Stepping up stops at maximum and disables up button.
  stepper.up.click();
  stepper.up.click();
  stepper.up.click();
  assert.equal(stepper.value(), 5);
  assert.equal(stepper.up.disabled, true);
  assert.equal(stepper.down.disabled, false);
  assert.deepEqual(heard, ['3', '4', '5']);

  // Subsequent limit keeps current value when still in range.
  stepper.limit(1, 10, 2);
  assert.equal(stepper.value(), 5);
  assert.equal(stepper.up.disabled, false);

  // Subsequent limit clamps / falls back to initial when out of range.
  stepper.limit(1, 3, 2);
  assert.equal(stepper.value(), 2);

  // Reversed bounds are normalized and equal bounds lock the control.
  stepper.limit(7, 4, 6);
  assert.equal(stepper.input.min, '4');
  assert.equal(stepper.input.max, '7');
  assert.equal(stepper.value(), 6);

  stepper.limit(3, 3);
  assert.equal(stepper.value(), 3);
  assert.equal(stepper.input.disabled, true);
  assert.equal(stepper.down.disabled, true);
  assert.equal(stepper.up.disabled, true);

  stepper.dispose();
});

test('stepper supports keyboard Left/Right, typed change clamping, controller clicks, custom options, and dispose', () => {
  const { document } = createDom();
  const stepper = createStepper('Rest hours', {
    document,
    classes: { root: 'game-stepper', step: 'game-stepper-btn' },
    labels: { fewer: 'Less rest', more: 'More rest', fewerGlyph: '-', moreGlyph: '+' },
  });

  assert.equal(stepper.element.className, 'game-stepper');
  assert.equal(stepper.down.className, 'game-stepper-btn');
  assert.equal(stepper.down.getAttribute('aria-label'), 'Less rest');
  assert.equal(stepper.up.getAttribute('aria-label'), 'More rest');
  assert.equal(stepper.down.textContent, '-');

  stepper.limit(0, 12, 4);

  // Keyboard ArrowLeft / ArrowRight step and prevent default.
  const right = makeEvent('keydown', { bubbles: true, code: 'ArrowRight', key: 'ArrowRight' });
  stepper.input.dispatchEvent(right);
  assert.equal(right.defaultPrevented, true);
  assert.equal(stepper.value(), 5);

  const left = makeEvent('keydown', { bubbles: true, code: 'ArrowLeft', key: 'ArrowLeft' });
  stepper.input.dispatchEvent(left);
  assert.equal(left.defaultPrevented, true);
  assert.equal(stepper.value(), 4);

  // Modified arrows and vertical arrows / Home / End are not hijacked.
  for (const ev of [
    makeEvent('keydown', { bubbles: true, code: 'ArrowRight', ctrlKey: true }),
    makeEvent('keydown', { bubbles: true, code: 'ArrowUp' }),
    makeEvent('keydown', { bubbles: true, code: 'Home' }),
  ]) {
    stepper.input.dispatchEvent(ev);
    assert.equal(ev.defaultPrevented, false);
  }
  assert.equal(stepper.value(), 4);

  // Typed out-of-range, decimal, and NaN inputs clamp on change.
  stepper.input.value = '99';
  stepper.input.dispatchEvent(makeEvent('change'));
  assert.equal(stepper.value(), 12);

  stepper.input.value = '3.6';
  stepper.input.dispatchEvent(makeEvent('change'));
  assert.equal(stepper.value(), 4);

  stepper.input.value = 'not-a-number';
  stepper.input.dispatchEvent(makeEvent('change'));
  assert.equal(stepper.value(), 0);
  assert.equal(stepper.down.disabled, true);

  // Controller button activation (detail: 0) steps up.
  stepper.up.click({ detail: 0 });
  assert.equal(stepper.value(), 1);

  // After dispose, clicks and keys do nothing.
  stepper.dispose();
  stepper.up.click();
  stepper.input.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'ArrowRight' }));
  assert.equal(stepper.value(), 1);
});
