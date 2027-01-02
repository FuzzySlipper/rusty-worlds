import assert from 'node:assert/strict';
import test from 'node:test';
import { mountJournal, onPage, pageAt, pagesOf } from '../../local/ui/worlds-journal.js';
import { page } from './part.mjs';

const line = (id, name, under) => ({ id, name, under });
const facts = (more = {}) => ({
  asked: 0, lines: [line('fox', 'A notice', 'Notices'), line('tides', 'On tides', 'Books'), line('note-1', 'rope', 'Your notes')], chosen: 'fox', kind: 'text', asks: false, back: Boolean(more.text ?? more.writing), text: null, writing: null, said: '', keys: '', ...more,
});
const text = (more = {}) => ({ id: 'tides', revision: 1, title: 'On tides', by: 'a clerk', words: null, spot: 0, drawn: false, own: false, ...more });
const writing = (more = {}) => ({ words: '', most: 40, types: true, isNew: true, rows: ['ab', 'cd'], row: 0, column: 0, large: false, ...more });

/** On the sheet there is room for so many letters. */
function journal(letters = 20) {
  const around = page(), asked = [], opened = [], types = [];
  const it = mountJournal(around.root, { ask: (request) => asked.push(request), opened: (open) => opened.push(open), types: (on) => types.push(on) });
  const part = (name) => it.element.find(name)[0];
  const sheet = part('sheet');
  sheet.room = letters;
  Object.defineProperty(sheet, 'clientHeight', { get: () => sheet.room });
  Object.defineProperty(sheet, 'scrollHeight', { get: () => sheet.textContent.length });
  return { ...around, it, opened, types, part, sheet, all: (name) => it.element.find(name), asked, take: () => asked.splice(0).map(({ number, ...rest }) => rest) };
}

test('pages end after a word, begin with one, and leave nothing out', () => {
  const words = 'The tide comes in twice a day.\n\nIt goes out twice too.\fA new one. averyveryverylongwordwithoutanyend \u{1F98A}\u{1F98A}\u{1F98A}\n ';
  for (const room of [1, 3, 9, 25, 1000]) {
    const starts = pagesOf(words, (some) => some.length <= room);
    const read = starts.map((_, i) => onPage(words, starts, i));
    assert.equal(read.join('').replace(/\s/g, ''), words.replace(/\s/g, ''), `with ${room}`);
    if (room > 1) assert.ok(read.every((one) => one.length > 0 && one.length <= room && one.isWellFormed()), `with ${room}: ${JSON.stringify(read)}`);
    assert.ok(starts.every((one, i) => i === 0 ? one === 0 : one > starts[i - 1] && one < words.length));
    starts.forEach((one, i) => assert.equal(pageAt(starts, one), i));
  }
  assert.deepEqual(pagesOf(words, (some) => some.length <= 25).slice(0, 2).map((_, i, all) => onPage(words, all.length ? pagesOf(words, (some) => some.length <= 25) : [], i)), ['The tide comes in twice a', 'day.\n\nIt goes out twice']);
  assert.deepEqual(pagesOf('', () => true), [0]);
});

test('a long book is tried out only a few times for each page', () => {
  let tried = 0;
  const starts = pagesOf('word '.repeat(20000), (some) => (tried++, some.length <= 900));
  assert.ok(starts.length > 100 && tried < starts.length * 14, `${tried} times for ${starts.length} pages`);
});

test('the words come once, and the game hears where the pages begin', () => {
  const { it, take, sheet, part } = journal();
  const words = 'one two three four five six seven eight nine';
  it.show(facts({ lines: null, text: text({ words }) }));
  assert.deepEqual(take(), [{ act: 'have', revision: 1 }, { act: 'breaks', revision: 1, where: [0, 19, 40] }]);
  assert.deepEqual([sheet.textContent, part('at').textContent, part('by').textContent], ['one two three four', '1 of 3', 'by a clerk']);
  it.show(facts({ lines: null, text: text({ drawn: true, spot: 19 }) }));
  assert.deepEqual([take(), sheet.textContent], [[], 'five six seven eight']);
  part('next').send('click');
  assert.deepEqual(take(), [{ act: 'turn', steps: 1 }]);
});

test('with larger letters they stay at their spot', () => {
  const { it, take, sheet, part, window } = journal();
  const words = 'one two three four five six seven eight nine';
  it.show(facts({ lines: null, text: text({ words }) }));
  it.show(facts({ lines: null, text: text({ drawn: true, spot: 19 }) }));
  take();
  sheet.room = 10;
  window.listeners.resize();
  const [breaks] = take();
  assert.ok(breaks.act === 'breaks' && breaks.where.length > 3);
  assert.deepEqual([sheet.textContent, part('at').textContent], ['five six', `3 of ${breaks.where.length}`]);
  // Nothing has changed, so nothing is said again.
  it.show(facts({ lines: null, text: text({ drawn: true, spot: 19 }) }));
  assert.deepEqual(take(), []);
});

