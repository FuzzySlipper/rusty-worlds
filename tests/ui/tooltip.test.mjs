import assert from 'node:assert/strict';
import test from 'node:test';
import { mountTooltips } from '../../local/ui/tooltip.js';
import { createDom, makeEvent } from './controls-dom.mjs';

test('tooltips show on pointer hover and keyboard/controller focus, stay open across descendants, and hide on leave/blur', () => {
  const { window, document, body } = createDom({ innerWidth: 800, innerHeight: 600 });
  const root = document.createElement('div');
  const btn = document.createElement('button');
  btn.setAttribute('data-tooltip', 'Iron dagger — 4 gold');
  btn.box = { left: 100, top: 80, width: 120, height: 30, right: 220, bottom: 110 };
  const icon = document.createElement('span');
  btn.append(icon);

  const outside = document.createElement('button');
  outside.setAttribute('data-tooltip', 'Outside root');
  root.append(btn);
  body.append(root, outside);

  const tips = mountTooltips(root);
  tips.element.box = { left: 0, top: 0, width: 180, height: 40, right: 180, bottom: 40 };

  assert.equal(tips.element.className, 'worlds-tooltip');
  assert.equal(tips.element.getAttribute('role'), 'tooltip');
  assert.equal(tips.element.hidden, true);

  // Pointer hover shows below target.
  btn.dispatchEvent(makeEvent('pointerover', { bubbles: true }));
  assert.equal(tips.element.hidden, false);
  assert.equal(tips.element.textContent, 'Iron dagger — 4 gold');
  assert.equal(tips.element.style.left, '100px');
  assert.equal(tips.element.style.top, '116px');

  // Moving pointer into child keeps tooltip visible.
  btn.dispatchEvent(makeEvent('pointerout', { bubbles: true, relatedTarget: icon }));
  assert.equal(tips.element.hidden, false);

  // Leaving target hides tooltip.
  btn.dispatchEvent(makeEvent('pointerout', { bubbles: true, relatedTarget: root }));
  assert.equal(tips.element.hidden, true);

  // Keyboard/controller focus shows tooltip; window blur hides it.
  btn.dispatchEvent(makeEvent('focusin', { bubbles: true }));
  assert.equal(tips.element.hidden, false);
  window.dispatchEvent(makeEvent('blur'));
  assert.equal(tips.element.hidden, true);

  // Elements outside root are ignored.
  outside.dispatchEvent(makeEvent('pointerover', { bubbles: true }));
  assert.equal(tips.element.hidden, true);

  tips.dispose();
});

test('tooltips mount inside open modal dialogs, clamp/flip in viewport, react to mutations, and clean up on dispose', () => {
  const { document, body, mutationObservers } = createDom({ innerWidth: 300, innerHeight: 200 });
  const root = document.createElement('div');
  const modal = document.createElement('dialog');
  modal.open = true;
  const panel = document.createElement('div');
  const slot = document.createElement('button');
  slot.setAttribute('data-tooltip', 'Helm: empty');
  slot.box = { left: 260, top: 170, width: 30, height: 24, right: 290, bottom: 194 };
  panel.append(slot);
  modal.append(panel);
  root.append(modal);
  body.append(root);

  const tips = mountTooltips(root, { className: 'game-tip' });
  tips.element.box = { left: 0, top: 0, width: 120, height: 40, right: 120, bottom: 40 };

  slot.dispatchEvent(makeEvent('focusin', { bubbles: true }));
  assert.equal(tips.element.parentElement, modal, 'Appended inside open <dialog> top layer.');
  assert.equal(tips.element.className, 'game-tip');
  // Clamped left: 300 - 120 - 8 = 172px; flipped above: 170 - 40 - 6 = 124px.
  assert.equal(tips.element.style.left, '172px');
  assert.equal(tips.element.style.top, '124px');

  // Live attribute update changes text in place.
  slot.setAttribute('data-tooltip', 'Steel Helm (+3 armour)');
  assert.equal(tips.element.textContent, 'Steel Helm (+3 armour)');
  assert.equal(tips.element.hidden, false);

  // Removing data-tooltip hides the tooltip immediately.
  slot.removeAttribute('data-tooltip');
  assert.equal(tips.element.hidden, true);

  // Hiding an ancestor screen hides the shown tooltip without needing focusout.
  slot.setAttribute('data-tooltip', 'Quick start');
  slot.dispatchEvent(makeEvent('focusin', { bubbles: true }));
  assert.equal(tips.element.hidden, false);
  panel.setAttribute('hidden', '');
  assert.equal(tips.element.hidden, true);

  // Removing target from DOM also hides the shown tooltip.
  panel.removeAttribute('hidden');
  slot.dispatchEvent(makeEvent('focusin', { bubbles: true }));
  assert.equal(tips.element.hidden, false);
  slot.remove();
  assert.equal(tips.element.hidden, true);

  tips.dispose();
  assert.equal(mutationObservers.size, 0);
  assert.equal(tips.element.parentElement, null);
});
