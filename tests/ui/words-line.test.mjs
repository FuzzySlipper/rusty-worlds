import assert from 'node:assert/strict';
import test from 'node:test';
import { WordsLine, isDeveloper, linkHere, quoted } from '../../local/ui/words-line.js';
import { standing } from '../../local/ui/words-console.js';

/** A game's console as far as the page can tell: entries with numbers, and answers that come when the test says so. */
function game() {
  const asked = [];
  let entries = [], last = 0, open = false;
  const add = (kind, says, more = {}) => (entries.push({ number: ++last, kind, says, ...more }), last);
  const fine = (what) => ({ succeeded: true, message: typeof what === 'string' ? what : JSON.stringify(what) });
  const link = {
    catalog: async () => ({
      available: true,
      commands: [
        { name: 'scene.list', description: 'Says which scenes there are.', parameters: [] },
        { name: 'scene.start', description: 'Starts a scene.', parameters: [{ name: 'name', type: 'string' }] },
        { name: 'words.type', description: 'Types a line.', parameters: [{ name: 'line', type: 'string' }] },
      ],
    }),
    async execute(command) {
      asked.push(command);
      const [, name, rest] = /^(\S+) ?([\s\S]*)$/.exec(command);
      const text = rest.replace(/^"|"$/g, '').replace(/\\(.)/g, '$1');
      switch (name) {
        case 'words.open': open = true; return fine('');
        case 'words.close': open = false; return fine('');
        case 'words.type': return fine({ number: add('typed', text) });
        case 'words.developer': add('developer', text); return fine('');
        case 'words.offers': return fine([{ line: 'strike guard', says: '1 m, ahead' }, { line: 'strike wolf-1', says: 'last seen 5 s ago', refused: "You don't see wolf-1 now." }]);
        case 'words.since': return fine({ open, atTheLine: true, last, waits: true, loads: false, played: 0, entries: entries.filter((entry) => entry.number > Number(rest)) });
        case 'scene.list': return fine('room, village');
        default: return { succeeded: false, message: `Unknown debug command '${name}'.` };
      }
    },
  };
  return { link, asked, add, anew() { entries = []; last = 0; open = false; } };
}

test('a typed line is answered under itself, and everything else is news', async () => {
  const { link, add } = game();
  const news = [];
  const line = new WordsLine(link, (_, more) => news.push(...more.map((entry) => entry.says)));
  await line.open();
  let answer = null;
  const typed = line.type('go keeper').then((result) => { answer = result; });
  await line.look();
  add('told', 'You hear a bell.');
  await line.look();
  assert.equal(answer, null);
  add('answer', 'Another one, typed elsewhere.', { to: 99 });
  add('answer', 'You walk 4.0 m.', { to: 1 });
  await line.look();
  await typed;
  assert.deepEqual(answer, { succeeded: true, message: 'You walk 4.0 m.' });
  assert.deepEqual(news, ['You hear a bell.', 'Another one, typed elsewhere.']);
});

test('a refused line is answered as one, and a line without words is done', async () => {
  const { link, add } = game();
  const line = new WordsLine(link, () => {});
  const refused = line.type('strike dragon'), note = line.type('note it slid');
  await line.look();
  add('answer', "You know of no 'dragon'.", { to: 1, wrong: true });
  add('answer', '', { to: 2 });
  await line.look();
  assert.deepEqual(await refused, { succeeded: false, message: "You know of no 'dragon'." });
  assert.deepEqual(await note, { succeeded: true, message: 'Done.' });
});

test('a line that was stopped before it began is answered, and the one under way still waits for its own', async () => {
  const { link, add } = game();
  const line = new WordsLine(link, () => undefined);
  await line.open();
  const answers = [];
  const typed = ['strike guard', 'go keeper'].map((one) => line.type(one).then((result) => answers.push([one, result])));
  await line.look();
  const no = 'Not done, and no time has passed: It was stopped before it began.';
  add('answer', no, { to: 2, wrong: true });
  await line.look();
  await typed[1];
  assert.deepEqual(answers, [['go keeper', { succeeded: false, message: no }]]);
  add('answer', 'You hit the guard.', { to: 1 });
  await line.look();
  await typed[0];
  assert.deepEqual(answers[1], ['strike guard', { succeeded: true, message: 'You hit the guard.' }]);
});

test('an answer that is there before the number has come back is not lost', async () => {
  const { link, add } = game();
  const slow = {
    ...link,
    async execute(command) {
      const came = await link.execute(command);
      if (command.startsWith('words.type')) {
        add('answer', 'At once.', { to: JSON.parse(came.message).number });
        await new Promise((after) => setTimeout(after, 20));
      }
      return came;
    },
  };
  const line = new WordsLine(slow, () => {});
  const typed = line.type('help');
  await line.look();
  assert.deepEqual(await typed, { succeeded: true, message: 'At once.' });
});

