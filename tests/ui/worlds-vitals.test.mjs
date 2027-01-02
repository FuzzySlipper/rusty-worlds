import test from 'node:test';
import assert from 'node:assert/strict';
import { mountVitals } from '../../local/ui/worlds-vitals.js';
import { createDom } from './controls-dom.mjs';

function findAll(node, pred, out = []) {
  if (pred(node)) out.push(node);
  for (const ch of node.children ?? []) findAll(ch, pred, out);
  return out;
}

test('mountVitals renders gauges, portrait, effects, tones, states, and hides cleanly on null', () => {
  const { body: root } = createDom();
  const hud = mountVitals(root, { position: 'top-left', compact: true });

  assert.equal(hud.element.hidden, true);
  assert.equal(hud.element.style.pointerEvents, 'none');
  assert.equal(hud.element.classList.contains('is-top-left'), true);
  assert.equal(hud.element.classList.contains('is-compact'), true);

  hud.show({
    portrait: '/art/crest.png',
    caption: 'Alden',
    gauges: [
      { id: 'hp', label: 'Health', value: 75, max: 100, tone: 'health', tooltip: 'Physical vitality' },
      { id: 'stam', label: 'Stamina', value: 18, max: 100, text: '18%', tone: 'stamina', low: true, exhausted: true, draining: true },
      { id: 'air', label: 'Air', value: 50, max: 100, tone: 'air', hidden: true },
    ],
    effects: [
      { id: 'well-fed', label: 'Well Fed', kind: 'buff', badge: '12m', tooltip: '+10% stamina recovery' },
      { id: 'chilled', label: 'Chilled', kind: 'ailment', badge: '2m' },
      { id: 'hungry', label: 'Hungry', kind: 'need' },
    ],
  });

  assert.equal(hud.element.hidden, false);
  const portraitWrap = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__portrait'))[0];
  const portraitImg = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__portrait-img'))[0];
  const caption = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__caption'))[0];
  assert.equal(portraitWrap.hidden, false);
  assert.equal(portraitImg.getAttribute('src'), '/art/crest.png');
  assert.equal(caption.textContent, 'Alden');

  const gauges = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__gauge'));
  assert.equal(gauges.length, 3);

  const [hp, stam, air] = gauges;
  assert.equal(hp.getAttribute('data-tone'), 'health');
  assert.equal(hp.getAttribute('data-tooltip'), 'Physical vitality');
  assert.equal(findAll(hp, (n) => n.classList.contains('worlds-vitals__value'))[0].textContent, '75 / 100');
  assert.equal(findAll(hp, (n) => n.classList.contains('worlds-vitals__fill'))[0].style.width, '75.00%');
  assert.equal(findAll(hp, (n) => n.getAttribute?.('role') === 'progressbar')[0].getAttribute('aria-valuenow'), '75');

  assert.equal(stam.getAttribute('data-tone'), 'stamina');
  assert.equal(stam.classList.contains('is-low'), true);
  assert.equal(stam.classList.contains('is-exhausted'), true);
  assert.equal(stam.classList.contains('is-draining'), true);
  assert.equal(findAll(stam, (n) => n.classList.contains('worlds-vitals__value'))[0].textContent, '18%');
  assert.equal(findAll(stam, (n) => n.classList.contains('worlds-vitals__fill'))[0].style.width, '18.00%');

  assert.equal(air.hidden, true);

  const effects = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__effect'));
  assert.equal(effects.length, 3);
  assert.equal(effects[0].classList.contains('is-buff'), true);
  assert.equal(effects[0].getAttribute('data-tooltip'), '+10% stamina recovery');
  assert.equal(findAll(effects[0], (n) => n.classList.contains('worlds-vitals__effect-badge'))[0].textContent, '12m');
  assert.equal(effects[1].classList.contains('is-ailment'), true);
  assert.equal(effects[2].classList.contains('is-need'), true);

  hud.show(null);
  assert.equal(hud.element.hidden, true);

  hud.dispose();
  assert.equal(root.children.length, 0);
});

test('mountVitals reuses existing DOM nodes per gauge ID and effect ID with zero DOM thrash at 60 FPS', () => {
  const { body: root } = createDom();
  const hud = mountVitals(root);

  hud.show({
    gauges: [
      { id: 'hp', label: 'Health', value: 100, max: 100, tone: 'health' },
      { id: 'stam', label: 'Stamina', value: 100, max: 100, tone: 'stamina' },
    ],
    effects: [
      { id: 'warm', label: 'Warm', kind: 'buff', badge: '5m' },
    ],
  });

  const [hpNode1, stamNode1] = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__gauge'));
  const [effNode1] = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__effect'));

  // Simulate 60 frames of continuous stamina drain.
  for (let frame = 1; frame <= 60; frame++) {
    hud.show({
      gauges: [
        { id: 'hp', label: 'Health', value: 100, max: 100, tone: 'health' },
        { id: 'stam', label: 'Stamina', value: 100 - frame, max: 100, tone: 'stamina', draining: true, low: 100 - frame <= 20 },
      ],
      effects: [
        { id: 'warm', label: 'Warm', kind: 'buff', badge: '5m' },
      ],
    });
  }

  const [hpNode2, stamNode2] = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__gauge'));
  const [effNode2] = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__effect'));

  assert.strictEqual(hpNode1, hpNode2, 'health gauge DOM node must be reused');
  assert.strictEqual(stamNode1, stamNode2, 'stamina gauge DOM node must be reused');
  assert.strictEqual(effNode1, effNode2, 'effect chip DOM node must be reused');
  assert.equal(findAll(stamNode2, (n) => n.classList.contains('worlds-vitals__fill'))[0].style.width, '40.00%');

  // Removing an effect and adding a new gauge cleans up stale nodes while keeping existing ones.
  hud.show({
    gauges: [
      { id: 'stam', label: 'Stamina', value: 40, max: 100, tone: 'stamina' },
      { id: 'food', label: 'Sustenance', value: 65, max: 100, tone: 'sustenance' },
    ],
    effects: [],
  });

  const afterGauges = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__gauge'));
  assert.equal(afterGauges.length, 2);
  assert.strictEqual(afterGauges[0], stamNode1, 'reordered stamina node must still be reused');
  assert.equal(afterGauges[1].getAttribute('data-gauge-id'), 'food');
  assert.equal(findAll(hud.element, (n) => n.classList.contains('worlds-vitals__effect')).length, 0);
  const effectsWrap = findAll(hud.element, (n) => n.classList.contains('worlds-vitals__effects'))[0];
  assert.equal(effectsWrap.hidden, true);

  hud.dispose();
});
