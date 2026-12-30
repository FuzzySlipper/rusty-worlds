/** What `RustyWorlds.Presentation.UsePage` publishes, or null while no use list is open. */
export interface UseLineFacts {
  readonly label: string;
  readonly verb: string;
  readonly words: string;
  readonly whyNot: string;
  readonly minded: boolean;
}

export interface UseFacts {
  readonly thing: string;
  readonly title: string;
  readonly chosen: number;
  readonly lines: readonly UseLineFacts[];
  readonly said: string;
  readonly keys: string;
}

export interface UseRequest {
  readonly act: 'choose' | 'point' | 'back' | 'close';
  readonly thing?: string;
  readonly line?: number;
  readonly verb?: string;
  readonly words?: string;
  readonly held?: boolean;
}

export interface UseOptions {
  /** Asks the game: `(data) => context.intents?.claim(USE_INTENT, { kind: 'product-payload', contract: USE_CONTRACT, data })`. */
  readonly ask: (request: UseRequest) => void;
  /** Told when the menu opens and closes, so the pointer is free while it is shown. */
  readonly opened?: (open: boolean) => void;
  /** True while a higher modal (options menu, typing line, developer menu) has the keyboard. */
  readonly busy?: () => boolean;
  readonly labels?: Partial<{ readonly close: string; readonly minded: string }>;
}

export interface MountedUse {
  readonly element: HTMLElement;
  show(facts: UseFacts | null): void;
  back(): boolean;
  dispose(): void;
}

export const USE_INTENT = 'worlds.use';
export const USE_CONTRACT = 'worlds.use.v1';

/** How long a button is held for what somebody would mind, in milliseconds, as with the key and pack. */
const HELD_AFTER = 350;

/**
 * Draws the list of things the player can do with a person or object (`UseKey.Showing`): numbered choices clickable with
 * the mouse, selectable with 1–9, arrow keys + Enter, or controller, with dimmed options still reachable and saying why.
 *
 * Elements stay the same DOM nodes across redraws so clicks in progress are never lost.
 */
