import assert from 'node:assert/strict';
import test from 'node:test';
import { mountRangeInput } from '../../local/ui/range.js';
import { createControllerPort, createDom, makeEvent } from './controls-dom.mjs';

function makeSlider(doc, { min = '0', max = '2', step = '0.5', value = '1', left = 100, width = 200 } = {}) {
  const slider = doc.createElement('input');
  slider.type = 'range';
  slider.min = min;
  slider.max = max;
  slider.step = step;
  slider.value = value;
  slider.box = { left, top: 0, width, height: 20, right: left + width, bottom: 20 };
  return slider;
}

test('range slider follows mouse press and drag, firing input during move and change on release', () => {
  const { document, body } = createDom();
  const slider = makeSlider(document);
  body.append(slider);

  const range = mountRangeInput(document);
  const heard = [];
  slider.addEventListener('input', () => heard.push(['input', slider.value]));
  slider.addEventListener('change', () => heard.push(['change', slider.value]));

  const down = makeEvent('mousedown', { bubbles: true, button: 0, buttons: 1, clientX: 300 });
  slider.dispatchEvent(down);
  assert.equal(down.defaultPrevented, true);
  assert.equal(document.activeElement, slider);

  // Move to 25% (0.5), then slightly within same snapped step (still 0.5 -> no duplicate input).
  slider.dispatchEvent(makeEvent('mousemove', { bubbles: true, buttons: 1, clientX: 150 }));
  slider.dispatchEvent(makeEvent('mousemove', { bubbles: true, buttons: 1, clientX: 160 }));
  slider.dispatchEvent(makeEvent('mouseup', { bubbles: true, button: 0, buttons: 0, clientX: 160 }));
  assert.deepEqual(heard, [['input', '2'], ['input', '0.5'], ['change', '0.5']]);

  // Dragging away and back to start fires input while moving, but NOT change on release.
  heard.length = 0;
  slider.dispatchEvent(makeEvent('mousedown', { bubbles: true, button: 0, buttons: 1, clientX: 300 }));
  slider.dispatchEvent(makeEvent('mousemove', { bubbles: true, buttons: 1, clientX: 150 }));
  slider.dispatchEvent(makeEvent('mouseup', { bubbles: true, button: 0, buttons: 0, clientX: 150 }));
  assert.deepEqual(heard, [['input', '2'], ['input', '0.5']]);

  range.dispose();
});

test('range slider ends drag cleanly when button is released outside the window or window blurs', () => {
  const { window, document, body } = createDom();
  const slider = makeSlider(document);
  body.append(slider);

  const range = mountRangeInput(document);
  const heard = [];
  slider.addEventListener('input', () => heard.push(['input', slider.value]));
  slider.addEventListener('change', () => heard.push(['change', slider.value]));

  // Released outside window: mousemove arrives with buttons === 0.
  slider.dispatchEvent(makeEvent('mousedown', { bubbles: true, button: 0, buttons: 1, clientX: 100 }));
  slider.dispatchEvent(makeEvent('mousemove', { bubbles: true, buttons: 0, clientX: 200 }));
  slider.dispatchEvent(makeEvent('mousemove', { bubbles: true, buttons: 0, clientX: 300 }));
  assert.deepEqual(heard, [['input', '0'], ['change', '0']]);

  // Window blur mid-drag also commits change and ends drag.
  heard.length = 0;
  slider.dispatchEvent(makeEvent('mousedown', { bubbles: true, button: 0, buttons: 1, clientX: 300 }));
  window.dispatchEvent(makeEvent('blur'));
  slider.dispatchEvent(makeEvent('mousemove', { bubbles: true, buttons: 1, clientX: 100 }));
  assert.deepEqual(heard, [['input', '2'], ['change', '2']]);

  range.dispose();
});

