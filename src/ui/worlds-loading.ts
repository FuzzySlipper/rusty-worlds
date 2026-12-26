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
  /** What stands on the button. */
  readonly goOn?: string;
}

export interface MountedLoading {
  readonly element: HTMLElement;
  show(facts: LoadingFacts | null): void;
  dispose(): void;
}

/**
 * The screen between two scenes. It covers the whole page, and no click on it reaches what lies beneath, which may be the old scene, the
 * new one half made, or a menu. The keys are the game's to keep back. Whoever has the page read to them hears what is being done.
 * Only when it doesn't get on is there a button to press. That takes no focus, for the game's own key does the same.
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
  const goesOn = (): void => options.ask({ act: 'go-on' });
  goOn.addEventListener('click', goesOn);
  let stands = false;
  // What is done to the screen is done by nobody else.
  const kept = ['pointerdown', 'pointerup', 'click', 'dblclick', 'contextmenu', 'wheel'];
  const keep = (event: Event): void => {
    event.stopPropagation();
    event.preventDefault();
  };
  for (const kind of kept) element.addEventListener(kind, keep, { passive: false });

  return {
    element,
    show(facts) {
      element.hidden = facts === null;
      const words = facts?.trouble ?? null;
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
      if (!facts) return;
      const label = `${options.goOn ?? 'Go on all the same'}${facts.key === '' ? '' : ` (${facts.key})`}`;
      if (goOn.textContent !== label) goOn.textContent = label;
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
      if (stands) options.opened(false);
      goOn.removeEventListener('click', goesOn);
      for (const kind of kept) element.removeEventListener(kind, keep);
      element.remove();
    },
  };
}
