import assert from 'node:assert/strict';
import test from 'node:test';
import { mountSelectList } from '../../local/ui/select-list.js';
import { createControllerPort, createDom, makeEvent } from './controls-dom.mjs';

function makeSelect(doc, entries, { selectedIndex = 0, ariaLabel = 'Tone', noStep = false, box = { left: 40, top: 100, width: 180, height: 30 } } = {}) {
  const select = doc.createElement('select');
  select.setAttribute('aria-label', ariaLabel);
  if (noStep) select.setAttribute('data-no-step', '');
  select.box = { ...box, right: box.left + box.width, bottom: box.top + box.height };

  for (const entry of entries) {
    if (entry.group) {
      const group = doc.createElement('optgroup');
      group.label = entry.group;
      group.disabled = Boolean(entry.disabled);
      for (const item of entry.options) {
        const opt = doc.createElement('option');
        opt.value = item.value;
        opt.label = item.label;
        opt.textContent = item.label;
        opt.disabled = Boolean(item.disabled);
        opt.hidden = Boolean(item.hidden);
        group.append(opt);
      }
      select.append(group);
    } else {
      const opt = doc.createElement('option');
      opt.value = entry.value;
      opt.label = entry.label;
      opt.textContent = entry.label;
      opt.disabled = Boolean(entry.disabled);
      opt.hidden = Boolean(entry.hidden);
      select.append(opt);
    }
  }
  select.selectedIndex = selectedIndex;
  return select;
}

test('select-list opens on pointer press, deduplicates mousedown, renders optgroups/hidden/disabled, and fires input+change', () => {
  const { document, body } = createDom({ innerWidth: 1000, innerHeight: 600 });
  const shell = document.createElement('div');
  const select = makeSelect(document, [
    {
      group: 'Tones',
      options: [
        { value: 'polite', label: 'Polite' },
        { value: 'secret', label: 'Secret', hidden: true },
        { value: 'normal', label: 'Normal' },
        { value: 'locked', label: 'Locked', disabled: true },
        { value: 'blunt', label: 'Blunt' },
      ],
    },
  ], { selectedIndex: 2 });
  shell.append(select);
  body.append(shell);

  let syncs = 0;
  const list = mountSelectList(shell, () => { syncs++; });
  assert.equal(list.dialog.className, 'worlds-select-list');
  assert.equal(list.dialog.getAttribute('data-rusty-ui-interactive'), '');

  const events = [];
  select.addEventListener('input', () => events.push(['input', select.selectedIndex, select.value]));
  select.addEventListener('change', () => events.push(['change', select.selectedIndex, select.value]));

  // pointerdown opens; subsequent mousedown from same press does not close it; native click is prevented.
  const down = makeEvent('pointerdown', { bubbles: true, button: 0 });
  select.dispatchEvent(down);
  assert.equal(down.defaultPrevented, true);
  assert.equal(list.isOpen(), true);
  assert.equal(syncs, 1);

  const mouseDown = makeEvent('mousedown', { bubbles: true, button: 0 });
  select.dispatchEvent(mouseDown);
  assert.equal(mouseDown.defaultPrevented, true);
  assert.equal(list.isOpen(), true);

  const nativeClick = makeEvent('click', { bubbles: true, button: 0, detail: 1 });
  select.dispatchEvent(nativeClick);
  assert.equal(nativeClick.defaultPrevented, true);
  select.dispatchEvent(makeEvent('pointerup', { bubbles: true, button: 0 }));

  // Check rendered group and option rows (hidden option omitted, indices preserved).
  const group = list.dialog.querySelector('.worlds-select-group');
  assert.equal(group.textContent, 'Tones');
  const rows = list.dialog.querySelectorAll('[role="option"]');
  assert.deepEqual(rows.map((r) => [r.textContent, r.getAttribute('aria-selected'), r.getAttribute('aria-disabled')]), [
    ['Polite', 'false', null],
    ['Normal', 'true', null],
    ['Locked', 'false', 'true'],
    ['Blunt', 'false', null],
  ]);
  assert.equal(document.activeElement, rows[1], 'Focus starts on selected option.');

  // Clicking disabled option does nothing.
  rows[2].click();
  assert.equal(list.isOpen(), true);

  // Clicking Blunt (real option index 4 after hidden option index 1) commits and returns focus.
  rows[3].click();
  assert.equal(list.isOpen(), false);
  assert.equal(document.activeElement, select);
  assert.deepEqual(events, [['input', 4, 'blunt'], ['change', 4, 'blunt']]);

  // Choosing the already-selected option closes without firing input or change.
  events.length = 0;
  list.open(select);
  const rowsAgain = list.dialog.querySelectorAll('[role="option"]');
  rowsAgain[3].click();
  assert.equal(list.isOpen(), false);
  assert.deepEqual(events, []);

  list.dispose();
});

