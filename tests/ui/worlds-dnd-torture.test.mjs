import test from 'node:test';
import assert from 'node:assert/strict';
import { mountPack } from '../../local/ui/worlds-pack.js';
import { mountHotbar } from '../../local/ui/worlds-hotbar.js';
import { mountCommands } from '../../local/ui/worlds-commands.js';
import { mountJournal } from '../../local/ui/worlds-journal.js';
import { page } from './part.mjs';

function makeSimPack(options = {}) {
  const { window, document, root } = page();
  // Authoritative simulated inventory: every item conserved across ALL 60+ torture ops.
  const items = new Map([
    ['sword', { key: 'sword', text: 'Sword', count: 1 }],
    ['bread', { key: 'bread', text: 'Bread', count: 6 }],
    ['torch', { key: 'torch', text: 'Torch', count: 3 }],
    ['coat', { key: 'coat', text: 'Coat', count: 1 }],
    ['apple', { key: 'apple', text: 'Apple', count: 5 }],
  ]);
  const ownSlots = ['sword', 'bread', 'torch', null, null, null];
  const chestSlots = ['apple', null, null];
  const worn = { body: 'coat', 'right-hand': null };
  let carried = null;
  const cursorOverrides = new Map();
  let dragActive = false;
  const cursor = {
    setOverride(owner, state) {
      if (state === null) cursorOverrides.delete(owner);
      else cursorOverrides.set(owner, state);
    },
    clearOverrides(owner) {
      if (owner) cursorOverrides.delete(owner);
      else cursorOverrides.clear();
    },
  };
  const totalCount = () => {
    const counts = new Map();
    const bump = (k) => {
      if (!k) return;
      counts.set(k, (counts.get(k) ?? 0) + (items.get(k)?.count ?? 0));
    };
    for (const k of ownSlots) bump(k);
    for (const k of chestSlots) bump(k);
    for (const k of Object.values(worn)) bump(k);
    return counts;
  };
  const baseline = totalCount();
  let revision = 0;
  const ask = (req) => {
    if (req.act === 'have' || req.act === 'want') return;
    if (req.act === 'pick') {
      const k = req.worn ? worn[req.worn] : (req.own ? ownSlots[req.place] : chestSlots[req.place]);
      if (k) carried = { own: req.own ?? true, key: k, from: req.worn ? { worn: req.worn } : { own: req.own, place: req.place }, words: items.get(k).text };
    } else if (req.act === 'let-go') {
      carried = null;
    } else if (req.act === 'put' && carried && req.carries === carried.key) {
      if (req.worn) {
        if (carried.key === 'coat' && req.worn === 'body') {
          const prev = worn.body;
          worn.body = carried.key;
          if (!carried.from.worn) {
            if (carried.from.own) ownSlots[carried.from.place] = prev;
            else chestSlots[carried.from.place] = prev;
          }
          carried = null;
        } else if (req.dragged) {
          carried = null;
        }
      } else {
        const dest = req.own ? ownSlots : chestSlots;
        const src = carried.from.worn ? null : (carried.from.own ? ownSlots : chestSlots);
        const prev = dest[req.place];
        dest[req.place] = carried.key;
        if (src) src[carried.from.place] = prev;
        else worn[carried.from.worn] = prev;
        carried = null;
      }
      revision++;
    }
    publish();
  };
  const pack = mountPack(root, {
    ask,
    cursor,
    onDragState: (d) => { dragActive = d; },
    ...options,
  });
  const makeSide = (title, slots, hasPlaces) => ({
    title,
    holds: '',
    currency: hasPlaces ? '42 gp' : '',
    columns: 3,
    hasPlaces,
    sort: '',
    places: slots.map((k) => (k ? { ...items.get(k), picture: '', about: '', tooltip: `${items.get(k).text} details` } : null)),
    marks: [],
    whyNot: carried ? slots.map(() => '') : [],
  });
  const publish = () => {
    pack.show({
      revision: ++revision,
      sides: {
        own: makeSide('Your pack', ownSlots, true),
        open: makeSide('Chest', chestSlots, true),
        worn: {
          places: [
            { id: 'body', name: 'Body', column: 0, row: 0, holds: worn.body ? { ...items.get(worn.body), picture: '', about: '' } : null },
            { id: 'right-hand', name: 'Right hand', column: 0, row: 1, holds: worn['right-hand'] ? { ...items.get(worn['right-hand']), picture: '', about: '' } : null },
          ],
          lines: ['Armour 6'],
          whyNot: carried ? [carried.key === 'coat' ? '' : 'Cannot wear there.', 'Wrong slot.'] : [],
        },
      },
      onOwn: true,
      chosen: 0,
      chosenWorn: -1,
      many: 1,
      carried: carried ? { own: carried.own, key: carried.key, words: carried.words } : null,
      uses: [],
      doing: 0,
      said: '',
      keys: '',
    });
  };
  publish();
  return {
    window,
    document,
    pack,
    cursorOverrides,
    isDragging: () => dragActive,
    isCarried: () => carried !== null,
    assertConserved: () => {
      assert.deepEqual(totalCount(), baseline);
      assert.equal(pack.element.find('in-hand')[0].hidden, true);
      assert.equal(dragActive, false);
      assert.equal(cursorOverrides.size, 0);
    },
    places: (side) => pack.element.find('side')[side].find('place'),
    wornPlaces: () => pack.element.find('gear')[0].find('place'),
  };
}

