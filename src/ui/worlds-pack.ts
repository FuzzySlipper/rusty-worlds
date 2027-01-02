import { keepPart } from './worlds-kept.js';
import { makePicture, type ShownPicture } from './worlds-pictures.js';
import type { CursorOverridePort } from './worlds-cursor.js';
import { createStepper, type Stepper } from './stepper.js';
import { mountTooltips } from './tooltip.js';

/** What `RustyWorlds.Presentation.PackPage` publishes of one side. */
export interface PackSideFacts {
  readonly title: string;
  readonly holds: string;
  /** Optional currency badge shown in the header (such as "142 gp"). */
  readonly currency?: string;
  /** How much of what it can hold is in it, for a bar, or null for none. */
  readonly load?: { readonly has: number; readonly most: number } | null;
  readonly columns: number;
  readonly hasPlaces: boolean;
  /** What the button for sorting says, or '' for the page's own word. */
  readonly sort: string;
  readonly places: readonly (PackPlaceFacts | null)[];
  /** What stands in the corner of each place whatever lies there, or ''. */
  readonly marks: readonly string[];
  /** While something is carried: why each place won't take it, or ''. */
  readonly whyNot: readonly string[];
}

export interface PackPlaceFacts {
  readonly key: string;
  readonly text: string;
  /** Where its picture is, or '' for none. */
  readonly picture: string;
  /** How many there are of it, or 0 for a single thing. */
  readonly count: number;
  readonly about: string;
  /** Rich hover/focus tooltip (comparison stats, effects, lore). Falls back to `about` when omitted. */
  readonly tooltip?: string;
  /** Optional rarity hook (`common` | `uncommon` | `rare` | `unique` | game string) styled by themes. */
  readonly rarity?: string;
  /** Whether it isn't of the kind they are looking for. */
  readonly faded?: boolean;
}

/** One place for something that is worn, and where it stands beside the others. */
export interface PackWornFacts {
  readonly id: string;
  readonly name: string;
  readonly column: number;
  readonly row: number;
  readonly holds: PackPlaceFacts | null;
}

/** The places for what the player wears, and what the game says beside them. */
export interface PackGearFacts {
  readonly places: readonly PackWornFacts[];
  readonly lines: readonly string[];
  /** While something is carried: why each place won't take it, or ''. */
  readonly whyNot: readonly string[];
}

/** What lies on the two sides, and what is worn. Nothing is open beside their own pack when `open` is null, and a game without places for what is worn has no `worn`. */
export interface PackSidesFacts {
  readonly open: PackSideFacts | null;
  readonly own: PackSideFacts;
  readonly worn?: PackGearFacts | null;
}

/** What `RustyWorlds.Presentation.PackPage` publishes, or null while nothing is open. */
export interface PackFacts {
  /** The number of what lies on the two sides now. It comes in `sides` until the page has said that it has it, and is null after that. */
  readonly revision: number;
  readonly sides: PackSidesFacts | null;
  readonly onOwn: boolean;
  readonly chosen: number;
  /** Which of the places for what is worn is chosen, or -1 for none. Then `chosen` is -1. */
  readonly chosenWorn?: number;
  readonly many: number;
  readonly carried: { readonly own: boolean; readonly key: string; readonly words: string } | null;
  readonly uses: readonly { readonly verb: string; readonly words: string; readonly whyNot: string; readonly minded: boolean }[];
  readonly doing: number;
  /** The kinds of things they can look for, and which of them is on, or -1 for none. */
  readonly filters?: readonly string[];
  readonly filter?: number;
  readonly said: string;
  readonly keys: string;
}

/** What is asked of the game. It says which thing the player saw in the place they mean, and what they carried. */
export interface PackRequest {
  readonly act: 'choose' | 'pick' | 'put' | 'use' | 'more' | 'let-go' | 'filter' | 'sort' | 'back' | 'close' | 'open' | 'have' | 'want';
  readonly own?: boolean;
  readonly place?: number;
  /** Which of the places for what is worn, by its id. Then `place` is -1. */
  readonly worn?: string;
  readonly key?: string | null;
  readonly many?: number;
  /** For 'filter', which one is on from now on, or -1 for none. */
  readonly filter?: number;
  /** The end of a drag, after which nothing stays in the hand that can't be put down there. */
  readonly dragged?: boolean;
  readonly half?: boolean;
  readonly verb?: string;
  readonly words?: string;
  readonly held?: boolean;
  readonly carries?: string | null;
  readonly revision?: number;
  /** For 'use', which press it is, so that one that arrives twice is done once. */
  readonly press?: number;
}

