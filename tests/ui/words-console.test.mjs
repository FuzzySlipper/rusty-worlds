import assert from 'node:assert/strict';
import test from 'node:test';
import { mountWordsConsole } from '../../local/ui/words-console.js';

/** As much of a browser's document as the console touches: what is in what, who has the keys, and events that go up. */
class Part {
  hidden = false; textContent = ''; tabIndex = 0; type = ''; children = []; parent = null; listeners = {}; attributes = {};
  scrollHeight = 0; scrollTop = 0; clientHeight = 0;
  classList = { add: () => {} };
  constructor(document) { this.ownerDocument = document; }
  get childElementCount() { return this.children.length; }
  get firstElementChild() { return this.children[0] ?? null; }
  append(...parts) { for (const part of parts) { part.parent = this; this.children.push(part); } }
  remove() { this.parent.children = this.parent.children.filter((one) => one !== this); }
  setAttribute(name, value) { this.attributes[name] = value; }
  addEventListener(name, act) { (this.listeners[name] ??= []).push(act); }
  contains(other) { for (let one = other; one; one = one.parent) if (one === this) return true; return false; }
  focus() {
    const before = this.ownerDocument.activeElement;
    if (before === this) return;
    this.ownerDocument.activeElement = this;
    before?.send('focusout');
    this.send('focusin');
  }
  closest() { for (let one = this; one; one = one.parent) if ('data-rusty-ui-interactive' in one.attributes) return one; return null; }
  send(name, more = {}) {
    const event = { target: this, preventDefault() {}, stopPropagation() {}, ...more };
    for (let one = this; one; one = one.parent) for (const act of one.listeners[name] ?? []) act(event);
  }
}

/** A page with a game under it that answers when it is let. */
async function page(use, { menu = false } = {}) {
  const heard = {};
  const document = {
    activeElement: null, hasFocus: () => true, createElement: () => new Part(document),
    addEventListener: (name, act) => { heard[name] = act; }, removeEventListener: (name) => { delete heard[name]; },
  };
  const root = new Part(document), game = new Part(document), input = new Part(document), other = new Part(document);
  other.setAttribute('data-rusty-ui-interactive', '');
  root.append(game, other);
  game.focus();
  let open = false, held = Promise.resolve(), fails = false;
  const asked = [], entries = [];
  let refreshed = 0, console;
  const link = {
    async catalog() {
      await held;
      if (fails) throw new Error('The game is gone.');
      return { available: true, commands: [{ name: 'words.type', description: '', parameters: [] }] };
    },
    async execute(command) {
      await held;
      asked.push(command);
      if (command === 'words.open') open = true;
      if (command === 'words.close') open = false;
      if (command.startsWith('words.type')) {
        const number = entries.length + 1;
        entries.push({ number, kind: 'typed', says: command }, { number: number + 1, kind: 'answer', says: 'Done.', to: number });
        return { succeeded: true, message: JSON.stringify({ number }) };
      }
      const seen = command.startsWith('words.since') ? Number(command.split(' ')[1]) : null;
      return { succeeded: true, message: seen === null ? '' : JSON.stringify({ open, atTheLine: true, last: entries.length, waits: true, loads: false, played: 0, entries: entries.slice(seen) }) };
    },
  };
  // With the Engine's options menu the game is told who has the keys, and that menu opens when the game loses them untold.
  let mode = 'gameplay';
  const menus = [];
  game.addEventListener('focusout', () => { if (menu && mode === 'gameplay') menus.push('opened'); });
  const words = mountWordsConsole(root, {
    link,
    // A click is answered by the Engine, which asks for the pointer itself.
    focusGame: (clicked) => { mode = 'gameplay'; if (!clicked) game.focus(); },
    ...(menu ? { leaveGame: () => { mode = 'interface'; } } : {}),
    mountPanel: async (host, options) => {
      console = options;
      host.append(input);
      return { focus: () => input.focus(), refreshSuggestions() { refreshed++; }, dispose() {} };
    },
    time: { runs: 'world runs', waits: 'world waits', pass: [{ label: 'One step', line: 'wait step' }] },
  });
  const [, , , section] = root.children;
  const settle = () => new Promise((done) => setTimeout(done, 20));
  try {
    await use({
      words, game, input, section, asked, settle,
      other, menus, mode: () => mode,
      toGame: () => { mode = 'gameplay'; game.focus(); },
      click: (what) => { heard.pointerdown?.({ target: what }); if (what === game && mode === 'gameplay') game.focus(); },
      hasKeys: (who) => document.activeElement === who,
      isOpen: () => open,
      fromOutside: (so) => { open = so; },
      fails: (so) => { fails = so; },
      type: (line) => console.transport.execute(line),
      refreshed: () => refreshed,
      /** The game is slow from here until what comes back is called. */
      slow() { let go; held = new Promise((done) => { go = done; }); return go; },
    });
  } finally {
    words.dispose();
  }
}

test('opening takes the keys, and closing gives them back to the game', () => page(async ({ words, game, input, section, hasKeys, isOpen }) => {
  assert.equal(section.hidden, true);
  await words.toggle();
  assert.ok(isOpen() && !section.hidden && hasKeys(input));
  await words.toggle();
  assert.ok(!isOpen() && section.hidden && hasKeys(game));
}));

