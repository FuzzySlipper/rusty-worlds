/**
 * Range sliders that move. The window's Servo draws an `<input type="range">` without pointer or
 * keyboard handling, so presses only focus it and arrows do nothing. Mounting this gives every
 * range inside `root` mouse press-and-drag along the track, keyboard Left/Right/Home/End when
 * focused, and optional controller D-pad Left/Right stepping: each move updates the value and
 * fires `input`, and releasing a drag (or pressing a key/button) fires `change`.
 *
 * Vertical arrows (`ArrowUp`/`ArrowDown`) are left alone so spatial/controller screen navigation
 * can move focus to neighboring controls.
 */
export interface RangeInputObservation {
  readonly fact: {
    readonly kind: string;
    readonly button?: string;
    readonly edge?: string;
  };
}

export interface RangeInputPort {
  subscribe(observer: (input: RangeInputObservation) => void): () => void;
}

export interface RangeInputOptions {
  /** Optional Engine input port for direct controller D-pad Left/Right stepping on focused ranges. */
  readonly input?: RangeInputPort;
}

export interface MountedRangeInput {
  /** Steps one range input by `direction` (-1 or 1), firing `input` and `change` if its value moved. */
  step(input: HTMLInputElement, direction: -1 | 1): boolean;
  dispose(): void;
}

const DPAD_LEFT = 'button-14';
const DPAD_RIGHT = 'button-15';

interface RangeBounds {
  readonly min: number;
  readonly max: number;
  readonly step: number;
}

function readBounds(input: HTMLInputElement): RangeBounds {
  const parsedMin = input.min !== '' ? Number(input.min) : 0;
  const min = Number.isFinite(parsedMin) ? parsedMin : 0;
  const parsedMax = input.max !== '' ? Number(input.max) : 100;
  const max = Math.max(min, Number.isFinite(parsedMax) ? parsedMax : 100);
  if (input.step === 'any') return { min, max, step: 0 };
  const parsedStep = input.step !== '' ? Number(input.step) : 1;
  const step = Number.isFinite(parsedStep) && parsedStep > 0 ? parsedStep : 1;
  return { min, max, step };
}

/** Rounds past binary floating-point noise (such as `0.1 * 3`) and normalizes `-0` to `'0'`. */
function formatRangeValue(value: number): string {
  const cleaned = Number(value.toFixed(9));
  return String(Object.is(cleaned, -0) ? 0 : cleaned);
}

function isDocumentNode(root: Document | HTMLElement): root is Document {
  return 'createElement' in root && !('tagName' in root);
}

export function mountRangeInput(
  root: Document | HTMLElement,
  options: RangeInputOptions = {},
): MountedRangeInput {
  const doc = isDocumentNode(root) ? root : root.ownerDocument;
  const scope = isDocumentNode(root) ? null : root;
  const view = doc.defaultView;
  let held: { input: HTMLInputElement; start: string } | null = null;

  const fire = (input: HTMLInputElement, type: 'input' | 'change'): void => {
    const EventCtor = input.ownerDocument?.defaultView?.Event ?? globalThis.Event;
    input.dispatchEvent(new EventCtor(type, { bubbles: true }));
  };

  const rangeOf = (target: EventTarget | null): HTMLInputElement | null => {
    const el = target as HTMLInputElement | null;
    if (!el || typeof el !== 'object' || el.tagName?.toUpperCase() !== 'INPUT') return null;
    if (el.type !== 'range' || el.disabled || el.readOnly) return null;
    if (scope !== null && !scope.contains(el)) return null;
    return el;
  };

  /** Sets the slider to the value under `x`, snapped to the nearest step. */
  const follow = (input: HTMLInputElement, x: number): void => {
    const box = input.getBoundingClientRect();
    if (box.width <= 0) return;
    const { min, max, step } = readBounds(input);
    const fraction = Math.min(1, Math.max(0, (x - box.left) / box.width));
    const raw = min + fraction * (max - min);
    const stepped = step > 0
      ? Math.min(max, Math.max(min, min + Math.round((raw - min) / step) * step))
      : raw;
    const before = input.value;
    input.value = formatRangeValue(stepped);
    if (input.value !== before) fire(input, 'input');
  };

  const stepInput = (input: HTMLInputElement, direction: -1 | 1): boolean => {
    if (!rangeOf(input)) return false;
    const { min, max, step } = readBounds(input);
    const delta = step > 0 ? step : (max - min) / 100 || 1;
    const current = input.value !== '' ? Number(input.value) : min;
    const base = Number.isFinite(current) ? current : min;
    const raw = base + direction * delta;
    const next = step > 0
      ? Math.min(max, Math.max(min, min + Math.round((raw - min) / step) * step))
      : Math.min(max, Math.max(min, raw));
    const before = input.value;
    input.value = formatRangeValue(next);
    if (input.value === before) return false;
    fire(input, 'input');
    fire(input, 'change');
    return true;
  };

  const release = (): void => {
    if (!held) return;
    const { input, start } = held;
    held = null;
    if (input.value !== start) fire(input, 'change');
  };

  // Mouse events, which the window fires for every press, rather than pointer events.
  const onDown = (event: MouseEvent): void => {
    const input = rangeOf(event.target);
    if (!input || event.button !== 0) return;
    // Taken here, the press neither selects text nor reaches a handling the slider lacks.
    event.preventDefault();
    input.focus?.({ preventScroll: true });
    held = { input, start: input.value };
    follow(input, event.clientX);
  };

  const onMove = (event: MouseEvent): void => {
    if (!held) return;
    // The button came up outside the window: the drag ended there.
    if ((event.buttons & 1) === 0) {
      release();
      return;
    }
    event.preventDefault();
    follow(held.input, event.clientX);
  };

  const onKeyDown = (event: KeyboardEvent): void => {
    if (event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey) return;
    const input = rangeOf(event.target);
    if (!input) return;
    const key = event.code || event.key;
    if (key === 'ArrowLeft') {
      event.preventDefault();
      stepInput(input, -1);
      return;
    }
    if (key === 'ArrowRight') {
      event.preventDefault();
      stepInput(input, 1);
      return;
    }
    if (key === 'Home' || key === 'End') {
      event.preventDefault();
      const { min, max } = readBounds(input);
      const before = input.value;
      input.value = formatRangeValue(key === 'Home' ? min : max);
      if (input.value !== before) {
        fire(input, 'input');
        fire(input, 'change');
      }
    }
  };

  doc.addEventListener('mousedown', onDown, true);
  doc.addEventListener('mousemove', onMove, true);
  doc.addEventListener('mouseup', release, true);
  doc.addEventListener('keydown', onKeyDown, true);
  view?.addEventListener('blur', release);

  const unsubscribeInput = options.input?.subscribe((observation) => {
    const fact = observation.fact;
    if (fact.kind !== 'controller-button' || fact.edge !== 'pressed') return;
    if (fact.button !== DPAD_LEFT && fact.button !== DPAD_RIGHT) return;
    const active = rangeOf(doc.activeElement);
    if (!active) return;
    stepInput(active, fact.button === DPAD_LEFT ? -1 : 1);
  });

  return {
    step: stepInput,
    dispose() {
      held = null;
      doc.removeEventListener('mousedown', onDown, true);
      doc.removeEventListener('mousemove', onMove, true);
      doc.removeEventListener('mouseup', release, true);
      doc.removeEventListener('keydown', onKeyDown, true);
      view?.removeEventListener('blur', release);
      unsubscribeInput?.();
    },
  };
}