export interface PackOptions {
  /**
   * Whether it lives in `root` as a part of the game's own menu, and isn't a window of its own. It covers nothing then, has no button to close it and leaves out `role="dialog"`
   * and `data-rusty-ui-interactive`, which belong to the menu. The menu opens and closes it with its tab (`open` and `close`) and has the pointer and all keys as before.
   * What is dragged is drawn over everything all the same, also over a `<dialog>`.
   */
  readonly inside?: boolean;
  /** Asks the game: `(data) => context.intents.claim(PACK_INTENT, { kind: 'product-payload', contract: PACK_CONTRACT, data })`. */
  readonly ask: (request: PackRequest) => void;
  /**
   * Told when the page opens and closes, for the pointer: it is free while the page is there. Give the game the keys both times, with
   * `context.ui.focusGameplay()` after `setCursorMode`. Else a page that is loaded while this is open takes none, for it covers the picture.
   */
  readonly opened?: (open: boolean) => void;
  /** Where a thing can be dragged to beyond the two sides: the page of the hotbar, which lies above this one. */
  readonly onto?: { over(x: number, y: number): void; drop(x: number, y: number, carries: string): boolean };
  /** Optional custom skinned cursor port for `grabbing` / `invalid` drag feedback. */
  readonly cursor?: CursorOverridePort;
  /** Told whenever an active pointer drag begins or ends (so radials/other overlays avoid colliding). */
  readonly onDragState?: (dragging: boolean) => void;
  /** Enables Shift+click inline stack-split dialog using `stepper.ts` (defaults to `true`). */
  readonly enableSplitDialog?: boolean;
  /** Optional callback invoked when the player confirms a custom split amount (falls back to half-pick if omitted). */
  readonly onSplitConfirm?: (request: { readonly own: boolean; readonly place: number; readonly key: string; readonly count: number }) => void;
  /** Enables compact uniform square icon sockets for grid views (`.is-compact-grid`). */
  readonly compactGrid?: boolean;
  /** Whether grid cells show corner mark numbers (`1`, `2`, ...). Defaults to `true`. */
  readonly showMarks?: boolean;
  readonly labels?: Partial<PackLabels>;
}

export interface PackLabels {
  readonly sort: string;
  readonly close: string;
  readonly nothing: string;
  /** What the button says that has everything shown again. */
  readonly all: string;
}

export const PACK_INTENT = 'worlds.pack';
export const PACK_CONTRACT = 'worlds.pack.v1';

/** How far the pointer goes with the button down before it is a drag, in pixels. */
const DRAGS_AFTER = 6;
/** How long a button is held for what somebody would mind, in milliseconds, as with the key. */
const HELD_AFTER = 350;
/** Within how long a second click on the same thing does what is offered, in milliseconds. */
const SECOND_WITHIN = 400;

interface Spot {
  readonly own: boolean;
  readonly place: number;
  /** Which of the places for what is worn it is. It isn't there for any other. */
  readonly worn?: string;
  readonly key: string | null;
}

interface Pressed {
  readonly pointer: number;
  readonly on: HTMLElement;
  readonly at: Spot;
  readonly x: number;
  readonly y: number;
  drags: boolean;
}

interface Side {
  readonly own: boolean;
  readonly element: HTMLElement;
  readonly title: HTMLElement;
  readonly holds: HTMLElement;
  readonly currency: HTMLElement;
  readonly load: HTMLElement;
  readonly full: HTMLElement;
  readonly places: HTMLElement;
  readonly sort: HTMLElement;
  readonly cells: Cell[];
  facts: PackSideFacts | null;
}

/** The facts together with the two sides, wherever those came from. */
type Shown = PackFacts & PackSidesFacts;

/** A button for a use that is held down, and what it said when it went down. */
interface Holding {
  readonly button: HTMLElement;
  readonly index: number;
  readonly meant: string;
  readonly since: number;
  /** It says something else since then, or has said it for a moment, and nobody meant that. */
  spoiled: boolean;
}

interface Cell {
  readonly element: HTMLElement;
  readonly mark: HTMLElement;
  readonly picture: ShownPicture;
  readonly text: HTMLElement;
  readonly count: HTMLElement;
  readonly about: HTMLElement;
}

/** A place for something that is worn, with what the player calls it. */
interface WornCell extends Cell {
  readonly name: HTMLElement;
}

/** What is to be seen of a place while something is chosen or carried. */
interface PlaceLook {
  readonly chosen: boolean;
  readonly carried: boolean;
  readonly mark: string;
  readonly whyNot: string | undefined;
}