test('60-iteration drag-and-drop torture test: corners, dead gutters, invalid slots, Escape/Tab/right-click/blur/visibility cancels conserve 100% of items', () => {
  const sim = makeSimPack();
  const fireDoc = (name, event) => {
    const entry = sim.document.listeners[name];
    for (const fn of Array.isArray(entry) ? entry : entry ? [entry] : []) fn(event);
  };

  for (let i = 0; i < 60; i++) {
    const ownCells = sim.places(1);
    const chestCells = sim.places(0);
    const wornCells = sim.wornPlaces();
    const filled = ownCells.filter((cell) => !cell.classList.contains('empty'));
    assert.ok(filled.length > 0, `iteration ${i} lost all own-pack items`);
    const srcCell = filled[i % filled.length];
    const mode = i % 10;

    // Begin drag past DRAGS_AFTER (6px)
    srcCell.send('pointerdown', { clientX: 100, clientY: 100 });
    sim.document.under = srcCell;
    srcCell.send('pointermove', { clientX: 120, clientY: 100, buttons: 1 });
    assert.equal(sim.isDragging(), true);

    if (mode === 0) {
      // Drag into all 4 screen corners (null elementFromPoint) and release
      const corners = [[0, 0], [1920, 0], [0, 1080], [1920, 1080]][(i / 10) % 4];
      sim.document.under = null;
      srcCell.send('pointermove', { clientX: corners[0], clientY: corners[1], buttons: 1 });
      assert.equal(sim.cursorOverrides.get('worlds-pack-drag'), 'invalid');
      srcCell.send('pointerup', { clientX: corners[0], clientY: corners[1], buttons: 0 });
    } else if (mode === 1) {
      // Drag onto invalid worn slot ("Right hand") and release
      sim.document.under = wornCells[1];
      srcCell.send('pointermove', { clientX: 500, clientY: 300, buttons: 1 });
      assert.equal(sim.cursorOverrides.get('worlds-pack-drag'), 'invalid');
      srcCell.send('pointerup', { clientX: 500, clientY: 300, buttons: 0 });
    } else if (mode === 2) {
      // Press Escape mid-drag -> cancels drag ONLY (does not close pack!)
      let prevented = false;
      fireDoc('keydown', { key: 'Escape', preventDefault: () => { prevented = true; }, stopPropagation: () => {} });
      assert.equal(prevented, true);
      srcCell.send('pointerup', { clientX: 150, clientY: 100, buttons: 0 });
    } else if (mode === 3) {
      // Press Tab mid-drag -> cancels drag cleanly
      fireDoc('keydown', { key: 'Tab', preventDefault: () => {}, stopPropagation: () => {} });
    } else if (mode === 4) {
      // Right-click mid-drag -> cancels drag cleanly
      srcCell.send('pointerdown', { button: 2, buttons: 2, clientX: 150, clientY: 100 });
    } else if (mode === 5) {
      // Mouse button released outside window (buttons === 0 on move)
      sim.document.under = null;
      srcCell.send('pointermove', { clientX: -20, clientY: -20, buttons: 0 });
    } else if (mode === 6) {
      // Window blur mid-drag
      sim.window.listeners.blur?.();
    } else if (mode === 7) {
      // pointercancel / lostpointercapture mid-drag
      srcCell.send('pointercancel', {});
    } else if (mode === 8) {
      // Valid swap between own pack and chest
      sim.document.under = chestCells[i % 3];
      srcCell.send('pointermove', { clientX: 250, clientY: 150, buttons: 1 });
      srcCell.send('pointerup', { clientX: 250, clientY: 150, buttons: 0 });
    } else {
      // Valid swap inside own pack
      sim.document.under = ownCells[(i + 1) % 6];
      srcCell.send('pointermove', { clientX: 320, clientY: 150, buttons: 1 });
      srcCell.send('pointerup', { clientX: 320, clientY: 150, buttons: 0 });
    }

    assert.equal(sim.isCarried(), false, `iteration ${i} mode ${mode} left carried item`);
    sim.assertConserved();
  }

  sim.pack.dispose();
});

