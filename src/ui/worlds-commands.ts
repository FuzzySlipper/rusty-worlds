/** What `RustyWorlds.Presentation.CommandsPage` publishes, or null while the ring is closed. */
export interface CommandsFacts {
  readonly title: string;
  readonly hasBack: boolean;
  /** Clockwise from the top. Null is a direction in which there is nothing. */
  readonly lines: readonly (CommandLineFacts | null)[];
  /** Which one they point at, or -1. */
  readonly pointed: number;
  readonly said: string;
  readonly keys: string;
  /** The buttons of the mouse that open the ring, as the browser numbers them. */
  readonly buttons: readonly number[];
}

export interface CommandLineFacts {
  readonly words: string;
  readonly whyNot: string;
  readonly opens: boolean;
  /** What it asks for, or null when it opens another ring. */
  readonly key: string | null;
}

/** What is asked of the game. It says what the page showed in the direction that is meant. */
export interface CommandsRequest {
  readonly act: 'point' | 'choose' | 'take' | 'back' | 'close' | 'let-go';
  readonly line?: number;
  readonly words?: string | null;
}

export interface CommandsOptions {
  /** Asks the game: `(data) => context.intents.claim(COMMANDS_INTENT, { kind: 'product-payload', contract: COMMANDS_CONTRACT, data })`. */
  readonly ask: (request: CommandsRequest) => void;
  /** Told when the ring opens and closes, for the pointer and the keys, as with the pack: it is free while the ring is there. */
  readonly opened?: (open: boolean) => void;
  /** Where a line can be dragged to: the page of the hotbar. Left out, none can. */
  readonly onto?: { over(x: number, y: number): void; drop(x: number, y: number, carries: string): boolean };
  /** Told when a line that was dragged is let go of anywhere else. */
  readonly letGo?: () => void;
  readonly labels?: Partial<CommandsLabels>;
}

export interface CommandsLabels {
  readonly back: string;
  readonly close: string;
}

export const COMMANDS_INTENT = 'worlds.commands';
export const COMMANDS_CONTRACT = 'worlds.commands.v1';

/** How far a mouse goes before it means it, in pixels. One that lies still, or is only bumped, leaves the stick alone. */
const MEANS_IT = 4;
/** How far it goes with the button down before it is a drag. */
const DRAGS_AFTER = 6;
/** How much of the ring, from its middle, points nowhere. */
const MIDDLE = .3;

/**
 * Draws the ring of commands and tells the game in which direction the pointer is. Nothing small has to be hit: a click anywhere in a
 * direction chooses what is there, and one in the middle goes back. Until the pointer has come into the ring its direction is taken
 * from where it was when the ring opened, so that a short push of the mouse is enough.
 *
 * It has no look of its own beyond where things stand. The game styles these classes: `worlds-commands`, `ring`, `line` with
 * `chosen`, `cannot`, `opens` and `empty`, `middle`, `title`, `said`, `back`, `keys`, `in-hand`.
 *
 * No element takes the focus, as with the pack.
 */
