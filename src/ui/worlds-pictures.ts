/** Where a picture is shown. It stays the same element whatever it shows. */
export interface ShownPicture {
  readonly element: HTMLElement;
  /** Shows the picture at an address that the game has sent, or none with ''. */
  show(address: string): void;
}

/** What has become of each address: what an element can show, null for one that is no picture, or whoever waits for it. */
type Kept = { shows: string | null } | { waits: (() => void)[] };

const kept = new WeakMap<Document, Map<string, Kept>>();

/** Fetches a picture once for the whole page. The Engine has nothing kept by the browser, and the same thing lies in several places. */
function keep(document: Document, address: string): Kept {
  let all = kept.get(document);
  if (!all) kept.set(document, (all = new Map()));
  const known = all.get(address);
  if (known) return known;
  const waits: (() => void)[] = [];
  const now: Kept = { waits };
  all.set(address, now);
  const done = (shows: string | null): void => {
    all.set(address, { shows });
    for (const one of waits) one();
  };
  const load = async (): Promise<void> => {
    const answer = await fetch(address);
    if (!answer.ok) throw new Error(`${answer.status}`);
    const shows = URL.createObjectURL(await answer.blob());
    // Tried where nobody sees it, so that no place ever shows a broken one.
    const tried = document.createElement('img');
    tried.addEventListener('load', () => done(shows));
    tried.addEventListener('error', () => {
      URL.revokeObjectURL(shows);
      fail('it is no picture');
    });
    tried.src = shows;
  };
  const fail = (why: string): void => {
    console.warn(`Worlds can't show ${address}: ${why}. The name stands there without it.`);
    done(null);
  };
  load().catch((error: unknown) => fail(error instanceof Error ? error.message : String(error)));
  return now;
}

/**
 * Makes an element for the picture of what `on` stands for. While there is one to be shown `on` has the class `pictured`, from the first
 * moment on, so that a game's styles can keep the room for it and nothing moves when it comes. Once it is there `on` has `drawn` too. One
 * that is missing never gets that far, and then the name is all there is.
 */
export function makePicture(on: HTMLElement): ShownPicture {
  const document = on.ownerDocument;
  const element = document.createElement('img');
  element.className = 'picture';
  // The name stands beside it.
  element.alt = '';
  element.draggable = false;
  element.hidden = true;
  Object.assign(element.style, { visibility: 'hidden', pointerEvents: 'none' });
  on.append(element);
  let now = '';
  const draw = (address: string): void => {
    if (address !== now) return;
    const has = address === '' ? { shows: null } : keep(document, address);
    if ('waits' in has) has.waits.push(() => draw(address));
    const shows = 'shows' in has ? has.shows : null;
    if (shows !== null) element.src = shows;
    else element.removeAttribute('src');
    element.style.visibility = shows === null ? 'hidden' : 'visible';
    on.classList.toggle('drawn', shows !== null);
  };
  return {
    element,
    show(address) {
      if (address === now) return;
      now = address;
      element.hidden = address === '';
      on.classList.toggle('pictured', address !== '');
      draw(address);
    },
  };
}
