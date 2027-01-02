import { keepPart } from './worlds-kept.js';
import { makePicture, type ShownPicture } from './worlds-pictures.js';
import type { CursorOverridePort } from './worlds-cursor.js';

/** What `RustyWorlds.Presentation.HotbarPage` publishes, or null while it isn't shown. */
export interface HotbarFacts {
  /** Whether the player is filling them, so that this has the keys. Otherwise the rows only stand over a pack or a ring. */
  readonly open: boolean;
  /** Which edition of `lies` this belongs to. */
  readonly revision: number;
  /** What lies on the rows and in their hand, until this page has said that it has that revision. Then it is null. */
  readonly lies: HotbarLiesFacts | null;
  readonly row: number;
  /** Counted from 1. */
  readonly place: number;
  readonly said: string;
  readonly keys: string;
}

export interface HotbarLiesFacts {
  readonly rows: readonly { readonly name: string; readonly places: readonly HotbarPlaceFacts[] }[];
  readonly carried: { readonly key: string; readonly words: string; readonly picture: string } | null;
}

/** Everything that is shown, whether it has just come or was there before. */
type Shown = HotbarFacts & HotbarLiesFacts;

export interface HotbarPlaceFacts {
  readonly label: string;
  /** What lies there, or null for nothing. */
  readonly key: string | null;
  readonly text: string;
  /** Where the picture of that is, or '' for none. */
  readonly picture: string;
  /** Whether this is what is carried. */
  readonly carried: boolean;
  /** While something is carried: why it can't lie there, or ''. */
  readonly whyNot: string;
  /** While something is carried: what would become of what lies there, or ''. */
  readonly becomes: string;
  /** Optional stack count or charges badge. */
  readonly count?: number;
  /** Optional cooldown progress remaining in `[0, 1]`. */
  readonly cooldown?: number;
  /** Optional active/equipped highlight cue. */
  readonly active?: boolean;
  /** Optional hover/focus tooltip text. */
  readonly tooltip?: string;
}

/** What is asked of the game. It says what the player saw on the place they mean, and what they carried. */
export interface HotbarRequest {
  readonly act: 'choose' | 'pick' | 'put' | 'empty' | 'let-go' | 'back' | 'close' | 'have' | 'want';
  readonly row?: number;
  readonly place?: number;
  readonly key?: string | null;
  readonly carries?: string;
  readonly revision?: number;
}

export interface HotbarOptions {
  /** Asks the game: `(data) => context.intents.claim(HOTBAR_INTENT, { kind: 'product-payload', contract: HOTBAR_CONTRACT, data })`. */
  readonly ask: (request: HotbarRequest) => void;
  /** Told when the player begins to fill them and when they are done, for the pointer and the keys, as with the pack. */
  readonly opened?: (open: boolean) => void;
  /** When true, dragging a filled hotbar slot off the bar and releasing clears it (`empty`). Defaults to `false` (`let-go`). */
  readonly clearOnDropOff?: boolean;
  /** Optional custom skinned cursor port for `grabbing` / `invalid` feedback while dragging. */
  readonly cursor?: CursorOverridePort;
  /** Told whenever an internal hotbar drag starts or stops. */
  readonly onDragState?: (dragging: boolean) => void;
  /** Enables compact uniform square icon sockets (`.is-compact`), hiding inline `.text` on pictured slots. */
  readonly compactSlots?: boolean;
  readonly labels?: Partial<HotbarLabels>;
}

export interface HotbarLabels {
  readonly empty: string;
  readonly close: string;
}

export interface MountedHotbar {
  readonly element: HTMLElement;
  show(facts: HotbarFacts | null): void;
  /** Somebody who drags something on another page is here with it now, or nowhere on these rows. */
  over(x: number, y: number): void;
  /** They let go of it here. False when it isn't over a place, and then nothing has been asked for. */
  drop(x: number, y: number, carries: string): boolean;
  /** Takes one step back while filling the hotbar (lets go first, then closes). False when not filling. */
  back(): boolean;
  /** Triggers subtle visual activation feedback on one hotbar slot. */
  pulse(row: number, place: number): void;
  dispose(): void;
}

export const HOTBAR_INTENT = 'worlds.hotbar';
export const HOTBAR_CONTRACT = 'worlds.hotbar.v1';

/** How far the pointer goes with the button down before it is a drag, in pixels. */
const DRAGS_AFTER = 6;

interface Cell {
  readonly element: HTMLElement;
  readonly label: HTMLElement;
  readonly picture: ShownPicture;
  readonly text: HTMLElement;
  readonly count: HTMLElement;
  readonly cooldown: HTMLElement;
}

interface Row {
  readonly element: HTMLElement;
  readonly name: HTMLElement;
  readonly places: HTMLElement;
  readonly cells: Cell[];
}

