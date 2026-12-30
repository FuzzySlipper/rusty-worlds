/** What `RustyWorlds.Presentation.MapPage` publishes, or null while no map is open. */
export interface MapFacts {
  readonly map: string;
  readonly name: string;
  /** Whether there are other maps to turn to. */
  readonly others: boolean;
  /** The last of what this page has asked for that is done. */
  readonly asked: number;
  readonly revision: number;
  /** What is drawn on it, or null once the page has said that it has it. */
  readonly shapes: readonly MapShapeFacts[] | null;
  /** What they have seen, for a map that draws itself. */
  readonly seen: MapSeenFacts | null;
  /** In metres, x to the east and y to the south. */
  readonly centre: MapSpot;
  readonly cross: MapSpot;
  /** How many metres are seen across the shorter side. */
  readonly across: number;
  readonly dragged: boolean;
  /** Where the player is, or null when they aren't on this map. */
  readonly here: { readonly x: number; readonly y: number; readonly yaw: number } | null;
  readonly points: readonly MapPointFacts[];
  readonly chosen: string | null;
  /** Whether what is chosen is a mark of their own. */
  readonly own: boolean;
  /** Whether they are asked if it shall go. */
  readonly asks: boolean;
  readonly writing: { readonly ready: string; readonly was: string; readonly types: boolean; readonly most: number } | null;
  readonly said: string;
  readonly keys: string;
}

export interface MapSpot {
  readonly x: number;
  readonly y: number;
}

export interface MapShapeFacts {
  readonly kind: string;
  readonly line: boolean;
  /** x and y by turns. */
  readonly points: readonly number[];
}

export interface MapSeenFacts {
  /** The side of a square in metres, and how many squares a piece has on each side. */
  readonly fine: number;
  readonly side: number;
  /** The storey they are on, or null when they aren't on this map. */
  readonly storey: number | null;
  /** The pieces here are those that are new since then, up to there. */
  readonly since: number;
  readonly upTo: number;
  readonly tiles: readonly { readonly x: number; readonly y: number; readonly storey: number; readonly squares: string }[];
}

export interface MapPointFacts {
  readonly id: string;
  readonly kind: string;
  readonly name: string;
  readonly x: number;
  readonly y: number;
  readonly first: boolean;
}

/** What is asked of the game. */
export interface MapRequest {
  readonly act: 'spot' | 'point' | 'drag' | 'dropped' | 'zoom' | 'other' | 'mark' | 'word' | 'remove' | 'back' | 'close' | 'have' | 'want';
  readonly map: string;
  readonly number?: number;
  readonly x?: number;
  readonly y?: number;
  readonly about?: boolean;
  readonly steps?: number;
  readonly id?: string;
  readonly words?: string;
  readonly revision?: number;
  readonly seen?: number;
}

export interface MapOptions {
  /** Asks the game: `(data) => context.intents.claim(MAP_INTENT, { kind: 'product-payload', contract: MAP_CONTRACT, data })`. */
  readonly ask: (request: MapRequest) => void;
  /** Told when a map opens and when it closes, for the pointer and the keys, as with the pack. */
  readonly opened?: (open: boolean) => void;
  /** Told when the player begins to type on a mark and when they are done, since the keyboard belongs to the page meanwhile. */
  readonly types?: (typing: boolean) => void;
  readonly labels?: Partial<MapLabels>;
}

export interface MapLabels {
  readonly nearer: string;
  readonly further: string;
  readonly other: string;
  readonly mark: string;
  readonly change: string;
  readonly remove: string;
  readonly sure: string;
  readonly close: string;
  readonly write: string;
  readonly cancel: string;
  /** What stands on the sheet until the drawing has come. */
  readonly waits: string;
  readonly north: string;
}

export interface MountedMap {
  readonly element: HTMLElement;
  show(facts: MapFacts | null): void;
  /** Takes one step back (cancels writing, drag or question first, then closes). False when closed. */
  back(): boolean;
  dispose(): void;
}