/**
 * Draws what the player has open, two sides beside each other, and passes on what they do with the pointer. The game knows
 * everything: which place is chosen, what can be done there, and what is carried. So nothing is done here but asked for, and an
 * element stays the same one while its place is there, which keeps a press that has begun.
 *
 * It has no look of its own beyond where things stand. The game styles these classes: `worlds-pack`, `side`, `list`, `places`,
 * `place` with `chosen`, `carried`, `takes`, `cannot` and `faded`, `pictured` and `drawn`, and in it `mark`, `picture`, `text`, `count` and `about` with `why`, `uses`, `use` with `doing`, `cannot` and `minded`, `said`, `keys`,
 * `load` with `over`, and in it `full`, which is as wide as the side is full, `filters` with each `filter` and the one that is `on`,
 * `inside` beside `worlds-pack` in a game's own menu,
 * `gear` for what is worn, in which `places` has the columns and rows of the game and each `place` a `name`, with `beside` and in it `line`,
 * and with `pictured` and `drawn` too `amount` and `in-hand`, which show what is carried.
 *
 * No element takes the focus. The Engine gives a page's focused button the controller, and the game's own keys work this page.
 */
export function mountPack(root: HTMLElement, options: PackOptions): { readonly element: HTMLElement; show(facts: PackFacts | null): void; open(): void; back(): boolean; close(): void; dispose(): void } {
  const document = root.ownerDocument;
  const view = document.defaultView;
  const labels: PackLabels = { sort: 'Sort', close: 'Close', nothing: 'Nothing', all: 'Everything', ...options.labels };
  const make = (kind: string, className: string, parent?: HTMLElement): HTMLElement => {
    const element = document.createElement(kind);
    element.className = className;
    parent?.append(element);
    return element;
  };

  // It covers the window, so that a click beside the pack isn't one in the game.
  const inside = options.inside === true;
  const compactGrid = options.compactGrid === true;
  const showMarks = options.showMarks !== false;
  const element = make('div', inside ? 'worlds-pack inside' : 'worlds-pack');
  if (compactGrid) element.classList.add('is-compact-grid');
  if (!showMarks) element.classList.add('no-marks');
  element.setAttribute('role', inside ? 'group' : 'dialog');
  element.hidden = true;
  Object.assign(element.style, { pointerEvents: 'auto', touchAction: 'none', userSelect: 'none' });
  if (!inside) {
    element.setAttribute('data-rusty-ui-interactive', '');
    Object.assign(element.style, { position: 'fixed', inset: '0' });
  }
  const filters = make('div', 'filters', element);
  filters.hidden = true;
  const filterButtons: HTMLElement[] = [];
  const sides = make('div', 'sides', element);
  let facts: Shown | null = null;
  const kept = keepPart<PackSidesFacts>(options.ask);
  let holding: Holding | null = null;
  let pressed: Pressed | null = null;
  let heldTimer = 0;
  // It doesn't begin at nothing, so a page that is loaded again gives out other numbers.
  let presses = Date.now();
  let clicked: { readonly at: Spot; readonly when: number } | null = null;
  // What the pointer is over while something is dragged.
  let over: Spot | null = null;

  const button = (className: string, parent: HTMLElement, act: () => void): HTMLElement => {
    const made = make('div', className, parent);
    made.setAttribute('role', 'button');
    made.addEventListener('click', act);
    return made;
  };
  const side = (own: boolean): Side => {
    const whole = make('section', own ? 'side own' : 'side open', sides);
    const head = make('header', 'head', whole);
    const title = make('h2', 'title', head);
    const currency = make('span', 'currency', head);
    currency.hidden = true;
    const holds = make('span', 'holds', head);
    const sort = button('sort', head, () => options.ask({ act: 'sort', own }));
    sort.textContent = labels.sort;
    const load = make('div', 'load', whole);
    load.setAttribute('role', 'progressbar');
    load.hidden = true;
    const full = make('div', 'full', load);
    const places = make('div', 'places', whole);
    places.setAttribute('role', 'listbox');
    return { own, element: whole, title, holds, currency, load, full, places, sort, cells: [], facts: null };
  };
  const open = side(false);
  const own = side(true);
  const gear = make('section', 'side gear', sides);
  gear.hidden = true;
  const wornPlaces = make('div', 'places', gear);
  wornPlaces.setAttribute('role', 'listbox');
  const beside = make('div', 'beside', gear);
  const wornCells: WornCell[] = [];
  const besideLines: HTMLElement[] = [];
  const foot = make('div', 'foot', element);
  const said = make('p', 'said', foot);
  said.setAttribute('role', 'status');
  const amount = make('div', 'amount', foot);
  // What was picked up with the keys isn't at the pointer, so it is seen here.
  const carriedHere = makePicture(amount);
  const fewer = button('fewer', amount, () => options.ask({ act: 'more', many: -1 }));
  fewer.textContent = '−';
  const many = make('span', 'many', amount);
  const more = button('more', amount, () => options.ask({ act: 'more', many: 1 }));
  more.textContent = '+';
  const uses = make('div', 'uses', foot);
  const useButtons: HTMLElement[] = [];
  const close = button('close', foot, () => options.ask({ act: 'close' }));
  close.textContent = labels.close;
  close.hidden = inside;
  const keys = make('p', 'keys', foot);
  // In a menu it needs a layer above everything, or a menu that scrolls would cut it off and a dialog would hide it.
  const layer = inside ? make('div', 'in-hand-layer', element) : null;
  let layerIsUp = false;
  if (layer) {
    layer.setAttribute('popover', 'manual');
    Object.assign(layer.style, { position: 'fixed', inset: '0 auto auto 0', width: '0', height: '0', margin: '0', padding: '0', border: '0', overflow: 'visible', background: 'none', color: 'inherit', pointerEvents: 'none' });
  }
  const raise = (up: boolean): void => {
    if (!layer || layerIsUp === up) return;
    layerIsUp = up;
    if (up) layer.showPopover?.();
    else layer.hidePopover?.();
  };
  const inHand = make('div', 'in-hand', layer ?? element);
  inHand.hidden = true;
  Object.assign(inHand.style, { position: 'fixed', left: '0', top: '0', pointerEvents: 'none', willChange: 'transform', zIndex: 'var(--worlds-z-drag-ghost, 110)' });
  const carriedThere = makePicture(inHand);
  const held = make('span', 'held', inHand);
  // Why it can't lie where the pointer is. It stands beside the pointer, where they look.
  const against = make('span', 'why', inHand);

  // Inline stack-split dialog (Shift+click on a stack of 2+), built with shared stepper.ts.
  const enableSplitDialog = options.enableSplitDialog !== false;
  const splitBackdrop = make('div', 'worlds-pack-split', element);
  splitBackdrop.hidden = true;
  splitBackdrop.setAttribute('role', 'dialog');
  splitBackdrop.setAttribute('aria-modal', 'true');
  splitBackdrop.setAttribute('aria-label', 'Split stack');
  Object.assign(splitBackdrop.style, { position: 'fixed', inset: '0', display: 'flex', alignItems: 'center', justifyContent: 'center', background: 'var(--worlds-bg-scrim, rgb(0 0 0 / .6))', zIndex: 'var(--worlds-z-modal, 70)' });
  const splitBox = make('div', 'split-box', splitBackdrop);
  const splitTitle = make('h3', 'split-title', splitBox);
  const splitStepper: Stepper = createStepper('Split amount', { document });
  splitBox.append(splitStepper.element);
  const splitActs = make('div', 'split-acts', splitBox);
  let splitTarget: { readonly at: Spot; readonly count: number; readonly label: string } | null = null;
  const closeSplit = (): void => {
    splitTarget = null;
    splitBackdrop.hidden = true;
  };
  const confirmSplit = (): void => {
    if (!splitTarget || !splitTarget.at.key) {
      closeSplit();
      return;
    }
    const chosen = splitStepper.value();
    const { at } = splitTarget;
    closeSplit();
    if (options.onSplitConfirm) {
      options.onSplitConfirm({ own: at.own, place: at.place, key: at.key!, count: chosen });
    } else {
      options.ask({ act: 'pick', ...at, half: true });
    }
  };
  const splitCancelBtn = button('split-cancel', splitActs, closeSplit);
  splitCancelBtn.textContent = 'Cancel';
  const splitOkBtn = button('split-ok', splitActs, confirmSplit);
  splitOkBtn.textContent = 'Split';
  const openSplit = (at: Spot, count: number, label: string): void => {
    if (count < 2) return;
    splitTarget = { at, count, label };
    splitTitle.textContent = `Split ${label} (${count})`;
    splitStepper.limit(1, count - 1, Math.max(1, Math.floor(count / 2)));
    splitBackdrop.hidden = false;
    splitStepper.input.focus?.({ preventScroll: true });
  };
  root.append(element);
  const tooltips = mountTooltips(element);

  const wornAt = (target: EventTarget | null): number => {
    for (let one = target as HTMLElement | null; one && one !== element; one = one.parentElement) {
      const place = wornCells.findIndex((cell) => cell.element === one);
      if (place >= 0) return place;
    }
    return -1;
  };
  const cellOf = (target: EventTarget | null): { side: Side; place: number; cell: Cell | null } | null => {
    for (let one = target as HTMLElement | null; one && one !== element; one = one.parentElement) {
      for (const its of [open, own]) {
        const place = its.cells.findIndex((cell) => cell.element === one);
        if (place >= 0) return { side: its, place, cell: its.cells[place]! };
        // Beside the lines of a list, or in one with nothing in it, the list is meant.
        if (one === its.element && !its.facts?.hasPlaces) return { side: its, place: its.cells.length > 0 ? 0 : -1, cell: null };
      }
    }
    return null;
  };
  const wornSpot = (its: PackWornFacts): Spot => ({ own: true, place: -1, worn: its.id, key: its.holds?.key ?? null });
  const spotOf = (target: EventTarget | null): Spot | null => {
    const worn = facts?.worn?.places[wornAt(target)];
    if (worn) return wornSpot(worn);
    const found = cellOf(target);
    return found && { own: found.side.own, place: found.place, key: found.side.facts?.places[found.place]?.key ?? null };
  };
  /** One of the uses at the chosen place, as the page shows it now. */
  const useOf = (index: number): PackRequest | null => {
    const use = facts?.uses[index];
    if (!facts || !use) return null;
    const its = facts.onOwn ? facts.own : facts.open;
    const worn = facts.worn?.places[facts.chosenWorn ?? -1];
    if (worn) return { act: 'use', ...wornSpot(worn), verb: use.verb, words: use.words, carries: facts.carried?.key ?? null };
    return { act: 'use', own: facts.onOwn, place: facts.chosen, key: its?.places[facts.chosen]?.key ?? null, verb: use.verb, words: use.words, carries: facts.carried?.key ?? null };
  };
  const isChosen = (at: Spot, now: Shown): boolean => (at.worn === undefined ? now.chosen === at.place : now.worn?.places[now.chosenWorn ?? -1]?.id === at.worn);
  const doUse = (index: number, held: boolean): void => {
    const use = useOf(index);
    if (use) options.ask({ ...use, held, press: ++presses });
  };

  const whyNotAt = (at: Spot, now: Shown): string | undefined => {
    if (at.worn === undefined) return (at.own ? now.own : now.open)?.whyNot[at.place];
    return now.worn?.whyNot[now.worn.places.findIndex((one) => one.id === at.worn)];
  };
  const setDragCursor = (state: 'grabbing' | 'invalid' | null): void => {
    options.cursor?.setOverride('worlds-pack-drag', state);
  };
  const showWhy = (): void => {
    const why = (over && facts?.carried && whyNotAt(over, facts)) || '';
    set(against, why);
    if (pressed?.drags) {
      const invalid = over === null || why !== '';
      inHand.classList.toggle('is-invalid-drop', invalid);
      setDragCursor(invalid ? 'invalid' : 'grabbing');
    } else {
      inHand.classList.remove('is-invalid-drop');
    }
  };
  const follow = (event: PointerEvent): void => {
    inHand.style.transform = `translate3d(${(event.clientX + 12).toFixed(1)}px, ${(event.clientY + 12).toFixed(1)}px, 0)`;
    over = spotOf(document.elementFromPoint(event.clientX, event.clientY));
    showWhy();
  };
  const release = (): Pressed | null => {
    const was = pressed;
    pressed = over = null;
    inHand.hidden = true;
    inHand.classList.remove('is-invalid-drop');
    element.classList.remove('is-dragging');
    setDragCursor(null);
    raise(false);
    if (was?.drags) options.onDragState?.(false);
    if (was?.on.hasPointerCapture?.(was.pointer)) was.on.releasePointerCapture(was.pointer);
    return was;
  };
  /** The drag has come to nothing: another window, a pointer that was taken away, Escape, Tab, or a page that closes. */
  const cancel = (): void => {
    if (!release()?.drags) return;
    options.onto?.over(-1, -1);
    options.ask({ act: 'let-go' });
  };

  const onDown = (event: PointerEvent): void => {
    // Allow interacting with split dialog normally.
    if (!splitBackdrop.hidden) return;
    // Nothing here takes the focus from the game.
    event.preventDefault();
    if (pressed) {
      // Right-click mid-drag always cancels the active drag cleanly without touching inventory.
      if (event.button === 2) cancel();
      return;
    }
    if (event.button !== 0 && event.button !== 2) return;
    const at = spotOf(event.target);
    const cell = wornCells[wornAt(event.target)] ?? cellOf(event.target)?.cell;
    // Beside the lines something can only be put down.
    if (!at || (!cell && !facts?.carried)) return;
    if (event.button === 2) {
      options.ask(facts?.carried ? { act: 'let-go' } : { act: 'pick', ...at, half: true });
      return;
    }
    if (enableSplitDialog && event.shiftKey && !facts?.carried && at.key !== null) {
      const pile = (at.own ? facts?.own : facts?.open)?.places[at.place];
      if (pile && pile.count >= 2) {
        openSplit(at, pile.count, pile.text);
        return;
      }
    }
    const on = cell?.element ?? element;
    pressed = { pointer: event.pointerId, on, at, x: event.clientX, y: event.clientY, drags: false };
    on.setPointerCapture?.(event.pointerId);
  };
  const onMove = (event: PointerEvent): void => {
    if (!pressed || event.pointerId !== pressed.pointer) return;
    // The button came up where nobody could hear of it.
    if ((event.buttons & 1) === 0) {
      cancel();
      return;
    }
    if (!pressed.drags) {
      if (Math.hypot(event.clientX - pressed.x, event.clientY - pressed.y) < DRAGS_AFTER || pressed.at.key === null || facts?.carried) return;
      pressed.drags = true;
      tooltips.hide();
      element.classList.add('is-dragging');
      setDragCursor('grabbing');
      options.onDragState?.(true);
      options.ask({ act: 'pick', ...pressed.at });
    }
    inHand.hidden = false;
    raise(true);
    follow(event);
    // Only their own things go on the hotbar.
    if (pressed.at.own) options.onto?.over(event.clientX, event.clientY);
  };
  const onUp = (event: PointerEvent): void => {
    if (!pressed || event.pointerId !== pressed.pointer || event.button !== 0) return;
    const { at, drags } = release()!;
    const before = clicked;
    clicked = null;
    if (!drags) {
      const again = before !== null && before.at.own === at.own && before.at.place === at.place && before.at.worn === at.worn && before.at.key === at.key && event.timeStamp - before.when <= SECOND_WITHIN;
      if (facts?.carried) options.ask({ act: 'put', ...at, carries: facts.carried.key });
      // The first click has chosen it. Until the game has said so, its uses are those of something else.
      else if (again && at.key !== null && facts?.onOwn === at.own && isChosen(at, facts)) doUse(facts.doing, false);
      else {
        clicked = { at, when: event.timeStamp };
        options.ask({ act: 'choose', ...at });
      }
      return;
    }
    if (at.own && options.onto?.drop(event.clientX, event.clientY, at.key!)) return;
    const to = spotOf(document.elementFromPoint(event.clientX, event.clientY));
    options.ask(to ? { act: 'put', ...to, carries: at.key, dragged: true } : { act: 'let-go' });
  };
  const onKeyDown = (event: KeyboardEvent): void => {
    if (!splitBackdrop.hidden) {
      if (event.key === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
        closeSplit();
      } else if (event.key === 'Enter') {
        event.preventDefault();
        event.stopPropagation();
        confirmSplit();
      }
      return;
    }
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

  const set = (part: HTMLElement, text: string): void => {
    if (part.textContent !== text) part.textContent = text;
  };
  const chosenOf = (now: Shown): PackPlaceFacts | null | undefined => now.worn?.places[now.chosenWorn ?? -1]?.holds ?? (now.onOwn ? now.own : now.open)?.places[now.chosen];
  const carriedOf = (now: Shown, { own: isOwn, key }: { readonly own: boolean; readonly key: string }): PackPlaceFacts | null | undefined =>
    (isOwn ? now.worn?.places.find((there) => there.holds?.key === key)?.holds : null) ?? (isOwn ? now.own : now.open)?.places.find((there) => there?.key === key);
  const makeCell = (parent: HTMLElement): Cell => {
    const whole = make('div', 'place', parent);
    whole.setAttribute('role', 'option');
    return { element: whole, mark: make('span', 'mark', whole), picture: makePicture(whole), text: make('span', 'text', whole), count: make('span', 'count', whole), about: make('span', 'about', whole) };
  };
  const showCell = (cell: Cell, there: PackPlaceFacts | null, { chosen, carried, mark, whyNot }: PlaceLook): void => {
    set(cell.text, there?.text ?? '');
    cell.picture.show(there?.picture ?? '');
    set(cell.count, there && there.count > 0 ? String(there.count) : '');
    // Where they are with something in hand that can't lie there, the place itself says why.
    const says = chosen && whyNot && !carried;
    const shownMark = showMarks ? mark : '';
    set(cell.mark, shownMark);
    cell.mark.hidden = !showMarks || shownMark === '';
    set(cell.about, says ? whyNot : (there?.about ?? ''));
    cell.about.classList.toggle('why', Boolean(says));
    if (chosen && !cell.element.classList.contains('chosen')) cell.element.scrollIntoView?.({ block: 'nearest' });
    cell.element.classList.toggle('chosen', chosen);
    cell.element.classList.toggle('empty', there === null);
    cell.element.classList.toggle('carried', carried);
    cell.element.classList.toggle('faded', there?.faded === true);
    cell.element.classList.toggle('takes', whyNot === '' && !carried);
    cell.element.classList.toggle('cannot', whyNot !== undefined && whyNot !== '');
    cell.element.setAttribute('aria-selected', String(chosen));
    cell.element.title = whyNot ?? '';
    const autoTooltip = there
      ? `${there.text}${there.count > 1 ? ` ×${there.count}` : ''}${there.about ? `\n${there.about}` : ''}`
      : '';
    const tipText = says
      ? whyNot
      : (there?.tooltip || (whyNot && !carried ? whyNot : autoTooltip));
    if (tipText) cell.element.setAttribute('data-tooltip', tipText);
    else cell.element.removeAttribute('data-tooltip');
    if (there?.rarity) cell.element.setAttribute('data-rarity', there.rarity);
    else cell.element.removeAttribute('data-rarity');
  };
  const showGear = (now: PackGearFacts | null | undefined, all: Shown): void => {
    gear.hidden = !now;
    if (!now) return;
    while (wornCells.length > now.places.length) wornCells.pop()!.element.remove();
    now.places.forEach((its, place) => {
      let cell = wornCells[place];
      if (!cell) {
        const made = makeCell(wornPlaces);
        cell = { ...made, name: make('span', 'name', made.element) };
        wornCells.push(cell);
      }
      set(cell.name, its.name);
      cell.element.setAttribute('aria-label', its.name);
      cell.element.setAttribute('data-equip-slot', its.id);
      Object.assign(cell.element.style, { gridColumn: String(its.column + 1), gridRow: String(its.row + 1) });
      const carried = all.carried?.own === true && all.carried.key === its.holds?.key;
      showCell(cell, its.holds, { chosen: all.chosenWorn === place, carried, mark: '', whyNot: now.whyNot[place] });
    });
    gear.classList.toggle('chosen', (all.chosenWorn ?? -1) >= 0);
    while (besideLines.length < now.lines.length) besideLines.push(make('p', 'line', beside));
    besideLines.forEach((line, index) => {
      line.hidden = now.lines[index] === undefined;
      set(line, now.lines[index] ?? '');
    });
  };
  const showSide = (its: Side, now: PackSideFacts | null, all: Shown): void => {
    its.facts = now;
    its.element.hidden = now === null;
    if (!now) return;
    set(its.title, now.title);
    set(its.currency, now.currency ?? '');
    its.currency.hidden = !now.currency;
    set(its.holds, now.holds);
    its.load.hidden = !now.load;
    if (now.load) {
      const { has, most } = now.load;
      its.full.style.width = `${most > 0 ? Math.min(100, Math.max(0, (has / most) * 100)) : has > 0 ? 100 : 0}%`;
      its.load.classList.toggle('over', has > most);
      its.load.setAttribute('aria-valuemin', '0');
      its.load.setAttribute('aria-valuemax', String(most));
      its.load.setAttribute('aria-valuenow', String(Math.min(has, most)));
      its.load.setAttribute('aria-valuetext', now.holds || `${has} / ${most}`);
      its.load.setAttribute('aria-label', now.title);
    }
    its.sort.hidden = !now.hasPlaces;
    set(its.sort, now.sort || labels.sort);
    its.element.classList.toggle('list', !now.hasPlaces);
    its.places.style.gridTemplateColumns = compactGrid && now.hasPlaces
      ? `repeat(${now.columns}, var(--worlds-pack-slot-size, 54px))`
      : `repeat(${now.columns}, minmax(0, 1fr))`;
    while (its.cells.length > now.places.length) its.cells.pop()!.element.remove();
    now.places.forEach((there, place) => {
      let cell = its.cells[place];
      if (!cell) {
        cell = makeCell(its.places);
        its.cells.push(cell);
      }
      const carried = all.carried !== null && all.carried.own === its.own && all.carried.key === there?.key;
      showCell(cell, there, { chosen: all.onOwn === its.own && all.chosen === place, carried, mark: now.marks[place] ?? '', whyNot: now.whyNot[place] });
    });
    its.element.classList.toggle('chosen', all.onOwn === its.own && (all.chosenWorn ?? -1) < 0);
    its.places.setAttribute('data-nothing', now.places.length === 0 ? labels.nothing : '');
  };
  const showFilters = (names: readonly string[], on: number): void => {
    filters.hidden = names.length === 0;
    // The first one is for everything.
    while (filterButtons.length < names.length + 1) {
      const index = filterButtons.length - 1;
      filterButtons.push(button('filter', filters, () => options.ask({ act: 'filter', filter: index })));
    }
    filterButtons.forEach((one, place) => {
      one.hidden = place > names.length;
      set(one, place === 0 ? labels.all : (names[place - 1] ?? ''));
      one.classList.toggle('on', place - 1 === on);
      one.setAttribute('aria-pressed', String(place - 1 === on));
    });
  };
  const useButton = (index: number): HTMLElement => {
    // A press on it has begun when it goes down, and what somebody would mind has to be held. The button may say something else by
    // the time it comes up, and then nothing is done.
    const made = button('use', uses, () => {
      const was = holding?.button === made ? holding : null;
      holding = null;
      if (!was?.spoiled) doUse(index, was !== null && (view?.performance.now() ?? 0) - was.since >= HELD_AFTER);
    });
    made.addEventListener('pointerdown', () => {
      holding = { button: made, index, meant: JSON.stringify(useOf(index)), since: view?.performance.now() ?? 0, spoiled: false };
      made.classList.toggle('holding', facts?.uses[index]?.minded === true);
      view?.clearTimeout(heldTimer);
      heldTimer = view?.setTimeout(() => made.classList.remove('holding'), HELD_AFTER) ?? 0;
    });
    return made;
  };

  return {
    element,
    show(sent) {
      const was = facts !== null;
      if (!sent) {
        facts = holding = null;
        kept.forget();
        closeSplit();
        tooltips.hide();
        if (was) {
          // The game has let go of it already.
          release();
          element.hidden = true;
          options.opened?.(false);
        }
        return;
      }
      const sides = kept.take(sent.revision, sent.sides);
      if (!sides) return;
      const now: Shown = { ...sent, ...sides };
      facts = now;
      if (holding && JSON.stringify(useOf(holding.index)) !== holding.meant) {
        holding.spoiled = true;
        holding.button.classList.remove('holding');
      }
      showSide(open, now.open, now);
      showSide(own, now.own, now);
      showGear(now.worn, now);
      showFilters(now.filters ?? [], now.filter ?? -1);
      set(said, now.said);
      // Picked up with the keys it isn't at the pointer, so what it is stands here.
      set(many, now.carried ? `${now.many} ${now.carried.words}` : String(now.many));
      amount.hidden = now.many < 1 || (now.carried === null && chosenOf(now)?.count === 0);
      while (useButtons.length < now.uses.length) useButtons.push(useButton(useButtons.length));
      useButtons.forEach((one, index) => {
        const use = now.uses[index];
        one.hidden = use === undefined;
        if (!use) return;
        set(one, use.whyNot === '' ? use.words : `${use.words}: ${use.whyNot}`);
        one.classList.toggle('doing', index === now.doing);
        one.classList.toggle('cannot', use.whyNot !== '');
        one.classList.toggle('minded', use.minded);
      });
      set(keys, now.keys);
      const picture = now.carried ? carriedOf(now, now.carried)?.picture ?? '' : '';
      carriedHere.show(picture);
      carriedThere.show(picture);
      set(held, now.carried ? `${now.carried.words}${now.many > 1 ? ` ${now.many}` : ''}` : '');
      showWhy();
      if (!was) {
        element.hidden = false;
        options.opened?.(true);
      }
    },
    open: () => options.ask({ act: 'open' }),
    back() {
      if (facts === null) return false;
      if (!splitBackdrop.hidden) {
        closeSplit();
        return true;
      }
      if (pressed?.drags) {
        cancel();
        return true;
      }
      cancel();
      options.ask({ act: 'back' });
      return true;
    },
    close: () => options.ask({ act: 'close' }),
    dispose() {
      closeSplit();
      splitStepper.dispose();
      tooltips.dispose();
      release();
      document.removeEventListener('keydown', onKeyDown, true);
      document.removeEventListener('visibilitychange', onVisibility);
      document.documentElement?.removeEventListener?.('mouseleave', onLeave);
      view?.removeEventListener('blur', cancel);
      element.remove();
    },
  };
}
