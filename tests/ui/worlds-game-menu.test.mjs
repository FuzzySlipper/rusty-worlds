import test from 'node:test';
import assert from 'node:assert/strict';
import { mountGameMenu } from '../../local/ui/worlds-game-menu.js';
import { createControllerPort, createDom, makeEvent } from './controls-dom.mjs';

function findAll(node, pred, out = []) {
  if (pred(node)) out.push(node);
  for (const ch of node.children ?? []) findAll(ch, pred, out);
  return out;
}

test('mountGameMenu exercises Escape stack, Save/Load confirm defaulting to Cancel, Settings on all 6 controls, and Controls view', () => {
  const { document, body: root } = createDom();
  const events = [];
  const menu = mountGameMenu(root, {
    opened: (open) => events.push(`open:${open}`),
    onResume: () => events.push('resume'),
    onSave: (id) => events.push(`save:${id}`),
    onLoad: (id) => events.push(`load:${id}`),
    onDeleteSave: (id) => events.push(`delete:${id}`),
    onQuit: () => events.push('quit'),
    initialState: {
      title: 'Crossroads',
      subtitle: 'Village · Day 1',
      hasUnsaved: true,
      slots: [
        { id: 'mine', label: 'Manual Save', kind: 'manual', scene: 'Village', timestamp: '12:04', canLoad: true, canDelete: true },
        { id: 'auto-1', label: 'Autosave 1', kind: 'auto', scene: 'Street', timestamp: '11:58', canLoad: true },
        { id: 'slot-2', label: 'Slot 2', kind: 'empty' },
      ],
      settingsTabs: [
        {
          id: 'gameplay',
          label: 'Gameplay',
          items: [
            { kind: 'range', id: 'fov', label: 'Field of View', description: 'Camera angle', min: 55, max: 110, step: 5, value: 75, onChange: (v, c) => events.push(`fov:${v}:${c}`) },
            { kind: 'cycler', id: 'diff', label: 'Difficulty', options: [{ id: 'easy', label: 'Easy' }, { id: 'norm', label: 'Normal' }], value: 'norm', onChange: (v) => events.push(`diff:${v}`) },
            { kind: 'stepper', id: 'autosave', label: 'Autosave mins', min: 1, max: 30, value: 5, onChange: (v) => events.push(`auto:${v}`) },
            { kind: 'select', id: 'lang', label: 'Text Size', options: [{ value: '1', label: 'Normal' }, { value: '1.25', label: 'Large' }], value: '1', onChange: (v) => events.push(`scale:${v}`) },
          ],
          onReset: () => events.push('reset:gameplay'),
        },
        {
          id: 'audio',
          label: 'Audio',
          items: [
            { kind: 'range', id: 'master', label: 'Master Volume', min: 0, max: 100, step: 5, value: 80, onChange: (v) => events.push(`vol:${v}`) },
          ],
        },
      ],
      controlsGroups: [
        { title: 'Movement', device: 'keyboard', rows: [{ action: 'Move', keys: 'W A S D' }] },
        { title: 'Movement', device: 'gamepad', rows: [{ action: 'Move', keys: 'Left Stick' }] },
      ],
    },
  });

  assert.equal(menu.isOpen(), false);
  assert.equal(menu.back(), false);

  menu.open();
  assert.equal(menu.isOpen(), true);
  assert.equal(menu.view(), 'main');
  assert.deepEqual(events, ['open:true']);
  const focusedLabel = () => document.activeElement?.children?.[0]?.textContent ?? document.activeElement?.textContent ?? '';
  assert.equal(focusedLabel(), 'Resume');

  document._dispatch(menu.element, makeEvent('keydown', { key: 'ArrowDown', code: 'ArrowDown', bubbles: true }));
  assert.equal(focusedLabel(), 'Save Game');
  document._dispatch(menu.element, makeEvent('keydown', { key: 'End', code: 'End', bubbles: true }));
  assert.equal(focusedLabel(), 'Quit Game');
  document._dispatch(menu.element, makeEvent('keydown', { key: 'Home', code: 'Home', bubbles: true }));
  assert.equal(focusedLabel(), 'Resume');
  document._dispatch(menu.element, makeEvent('keydown', { key: 'ArrowUp', code: 'ArrowUp', bubbles: true }));
  assert.equal(focusedLabel(), 'Quit Game');

  menu.open('settings', 'gameplay');
  assert.equal(menu.view(), 'settings');
  assert.equal(menu.activeSettingsTab(), 'gameplay');
  assert.equal(findAll(menu.element, (n) => n.classList.contains('worlds-cycler')).length, 1);
  assert.equal(findAll(menu.element, (n) => n.classList.contains('worlds-stepper')).length, 1);
  assert.equal(findAll(menu.element, (n) => n.tagName === 'INPUT' && n.type === 'range').length, 0);
  assert.equal(findAll(menu.element, (n) => n.getAttribute?.('role') === 'slider' && n.classList.contains('worlds-game-menu__range')).length, 1);
  assert.equal(findAll(menu.element, (n) => n.classList.contains('worlds-ornament-divider')).length, 1);
  assert.equal(findAll(menu.element, (n) => n.tagName === 'SELECT').length, 1);
  assert.equal(
    findAll(menu.element, (n) => n.getAttribute?.('data-tooltip') === 'Camera angle').length,
    0,
    'inline setting descriptions must not duplicate as overlapping tooltips',
  );

  document._dispatch(menu.element, makeEvent('keydown', { key: ']', code: 'BracketRight', bubbles: true }));
  assert.equal(menu.activeSettingsTab(), 'audio');

  assert.equal(menu.back(), true);
  assert.equal(menu.view(), 'main');
  assert.equal(menu.isOpen(), true);

  menu.open('save');
  const overwriteBtn = findAll(menu.element, (n) => n.tagName === 'BUTTON' && n.textContent === 'Overwrite')[0];
  assert.ok(overwriteBtn);
  document._dispatch(overwriteBtn, makeEvent('click', { bubbles: true }));
  const confirmEl = findAll(menu.element, (n) => n.classList.contains('worlds-game-menu__confirm'))[0];
  assert.equal(confirmEl.hidden, false);
  assert.equal(document.activeElement.textContent, 'Cancel');

  assert.equal(menu.back(), true);
  assert.equal(confirmEl.hidden, true);
  assert.equal(menu.view(), 'save');
  assert.ok(!events.some((e) => e.startsWith('save:')));

  menu.open('controls');
  assert.equal(menu.view(), 'controls');
  document._dispatch(menu.element, makeEvent('keydown', { key: ']', code: 'BracketRight', bubbles: true }));

  assert.equal(menu.back(), true);
  assert.equal(menu.view(), 'main');
  assert.equal(menu.back(), true);
  assert.equal(menu.isOpen(), false);
  assert.ok(events.includes('resume'));
  assert.ok(events.includes('open:false'));

  menu.dispose();
});

