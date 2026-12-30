import assert from 'node:assert/strict';
import test from 'node:test';
import { fitting, mountDeveloperMenu } from '../../local/ui/worlds-developer.js';
import { page } from './part.mjs';

const settled = () => new Promise((done) => setTimeout(done, 5));
const scenes = (now) => [
  { kind: 'says', text: `You are in the ${now}.` },
  { kind: 'button', text: 'Again', command: 'words.do restart', whyNot: null },
  ...['room', 'inn'].map((name) => ({ kind: 'row', text: name, about: '', isNow: name === now, choices: [{ label: 'Start', command: `scene.start ${name}` }] })),
];

/** A game with two pages, and a shell that shows the first panel. */
function menu(more = {}) {
  const around = page(), asked = [], keys = [];
  const game = { pages: [{ name: 'scenes', title: 'Scenes' }, { name: 'time', title: 'Time' }], lines: { scenes: scenes('room'), time: [] }, answer: () => ({ succeeded: true, message: 'Well.' }), ...more };
  const link = {
    catalog: async () => ({ available: true, commands: [{ name: 'menu.data', description: '', parameters: [] }] }),
    execute: async (command) => {
      if (!command.startsWith('menu.data ')) {
        asked.push(command);
        return game.answer(command);
      }
      const name = JSON.parse(command.slice(10)), found = game.pages.some((one) => one.name === name) ? name : game.pages[0].name;
      return { succeeded: true, message: JSON.stringify({ pages: game.pages, page: found, lines: game.lines[found] }) };
    },
  };
  const shells = [];
  const it = mountDeveloperMenu(around.root, {
    link: more.link ?? link,
    mountConsole: async () => ({ dispose() {} }),
    focusGame: (clicked) => keys.push(clicked ? 'game, by a click' : 'game'),
    leaveGame: () => keys.push('page'),
    mountShell(host, options) {
      let mounted = null;
      const shell = {
        get isOpen() { return mounted !== null; },
        async open() { shell.slot = around.document.createElement('section'); host.append(shell.slot); mounted = options.panels[0].mount(shell.slot); },
        close() { mounted.dispose(); shell.slot.remove(); mounted = null; options.onClose(); },
        dispose() { if (mounted) shell.close(); },
      };
      shells.push(shell);
      return shell;
    },
  });
  const all = (name) => around.root.find(`worlds-developer__${name}`);
  const inside = (part) => [part, ...part.children.flatMap(inside)];
  const button = (text, from = around.root) => inside(from).find((part) => part.textContent === text && part.listeners.click);
  return { ...around, it, game, asked, keys, all, inside, button, shells };
}

test('a page shows what the game says, and each thing on it is a command', async () => {
  const { it, game, asked, all, button, keys } = menu();
  await it.toggle();
  await settled();
  assert.deepEqual([keys, it.hasKeys()], [['page'], true]);
  assert.deepEqual([all('says')[0].textContent, all('row').map((row) => row.classList.contains('now'))], ['You are in the room.', [true, false]]);

  const [, inn] = all('row');
  game.lines.scenes = scenes('inn');
  button('Start', inn).send('click');
  await settled();
  // The script is told of a developer's command first, and not of what the player could do.
  assert.deepEqual(asked.splice(0), ['words.developer "scene.start inn"', 'scene.start inn']);
  assert.deepEqual([all('says')[0].textContent, all('answer')[0].textContent, all('row')[1] === inn, inn.classList.contains('now')], ['You are in the inn.', 'Well.', true, true]);
  game.answer = () => ({ succeeded: false, message: 'Not now.' });
  button('Again').send('click');
  await settled();
  assert.deepEqual([asked.splice(0), all('answer')[0].textContent, all('answer')[0].classList.contains('wrong')], [['words.do restart'], 'Not now.', true]);
  it.dispose();
});

test('a picture is shown as an image, and is drawn again only when it is another one', async () => {
  const { it, game, all, button } = menu();
  const picture = (svg) => [{ kind: 'picture', text: 'The village', svg }, { kind: 'button', text: 'Again', command: 'words.do restart', whyNot: null }];
  game.lines.scenes = picture('<svg fill="#fff"/>');
  await it.toggle();
  await settled();
  const [image] = all('picture');
  assert.deepEqual([image.alt, image.src], ['The village', 'data:image/svg+xml;charset=utf-8,%3Csvg%20fill%3D%22%23fff%22%2F%3E']);
  image.src = 'as it was';
  button('Again').send('click');
  await settled();
  assert.equal(all('picture')[0].src, 'as it was');
  game.lines.scenes = picture('<svg/>');
  button('Again').send('click');
  await settled();
  assert.deepEqual([all('picture')[0] === image, image.src], [true, 'data:image/svg+xml;charset=utf-8,%3Csvg%2F%3E']);
  it.dispose();
});