export const MAP_INTENT = 'worlds.map';
export const MAP_CONTRACT = 'worlds.map.v1';

/** How far the pointer goes with the button down before it is a drag, in pixels. */
const DRAGS_AFTER = 6;
/** How much of a wheel's turn is a step, in pixels. A notch is more than that and is one step. */
const NOTCH = 50;
const SVG = 'http://www.w3.org/2000/svg';
/** The marks of a square, as `RustyWorlds.Maps.SeenMap` has them, and the class each has. */
const SQUARES: Readonly<Record<string, string>> = { '.': 'floor', '+': 'low', '#': 'wall' };

/** The squares of one kind as one outline to fill, with those beside each other as one box. */
export function outline(squares: string, side: number, mark: string): string {
  let path = '';
  for (let y = 0; y < side; y++)
    for (let x = 0; x < side; x++) {
      if (squares[y * side + x] !== mark) continue;
      const from = x;
      while (x + 1 < side && squares[y * side + x + 1] === mark) x++;
      path += `M${from} ${y}h${x + 1 - from}v1h${from - x - 1}z`;
    }
  return path;
}

/**
 * Draws the map that the player has open and passes on what they do there. They pull it along with the pointer, turn the wheel to zoom about
 * what the pointer is on, and click on a spot or on what lies there. A click counts also where it could have been the beginning of a pull.
 *
 * It has no look of its own beyond where things stand. The game styles these classes: `worlds-map`, `panel`, `head`, `title`, `sheet` with
 * `pulled`, `land` and in it `shape` with the kind the game gave it, `tiles` with `beneath` for another storey, `floor`, `low` and `wall`, `point`
 * with its kind and `chosen`, `pip`, `name`, `here`, `cross`, `waits`, `said`, `keys`, `writing` with `text` and `ready`, and every `button`.
 *
 * No element takes the focus but the line in which words are typed, and only when the game says that they have a keyboard before them.
 */
