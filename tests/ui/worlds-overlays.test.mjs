import assert from 'node:assert/strict';
import test from 'node:test';
import { followOverlays } from '../../local/ui/worlds-overlays.js';

test('an overlay is shown once when it goes on, and hidden once when it goes off', async () => {
  const told = [];
  const follow = followOverlays({ execute: async (command) => { told.push(command); return { succeeded: true, message: '' }; } });
  follow([]);
  follow(['people']);
  follow(['people']);
  follow(['people', 'grid']);
  follow(['grid']);
  follow(['grid']);
  await new Promise(setImmediate);
  assert.deepEqual(told, ['engine.inspect.overlay show set people', 'engine.inspect.overlay show set grid', 'engine.inspect.overlay hide set people']);
});

test('one that the Engine refuses is told of, and the next is shown all the same', async () => {
  const told = [], warned = [];
  const follow = followOverlays({ execute: async (command) => {
    told.push(command);
    if (command.endsWith('people')) throw new Error('gone');
    return { succeeded: !command.endsWith('grid'), message: 'no such set' };
  } }, (message) => warned.push(message));
  follow(['people', 'grid', 'ways']);
  await new Promise(setImmediate);
  await new Promise(setImmediate);
  assert.equal(told.length, 3);
  assert.deepEqual(warned.map((one) => /gone|no such set/.exec(one)?.[0]), ['gone', 'no such set']);
});