test('the game is told first who has the keys, so that nothing opens because it lost them', () => page(async ({ words, game, input, other, menus, mode, click, hasKeys, settle }) => {
  await words.toggle();
  assert.deepEqual([mode(), hasKeys(input), menus], ['interface', true, []]);
  // A click on another screen over the game leaves them where they are, and one into the game brings them back there.
  click(other);
  click(input);
  assert.equal(mode(), 'interface');
  click(game);
  assert.ok(mode() === 'gameplay' && hasKeys(game));
  await settle();
  await words.toggle();
  assert.deepEqual([mode(), hasKeys(input), menus], ['interface', true, []]);
  // So does leaving the line without a click.
  game.focus();
  await settle();
  assert.equal(mode(), 'gameplay');
  await words.toggle();
  await words.toggle();
  assert.deepEqual([mode(), hasKeys(game), menus], ['gameplay', true, []]);
}, { menu: true }));

test('another screen that has the keys gives them back itself, and whoever comes back to the line takes them anew', () => page(async ({ words, game, input, other, mode, toGame, hasKeys, settle }) => {
  await words.toggle();
  other.focus();
  await settle();
  assert.equal(mode(), 'interface');
  toGame();
  await settle();
  input.focus();
  assert.deepEqual([mode(), hasKeys(input)], ['interface', true]);
  await words.toggle();
  assert.deepEqual([mode(), hasKeys(game)], ['gameplay', true]);
}, { menu: true }));

test('Escape closes it', () => page(async ({ words, game, input, section, hasKeys, isOpen, settle }) => {
  await words.toggle();
  input.send('keydown', { key: 'Escape' });
  await settle();
  assert.ok(!isOpen() && section.hidden && hasKeys(game));
}));

test('whoever has gone back into the game keeps the keys when it is closed, and the key brings them back to the line', () => page(async ({ words, game, input, section, asked, hasKeys, fromOutside, settle }) => {
  await words.toggle();
  game.focus();
  await settle();
  assert.equal(asked.includes('words.at-the-line false'), true);
  await words.toggle();
  assert.ok(!section.hidden && hasKeys(input));
  // Closed by somebody else, with the keys at the line: the game gets them. It notices by looking.
  fromOutside(false);
  await new Promise((done) => setTimeout(done, 250));
  assert.ok(section.hidden && hasKeys(game));
}));

test('one that somebody opens from outside is shown', () => page(async ({ words, section, fromOutside, settle }) => {
  words.follow(false);
  fromOutside(true);
  words.follow(true);
  await settle();
  assert.equal(section.hidden, false);
}));

test('late news of the game neither opens what was closed nor hides what was opened', () => page(async ({ words, section, isOpen, slow, settle }) => {
  await words.toggle();
  const go = slow();
  const closing = words.toggle();
  // The game says only now that it was opened.
  words.follow(true);
  go();
  await closing;
  await settle();
  assert.ok(section.hidden && !isOpen());
  await words.toggle();
  // And only now that it was closed.
  words.follow(false);
  await settle();
  assert.ok(!section.hidden && isOpen());
}));

test('however quickly the key is pressed, the page and the game end up the same', async () => {
  for (const presses of [2, 3, 10, 11]) await page(async ({ words, game, input, section, hasKeys, isOpen, slow, settle }) => {
    for (const waits of [false, true]) {
      const go = slow();
      for (let i = 0; i < presses; i++) {
        void words.toggle();
        if (waits) await new Promise((done) => setTimeout(done, 1));
        // The game says that it is open in the middle of it.
        words.follow(i % 4 < 2);
      }
      go();
      await settle();
      const open = presses % 2 === 1;
      assert.deepEqual([isOpen(), !section.hidden, hasKeys(open ? input : game)], [open, open, true], `${presses} presses`);
      if (open) await words.toggle();
      await settle();
      assert.ok(!isOpen() && section.hidden && hasKeys(game));
    }
  });
});

test('a game that is gone says so, and the key works again once it is back', () => page(async ({ words, section, fails, isOpen }) => {
  fails(true);
  await words.toggle();
  assert.equal(section.children[1].children.at(-1).textContent, 'The game is gone.');
  await words.toggle();
  assert.equal(section.hidden, true);
  fails(false);
  await words.toggle();
  assert.ok(isOpen() && !section.hidden);
}));

test('what fits is asked again once a line has its answer', () => page(async ({ words, type, refreshed, settle }) => {
  await words.toggle();
  await settle();
  const before = refreshed();
  assert.equal((await type('deal barrel')).message, 'Done.');
  await settle();
  assert.ok(refreshed() > before);
}));

test('a button for time leaves the keys where they are', () => page(async ({ words, input, section, asked, hasKeys, settle }) => {
  await words.toggle();
  let kept = false;
  const step = section.children[1].children.find((one) => one.textContent === 'One step');
  step.send('mousedown', { preventDefault: () => { kept = true; } });
  step.send('click');
  await settle();
  assert.ok(kept && hasKeys(input) && asked.includes('words.type "wait step"'));
}));