export function mountUse(root: HTMLElement, options: UseOptions): MountedUse {
  const document = root.ownerDocument;
  const view = document.defaultView;
  const labels = { close: 'Close', minded: 'Hold', ...options.labels };
  const make = <K extends keyof HTMLElementTagNameMap>(tag: K, className: string, parent?: HTMLElement): HTMLElementTagNameMap[K] => {
    const made = document.createElement(tag);
    made.className = className;
    parent?.append(made);
    return made;
  };

  const element = make('div', 'worlds-use');
  element.setAttribute('role', 'dialog');
  element.setAttribute('data-rusty-ui-interactive', '');
  element.hidden = true;
  Object.assign(element.style, { position: 'fixed', inset: '0', pointerEvents: 'auto', userSelect: 'none' });

  const panel = make('div', 'panel', element);
  const head = make('header', 'head', panel);
  const title = make('h2', 'title', head);
  const closeBtn = make('div', 'button close', head);
  closeBtn.setAttribute('role', 'button');
  closeBtn.textContent = labels.close;
  closeBtn.addEventListener('click', () => options.ask({ act: 'close' }));

  const list = make('div', 'lines', panel);
  list.setAttribute('role', 'listbox');
  const said = make('p', 'said', panel);
  said.setAttribute('role', 'status');
  const keys = make('p', 'keys', panel);
  root.append(element);

  interface Row {
    readonly element: HTMLElement;
    readonly badge: HTMLElement;
    readonly text: HTMLElement;
    readonly note: HTMLElement;
  }

  const rows: Row[] = [];
  let facts: UseFacts | null = null;
  let holding: { readonly index: number; readonly meant: string; readonly since: number; spoiled: boolean } | null = null;
  let heldTimer = 0;
  let keyHolding: { readonly index: number; readonly meant: string; spoiled: boolean; fired: boolean } | null = null;
  let keyHeldTimer = 0;

  const set = (part: HTMLElement, text: string): void => {
    if (part.textContent !== text) part.textContent = text;
  };

  const requestOf = (index: number): UseRequest | null => {
    const line = facts?.lines[index];
    if (!facts || !line) return null;
    return { act: 'choose', thing: facts.thing, line: index, verb: line.verb, words: line.words };
  };

  const snapshotOf = (index: number): string | null => {
    const req = requestOf(index);
    const line = facts?.lines[index];
    if (req === null || line === undefined) return null;
    return JSON.stringify({ req, minded: line.minded, whyNot: line.whyNot });
  };

  const clearKeyHold = (): void => {
    if (keyHolding !== null) rows[keyHolding.index]?.element.classList.remove('holding');
    keyHolding = null;
    view?.clearTimeout(keyHeldTimer);
    keyHeldTimer = 0;
  };

  const makeRow = (index: number): Row => {
    const whole = make('div', 'line', list);
    whole.setAttribute('role', 'option');
    const badge = make('span', 'number', whole);
    const text = make('span', 'text', whole);
    const note = make('span', 'note', whole);
    whole.addEventListener('pointerdown', (event) => {
      event.preventDefault();
      if (event.button !== 0 || !facts) return;
      const meant = snapshotOf(index);
      if (meant === null) return;
      holding = { index, meant, since: view?.performance.now() ?? 0, spoiled: false };
      whole.classList.toggle('holding', facts.lines[index]?.minded === true && facts.lines[index]?.whyNot === '');
      view?.clearTimeout(heldTimer);
      heldTimer = view?.setTimeout(() => whole.classList.remove('holding'), HELD_AFTER) ?? 0;
    });
    whole.addEventListener('pointercancel', () => {
      if (holding?.index === index) {
        holding = null;
        whole.classList.remove('holding');
        view?.clearTimeout(heldTimer);
      }
    });
    whole.addEventListener('click', () => {
      const was = holding?.index === index ? holding : null;
      holding = null;
      whole.classList.remove('holding');
      if (was?.spoiled) return;
      const req = requestOf(index);
      if (req === null) return;
      const held = was !== null && (view?.performance.now() ?? 0) - was.since >= HELD_AFTER;
      options.ask({ ...req, held });
    });
    return { element: whole, badge, text, note };
  };

  const onDown = (event: PointerEvent): void => {
    event.preventDefault();
    if (event.button === 2) {
      options.ask({ act: 'back' });
      return;
    }
    if (event.button === 0 && event.target === element) options.ask({ act: 'close' });
  };
  const onMenu = (event: Event): void => event.preventDefault();
  const onKeyDown = (event: KeyboardEvent): void => {
    if (facts === null || event.defaultPrevented || options.busy?.() === true) return;
    const tag = (event.target as { readonly tagName?: string } | null)?.tagName?.toUpperCase();
    if (tag === 'INPUT' || tag === 'TEXTAREA') return;
    if (event.key !== 'Enter') return;
    if (event.repeat) {
      if (keyHolding !== null) {
        event.preventDefault();
        event.stopPropagation();
      }
      return;
    }
    const index = facts.chosen;
    const line = facts.lines[index];
    const req = requestOf(index);
    const meant = snapshotOf(index);
    if (line === undefined || req === null || meant === null) return;
    event.preventDefault();
    event.stopPropagation();
    if (!line.minded || line.whyNot !== '') {
      options.ask({ ...req, held: false });
      return;
    }
    clearKeyHold();
    keyHolding = { index, meant, spoiled: false, fired: false };
    rows[index]?.element.classList.toggle('holding', true);
    keyHeldTimer = view?.setTimeout(() => {
      if (keyHolding === null || keyHolding.spoiled || keyHolding.fired) return;
      if (facts === null || facts.chosen !== keyHolding.index || snapshotOf(keyHolding.index) !== keyHolding.meant) {
        keyHolding.spoiled = true;
        rows[keyHolding.index]?.element.classList.remove('holding');
        return;
      }
      const nowReq = requestOf(keyHolding.index);
      keyHolding.fired = true;
      rows[keyHolding.index]?.element.classList.remove('holding');
      if (nowReq !== null) options.ask({ ...nowReq, held: true });
    }, HELD_AFTER) ?? 0;
  };
  const onKeyUp = (event: KeyboardEvent): void => {
    if (event.key !== 'Enter' || keyHolding === null) return;
    const was = keyHolding;
    clearKeyHold();
    if (was.fired || was.spoiled || facts === null || facts.chosen !== was.index || snapshotOf(was.index) !== was.meant) return;
    const req = requestOf(was.index);
    if (req !== null) options.ask({ ...req, held: false });
  };
  const onBlur = (): void => {
    if (holding !== null) {
      rows[holding.index]?.element.classList.remove('holding');
      holding = null;
      view?.clearTimeout(heldTimer);
    }
    clearKeyHold();
  };

  element.addEventListener('pointerdown', onDown);
  element.addEventListener('mousedown', onMenu);
  element.addEventListener('contextmenu', onMenu);
  document.addEventListener('keydown', onKeyDown, true);
  document.addEventListener('keyup', onKeyUp, true);
  view?.addEventListener('blur', onBlur);

  return {
    element,
    show(now) {
      const was = facts !== null;
      facts = now;
      element.hidden = now === null;
      if (now === null) {
        holding = null;
        view?.clearTimeout(heldTimer);
        clearKeyHold();
        if (was) options.opened?.(false);
        return;
      }
      if (holding !== null && snapshotOf(holding.index) !== holding.meant) {
        holding.spoiled = true;
        rows[holding.index]?.element.classList.remove('holding');
      }
      if (keyHolding !== null && (now.chosen !== keyHolding.index || snapshotOf(keyHolding.index) !== keyHolding.meant)) {
        keyHolding.spoiled = true;
        rows[keyHolding.index]?.element.classList.remove('holding');
        view?.clearTimeout(keyHeldTimer);
      }
      element.setAttribute('aria-label', now.title);
      set(title, now.title);
      while (rows.length > now.lines.length) rows.pop()!.element.remove();
      now.lines.forEach((line, index) => {
        const row = rows[index] ?? (() => {
          const made = makeRow(index);
          rows.push(made);
          return made;
        })();
        set(row.badge, line.label);
        row.badge.hidden = line.label === '';
        set(row.text, line.words);
        const noteText = line.whyNot !== '' ? line.whyNot : line.minded ? `! ${labels.minded}` : '';
        set(row.note, noteText);
        row.note.hidden = noteText === '';
        const chosen = index === now.chosen;
        row.element.classList.toggle('chosen', chosen);
        row.element.classList.toggle('cannot', line.whyNot !== '');
        row.element.classList.toggle('minded', line.minded);
        row.element.setAttribute('aria-selected', String(chosen));
      });
      set(said, now.said);
      set(keys, now.keys);
      if (!was) options.opened?.(true);
    },
    back() {
      if (facts === null) return false;
      holding = null;
      clearKeyHold();
      options.ask({ act: 'back' });
      return true;
    },
    dispose() {
      view?.clearTimeout(heldTimer);
      clearKeyHold();
      document.removeEventListener('keydown', onKeyDown, true);
      document.removeEventListener('keyup', onKeyUp, true);
      view?.removeEventListener('blur', onBlur);
      element.remove();
    },
  };
}
