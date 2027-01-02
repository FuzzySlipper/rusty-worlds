import test from 'node:test';
import assert from 'node:assert/strict';
import {
  formatTravelDistance,
  formatTravelDuration,
  mountTravel,
  TRAVEL_CONTRACT,
  TRAVEL_INTENT,
} from '../../local/ui/worlds-travel.js';
import { WORLDS_BASE_CSS, WORLDS_THEME_TOKENS } from '../../local/ui/worlds-theme.js';
import { createDom } from './controls-dom.mjs';

function findAll(node, pred, out = []) {
  if (pred(node)) out.push(node);
  for (const ch of node.children ?? []) findAll(ch, pred, out);
  return out;
}

function makeFacts(overrides = {}) {
  return {
    title: 'Island Overland',
    region: 'North Trail',
    timeLabel: '10:30',
    dayLabel: 'Day 1',
    weatherLabel: 'Clear',
    phase: 'moving',
    isPaused: false,
    timeScale: 1,
    timeOptions: [
      { id: 'pause', label: 'Pause', scale: 0, hint: 'Pause time' },
      { id: '1x', label: '1×', scale: 1, hint: 'Normal speed' },
      { id: '2x', label: '2×', scale: 2, hint: 'Double speed' },
      { id: '4x', label: '4×', scale: 4, hint: 'Quad speed' },
    ],
    paceId: 'normal',
    paceOptions: [
      { id: 'careful', label: 'Careful', speedFactor: 0.75, summary: 'Lower fatigue', costHint: null },
      { id: 'normal', label: 'Normal', speedFactor: 1.0, summary: 'Balanced march', costHint: null },
      { id: 'forced', label: 'Forced March', speedFactor: 1.45, summary: 'Heavy fatigue', costHint: null },
    ],
    partyName: 'Wayfarer',
    partyStatus: 'Marching east',
    partyIcon: null,
    speedMetresPerSecond: 1.5,
    headingDegrees: 90,
    positionX: 120,
    positionZ: -40,
    partyScreenX: 0.4,
    partyScreenY: 0.55,
    activeRoute: {
      destination: 'Old Village',
      distanceMetres: 1450,
      estimatedHours: 1.5,
      terrainFactor: 0.9,
      weatherFactor: 1.0,
      costs: [{ kind: 'stamina', amount: 18 }],
      conditionNote: 'Trodden road',
      refusal: null,
      screenPoints: [
        { x: 0.4, y: 0.55 },
        { x: 0.7, y: 0.35 },
      ],
      progressShare: 0.4,
      isPreview: false,
    },
    hoverRoute: null,
    gauges: [
      { id: 'stamina', label: 'Stamina', value: 78, max: 100, text: '78%', tone: 'stamina', low: false, tooltip: 'Marching stamina' },
      { id: 'supplies', label: 'Supplies', value: 4, max: 10, text: '4 rations', tone: 'sustenance', low: true, tooltip: null },
    ],
    markers: [
      {
        id: 'old-village',
        name: 'Old Village',
        kind: 'village',
        x: 900,
        z: -200,
        screenX: 0.7,
        screenY: 0.35,
        distanceMetres: 1450,
        disposition: null,
        subtitle: 'Open settlement',
        selected: true,
        highlighted: false,
        clickable: true,
        icon: null,
        isParty: false,
        stale: false,
      },
      {
        id: 'caravan',
        name: 'Merchant Caravan',
        kind: 'caravan',
        x: 400,
        z: -90,
        screenX: 0.56,
        screenY: 0.45,
        distanceMetres: 285,
        disposition: 'friendly',
        subtitle: 'Moving',
        selected: false,
        highlighted: false,
        clickable: true,
        icon: '/art/caravan.png',
        isParty: true,
        stale: false,
      },
    ],
    spotted: [
      {
        id: 'caravan',
        name: 'Merchant Caravan',
        kind: 'caravan',
        disposition: 'friendly',
        bearing: 'NE',
        distanceMetres: 285,
        status: 'Shuttling goods',
        detail: 'Wagon & 2 guards',
        icon: '/art/caravan.png',
        stale: false,
        actions: [
          { id: 'hail', label: 'Hail / Trade', enabled: true, hint: 'Intercept to trade', tone: 'primary', reason: null, icon: null },
          { id: 'avoid', label: 'Avoid', enabled: true, hint: null, tone: 'default', reason: null, icon: null },
        ],
      },
    ],
    encounter: null,
    selectedMarkerId: 'old-village',
    canCamp: true,
    campLabel: 'Camp / Rest',
    canStepIntoWorld: true,
    stepIntoWorldLabel: 'Step Into World',
    canHaltOrResume: true,
    refusal: null,
    statusMessage: 'Roads are dry.',
    keysHelp: 'Space pause · 1-4 speed · C camp · M step in',
    showLandmarks: true,
    camera: { yawRadians: 0, pitchDegrees: 48, zoomShare: 0.5, canOrbit: true, canZoom: true },
    ...overrides,
  };
}

