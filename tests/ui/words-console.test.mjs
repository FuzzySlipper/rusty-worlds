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

/** A DOM stub with classList toggling and text nodes for testing unified lower-left text panel mode (no --live-debug). */
class UnifiedPart {
  hidden = false; textContent = ''; value = ''; tabIndex = 0; type = ''; autocomplete = ''; placeholder = '';
  children = []; parent = null; listeners = {}; attributes = {};
  scrollHeight = 400; scrollTop = 300; clientHeight = 100;
  constructor(document, tag = 'div') {
    this.ownerDocument = document;
    this.tagName = tag;
    const names = new Set();
    this.classList = {
      add: (...more) => { for (const n of more) names.add(n); },
      remove: (...more) => { for (const n of more) names.delete(n); },
      contains: (name) => names.has(name),
      toggle: (name, on) => (on === undefined ? (names.has(name) ? (names.delete(name), false) : (names.add(name), true)) : (on ? (names.add(name), true) : (names.delete(name), false))),
    };
    Object.defineProperty(this, 'className', {
      set: (text) => { names.clear(); for (const name of String(text).split(/\s+/).filter(Boolean)) names.add(name); },
      get: () => [...names].join(' '),
    });
  }
  get childElementCount() { return this.children.length; }
  get firstElementChild() { return this.children[0] ?? null; }
  append(...parts) { for (const part of parts) { if (part && typeof part === 'object') part.parent = this; this.children.push(part); } }
  replaceChildren(...parts) { this.children = []; this.append(...parts); }
  remove() { if (this.parent) this.parent.children = this.parent.children.filter((one) => one !== this); this.parent = null; }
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
  blur() {
    if (this.ownerDocument.activeElement === this) {
      this.ownerDocument.activeElement = null;
      this.send('focusout');
    }
  }
  closest() { for (let one = this; one; one = one.parent) if (one.attributes && 'data-rusty-ui-interactive' in one.attributes) return one; return null; }
  send(name, more = {}) {
    let stopped = false;
    const event = { target: this, defaultPrevented: false, repeat: false, preventDefault() { this.defaultPrevented = true; }, stopPropagation() { stopped = true; }, ...more };
    for (let one = this; one && !stopped; one = one.parent) for (const act of one.listeners[name] ?? []) act(event);
    return event;
  }
  find(name) {
    const mine = this.classList?.contains(name) ? [this] : [];
    const deeper = (this.children ?? []).flatMap((child) => (typeof child.find === 'function' ? child.find(name) : []));
    return [...mine, ...deeper];
  }
  fullText() {
    if (this.children.length === 0) return this.textContent;
    return this.children.map((c) => (typeof c.fullText === 'function' ? c.fullText() : c.textContent)).join('');
  }
}

function unifiedPage(moreOptions = {}) {
  const heard = {};
  let inputObserver = null;
  const document = {
    activeElement: null,
    hasFocus: () => true,
    createElement: (tag) => new UnifiedPart(document, tag),
    createTextNode: (text) => ({ textContent: text }),
    addEventListener: (name, act) => { heard[name] = act; },
    removeEventListener: (name) => { delete heard[name]; },
  };
  const root = new UnifiedPart(document), game = new UnifiedPart(document);
  root.append(game);
  game.focus();
  const asked = [], modes = [];
  const words = mountWordsConsole(root, {
    ask: (req) => asked.push(req),
    focusGame: (clicked) => { modes.push(clicked ? 'gameplay-click' : 'gameplay'); if (!clicked) game.focus(); },
    leaveGame: () => modes.push('interface'),
    input: { subscribe: (fn) => { inputObserver = fn; return () => { inputObserver = null; }; } },
    time: { runs: 'world runs', waits: 'world waits', pass: [{ label: 'One step', line: 'wait step' }] },
    ...moreOptions,
  });
  const section = root.find('worlds-words')[0];
  const happened = section.find('worlds-words__happened')[0];
  const input = section.find('worlds-words__input')[0];
  const offers = section.find('worlds-words__offers')[0];
  const facts = (over = {}) => ({
    generation: 1,
    last: 0,
    kept: 300,
    entries: [],
    open: false,
    atTheLine: false,
    waits: true,
    loads: false,
    doing: null,
    heldBy: null,
    script: null,
    offers: null,
    scroll: null,
    ...over,
  });
  return { words, section, happened, input, offers, asked, modes, facts, sendController: (fact) => inputObserver?.({ fact }) };
}