test('a page that has only just been loaded asks for the words, and one that is opened again is told afresh', () => {
  const { it, take } = journal();
  it.show(facts({ asked: 7, lines: null, text: text({ revision: 3, drawn: true }) }));
  assert.deepEqual(take(), [{ act: 'want' }]);
  it.show(facts({ asked: 7, lines: null, text: text({ revision: 3, words: 'one', drawn: true }) }));
  assert.deepEqual(take(), [{ act: 'have', revision: 3 }, { act: 'breaks', revision: 3, where: [0] }]);
  it.show(null);
  it.show(facts({ lines: null, text: text({ revision: 4, words: 'one' }) }));
  assert.deepEqual(take(), [{ act: 'have', revision: 4 }, { act: 'breaks', revision: 4, where: [0] }]);
});

test('words asked for while another scene loads still come, and until then the sheet says that they are coming', () => {
  const { it, take, sheet } = journal();
  const open = (more) => facts({ lines: null, text: text({ revision: 3, drawn: true, ...more }) });
  it.show(open());
  assert.deepEqual([take(), sheet.textContent], [[{ act: 'want' }], 'It is coming']);
  it.show(null);
  it.show(open());
  assert.deepEqual([take(), sheet.textContent], [[{ act: 'want' }], 'It is coming']);
  it.show(open({ words: 'one' }));
  assert.equal(sheet.textContent, 'one');
});

test('the wheel turns one page for each notch', () => {
  const { it, take, sheet } = journal();
  it.show(facts({ lines: null, text: text({ words: 'one' }) }));
  take();
  sheet.send('wheel', { deltaY: 53 });
  for (let i = 0; i < 4; i++) sheet.send('wheel', { deltaY: -15 });
  assert.deepEqual(take(), [{ act: 'turn', steps: 1 }, { act: 'turn', steps: -1 }]);
});

test('a click chooses a line, and another opens it, on the same part of the page', () => {
  const { it, take, all, part } = journal();
  it.show(facts());
  assert.deepEqual(all('under').map((one) => one.textContent), ['Notices', 'Books', 'Your notes']);
  const book = all('line')[1];
  book.send('click');
  it.show(facts({ chosen: 'tides' }));
  assert.equal(all('line')[1], book);
  book.send('click');
  assert.deepEqual(take(), [{ act: 'choose', id: 'tides' }, { act: 'open' }]);
  assert.deepEqual(['read', 'change', 'up', 'remove'].map((name) => part(name).hidden), [false, true, true, true]);
  it.show(facts({ chosen: 'note-1', kind: 'note', asks: true, said: "Take out 'rope'?" }));
  assert.deepEqual([...['read', 'change', 'up', 'remove'].map((name) => part(name).hidden), part('remove').textContent], [false, false, false, false, 'Yes, take it out']);
  it.show(facts({ lines: [], chosen: null, kind: '' }));
  assert.deepEqual([part('nothing').hidden, part('list').hidden, part('fresh').hidden], [false, true, false]);
});

test('what they type stays while the journal is drawn anew', () => {
  const { it, part, asked, take, types } = journal();
  it.show(facts({ lines: null, writing: writing() }));
  const note = part('text');
  assert.ok(note.focused);
  for (const words of ['l', 'le', 'lef']) { note.value = words; note.send('input'); }
  const numbers = asked.map((one) => one.number);
  // What the game says of a moment before doesn't take the last letters away.
  it.show(facts({ asked: numbers[0], lines: null, writing: writing({ words: 'l' }) }));
  assert.equal(note.value, 'lef');
  it.show(facts({ asked: numbers[2], lines: null, writing: writing({ words: 'lef' }), said: 'That is too long.' }));
  assert.equal(note.value, 'lef');
  assert.deepEqual(take(), ['l', 'le', 'lef'].map((words) => ({ act: 'type', words })));
  // With the mouse they take a letter, which comes back from the game.
  it.element.find('row')[1].children[1].send('click');
  assert.deepEqual(take(), [{ act: 'letter', row: 1, column: 1 }]);
  it.show(facts({ asked: numbers[2] + 1, lines: null, writing: writing({ words: 'lefd' }) }));
  assert.equal(note.value, 'lefd');
  it.show(facts());
  assert.deepEqual([types, note.focused], [[true, false], false]);
});

test('keys in the note are typed, but for the two that end it', () => {
  const { it, part, take, root } = journal();
  const heard = [];
  root.addEventListener('keydown', (event) => heard.push(event.key));
  it.show(facts({ lines: null, writing: writing() }));
  const press = (key, more = {}) => part('text').send('keydown', { type: 'keydown', key, ...more });
  press('j');
  press('Enter');
  press('Enter', { ctrlKey: true });
  press('Escape');
  assert.deepEqual([take(), heard], [[{ act: 'keep' }, { act: 'back' }], []]);
});

test('with a controller the letter they are on is lit, and large ones stay the same parts', () => {
  const { it, part, all, types } = journal();
  it.show(facts({ lines: null, writing: writing({ types: false, row: 1, column: 0 }) }));
  const lit = () => all('letter').filter((one) => one.classList.contains('chosen')).map((one) => one.textContent);
  assert.deepEqual([lit(), part('text').readOnly, types], [['c'], true, []]);
  const first = all('letter')[2];
  it.show(facts({ lines: null, writing: writing({ types: false, row: 1, column: 0, large: true, words: 'x' }) }));
  assert.deepEqual([lit(), all('letter')[2] === first, part('text').value], [['C'], true, 'x']);
  assert.equal(all('worlds-ornament-divider').length, 1);
});