export function mountMap(root: HTMLElement, options: MapOptions): MountedMap {
  const document = root.ownerDocument;
  const view = document.defaultView;
  const labels: MapLabels = {
    nearer: 'Nearer', further: 'Further off', other: 'Another map', mark: 'Put a mark', change: 'Write something else', remove: 'Take it out', sure: 'Yes, take it out',
    close: 'Close', write: 'Done', cancel: 'Never mind', waits: 'The map is coming', north: 'N', ...options.labels,
  };
  const make = (kind: string, className: string, parent?: HTMLElement): HTMLElement => {
    const element = document.createElement(kind);
    element.className = className;
    parent?.append(element);
    return element;
  };
  const draw = (kind: string, className: string, parent: Element): SVGElement => {
    const element = document.createElementNS(SVG, kind) as SVGElement;
    element.setAttribute('class', className);
    parent.append(element);
    return element;
  };
  const button = (className: string, parent: HTMLElement, label: string, act: () => void): HTMLElement => {
    const made = make('div', `button ${className}`, parent);
    made.setAttribute('role', 'button');
    made.textContent = label;
    made.addEventListener('click', act);
    return made;
  };

  let facts: MapFacts | null = null;
  let sent = 0;
  const ask = (act: MapRequest['act'], more: Partial<MapRequest> = {}): void => {
    if (facts) options.ask({ act, map: facts.map, number: ++sent, ...more });
  };

  const element = make('div', 'worlds-map');
  element.setAttribute('role', 'dialog');
  element.setAttribute('data-rusty-ui-interactive', '');
  element.hidden = true;
  Object.assign(element.style, { position: 'fixed', inset: '0', pointerEvents: 'auto', touchAction: 'none', userSelect: 'none' });
  const panel = make('div', 'panel', element);
  const head = make('div', 'head', panel);
  const title = make('h2', 'title', head);
  const other = button('other', head, labels.other, () => ask('other'));
  button('further', head, '−', () => ask('zoom', { steps: -1 })).setAttribute('aria-label', labels.further);
  button('nearer', head, '+', () => ask('zoom', { steps: 1 })).setAttribute('aria-label', labels.nearer);
  button('close', head, labels.close, () => ask('close'));
  const sheet = make('div', 'sheet', panel);
  Object.assign(sheet.style, { position: 'relative', overflow: 'hidden' });
  const land = draw('svg', 'land', sheet);
  Object.assign(land.style, { position: 'absolute', inset: '0', width: '100%', height: '100%', overflow: 'visible', pointerEvents: 'none' });
  const shapes = draw('g', 'shapes', land);
  const ground = draw('g', 'ground', land);
  const over = make('div', 'points', sheet);
  Object.assign(over.style, { position: 'absolute', inset: '0', pointerEvents: 'none' });
  const north = make('span', 'north', sheet);
  north.textContent = labels.north;
  north.setAttribute('aria-hidden', 'true');
  north.style.pointerEvents = 'none';
  const stands = (one: HTMLElement): HTMLElement => {
    Object.assign(one.style, { position: 'absolute', transform: 'translate(-50%, -50%)' });
    return one;
  };
  const here = stands(make('span', 'here', over));
  const cross = stands(make('span', 'cross', over));
  const waits = stands(make('p', 'waits', sheet));
  Object.assign(waits.style, { left: '50%', top: '30%', margin: '0', pointerEvents: 'none' });
  waits.textContent = labels.waits;
  waits.hidden = true;
  const foot = make('div', 'foot', panel);
  const said = make('p', 'said', foot);
  said.setAttribute('role', 'status');
  const acts = make('div', 'acts', foot);
  const mark = button('mark', acts, labels.mark, () => ask('mark'));
  const remove = button('remove', acts, labels.remove, () => ask('remove'));
  const writing = make('div', 'writing', foot);
  writing.hidden = true;
  const text = make('input', 'text', writing) as HTMLInputElement;
  text.type = 'text';
  text.autocomplete = 'off';
  const ready = make('div', 'ready', writing);
  // Whether they have taken one of the words that stand ready, and not typed since. The game knows which one, also when they are quicker
  // than the page hears of it.
  let picked = false;
  const pick = (steps: number): void => {
    picked = true;
    if (steps !== 0) ask('word', { steps });
    else if (facts?.writing) text.value = facts.writing.ready;
  };
  text.addEventListener('input', () => (picked = false));
  button('before', ready, '‹', () => pick(-1));
  const word = button('word', ready, '', () => pick(0));
  button('next', ready, '›', () => pick(1));
  const write = (): void => ask('mark', { words: picked || !facts?.writing?.types ? '' : text.value });
  button('write', writing, labels.write, write);
  button('cancel', writing, labels.cancel, () => ask('back'));
  const keys = make('p', 'keys', foot);
  root.append(element);

  const points = new Map<string, { readonly element: HTMLElement; readonly name: HTMLElement; kind: string }>();
  const tiles = new Map<string, { readonly element: SVGElement; readonly storey: number }>();
  let shown = '';
  let hasShapes: number | null = null;
  let hasSeen = 0;
  let told = '';
  let typing = false;
  let turned = 0;
  // Where the page itself has pulled the map to, until the game has it there too.
  let pulled: { readonly at: MapSpot; readonly until: number } | null = null;
  let pressed: { readonly pointer: number; readonly x: number; readonly y: number; readonly point: string | null; readonly centre: MapSpot; drags: boolean; known: boolean } | null = null;

  const set = (part: HTMLElement, words: string): void => {
    if (part.textContent !== words) part.textContent = words;
  };
  /** How many pixels a metre is, and where the middle of the sheet is in the window. */
  const measure = (): { scale: number; x: number; y: number; width: number; height: number } => {
    const box = sheet.getBoundingClientRect();
    return { scale: Math.max(1, Math.min(box.width, box.height)) / (facts?.across || 1), x: box.left + box.width / 2, y: box.top + box.height / 2, width: box.width, height: box.height };
  };
  const centre = (): MapSpot => pulled?.at ?? facts!.centre;
  const spot = (x: number, y: number): MapSpot => {
    const by = measure();
    const middle = centre();
    return { x: middle.x + (x - by.x) / by.scale, y: middle.y + (y - by.y) / by.scale };
  };
  const pointAt = (target: EventTarget | null): string | null => {
    for (let one = target as HTMLElement | null; one && one !== element; one = one.parentElement)
      for (const [id, its] of points) if (its.element === one) return id;
    return null;
  };

  /** Puts everything where it is seen from the middle of the view. */
  const place = (): void => {
    if (!facts) return;
    const by = measure();
    const middle = centre();
    const wide = by.width / by.scale;
    const high = by.height / by.scale;
    land.setAttribute('viewBox', `${middle.x - wide / 2} ${middle.y - high / 2} ${wide || 1} ${high || 1}`);
    const put = (one: HTMLElement, at: MapSpot): readonly [number, number] => {
      const x = by.width / 2 + (at.x - middle.x) * by.scale;
      const y = by.height / 2 + (at.y - middle.y) * by.scale;
      one.style.left = `${x.toFixed(1)}px`;
      one.style.top = `${y.toFixed(1)}px`;
      return [x, y];
    };
    put(cross, facts.cross);
    here.hidden = facts.here === null;
    if (facts.here) {
      put(here, facts.here);
      here.style.transform = `translate(-50%, -50%) rotate(${facts.here.yaw.toFixed(3)}rad)`;
    }
    // A name that would lie on another isn't shown. The chosen one comes before all, and then those that come first.
    const named: (readonly [number, number])[] = [];
    const rank = (one: MapPointFacts): number => (one.id === facts!.chosen ? 0 : one.first ? 1 : 2);
    for (const one of [...facts.points].sort((a, b) => rank(a) - rank(b))) {
      const its = points.get(one.id)!;
      const at = put(its.element, one);
      const free = one.id === facts.chosen || !named.some(([x, y]) => Math.abs(x - at[0]) < 90 && Math.abs(y - at[1]) < 20);
      its.name.hidden = !free;
      if (free) named.push(at);
    }
  };

  const release = (): typeof pressed => {
    const was = pressed;
    pressed = null;
    sheet.classList.toggle('pulled', false);
    if (was && sheet.hasPointerCapture?.(was.pointer)) sheet.releasePointerCapture(was.pointer);
    return was;
  };
  /** They let go of the map where it is now. */
  const drop = (): void => {
    const was = release();
    if (!was?.drags || !pulled) return;
    const at = pulled.at;
    ask('dropped', { x: at.x, y: at.y });
    pulled = { at, until: sent };
  };
  const onDown = (event: PointerEvent): void => {
    if (event.target !== text) event.preventDefault();
    if (event.button === 2) ask('back');
    if (pressed || event.button !== 0 || !facts) return;
    let on = event.target as HTMLElement | null;
    while (on && on !== sheet) on = on.parentElement;
    if (!on) return;
    pressed = { pointer: event.pointerId, x: event.clientX, y: event.clientY, point: pointAt(event.target), centre: centre(), drags: false, known: false };
    sheet.setPointerCapture?.(event.pointerId);
  };
  const onMove = (event: PointerEvent): void => {
    if (!pressed || event.pointerId !== pressed.pointer) return;
    // The button came up where nobody could hear of it.
    if ((event.buttons & 1) === 0) {
      drop();
      return;
    }
    const x = event.clientX - pressed.x;
    const y = event.clientY - pressed.y;
    if (!pressed.drags) {
      if (Math.hypot(x, y) < DRAGS_AFTER) return;
      pressed.drags = true;
      sheet.classList.toggle('pulled', true);
      ask('drag');
    }
    const { scale } = measure();
    // From where it was when they took hold of it, so that nothing adds up.
    pulled = { at: { x: pressed.centre.x - x / scale, y: pressed.centre.y - y / scale }, until: Infinity };
    place();
  };
  const onUp = (event: PointerEvent): void => {
    if (!pressed || event.pointerId !== pressed.pointer || event.button !== 0) return;
    if (pressed.drags) {
      drop();
      return;
    }
    const { point } = release()!;
    if (point !== null) ask('point', { id: point });
    else ask('spot', spot(event.clientX, event.clientY));
  };
  const onWheel = (event: WheelEvent): void => {
    event.preventDefault();
    event.stopPropagation();
    if (pressed?.drags || !facts) return;
    const by = event.deltaY * (event.deltaMode === 0 ? 1 : NOTCH);
    turned = Math.abs(by) >= NOTCH ? by : turned + by;
    if (Math.abs(turned) < NOTCH) return;
    const steps = turned < 0 ? 1 : -1;
    turned = 0;
    ask('zoom', { steps, about: true, ...spot(event.clientX, event.clientY) });
  };
  const onMenu = (event: Event): void => event.preventDefault();
  element.addEventListener('pointerdown', onDown);
  element.addEventListener('mousedown', (event) => {
    if (event.target !== text) event.preventDefault();
  });
  element.addEventListener('pointermove', onMove);
  element.addEventListener('pointerup', onUp);
  element.addEventListener('pointercancel', drop);
  element.addEventListener('lostpointercapture', (event) => {
    if (pressed && (event as PointerEvent).pointerId === pressed.pointer) drop();
  });
  element.addEventListener('wheel', onWheel as EventListener, { passive: false });
  element.addEventListener('contextmenu', onMenu);
  // What is typed there is for nobody else.
  const onKey = (event: KeyboardEvent): void => {
    event.stopPropagation();
    if (event.isComposing || event.type !== 'keydown' || event.defaultPrevented) return;
    if (event.key === 'Enter') write();
    else if (event.key === 'Escape') {
      if (!event.repeat) ask('back');
    } else if (event.key === 'ArrowUp' || event.key === 'ArrowDown') pick(event.key === 'ArrowUp' ? -1 : 1);
    else return;
    event.preventDefault();
  };
  for (const name of ['keydown', 'keyup', 'keypress'] as const) text.addEventListener(name, onKey);
  const onResize = (): void => place();
  view?.addEventListener('blur', drop);
  view?.addEventListener('resize', onResize);

  const clear = (): void => {
    for (const one of points.values()) one.element.remove();
    points.clear();
    for (const one of tiles.values()) one.element.remove();
    tiles.clear();
    while (shapes.lastChild) shapes.lastChild.remove();
    (hasShapes = null), (hasSeen = 0), (told = ''), (shown = '');
  };
  const drawShapes = (all: readonly MapShapeFacts[]): void => {
    while (shapes.lastChild) shapes.lastChild.remove();
    for (const one of all) draw(one.line ? 'polyline' : 'polygon', `shape ${one.kind}`, shapes).setAttribute('points', one.points.join(' '));
  };
  const drawSeen = (seen: MapSeenFacts): void => {
    for (const one of seen.tiles) {
      const key = `${one.x} ${one.y} ${one.storey}`;
      tiles.get(key)?.element.remove();
      const size = seen.fine * seen.side;
      const piece = draw('g', 'tiles', ground);
      piece.setAttribute('transform', `translate(${one.x * size} ${one.y * size}) scale(${seen.fine})`);
      for (const [square, kind] of Object.entries(SQUARES)) {
        const path = outline(one.squares, seen.side, square);
        if (path) draw('path', kind, piece).setAttribute('d', path);
      }
      tiles.set(key, { element: piece, storey: one.storey });
    }
  };
  const type = (on: boolean): void => {
    if (typing === on) return;
    typing = on;
    options.types?.(on);
    if (on) text.focus();
    else text.blur();
  };

  return {
    element,
    show(now) {
      const was = facts;
      facts = now;
      element.hidden = now === null;
      if (!now) {
        release();
        pulled = null;
        clear();
        type(false);
        if (was) options.opened?.(false);
        return;
      }
      if (!was) options.opened?.(true);
      if (shown !== now.map) {
        release();
        pulled = null;
        clear();
        shown = now.map;
      }
      if (pressed?.drags) {
        pressed.known ||= now.dragged;
        // They went back meanwhile, or a key has ended it.
        if (pressed.known && !now.dragged) {
          release();
          pulled = null;
        }
      } else if (pulled && now.asked >= pulled.until) pulled = null;
      element.setAttribute('aria-label', now.name);
      set(title, now.name);
      other.hidden = !now.others;

      if (now.shapes && hasShapes !== now.revision) {
        drawShapes(now.shapes);
        hasShapes = now.revision;
      }
      if (now.seen && now.seen.since <= hasSeen && now.seen.upTo > hasSeen) {
        drawSeen(now.seen);
        hasSeen = now.seen.upTo;
      }
      // Said once for each, and again when the map was put away and is shown again, as while another scene loads. A page that has only just come has nothing, and asks for it.
      const lacks = (now.shapes === null && hasShapes !== now.revision) || (now.seen !== null && now.seen.since > hasSeen);
      waits.hidden = !lacks;
      const news = lacks ? `want ${now.revision} ${now.seen?.since}` : now.shapes || (now.seen && now.seen.since < hasSeen) ? `have ${hasShapes} ${hasSeen}` : '';
      if (news && news !== told) options.ask(lacks ? { act: 'want', map: now.map } : { act: 'have', map: now.map, revision: hasShapes!, seen: hasSeen });
      if (news) told = news;
      if (now.seen) for (const one of tiles.values()) one.element.classList.toggle('beneath', now.seen.storey !== null && one.storey !== now.seen.storey);

      const gone = new Set(points.keys());
      for (const one of now.points) {
        gone.delete(one.id);
        let its = points.get(one.id);
        if (!its) {
          const whole = stands(make('span', 'point', over));
          whole.style.pointerEvents = 'auto';
          make('span', 'pip', whole);
          its = { element: whole, name: make('span', 'name', whole), kind: '' };
          points.set(one.id, its);
        }
        if (its.kind !== one.kind) {
          its.kind = one.kind;
          its.element.className = `point ${one.kind}`;
        }
        its.element.classList.toggle('chosen', one.id === now.chosen);
        set(its.name, one.name);
      }
      for (const id of gone) {
        points.get(id)!.element.remove();
        points.delete(id);
      }
      set(said, now.said);
      set(keys, now.keys);
      acts.hidden = now.writing !== null;
      set(mark, now.own ? labels.change : labels.mark);
      remove.hidden = !now.own;
      set(remove, now.asks ? labels.sure : labels.remove);
      if (now.writing && !was?.writing) (text.value = now.writing.was), (picked = false);
      else if (now.writing && picked) text.value = now.writing.ready;
      writing.hidden = now.writing === null;
      if (now.writing) {
        text.maxLength = now.writing.most;
        text.placeholder = now.writing.ready;
        text.hidden = !now.writing.types;
        set(word, now.writing.ready);
      }
      type(now.writing?.types === true);
      place();
    },
    back() {
      if (facts === null) return false;
      release();
      pulled = null;
      ask('back');
      return true;
    },
    dispose() {
      release();
      type(false);
      view?.removeEventListener('blur', drop);
      view?.removeEventListener('resize', onResize);
      element.remove();
    },
  };
}