test('unified panel works without --live-debug: passive HUD, non-colour cues, leaveOut, quiet fade, and unlocked scroll', async () => {
  const { words, section, happened, asked, facts } = unifiedPage({ quietMs: 25, leaveOut: ['developer'] });
  assert.equal(section.hidden, true);
  assert.equal(section.classList.contains('passive'), true);

  words.show(facts({
    last: 7,
    entries: [
      { number: 1, kind: 'notice', text: 'Press ` for developer menu.', speaker: null, wrong: false },
      { number: 2, kind: 'speech', text: 'I saw the clerk leave.', speaker: 'Storekeeper', wrong: false },
      { number: 3, kind: 'deed', text: 'You pick up the lantern.', speaker: null, wrong: false },
      { number: 4, kind: 'refusal', text: 'Too far away.', speaker: null, wrong: true },
      { number: 5, kind: 'happened', text: 'Rain begins to fall.', speaker: null, wrong: false },
      { number: 6, kind: 'developer', text: 'jump.to inn', speaker: null, wrong: false },
      { number: 7, kind: 'typed', text: 'look', speaker: null, wrong: false },
    ],
  }));

  // Developer entry omitted; 6 rendered with non-colour markers, older lines dimmed.
  assert.equal(section.hidden, false);
  assert.equal(happened.children.length, 6);
  assert.equal(happened.children[0].fullText(), '—Press ` for developer menu.');
  assert.equal(happened.children[1].fullText(), 'Storekeeper:I saw the clerk leave.');
  assert.equal(happened.children[2].fullText(), '•You pick up the lantern.');
  assert.equal(happened.children[3].fullText(), '!Too far away.');
  assert.equal(happened.children[4].fullText(), 'Rain begins to fall.');
  assert.equal(happened.children[5].fullText(), '>look');
  assert.equal(happened.children[0].classList.contains('worlds-words__old'), true);
  assert.equal(happened.children[5].classList.contains('worlds-words__old'), false);
  assert.deepEqual(asked.splice(0), [{ act: 'have', generation: 1, last: 7, offerSeq: 0 }]);

  // Pointer unlock enables passive mouse scrolling.
  words.setUnlocked(true);
  assert.equal(section.classList.contains('unlocked'), true);

  // Quiet timer adds quiet class; a new entry wakes it immediately.
  await new Promise((r) => setTimeout(r, 40));
  assert.equal(section.classList.contains('quiet'), true);
  words.show(facts({
    last: 8,
    entries: [{ number: 8, kind: 'speech', text: 'Good morning.', speaker: 'Baker', wrong: false }],
  }));
  assert.equal(section.classList.contains('quiet'), false);

  // If facts arrive ahead of lastSeen with empty entries, page asks with want.
  words.show(facts({ last: 12, entries: [] }));
  assert.deepEqual(asked.at(-1), { act: 'want' });
  words.dispose();
});

test('unified panel expands without --live-debug, completes suggestions, recalls history, scrolls, and collapses on back()', async () => {
  const { words, section, happened, input, offers, asked, modes, facts, sendController } = unifiedPage({ quietMs: 0 });
  assert.equal(words.back(), false);

  await words.toggle();
  assert.equal(section.classList.contains('passive'), false);
  assert.equal(words.hasKeys(), true);
  assert.equal(modes.at(-1), 'interface');
  assert.ok(asked.some((r) => r.act === 'open'));
  assert.ok(asked.some((r) => r.act === 'suggest'));
  asked.length = 0;

  // Game sends suggestions; Tab fills the first offer.
  words.show(facts({
    open: true,
    atTheLine: true,
    offers: { seq: 1, items: [{ line: 'go inn', description: 'Walk to the inn', refusal: null }] },
  }));
  assert.equal(offers.hidden, false);
  input.send('keydown', { key: 'Tab' });
  assert.equal(input.value, 'go inn');
  assert.ok(asked.some((r) => r.act === 'suggest' && r.line === 'go inn'));
  asked.length = 0;

  // Submitting sends type intent and saves history; ArrowUp recalls it.
  section.find('worlds-words__send')[0].send('click');
  assert.ok(asked.some((r) => r.act === 'type' && r.line === 'go inn'));
  input.send('keydown', { key: 'ArrowUp' });
  assert.equal(input.value, 'go inn');

  // Scrolling via PageUp, controller button-12, and projection scroll pulse moves scrollTop.
  happened.scrollTop = 300;
  section.send('keydown', { key: 'PageUp' });
  assert.equal(happened.scrollTop, 180);
  sendController({ kind: 'controller-button', button: 'button-12', edge: 'pressed' });
  assert.equal(happened.scrollTop, 84);
  words.show(facts({ open: true, atTheLine: true, scroll: { seq: 1, lines: 2 } }));
  assert.equal(happened.scrollTop, 132);

  // Scrolled up when a new entry arrives shows unread indicator without yanking scrollTop to bottom.
  words.show(facts({
    open: true,
    atTheLine: true,
    last: 1,
    entries: [{ number: 1, kind: 'speech', text: 'Wait a moment.', speaker: 'Guard', wrong: false }],
  }));
  assert.equal(happened.scrollTop, 132);

  // back() collapses the line and returns keys to the game.
  asked.length = 0;
  assert.equal(words.back(), true);
  assert.equal(section.classList.contains('passive'), true);
  assert.equal(words.hasKeys(), false);
  assert.ok(asked.some((r) => r.act === 'close'));
  assert.equal(modes.at(-1), 'gameplay');
  words.dispose();
});