test('travel theme tokens and formatting helpers are exposed and skinnable', () => {
  assert.equal(TRAVEL_INTENT, 'worlds.travel');
  assert.equal(TRAVEL_CONTRACT, 'worlds.travel.v1');
  assert.ok('--worlds-travel-surface' in WORLDS_THEME_TOKENS);
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-travel__route-line.is-active'));
  assert.ok(WORLDS_BASE_CSS.includes('.worlds-travel__encounter.is-forced'));
  assert.equal(formatTravelDistance(420), '420 m');
  assert.equal(formatTravelDistance(1850), '1.9 km');
  assert.equal(formatTravelDuration(0.5), '30m');
  assert.equal(formatTravelDuration(1.5), '1h 30m');
});

test('mountTravel renders all overland travel panels, reuses DOM nodes over 60 frames, and hides on null', () => {
  const { body: root } = createDom();
  const requests = [];
  const openEvents = [];
  const travel = mountTravel(root, {
    ask: (req) => requests.push(req),
    opened: (open) => openEvents.push(open),
    handleKeyboard: false,
  });

  assert.equal(travel.element.hidden, true);
  travel.show(makeFacts());
  assert.equal(travel.element.hidden, false);
  assert.deepEqual(openEvents, [true]);

  const speedBtns = findAll(travel.element, (n) => n.getAttribute?.('data-speed-id'));
  assert.equal(speedBtns.length, 4);
  assert.equal(speedBtns[1].getAttribute('aria-pressed'), 'true');

  const paceBtns = findAll(travel.element, (n) => n.getAttribute?.('data-pace-id'));
  assert.equal(paceBtns.length, 3);
  assert.equal(paceBtns[1].getAttribute('aria-pressed'), 'true');

  const marker1 = findAll(travel.element, (n) => n.getAttribute?.('data-marker-id') === 'old-village')[0];
  const spotted1 = findAll(travel.element, (n) => n.getAttribute?.('data-party-id') === 'caravan')[0];
  const gauge1 = findAll(travel.element, (n) => n.getAttribute?.('data-gauge-id') === 'stamina')[0];

  for (let frame = 1; frame <= 60; frame++) {
    travel.show(makeFacts({
      partyScreenX: 0.4 + frame * 0.002,
      partyScreenY: 0.55 - frame * 0.001,
      gauges: [
        { id: 'stamina', label: 'Stamina', value: 78 - frame * 0.5, max: 100, text: `${Math.round(78 - frame * 0.5)}%`, tone: 'stamina', low: false, tooltip: 'Marching stamina' },
      ],
    }));
  }

  const marker2 = findAll(travel.element, (n) => n.getAttribute?.('data-marker-id') === 'old-village')[0];
  const spotted2 = findAll(travel.element, (n) => n.getAttribute?.('data-party-id') === 'caravan')[0];
  const gauge2 = findAll(travel.element, (n) => n.getAttribute?.('data-gauge-id') === 'stamina')[0];
  assert.strictEqual(marker1, marker2);
  assert.strictEqual(spotted1, spotted2);
  assert.strictEqual(gauge1, gauge2);

  travel.show(null);
  assert.equal(travel.element.hidden, true);
  assert.deepEqual(openEvents, [true, false]);
  travel.dispose();
  assert.equal(root.children.length, 0);
});

