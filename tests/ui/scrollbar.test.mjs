import assert from 'node:assert/strict';
import test from 'node:test';
import { mountScrollbar } from '../../local/ui/scrollbar.js';
import { createDom, makeEvent } from './controls-dom.mjs';

test('scrollbar tracks scroll position, drags thumb via pointer capture, and pages on track clicks', () => {
  const { document, body } = createDom({ rootFontSize: 16 });
  const scroller = document.createElement('div');
  scroller.clientHeight = 400;
  scroller.scrollHeight = 1600;
  scroller.scrollTop = 0;
  body.append(scroller);

  const bar = mountScrollbar(scroller);
  assert.equal(scroller.classList.contains('worlds-scrollable'), true);
  assert.equal(bar.track.className, 'worlds-scrollbar');
  assert.equal(bar.thumb.className, 'worlds-scrollbar-thumb');
  assert.equal(bar.track.getAttribute('aria-hidden'), 'true');
  assert.equal(bar.track.hidden, false);
  assert.equal(bar.thumb.style.height, '100px', 'Thumb reflects 400/1600 share of 400px view.');
  assert.equal(bar.track.style.height, '400px');

  // Keyboard or controller focus scrolling fires scroll event -> bar follows.
  scroller.scrollTop = 600;
  scroller.dispatchEvent(makeEvent('scroll'));
  assert.equal(bar.track.style.transform, 'translateY(600px)');
  assert.equal(bar.thumb.style.transform, 'translateY(150px)');

  // Dragging thumb by a quarter of free travel (75px of 300px) scrolls a quarter of 1200px (+300px -> 900px).
  bar.thumb.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0, pointerId: 7, clientY: 200 }));
  assert.equal(bar.thumb.captured, 7);
  assert.equal(bar.thumb.classList.contains('is-dragging'), true);

  // Wrong pointerId is ignored.
  bar.thumb.dispatchEvent(makeEvent('pointermove', { bubbles: true, pointerId: 9, clientY: 275 }));
  assert.equal(scroller.scrollTop, 900 - 300);

  bar.thumb.dispatchEvent(makeEvent('pointermove', { bubbles: true, pointerId: 7, clientY: 275 }));
  assert.equal(scroller.scrollTop, 900);

  // Dragging past end clamps to travel (1200).
  bar.thumb.dispatchEvent(makeEvent('pointermove', { bubbles: true, pointerId: 7, clientY: 999 }));
  assert.equal(scroller.scrollTop, 1200);

  // Release ends drag.
  bar.thumb.dispatchEvent(makeEvent('pointerup', { bubbles: true, pointerId: 7, clientY: 999 }));
  assert.equal(bar.thumb.classList.contains('is-dragging'), false);
  bar.thumb.dispatchEvent(makeEvent('pointermove', { bubbles: true, pointerId: 7, clientY: 0 }));
  assert.equal(scroller.scrollTop, 1200);

  // Click on track above thumb pages up by 90% of clientHeight (360px -> 840px).
  bar.thumb.box = { left: 0, top: 300, width: 12, height: 100, right: 12, bottom: 400 };
  bar.track.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0, pointerId: 2, clientY: 50 }));
  assert.equal(scroller.scrollTop, 840);

  // Click on track below thumb pages down (clamped to 1200).
  bar.thumb.box = { left: 0, top: 100, width: 12, height: 100, right: 12, bottom: 200 };
  bar.track.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0, pointerId: 2, clientY: 350 }));
  assert.equal(scroller.scrollTop, 1200);

  // Right-click on track is ignored.
  const rightClick = makeEvent('pointerdown', { bubbles: true, button: 2, pointerId: 2, clientY: 10 });
  bar.track.dispatchEvent(rightClick);
  assert.equal(rightClick.defaultPrevented, false);

  bar.dispose();
  assert.equal(scroller.classList.contains('worlds-scrollable'), false);
  assert.equal(bar.track.parentElement, null);
});

test('scrollbar enforces minThumbRem, hides when content fits, reacts to ResizeObserver, and preserves pre-existing class', () => {
  const { window, document, body, resizeObservers } = createDom({ rootFontSize: 16 });
  const scroller = document.createElement('div');
  scroller.classList.add('custom-scroll');
  scroller.clientHeight = 200;
  scroller.scrollHeight = 10000;
  body.append(scroller);

  const bar = mountScrollbar(scroller, {
    classes: { scrollable: 'custom-scroll', track: 'custom-bar', thumb: 'custom-thumb', dragging: 'drag' },
    minThumbRem: 2,
    pageShare: 0.5,
  });

  // 200*200/10000 = 4px < 2rem (32px), so minimum thumb height wins.
  assert.equal(bar.thumb.style.height, '32px');
  assert.equal(bar.track.className, 'custom-bar');
  assert.equal(bar.thumb.className, 'custom-thumb');

  // Content shrinks to fit -> ResizeObserver hides track.
  scroller.scrollHeight = 200;
  window.triggerResize(scroller);
  assert.equal(bar.track.hidden, true);

  // Content grows again -> ResizeObserver shows track.
  scroller.scrollHeight = 600;
  window.triggerResize(scroller);
  assert.equal(bar.track.hidden, false);

  // Dispose mid-drag clears dragging class, disconnects ResizeObserver, and preserves pre-existing class.
  bar.thumb.dispatchEvent(makeEvent('pointerdown', { bubbles: true, button: 0, pointerId: 1, clientY: 10 }));
  assert.equal(bar.thumb.classList.contains('drag'), true);
  bar.dispose();
  assert.equal(bar.thumb.classList.contains('drag'), false);
  assert.equal(resizeObservers.size, 0);
  assert.equal(scroller.classList.contains('custom-scroll'), true, 'Pre-existing class is preserved on dispose.');
});
