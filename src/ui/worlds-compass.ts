/** What `RustyWorlds.Presentation.CompassPage` publishes, or null where there is no compass. */
export interface CompassFacts {
  /** Which way the player faces, in radians: 0 is north and a quarter turn is east. */
  readonly yaw: number;
  /** What comes first, and then the nearest. */
  readonly marks: readonly CompassMarkFacts[];
}

export interface CompassMarkFacts {
  readonly id: string;
  readonly kind: string;
  readonly name: string;
  /** The whole of it in words, with how far and which way. */
  readonly says: string;
  readonly bearing: number;
  /** Whether it is before them, and so on the band. */
  readonly ahead: boolean;
  readonly named: boolean;
}

export interface CompassOptions {
  /** What stands for the eight winds, beginning with north. */
  readonly winds?: readonly string[];
  /** What the list is called for whoever has the page read to them. */
  readonly label?: string;
}

export interface MountedCompass {
  readonly element: HTMLElement;
  show(facts: CompassFacts | null): void;
  dispose(): void;
}

const HALF = Math.PI / 2;
const TICKS = 24;

/** Where a direction is on the band, in parts of its width from the left, or null for what is behind them. */
export function onBand(bearing: number, yaw: number): number | null {
  const turn = 2 * Math.PI;
  const off = ((((bearing - yaw + Math.PI) % turn) + turn) % turn) - Math.PI;
  // Rounding puts what lies exactly beside them now on this side and now on that.
  return Math.abs(off) > HALF + 1e-6 ? null : 0.5 + off / (2 * HALF);
}

/**
 * Draws the half of the world that the player has before them as a band, with the winds, marks for what lies there and the names of a
 * few. All of it, also what is behind them, is there as a list of sentences for whoever can't see the band.
 *
 * It has no look of its own beyond where things stand. The game styles these classes: `worlds-compass`, `band`, `wind` with `main`, `tick`,
 * `middle`, `mark` with the kind the game gave it, `pip`, `name`, and `list`.
 */
export function mountCompass(root: HTMLElement, options: CompassOptions = {}): MountedCompass {
  const document = root.ownerDocument;
  const winds = options.winds ?? ['N', 'NE', 'E', 'SE', 'S', 'SW', 'W', 'NW'];
  const make = (kind: string, className: string, parent: HTMLElement): HTMLElement => {
    const element = document.createElement(kind);
    element.className = className;
    parent.append(element);
    return element;
  };
  const element = document.createElement('div');
  element.className = 'worlds-compass';
  element.hidden = true;
  element.style.pointerEvents = 'none';
  const band = make('div', 'band', element);
  band.setAttribute('aria-hidden', 'true');
  Object.assign(band.style, { position: 'relative', overflow: 'hidden' });
  const stands = (one: HTMLElement): HTMLElement => {
    Object.assign(one.style, { position: 'absolute', transform: 'translateX(-50%)' });
    return one;
  };
  const ticks = Array.from({ length: TICKS }, (_, i) => {
    const wind = i % 3 === 0 ? winds[i / 3] : undefined;
    const one = stands(make('span', wind === undefined ? 'tick' : i % 6 === 0 ? 'wind main' : 'wind', band));
    if (wind !== undefined) one.textContent = wind;
    return { element: one, bearing: (i * 2 * Math.PI) / TICKS };
  });
  stands(make('span', 'middle', band)).style.left = '50%';
  const list = make('ul', 'list', element);
  if (options.label !== undefined) list.setAttribute('aria-label', options.label);
  // Out of sight and still read out.
  Object.assign(list.style, { position: 'absolute', width: '1px', height: '1px', overflow: 'hidden', clipPath: 'inset(50%)', margin: '0', padding: '0' });
  root.append(element);

  const marks: { readonly element: HTMLElement; readonly name: HTMLElement; readonly line: HTMLElement; kind: string }[] = [];
  const set = (part: HTMLElement, text: string): void => {
    if (part.textContent !== text) part.textContent = text;
  };
  const place = (part: HTMLElement, at: number | null): void => {
    if (part.hidden !== (at === null)) part.hidden = at === null;
    if (at !== null) part.style.left = `${(at * 100).toFixed(2)}%`;
  };
  return {
    element,
    show(facts) {
      element.hidden = facts === null;
      if (!facts) return;
      for (const tick of ticks) place(tick.element, onBand(tick.bearing, facts.yaw));
      while (marks.length > facts.marks.length) {
        const gone = marks.pop()!;
        gone.element.remove();
        gone.line.remove();
      }
      facts.marks.forEach((mark, i) => {
        let one = marks[i];
        if (!one) {
          const whole = stands(make('span', 'mark', band));
          make('span', 'pip', whole);
          one = { element: whole, name: make('span', 'name', whole), line: make('li', 'line', list), kind: '' };
          marks.push(one);
        }
        if (one.kind !== mark.kind) {
          one.kind = mark.kind;
          one.element.className = `mark ${mark.kind}`;
        }
        set(one.name, mark.named ? mark.name : '');
        set(one.line, mark.says);
        place(one.element, mark.ahead ? onBand(mark.bearing, facts.yaw) : null);
      });
    },
    dispose() {
      element.remove();
    },
  };
}