export function mountCommands(root: HTMLElement, options: CommandsOptions): { readonly element: HTMLElement; show(facts: CommandsFacts | null): void; back(): boolean; dispose(): void } {
  const document = root.ownerDocument;
  const view = document.defaultView;
  const labels: CommandsLabels = { back: 'Back', close: 'Close', ...options.labels };
  const make = (kind: string, className: string, parent?: HTMLElement): HTMLElement => {
    const element = document.createElement(kind);
    element.className = className;
    parent?.append(element);
    return element;
  };
  const element = make('div', 'worlds-commands');
  element.setAttribute('data-rusty-ui-interactive', '');
  element.setAttribute('role', 'dialog');
  element.hidden = true;
  Object.assign(element.style, { position: 'fixed', inset: '0', pointerEvents: 'auto', touchAction: 'none', userSelect: 'none' });
  const ring = make('div', 'ring', element);
  const middle = make('div', 'middle', ring);
  Object.assign(middle.style, { position: 'absolute', left: '50%', top: '50%', transform: 'translate(-50%, -50%)' });
  const title = make('h2', 'title', middle);
  const said = make('p', 'said', middle);
  said.setAttribute('role', 'status');
  const back = make('span', 'back', middle);
  const keys = make('p', 'keys', element);
  const inHand = make('div', 'in-hand', element);
  inHand.hidden = true;
  Object.assign(inHand.style, { position: 'fixed', pointerEvents: 'none' });
  root.append(element);

  interface Line { readonly element: HTMLElement; readonly text: HTMLElement }
  const lines: Line[] = [];
  let facts: CommandsFacts | null = null;
  // Where the mouse was when it last meant nothing, whether it has moved on purpose since, and whether it has been in the ring.
  let from: { readonly x: number; readonly y: number } | null = null;
  let means = false;
  let inside = false;
  let last: { readonly x: number; readonly y: number } | null = null;
  // Which line the page has asked for last. When the game says another, somebody used the stick or the keys.
  let told = -1;
  let pressed: { readonly pointer: number; readonly line: number | null; readonly x: number; readonly y: number; readonly of: string; drags: boolean } | null = null;

  const rest = (at: typeof last): void => {
    from = at;
    means = false;
  };
  /** Which line is in the direction of the pointer, null for the middle. */
  const toward = (x: number, y: number): number | null => {
    const count = facts?.lines.length ?? 0;
    const box = ring.getBoundingClientRect();
    const radius = box.width / 2;
    let right = x - (box.left + radius);
    let down = y - (box.top + box.height / 2);
    if (Math.hypot(right, down) <= radius) inside = true;
    else if (!inside && from) [right, down] = [x - from.x, y - from.y];
    if (inside && Math.hypot(right, down) < radius * MIDDLE) return null;
    const turn = Math.atan2(right, -down) / (2 * Math.PI);
    return count === 0 ? null : Math.round((turn + 1) * count) % count;
  };
  const askFor = (act: 'point' | 'choose' | 'take', line: number): void => {
    told = line;
    options.ask({ act, line, words: facts?.lines[line]?.words ?? null });
  };
  const release = (): typeof pressed => {
    const was = pressed;
    pressed = null;
    inHand.hidden = true;
    if (was && element.hasPointerCapture?.(was.pointer)) element.releasePointerCapture(was.pointer);
    return was;
  };
  const cancel = (): void => {
    if (!release()?.drags) return;
    options.onto?.over(-1, -1);
    options.letGo?.();
  };

  // The buttons that went down here. Whoever holds a key to point with the mouse would lose that key if the game's page heard of what
  // the mouse does on the ring, so it hears only of the end of a button that it had before.
  const mine = new Set<number>();
  const opens = (button: number): boolean => facts?.buttons.includes(button) === true;

  const onDown = (event: PointerEvent): void => {
    event.preventDefault();
    event.stopPropagation();
    mine.add(event.button);
    if (pressed) return;
    if (event.button === 2 || (event.button !== 0 && opens(event.button))) options.ask({ act: 'back' });
    if (event.button !== 0) return;
    const on = lines.findIndex((line) => {
      for (let one = event.target as HTMLElement | null; one && one !== element; one = one.parentElement) if (one === line.element) return true;
      return false;
    });
    pressed = { pointer: event.pointerId, line: on >= 0 ? on : toward(event.clientX, event.clientY), x: event.clientX, y: event.clientY, of: on >= 0 ? facts?.lines[on]?.key ?? '' : '', drags: false };
    element.setPointerCapture?.(event.pointerId);
  };
  const onMove = (event: PointerEvent): void => {
    event.stopPropagation();
    const now = { x: event.clientX, y: event.clientY };
    last = now;
    if (pressed) {
      if (event.pointerId !== pressed.pointer) return;
      if ((event.buttons & 1) === 0) {
        cancel();
        return;
      }
      if (!pressed.drags) {
        if (pressed.of === '' || pressed.line === null || !options.onto || Math.hypot(now.x - pressed.x, now.y - pressed.y) < DRAGS_AFTER) return;
        pressed.drags = true;
        askFor('take', pressed.line);
        inHand.textContent = facts?.lines[pressed.line]?.words ?? '';
      }
      inHand.hidden = false;
      inHand.style.left = `${now.x}px`;
      inHand.style.top = `${now.y}px`;
      options.onto?.over(now.x, now.y);
      return;
    }
    if (!from) rest(now);
    if (!means && Math.hypot(now.x - from!.x, now.y - from!.y) < MEANS_IT) return;
    means = true;
    const line = toward(now.x, now.y);
    if (line !== null && line !== told) askFor('point', line);
  };
  const onUp = (event: PointerEvent): void => {
    if (mine.delete(event.button)) event.stopPropagation();
    else {
      if (!opens(event.button)) return;
      event.preventDefault();
      options.ask({ act: 'let-go' });
      return;
    }
    if (!pressed || event.pointerId !== pressed.pointer || event.button !== 0) return;
    const was = release()!;
    if (was.drags) {
      if (!options.onto?.drop(event.clientX, event.clientY, was.of)) options.letGo?.();
    } else if (was.line === null) options.ask({ act: 'back' });
    else askFor('choose', was.line);
  };
  const onMenu = (event: Event): void => event.preventDefault();
  element.addEventListener('pointerdown', onDown);
  element.addEventListener('mousedown', onMenu);
  element.addEventListener('mouseup', onMenu);
  element.addEventListener('auxclick', onMenu);
  element.addEventListener('pointermove', onMove);
  element.addEventListener('pointerup', onUp);
  element.addEventListener('pointercancel', cancel);
  element.addEventListener('lostpointercapture', (event) => {
    if (pressed && (event as PointerEvent).pointerId === pressed.pointer) cancel();
  });
  element.addEventListener('contextmenu', onMenu);
  view?.addEventListener('blur', cancel);

  const set = (part: HTMLElement, text: string): void => {
    if (part.textContent !== text) part.textContent = text;
  };
  return {
    element,
    show(now) {
      const was = facts;
      facts = now;
      if (!now) {
        if (was) {
          release();
          mine.clear();
          element.hidden = true;
          from = last = null;
          [means, inside, told] = [false, false, -1];
          options.opened?.(false);
        }
        return;
      }
      // Another ring has nothing pointed at yet, and a stick has moved on from where the mouse lies.
      if (was && (was.title !== now.title || (now.pointed !== was.pointed && now.pointed !== told))) {
        told = now.pointed;
        rest(last);
      }
      set(title, now.title);
      set(said, now.said);
      set(back, now.hasBack ? labels.back : labels.close);
      set(keys, now.keys);
      while (lines.length > now.lines.length) lines.pop()!.element.remove();
      now.lines.forEach((its, index) => {
        let line = lines[index];
        if (!line) {
          const whole = make('div', 'line', ring);
          whole.setAttribute('role', 'option');
          line = { element: whole, text: make('span', 'text', whole) };
          lines.push(line);
        }
        const turn = (index / now.lines.length) * 2 * Math.PI;
        Object.assign(line.element.style, { position: 'absolute', left: `${50 + 40 * Math.sin(turn)}%`, top: `${50 - 40 * Math.cos(turn)}%`, transform: 'translate(-50%, -50%)' });
        set(line.text, its?.words ?? '');
        line.element.classList.toggle('chosen', index === now.pointed);
        line.element.classList.toggle('cannot', its !== null && its.whyNot !== '');
        line.element.classList.toggle('opens', its?.opens === true);
        line.element.classList.toggle('empty', its === null);
        line.element.setAttribute('aria-selected', String(index === now.pointed));
      });
      if (!was) {
        element.hidden = false;
        options.opened?.(true);
      }
    },
    back() {
      if (facts === null) return false;
      cancel();
      options.ask({ act: 'back' });
      return true;
    },
    dispose() {
      release();
      view?.removeEventListener('blur', cancel);
      element.remove();
    },
  };
}