test('boxes, sliders and lines to type in say what they were set to', async () => {
  const time = (more = {}) => [
    { kind: 'switch', text: 'Wait', isOn: false, on: 'words.do "world waits"', off: 'words.do "world runs"' },
    { kind: 'slider', text: 'Hour', command: 'words.do "hour {value}"', value: 9, least: 0, most: 24, step: .5, unit: 'h', ...more },
    { kind: 'ask', text: 'Go to', command: 'words.do {value}', numbers: false },
    { kind: 'choice', text: 'Speed', now: 'slow', choices: [{ label: 'slow', command: 'words.do slow' }, { label: 'fast', command: 'words.do fast' }] },
    { kind: 'button', text: 'Rain', command: 'words.do rain', whyNot: 'It rains already.' },
  ];
  const { it, game, asked, all, inside, button } = menu();
  game.lines.time = time();
  await it.toggle();
  await settled();
  button('Time').send('click');
  await settled();
  const [box] = inside(all('switch')[0]).filter((part) => part.type === 'checkbox'), bar = inside(all('slider')[0]).find((part) => part.type === 'range'), text = inside(all('ask')[0]).find((part) => part.type === 'text');
  box.checked = true;
  box.send('change');
  await settled();
  // The game didn't do it, so the box goes back.
  assert.equal(box.checked, false);
  bar.value = '21.5';
  bar.send('input');
  button('Scenes');
  await settled();
  bar.send('change');
  text.value = ' the "old" inn ';
  text.send('keydown', { key: 'Enter' });
  button('fast').send('click');
  await settled();
  assert.deepEqual(asked.splice(0), ['words.do "world waits"', 'words.do "hour 21.5"', 'words.do "the \\"old\\" inn"', 'words.do fast']);
  assert.deepEqual([bar.value, button('slow').classList.contains('now'), button('Rain').disabled, button('Rain').title], ['9', true, true, 'It rains already.']);
  it.dispose();
});

test('nobody loses the line they type in when others come and go', async () => {
  const { it, game, all, button } = menu();
  const near = (...names) => [{ kind: 'button', text: `${names.length} near`, command: 'words.do x', whyNot: null }, { kind: 'ask', text: 'Go to', command: 'words.do {value}', numbers: false }, ...names.map((text) => ({ kind: 'row', text, about: '', isNow: false, choices: [] }))];
  game.lines.time = near('cart', 'door');
  await it.toggle();
  await settled();
  button('Time').send('click');
  await settled();
  const [line] = all('ask'), door = all('row')[1];
  game.lines.time = near('bench', 'door', 'inn');
  button('2 near').send('click');
  await settled();
  assert.deepEqual([all('title').map((one) => one.textContent), all('page')[0].children.indexOf(line)], [['bench', 'door', 'inn'], 1]);
  assert.deepEqual([all('ask')[0] === line, line.moved, door.moved], [true, 1, 1]);
  it.dispose();
});

test('it opens on the page it had, and with its scene a page goes', async () => {
  const { it, game, all, button, keys, shells, document } = menu();
  game.lines.time = [{ kind: 'says', text: 'It is nine.' }];
  await it.toggle();
  await settled();
  button('Time').send('click');
  await settled();
  await it.toggle();
  assert.deepEqual([shells[0].isOpen, keys.splice(0)], [false, ['page', 'game']]);
  await it.toggle();
  await settled();
  assert.equal(all('says')[0].textContent, 'It is nine.');
  // Whoever clicks into the game plays on beside it, and the key brings them back before it closes it.
  document.listeners.pointerdown({ target: document.createElement('canvas') });
  assert.deepEqual([keys.splice(0), it.hasKeys(), shells[0].isOpen], [['page', 'game, by a click'], false, true]);
  await it.toggle();
  assert.deepEqual([keys.splice(0), it.hasKeys(), shells[0].isOpen], [['page'], true, true]);
  game.pages = game.pages.slice(0, 1);
  button('Time').send('click');
  await settled();
  assert.equal(all('says')[0].textContent, 'You are in the room.');
  // Another screen's Escape is its own. With the cursor nowhere it is the menu's.
  const other = document.createElement('div');
  other.setAttribute('data-rusty-ui-interactive', '');
  const escape = { key: 'Escape', preventDefault() {}, stopPropagation() {} };
  document.listeners.pointerdown({ target: other });
  document.listeners.keydown({ ...escape, target: other });
  assert.deepEqual([keys, shells[0].isOpen], [[], true]);
  document.listeners.keydown({ ...escape, target: document.createElement('body') });
  assert.deepEqual([keys, shells[0].isOpen], [['game'], false]);
  it.dispose();
});

test('a game that takes no commands says so and opens nothing', async () => {
  const { it, keys, shells, all } = menu({ link: { catalog: async () => ({ available: false, commands: [] }), execute: () => assert.fail() } });
  await it.toggle();
  assert.deepEqual([keys, shells, all('note')[0].hidden], [[], [], false]);
  assert.match(all('note')[0].textContent, /--live-debug/);
  it.dispose();
});