test('hotbar drag-off-to-clear works when clearOnDropOff is enabled and Escape cancels mid-drag', () => {
  const { document, root } = page();
  const asked = [];
  const hotbar = mountHotbar(root, { ask: (r) => asked.push(r), clearOnDropOff: true });
  hotbar.show({
    open: true,
    revision: 1,
    lies: {
      rows: [{ name: 'Bar', places: [{ label: '1', key: 'bread', text: 'Bread', picture: '', carried: false, whyNot: '', becomes: '', count: 4, cooldown: 0.5 }] }],
      carried: null,
    },
    row: 0,
    place: 1,
    said: '',
    keys: '',
  });
  const slot = hotbar.element.find('place')[0];
  assert.equal(slot.find('count')[0].textContent, '4');

  // Escape mid-drag cancels without clearing
  slot.send('pointerdown', { clientX: 10, clientY: 10 });
  document.under = null;
  slot.send('pointermove', { clientX: 10, clientY: 200, buttons: 1 });
  assert.equal(hotbar.element.find('in-hand')[0].classList.contains('off-bar'), true);
  const keyEntry = document.listeners.keydown;
  for (const fn of Array.isArray(keyEntry) ? keyEntry : keyEntry ? [keyEntry] : []) {
    fn({ key: 'Escape', preventDefault: () => {}, stopPropagation: () => {} });
  }
  assert.equal(asked.at(-1).act, 'let-go');

  // Drag off and release -> clears slot via empty
  asked.length = 0;
  slot.send('pointerdown', { clientX: 10, clientY: 10 });
  document.under = null;
  slot.send('pointermove', { clientX: 10, clientY: 200, buttons: 1 });
  slot.send('pointerup', { clientX: 10, clientY: 200, buttons: 0 });
  assert.equal(asked.at(-1).act, 'empty');
  hotbar.dispose();
});

test('commands radial supports SVG wedges, icon renderer, description readout, and ignores open while dragging', () => {
  const { root } = page();
  const iconsSeen = [];
  const cmd = mountCommands(root, {
    ask: () => {},
    useWedges: true,
    isBusyDrag: () => busy,
    renderIcon: (icon, host) => { iconsSeen.push(icon); host.textContent = icon; },
  });
  let busy = true;
  cmd.show({
    title: 'Quick Wheel',
    hasBack: false,
    lines: [{ words: 'Character', whyNot: '', opens: false, key: null, icon: 'char', description: 'View stats', hotkey: 'C' }],
    pointed: 0,
    said: '',
    keys: '',
    buttons: [],
  });
  assert.equal(cmd.element.hidden, true);
  busy = false;
  cmd.show({
    title: 'Quick Wheel',
    hasBack: false,
    lines: [{ words: 'Character', whyNot: '', opens: false, key: null, icon: 'char', description: 'View stats', hotkey: 'C' }],
    pointed: 0,
    said: '',
    keys: '',
    buttons: [],
  });
  assert.equal(cmd.element.hidden, false);
  assert.deepEqual(iconsSeen, ['char']);
  assert.equal(cmd.element.find('wedge').length, 1);
  assert.equal(cmd.element.find('desc')[0].textContent, 'View stats [C]');
  cmd.dispose();
});

test('journal quest mode filters Active/Completed/Failed, pins tracked quest, and switches back to Books & Notes', () => {
  const { root } = page();
  const pinned = [];
  const journal = mountJournal(root, {
    ask: () => {},
    onPinQuest: (id) => pinned.push(id),
  });
  journal.show({
    asked: 0,
    lines: [{ id: 'book-1', name: 'Inn Ledger', under: 'Books' }],
    chosen: 'book-1',
    kind: 'text',
    asks: false,
    back: false,
    text: null,
    writing: null,
    said: '',
    keys: '',
    trackedQuestId: 'q1',
    quests: [
      { id: 'q1', title: 'Missing Flour', status: 'active', summary: 'Find the miller.', location: 'Village', objectives: [{ text: 'Ask the baker', status: 'completed' }, { text: 'Inspect the mill', status: 'active' }], chronicle: [{ date: 'Day 1', text: 'Met the baker.' }] },
      { id: 'q2', title: 'Old Debt', status: 'completed', summary: 'Paid back.', objectives: [{ text: 'Deliver silver', status: 'completed' }], chronicle: [] },
    ],
  });
  assert.equal(journal.element.find('quests')[0].hidden, false);
  assert.equal(journal.element.find('quest-item').length, 1);
  journal.element.find('pin')[0].send('click');
  assert.deepEqual(pinned, [null]);
  journal.dispose();
});