test('a developer command is written down as one, given itself, and never typed as a player\'s line', async () => {
  const { link, asked } = game();
  const line = new WordsLine(link, () => {});
  assert.deepEqual(await line.type('scene.list'), { succeeded: true, message: 'room, village' });
  assert.deepEqual(asked, ['words.developer "scene.list"', 'scene.list']);
  assert.ok(isDeveloper(' scene.start raid') && !isDeveloper('wait 0.5') && !isDeveloper(''));
});

test('offers come first and say why they would be refused, and developer commands are marked', async () => {
  const { link } = game();
  const line = new WordsLine(link, () => {});
  assert.ok(await line.available());
  assert.deepEqual(await line.suggest('s'), [
    { line: 'strike guard', description: '1 m, ahead' },
    { line: 'strike wolf-1', description: 'last seen 5 s ago', refusal: "You don't see wolf-1 now." },
    { line: 'scene.list', description: 'Says which scenes there are.', label: 'developer' },
    { line: 'scene.start ', description: '<name> Starts a scene.', label: 'developer' },
  ]);
  assert.equal((await line.suggest('')).length, 2);
  // Its own commands are the page's business, and what is typed after a command stays.
  assert.ok((await line.suggest('words')).every((offer) => offer.label === undefined));
  assert.equal((await line.suggest('scene.start ra')).at(-1).line, 'scene.start ra');
});

test('a game that began anew, or a closed line, leaves nobody waiting', async () => {
  const played = game();
  const seen = [];
  const line = new WordsLine(played.link, (state) => seen.push(state.last));
  played.add('told', 'One.');
  played.add('told', 'Two.');
  await line.look();
  const typed = line.type('wait 9');
  await line.look();
  played.anew();
  await line.look();
  assert.deepEqual(await typed, { succeeded: false, message: 'The game began anew before that was done.' });
  assert.deepEqual(seen, [2, 3, 0]);
  const again = line.type('wait 9');
  await line.close();
  assert.deepEqual(await again, { succeeded: false, message: 'The line was closed.' });
});

test('whatever is typed arrives as it was', () => {
  assert.equal(quoted('note a "b" \\ c'), '"note a \\"b\\" \\\\ c"');
});

test('one sentence says what goes on', () => {
  const state = { open: true, atTheLine: true, last: 0, entries: [], waits: true, loads: false, played: 0 };
  assert.equal(standing(state), 'The world waits for you.');
  assert.equal(standing({ ...state, waits: false }), 'The world runs.');
  assert.equal(standing({ ...state, doing: 'go keeper' }), 'Under way: go keeper');
  assert.equal(standing({ ...state, loads: true, doing: 'go keeper' }), 'Something is loading, and no time passes.');
  const script = { line: 3, says: 'wait 1', of: 9, speed: 20, wrong: 0 };
  assert.equal(standing({ ...state, script }), 'Script, line 3 of 9, 20 times as fast: wait 1');
  assert.equal(standing({ ...state, script: { ...script, rests: 'Mark 1 is here.' } }), 'Script, line 3 of 9. Mark 1 is here.');
});

test('a page in the browser gives commands itself, and is asked whether it takes any', async () => {
  const host = { catalog: async () => { throw new Error('503'); }, execute: async () => { throw new Error('503'); } };
  assert.equal(linkHere(host), host);
  const { link, asked } = game();
  try {
    globalThis.rustyDebug = { execute: link.execute };
    const here = linkHere(host), line = new WordsLine(here, () => {});
    assert.equal(await line.available(), true);
    // Both only look.
    assert.deepEqual(asked.splice(0), ['menu.data ""', 'words.since 0']);
    assert.deepEqual([(await here.catalog()).commands.map((one) => one.name), (await here.execute('scene.list')).message], [['words.type'], 'room, village']);
    // What it hasn't been told of it doesn't offer.
    assert.deepEqual((await line.suggest('words')).map((one) => one.line), ['strike guard', 'strike wolf-1']);

    globalThis.rustyDebug = { execute: async () => ({ succeeded: false, message: 'Unknown.' }) };
    assert.equal(await new WordsLine(linkHere(host), () => {}).available(), false);

    // An Engine that can list them is believed.
    globalThis.rustyDebug = { execute: link.execute, catalog: link.catalog };
    assert.deepEqual((await linkHere(host).catalog()).commands.map((one) => one.name), ['scene.list', 'scene.start', 'words.type']);
  } finally {
    delete globalThis.rustyDebug;
  }
});
