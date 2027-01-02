/**
 * Drawn scrollbar on the right of a scrolling surface. Servo draws no native scrollbar, so long
 * surfaces show where they are and how much more remains through this control.
 *
 * The track stays in view as the surface scrolls, and the thumb's height reflects the visible
 * share. Mouse drags the thumb via pointer capture or clicks the track to page toward the click;
 * keyboard and controller navigation scroll the surface by moving focus or paging, and the bar
 * follows `scroll` events while staying `aria-hidden="true"` and non-focusable.
 */
export interface ScrollbarClasses {
  readonly scrollable: string;
  readonly track: string;
  readonly thumb: string;
  readonly dragging: string;
}

export interface ScrollbarOptions {
  readonly classes?: Partial<ScrollbarClasses>;
  /** Minimum thumb height in rem, so very long surfaces keep something to grab. Defaults to `2`. */
  readonly minThumbRem?: number;
  /** Fraction of the viewport scrolled by a track click. Defaults to `0.9`. */
  readonly pageShare?: number;
}

export interface Scrollbar {
  readonly track: HTMLElement;
  readonly thumb: HTMLElement;
  /** Redraws after the surface's content or size changed. */
  update(): void;
  dispose(): void;
}

const DEFAULT_MIN_THUMB_REM = 2;
const DEFAULT_PAGE_SHARE = 0.9;

export function mountScrollbar(scroller: HTMLElement, options: ScrollbarOptions = {}): Scrollbar {
  const doc = scroller.ownerDocument;
  const classes: ScrollbarClasses = {
    scrollable: 'worlds-scrollable',
    track: 'worlds-scrollbar',
    thumb: 'worlds-scrollbar-thumb',
    dragging: 'is-dragging',
    ...options.classes,
  };
  const minThumbRem = options.minThumbRem ?? DEFAULT_MIN_THUMB_REM;
  const pageShare = options.pageShare ?? DEFAULT_PAGE_SHARE;

  const addedScrollable = classes.scrollable !== '' && !scroller.classList.contains(classes.scrollable);
  if (addedScrollable) scroller.classList.add(classes.scrollable);

  const track = doc.createElement('div');
  track.className = classes.track;
  track.setAttribute('aria-hidden', 'true');
  const thumb = doc.createElement('div');
  thumb.className = classes.thumb;
  track.append(thumb);
  scroller.append(track);

  const rem = (): number => {
    const view = doc.defaultView;
    const rootEl = doc.documentElement;
    if (!view?.getComputedStyle || !rootEl) return 16;
    return parseFloat(view.getComputedStyle(rootEl).fontSize ?? '') || 16;
  };
  const range = (): number => Math.max(0, scroller.scrollHeight - scroller.clientHeight);
  let thumbHeight = 0;

  const update = (): void => {
    const view = scroller.clientHeight;
    const content = scroller.scrollHeight;
    const travel = range();
    track.hidden = travel <= 1 || view <= 0;
    if (track.hidden) return;
    thumbHeight = Math.min(view, Math.max(minThumbRem * rem(), (view * view) / content));
    const scrollTop = Math.min(travel, Math.max(0, scroller.scrollTop));
    track.style.transform = `translateY(${scrollTop}px)`;
    track.style.height = `${view}px`;
    thumb.style.height = `${thumbHeight}px`;
    thumb.style.transform = `translateY(${((view - thumbHeight) * scrollTop) / travel}px)`;
  };

  let grab: { pointer: number; startY: number; startScroll: number } | null = null;

  const onDown = (event: PointerEvent): void => {
    if (event.button !== 0 || track.hidden) return;
    event.preventDefault();
    event.stopPropagation();
    if (event.target === thumb) {
      grab = { pointer: event.pointerId, startY: event.clientY, startScroll: scroller.scrollTop };
      thumb.setPointerCapture?.(event.pointerId);
      thumb.classList.add(classes.dragging);
      return;
    }
    const at = thumb.getBoundingClientRect();
    const bottom = at.bottom ?? at.top + at.height;
    const direction = event.clientY < at.top ? -1 : event.clientY > bottom ? 1 : 0;
    const travel = range();
    scroller.scrollTop = Math.min(travel, Math.max(0, scroller.scrollTop + direction * scroller.clientHeight * pageShare));
    update();
  };

  const onMove = (event: PointerEvent): void => {
    if (grab === null || event.pointerId !== grab.pointer) return;
    const free = scroller.clientHeight - thumbHeight;
    if (free <= 0) return;
    const travel = range();
    const next = grab.startScroll + ((event.clientY - grab.startY) * travel) / free;
    scroller.scrollTop = Math.min(travel, Math.max(0, next));
    update();
  };

  const onUp = (event: PointerEvent): void => {
    if (grab === null || event.pointerId !== grab.pointer) return;
    grab = null;
    thumb.classList.remove(classes.dragging);
  };

  track.addEventListener('pointerdown', onDown);
  thumb.addEventListener('pointermove', onMove);
  thumb.addEventListener('pointerup', onUp);
  thumb.addEventListener('pointercancel', onUp);
  thumb.addEventListener('lostpointercapture', onUp);
  scroller.addEventListener('scroll', update, { passive: true });
  const Observer = doc.defaultView?.ResizeObserver;
  const resized = Observer ? new Observer(update) : null;
  resized?.observe(scroller);
  update();

  return {
    track,
    thumb,
    update,
    dispose() {
      grab = null;
      thumb.classList.remove(classes.dragging);
      track.removeEventListener('pointerdown', onDown);
      thumb.removeEventListener('pointermove', onMove);
      thumb.removeEventListener('pointerup', onUp);
      thumb.removeEventListener('pointercancel', onUp);
      thumb.removeEventListener('lostpointercapture', onUp);
      scroller.removeEventListener('scroll', update);
      resized?.disconnect();
      track.remove();
      if (addedScrollable) scroller.classList.remove(classes.scrollable);
    },
  };
}
