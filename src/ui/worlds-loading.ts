/** What `RustyWorlds.Presentation.LoadingPage` publishes, or null while nothing is loading. */
export interface LoadingFacts {
  readonly title: string;
  /** What is being done now. */
  readonly says: string;
  /** How much of it is done, from 0 to 1, or null while nobody can tell. */
  readonly share: number | null;
  /** Why it doesn't get on and what helps, or null. Then the player can go on without it. */
  readonly trouble: string | null;
  /** What the player calls the key that goes on, or ''. */
  readonly key: string;
}

/** The request as the game's project declares it. */
export const LOADING_INTENT = 'worlds.loading';
export const LOADING_CONTRACT = 'worlds.loading.v1';

export interface LoadingOptions {
  /** Passes on that the player goes on without what doesn't come. */
  readonly ask: (request: { readonly act: 'go-on' }) => void;
  /** Whether there is something to press now, for which the pointer has to be free. */
  readonly opened: (open: boolean) => void;
  /** Whether the screen is there, until the last picture has come. What rests on the page, such as the text log, makes room as long. */
  readonly covers?: (there: boolean) => void;
  /** What stands on the button. */
  readonly goOn?: string;
  /** What the player reads when the last picture doesn't come for so many seconds, though the game says that it is drawn. */
  readonly words?: (seconds: number) => string;
}

export interface MountedLoading {
  readonly element: HTMLElement;
  /**
   * What is loading now. The facts reach the page some pictures sooner than the picture they belong to. So with null the screen stays until `shown`
   * resolves, unless something else begins to load meanwhile: `() => context.projection.shown(envelope)`. Without `shown` it goes at once.
   */
  show(facts: LoadingFacts | null, shown?: () => Promise<void>): void;
  dispose(): void;
}

/** For how many seconds the last picture may keep the player waiting before there is a button to go on without it. */
const PATIENCE = 30;

/**
 * The screen between two scenes. It covers the whole page, and no click on it reaches what lies beneath, which may be the old scene, the
 * new one half made, or a menu. The keys, and the clicks of a pointer that the game holds, are the game's to keep back while it loads.
 * While only the last picture is waited for this does it, because the game goes on by then. Whoever has the page read to them hears what is
 * being done. Only when it doesn't get on is there a button to press. That takes no focus, for the game's own key does the same.
 *
 * The game styles these classes: `worlds-loading`, `panel`, `title`, `says`, `bar` with `moving` while nobody can tell how far it is, and
 * `done`, which is as wide as what is done of it, and `trouble` with `go-on`, its button. The background has to hide everything behind it.
 */
