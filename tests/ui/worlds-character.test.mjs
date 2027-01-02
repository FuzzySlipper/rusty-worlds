import test from 'node:test';
import assert from 'node:assert/strict';
import { mountCharacter } from '../../local/ui/worlds-character.js';
import { createDom, makeEvent } from './controls-dom.mjs';

function findAll(node, pred, out = []) {
  if (pred(node)) out.push(node);
  for (const ch of node.children ?? []) findAll(ch, pred, out);
  return out;
}

test('mountCharacter renders vitals, attributes, derived stats, gear slots, and effects with callbacks', () => {
  const { document, body: root } = createDom();
  const calls = [];
  const sheet = mountCharacter(root, {
    opened: (o) => calls.push(`open:${o}`),
    onClose: () => calls.push('close'),
    onSelectGear: (id) => calls.push(`gear:${id}`),
    onOpenInventory: () => calls.push('pack'),
  });

  assert.equal(sheet.isOpen(), false);
  assert.equal(sheet.back(), false);

  sheet.show({
    name: 'Traveller',
    subtitle: 'Old Village',
    levelText: 'Day 1',
    portrait: '/art/portrait-traveller.png',
    portraitAlt: 'Traveller portrait',
    weight: '8.2 / 20 kg',
    currency: '42 gp',
    vitals: [
      { id: 'hp', label: 'Health', value: 80, max: 100, tone: 'health', marker: 'Steady' },
      { id: 'food', label: 'Food', value: 45, max: 100, tone: 'warn', marker: 'Peckish', tooltip: 'Eat bread or apples.' },
    ],
    attributes: [{ label: 'Strength', value: '12', mod: '+1', modTone: 'pos', tooltip: 'Base 11 + Coat bonus 1' }],
    derived: [{ label: 'Armour', value: '6', tooltip: 'Wool coat (6)' }],
    gear: [
      { id: 'body', slotLabel: 'Body', itemName: 'Wool coat', summary: 'Armour 6' },
      { id: 'right-hand', slotLabel: 'Right hand', itemName: null },
    ],
    effects: [
      { id: 'cold', name: 'Chilled', kind: 'ailment', duration: '12m', note: 'Slows recovery.', remedy: 'Warm by a hearth.' },
    ],
  });

  assert.equal(sheet.isOpen(), true);
  assert.deepEqual(calls, ['open:true']);
  const portraitWrap = findAll(sheet.element, (n) => n.classList.contains('worlds-character__portrait'))[0];
  const portraitImg = findAll(sheet.element, (n) => n.classList.contains('worlds-character__portrait-img'))[0];
  assert.ok(portraitWrap && portraitImg);
  assert.equal(portraitWrap.hidden, false);
  assert.equal(portraitImg.getAttribute('src'), '/art/portrait-traveller.png');
  assert.equal(portraitImg.getAttribute('alt'), 'Traveller portrait');
  assert.equal(findAll(sheet.element, (n) => n.classList.contains('worlds-ornament-divider')).length, 1);

  // Omitting portrait hides the portrait container cleanly.
  sheet.show({
    name: 'Traveller',
    vitals: [],
    attributes: [],
    derived: [],
    gear: [],
    effects: [],
  });
  assert.equal(portraitWrap.hidden, true);
  assert.equal(portraitImg.getAttribute('src'), null);

  // Restore full facts to test gear & stats assertions.
  sheet.show({
    name: 'Traveller',
    subtitle: 'Old Village',
    levelText: 'Day 1',
    weight: '8.2 / 20 kg',
    currency: '42 gp',
    vitals: [
      { id: 'hp', label: 'Health', value: 80, max: 100, tone: 'health', marker: 'Steady' },
      { id: 'food', label: 'Food', value: 45, max: 100, tone: 'warn', marker: 'Peckish', tooltip: 'Eat bread or apples.' },
    ],
    attributes: [{ label: 'Strength', value: '12', mod: '+1', modTone: 'pos', tooltip: 'Base 11 + Coat bonus 1' }],
    derived: [{ label: 'Armour', value: '6', tooltip: 'Wool coat (6)' }],
    gear: [
      { id: 'body', slotLabel: 'Body', itemName: 'Wool coat', summary: 'Armour 6' },
      { id: 'right-hand', slotLabel: 'Right hand', itemName: null },
    ],
    effects: [
      { id: 'cold', name: 'Chilled', kind: 'ailment', duration: '12m', note: 'Slows recovery.', remedy: 'Warm by a hearth.' },
    ],
  });

  assert.equal(findAll(sheet.element, (n) => n.classList.contains('worlds-character__vital')).length, 2);
  assert.equal(findAll(sheet.element, (n) => n.classList.contains('worlds-character__gear-slot')).length, 2);
  assert.equal(findAll(sheet.element, (n) => n.classList.contains('worlds-character__effect')).length, 1);

  const bodySlot = findAll(sheet.element, (n) => n.getAttribute('data-equip-slot') === 'body')[0];
  document._dispatch(bodySlot, makeEvent('click', { bubbles: true }));
  assert.equal(calls.at(-1), 'gear:body');

  assert.equal(sheet.back(), true);
  assert.equal(calls.at(-1), 'close');

  sheet.show(null);
  assert.equal(sheet.isOpen(), false);
  assert.equal(calls.at(-1), 'open:false');
  sheet.dispose();
});
