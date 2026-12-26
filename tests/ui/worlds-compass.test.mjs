import assert from 'node:assert/strict';
import test from 'node:test';
import { mountCompass, onBand } from '../../local/ui/worlds-compass.js';
import { page } from './part.mjs';

const mark = (id, bearing, more = {}) => ({ id, kind: 'place', name: id, says: `${id}, 20 m`, bearing, ahead: true, named: true, ...more });

test('the band shows the half of the world before them, the middle where they face', () => {
  assert.equal(onBand(1, 1), 0.5);
  assert.equal(onBand(1 + Math.PI / 2, 1).toFixed(6), '1.000000');
  assert.equal(onBand(-3, 3).toFixed(3), (0.5 + (2 * Math.PI - 6) / Math.PI).toFixed(3));
  assert.equal(onBand(Math.PI, 0), null);
});

test('winds and marks move with the head, and what is behind them is only in the list', () => {
  const { root } = page();
  const compass = mountCompass(root);
  compass.show({ yaw: 0, marks: [mark('mill', 0), mark('home', Math.PI, { ahead: false, named: false })] });
  const [mill, home] = compass.element.find('mark');
  assert.equal(mill.style.left, '50.00%');
  assert.equal(home.hidden, true);
  const north = compass.element.find('wind')[0];
  assert.deepEqual([north.textContent, north.style.left], ['N', '50.00%']);
  assert.deepEqual(compass.element.find('line').map((one) => one.textContent), ['mill, 20 m', 'home, 20 m']);
  compass.show({ yaw: Math.PI / 4, marks: [mark('mill', 0, { named: false })] });
  assert.equal(mill.style.left, '25.00%');
  assert.equal(mill.find('name')[0].textContent, '');
  assert.equal(compass.element.find('line').length, 1);
  compass.show(null);
  assert.equal(compass.element.hidden, true);
});
