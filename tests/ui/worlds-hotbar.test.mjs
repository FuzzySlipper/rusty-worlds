import assert from 'node:assert/strict';
import test from 'node:test';
import { mountHotbar } from '../../local/ui/worlds-hotbar.js';
import { page } from './part.mjs';

const place = (key, more = {}) => ({ label: '1', key, text: key ?? '', picture: '', carried: false, whyNot: '', becomes: '', ...more });
let revision = 0;
/** Everything as it is sent when something on the rows has changed. */
const facts = ({ places = [place('eat apple'), place(null), place('bread')], carried = null, ...more } = {}) => ({ open: true, revision: ++revision, lies: { rows: [{ name: 'the hotbar', places }, { name: 'your own', places: [place(null)] }], carried }, row: 0, place: 1, said: '', keys: '', ...more });

function rows() {
  const around = page(), asked = [], had = [], opened = [];
  const hotbar = mountHotbar(around.root, { ask: (request) => (request.act === 'have' ? had : asked).push(request), opened: (open) => opened.push(open) });
  return { ...around, hotbar, opened, had, take: () => asked.splice(0), places: () => hotbar.element.find('place') };
}

test('a click chooses a place, and puts there what they carry by key', () => {
  const { hotbar, places, take } = rows();
  hotbar.show(facts());
  const click = (part) => { part.send('pointerdown'); part.send('pointerup', { buttons: 0 }); };
  click(places()[1].children[1]);
  assert.deepEqual(take(), [{ act: 'choose', row: 0, place: 2, key: null }]);
  hotbar.show(facts({ carried: { key: 'pack', words: 'pack', picture: '' } }));
  click(places()[3]);
  assert.deepEqual(take(), [{ act: 'put', row: 1, place: 1, key: null, carries: 'pack' }]);
});

test('a drag ends where the button comes up, on the same elements, and says what becomes of what lies there', () => {
  const { document, hotbar, places, take } = rows();
  hotbar.show(facts());
  const [from, , to] = places();
  from.send('pointerdown', { clientX: 100 });
  document.under = to;
  from.send('pointermove', { clientX: 104 });
  assert.deepEqual(take(), []);
  from.send('pointermove', { clientX: 120 });
  assert.deepEqual(take(), [{ act: 'pick', row: 0, place: 1, key: 'eat apple' }]);
  hotbar.show(facts({ carried: { key: 'eat apple', words: 'eat apple', picture: '' }, places: [place('eat apple'), place(null), place('bread', { becomes: 'The bread goes to place 1.' })] }));
  from.send('pointermove', { clientX: 121 });
  assert.deepEqual(places().slice(0, 3), [from, places()[1], to]);
  assert.equal(hotbar.element.find('said')[0].textContent, 'The bread goes to place 1.');
  from.send('pointerup', { buttons: 0 });
  assert.deepEqual(take(), [{ act: 'put', row: 0, place: 3, key: 'bread', carries: 'eat apple' }]);
});

test('a drag that ends beside the rows, or that nobody hears the end of, lets go', () => {
  const { window, hotbar, places, take } = rows();
  hotbar.show(facts());
  for (const end of [() => places()[0].send('pointerup', { buttons: 0 }), () => places()[0].send('pointermove', { buttons: 0 }), () => window.listeners.blur()]) {
    places()[0].send('pointerdown');
    places()[0].send('pointermove', { clientX: 50 });
    take();
    end();
    assert.deepEqual(take(), [{ act: 'let-go' }]);
  }
});

test('something from the pack is dropped on a place, and beside them nothing is asked for', () => {
  const { document, hotbar, places, opened, take } = rows();
  hotbar.show(facts({ open: false }));
  // They stand over the pack, and what lies beneath them can still be clicked.
  assert.deepEqual([hotbar.element.style.pointerEvents, opened], ['none', []]);
  document.under = places()[1];
  hotbar.over(1, 1);
  assert.equal(places()[1].classList.contains('under'), true);
  assert.equal(hotbar.drop(1, 1, 'apple'), true);
  document.under = null;
  assert.equal(hotbar.drop(1, 1, 'apple'), false);
  assert.deepEqual(take(), [{ act: 'put', row: 0, place: 2, key: null, carries: 'apple' }]);
  assert.equal(places()[1].classList.contains('under'), false);
});

