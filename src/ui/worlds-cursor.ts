/**
 * Custom in-app skinned cursor system for Rusty Worlds.
 *
 * Replaces the OS pointer inside the app (`cursor: none`) with a GPU-composited (`translate3d`)
 * semantic cursor layer sitting above every modal, tooltip, and drag ghost. Games can replace
 * individual or all cursor states via SVG markup or image URLs without changing cursor logic.
 *
 * Lifecycle guarantees:
 * - Never leaks a stuck `grabbing` or `invalid` override across modal close, Escape, blur,
 *   pointercancel, or lost button state (`buttons === 0`).
 * - Automatically hides while pointer-locked (`document.pointerLockElement != null` or
 *   `options.isPointerLocked?.()`), when the pointer leaves the window, or when the window blurs.
 * - Immediately reappears on unlock / pointer entry without coordinate jumps.
 */

export type CursorState =
  | 'default'
  | 'pointer'
  | 'grab'
  | 'grabbing'
  | 'interact'
  | 'talk'
  | 'inspect'
  | 'attack'
  | 'target'
  | 'text'
  | 'disabled'
  | 'invalid';

export interface CursorArt {
  /** Inline SVG markup (`<svg ...>...</svg>`) or image URL. */
  readonly svg?: string;
  readonly url?: string;
  /** Hotspot offset in px inside the rendered cursor square (defaults to `[0, 0]`). */
  readonly hotspot?: readonly [number, number];
  /** Rendered width/height in px (defaults to `30`). */
  readonly size?: number;
}

export interface CursorOverridePort {
  setOverride(owner: string, state: CursorState | null): void;
  clearOverrides(owner?: string): void;
}

export interface CursorOptions {
  /** Hide native OS cursor across `document.documentElement` while active (defaults to `true`). */
  readonly hideNative?: boolean;
  /** Returns true while gameplay holds pointer lock so the custom cursor stays hidden. */
  readonly isPointerLocked?: () => boolean;
  /** Custom per-state artwork replacing defaults. */
  readonly art?: Partial<Record<CursorState, CursorArt>>;
  /** Optional explicit class prefix or extra class on cursor root. */
  readonly className?: string;
  /** Optional initial active flag (defaults to `true`). */
  readonly active?: boolean;
}

export interface MountedCursor extends CursorOverridePort {
  readonly element: HTMLElement;
  state(): CursorState;
  position(): { readonly x: number; readonly y: number; readonly visible: boolean };
  setActive(active: boolean): void;
  setVisible(visible: boolean): void;
  setState(state: CursorState): void;
  setArt(overrides: Partial<Record<CursorState, CursorArt>>): void;
  /** Clears all transient overrides and restores default state cleanly. */
  reset(): void;
  dispose(): void;
}

const VALID_STATES: ReadonlySet<string> = new Set<CursorState>([
  'default',
  'pointer',
  'grab',
  'grabbing',
  'interact',
  'talk',
  'inspect',
  'attack',
  'target',
  'text',
  'disabled',
  'invalid',
]);