test('the console offers what fits, by name first', () => {
  const commands = ['jump.to', 'people.list', 'time.speed'].map((name) => ({ name, description: name === 'time.speed' ? 'How fast people go.' : '', parameters: [] }));
  const names = (line) => fitting(commands, line).map(({ name }) => name);
  assert.deepEqual([names(''), names('peo'), names('LIST'), names('jump.to inn'), names('jump. x')], [[], ['people.list', 'time.speed'], ['people.list'], ['jump.to'], []]);
});

test('it has the cursor back when another screen over it closes, and only while the keys are its own', async () => {
  const { it, keys, shells, document } = menu();
  assert.equal(it.takesBack(), false);
  await it.toggle();
  await settled();
  const host = shells[0].slot.parentElement, line = document.createElement('input');
  line.setAttribute('data-rusty-ui-interactive', '');
  // The line to type in was opened over it. Its key brings them back before it closes it.
  host.focused = false;
  document.activeElement = line;
  await it.toggle();
  assert.deepEqual([host.focused, shells[0].isOpen, keys.splice(0)], [true, true, ['page']]);
  host.focused = false;
  assert.deepEqual([it.takesBack(), host.focused, it.hasKeys(), keys], [true, true, true, []]);
  document.activeElement = host;
  document.listeners.pointerdown({ target: document.createElement('canvas') });
  assert.deepEqual([it.takesBack(), it.hasKeys(), keys.splice(0)], [false, false, ['game, by a click']]);
  it.dispose();
});

test('with only the mouse in hand one opens it, closes it and opens it again, while the pointer is free', async () => {
  const { it, keys, shells, document, all, root } = menu();
  await settled();
  const [opener] = all('opener'), host = root.children.find((part) => part.classList.contains('worlds-developer'));
  assert.deepEqual([opener.hidden, shells.length], [false, 0]);
  opener.send('click');
  await settled();
  assert.deepEqual([opener.hidden, shells[0].isOpen, keys.splice(0)], [true, true, ['page']]);
  // Closed with the shell's own button. The game gets the keys, but not the pointer.
  document.listeners.pointerdown({ target: host });
  shells[0].close();
  assert.deepEqual([opener.hidden, keys.splice(0)], [false, ['game, by a click']]);
  document.pointerLockElement = {};
  document.listeners.pointerlockchange();
  assert.equal(opener.hidden, true);
  document.pointerLockElement = null;
  document.listeners.pointerlockchange();
  assert.equal(opener.hidden, false);
  // With the key one goes straight back into the game.
  await it.toggle();
  document.listeners.keydown({ key: '`', target: host });
  await it.toggle();
  assert.deepEqual(keys, ['page', 'game']);
  it.dispose();
  assert.equal(all('opener').length, 0);
});

test('a game that takes no commands has no button for it', async () => {
  const { it, all } = menu({ link: { catalog: async () => ({ available: false, commands: [] }), execute: async () => { throw new Error('No.'); } } });
  await settled();
  assert.equal(all('opener')[0].hidden, true);
  it.dispose();
});

test('a panel line renders heading and lines in place and close() closes the menu cleanly', async () => {
  const { it, game, all, button, shells, document } = menu();
  try {
    game.lines.scenes = [
      { kind: 'panel', text: 'How to play now — street (keyboard & mouse, walking)', lines: ['WASD: walk.', 'E: use.'] },
      { kind: 'button', text: 'Again', command: 'words.do restart', whyNot: null },
    ];
    await it.toggle();
    await settled();
    const [panel] = all('panel');
    assert.equal(panel.children[0].textContent, 'How to play now — street (keyboard & mouse, walking)');
    assert.deepEqual(panel.children[1].children.map((one) => one.textContent), ['WASD: walk.', 'E: use.']);

    // Updating panel keeps the same DOM node and reflects live mode changes.
    game.lines.scenes = [
      { kind: 'panel', text: 'How to play now — street (controller, flying)', lines: ['Left stick: fly.'] },
      { kind: 'button', text: 'Again', command: 'words.do restart', whyNot: null },
    ];
    button('Again').send('click');
    await settled();
    assert.equal(all('panel')[0], panel);
    assert.equal(panel.children[0].textContent, 'How to play now — street (controller, flying)');
    assert.deepEqual(panel.children[1].children.map((one) => one.textContent), ['Left stick: fly.']);

    // Repeated Escape does not close it; close() does.
    document.listeners.keydown({ key: 'Escape', repeat: true, target: document.createElement('body'), preventDefault() {}, stopPropagation() {} });
    assert.equal(it.isOpen(), true);
    assert.equal(shells[0].isOpen, true);
    assert.equal(it.close(), true);
    assert.equal(it.isOpen(), false);
    assert.equal(shells[0].isOpen, false);
    assert.equal(it.close(), false);
  } finally {
    it.dispose();
  }
});
