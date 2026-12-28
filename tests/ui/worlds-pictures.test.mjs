import assert from 'node:assert/strict';
import test, { afterEach, beforeEach } from 'node:test';
import { mountHotbar } from '../../local/ui/worlds-hotbar.js';
import { mountPack } from '../../local/ui/worlds-pack.js';
import { page } from './part.mjs';

// What has been fetched, and what the page tries out before it shows it. A test says when it comes, and whether it is a picture.
let fetched, tried;
const real = { fetch: globalThis.fetch, create: URL.createObjectURL, revoke: URL.revokeObjectURL, warn: console.warn };
beforeEach(() => {
  fetched = [];
  tried = [];
  globalThis.fetch = async (address) => {
    fetched.push(address);
    return { ok: !address.includes('missing'), status: 404, blob: async () => address };
  };
  URL.createObjectURL = (address) => `blob:${address}`;
  URL.revokeObjectURL = () => {};
  console.warn = () => {};
});
afterEach(() => {
  globalThis.fetch = real.fetch;
  [URL.createObjectURL, URL.revokeObjectURL, console.warn] = [real.create, real.revoke, real.warn];
});

const thing = (key, picture = '', count = 1) => ({ key, text: key, picture, count, about: '' });
const side = (...places) => ({ title: '', holds: '', columns: 3, hasPlaces: true, sort: '', places, marks: [], whyNot: [] });
let revision = 0;
const pack = (own, more = {}) => ({ revision: ++revision, sides: { open: side(thing('coin', 'coin.png', 8)), own: side(...own) }, onOwn: true, chosen: 0, many: 1, carried: null, uses: [], doing: 0, said: '', keys: '', ...more });
const row = (places, { carried = null, ...more } = {}) => ({ open: true, revision: ++revision, lies: { rows: [{ name: 'the hotbar', places: places.map(([key, picture]) => ({ label: '1', key, text: key ?? '', picture, carried: false, whyNot: '', becomes: '' })) }], carried }, row: 0, place: 1, said: '', keys: '', ...more });

function both() {
  const around = page();
  const make = around.document.createElement;
  around.document.createElement = (kind) => {
    const made = make(kind);
    if (kind === 'img') tried.push(made);
    return made;
  };
  const has = (part) => {
    const picture = part.find('picture')[0];
    return [part.classList.contains('pictured'), part.classList.contains('drawn'), picture.style.visibility, picture.src ?? null];
  };
  return { ...around, has, pack: mountPack(around.root, { ask: () => {} }), hotbar: mountHotbar(around.root, { ask: () => {} }) };
}

const soon = () => new Promise((done) => setImmediate(done));
/** Whatever is tried out just now is a picture, or isn't. */
async function comes(is = 'load') {
  await soon();
  for (const one of tried.filter((one) => one.parentElement === null && one.src)) one.send(is);
  tried = tried.filter((one) => one.parentElement !== null || !one.src);
}

test('until it has come the place has room for it and its name, and nothing broken', async () => {
  const { pack: shown, has } = both();
  shown.show(pack([thing('apple', 'apple.png', 6), thing('torch')]));
  const [apple, torch] = shown.element.find('side')[1].find('place');
  assert.deepEqual([has(apple), apple.find('text')[0].textContent, apple.find('count')[0].textContent], [[true, false, 'hidden', null], 'apple', '6']);
  assert.deepEqual([has(torch), torch.find('picture')[0].hidden, torch.find('text')[0].textContent], [[false, false, 'hidden', null], true, 'torch']);
  await comes();
  assert.deepEqual([has(apple), apple.find('text')[0].textContent, apple.find('count')[0].textContent], [[true, true, 'visible', 'blob:apple.png'], 'apple', '6']);
});

test('one that is missing, or is no picture, leaves the name and the room', async () => {
  for (const [address, ends] of [['missing.png', 'load'], ['words.png', 'error']]) {
    const { pack: shown, has } = both();
    shown.show(pack([thing('apple', address)]));
    await comes(ends);
    const apple = shown.element.find('side')[1].find('place')[0];
    assert.deepEqual([has(apple), apple.find('text')[0].textContent], [[true, false, 'hidden', null], 'apple']);
    // Nobody asks for it again.
    shown.show(pack([null, thing('apple', address)]));
    await comes(ends);
    assert.equal(fetched.filter((one) => one === address).length, 1);
  }
});

test('it is fetched once, wherever it lies and however often that is drawn', async () => {
  const { pack: shown, hotbar, has } = both();
  const now = pack([thing('apple', 'apple.png'), thing('apple 2', 'apple.png')]);
  shown.show(now);
  hotbar.show(row([['apple', 'apple.png']]));
  await comes();
  for (let chosen = 0; chosen < 2; chosen++) shown.show({ ...now, sides: null, chosen });
  // It goes to another place, which has the picture at once.
  shown.show(pack([null, null, thing('apple', 'apple.png')]));
  const [first, , third] = shown.element.find('side')[1].find('place');
  assert.deepEqual([has(first), has(third), has(hotbar.element.find('place')[0])], [[false, false, 'hidden', 'blob:apple.png'], [true, true, 'visible', 'blob:apple.png'], [true, true, 'visible', 'blob:apple.png']]);
  await comes();
  assert.deepEqual(fetched.toSorted(), ['apple.png', 'coin.png']);
});

test('what lies there by the time it comes is what is shown', async () => {
  const { pack: shown, has } = both();
  shown.show(pack([thing('apple', 'apple.png')]));
  shown.show(pack([thing('torch')]));
  await comes();
  assert.equal(has(shown.element.find('side')[1].find('place')[0])[2], 'hidden');
});

test('what is carried shows its picture at the pointer and beside its number, from either side and also over the hotbar', async () => {
  const { pack: shown, hotbar, has } = both();
  const own = [thing('apple', 'apple.png', 6)];
  shown.show(pack(own, { many: 3, carried: { own: true, key: 'apple', words: 'apple' } }));
  hotbar.show(row([[null, '']], { open: false, carried: { key: 'apple', words: 'apple', picture: 'apple.png' } }));
  await comes();
  for (const part of [shown.element.find('in-hand')[0], shown.element.find('amount')[0], hotbar.element.find('in-hand')[0]]) assert.deepEqual(has(part), [true, true, 'visible', 'blob:apple.png']);
  assert.equal(shown.element.find('held')[0].textContent, 'apple 3');
  // Only whoever fills the hotbar by key needs it there.
  const held = hotbar.element.find('held')[0];
  assert.equal(held.hidden, true);
  hotbar.show(row([['bread', '']], { carried: { key: 'apple', words: 'apple', picture: 'apple.png' } }));
  assert.deepEqual([held.hidden, held.find('words')[0].textContent], [false, 'apple']);
  hotbar.show(row([['bread', '']], { carried: { key: 'bread', words: 'bread', picture: '' } }));
  assert.equal(held.hidden, true);
  shown.show(pack(own, { onOwn: false, carried: { own: false, key: 'coin', words: 'coin' } }));
  assert.equal(shown.element.find('in-hand')[0].find('picture')[0].src, 'blob:coin.png');
  shown.show(pack(own));
  assert.deepEqual(has(shown.element.find('amount')[0]).slice(0, 3), [false, false, 'hidden']);
});
