import type { CursorOverridePort } from './worlds-cursor.js';

/** What `RustyWorlds.Presentation.CommandsPage` publishes for an open "Number…" picker, or null. */
export interface CommandsNumberFacts {
  readonly title: string;
  readonly unit: string;
  readonly least: number;
  readonly most: number | null;
  readonly value: number | null;
  readonly whole: boolean;
  readonly minded: boolean;
  readonly typed: string | null;
  /** Short verb shown on the confirm button (such as "Take"), combined with the live amount ("Take 3"). */
  readonly verb?: string;
  /** True when the player is on a keyboard and the input should take focus; false on a controller. */
  readonly types: boolean;
}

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
  /** Keyboard `event.code` values that opened the ring (such as `"KeyQ"` or `"KeyE"`), so releasing the opener over the unlocked page sends `let-go`. */
  readonly openKeys?: readonly string[];
  /** Live state of an open inline "Number…" picker in the centre, or null. */
  readonly number?: CommandsNumberFacts | null;
}

export interface CommandLineFacts {
  readonly words: string;
  readonly whyNot: string;
  readonly opens: boolean;
  /** What it asks for (draggable onto a hotbar), or null when it opens another ring or is a transient thing use. */
  readonly key: string | null;
  /** Short key badge (such as "1".."8") for direct number selection, or "". */
  readonly label?: string;
  /** Whether somebody would mind doing this (requires holding 350 ms to confirm). */
  readonly minded?: boolean;
  /** Whether a keyboard or controller confirmation key is currently holding this slice. */
  readonly holding?: boolean;
  /** Optional semantic icon key rendered beside/above the slice label via `options.renderIcon`. */
  readonly icon?: string;
  /** Optional short description displayed in the centre hub when this slice is pointed at. */
  readonly description?: string;
  /** Optional hotkey hint displayed in the centre hub (such as "C", "I", "J", "M"). */
  readonly hotkey?: string;
}

/** What is asked of the game. It says what the page showed in the direction that is meant. */
export interface CommandsRequest {
  readonly act: 'point' | 'choose' | 'take' | 'back' | 'close' | 'let-go' | 'number-step' | 'number-set' | 'number-confirm';
  readonly line?: number;
  readonly words?: string | null;
  readonly held?: boolean;
  readonly step?: number;
  readonly value?: number | null;
  readonly typed?: string | null;
}

export interface CommandsOptions {
  /** Asks the game: `(data) => context.intents.claim(COMMANDS_INTENT, { kind: 'product-payload', contract: COMMANDS_CONTRACT, data })`. */
  readonly ask: (request: CommandsRequest) => void;
  /** Told when the ring opens and closes, for the pointer and the keys, as with the pack: it is free while the ring is there. */
  readonly opened?: (open: boolean) => void;
  /** Told when the inline "Number…" input takes and gives back keyboard focus (same contract as `mountMap` / `mountJournal`). */
  readonly types?: (typing: boolean) => void;
  /** True while a higher modal (options menu, typing line, developer menu) has the keyboard. */
  readonly busy?: () => boolean;
  /** Where a line can be dragged to: the page of the hotbar. Left out, none can. */
  readonly onto?: { over(x: number, y: number): void; drop(x: number, y: number, carries: string): boolean };
  /** Told when a line that was dragged is let go of anywhere else. */
  readonly letGo?: () => void;
  /** Optional SVG annular wedge ring drawn behind slice labels (opt-in so games control visual style). */
  readonly useWedges?: boolean;
  /** Optional custom icon renderer for `CommandLineFacts.icon`. */
  readonly renderIcon?: (icon: string, container: HTMLElement) => void;
  /** Optional custom skinned cursor port for pointer/grabbing feedback. */
  readonly cursor?: CursorOverridePort;
  /** Optional guard returning true while an inventory drag is active, preventing radial collision. */
  readonly isBusyDrag?: () => boolean;
  readonly labels?: Partial<CommandsLabels>;
}

export interface CommandsLabels {
  readonly back: string;
  readonly close: string;
  readonly minded: string;
  readonly ok: string;
}

export const COMMANDS_INTENT = 'worlds.commands';
export const COMMANDS_CONTRACT = 'worlds.commands.v1';

/** How far a mouse goes before it means it, in pixels. One that lies still, or is only bumped, leaves the stick alone. */
const MEANS_IT = 4;
/** How far it goes with the button down before it is a drag. */
const DRAGS_AFTER = 6;
/** How much of the ring, from its middle, points nowhere. */
const MIDDLE = .3;
/** How long a button or Enter is held for what somebody would mind, in milliseconds, as with the key and pack. */
const HELD_AFTER = 350;

/**
 * Draws the unified radial for commands (Q) and thing/person uses (hold E), tells the game in which direction the pointer is,
 * enforces hold-to-confirm on minded slices, and hosts the inline "Number…" picker in the centre. Nothing small has to be hit:
 * a click anywhere in a direction chooses what is there, and one in the middle goes back.
 *
 * It has no look of its own beyond where things stand. The game styles these classes: `worlds-commands`, `ring` (with `picking`),
 * `line` with `chosen`, `cannot`, `opens`, `empty`, `minded`, `holding`, `number` (badge), `text`, `note`, `middle`, `title`,
 * `said`, `back`, `keys`, `in-hand`, and `amount-picker` (`amount-range`, `amount-row`, `amount-input`, `amount-acts`, `button`).
 *
 * No element takes the focus except the inline number input while typing on a keyboard.
 */