export function mountLoading(root: HTMLElement, options: LoadingOptions): MountedLoading {
  const document = root.ownerDocument;
  const make = (kind: string, className: string, parent: HTMLElement): HTMLElement => {
    const element = document.createElement(kind);
    element.className = className;
    parent.append(element);
    return element;
  };
  const element = make('div', 'worlds-loading', root);
  element.style.cssText = 'position:absolute;inset:0;pointer-events:auto;user-select:none';
  element.hidden = true;
  const panel = make('div', 'panel', element);
  const title = make('h2', 'title', panel);
  const bar = make('div', 'bar', panel);
  bar.setAttribute('role', 'progressbar');
  bar.setAttribute('aria-valuemin', '0');
  bar.setAttribute('aria-valuemax', '100');
  const done = make('div', 'done', bar);
  const says = make('p', 'says', panel);
  says.setAttribute('role', 'status');
  const trouble = make('p', 'trouble', panel);
  const goOn = make('div', 'go-on', panel);
  goOn.setAttribute('role', 'button');
  goOn.hidden = trouble.hidden = true;
  // Counts up with every answer to `show`, so that a picture which comes too late takes nothing away.
  let turn = 0, awaited = false;
  let timer: ReturnType<typeof setInterval> | undefined;
  const goesOn = (): void => {
    if (awaited) goes();
    else options.ask({ act: 'go-on' });
  };
  goOn.addEventListener('click', goesOn);
  const isThere = (there: boolean): void => {
    if (element.hidden !== there) return;
    element.hidden = !there;
    options.covers?.(there);
  };
  let stands = false;
  // What is done to the screen is done by nobody else.
  const kept = ['pointerdown', 'pointerup', 'click', 'dblclick', 'contextmenu', 'wheel'];
  const keep = (event: Event): void => {
    event.stopPropagation();
    event.preventDefault();
  };
  for (const kind of kept) element.addEventListener(kind, keep, { passive: false });
  // A pointer that the game holds presses on the game's own picture, wherever the screen lies, and a key goes to the page. So both are met
  // before anything else hears of them. Letting go is never kept back: the game may know of the press. What lies over the screen gets its own.
  const pressed = ['keydown', 'pointerdown', 'click', 'dblclick', 'wheel'];
  const onPressed = (event: Event): void => {
    const target = event.target as Element | null;
    if (!awaited || target?.closest?.('[data-rusty-ui-interactive]') != null || target !== null && element.contains(target) && event.type !== 'keydown') return;
    // What the browser itself does with it stays, such as reloading the page with a key.
    event.stopPropagation();
  };
  for (const kind of pressed) document.addEventListener(kind, onPressed, { capture: true, passive: true });

  function isStuck(words: string | null): void {
    if (stands !== (words !== null)) {
      stands = words !== null;
      goOn.hidden = trouble.hidden = !stands;
      options.opened(stands);
      // It is read aloud when it appears. The time in it counts on, and nobody wants to hear every second.
      trouble.setAttribute('aria-live', 'assertive');
      trouble.textContent = words ?? '';
    } else if (words !== null && trouble.textContent !== words) {
      trouble.setAttribute('aria-live', 'off');
      trouble.textContent = words;
    }
  }

  function named(key: string): void {
    const label = `${options.goOn ?? 'Go on all the same'}${key === '' ? '' : ` (${key})`}`;
    if (goOn.textContent !== label) goOn.textContent = label;
  }

  function goes(): void {
    turn++;
    awaited = false;
    clearInterval(timer);
    isStuck(null);
    isThere(false);
  }

  /** The game is there, and its picture is on the way. */
  function staysUntil(shown: () => Promise<void>): void {
    awaited = true;
    isStuck(null);
    // The game's key does nothing here any more.
    named('');
    const mine = ++turn;
    let seconds = 0;
    timer = setInterval(() => {
      if (++seconds >= PATIENCE) isStuck((options.words ?? ((so) => `The picture has been standing still for ${so} seconds. It can come back after some minutes. If it doesn't, start the game again.`))(seconds));
    }, 1000);
    const here = (): void => { if (mine === turn) goes(); };
    // One that can't say so is no reason to keep anybody waiting.
    shown().then(here, here);
  }

  return {
    element,
    show(facts, shown) {
      if (facts === null) {
        if (element.hidden || awaited && shown !== undefined) return;
        if (shown === undefined) goes();
        else staysUntil(shown);
        return;
      }
      if (awaited) goes();
      isThere(true);
      isStuck(facts.trouble);
      named(facts.key);
      if (title.textContent !== facts.title) title.textContent = facts.title;
      if (says.textContent !== facts.says) says.textContent = facts.says;
      bar.setAttribute('aria-label', facts.title);
      bar.classList.toggle('moving', facts.share === null);
      if (facts.share === null) {
        bar.removeAttribute('aria-valuenow');
        done.style.width = '';
        return;
      }
      const percent = Math.round(Math.min(1, Math.max(0, facts.share)) * 100);
      bar.setAttribute('aria-valuenow', `${percent}`);
      done.style.width = `${percent}%`;
    },
    dispose() {
      goes();
      for (const kind of pressed) document.removeEventListener(kind, onPressed, { capture: true });
      goOn.removeEventListener('click', goesOn);
      for (const kind of kept) element.removeEventListener(kind, keep);
      element.remove();
    },
  };
}
