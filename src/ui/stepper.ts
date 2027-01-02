/**
 * Bounded quantity stepper (`− [n] +`) for mouse, keyboard, and controller.
 *
 * The limits come from the game; the stepper keeps the chosen amount inside them. The amount sits
 * in a numeric `<input type="number">`, so screen navigation steps it with controller Left/Right,
 * keyboard Left/Right step it here, and the buttons step it on click or button activation.
 */
export interface StepperClasses {
  readonly root: string;
  readonly step: string;
}

export interface StepperLabels {
  readonly fewer: string;
  readonly more: string;
  readonly fewerGlyph: string;
  readonly moreGlyph: string;
}

export interface StepperOptions {
  readonly document?: Document;
  readonly classes?: Partial<StepperClasses>;
  readonly labels?: Partial<StepperLabels>;
}

export interface Stepper {
  readonly element: HTMLElement;
  readonly input: HTMLInputElement;
  readonly down: HTMLButtonElement;
  readonly up: HTMLButtonElement;
  /** The chosen amount, always within the current limits. */
  value(): number;
  /** Sets new limits, keeping the chosen amount when it still fits, else `initial` (minimum by default). */
  limit(minimum: number, maximum: number, initial?: number): void;
  dispose(): void;
}

export function createStepper(label: string, options: StepperOptions = {}): Stepper {
  const doc = options.document ?? globalThis.document;
  const classes: StepperClasses = {
    root: 'worlds-stepper',
    step: 'worlds-stepper-step',
    ...options.classes,
  };
  const labels: StepperLabels = {
    fewer: `Fewer: ${label}`,
    more: `More: ${label}`,
    fewerGlyph: '−',
    moreGlyph: '+',
    ...options.labels,
  };

  const element = doc.createElement('div');
  element.className = classes.root;

  const down = doc.createElement('button');
  down.type = 'button';
  down.className = classes.step;
  down.setAttribute('data-stepper', 'down');
  down.textContent = labels.fewerGlyph;
  down.setAttribute('aria-label', labels.fewer);

  const input = doc.createElement('input');
  input.type = 'number';
  input.step = '1';
  input.inputMode = 'numeric';
  input.setAttribute('aria-label', label);

  const up = doc.createElement('button');
  up.type = 'button';
  up.className = classes.step;
  up.setAttribute('data-stepper', 'up');
  up.textContent = labels.moreGlyph;
  up.setAttribute('aria-label', labels.more);

  element.append(down, input, up);

  let minimum = 1;
  let maximum = 1;

  const clamp = (amount: number): number =>
    Math.min(maximum, Math.max(minimum, Number.isFinite(amount) ? Math.round(amount) : minimum));

  const fireInput = (): void => {
    const EventCtor = input.ownerDocument?.defaultView?.Event ?? globalThis.Event;
    input.dispatchEvent(new EventCtor('input', { bubbles: true }));
  };

  const set = (amount: number): void => {
    const clamped = clamp(amount);
    const next = String(clamped);
    if (input.value !== next) {
      input.value = next;
      fireInput();
    }
    down.disabled = input.disabled || clamped <= minimum;
    up.disabled = input.disabled || clamped >= maximum;
  };

  const onDown = (): void => {
    if (!down.disabled) set(Number(input.value) - 1);
  };
  const onUp = (): void => {
    if (!up.disabled) set(Number(input.value) + 1);
  };
  const onChange = (): void => {
    set(Number(input.value));
  };
  const onKeyDown = (event: KeyboardEvent): void => {
    if (input.disabled || event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey) return;
    const key = event.code || event.key;
    if (key !== 'ArrowLeft' && key !== 'ArrowRight') return;
    event.preventDefault();
    set(Number(input.value) + (key === 'ArrowLeft' ? -1 : 1));
  };

  down.addEventListener('click', onDown);
  up.addEventListener('click', onUp);
  input.addEventListener('change', onChange);
  input.addEventListener('keydown', onKeyDown);

  return {
    element,
    input,
    down,
    up,
    value: () => clamp(Number(input.value)),
    limit(low, high, initial) {
      minimum = Math.min(low, high);
      maximum = Math.max(low, high);
      input.min = String(minimum);
      input.max = String(maximum);
      input.disabled = minimum === maximum;
      const current = Number(input.value);
      set(input.value !== '' && Number.isFinite(current) && current >= minimum && current <= maximum ? current : initial ?? minimum);
    },
    dispose() {
      down.removeEventListener('click', onDown);
      up.removeEventListener('click', onUp);
      input.removeEventListener('change', onChange);
      input.removeEventListener('keydown', onKeyDown);
    },
  };
}