export function mountCommands(root: HTMLElement, options: CommandsOptions): { readonly element: HTMLElement; show(facts: CommandsFacts | null): void; back(): boolean; dispose(): void } {
  const document = root.ownerDocument;
  const view = document.defaultView;
  const labels: CommandsLabels = { back: 'Back', close: 'Close', minded: 'Hold', ok: 'OK', ...options.labels };
  const make = <K extends keyof HTMLElementTagNameMap>(kind: K, className: string, parent?: HTMLElement): HTMLElementTagNameMap[K] => {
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
  ring.style.pointerEvents = 'auto';
  const ringBezel = make('div', 'ring-bezel', ring);
  ringBezel.setAttribute('aria-hidden', 'true');
  Object.assign(ringBezel.style, { position: 'absolute', inset: '0', pointerEvents: 'none' });
  const SVG_NS = 'http://www.w3.org/2000/svg';
  const wedgeSvg = options.useWedges ? document.createElementNS(SVG_NS, 'svg') : null;
  if (wedgeSvg) {
    wedgeSvg.setAttribute('class', 'wedges');
    wedgeSvg.setAttribute('viewBox', '-100 -100 200 200');
    Object.assign(wedgeSvg.style, { position: 'absolute', inset: '0', width: '100%', height: '100%', pointerEvents: 'none', overflow: 'visible' });
    ring.append(wedgeSvg);
  }
  const wedgePaths: SVGPathElement[] = [];
  const ringPointer = make('div', 'ring-pointer', ring);
  ringPointer.setAttribute('aria-hidden', 'true');
  ringPointer.hidden = true;
  Object.assign(ringPointer.style, { position: 'absolute', inset: '0', pointerEvents: 'none' });
  const ringMedallion = make('div', 'ring-medallion', ring);
  ringMedallion.setAttribute('aria-hidden', 'true');
  Object.assign(ringMedallion.style, { position: 'absolute', left: '50%', top: '50%', transform: 'translate(-50%, -50%)', pointerEvents: 'none' });
  const middle = make('div', 'middle', ring);
  Object.assign(middle.style, { position: 'absolute', left: '50%', top: '50%', transform: 'translate(-50%, -50%)' });
  const title = make('h2', 'title', middle);
  const desc = make('p', 'desc', middle);
  desc.hidden = true;
  const said = make('p', 'said', middle);
  said.setAttribute('role', 'status');
  const back = make('span', 'back', middle);

  // Inline "Number…" picker in the centre of the ring (hidden when facts.number is null).
  const picker = make('div', 'amount-picker', middle);
  picker.hidden = true;
  const range = make('span', 'amount-range', picker);
  const amountRow = make('div', 'amount-row', picker);
  const minusBtn = make('div', 'button minus', amountRow);
  minusBtn.setAttribute('role', 'button');
  minusBtn.textContent = '−';
  const amountInput = make('input', 'amount-input', amountRow);
  amountInput.setAttribute('inputmode', 'numeric');
  const plusBtn = make('div', 'button plus', amountRow);
  plusBtn.setAttribute('role', 'button');
  plusBtn.textContent = '+';
  const amountActs = make('div', 'amount-acts', picker);
  const okBtn = make('div', 'button ok', amountActs);
  okBtn.setAttribute('role', 'button');
  const okText = make('span', 'text', okBtn);
  okText.textContent = labels.ok;
  const okNote = make('span', 'note', okBtn);
  okNote.hidden = true;
  const cancelBtn = make('div', 'button cancel', amountActs);
  cancelBtn.setAttribute('role', 'button');
  cancelBtn.textContent = labels.back;

  const keys = make('p', 'keys', element);
  const inHand = make('div', 'in-hand', element);
  inHand.hidden = true;
  Object.assign(inHand.style, { position: 'fixed', left: '0', top: '0', pointerEvents: 'none', willChange: 'transform', zIndex: 'var(--worlds-z-drag-ghost, 110)' });
  root.append(element);

  interface Line { readonly element: HTMLElement; readonly iconHost: HTMLElement; lastIcon: string; readonly badge: HTMLElement; readonly text: HTMLElement; readonly note: HTMLElement }
  const lines: Line[] = [];
  let facts: CommandsFacts | null = null;
  let typing = false;
  // Where the mouse was when it last meant nothing, whether it has moved on purpose since, and whether it has been in the ring.
  let from: { readonly x: number; readonly y: number } | null = null;
  let means = false;
  let inside = false;
  let last: { readonly x: number; readonly y: number } | null = null;
  // Which line the page has asked for last. When the game says another, somebody used the stick or the keys.
  let told = -1;
  let pressed: {
    readonly pointer: number;
    readonly line: number | null;
    readonly x: number;
    readonly y: number;
    readonly of: string;
    readonly minded: boolean;
    readonly meant: string | null;
    readonly since: number;
    spoiled: boolean;
    drags: boolean;
    fired: boolean;
  } | null = null;
  let heldTimer = 0;
  let keyHolding: { readonly line: number; readonly meant: string; readonly code: string; spoiled: boolean; fired: boolean } | null = null;
  let keyHeldTimer = 0;
  let numHolding: { readonly since: number; fired: boolean; readonly viaKey: boolean; readonly pointer?: number } | null = null;
  let numHeldTimer = 0;

  const nowMs = (): number => view?.performance?.now?.() ?? 0;

  const snapshotOf = (index: number | null): string | null => {
    if (index === null || !facts) return null;
    const item = facts.lines[index];
    if (!item) return null;
    return JSON.stringify({ title: facts.title, line: index, words: item.words, minded: item.minded === true, whyNot: item.whyNot, opens: item.opens });
  };

  const setTyping = (on: boolean): void => {
    if (typing === on) return;
    typing = on;
    if (on) amountInput.focus();
    else amountInput.blur();
    options.types?.(on);
  };

  const clearMouseHold = (): void => {
    if (pressed?.line !== null && pressed?.line !== undefined) lines[pressed.line]?.element.classList.remove('holding');
    view?.clearTimeout?.(heldTimer);
    heldTimer = 0;
  };

  const clearKeyHold = (): void => {
    if (keyHolding !== null) lines[keyHolding.line]?.element.classList.remove('holding');
    keyHolding = null;
    view?.clearTimeout?.(keyHeldTimer);
    keyHeldTimer = 0;
  };

  const clearNumHold = (): void => {
    const was = numHolding;
    numHolding = null;
    okBtn.classList.remove('holding');
    view?.clearTimeout?.(numHeldTimer);
    numHeldTimer = 0;
    if (was?.pointer !== undefined && okBtn.hasPointerCapture?.(was.pointer)) okBtn.releasePointerCapture(was.pointer);
  };

  const isInsideOk = (x: number, y: number): boolean => {
    const box = okBtn.getBoundingClientRect();
    if (box.width === 0 && box.height === 0) return true;
    return x >= box.left && x <= box.left + box.width && y >= box.top && y <= box.top + box.height;
  };

  const parseNumberInput = (): { readonly value: number | null; readonly typed: string } => {
    const typed = amountInput.value;
    const raw = typed.trim();
    if (raw === '') return { value: null, typed };
    const parsed = Number(raw);
    return Number.isFinite(parsed) ? { value: parsed, typed } : { value: null, typed };
  };

  const isValidNumberInput = (num: CommandsNumberFacts, value: number | null): value is number => {
    if (value === null || !Number.isFinite(value)) return false;
    if (value < num.least) return false;
    if (num.most !== null && value > num.most) return false;
    if (num.whole && !Number.isInteger(value)) return false;
    return true;
  };

  const cancelNumHoldForPointer = (pointerId: number): void => {
    if (numHolding && !numHolding.viaKey && numHolding.pointer === pointerId) clearNumHold();
  };

  const refreshOkLabel = (): void => {
    const num = facts?.number;
    if (!num) return;
    const verb = num.verb?.trim() || labels.ok;
    const { value } = parseNumberInput();
    set(okText, value !== null ? `${verb} ${value}` : verb);
    const noteText = num.minded ? `! ${labels.minded}` : '';
    set(okNote, noteText);
    okNote.hidden = noteText === '';
  };

  const BASE_RADIUS = 42;
  const MIN_LINE_GAP = 6;
  let lastRx = BASE_RADIUS;
  let lastRy = BASE_RADIUS;
  const placeLines = (): void => {
    const count = facts?.lines.length ?? 0;
    if (count === 0) return;
    let rx = BASE_RADIUS;
    let ry = BASE_RADIUS;
    const ringBox = ring.getBoundingClientRect();
    if (ringBox.width > 0 && ringBox.height > 0) {
      const items: { readonly sin: number; readonly cos: number; readonly w: number; readonly h: number }[] = [];
      for (let i = 0; i < count; i++) {
        if (facts!.lines[i] === null) continue;
        const box = lines[i]?.element.getBoundingClientRect();
        if (!box || (box.width === 0 && box.height === 0)) continue;
        const turn = (i / count) * 2 * Math.PI;
        items.push({ sin: Math.sin(turn), cos: Math.cos(turn), w: box.width, h: box.height });
      }
      // Analytically ensure every pair of neighbouring non-empty labels clears each other with MIN_LINE_GAP.
      for (let a = 0; a < items.length; a++) {
        const left = items[a]!;
        for (let b = a + 1; b < items.length; b++) {
          const right = items[b]!;
          const dxUnit = Math.abs(left.sin - right.sin) * ringBox.width / 100;
          const dyUnit = Math.abs(left.cos - right.cos) * ringBox.height / 100;
          const needW = (left.w + right.w) / 2 + MIN_LINE_GAP;
          const needH = (left.h + right.h) / 2 + MIN_LINE_GAP;
          if (dxUnit * rx >= needW || dyUnit * ry >= needH) continue;
          const needRx = dxUnit > 0.01 ? needW / dxUnit : Infinity;
          const needRy = dyUnit > 0.01 ? needH / dyUnit : Infinity;
          if (needRx - rx <= needRy - ry) rx = Math.max(rx, needRx);
          else ry = Math.max(ry, needRy);
        }
      }
      // Clamp within viewport margins when known, and never distort excessively.
      const vw = view?.innerWidth ?? 0;
      const vh = view?.innerHeight ?? 0;
      if (vw > 0 && vh > 0) {
        const cx = ringBox.left + ringBox.width / 2;
        const cy = ringBox.top + ringBox.height / 2;
        let maxRx = 62, maxRy = 54;
        for (const item of items) {
          if (Math.abs(item.sin) > 0.01) {
            const availX = (item.sin > 0 ? vw - cx : cx) - item.w / 2 - MIN_LINE_GAP;
            maxRx = Math.min(maxRx, Math.max(BASE_RADIUS, (availX * 100) / (ringBox.width * Math.abs(item.sin))));
          }
          if (Math.abs(item.cos) > 0.01) {
            const availY = (item.cos > 0 ? cy : vh - cy) - item.h / 2 - MIN_LINE_GAP;
            maxRy = Math.min(maxRy, Math.max(BASE_RADIUS, (availY * 100) / (ringBox.height * Math.abs(item.cos))));
          }
        }
        rx = Math.min(rx, maxRx);
        ry = Math.min(ry, maxRy);
      } else {
        rx = Math.min(rx, 62);
        ry = Math.min(ry, 54);
      }
    }
    lastRx = rx;
    lastRy = ry;
    for (let i = 0; i < count; i++) {
      const slot = lines[i];
      if (!slot) continue;
      const turn = (i / count) * 2 * Math.PI;
      Object.assign(slot.element.style, {
        position: 'absolute',
        left: `${50 + rx * Math.sin(turn)}%`,
        top: `${50 - ry * Math.cos(turn)}%`,
        transform: 'translate(-50%, -50%)',
      });
    }
  };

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
    const turn = Math.atan2(right / lastRx, -down / lastRy) / (2 * Math.PI);
    return count === 0 ? null : Math.round((turn + 1) * count) % count;
  };
  const askFor = (act: 'point' | 'choose' | 'take', line: number, held?: boolean): void => {
    told = line;
    const req: CommandsRequest = held === undefined
      ? { act, line, words: facts?.lines[line]?.words ?? null }
      : { act, line, words: facts?.lines[line]?.words ?? null, held };
    options.ask(req);
  };
  const wedgeArcPath = (index: number, count: number, innerR: number, outerR: number): string => {
    const step = (2 * Math.PI) / count;
    const gap = Math.min(0.03, step * 0.04);
    const a0 = -Math.PI / 2 + index * step - step / 2 + gap;
    const a1 = -Math.PI / 2 + index * step + step / 2 - gap;
    const ox0 = Math.cos(a0) * outerR;
    const oy0 = Math.sin(a0) * outerR;
    const ox1 = Math.cos(a1) * outerR;
    const oy1 = Math.sin(a1) * outerR;
    const ix1 = Math.cos(a1) * innerR;
    const iy1 = Math.sin(a1) * innerR;
    const ix0 = Math.cos(a0) * innerR;
    const iy0 = Math.sin(a0) * innerR;
    const large = a1 - a0 > Math.PI ? 1 : 0;
    return `M ${ox0.toFixed(2)} ${oy0.toFixed(2)} A ${outerR} ${outerR} 0 ${large} 1 ${ox1.toFixed(2)} ${oy1.toFixed(2)} L ${ix1.toFixed(2)} ${iy1.toFixed(2)} A ${innerR} ${innerR} 0 ${large} 0 ${ix0.toFixed(2)} ${iy0.toFixed(2)} Z`;
  };
  let lastWedgeCount = -1;
  let paintRev = 0;
  let paintRaf = 0;
  const cancelWedgeRepaint = (): void => {
    if (paintRaf !== 0 && typeof view?.cancelAnimationFrame === 'function') {
      view.cancelAnimationFrame(paintRaf);
    }
    paintRaf = 0;
  };
  const syncWedges = (now: CommandsFacts, justOpened: boolean): void => {
    if (!wedgeSvg) return;
    const count = now.lines.length;
    while (wedgePaths.length > count) wedgePaths.pop()!.remove();
    for (let i = 0; i < count; i++) {
      let path = wedgePaths[i];
      if (!path) {
        path = document.createElementNS(SVG_NS, 'path');
        wedgeSvg.append(path);
        wedgePaths.push(path);
      }
      const item = now.lines[i] ?? null;
      path.setAttribute('d', wedgeArcPath(i, count, MIDDLE * 100 + 2, 98));
      const classes = ['wedge'];
      if (item === null) classes.push('empty');
      else {
        if (i === now.pointed) classes.push('chosen');
        if (item.whyNot !== '') classes.push('cannot');
        if (item.minded) classes.push('minded');
      }
      path.setAttribute('class', classes.join(' '));
    }
    const needsRepaint = justOpened || count !== lastWedgeCount;
    lastWedgeCount = count;
    if (needsRepaint) {
      // Servo 0.7.0 can skip painting freshly shown SVG paths until a layer/attribute change occurs.
      paintRev++;
      wedgeSvg.setAttribute('viewBox', '-100 -100 200 200');
      wedgeSvg.setAttribute('data-paint-rev', String(paintRev));
      cancelWedgeRepaint();
      wedgeSvg.style.opacity = '0.999';
      wedgeSvg.style.transform = 'translateZ(0)';
      if (typeof view?.requestAnimationFrame === 'function') {
        paintRaf = view.requestAnimationFrame(() => {
          paintRaf = 0;
          if (!facts) return;
          wedgeSvg.style.opacity = '1';
          wedgeSvg.style.transform = '';
          wedgeSvg.setAttribute('viewBox', '-100 -100 200 200');
        });
      } else {
        wedgeSvg.style.opacity = '1';
        wedgeSvg.style.transform = '';
      }
    }
  };

  const setDragCursor = (state: 'grabbing' | 'invalid' | null): void => {
    options.cursor?.setOverride('worlds-commands-drag', state);
  };
  const release = (): typeof pressed => {
    clearMouseHold();
    const was = pressed;
    pressed = null;
    inHand.hidden = true;
    setDragCursor(null);
    if (was && element.hasPointerCapture?.(was.pointer)) element.releasePointerCapture(was.pointer);
    return was;
  };
  const cancel = (): void => {
    clearKeyHold();
    clearNumHold();
    if (!release()?.drags) return;
    options.onto?.over(-1, -1);
    options.letGo?.();
  };

  // Picker controls stop propagation so interacting with the centre number picker never triggers outer ring clicks.
  // Any pointerup/pointercancel landing on the picker background cancels an active minded OK hold before stopping propagation.
  const stopPicker = (event: Event): void => event.stopPropagation();
  const stopPickerEnd = (event: Event): void => {
    cancelNumHoldForPointer((event as PointerEvent).pointerId);
    event.stopPropagation();
  };
  picker.addEventListener('pointerdown', stopPicker);
  picker.addEventListener('pointerup', stopPickerEnd);
  picker.addEventListener('pointercancel', stopPickerEnd);
  picker.addEventListener('pointermove', stopPicker);
  minusBtn.addEventListener('pointerdown', (e) => { e.preventDefault(); e.stopPropagation(); });
  minusBtn.addEventListener('click', (e) => { e.stopPropagation(); clearNumHold(); options.ask({ act: 'number-step', step: -1 }); });
  plusBtn.addEventListener('pointerdown', (e) => { e.preventDefault(); e.stopPropagation(); });
  plusBtn.addEventListener('click', (e) => { e.stopPropagation(); clearNumHold(); options.ask({ act: 'number-step', step: 1 }); });
  cancelBtn.addEventListener('pointerdown', (e) => { e.preventDefault(); e.stopPropagation(); });
  cancelBtn.addEventListener('click', (e) => { e.stopPropagation(); clearNumHold(); options.ask({ act: 'back' }); });
  okBtn.addEventListener('pointerdown', (e) => {
    e.preventDefault();
    e.stopPropagation();
    if (e.button !== 0) return;
    const num = facts?.number;
    if (!num) return;
    const { value, typed } = parseNumberInput();
    if (!num.minded || !isValidNumberInput(num, value)) {
      clearNumHold();
      options.ask({ act: 'number-confirm', value, typed, held: false });
      return;
    }
    clearNumHold();
    numHolding = { since: nowMs(), fired: false, viaKey: false, pointer: e.pointerId };
    okBtn.setPointerCapture?.(e.pointerId);
    okBtn.classList.toggle('holding', true);
    numHeldTimer = view?.setTimeout?.(() => {
      if (!numHolding || numHolding.fired || numHolding.viaKey) return;
      numHolding.fired = true;
      const current = parseNumberInput();
      clearNumHold();
      options.ask({ act: 'number-confirm', value: current.value, typed: current.typed, held: true });
    }, HELD_AFTER) ?? 0;
  });
  okBtn.addEventListener('pointermove', (e) => {
    e.stopPropagation();
    if (!numHolding || numHolding.viaKey || numHolding.pointer !== e.pointerId) return;
    if (!isInsideOk(e.clientX, e.clientY)) clearNumHold();
  });
  okBtn.addEventListener('pointerup', (e) => {
    e.stopPropagation();
    if (!numHolding || numHolding.viaKey || numHolding.pointer !== e.pointerId) return;
    const was = numHolding;
    const insideOk = isInsideOk(e.clientX, e.clientY);
    clearNumHold();
    if (was.fired || !insideOk) return;
    const { value, typed } = parseNumberInput();
    const held = nowMs() - was.since >= HELD_AFTER;
    options.ask({ act: 'number-confirm', value, typed, held });
  });
  okBtn.addEventListener('pointercancel', (e) => {
    e.stopPropagation();
    cancelNumHoldForPointer(e.pointerId);
  });
  okBtn.addEventListener('lostpointercapture', (e) => {
    cancelNumHoldForPointer((e as PointerEvent).pointerId);
  });
  amountInput.addEventListener('input', () => {
    clearNumHold();
    const { value, typed } = parseNumberInput();
    refreshOkLabel();
    options.ask({ act: 'number-set', value, typed });
  });
  amountInput.addEventListener('blur', () => {
    if (numHolding?.viaKey) clearNumHold();
  });
  amountInput.addEventListener('keydown', (event) => {
    const num = facts?.number;
    if (!num) return;
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      clearNumHold();
      options.ask({ act: 'back' });
      return;
    }
    if (event.key === 'ArrowUp' || event.key === '+') {
      event.preventDefault();
      event.stopPropagation();
      clearNumHold();
      options.ask({ act: 'number-step', step: 1 });
      return;
    }
    if (event.key === 'ArrowDown' || event.key === '-') {
      event.preventDefault();
      event.stopPropagation();
      clearNumHold();
      options.ask({ act: 'number-step', step: -1 });
      return;
    }
    if (event.key === 'Enter') {
      event.preventDefault();
      event.stopPropagation();
      if (event.repeat) return;
      const { value, typed } = parseNumberInput();
      if (!num.minded || !isValidNumberInput(num, value)) {
        clearNumHold();
        options.ask({ act: 'number-confirm', value, typed, held: false });
        return;
      }
      clearNumHold();
      numHolding = { since: nowMs(), fired: false, viaKey: true };
      okBtn.classList.toggle('holding', true);
      numHeldTimer = view?.setTimeout?.(() => {
        if (!numHolding || numHolding.fired || !numHolding.viaKey) return;
        numHolding.fired = true;
        const current = parseNumberInput();
        clearNumHold();
        options.ask({ act: 'number-confirm', value: current.value, typed: current.typed, held: true });
      }, HELD_AFTER) ?? 0;
    }
  });
  amountInput.addEventListener('keyup', (event) => {
    if (event.key !== 'Enter' || !numHolding || !numHolding.viaKey) return;
    const was = numHolding;
    clearNumHold();
    if (was.fired) return;
    const { value, typed } = parseNumberInput();
    options.ask({ act: 'number-confirm', value, typed, held: false });
  });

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
    if (facts?.number) {
      if (event.target === element) options.ask({ act: 'back' });
      return;
    }
    const on = lines.findIndex((line) => {
      for (let one = event.target as HTMLElement | null; one && one !== element; one = one.parentElement) if (one === line.element) return true;
      return false;
    });
    const lineIndex = on >= 0 ? on : toward(event.clientX, event.clientY);
    const target = lineIndex !== null ? facts?.lines[lineIndex] ?? null : null;
    const minded = target?.minded === true && target.whyNot === '';
    pressed = {
      pointer: event.pointerId,
      line: lineIndex,
      x: event.clientX,
      y: event.clientY,
      of: on >= 0 ? target?.key ?? '' : '',
      minded,
      meant: snapshotOf(lineIndex),
      since: nowMs(),
      spoiled: false,
      drags: false,
      fired: false,
    };
    if (minded && lineIndex !== null) {
      lines[lineIndex]?.element.classList.toggle('holding', true);
      view?.clearTimeout?.(heldTimer);
      heldTimer = view?.setTimeout?.(() => {
        if (!pressed || pressed.fired || pressed.spoiled || pressed.drags || pressed.line !== lineIndex) return;
        if (snapshotOf(lineIndex) !== pressed.meant) {
          pressed.spoiled = true;
          lines[lineIndex]?.element.classList.remove('holding');
          return;
        }
        pressed.fired = true;
        lines[lineIndex]?.element.classList.remove('holding');
        askFor('choose', lineIndex, true);
      }, HELD_AFTER) ?? 0;
    }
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
        clearMouseHold();
        pressed.drags = true;
        setDragCursor('grabbing');
        askFor('take', pressed.line);
        inHand.textContent = facts?.lines[pressed.line]?.words ?? '';
      }
      inHand.hidden = false;
      inHand.style.transform = `translate3d(${(now.x + 12).toFixed(1)}px, ${(now.y + 12).toFixed(1)}px, 0)`;
      options.onto?.over(now.x, now.y);
      return;
    }
    if (facts?.number) return;
    if (!from) rest(now);
    if (!means && Math.hypot(now.x - from!.x, now.y - from!.y) < MEANS_IT) return;
    means = true;
    const line = toward(now.x, now.y);
    if (line !== null && line !== told) askFor('point', line);
  };
  const onUp = (event: PointerEvent): void => {
    cancelNumHoldForPointer(event.pointerId);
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
    } else if (was.line === null) {
      options.ask({ act: 'back' });
    } else if (was.spoiled || was.fired) {
      return;
    } else if (was.minded) {
      const held = nowMs() - was.since >= HELD_AFTER;
      askFor('choose', was.line, held);
    } else {
      askFor('choose', was.line);
    }
  };
  const stepSlice = (delta: 1 | -1): void => {
    if (!facts || facts.lines.length === 0) return;
    const count = facts.lines.length;
    let at = facts.pointed >= 0 ? facts.pointed : (delta > 0 ? -1 : 0);
    for (let i = 0; i < count; i++) {
      at = ((at + delta) % count + count) % count;
      if (facts.lines[at] !== null) {
        askFor('point', at);
        return;
      }
    }
  };
  const startKeyChoice = (index: number, code: string, event: KeyboardEvent): void => {
    if (!facts || index < 0 || index >= facts.lines.length) return;
    const target = facts.lines[index];
    const meant = snapshotOf(index);
    if (!target || meant === null) return;
    event.preventDefault();
    event.stopPropagation();
    if (!target.minded || target.whyNot !== '') {
      askFor('choose', index);
      return;
    }
    clearKeyHold();
    keyHolding = { line: index, meant, code, spoiled: false, fired: false };
    lines[index]?.element.classList.toggle('holding', true);
    keyHeldTimer = view?.setTimeout?.(() => {
      if (keyHolding === null || keyHolding.spoiled || keyHolding.fired) return;
      if (facts === null || snapshotOf(keyHolding.line) !== keyHolding.meant) {
        keyHolding.spoiled = true;
        lines[keyHolding.line]?.element.classList.remove('holding');
        return;
      }
      keyHolding.fired = true;
      lines[keyHolding.line]?.element.classList.remove('holding');
      askFor('choose', keyHolding.line, true);
    }, HELD_AFTER) ?? 0;
  };
  const onKeyDown = (event: KeyboardEvent): void => {
    if (facts === null || facts.number || event.defaultPrevented || options.busy?.() === true) return;
    if (pressed?.drags && (event.key === 'Escape' || event.key === 'Tab')) {
      cancel();
      if (event.key === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
      }
      return;
    }
    const tag = (event.target as { readonly tagName?: string } | null)?.tagName?.toUpperCase();
    if (tag === 'INPUT' || tag === 'TEXTAREA') return;
    if (event.key === 'ArrowRight' || event.key === 'ArrowLeft') {
      event.preventDefault();
      event.stopPropagation();
      stepSlice(event.key === 'ArrowRight' ? 1 : -1);
      return;
    }
    const code = event.code ?? '';
    const digitMatch = /^Digit([1-8])$/.exec(code);
    if (digitMatch) {
      if (event.repeat) {
        if (keyHolding !== null) {
          event.preventDefault();
          event.stopPropagation();
        }
        return;
      }
      startKeyChoice(Number(digitMatch[1]) - 1, code, event);
      return;
    }
    if (event.key !== 'Enter') return;
    if (event.repeat) {
      if (keyHolding !== null) {
        event.preventDefault();
        event.stopPropagation();
      }
      return;
    }
    startKeyChoice(facts.pointed, 'Enter', event);
  };
  const onKeyUp = (event: KeyboardEvent): void => {
    const code = event.code ?? '';
    if (keyHolding !== null && ((event.key === 'Enter' && keyHolding.code === 'Enter') || (code !== '' && code === keyHolding.code))) {
      const was = keyHolding;
      clearKeyHold();
      if (was.fired || was.spoiled || facts === null || snapshotOf(was.line) !== was.meant) return;
      askFor('choose', was.line, false);
      return;
    }
    if (facts === null || facts.number || options.busy?.() === true || code === '') return;
    const tag = (event.target as { readonly tagName?: string } | null)?.tagName?.toUpperCase();
    if (tag === 'INPUT' || tag === 'TEXTAREA') return;
    if (facts.openKeys?.includes(code) === true) {
      options.ask({ act: 'let-go' });
    }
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
  document.addEventListener('keydown', onKeyDown, true);
  document.addEventListener('keyup', onKeyUp, true);
  const onWindowPointerEnd = (event: Event): void => cancelNumHoldForPointer((event as PointerEvent).pointerId);
  view?.addEventListener('blur', cancel);
  view?.addEventListener('pointerup', onWindowPointerEnd);
  view?.addEventListener('pointercancel', onWindowPointerEnd);
  view?.addEventListener('resize', placeLines);

  const set = (part: HTMLElement, text: string): void => {
    if (part.textContent !== text) part.textContent = text;
  };
  return {
    element,
    show(now) {
      if (now && options.isBusyDrag?.() === true) return;
      const was = facts;
      facts = now;
      if (!now) {
        cancelWedgeRepaint();
        lastWedgeCount = -1;
        ringPointer.hidden = true;
        ringPointer.style.transform = '';
        ringPointer.style.removeProperty?.('--radial-angle');
        ring.style.removeProperty?.('--radial-angle');
        if (was) {
          release();
          clearKeyHold();
          clearNumHold();
          setTyping(false);
          mine.clear();
          element.hidden = true;
          from = last = null;
          [means, inside, told] = [false, false, -1];
          options.opened?.(false);
        }
        return;
      }
      if (pressed !== null && pressed.meant !== null && snapshotOf(pressed.line) !== pressed.meant) {
        pressed.spoiled = true;
        clearMouseHold();
      }
      if (keyHolding !== null && (now.pointed !== keyHolding.line || snapshotOf(keyHolding.line) !== keyHolding.meant)) {
        keyHolding.spoiled = true;
        lines[keyHolding.line]?.element.classList.remove('holding');
        view?.clearTimeout?.(keyHeldTimer);
      }
      // Another ring has nothing pointed at yet, and a stick has moved on from where the mouse lies.
      if (was && (was.title !== now.title || (now.pointed !== was.pointed && now.pointed !== told))) {
        told = now.pointed;
        rest(last);
      }
      const num = now.number ?? null;
      ring.classList.toggle('picking', num !== null);
      picker.hidden = num === null;
      back.hidden = num !== null;
      if (num !== null) {
        set(range, num.most !== null ? `${num.least}–${num.most} ${num.unit}` : `min ${num.least} ${num.unit}`);
        const shownVal = num.typed !== null ? num.typed : (num.value !== null ? String(num.value) : '');
        if (amountInput.value !== shownVal && (!typing || num.typed === null)) amountInput.value = shownVal;
        refreshOkLabel();
        okBtn.classList.toggle('minded', num.minded);
        setTyping(num.types);
      } else {
        clearNumHold();
        setTyping(false);
      }
      set(title, now.title);
      const activeSlice = now.pointed >= 0 ? now.lines[now.pointed] ?? null : null;
      const descText = activeSlice?.description
        ? (activeSlice.hotkey ? `${activeSlice.description} [${activeSlice.hotkey}]` : activeSlice.description)
        : (activeSlice?.hotkey ? `[${activeSlice.hotkey}]` : '');
      set(desc, descText);
      desc.hidden = descText === '' || num !== null;
      set(said, now.said);
      set(back, now.hasBack ? labels.back : labels.close);
      set(keys, now.keys);
      while (lines.length > now.lines.length) lines.pop()!.element.remove();
      now.lines.forEach((its, index) => {
        let line = lines[index];
        if (!line) {
          const whole = make('div', 'line', ring);
          whole.setAttribute('role', 'option');
          whole.style.position = 'absolute';
          const iconHost = make('span', 'icon', whole);
          iconHost.hidden = true;
          const badge = make('span', 'number', whole);
          const text = make('span', 'text', whole);
          const note = make('span', 'note', whole);
          line = { element: whole, iconHost, lastIcon: '', badge, text, note };
          lines.push(line);
        }
        const iconKey = its?.icon ?? '';
        if (iconKey !== line.lastIcon) {
          line.lastIcon = iconKey;
          line.iconHost.replaceChildren();
          if (iconKey !== '' && options.renderIcon) {
            options.renderIcon(iconKey, line.iconHost);
            line.iconHost.hidden = false;
          } else {
            line.iconHost.hidden = true;
          }
        }
        const badgeText = its?.label ?? '';
        set(line.badge, badgeText);
        line.badge.hidden = its === null || badgeText === '';
        set(line.text, its?.words ?? '');
        const noteText = its !== null && its.minded === true && its.whyNot === '' ? `! ${labels.minded}` : '';
        set(line.note, noteText);
        line.note.hidden = noteText === '';
        line.element.classList.toggle('chosen', index === now.pointed);
        line.element.classList.toggle('cannot', its !== null && its.whyNot !== '');
        line.element.classList.toggle('opens', its?.opens === true);
        line.element.classList.toggle('empty', its === null);
        line.element.classList.toggle('minded', its?.minded === true);
        const holdingNow = its?.holding === true
          || (pressed !== null && pressed.minded && !pressed.spoiled && !pressed.drags && pressed.line === index)
          || (keyHolding !== null && !keyHolding.spoiled && !keyHolding.fired && keyHolding.line === index);
        line.element.classList.toggle('holding', holdingNow);
        line.element.setAttribute('aria-selected', String(index === now.pointed));
      });
      if (now.pointed >= 0 && now.lines.length > 0 && now.lines[now.pointed] !== null && num === null) {
        const angleDeg = (now.pointed / now.lines.length) * 360;
        const angleCss = `${angleDeg.toFixed(2)}deg`;
        ringPointer.hidden = false;
        ringPointer.style.transform = `rotate(${angleCss})`;
        ringPointer.style.setProperty?.('--radial-angle', angleCss);
        ring.style.setProperty?.('--radial-angle', angleCss);
      } else {
        ringPointer.hidden = true;
        ringPointer.style.transform = '';
        ringPointer.style.removeProperty?.('--radial-angle');
        ring.style.removeProperty?.('--radial-angle');
      }
      if (!was) {
        element.hidden = false;
        options.opened?.(true);
      }
      syncWedges(now, !was);
      placeLines();
    },
    back() {
      if (facts === null) return false;
      cancel();
      options.ask({ act: 'back' });
      return true;
    },
    dispose() {
      cancel();
      cancelWedgeRepaint();
      setTyping(false);
      document.removeEventListener('keydown', onKeyDown, true);
      document.removeEventListener('keyup', onKeyUp, true);
      view?.removeEventListener('blur', cancel);
      view?.removeEventListener('pointerup', onWindowPointerEnd);
      view?.removeEventListener('pointercancel', onWindowPointerEnd);
      view?.removeEventListener('resize', placeLines);
      element.remove();
    },
  };
}
