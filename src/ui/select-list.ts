/**
 * Skinned `<select>` dropdown listbox replacing Servo's unstyled native popup.
 *
 * Intercepts single-select `<select>` controls inside `scope` (defaulting to `shell`): pressing a
 * select, pressing Enter/Space/F4/Alt+Arrow on it, or activating it with a controller opens a
 * modal `<dialog>` listbox positioned beside the control. Choosing an option updates the `<select>`
 * and dispatches bubbling `input` and `change` events.
 *
 * Closed-picker rule: action pickers marked `data-no-step` (or all selects when `blockClosedTyping`
 * is enabled) never silently change selection on closed `Home`/`End` or printable typing keys.
 */
export interface SelectListClasses {
  readonly dialog: string;
  readonly group: string;
  readonly option: string;
}

export interface SelectListInputObservation {
  readonly fact: {
    readonly kind: string;
    readonly button?: string;
    readonly edge?: string;
  };
}

export interface SelectListInputPort {
  subscribe(observer: (input: SelectListInputObservation) => void): () => void;
}

export interface SelectListOptions {
  readonly classes?: Partial<SelectListClasses>;
  /** Element or document whose `<select>` controls this list intercepts. Defaults to `shell`. */
  readonly scope?: HTMLElement | Document;
  /** When true, blocks closed `Home`/`End`/typing mutation on every managed `<select>`, not only `data-no-step`. */
  readonly blockClosedTyping?: boolean;
  /** Optional Engine input port for standalone controller D-pad / Accept / Back handling while open. */
  readonly input?: SelectListInputPort;
}

export interface SelectList {
  readonly dialog: HTMLDialogElement;
  isOpen(): boolean;
  open(select: HTMLSelectElement): void;
  /** Closes with the choice unchanged. */
  close(): void;
  dispose(): void;
}

const OPENING_KEYS = new Set(['Enter', 'NumpadEnter', 'Space', 'F4']);
const PAD_ACCEPT = 'button-0';
const PAD_BACK = 'button-1';
const PAD_UP = 'button-12';
const PAD_DOWN = 'button-13';

function isElementLike(node: unknown): node is Element {
  return node !== null && typeof node === 'object' && 'tagName' in node && typeof (node as Element).tagName === 'string';
}

function isDocumentScope(scope: HTMLElement | Document): scope is Document {
  return 'createElement' in scope && !('tagName' in scope);
}