/** Crisp default vector cursors driven by `--worlds-cursor-*` tokens. */
export const DEFAULT_CURSOR_ART: Readonly<Record<CursorState, CursorArt>> = Object.freeze({
  default: {
    hotspot: [4, 3],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M5 3L25 14.5L15.6 17.2L12.5 27L5 3Z" fill="var(--worlds-cursor-color,#f5ebd1)" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="2" stroke-linejoin="round"/>
      <path d="M7.5 6.8L20 14.1L14.2 15.8L12.1 22.3L7.5 6.8Z" fill="var(--worlds-cursor-accent,#e5b864)" opacity=".55"/>
    </svg>`,
  },
  pointer: {
    hotspot: [5, 3],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M5 3L26 14L16.2 17.2L12.8 27.5L5 3Z" fill="var(--worlds-cursor-accent,#e5b864)" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="2" stroke-linejoin="round"/>
      <circle cx="24" cy="6" r="3" fill="var(--worlds-cursor-color,#f5ebd1)" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="1.4"/>
    </svg>`,
  },
  grab: {
    hotspot: [15, 13],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M10 14V9.5a2 2 0 1 1 4 0V13m0-3.5V7a2 2 0 1 1 4 0v6m0-4.5a2 2 0 1 1 4 0V15m0-3.5a2 2 0 1 1 4 0V19c0 5-3.5 9-8.5 9h-2c-3.5 0-6-2.2-7.8-5.7L6 18.6a2 2 0 0 1 3.3-2.1L10 17.5" fill="var(--worlds-cursor-color,#f5ebd1)" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/>
    </svg>`,
  },
  grabbing: {
    hotspot: [15, 15],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M9 15c0-2 1.8-3 3.5-2.5V12a2 2 0 0 1 4 0 2 2 0 0 1 4 0v.8a2 2 0 0 1 3.8 1V19c0 4.8-3.4 8.5-8 8.5h-2c-3.4 0-5.8-2-7.3-5.2L5.8 19.6a2 2 0 0 1 3.2-2.2V15Z" fill="var(--worlds-cursor-accent,#e5b864)" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="2" stroke-linejoin="round"/>
      <path d="M12.5 14v4M16.5 13.5v4.5M20.5 14.5v3.5" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="1.6" stroke-linecap="round"/>
    </svg>`,
  },
  interact: {
    hotspot: [15, 15],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="16" cy="16" r="10" fill="rgb(16 22 28 / .72)" stroke="var(--worlds-cursor-accent,#e5b864)" stroke-width="2.2"/>
      <circle cx="16" cy="16" r="3.5" fill="var(--worlds-cursor-color,#f5ebd1)"/>
      <path d="M16 3v4M16 25v4M3 16h4M25 16h4" stroke="var(--worlds-cursor-accent,#e5b864)" stroke-width="2" stroke-linecap="round"/>
    </svg>`,
  },
  talk: {
    hotspot: [10, 26],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M5 9a5 5 0 0 1 5-5h12a5 5 0 0 1 5 5v9a5 5 0 0 1-5 5h-7.5L8 28v-5H10a5 5 0 0 1-5-5V9Z" fill="var(--worlds-cursor-color,#f5ebd1)" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="2" stroke-linejoin="round"/>
      <circle cx="11.5" cy="13.5" r="1.7" fill="var(--worlds-cursor-outline,#120f0b)"/>
      <circle cx="16" cy="13.5" r="1.7" fill="var(--worlds-cursor-outline,#120f0b)"/>
      <circle cx="20.5" cy="13.5" r="1.7" fill="var(--worlds-cursor-outline,#120f0b)"/>
    </svg>`,
  },
  inspect: {
    hotspot: [13, 13],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="13" cy="13" r="8" fill="rgb(16 22 28 / .55)" stroke="var(--worlds-cursor-accent,#e5b864)" stroke-width="2.4"/>
      <path d="M19 19l8 8" stroke="var(--worlds-cursor-color,#f5ebd1)" stroke-width="3.2" stroke-linecap="round"/>
      <path d="M19 19l8 8" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="1.4" stroke-linecap="round"/>
      <circle cx="10.5" cy="10.5" r="2" fill="var(--worlds-cursor-color,#f5ebd1)" opacity=".7"/>
    </svg>`,
  },
  attack: {
    hotspot: [6, 6],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M6 6l15 15M6 6l5 1M6 6l1 5" stroke="var(--worlds-cursor-danger,#e05d44)" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"/>
      <path d="M18 22l5-5M21 21l5 5" stroke="var(--worlds-cursor-color,#f5ebd1)" stroke-width="2.6" stroke-linecap="round"/>
      <path d="M26 6L11 21" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="1.8" stroke-linecap="round" opacity=".6"/>
    </svg>`,
  },
  target: {
    hotspot: [16, 16],
    size: 32,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="16" cy="16" r="10" stroke="var(--worlds-cursor-danger,#e05d44)" stroke-width="2"/>
      <path d="M16 3v6M16 23v6M3 16h6M23 16h6" stroke="var(--worlds-cursor-color,#f5ebd1)" stroke-width="2.2" stroke-linecap="round"/>
      <circle cx="16" cy="16" r="2.2" fill="var(--worlds-cursor-danger,#e05d44)"/>
    </svg>`,
  },
  text: {
    hotspot: [16, 16],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <path d="M11 6h10M11 26h10M16 6v20" stroke="var(--worlds-cursor-outline,#120f0b)" stroke-width="4.4" stroke-linecap="round"/>
      <path d="M11 6h10M11 26h10M16 6v20" stroke="var(--worlds-cursor-color,#f5ebd1)" stroke-width="2" stroke-linecap="round"/>
    </svg>`,
  },
  disabled: {
    hotspot: [15, 15],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="16" cy="16" r="10" fill="rgb(16 22 28 / .72)" stroke="#9a9890" stroke-width="2.4"/>
      <path d="M9.5 22.5l13-13" stroke="#9a9890" stroke-width="2.4" stroke-linecap="round"/>
    </svg>`,
  },
  invalid: {
    hotspot: [15, 15],
    size: 30,
    svg: `<svg viewBox="0 0 32 32" fill="none" xmlns="http://www.w3.org/2000/svg">
      <circle cx="16" cy="16" r="10" fill="rgb(32 10 8 / .82)" stroke="var(--worlds-cursor-danger,#e05d44)" stroke-width="2.6"/>
      <path d="M9.5 22.5l13-13" stroke="var(--worlds-cursor-danger,#e05d44)" stroke-width="2.8" stroke-linecap="round"/>
    </svg>`,
  },
});

function isElement(node: unknown): node is Element {
  return node !== null && typeof node === 'object' && 'tagName' in node && typeof (node as Element).tagName === 'string';
}

function asCursorState(value: string | null | undefined): CursorState | null {
  return value && VALID_STATES.has(value) ? (value as CursorState) : null;
}

/** Infers the semantic cursor state from the hovered DOM element in a single allocation-free walk. */
export function detectCursorState(target: EventTarget | null): CursorState {
  if (!isElement(target)) return 'default';
  let cur: Element | null = target;
  let inferred: CursorState = 'default';
  while (cur) {
    const custom = asCursorState(cur.getAttribute?.('data-cursor'));
    if (custom) return custom;
    if (
      (cur as HTMLButtonElement).disabled === true
      || cur.getAttribute?.('disabled') !== null && cur.getAttribute?.('disabled') !== undefined
      || cur.getAttribute?.('aria-disabled') === 'true'
      || cur.classList?.contains('cannot')
      || cur.classList?.contains('is-disabled')
    ) {
      return 'disabled';
    }
    if (inferred === 'default') {
      const tag = cur.tagName.toUpperCase();
      if (cur.getAttribute?.('draggable') === 'true') {
        inferred = 'grab';
      } else if (cur.classList?.contains('place') && !cur.classList?.contains('empty')) {
        inferred = 'grab';
      } else if (tag === 'TEXTAREA') {
        inferred = 'text';
      } else if (tag === 'INPUT') {
        const type = ((cur as HTMLInputElement).type || 'text').toLowerCase();
        inferred = type === 'range'
          ? 'grab'
          : (type === 'button' || type === 'submit' || type === 'checkbox' || type === 'radio')
            ? 'pointer'
            : 'text';
      } else if (
        tag === 'BUTTON'
        || tag === 'SELECT'
        || (tag === 'A' && cur.getAttribute?.('href') !== null)
        || cur.getAttribute?.('role') === 'button'
        || cur.getAttribute?.('role') === 'option'
        || cur.getAttribute?.('role') === 'tab'
        || cur.classList?.contains('worlds-scrollbar-thumb')
      ) {
        inferred = 'pointer';
      }
    }
    cur = cur.parentElement;
  }
  return inferred;
}

export function mountCursor(root: HTMLElement, options: CursorOptions = {}): MountedCursor {
  const doc = root.ownerDocument;
  const view = doc.defaultView;
  const docEl = doc.documentElement ?? root;
  const hideNative = options.hideNative !== false;

  const element = doc.createElement('div');
  element.className = options.className ? `worlds-cursor ${options.className}` : 'worlds-cursor';
  element.setAttribute('aria-hidden', 'true');
  element.setAttribute('data-cursor-state', 'default');
  element.hidden = true;
  Object.assign(element.style, {
    position: 'fixed',
    left: '0',
    top: '0',
    pointerEvents: 'none',
    willChange: 'transform',
  });

  const artHost = doc.createElement('div');
  artHost.className = 'worlds-cursor__art';
  element.append(artHost);
  root.append(element);

  let artMap: Record<CursorState, CursorArt> = {
    ...DEFAULT_CURSOR_ART,
    ...options.art,
  };
  let active = options.active !== false;
  let visible = false;
  let hasMoved = false;
  let posX = 0;
  let posY = 0;
  let baseState: CursorState = 'default';
  let currentState: CursorState = 'default';
  let lastRenderedState: CursorState | null = null;
  let lastArtVersion = 0;
  let artVersion = 1;
  const overrides: { owner: string; state: CursorState }[] = [];

  const isLocked = (): boolean =>
    doc.pointerLockElement != null || options.isPointerLocked?.() === true;

  const applyNativeHide = (): void => {
    const shouldHide = hideNative && active && !isLocked();
    docEl.classList?.toggle?.('worlds-cursor-active', shouldHide);
  };

  const renderPosition = (): void => {
    const art = artMap[currentState] ?? DEFAULT_CURSOR_ART.default;
    const [hx, hy] = art.hotspot ?? [0, 0];
    element.style.transform = `translate3d(${(posX - hx).toFixed(1)}px, ${(posY - hy).toFixed(1)}px, 0)`;
  };

  const renderArt = (): void => {
    if (lastRenderedState === currentState && lastArtVersion === artVersion) return;
    lastRenderedState = currentState;
    lastArtVersion = artVersion;
    const art = artMap[currentState] ?? DEFAULT_CURSOR_ART.default;
    const size = art.size ?? 30;
    artHost.style.width = `${size}px`;
    artHost.style.height = `${size}px`;
    if (art.url) {
      const img = doc.createElement('img');
      img.src = art.url;
      img.alt = '';
      img.draggable = false;
      Object.assign(img.style, { width: '100%', height: '100%', display: 'block', pointerEvents: 'none' });
      artHost.replaceChildren(img);
    } else {
      artHost.innerHTML = art.svg ?? DEFAULT_CURSOR_ART.default.svg ?? '';
    }
    element.setAttribute('data-cursor-state', currentState);
  };

  const syncVisibility = (): void => {
    applyNativeHide();
    const show = active && visible && hasMoved && !isLocked();
    element.hidden = !show;
    if (show) {
      renderArt();
      renderPosition();
    }
  };

  const resolveState = (): void => {
    const next = overrides.length > 0 ? overrides[overrides.length - 1]!.state : baseState;
    if (next === currentState) return;
    currentState = next;
    renderArt();
    if (!element.hidden) renderPosition();
  };

  const onMove = (event: MouseEvent | PointerEvent): void => {
    posX = event.clientX;
    posY = event.clientY;
    hasMoved = true;
    visible = true;
    // Safety net: if pointer button is no longer held, drop any stale grabbing override.
    if (typeof event.buttons === 'number' && (event.buttons & 1) === 0 && element.classList.contains('is-down')) {
      element.classList.remove('is-down');
    }
    if (active && !isLocked()) {
      baseState = detectCursorState(event.target);
      resolveState();
    }
    syncVisibility();
  };

  const onDown = (event: MouseEvent | PointerEvent): void => {
    posX = event.clientX;
    posY = event.clientY;
    hasMoved = true;
    visible = true;
    if (event.button === 0) element.classList.add('is-down');
    syncVisibility();
  };

  const onUp = (): void => {
    element.classList.remove('is-down');
  };

  const onLeave = (): void => {
    visible = false;
    element.classList.remove('is-down');
    syncVisibility();
  };

  const onPointerLockChange = (): void => {
    if (isLocked()) {
      visible = false;
      element.classList.remove('is-down');
    }
    syncVisibility();
  };

  const onKeyDown = (event: KeyboardEvent): void => {
    if (event.key === 'Escape') {
      element.classList.remove('is-down');
    }
  };

  const onVisibilityChange = (): void => {
    if (doc.visibilityState === 'hidden') onLeave();
  };

  doc.addEventListener('pointermove', onMove, { capture: true, passive: true });
  doc.addEventListener('mousemove', onMove, { capture: true, passive: true });
  doc.addEventListener('pointerdown', onDown, { capture: true, passive: true });
  doc.addEventListener('pointerup', onUp, { capture: true, passive: true });
  doc.addEventListener('mouseup', onUp, { capture: true, passive: true });
  doc.addEventListener('pointerlockchange', onPointerLockChange);
  doc.addEventListener('keydown', onKeyDown, true);
  doc.addEventListener('visibilitychange', onVisibilityChange);
  docEl.addEventListener?.('mouseleave', onLeave);
  view?.addEventListener('blur', onLeave);

  applyNativeHide();

  return {
    element,
    state: () => currentState,
    position: () => ({ x: posX, y: posY, visible: !element.hidden }),
    setActive(next) {
      active = next;
      if (!next) {
        element.classList.remove('is-down');
        overrides.length = 0;
        baseState = 'default';
        resolveState();
      }
      syncVisibility();
    },
    setVisible(next) {
      visible = next;
      if (next) hasMoved = true;
      syncVisibility();
    },
    setState(next) {
      baseState = next;
      resolveState();
    },
    setOverride(owner, next) {
      const idx = overrides.findIndex((entry) => entry.owner === owner);
      if (next === null) {
        if (idx >= 0) overrides.splice(idx, 1);
      } else if (idx >= 0) {
        overrides[idx]!.state = next;
      } else {
        overrides.push({ owner, state: next });
      }
      resolveState();
    },
    clearOverrides(owner) {
      if (owner === undefined) {
        overrides.length = 0;
      } else {
        for (let i = overrides.length - 1; i >= 0; i--) {
          if (overrides[i]!.owner === owner) overrides.splice(i, 1);
        }
      }
      resolveState();
    },
    setArt(custom) {
      artMap = { ...artMap, ...custom };
      artVersion++;
      renderArt();
      if (!element.hidden) renderPosition();
    },
    reset() {
      overrides.length = 0;
      baseState = 'default';
      element.classList.remove('is-down');
      resolveState();
      syncVisibility();
    },
    dispose() {
      doc.removeEventListener('pointermove', onMove, { capture: true } as EventListenerOptions);
      doc.removeEventListener('mousemove', onMove, { capture: true } as EventListenerOptions);
      doc.removeEventListener('pointerdown', onDown, { capture: true } as EventListenerOptions);
      doc.removeEventListener('pointerup', onUp, { capture: true } as EventListenerOptions);
      doc.removeEventListener('mouseup', onUp, { capture: true } as EventListenerOptions);
      doc.removeEventListener('pointerlockchange', onPointerLockChange);
      doc.removeEventListener('keydown', onKeyDown, true);
      doc.removeEventListener('visibilitychange', onVisibilityChange);
      docEl.removeEventListener?.('mouseleave', onLeave);
      view?.removeEventListener('blur', onLeave);
      docEl.classList?.remove?.('worlds-cursor-active');
      element.remove();
    },
  };
}