test('select-list closed-picker rule blocks typing/Home/End on closed data-no-step select while preserving [ ] tabs and opening keys', () => {
  const { document, body } = createDom();
  const shell = document.createElement('div');
  const bindSelect = makeSelect(document, [
    { value: '', label: 'Bind action...' },
    { value: 'heal', label: 'Heal' },
    { value: 'torch', label: 'Torch' },
  ], { selectedIndex: 0, ariaLabel: 'Hotbar action', noStep: true });
  shell.append(bindSelect);
  body.append(shell);

  const list = mountSelectList(shell);
  bindSelect.focus();

  // Closed typing and Home/End are prevented so the binding never silently mutates.
  for (const keyEvent of [
    makeEvent('keydown', { bubbles: true, key: 'h', code: 'KeyH' }),
    makeEvent('keydown', { bubbles: true, key: 't', code: 'KeyT' }),
    makeEvent('keydown', { bubbles: true, key: '1', code: 'Digit1' }),
    makeEvent('keydown', { bubbles: true, key: 'Home', code: 'Home' }),
    makeEvent('keydown', { bubbles: true, key: 'End', code: 'End' }),
  ]) {
    bindSelect.dispatchEvent(keyEvent);
    assert.equal(keyEvent.defaultPrevented, true, `Closed ${keyEvent.code} must be prevented on data-no-step select.`);
    assert.equal(list.isOpen(), false);
    assert.equal(bindSelect.selectedIndex, 0);
  }

  // [ and ] remain unprevented so tab stepping works.
  for (const bracket of [
    makeEvent('keydown', { bubbles: true, key: '[', code: 'BracketLeft' }),
    makeEvent('keydown', { bubbles: true, key: ']', code: 'BracketRight' }),
  ]) {
    bindSelect.dispatchEvent(bracket);
    assert.equal(bracket.defaultPrevented, false);
    assert.equal(list.isOpen(), false);
  }

  // Space, Enter, F4, Alt+ArrowDown still open the picker cleanly.
  for (const opener of [
    makeEvent('keydown', { bubbles: true, key: ' ', code: 'Space' }),
    makeEvent('keydown', { bubbles: true, key: 'Enter', code: 'Enter' }),
    makeEvent('keydown', { bubbles: true, key: 'F4', code: 'F4' }),
    makeEvent('keydown', { bubbles: true, key: 'ArrowDown', code: 'ArrowDown', altKey: true }),
  ]) {
    bindSelect.dispatchEvent(opener);
    assert.equal(opener.defaultPrevented, true);
    assert.equal(list.isOpen(), true);
    list.close();
  }

  list.dispose();
});