test('passive log keeps following new multiline answers after quiet mode shrinks its viewport, while respecting manual scrollback', async () => {
  const { words, section, happened, facts } = unifiedPage({ quietMs: 25 });
  const latestBtn = section.find('worlds-words__peek')[0].children[1];

  // Overflowing passive log at 9.5rem (~152px), pinned to the bottom.
  happened.scrollHeight = 500;
  happened.clientHeight = 152;
  happened.scrollTop = 348;
  words.show(facts({
    last: 5,
    entries: Array.from({ length: 5 }, (_, i) => ({ number: i + 1, kind: 'speech', text: `Earlier line ${i + 1}.`, speaker: 'Factor', wrong: false })),
  }));
  assert.equal(happened.scrollTop, 500);
  assert.equal(latestBtn.hidden, true);

  // Quiet period hits and CSS shrinks viewport to 4.5rem (~72px) without browser moving scrollTop to the new bottom.
  await new Promise((r) => setTimeout(r, 40));
  assert.equal(section.classList.contains('quiet'), true);
  happened.clientHeight = 72;
  happened.scrollTop = 348; // 500 - 348 - 72 = 80 >= 8, so naive isAtEnd() would be false!

  // A long multiline answer arrives after idle: must wake, follow to the new bottom, and NOT set unreadBelow / scrolled.
  happened.scrollHeight = 640;
  words.show(facts({
    last: 6,
    entries: [{ number: 6, kind: 'speech', text: 'Line one of a long answer.\nLine two of the answer.\nLine three of the answer.', speaker: 'Storekeeper', wrong: false }],
  }));
  assert.equal(section.classList.contains('quiet'), false);
  assert.equal(section.classList.contains('scrolled'), false);
  assert.equal(happened.scrollTop, 640);
  assert.equal(latestBtn.hidden, true);

  // Viewport grows back to 152px and fires transitionend: still pinned to bottom.
  happened.clientHeight = 152;
  happened.send('transitionend');
  assert.equal(happened.scrollTop, 640);

  // Intentional manual scrollback (clientHeight unchanged) stops auto-follow and shows unread indicator on new entries.
  happened.scrollTop = 100;
  happened.send('scroll');
  assert.equal(section.classList.contains('scrolled'), true);
  happened.scrollHeight = 720;
  words.show(facts({
    last: 7,
    entries: [{ number: 7, kind: 'speech', text: 'Another line while reading history.', speaker: 'Clerk', wrong: false }],
  }));
  assert.equal(happened.scrollTop, 100);
  assert.equal(latestBtn.hidden, false);

  // Clicking Latest resumes bottom-following.
  latestBtn.send('click');
  assert.equal(happened.scrollTop, 720);
  assert.equal(section.classList.contains('scrolled'), false);
  assert.equal(latestBtn.hidden, true);
  words.dispose();
});

test('an open screen covers the resting log: it keeps its place and what comes, shows both afterwards, and never hides the line', async () => {
  const { words, section, happened, facts } = unifiedPage({ quietMs: 25 });
  const line = (number) => ({ number, kind: 'happened', text: `Line ${number}.`, speaker: null, wrong: false });
  const seen = () => !(section.hidden || section.classList.contains('passive') && section.classList.contains('covered'));
  happened.scrollHeight = 500;
  happened.clientHeight = 152;
  words.show(facts({ last: 1, entries: [line(1)] }));
  assert.equal(seen(), true);

  words.setCovered(true);
  assert.equal(seen(), false);

  // Something comes while it is covered. That doesn't bring it back, and when the screen is gone it is as fresh as if it came then.
  words.show(facts({ last: 2, entries: [line(2)] }));
  assert.equal(seen(), false);
  await new Promise((r) => setTimeout(r, 40));
  assert.equal(section.classList.contains('quiet'), true);
  words.setCovered(false);
  assert.equal(seen(), true);
  assert.equal(section.classList.contains('quiet'), false);
  assert.equal(happened.children.length, 2);

  // Whoever has scrolled back is still there afterwards.
  happened.scrollTop = 100;
  happened.send('scroll');
  words.setCovered(true);
  words.show(facts({ last: 3, entries: [line(3)] }));
  words.setCovered(false);
  assert.equal(happened.scrollTop, 100);

  // The line in which one types lies over a screen, and closing it gives the screen the room again.
  words.setCovered(true);
  await words.toggle();
  assert.equal(seen(), true);
  words.back();
  assert.equal(seen(), false);
  words.dispose();
});
