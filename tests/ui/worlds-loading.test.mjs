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

test('it stays until the player sees the picture that belongs to what the game said', async () => {
  const { root, document } = page();
  const loading = mountLoading(root, nothing), facts = { title: 'To the parish', says: 'The first picture is drawn', share: null, trouble: null, key: '' };
  // Whether the game hears nothing of a key, nor of the button of a pointer that it holds, which presses on the game's own picture.
  const stopped = (target = document.createElement('canvas')) => {
    const so = ['keydown', 'pointerdown', 'wheel'].map((type) => {
      let kept = false;
      document.listeners[type]({ type, target, stopPropagation: () => { kept = true; } });
      return kept;
    });
    assert.ok(so.every((one) => one === so[0]), so.join());
    return so[0];
  };
  const pictures = [], shown = () => new Promise((done) => pictures.push(done));
  const settled = () => new Promise(setImmediate);
  loading.show(facts);
  assert.equal(stopped(), false);
  loading.show(null, shown);
  loading.show(null, shown);
  await settled();
  assert.deepEqual([loading.element.hidden, pictures.length], [false, 1]);
  // The game goes on by now, and has no key from beneath the screen. What is typed over it goes where it was typed.
  const line = document.createElement('input');
  line.setAttribute('data-rusty-ui-interactive', '');
  assert.deepEqual([stopped(), stopped(line)], [true, false]);
  // Whoever let go of a button that the game knows of has let go.
  assert.equal(document.listeners.pointerup, undefined);
  // Another scene begins to load meanwhile. The picture of the one before takes nothing away.
  loading.show({ ...facts, title: 'To the island' });
  pictures[0]();
  await settled();
  assert.deepEqual([loading.element.hidden, loading.element.find('title')[0].textContent, stopped()], [false, 'To the island', false]);
  loading.show(null, shown);
  pictures[1]();
  await settled();
  assert.deepEqual([loading.element.hidden, stopped()], [true, false]);
  // Nothing to wait for, and one that can't be waited for.
  loading.show(null, shown);
  assert.equal(pictures.length, 2);
  loading.show(facts);
  loading.show(null, () => Promise.reject(new Error('Gone.')));
  await settled();
  assert.equal(loading.element.hidden, true);
  loading.dispose();
  assert.deepEqual(document.listeners, {});
});

test('nobody is locked out when that picture never comes', (context) => {
  context.mock.timers.enable({ apis: ['setInterval'] });
  const { root } = page();
  const said = [];
  const loading = mountLoading(root, { ask: () => assert.fail(), opened: (open) => said.push(open) });
  const one = (name) => loading.element.find(name)[0];
  loading.show({ title: 'To the parish', says: 'The first picture is drawn', share: null, trouble: null, key: 'E' });
  loading.show(null, () => new Promise(() => {}));
  context.mock.timers.tick(29_000);
  assert.deepEqual([one('go-on').hidden, said], [true, []]);
  context.mock.timers.tick(3000);
  assert.deepEqual([one('go-on').hidden, one('go-on').textContent, said], [false, 'Go on all the same', [true]]);
  assert.match(one('trouble').textContent, /for 32 seconds/);
  one('go-on').send('click');
  assert.deepEqual([loading.element.hidden, said], [true, [true, false]]);
  loading.dispose();
});

test('whoever makes room for it does so until the last picture has come', async () => {
  const { root } = page();
  const said = [], pictures = [], settled = () => new Promise(setImmediate);
  const loading = mountLoading(root, { ...nothing, covers: (there) => said.push(there) });
  const facts = { title: 'To the parish', says: 'The first picture is drawn', share: null, trouble: null, key: '' };
  loading.show(facts);
  loading.show(facts);
  assert.deepEqual(said, [true]);
  loading.show(null, () => new Promise((done) => pictures.push(done)));
  await settled();
  assert.deepEqual([said, loading.element.hidden], [[true], false]);
  pictures[0]();
  await settled();
  assert.deepEqual([said, loading.element.hidden], [[true, false], true]);
  loading.show(null);
  loading.dispose();
  assert.deepEqual(said, [true, false]);
});