test('select-list supports full keyboard and controller navigation while open, outside click close, and parent dialog sync', () => {
  const { document, body } = createDom({ innerWidth: 400, innerHeight: 200 });
  const shell = document.createElement('div');
  const parentDialog = document.createElement('dialog');
  parentDialog.open = true;
  const select = makeSelect(document, [
    { value: 'a', label: 'Alpha' },
    { value: 'b', label: 'Beta', disabled: true },
    { value: 'c', label: 'Gamma' },
    { value: 'd', label: 'Delta' },
  ], { selectedIndex: 0, box: { left: 300, top: 160, width: 140, height: 30 } });
  const outsideBtn = document.createElement('button');
  parentDialog.append(select, outsideBtn);
  shell.append(parentDialog);
  body.append(shell);

  const pad = createControllerPort();
  const list = mountSelectList(shell, () => {}, { input: pad });
  list.dialog.box = { left: 0, top: 0, width: 140, height: 90, right: 140, bottom: 90 };

  // Keyboard open -> ArrowDown skips disabled Beta -> End -> Home -> Escape closes only select-list, not parentDialog.
  select.focus();
  select.dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'Enter', key: 'Enter' }));
  assert.equal(list.isOpen(), true);
  // Placed above anchor (since anchor.bottom=190 leaves only 10px below) and clamped inside width=400.
  assert.equal(list.dialog.style.top, '70px');
  assert.equal(list.dialog.style.left, '260px');

  const rows = list.dialog.querySelectorAll('[role="option"]');
  assert.equal(document.activeElement, rows[0]);

  rows[0].dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'ArrowDown', key: 'ArrowDown' }));
  assert.equal(document.activeElement, rows[2], 'Skips disabled Beta.');

  rows[2].dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'End', key: 'End' }));
  assert.equal(document.activeElement, rows[3]);

  rows[3].dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'Home', key: 'Home' }));
  assert.equal(document.activeElement, rows[0]);

  rows[0].dispatchEvent(makeEvent('keydown', { bubbles: true, code: 'Escape', key: 'Escape' }));
  assert.equal(list.isOpen(), false);
  assert.equal(parentDialog.open, true, 'Parent dialog stays open when Escape closes select-list.');
  assert.equal(select.selectedIndex, 0);

  // Controller: A opens, D-pad Down moves to Gamma, A selects it.
  select.focus();
  pad.press('button-0');
  assert.equal(list.isOpen(), true);
  pad.press('button-13');
  pad.press('button-0');
  assert.equal(list.isOpen(), false);
  assert.equal(select.selectedIndex, 2);
  assert.equal(select.value, 'c');

  // Controller: A opens, B closes unchanged.
  pad.press('button-0');
  assert.equal(list.isOpen(), true);
  pad.press('button-1');
  assert.equal(list.isOpen(), false);
  assert.equal(select.selectedIndex, 2);

  // Outside click closes unchanged; closing parent dialog also closes select-list.
  select.click({ detail: 0 });
  assert.equal(list.isOpen(), true);
  outsideBtn.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0 }));
  assert.equal(list.isOpen(), false);

  list.open(select);
  assert.equal(list.isOpen(), true);
  parentDialog.close();
  assert.equal(list.isOpen(), false);

  list.dispose();
  assert.equal(pad.count, 0);
});

test('select-list scopes to shell by default, ignores outside/disabled/multiple selects, and supports scope: document & dispose', () => {
  const { document, body } = createDom();
  const shell = document.createElement('div');
  const outsideSelect = makeSelect(document, [{ value: 'x', label: 'X' }]);
  const multiSelect = makeSelect(document, [{ value: 'm', label: 'M' }]);
  multiSelect.multiple = true;
  const disabledSelect = makeSelect(document, [{ value: 'd', label: 'D' }]);
  disabledSelect.disabled = true;
  shell.append(multiSelect, disabledSelect);
  body.append(shell, outsideSelect);

  const scoped = mountSelectList(shell);
  outsideSelect.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0 }));
  multiSelect.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0 }));
  disabledSelect.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0 }));
  assert.equal(scoped.isOpen(), false);
  scoped.dispose();

  // Document-wide scope intercepts selects outside shell too.
  const docWide = mountSelectList(shell, () => {}, { scope: document, blockClosedTyping: true });
  outsideSelect.focus();
  const typed = makeEvent('keydown', { bubbles: true, key: 'x', code: 'KeyX' });
  outsideSelect.dispatchEvent(typed);
  assert.equal(typed.defaultPrevented, true);

  outsideSelect.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0 }));
  assert.equal(docWide.isOpen(), true);

  // Dispose closes open dialog and removes all listeners.
  docWide.dispose();
  assert.equal(docWide.dialog.open, false);
  assert.equal(docWide.dialog.parentElement, null);
  assert.equal(document.listenerCount('pointerdown', true), 0);
  assert.equal(document.listenerCount('keydown', true), 0);
});
