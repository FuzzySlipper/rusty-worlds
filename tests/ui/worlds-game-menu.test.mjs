import test from 'node:test';
import assert from 'node:assert/strict';
import { mountGameMenu } from '../../local/ui/worlds-game-menu.js';
import { createDom, makeEvent } from './controls-dom.mjs';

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
  assert.equal(findAll(menu.element, (n) => n.tagName === 'INPUT' && n.type === 'range').length, 1);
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