test('what is dragged here from elsewhere is seen above the rows, and gone once it is let go', () => {
  const { document, hotbar, places } = rows();
  hotbar.show(facts({ open: false, carried: { key: 'apple', words: 'apple 3', picture: '' } }));
  const label = hotbar.element.find('in-hand')[0];
  const seen = (on, x) => { document.under = on; hotbar.over(x, 5); return [label.hidden, label.find('words')[0].textContent, label.style.transform]; };
  assert.deepEqual(seen(places()[1], 40), [false, 'apple 3', 'translate3d(52.0px, 17.0px, 0)']);
  // Between two places they still carry it.
  assert.deepEqual(seen(hotbar.element.find('panel')[0], 50), [false, 'apple 3', 'translate3d(62.0px, 17.0px, 0)']);
  assert.equal(seen(null, 60)[0], true);
  seen(places()[1], 70);
  hotbar.drop(70, 5, 'apple');
  assert.equal(label.hidden, true);
});

test('of two places with the same request only the one that was picked up is marked', () => {
  const { hotbar, places } = rows();
  hotbar.show(facts({ carried: { key: 'wait 1', words: 'wait 1', picture: '' }, places: [place('wait 1', { carried: true }), place('wait 1')] }));
  assert.deepEqual(places().slice(0, 2).map((one) => [one.classList.contains('carried'), one.classList.contains('takes')]), [[true, false], [false, true]]);
});

test('everything can be done with the mouse alone', () => {
  const { hotbar, take, opened } = rows();
  hotbar.show(facts({ place: 3 }));
  hotbar.element.find('take-off')[0].send('click');
  hotbar.element.find('close')[0].send('click');
  hotbar.element.send('pointerdown', { button: 2 });
  hotbar.show(facts({ carried: { key: 'pack', words: 'pack', picture: '' } }));
  hotbar.element.send('pointerdown', { button: 2 });
  assert.deepEqual(take(), [{ act: 'empty', row: 0, place: 3, key: 'bread' }, { act: 'close' }, { act: 'close' }, { act: 'let-go' }]);
  hotbar.show(null);
  assert.deepEqual(opened, [true, false]);
});

test('what lies there is sent once, and a page that lacks it asks', () => {
  const { hotbar, places, had, take } = rows();
  const first = facts();
  hotbar.show(first);
  assert.deepEqual(had, [{ act: 'have', revision: first.revision }]);
  hotbar.show({ ...first, lies: null, place: 3 });
  assert.deepEqual(places().map((one) => [one.find('text')[0].textContent, one.classList.contains('chosen')]), [['eat apple', false], ['', false], ['bread', true], ['', false]]);
  // Another edition that was told to another page. What is seen stays until it has come.
  hotbar.show({ ...first, revision: first.revision + 1, lies: null, place: 1 });
  assert.deepEqual([take(), places()[2].classList.contains('chosen')], [[{ act: 'want' }], true]);
  // Closed, it has nothing any more.
  hotbar.show(null);
  hotbar.show({ ...first, lies: null });
  assert.deepEqual([take(), had.length], [[{ act: 'want' }], 1]);
});

test('back() asks the game to step back only while open', () => {
  const { hotbar, take } = rows();
  assert.equal(hotbar.back(), false);
  hotbar.show(facts({ open: false }));
  assert.equal(hotbar.back(), false);
  hotbar.show(facts({ open: true }));
  assert.equal(hotbar.back(), true);
  assert.deepEqual(take(), [{ act: 'back' }]);
  hotbar.show(null);
  assert.equal(hotbar.back(), false);
});

test('compactSlots adds .is-compact and slots auto-populate data-tooltip from label + text', () => {
  const around = page();
  const hotbar = mountHotbar(around.root, { ask: () => {}, compactSlots: true });
  assert.equal(hotbar.element.classList.contains('is-compact'), true);

  hotbar.show(facts({
    places: [
      place('sword', { label: '1', text: 'Iron Sword' }),
      place('bread', { label: '', text: 'Bread' }),
      place('potion', { label: '3', text: 'Tonic', tooltip: 'Restores 25 health' }),
      place(null, { label: '4', text: '' }),
    ],
  }));

  const slots = hotbar.element.find('place');
  assert.equal(slots[0].getAttribute('data-tooltip'), '[1] Iron Sword');
  assert.equal(slots[1].getAttribute('data-tooltip'), 'Bread');
  assert.equal(slots[2].getAttribute('data-tooltip'), 'Restores 25 health');
  assert.equal(slots[3].getAttribute('data-tooltip'), null);
  hotbar.dispose();
});