test('range slider handles keyboard Left/Right/Home/End, rounds float noise, supports step="any", and ignores Up/Down', () => {
  const { document, body } = createDom();
  const slider = makeSlider(document, { min: '0', max: '1', step: '0.1', value: '0.1' });
  body.append(slider);

  const range = mountRangeInput(document);
  const heard = [];
  slider.addEventListener('input', () => heard.push(['input', slider.value]));
  slider.addEventListener('change', () => heard.push(['change', slider.value]));

  slider.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'ArrowRight', key: 'ArrowRight' }));
  slider.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'ArrowRight', key: 'ArrowRight' }));
  assert.equal(slider.value, '0.3', 'Avoids 0.30000000000000004 float noise.');

  slider.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'Home', key: 'Home' }));
  assert.equal(slider.value, '0');
  // Home again at min fires nothing.
  const countAtMin = heard.length;
  slider.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'Home', key: 'Home' }));
  assert.equal(heard.length, countAtMin);

  slider.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'End', key: 'End' }));
  assert.equal(slider.value, '1');
  slider.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'ArrowLeft', key: 'ArrowLeft' }));
  assert.equal(slider.value, '0.9');

  // ArrowUp, ArrowDown, and Ctrl+ArrowRight are left alone for screen navigation / browser shortcuts.
  for (const ev of [
    makeEvent('keydown', { bubbles: true, code: 'ArrowUp', key: 'ArrowUp' }),
    makeEvent('keydown', { bubbles: true, code: 'ArrowDown', key: 'ArrowDown' }),
    makeEvent('keydown', { bubbles: true, code: 'ArrowRight', key: 'ArrowRight', ctrlKey: true }),
  ]) {
    slider.dispatchEvent(ev);
    assert.equal(ev.defaultPrevented, false);
  }
  assert.equal(slider.value, '0.9');

  // step="any" steps cleanly without throwing.
  const smooth = makeSlider(document, { min: '0', max: '10', step: 'any', value: '5' });
  body.append(smooth);
  smooth.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'ArrowRight', key: 'ArrowRight' }));
  assert.equal(smooth.value, '5.1');

  range.dispose();
});

test('range slider supports controller D-pad stepping, element scoping, disabled/readOnly guards, and dispose', () => {
  const { document, body } = createDom();
  const panel = document.createElement('section');
  const inside = makeSlider(document, { min: '0', max: '10', step: '2', value: '4' });
  const outside = makeSlider(document, { min: '0', max: '10', step: '2', value: '4' });
  const textInput = document.createElement('input');
  textInput.type = 'text';
  panel.append(inside, textInput);
  body.append(panel, outside);

  const pad = createControllerPort();
  const range = mountRangeInput(panel, { input: pad });

  // Scoped to panel: outside slider is untouched by mouse, keyboard, and controller.
  const outsideDown = makeEvent('mousedown', { bubbles: true, button: 0, buttons: 1, clientX: 300 });
  outside.dispatchEvent(outsideDown);
  assert.equal(outsideDown.defaultPrevented, false);
  assert.equal(outside.value, '4');

  outside.focus();
  pad.press('button-15');
  assert.equal(outside.value, '4');

  // Non-range input is untouched.
  const textDown = makeEvent('mousedown', { bubbles: true, button: 0, buttons: 1, clientX: 150 });
  textInput.dispatchEvent(textDown);
  assert.equal(textDown.defaultPrevented, false);

  // Inside slider responds to controller D-pad left/right when focused (pressed edge only).
  const events = [];
  inside.addEventListener('input', () => events.push(['input', inside.value]));
  inside.addEventListener('change', () => events.push(['change', inside.value]));
  inside.focus();
  pad.press('button-15');
  pad.release('button-15');
  pad.press('button-14');
  assert.deepEqual(events, [['input', '6'], ['change', '6'], ['input', '4'], ['change', '4']]);

  // Disabled and readOnly sliders ignore input.
  inside.disabled = true;
  pad.press('button-15');
  inside.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'ArrowRight' }));
  assert.equal(inside.value, '4');
  inside.disabled = false;
  inside.readOnly = true;
  inside.dispatchEvent(makeEvent('mousedown', { bubbles: true, button: 0, buttons: 1, clientX: 300 }));
  assert.equal(inside.value, '4');
  inside.readOnly = false;

  range.dispose();
  assert.equal(pad.count, 0);
  assert.equal(document.listenerCount('mousedown', true), 0);
  assert.equal(document.listenerCount('keydown', true), 0);
  inside.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'ArrowRight' }));
  assert.equal(inside.value, '4');
});