test('custom skinnable range slider handles pointer drag, keyboard keys, controller D-pad, and disabled guards', () => {
  const { document, body: root } = createDom();
  const controller = createControllerPort();
  const changes = [];
  const menu = mountGameMenu(root, {
    input: controller,
    initialState: {
      settingsTabs: [
        {
          id: 'gameplay',
          label: 'Gameplay',
          items: [
            {
              kind: 'range',
              id: 'fov',
              label: 'Field of View',
              min: 50,
              max: 110,
              step: 5,
              value: 75,
              format: (v) => `${v}°`,
              onChange: (v, committed) => changes.push([v, committed]),
            },
            {
              kind: 'range',
              id: 'locked',
              label: 'Locked Slider',
              min: 0,
              max: 100,
              step: 10,
              value: 40,
              disabled: true,
              restriction: 'Unavailable in this mode',
              onChange: (v, committed) => changes.push(['locked', v, committed]),
            },
          ],
        },
      ],
    },
  });

  menu.open('settings', 'gameplay');
  const sliders = findAll(menu.element, (n) => n.getAttribute?.('role') === 'slider');
  assert.equal(sliders.length, 2);

  const [slider, lockedSlider] = sliders;
  const track = findAll(slider, (n) => n.classList.contains('worlds-slider__track'))[0];
  const fill = findAll(slider, (n) => n.classList.contains('worlds-slider__fill'))[0];
  const thumb = findAll(slider, (n) => n.classList.contains('worlds-slider__thumb'))[0];
  assert.ok(track && fill && thumb);
  assert.equal(slider.getAttribute('aria-label'), 'Field of View');
  assert.equal(slider.getAttribute('aria-valuemin'), '50');
  assert.equal(slider.getAttribute('aria-valuemax'), '110');
  assert.equal(slider.getAttribute('aria-valuenow'), '75');
  assert.equal(slider.getAttribute('aria-valuetext'), '75°');
  assert.equal(slider.getAttribute('tabindex'), '0');

  // Pointer click & drag across a 120px track (50..110 -> 0.5 per px, snapped to step 5).
  track.box = { left: 100, top: 20, width: 120, height: 8, right: 220, bottom: 28 };
  document._dispatch(slider, makeEvent('pointerdown', { pointerId: 3, button: 0, buttons: 1, clientX: 160, bubbles: true }));
  assert.equal(slider.captured, 3);
  assert.equal(slider.getAttribute('aria-valuenow'), '80');
  assert.equal(fill.style.width, '50.00%');
  assert.equal(thumb.style.left, '50.00%');
  assert.deepEqual(changes.splice(0), [[80, false]]);

  document._dispatch(slider, makeEvent('pointermove', { pointerId: 3, buttons: 1, clientX: 200, bubbles: true }));
  assert.equal(slider.getAttribute('aria-valuenow'), '100');
  assert.deepEqual(changes.splice(0), [[100, false]]);

  document._dispatch(slider, makeEvent('pointerup', { pointerId: 3, button: 0, buttons: 0, clientX: 200, bubbles: true }));
  assert.equal(slider.captured, null);
  assert.deepEqual(changes.splice(0), [[100, true]]);

  // Keyboard navigation commits immediately and never moves focus off the slider.
  slider.focus();
  const press = (key) => document._dispatch(slider, makeEvent('keydown', { key, code: key, bubbles: true }));
  press('ArrowLeft');
  press('ArrowDown');
  press('ArrowRight');
  press('ArrowUp');
  press('PageDown');
  press('PageUp');
  press('Home');
  press('End');
  assert.equal(document.activeElement, slider);
  assert.deepEqual(changes.splice(0), [
    [95, true],
    [90, true],
    [95, true],
    [100, true],
    [90, true],
    [100, true],
    [50, true],
    [110, true],
  ]);

  // Controller D-pad Left/Right steps the focused custom slider.
  controller.press('button-14');
  controller.press('button-15');
  assert.deepEqual(changes.splice(0), [[105, true], [110, true]]);

  // Disabled slider exposes aria-disabled + tooltip and ignores pointer/keyboard edits.
  assert.equal(lockedSlider.getAttribute('aria-disabled'), 'true');
  assert.equal(lockedSlider.getAttribute('data-tooltip'), 'Unavailable in this mode');
  const lockedTrack = findAll(lockedSlider, (n) => n.classList.contains('worlds-slider__track'))[0];
  lockedTrack.box = { left: 100, top: 20, width: 100, height: 8, right: 200, bottom: 28 };
  document._dispatch(lockedSlider, makeEvent('pointerdown', { pointerId: 4, button: 0, buttons: 1, clientX: 190, bubbles: true }));
  document._dispatch(lockedSlider, makeEvent('keydown', { key: 'ArrowRight', code: 'ArrowRight', bubbles: true }));
  assert.equal(lockedSlider.getAttribute('aria-valuenow'), '40');
  assert.deepEqual(changes, []);

  menu.dispose();
});
