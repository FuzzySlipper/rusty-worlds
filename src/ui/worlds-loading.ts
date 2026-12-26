/** What `RustyWorlds.Presentation.LoadingPage` publishes, or null while nothing is loading. */
export interface LoadingFacts {
  readonly title: string;
  /** What is being done now. */
  readonly says: string;
  /** How much of it is done, from 0 to 1, or null while nobody can tell. */
  readonly share: number | null;
}

export interface MountedLoading {
  readonly element: HTMLElement;
  show(facts: LoadingFacts | null): void;
  dispose(): void;
}

/**
 * The screen between two scenes. It covers the whole page, and no click on it reaches what lies beneath, which may be the old scene, the
 * new one half made, or a menu. The keys are the game's to keep back. There is nothing on it to press, so it takes no focus either, and
 * whoever has the page read to them hears what is being done.
 *
 * The game styles these classes: `worlds-loading`, `panel`, `title`, `says`, `bar` with `moving` while nobody can tell how far it is, and
 * `done`, which is as wide as what is done of it. The background has to hide everything behind it.
 */
export function mountLoading(root: HTMLElement): MountedLoading {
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
      if (!facts) return;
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
      for (const kind of kept) element.removeEventListener(kind, keep);
      element.remove();
    },
  };
}