export function mountSelectList(
  shell: HTMLElement,
  sync: () => void = () => {},
  options: SelectListOptions = {},
): SelectList {
  const doc = shell.ownerDocument;
  const classes: SelectListClasses = {
    dialog: 'worlds-select-list',
    group: 'worlds-select-group',
    option: 'worlds-select-option',
    ...options.classes,
  };
  const scope = options.scope ?? shell;
  const blockAllClosedTyping = options.blockClosedTyping === true;

  const dialog = doc.createElement('dialog');
  dialog.className = classes.dialog;
  dialog.setAttribute('data-rusty-ui-interactive', '');
  const list = doc.createElement('div');
  list.setAttribute('role', 'listbox');
  dialog.append(list);
  shell.append(dialog);

  const inScope = (el: Element): boolean => isDocumentScope(scope) || scope.contains(el);

  const choosable = (target: EventTarget | null): HTMLSelectElement | null => {
    if (!isElementLike(target) || typeof target.closest !== 'function') return null;
    const found = target.closest('select');
    if (!isElementLike(found) || found.tagName.toUpperCase() !== 'SELECT') return null;
    const select = found as HTMLSelectElement;
    if (!inScope(select) || select.disabled || select.multiple || (select.size ?? 0) > 1) return null;
    return select;
  };

  let owner: HTMLSelectElement | null = null;
  let ownerDialog: HTMLDialogElement | null = null;
  let enabledRows: HTMLElement[] = [];

  const close = (): void => {
    const select = owner;
    owner = null;
    enabledRows = [];
    ownerDialog?.removeEventListener('close', close);
    ownerDialog = null;
    if (dialog.open) dialog.close();
    list.replaceChildren();
    if (select && select.isConnected !== false) select.focus?.({ preventScroll: true });
    sync();
  };

  const choose = (index: number): void => {
    const select = owner;
    if (!select || select.isConnected === false || select.disabled) {
      close();
      return;
    }
    const option = select.options[index];
    if (!option || option.disabled) return;
    const changed = select.selectedIndex !== index;
    close();
    if (!changed) return;
    select.selectedIndex = index;
    const EventCtor = select.ownerDocument?.defaultView?.Event ?? globalThis.Event;
    select.dispatchEvent(new EventCtor('input', { bubbles: true }));
    select.dispatchEvent(new EventCtor('change', { bubbles: true }));
  };

  /** Places the listbox below the control, or above when below has less room, clamped to the viewport. */
  const place = (select: HTMLSelectElement): void => {
    const view = doc.defaultView;
    const width = view?.innerWidth ?? 0;
    const height = view?.innerHeight ?? 0;
    const anchor = select.getBoundingClientRect();
    const anchorBottom = anchor.bottom ?? anchor.top + anchor.height;
    dialog.style.minWidth = `${anchor.width}px`;
    const below = height - anchorBottom;
    const above = anchor.top;
    const room = Math.max(below, above) - 8;
    dialog.style.maxHeight = room > 0 ? `${room}px` : '';
    const box = dialog.getBoundingClientRect();
    const top = box.height <= below - 8 || below >= above ? anchorBottom : anchor.top - box.height;
    dialog.style.top = `${Math.max(0, top)}px`;
    dialog.style.left = `${Math.max(0, Math.min(anchor.left, width - box.width))}px`;
  };

  const open = (select: HTMLSelectElement): void => {
    if (owner === select && dialog.open) return;
    if (owner) close();
    owner = select;
    const rows: HTMLElement[] = [];
    const focusable: HTMLElement[] = [];
    let current: HTMLElement | null = null;
    let runningIndex = 0;

    list.setAttribute(
      'aria-label',
      select.getAttribute('aria-label') ?? select.labels?.[0]?.textContent?.trim() ?? '',
    );

    for (const child of Array.from(select.children)) {
      const group = child.tagName?.toUpperCase() === 'OPTGROUP' ? (child as HTMLOptGroupElement) : null;
      if (group) {
        const heading = doc.createElement('div');
        heading.className = classes.group;
        heading.setAttribute('role', 'presentation');
        heading.textContent = group.label;
        rows.push(heading);
      }
      for (const el of group ? Array.from(group.children) : [child]) {
        if (el.tagName?.toUpperCase() !== 'OPTION') continue;
        const option = el as HTMLOptionElement;
        const index = typeof option.index === 'number' ? option.index : runningIndex;
        runningIndex++;
        if (option.hidden) continue;
        const row = doc.createElement('div');
        row.className = classes.option;
        row.setAttribute('role', 'option');
        row.textContent = option.label || option.textContent || '';
        const disabled = Boolean(option.disabled || group?.disabled === true);
        row.setAttribute('aria-selected', String(index === select.selectedIndex));
        if (disabled) {
          row.setAttribute('aria-disabled', 'true');
        } else {
          row.tabIndex = 0;
          row.addEventListener('click', () => choose(index));
          focusable.push(row);
        }
        if (index === select.selectedIndex) current = row;
        rows.push(row);
      }
    }

    enabledRows = focusable;
    list.replaceChildren(...rows);
    // A select inside a modal closes its list when that modal closes.
    const containing = typeof select.closest === 'function' ? select.closest('dialog') : null;
    ownerDialog = containing && containing !== dialog ? (containing as HTMLDialogElement) : null;
    ownerDialog?.addEventListener('close', close);
    if (!dialog.open) dialog.showModal();
    place(select);
    const first = current && current.tabIndex === 0 ? current : enabledRows[0] ?? null;
    first?.focus?.();
    sync();
  };

  const moveFocus = (delta: -1 | 1): void => {
    if (enabledRows.length === 0) return;
    const active = doc.activeElement as HTMLElement | null;
    const at = active ? enabledRows.indexOf(active) : -1;
    const next = at < 0
      ? (delta > 0 ? 0 : enabledRows.length - 1)
      : Math.min(enabledRows.length - 1, Math.max(0, at + delta));
    enabledRows[next]?.focus?.();
  };

  // A press on a select opens the list in place of the native popup; any press outside closes it.
  // A press can arrive as pointerdown, mousedown, or both in sequence: take it once.
  let pressTaken = false;
  const onPress = (event: MouseEvent): void => {
    const repeat = pressTaken && event.type === 'mousedown';
    pressTaken = event.type === 'pointerdown';
    const inside = isElementLike(event.target) && event.target !== dialog && dialog.contains(event.target);
    if (inside) return;
    const select = dialog.open ? null : choosable(event.target);
    if (!dialog.open && !select) return;
    event.preventDefault();
    event.stopPropagation();
    if (repeat) return;
    if (dialog.open) close();
    else if (select && event.button === 0) {
      select.focus?.({ preventScroll: true });
      open(select);
    }
  };

  const onRelease = (): void => {
    pressTaken = false;
  };

  // Suppress native select popup clicks; synthetic/controller clicks (detail === 0) open the list.
  const onClick = (event: MouseEvent): void => {
    const select = choosable(event.target);
    if (!select) return;
    event.preventDefault();
    if (event.detail === 0 && !dialog.open) open(select);
  };

  const onKeyDown = (event: KeyboardEvent): void => {
    const code = event.code || event.key;
    if (dialog.open) {
      if (code === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
        close();
        return;
      }
      if (code === 'ArrowDown' || code === 'ArrowUp') {
        event.preventDefault();
        event.stopPropagation();
        moveFocus(code === 'ArrowDown' ? 1 : -1);
        return;
      }
      const row = isElementLike(event.target) && typeof event.target.closest === 'function'
        ? (event.target.closest('[role="option"]') as HTMLElement | null)
        : null;
      if (row && dialog.contains(row) && (code === 'Enter' || code === 'NumpadEnter' || code === 'Space' || event.key === ' ')) {
        event.preventDefault();
        event.stopPropagation();
        row.click();
      } else if (code === 'Home' || code === 'End') {
        event.preventDefault();
        event.stopPropagation();
        const target = code === 'Home' ? enabledRows[0] : enabledRows[enabledRows.length - 1];
        target?.focus?.();
      }
      return;
    }

    const select = choosable(event.target);
    if (!select || event.ctrlKey || event.metaKey) return;
    if (
      OPENING_KEYS.has(code)
      || event.key === ' '
      || (event.altKey && (code === 'ArrowDown' || code === 'ArrowUp'))
    ) {
      event.preventDefault();
      event.stopPropagation();
      open(select);
      return;
    }

    // Closed-picker rule: action pickers (data-no-step, e.g. hotbar rebind) must never silently
    // change selection on closed Home/End or printable typeahead keys.
    const noStep = blockAllClosedTyping || select.getAttribute('data-no-step') !== null;
    if (noStep && !event.altKey && (
      code === 'Home'
      || code === 'End'
      || (typeof event.key === 'string' && event.key.length === 1 && code !== 'BracketLeft' && code !== 'BracketRight')
    )) {
      event.preventDefault();
    }
  };

  const onCancel = (event: Event): void => {
    event.preventDefault();
    close();
  };

  dialog.addEventListener('cancel', onCancel);
  doc.addEventListener('pointerdown', onPress, true);
  doc.addEventListener('mousedown', onPress, true);
  doc.addEventListener('pointerup', onRelease, true);
  doc.addEventListener('click', onClick, true);
  doc.addEventListener('keydown', onKeyDown, true);

  const unsubscribeInput = options.input?.subscribe((observation) => {
    const fact = observation.fact;
    if (fact.kind !== 'controller-button' || fact.edge !== 'pressed') return;
    if (dialog.open) {
      if (fact.button === PAD_BACK) {
        close();
      } else if (fact.button === PAD_DOWN) {
        moveFocus(1);
      } else if (fact.button === PAD_UP) {
        moveFocus(-1);
      } else if (fact.button === PAD_ACCEPT) {
        const active = doc.activeElement as HTMLElement | null;
        if (active && enabledRows.includes(active)) active.click();
      }
      return;
    }
    if (fact.button === PAD_ACCEPT) {
      const select = choosable(doc.activeElement);
      if (select) open(select);
    }
  });

  return {
    dialog,
    isOpen: () => dialog.open,
    open,
    close: () => {
      if (dialog.open) close();
    },
    dispose() {
      dialog.removeEventListener('cancel', onCancel);
      doc.removeEventListener('pointerdown', onPress, true);
      doc.removeEventListener('mousedown', onPress, true);
      doc.removeEventListener('pointerup', onRelease, true);
      doc.removeEventListener('click', onClick, true);
      doc.removeEventListener('keydown', onKeyDown, true);
      unsubscribeInput?.();
      owner = null;
      enabledRows = [];
      ownerDialog?.removeEventListener('close', close);
      ownerDialog = null;
      if (dialog.open) dialog.close();
      dialog.remove();
    },
  };
}
