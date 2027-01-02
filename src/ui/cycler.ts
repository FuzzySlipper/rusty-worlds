/**
 * Choice cycler (`‹ value ›`): previous and next buttons step through published options and the
 * value between them shows the current one. Replaces a native `<select>` where mouse, keyboard,
 * and controller all need direct button focus without dropdown popups.
 *
 * Unavailable options are skipped. Restriction notes are stored on `data-tooltip` (never native
 * `title`, which Servo does not display) so `tooltip.ts` draws them on hover and focus.
 * Typing arbitrary keys while focused on the cycler never changes the selection.
 */
export interface CyclerOption {
  readonly id: string;
  readonly label: string;
  readonly available?: boolean;
  readonly restriction?: string | null;
}

export interface CyclerClasses {
  readonly root: string;
  readonly step: string;
  readonly value: string;
}

export interface CyclerLabels {
  readonly previous: string;
  readonly next: string;
  readonly previousGlyph: string;
  readonly nextGlyph: string;
}

export interface CyclerOptions {
  readonly document?: Document;
  readonly classes?: Partial<CyclerClasses>;
  readonly labels?: Partial<CyclerLabels>;
}

export interface Cycler {
  readonly element: HTMLElement;
  readonly previous: HTMLButtonElement;
  readonly next: HTMLButtonElement;
  readonly output: HTMLElement;
  value(): string;
  /** Steps to an option programmatically without invoking `onChange`. */
  set(id: string): void;
  /** Steps by -1 or +1 to the next available option, invoking `onChange` if it changed. */
  step(direction: -1 | 1): boolean;
  dispose(): void;
}

export function createCycler(
  label: string,
  options: readonly CyclerOption[],
  current: string,
  onChange: (id: string) => void,
  config: CyclerOptions = {},
): Cycler {
  const doc = config.document ?? globalThis.document;
  const classes: CyclerClasses = {
    root: 'worlds-cycler',
    step: 'worlds-cycler-step',
    value: 'worlds-cycler-value',
    ...config.classes,
  };
  const labels: CyclerLabels = {
    previous: `Previous ${label.toLowerCase()}`,
    next: `Next ${label.toLowerCase()}`,
    previousGlyph: '‹',
    nextGlyph: '›',
    ...config.labels,
  };

  const element = doc.createElement('div');
  element.className = classes.root;
  element.setAttribute('role', 'group');
  element.setAttribute('aria-label', label);
  element.setAttribute('data-cycler', label);

  const previous = doc.createElement('button');
  previous.type = 'button';
  previous.className = classes.step;
  previous.textContent = labels.previousGlyph;
  previous.setAttribute('aria-label', labels.previous);

  const next = doc.createElement('button');
  next.type = 'button';
  next.className = classes.step;
  next.textContent = labels.nextGlyph;
  next.setAttribute('aria-label', labels.next);

  const output = doc.createElement('output');
  output.className = classes.value;
  output.setAttribute('aria-live', 'polite');
  element.append(previous, output, next);

  let index = Math.max(0, options.findIndex((option) => option.id === current));

  const draw = (): void => {
    const option = options[index];
    output.textContent = option ? option.label : '';
    if (option?.restriction) output.setAttribute('data-tooltip', option.restriction);
    else output.removeAttribute('data-tooltip');
    element.setAttribute('data-value', option?.id ?? '');
    const choices = options.filter((candidate) => candidate.available !== false).length;
    const locked = choices === 0 || (choices === 1 && option?.available !== false);
    previous.disabled = locked;
    next.disabled = locked;
  };

  const step = (direction: -1 | 1): boolean => {
    if (options.length === 0) return false;
    let at = index;
    for (let tries = 0; tries < options.length; tries++) {
      at = (at + direction + options.length) % options.length;
      if (options[at]!.available !== false) break;
    }
    if (at === index || options[at]?.available === false) return false;
    index = at;
    draw();
    onChange(options[index]!.id);
    return true;
  };

  const onPrevious = (): void => {
    if (!previous.disabled) step(-1);
  };
  const onNext = (): void => {
    if (!next.disabled) step(1);
  };

  previous.addEventListener('click', onPrevious);
  next.addEventListener('click', onNext);
  draw();

  return {
    element,
    previous,
    next,
    output,
    value: () => options[index]?.id ?? '',
    set(id) {
      const at = options.findIndex((option) => option.id === id);
      if (at >= 0) {
        index = at;
        draw();
      }
    },
    step,
    dispose() {
      previous.removeEventListener('click', onPrevious);
      next.removeEventListener('click', onNext);
    },
  };
}