interface Spot {
  readonly row: number;
  readonly place: number;
  readonly key: string | null;
}

/**
 * Draws the places of the hotbar and of the player's own ring while they can be filled, and passes on what the player does there with
 * the pointer. It lies above the pack and the ring, so that something can be dragged from those: their pages ask `over` and `drop`.
 *
 * It has no look of its own beyond where things stand. The game styles these classes: `worlds-hotbar` with `open`, `panel`, `row` with
 * `chosen`, `name`, `places`, `place` with `chosen`, `carried`, `takes`, `cannot`, `empty`, `under`, `pictured` and `drawn`, `label`, `picture`, `text`,
 * `about`, `said`, `keys`, and `held` and `in-hand`, which have `pictured` and `drawn` too and show what is carried.
 *
 * No element takes the focus, as with the pack.
 */
export function mountHotbar(root: HTMLElement, options: HotbarOptions): MountedHotbar {
  const document = root.ownerDocument;
  const view = document.defaultView;
  const labels: HotbarLabels = { empty: 'Take it off', close: 'Done', ...options.labels };
  const make = (kind: string, className: string, parent?: HTMLElement): HTMLElement => {
    const element = document.createElement(kind);
    element.className = className;
    parent?.append(element);
    return element;
  };
  const button = (className: string, parent: HTMLElement, label: string, act: () => void): HTMLElement => {
    const made = make('div', className, parent);
    made.setAttribute('role', 'button');
    made.textContent = label;
    made.addEventListener('click', act);
    return made;
  };

  // While they fill it, it covers the window, so that a click beside it isn't one in the game or on what lies beneath.
  const element = make('div', options.compactSlots === true ? 'worlds-hotbar is-compact' : 'worlds-hotbar');
  element.setAttribute('role', 'dialog');
  element.hidden = true;
  Object.assign(element.style, { position: 'fixed', inset: '0', pointerEvents: 'none', touchAction: 'none', userSelect: 'none', zIndex: '1' });
  element.setAttribute('data-rusty-ui-interactive', '');
  const panel = make('div', 'panel', element);
  panel.style.pointerEvents = 'auto';
  // What comes and goes stands above the rows. In a panel that stands on the lower edge of the window, the places then stay under the
  // pointer when a drag begins.
  const about = make('div', 'about', panel);
  const all = make('div', 'rows', panel);
  // What they carry by key isn't at the pointer, so its picture stands here. Without one there is nothing to see here.
  const held = make('div', 'held', about);
  held.hidden = true;
  const carriedHere = makePicture(held);
  const heldWords = make('span', 'words', held);
  const said = make('p', 'said', about);
  said.setAttribute('role', 'status');
  const here = (): Spot | null => {
    const place = facts?.rows[facts.row]?.places[facts.place - 1];
    return facts && place ? { row: facts.row, place: facts.place, key: place.key } : null;
  };
  button('take-off', about, labels.empty, () => {
    const at = here();
    if (at) options.ask({ act: 'empty', ...at });
  });
  button('close', about, labels.close, () => options.ask({ act: 'close' }));
  const keys = make('p', 'keys', about);
  const inHand = make('div', 'in-hand', element);
  inHand.hidden = true;
  Object.assign(inHand.style, { position: 'fixed', left: '0', top: '0', pointerEvents: 'none', willChange: 'transform', zIndex: 'var(--worlds-z-drag-ghost, 110)' });
  const carriedThere = makePicture(inHand);
  const inHandWords = make('span', 'words', inHand);
  root.append(element);

  const rows: Row[] = [];
  let facts: Shown | null = null;
  const kept = keepPart<HotbarLiesFacts>(options.ask);
  let pressed: { readonly pointer: number; readonly on: HTMLElement; readonly at: Spot; readonly x: number; readonly y: number; drags: boolean } | null = null;
  let under: HTMLElement | null = null;

  const find = (target: EventTarget | null): { cell: Cell; at: Spot } | null => {
    for (let one = target as HTMLElement | null; one && one !== element; one = one.parentElement)
      for (const [row, its] of rows.entries()) {
        const place = its.cells.findIndex((cell) => cell.element === one);
        const known = facts?.rows[row]?.places[place];
        if (place >= 0 && known) return { cell: its.cells[place]!, at: { row, place: place + 1, key: known.key } };
      }
    return null;
  };
  const set = (part: HTMLElement, text: string): void => {
    if (part.textContent !== text) part.textContent = text;
  };
  /** What becomes of what lies where the pointer is, or what is said of the place they are on. */
  const say = (): void => {
    const at = facts?.carried && under ? find(under)?.at : null;
    set(said, (at && facts ? facts.rows[at.row]?.places[at.place - 1]?.becomes : facts?.said) ?? '');
  };
  const over = (cell: Cell | null): void => {
    if (under === (cell?.element ?? null)) return;
    under?.classList.toggle('under', false);
    under = cell?.element ?? null;
    under?.classList.toggle('under', true);
    say();
  };
  const at = (x: number, y: number): { cell: Cell; at: Spot } | null => (facts ? find(document.elementFromPoint(x, y)) : null);

  const setDragCursor = (state: 'grabbing' | 'invalid' | null): void => {
    options.cursor?.setOverride('worlds-hotbar-drag', state);
  };
  const release = (): typeof pressed => {
    const was = pressed;
    pressed = null;
    inHand.hidden = true;
    inHand.classList.remove('off-bar');
    element.classList.remove('is-dragging');
    setDragCursor(null);
    over(null);
    if (was?.drags) options.onDragState?.(false);
    if (was?.on.hasPointerCapture?.(was.pointer)) was.on.releasePointerCapture(was.pointer);
    return was;
  };
  const cancel = (): void => {
    if (release()?.drags) options.ask({ act: 'let-go' });
  };
  const onDown = (event: PointerEvent): void => {
    event.preventDefault();
    if (pressed) {
      if (event.button === 2) cancel();
      return;
    }
    if (event.button === 2 && facts?.open) options.ask({ act: facts.carried ? 'let-go' : 'close' });
    const found = event.button === 0 ? find(event.target) : null;
    if (!found) return;
    pressed = { pointer: event.pointerId, on: found.cell.element, at: found.at, x: event.clientX, y: event.clientY, drags: false };
    found.cell.element.setPointerCapture?.(event.pointerId);
  };
  const onMove = (event: PointerEvent): void => {
    if (!pressed) {
      over(facts?.carried ? find(event.target)?.cell ?? null : null);
      return;
    }
    if (event.pointerId !== pressed.pointer) return;
    // The button came up where nobody could hear of it.
    if ((event.buttons & 1) === 0) {
      cancel();
      return;
    }
    if (!pressed.drags) {
      if (Math.hypot(event.clientX - pressed.x, event.clientY - pressed.y) < DRAGS_AFTER || pressed.at.key === null || facts?.carried) return;
      pressed.drags = true;
      element.classList.add('is-dragging');
      setDragCursor('grabbing');
      options.onDragState?.(true);
      options.ask({ act: 'pick', ...pressed.at });
    }
    inHand.hidden = false;
    inHand.style.transform = `translate3d(${(event.clientX + 12).toFixed(1)}px, ${(event.clientY + 12).toFixed(1)}px, 0)`;
    const hit = at(event.clientX, event.clientY);
    over(hit?.cell ?? null);
    inHand.classList.toggle('off-bar', hit === null);
    setDragCursor(hit === null ? 'invalid' : 'grabbing');
  };
  const onUp = (event: PointerEvent): void => {
    if (!pressed || event.pointerId !== pressed.pointer || event.button !== 0) return;
    const to = at(event.clientX, event.clientY)?.at;
    const was = release()!;
    if (was.drags) {
      if (to) options.ask({ act: 'put', ...to, carries: was.at.key! });
      else if (options.clearOnDropOff && was.at.key !== null) options.ask({ act: 'empty', ...was.at });
      else options.ask({ act: 'let-go' });
    } else if (facts?.carried) options.ask({ act: 'put', ...was.at, carries: facts.carried.key });
    else options.ask({ act: 'choose', ...was.at });
  };
  const onKeyDown = (event: KeyboardEvent): void => {
    if (pressed?.drags && (event.key === 'Escape' || event.key === 'Tab')) {
      cancel();
      if (event.key === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
      }
    }
  };
  const onVisibility = (): void => {
    if (document.visibilityState === 'hidden') cancel();
  };
  const onLeave = (): void => {
    if (pressed?.drags) cancel();
  };
  const onMenu = (event: Event): void => event.preventDefault();
  element.addEventListener('pointerdown', onDown);
  element.addEventListener('mousedown', onMenu);
  element.addEventListener('pointermove', onMove);
  element.addEventListener('pointerup', onUp);
  element.addEventListener('pointercancel', cancel);
  element.addEventListener('lostpointercapture', (event) => {
    if (pressed && (event as PointerEvent).pointerId === pressed.pointer) cancel();
  });
  element.addEventListener('contextmenu', onMenu);
  document.addEventListener('keydown', onKeyDown, true);
  document.addEventListener('visibilitychange', onVisibility);
  document.documentElement?.addEventListener?.('mouseleave', onLeave);
  view?.addEventListener('blur', cancel);

  return {
    element,
    show(sent) {
      const was = facts?.open === true;
      if (!sent) kept.forget();
      const lies = sent && kept.take(sent.revision, sent.lies);
      if (sent && !lies) return;
      const now: Shown | null = sent && { ...sent, ...lies! };
      facts = now;
      element.hidden = now === null;
      if (!now) {
        release();
      } else {
        element.style.pointerEvents = now.open ? 'auto' : 'none';
        element.classList.toggle('open', now.open);
        about.hidden = !now.open && now.carried === null;
        while (rows.length > now.rows.length) rows.pop()!.element.remove();
        now.rows.forEach((its, index) => {
          let row = rows[index];
          if (!row) {
            const whole = make('section', 'row', all);
            row = { element: whole, name: make('h2', 'name', whole), places: make('div', 'places', whole), cells: [] };
            row.places.setAttribute('role', 'listbox');
            rows.push(row);
          }
          set(row.name, its.name);
          row.element.classList.toggle('chosen', now.open && now.row === index);
          while (row.cells.length > its.places.length) row.cells.pop()!.element.remove();
          its.places.forEach((place, i) => {
            let cell = row.cells[i];
            if (!cell) {
              const whole = make('div', 'place', row.places);
              whole.setAttribute('role', 'option');
              const label = make('span', 'label', whole);
              const picture = makePicture(whole);
              const text = make('span', 'text', whole);
              const count = make('span', 'count', whole);
              count.hidden = true;
              const cooldown = make('div', 'cooldown', whole);
              cooldown.hidden = true;
              cell = { element: whole, label, picture, text, count, cooldown };
              row.cells.push(cell);
            }
            set(cell.label, place.label);
            set(cell.text, place.text);
            cell.picture.show(place.picture);
            const countVal = place.count !== undefined && place.count > 0 ? String(place.count) : '';
            set(cell.count, countVal);
            cell.count.hidden = countVal === '';
            const cd = place.cooldown !== undefined ? Math.min(1, Math.max(0, place.cooldown)) : 0;
            cell.cooldown.hidden = cd <= 0;
            cell.cooldown.style.height = cd > 0 ? `${(cd * 100).toFixed(1)}%` : '';
            const autoTooltip = place.tooltip || (place.text ? `${place.label ? `[${place.label}] ` : ''}${place.text}` : '');
            if (autoTooltip) cell.element.setAttribute('data-tooltip', autoTooltip);
            else cell.element.removeAttribute('data-tooltip');
            const chosen = now.open && now.row === index && now.place === i + 1;
            cell.element.classList.toggle('chosen', chosen);
            cell.element.classList.toggle('active', place.active === true);
            cell.element.classList.toggle('on-cooldown', cd > 0);
            cell.element.classList.toggle('empty', place.key === null);
            cell.element.classList.toggle('carried', place.carried);
            cell.element.classList.toggle('takes', now.carried !== null && place.whyNot === '' && !place.carried);
            cell.element.classList.toggle('cannot', place.whyNot !== '');
            cell.element.setAttribute('aria-selected', String(chosen));
          });
        });
        set(inHandWords, now.carried?.words ?? '');
        set(heldWords, now.carried?.words ?? '');
        carriedHere.show(now.carried?.picture ?? '');
        carriedThere.show(now.carried?.picture ?? '');
        held.hidden = !now.open || !now.carried?.picture;
        set(keys, now.keys);
        say();
      }
      const open = now?.open === true;
      if (open !== was) options.opened?.(open);
    },
    over(x, y) {
      const on = document.elementFromPoint(x, y);
      over((facts && find(on)?.cell) ?? null);
      // The other page shows what they drag as well, but the rows lie above that.
      let here = on as HTMLElement | null;
      while (here && here !== panel) here = here.parentElement;
      inHand.hidden = !here || !facts?.carried;
      inHand.style.transform = `translate3d(${(x + 12).toFixed(1)}px, ${(y + 12).toFixed(1)}px, 0)`;
    },
    drop(x, y, carries) {
      const to = at(x, y)?.at;
      over(null);
      inHand.hidden = true;
      if (!to) return false;
      options.ask({ act: 'put', ...to, carries });
      return true;
    },
    back() {
      if (facts?.open !== true) return false;
      if (pressed?.drags) {
        cancel();
        return true;
      }
      cancel();
      options.ask({ act: 'back' });
      return true;
    },
    pulse(row, place) {
      const cell = rows[row]?.cells[place - 1]?.element;
      if (!cell) return;
      cell.classList.remove('is-pulsing');
      // Reflow-safe toggle for repeated activations
      view?.setTimeout?.(() => cell.classList.remove('is-pulsing'), 220);
      cell.classList.add('is-pulsing');
    },
    dispose() {
      release();
      document.removeEventListener('keydown', onKeyDown, true);
      document.removeEventListener('visibilitychange', onVisibility);
      document.documentElement?.removeEventListener?.('mouseleave', onLeave);
      view?.removeEventListener('blur', cancel);
      element.remove();
    },
  };
}
