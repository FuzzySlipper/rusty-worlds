import assert from 'node:assert/strict';
import test from 'node:test';
import { mountLoading } from '../../local/ui/worlds-loading.js';
import { page } from './part.mjs';

test('it says what is happening and how far it is, and only moves where nobody can tell', () => {
  const { root } = page();
  const loading = mountLoading(root);
  assert.equal(loading.element.hidden, true);
  loading.show({ title: 'To the parish', says: 'The parish is made ready', share: 1 / 3 });
  const one = (name) => loading.element.find(name)[0];
  assert.equal(loading.element.hidden, false);
  assert.deepEqual([one('title').textContent, one('says').textContent], ['To the parish', 'The parish is made ready']);
  assert.deepEqual([one('done').style.width, one('bar').getAttribute('aria-valuenow'), one('bar').classList.contains('moving')], ['33%', '33', false]);
  loading.show({ title: 'To the parish', says: 'The ground is loading', share: null });
  assert.deepEqual([one('done').style.width, one('bar').getAttribute('aria-valuenow'), one('bar').classList.contains('moving')], ['', null, true]);
  loading.show(null);
  assert.equal(loading.element.hidden, true);
});

test('nothing beneath it is reached by a click', () => {
  const { root, heard } = page();
  const loading = mountLoading(root);
  loading.show({ title: 'To the parish', says: 'You arrive', share: 1 });
  for (const kind of ['pointerdown', 'pointerup']) loading.element.find('says')[0].send(kind);
  assert.deepEqual(heard(), []);
  loading.dispose();
  assert.equal(root.children.length, 0);
});
