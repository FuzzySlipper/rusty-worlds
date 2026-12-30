import assert from 'node:assert/strict';
import test from 'node:test';
import { mountTalk } from '../../local/ui/worlds-talk.js';
import { page } from './part.mjs';

function conversation(options = {}) {
  const around = page(), asked = [], opened = [], scrolled = [];
  const talk = mountTalk(around.root, {
    ask: (req) => asked.push(req),
    opened: (open) => opened.push(open),
    scrollLog: (lines) => scrolled.push(lines),
    ...options,
  });
  return {
    ...around,
    talk,
    opened,
    scrolled,
    take: () => asked.splice(0),
    topics: () => talk.element.find('topic'),
  };
}

const sample = (more = {}) => ({
  who: 'baker',
  title: 'Baker',
  chosen: 0,
  topics: [
    { id: 'ask', label: '1', words: 'What do you know of the shot?', whyNot: '', asked: false },
    { id: 'who-told', label: '2', words: 'From whom do you have it?', whyNot: "They haven't told you anything yet.", asked: false },
    { id: 'mind', label: '3', words: 'Do you hold anything against me?', whyNot: '', asked: true },
  ],
  said: '',
  keys: '1–3 or click: ask.',
  ...more,
});

test('renders topics with asked marks, reachable dimmed reasons, clicks, and Leave / back', () => {
  const { talk, opened, topics, take } = conversation();
  assert.equal(talk.back(), false);
  talk.show(sample());
  assert.deepEqual([talk.element.hidden, opened], [false, [true]]);
  assert.equal(talk.element.find('title')[0].textContent, 'Baker');
  assert.deepEqual(topics().map((one) => one.find('number')[0].textContent), ['1', '2', '3']);
  assert.deepEqual(topics().map((one) => one.classList.contains('cannot')), [false, true, false]);
  assert.deepEqual(topics().map((one) => one.classList.contains('asked')), [false, false, true]);
  assert.equal(topics()[2].find('asked-mark')[0].textContent, '✓');
  assert.equal(topics()[1].find('why')[0].textContent, "They haven't told you anything yet.");

  // Clicking asks by who + line + id + words.
  topics()[0].send('click');
  topics()[1].send('click');
  assert.deepEqual(take(), [
    { act: 'choose', who: 'baker', line: 0, id: 'ask', words: 'What do you know of the shot?' },
    { act: 'choose', who: 'baker', line: 1, id: 'who-told', words: 'From whom do you have it?' },
  ]);

  // Leave button, right-click, and back().
  talk.element.find('leave')[0].send('click');
  talk.element.send('pointerdown', { button: 2 });
  assert.equal(talk.back(), true);
  assert.deepEqual(take(), [{ act: 'close' }, { act: 'back' }, { act: 'back' }]);

  talk.show(null);
  assert.deepEqual([talk.element.hidden, opened, talk.back()], [true, [true, false], false]);
  talk.dispose();
});

test('topics keep stable DOM nodes when updated and keyboard supports Enter, PageUp and PageDown', () => {
  let busy = false;
  const { document, talk, topics, scrolled, take } = conversation({ busy: () => busy });
  talk.show(sample());
  const firstNodes = [...topics()];

  // Redraw after answering topic 0 and unlocking topic 1 keeps exact same nodes.
  talk.show(sample({
    chosen: 1,
    topics: [
      { id: 'ask', label: '1', words: 'What do you know of the shot?', whyNot: '', asked: true },
      { id: 'who-told', label: '2', words: 'From whom do you have it?', whyNot: '', asked: false },
      { id: 'mind', label: '3', words: 'Do you hold anything against me?', whyNot: '', asked: true },
    ],
  }));
  assert.deepEqual(topics(), firstNodes);
  assert.equal(topics()[0].classList.contains('asked'), true);
  assert.equal(topics()[1].classList.contains('cannot'), false);
  assert.equal(topics()[1].classList.contains('chosen'), true);

  const key = (k) => document.listeners.keydown({ key: k, repeat: false, defaultPrevented: false, target: talk.element, preventDefault() {}, stopPropagation() {} });
  key('PageUp');
  key('PageDown');
  key('Enter');
  assert.deepEqual(scrolled, [-5, 5]);
  assert.deepEqual(take(), [{ act: 'choose', who: 'baker', line: 1, id: 'who-told', words: 'From whom do you have it?' }]);

  busy = true;
  key('PageUp');
  key('Enter');
  assert.deepEqual(scrolled, [-5, 5]);
  assert.deepEqual(take(), []);
  talk.dispose();
});
