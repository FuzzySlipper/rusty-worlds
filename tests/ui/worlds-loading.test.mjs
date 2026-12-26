import assert from 'node:assert/strict';
import test from 'node:test';
import { mountLoading } from '../../local/ui/worlds-loading.js';
import { page } from './part.mjs';

const nothing = { ask: () => assert.fail(), opened: () => assert.fail() };

test('it says what is happening and how far it is, and only moves where nobody can tell', () => {
  const { root } = page();
  const loading = mountLoading(root, nothing);
  assert.equal(loading.element.hidden, true);
  loading.show({ title: 'To the parish', says: 'The parish is made ready', share: 1 / 3, trouble: null, key: '' });
  const one = (name) => loading.element.find(name)[0];
  assert.equal(loading.element.hidden, false);
  assert.deepEqual([one('title').textContent, one('says').textContent], ['To the parish', 'The parish is made ready']);
  assert.deepEqual([one('done').style.width, one('bar').getAttribute('aria-valuenow'), one('bar').classList.contains('moving')], ['33%', '33', false]);
  loading.show({ title: 'To the parish', says: 'The ground is loading', share: null, trouble: null, key: '' });
  assert.deepEqual([one('done').style.width, one('bar').getAttribute('aria-valuenow'), one('bar').classList.contains('moving')], ['', null, true]);
  loading.show(null);
  assert.equal(loading.element.hidden, true);
});

test('nothing beneath it is reached by a click', () => {
  const { root, heard } = page();
  const loading = mountLoading(root, nothing);
  loading.show({ title: 'To the parish', says: 'You arrive', share: 1, trouble: null, key: '' });
  for (const kind of ['pointerdown', 'pointerup']) loading.element.find('says')[0].send(kind);
  assert.deepEqual(heard(), []);
  loading.dispose();
  assert.equal(root.children.length, 0);
});

test('when it does not get on it says so, and there is a button to go on', () => {
  const { root, heard } = page();
  const said = [];
  const loading = mountLoading(root, { ask: (request) => said.push(request), opened: (open) => said.push(open) });
  const one = (name) => loading.element.find(name)[0];
  const facts = { title: 'To the parish', says: 'The first picture is drawn', share: null, trouble: null, key: 'E' };
  loading.show(facts);
  assert.deepEqual([one('go-on').hidden, one('trouble').hidden, said], [true, true, []]);
  loading.show({ ...facts, trouble: 'The picture has stopped.' });
  loading.show({ ...facts, trouble: 'The picture has stopped.' });
  assert.deepEqual([one('go-on').hidden, one('trouble').textContent, one('go-on').textContent], [false, 'The picture has stopped.', 'Go on all the same (E)']);
  assert.equal(one('trouble').getAttribute('aria-live'), 'assertive');
  loading.show({ ...facts, trouble: 'For 31 seconds.' });
  assert.deepEqual([one('trouble').textContent, one('trouble').getAttribute('aria-live')], ['For 31 seconds.', 'off']);
  one('go-on').send('click');
  loading.show(null);
  assert.deepEqual([one('go-on').hidden, said, heard()], [true, [true, { act: 'go-on' }, false], []]);
  loading.show({ ...facts, trouble: 'The picture has stopped.', key: '' });
  assert.equal(one('go-on').textContent, 'Go on all the same');
  loading.dispose();
  assert.deepEqual(said.slice(3), [true, false]);
});
