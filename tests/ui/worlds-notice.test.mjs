import assert from 'node:assert/strict';
import test from 'node:test';
import { NOTICE_TITLE, worldsNotice } from '../../local/ui/worlds-notice.js';

test('the notice names the version and shows the greeting', () => {
  const document = { createElement: () => ({ className: '', textContent: '' }) };
  const notice = worldsNotice(document);
  notice.show({ version: '0.1.7-dev', greeting: 'Hello.' });
  assert.equal(notice.element.textContent, `${NOTICE_TITLE} 0.1.7-dev: Hello.`);
  assert.equal(notice.element.className, 'worlds-notice');
});