test('mountTravel dispatches speed, pace, camp, step-in, marker, party, and encounter requests', () => {
  const { body: root } = createDom();
  const requests = [];
  const travel = mountTravel(root, { ask: (req) => requests.push(req), handleKeyboard: false });
  travel.show(makeFacts());

  findAll(travel.element, (n) => n.getAttribute?.('data-speed-id') === '4x')[0].click();
  findAll(travel.element, (n) => n.getAttribute?.('data-pace-id') === 'forced')[0].click();
  findAll(travel.element, (n) => n.classList.contains('worlds-travel__btn') && n.textContent === 'Camp / Rest')[0].click();
  findAll(travel.element, (n) => n.classList.contains('worlds-travel__btn') && n.textContent === 'Step Into World')[0].click();
  findAll(travel.element, (n) => n.getAttribute?.('data-marker-id') === 'old-village')[0].click();
  findAll(travel.element, (n) => n.getAttribute?.('data-action-id') === 'hail')[0].click();

  assert.equal(requests[0].act, 'speed');
  assert.equal(requests[0].value, 4);
  assert.equal(requests[1].act, 'pace');
  assert.equal(requests[1].id, 'forced');
  assert.equal(requests[2].act, 'camp');
  assert.equal(requests[3].act, 'step-in');
  assert.equal(requests[4].act, 'travel-marker');
  assert.equal(requests[4].id, 'old-village');
  assert.equal(requests[5].act, 'party-action');
  assert.equal(requests[5].id, 'caravan');
  assert.equal(requests[5].action, 'hail');

  // Encounter modal actions and forced ambush protection
  travel.show(makeFacts({
    encounter: {
      id: 'ambush-1',
      title: 'Bandit Ambush',
      kind: 'bandit',
      disposition: 'hostile',
      summary: 'Raiders block the trail ahead.',
      speaker: 'Raider Captain',
      distanceLabel: '14 m',
      forced: true,
      icon: null,
      bannerNote: 'Cannot break off.',
      actions: [
        { id: 'fight', label: 'Step Into World', enabled: true, hint: null, tone: 'danger', reason: null, icon: null },
        { id: 'parley', label: 'Parley', enabled: false, hint: null, tone: 'default', reason: 'They will not talk', icon: null },
      ],
    },
  }));
  const enc = findAll(travel.element, (n) => n.classList.contains('worlds-travel__encounter'))[0];
  assert.equal(enc.classList.contains('is-forced'), true);

  const countBeforeBack = requests.length;
  assert.equal(travel.back(), true);
  assert.equal(requests.length, countBeforeBack, 'forced ambush must ignore Escape/back dismiss');

  const keyEv = (code) => ({
    code,
    isComposing: false,
    defaultPrevented: false,
    target: root,
    preventDefault() { this.defaultPrevented = true; },
    stopPropagation() {},
  });
  assert.equal(travel.handleKey(keyEv('Digit1')), true);
  assert.equal(requests.at(-1).act, 'encounter-action');
  assert.equal(requests.at(-1).action, 'fight');

  // Clear encounter and verify non-encounter keyboard shortcuts
  travel.show(makeFacts());
  assert.equal(travel.handleKey(keyEv('Space')), true);
  assert.equal(requests.at(-1).act, 'speed');
  assert.equal(requests.at(-1).value, 0);
  assert.equal(travel.handleKey(keyEv('Digit3')), true);
  assert.equal(requests.at(-1).act, 'speed');
  assert.equal(requests.at(-1).value, 2);
  assert.equal(travel.handleKey(keyEv('KeyC')), true);
  assert.equal(requests.at(-1).act, 'camp');
  assert.equal(travel.handleKey(keyEv('Enter')), true);
  assert.equal(requests.at(-1).act, 'travel-marker');
  assert.equal(travel.handleKey(keyEv('KeyM')), true);
  assert.equal(requests.at(-1).act, 'close');

  // Pointer click/hover, left-drag pan, right-drag orbit, and wheel zoom on the 3D hit surface
  const hit = findAll(travel.element, (n) => n.classList.contains('worlds-travel__canvas-hit'))[0];
  hit.getBoundingClientRect = () => ({ left: 0, top: 0, width: 1000, height: 500, right: 1000, bottom: 500 });
  const dispatchPtr = (type, extra) => hit.dispatchEvent({ type, pointerId: 1, button: 0, clientX: 500, clientY: 250, preventDefault() {}, stopPropagation() {}, ...extra });

  dispatchPtr('pointermove', { clientX: 400, clientY: 200 });
  assert.equal(requests.at(-1).act, 'map-hover');
  assert.ok(Math.abs(requests.at(-1).x - 0.4) < 1e-3);
  assert.ok(Math.abs(requests.at(-1).y - 0.4) < 1e-3);

  dispatchPtr('pointerdown', { clientX: 300, clientY: 250 });
  dispatchPtr('pointerup', { clientX: 300, clientY: 250 });
  assert.equal(requests.at(-1).act, 'map-click');
  assert.ok(Math.abs(requests.at(-1).x - 0.3) < 1e-3);

  dispatchPtr('pointerdown', { clientX: 500, clientY: 250, button: 0 });
  dispatchPtr('pointermove', { clientX: 550, clientY: 225, button: 0 });
  assert.equal(requests.at(-1).act, 'camera-drag');
  dispatchPtr('pointerup', { clientX: 550, clientY: 225, button: 0 });

  dispatchPtr('pointerdown', { pointerId: 2, clientX: 500, clientY: 250, button: 2 });
  dispatchPtr('pointermove', { pointerId: 2, clientX: 540, clientY: 250, button: 2 });
  assert.equal(requests.at(-1).act, 'camera-orbit');
  dispatchPtr('pointerup', { pointerId: 2, clientX: 540, clientY: 250, button: 2 });

  hit.dispatchEvent({ type: 'wheel', deltaY: -120, deltaMode: 0, preventDefault() {}, stopPropagation() {} });
  assert.equal(requests.at(-1).act, 'camera-zoom');
  assert.equal(requests.at(-1).steps, 1);

  travel.dispose();
});
