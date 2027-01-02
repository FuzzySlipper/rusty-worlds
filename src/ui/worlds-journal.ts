import { mountScrollbar } from './scrollbar.js';

/**
 * The journal the player has open: what they have read and written, a text page by page, and a note as they write it.
 * Also supports an optional structured Quest Journal view (`quests` tab) with Active/Completed/Failed filters,
 * live search, sort, pinned/tracked objective indicator, objective checklist, and chronicle entries.
 * `RustyWorlds.Presentation.JournalPage` publishes what this shows and does what is asked for here.
 */

export type QuestStatus = 'active' | 'completed' | 'failed';

export interface JournalQuestObjective {
  readonly text: string;
  readonly status: 'active' | 'completed' | 'failed' | 'optional';
}

export interface JournalQuestFacts {
  readonly id: string;
  readonly title: string;
  readonly status: QuestStatus;
  readonly location?: string;
  readonly giver?: string;
  readonly deadline?: string;
  readonly reward?: string;
  readonly summary: string;
  readonly objectives: readonly JournalQuestObjective[];
  readonly chronicle: readonly { readonly date?: string; readonly text: string }[];
}

export interface JournalLineFacts {
  readonly id: string;
  readonly name: string;
  /** The heading it stands under. */
  readonly under: string;
}

export interface JournalTextFacts {
  readonly id: string;
  /** Goes up with every other text, and when this one changes. */
  readonly revision: number;
  readonly title: string;
  /** Who wrote it, or ''. */
  readonly by: string;
  /** Null once the page has them. */
  readonly words: string | null;
  /** The letter at which they are. */
  readonly spot: number;
  /** Whether the game knows where the pages begin here. */
  readonly drawn: boolean;
  /** Whether it is a note of theirs, in which they can write. */
  readonly own: boolean;
}

export interface JournalWritingFacts {
  readonly words: string;
  /** How many letters fit into a note. */
  readonly most: number;
  /** Whether they have a keyboard before them. */
  readonly types: boolean;
  readonly isNew: boolean;
  /** The letters to choose from, and the one they are on. The row after the last is what lies beneath them. */
  readonly rows: readonly string[];
  readonly row: number;
  readonly column: number;
  readonly large: boolean;
}

export interface JournalFacts {
  /** The last thing this page asked for that the game has done. */
  readonly asked: number;
  /** The list, or null while they read or write. */
  readonly lines: readonly JournalLineFacts[] | null;
  readonly chosen: string | null;
  /** What the chosen line is: 'text', 'note', 'mark' or ''. */
  readonly kind: string;
  /** Whether they are asked if it shall go. */
  readonly asks: boolean;
  /** Whether going back leads to the list, and not out of the journal. */
  readonly back: boolean;
  readonly text: JournalTextFacts | null;
  readonly writing: JournalWritingFacts | null;
  readonly said: string;
  readonly keys: string;
  /** Optional structured quests shown under a `Quests` tab alongside chronicle/books/notes. */
  readonly quests?: readonly JournalQuestFacts[];
  /** Currently tracked/pinned quest ID (reflected on HUD/compass). */
  readonly trackedQuestId?: string | null;
}

export interface JournalRequest {
  readonly act: 'choose' | 'open' | 'turn' | 'new' | 'change' | 'shift' | 'remove' | 'type' | 'letter' | 'keep' | 'back' | 'close' | 'have' | 'want' | 'breaks';
  readonly number?: number;
  readonly id?: string;
  readonly steps?: number;
  readonly words?: string;
  readonly row?: number;
  readonly column?: number;
  readonly revision?: number;
  readonly where?: readonly number[];
}

export interface JournalOptions {
  /** Asks the game: `(data) => context.intents.claim(JOURNAL_INTENT, { kind: 'product-payload', contract: JOURNAL_CONTRACT, data })`. */
  readonly ask: (request: JournalRequest) => void;
  /** Told when it opens and when it closes, for the pointer and the keys, as with the pack. */
  readonly opened?: (open: boolean) => void;
  /** Told when the player begins to type a note and when they are done, since the keyboard belongs to the page meanwhile. */
  readonly types?: (typing: boolean) => void;
  /** Optional callback when the player pins/unpins a tracked quest from the Quest Journal tab. */
  readonly onPinQuest?: (questId: string | null) => void;
  /** Optional callback when the player selects a quest in the Quest Journal tab. */
  readonly onSelectQuest?: (questId: string) => void;
  readonly labels?: Partial<JournalLabels>;
}

export interface JournalLabels {
  readonly title: string;
  readonly nothing: string;
  /** What stands on the sheet until the words have come. */
  readonly waits: string;
  /** Before whoever wrote it. */
  readonly by: string;
  readonly page: (page: number, pages: number) => string;
  readonly before: string;
  readonly next: string;
  readonly read: string;
  readonly fresh: string;
  readonly change: string;
  readonly up: string;
  readonly down: string;
  readonly remove: string;
  readonly sure: string;
  readonly back: string;
  readonly close: string;
  readonly keep: string;
  readonly cancel: string;
  /** What lies beneath the letters, in the order in which `RustyWorlds.Reading.LetterPad` has it. */
  readonly below: readonly string[];
}

export interface MountedJournal {
  readonly element: HTMLElement;
  show(facts: JournalFacts | null): void;
  /** Takes one step back (writing, reading from list, then closes). False when closed. */
  back(): boolean;
  dispose(): void;
}

export const JOURNAL_INTENT = 'worlds.journal';
export const JOURNAL_CONTRACT = 'worlds.journal.v1';

/** What begins a new page wherever the last one ends, as `RustyWorlds.Reading.Pages` has it. */
const BREAK = '\f';
/** How much of a wheel's turn is a page, in pixels. A notch is more than that and is one page. */
const NOTCH = 50;

/** What stands on a page, without what is only between two of them. */
export const onPage = (text: string, starts: readonly number[], page: number): string => text.slice(starts[page], starts[page + 1] ?? text.length).replace(/^[\f\n ]+|[\f\n ]+$/g, '');

/** On which page a letter is, from 0 on. */
export function pageAt(starts: readonly number[], spot: number): number {
  let page = 0;
  while (page + 1 < starts.length && starts[page + 1]! <= spot) page++;
  return page;
}

/**
 * Where the pages of a text begin, when `fits` says whether so many words have room on one. A page ends after a word, and only a word that is
 * longer than a page is cut.
 */
export function pagesOf(text: string, fits: (words: string) => boolean): number[] {
  const starts = [0];
  // About as many letters as the last page had, so that a long book is tried out only a few times for each.
  let guess = 1000;
  for (let from = 0; ; ) {
    const forced = text.indexOf(BREAK, from);
    const end = forced < 0 ? text.length : forced;
    const room = (letters: number): boolean => fits(text.slice(from, from + letters).trim());
    let least = 0;
    let most = Math.min(guess, end - from);
    while (most > least && room(most)) {
      least = most;
      most = Math.min(most * 2, end - from);
    }
    if (least === end - from) {
      if (forced < 0) return starts;
      from = forced + 1;
    } else {
      while (most - least > 1) {
        const middle = (least + most) >> 1;
        if (room(middle)) least = middle;
        else most = middle;
      }
      guess = Math.max(least, 1);
      let cut = from + guess;
      if (!/\s/.test(text[cut]!)) {
        let word = cut;
        while (word > from && !/\s/.test(text[word - 1]!)) word--;
        if (word > from) cut = word;
        // One word without an end. Two halves of one letter stay together.
        else if (/[\uDC00-\uDFFF]/.test(text[cut]!)) cut += cut - from > 1 ? -1 : 1;
      }
      // The next page begins with a letter, and there is none for nothing.
      while (cut < text.length && text[cut] !== BREAK && /\s/.test(text[cut]!)) cut++;
      if (cut >= text.length) return starts;
      from = cut === forced ? forced + 1 : cut;
    }
    starts.push(from);
  }
}

/**
 * Draws the journal that the player has open and passes on what they do there. A click on a line chooses it, and another opens it. A text is
 * broken into pages by what fits into the sheet, anew when that or its letters become larger or smaller, and they stay at their spot in it.
 *
 * It has no look of its own beyond where things stand. The game styles these classes: `worlds-journal`, `panel`, `head`, `title`, `list` with
 * `under` and `line`, and `chosen`, `reading` with `by`, `sheet` and `pages`, `writing` with `text`, `letters`, `row` and `letter`, `said`, `acts`,
 * `keys`, and every `button`. The sheet must have a height that doesn't depend on what stands in it.
 *
 * No element takes the focus but the one in which a note is typed, and only when the game says that they have a keyboard before them.
 */
export function mountJournal(root: HTMLElement, options: JournalOptions): MountedJournal {
  const document = root.ownerDocument;
  const view = document.defaultView;
  const labels: JournalLabels = {
    title: 'Your journal', nothing: 'There is nothing in it yet.', waits: 'It is coming', by: 'by ', page: (page, pages) => `${page} of ${pages}`, before: 'Page before', next: 'Next page', read: 'Read it', fresh: 'A new note',
    change: 'Write in it', up: 'Up', down: 'Down', remove: 'Take it out', sure: 'Yes, take it out', back: 'Back', close: 'Close', keep: 'Keep it', cancel: 'Never mind', below: ['Space', 'New line', 'Large', 'Take back'],
    ...options.labels,
  };
  const make = (kind: string, className: string, parent?: HTMLElement): HTMLElement => {
    const element = document.createElement(kind);
    element.className = className;
    parent?.append(element);
    return element;
  };
  const button = (className: string, parent: HTMLElement, label: string, act: () => void): HTMLElement => {
    const made = make('div', `button ${className}`, parent);
    made.setAttribute('role', 'button');
    made.textContent = label;
    made.addEventListener('click', act);
    return made;
  };

  let facts: JournalFacts | null = null;
  let sent = 0;
  const ask = (act: JournalRequest['act'], more: Partial<JournalRequest> = {}): void => {
    if (facts) options.ask({ act, number: ++sent, ...more });
  };

  const element = make('div', 'worlds-journal');
  element.setAttribute('role', 'dialog');
  element.setAttribute('data-rusty-ui-interactive', '');
  element.hidden = true;
  Object.assign(element.style, { position: 'fixed', inset: '0', pointerEvents: 'auto', userSelect: 'none' });
  const panel = make('div', 'panel', element);
  const head = make('div', 'head', panel);
  const title = make('h2', 'title', head);
  const back = button('back', head, labels.back, () => ask('back'));
  button('close', head, labels.close, () => ask('close'));

  const divider = make('div', 'worlds-ornament-divider', panel);
  divider.setAttribute('aria-hidden', 'true');

  // Optional Quest Journal tabs & pane (only shown when facts.quests is supplied).
  const modeTabs = make('div', 'mode-tabs', panel);
  modeTabs.setAttribute('role', 'tablist');
  modeTabs.hidden = true;
  let activeMode: 'quests' | 'archive' = 'archive';
  let questFilter: 'all' | QuestStatus = 'active';
  let questSearch = '';
  let questSort: 'tracked' | 'title' | 'recent' = 'tracked';
  let selectedQuestId: string | null = null;
  let hasAutoSwitchedQuests = false;
  const questTabBtn = button('mode-tab', modeTabs, 'Quests', () => {
    activeMode = 'quests';
    if (facts) renderQuestPane(facts);
    syncModeVisibility();
  });
  questTabBtn.setAttribute('role', 'tab');
  const archiveTabBtn = button('mode-tab', modeTabs, 'Books & Notes', () => {
    activeMode = 'archive';
    syncModeVisibility();
  });
  archiveTabBtn.setAttribute('role', 'tab');

  const questPane = make('div', 'quests', panel);
  questPane.hidden = true;
  const questToolbar = make('div', 'quest-toolbar', questPane);
  const questFilters = make('div', 'quest-filters', questToolbar);
  const questFilterBtns = (['active', 'completed', 'failed', 'all'] as const).map((status) => {
    const label = status === 'all' ? 'All' : `${status[0]!.toUpperCase()}${status.slice(1)}`;
    const btn = button(`filter ${status}`, questFilters, label, () => {
      questFilter = status;
      if (facts) renderQuestPane(facts);
    });
    return { status, btn };
  });
  const searchInput = make('input', 'quest-search', questToolbar) as HTMLInputElement;
  searchInput.type = 'text';
  searchInput.placeholder = 'Search quests…';
  searchInput.setAttribute('aria-label', 'Search quests');
  searchInput.addEventListener('input', () => {
    questSearch = searchInput.value;
    if (facts) renderQuestPane(facts);
  });
  searchInput.addEventListener('focus', () => type(true));
  searchInput.addEventListener('blur', () => {
    if (!facts?.writing?.types) type(false);
  });
  searchInput.addEventListener('keydown', (e) => {
    e.stopPropagation();
    if (e.key === 'Escape') {
      e.preventDefault();
      searchInput.blur();
    }
  });
  const sortBtn = button('quest-sort', questToolbar, 'Sort: Tracked', () => {
    questSort = questSort === 'tracked' ? 'title' : questSort === 'title' ? 'recent' : 'tracked';
    sortBtn.textContent = questSort === 'tracked' ? 'Sort: Tracked' : questSort === 'title' ? 'Sort: A–Z' : 'Sort: Recent';
    if (facts) renderQuestPane(facts);
  });
  const questSplit = make('div', 'quest-split', questPane);
  const questList = make('div', 'quest-list', questSplit);
  questList.setAttribute('role', 'listbox');
  const questDetail = make('div', 'quest-detail', questSplit);

  const list = make('div', 'list', panel);
  list.setAttribute('role', 'listbox');
  const nothing = make('p', 'nothing', panel);
  nothing.textContent = labels.nothing;

  const reading = make('div', 'reading', panel);
  const by = make('p', 'by', reading);
  const sheet = make('div', 'sheet', reading);
  Object.assign(sheet.style, { overflow: 'hidden', whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' });
  const pages = make('div', 'pages', reading);
  const before = button('before', pages, labels.before, () => ask('turn', { steps: -1 }));
  const at = make('span', 'at', pages);
  const next = button('next', pages, labels.next, () => ask('turn', { steps: 1 }));

  const writing = make('div', 'writing', panel);
  const text = make('textarea', 'text', writing) as HTMLTextAreaElement;
  text.setAttribute('aria-label', labels.fresh);
  const letters = make('div', 'letters', writing);
  const ends = make('div', 'acts', writing);
  button('keep', ends, labels.keep, () => ask('keep'));
  button('cancel', ends, labels.cancel, () => ask('back'));

  const foot = make('div', 'foot', panel);
  const said = make('p', 'said', foot);
  said.setAttribute('role', 'status');
  const acts = make('div', 'acts', foot);
  const read = button('read', acts, labels.read, () => ask('open'));
  const fresh = button('fresh', acts, labels.fresh, () => ask('new'));
  const change = button('change', acts, labels.change, () => ask('change'));
  const up = button('up', acts, labels.up, () => ask('shift', { steps: -1 }));
  const down = button('down', acts, labels.down, () => ask('shift', { steps: 1 }));
  const remove = button('remove', acts, labels.remove, () => ask('remove'));
  const keys = make('p', 'keys', foot);
  root.append(element);

  const listScrollbar = mountScrollbar(list);
  const questListScrollbar = mountScrollbar(questList);
  const questDetailScrollbar = mountScrollbar(questDetail);

  const lines = new Map<string, HTMLElement>();
  let order = '';
  let shownLine: string | null = null;
  let words = '';
  let has: number | null = null;
  let told = '';
  let starts: readonly number[] = [0];
  let broken = '';
  let wasDrawn = false;
  let typing = false;
  let typed = 0;
  let turned = 0;
  let pad = '';
  const padded: HTMLElement[][] = [];

  const set = (part: HTMLElement, what: string): void => {
    if (part.textContent !== what) part.textContent = what;
  };

  /** Breaks the text anew when it is another, or when there is more or less room for it. */
  const lay = (its: JournalTextFacts): void => {
    const size = view?.getComputedStyle?.(sheet);
    const now = `${its.revision} ${sheet.clientWidth} ${sheet.clientHeight} ${size?.fontSize} ${size?.fontFamily} ${size?.lineHeight}`;
    if (sheet.clientHeight > 0 && broken !== now) {
      starts = pagesOf(words, (some) => {
        sheet.textContent = some;
        return sheet.scrollHeight <= sheet.clientHeight;
      });
      broken = now;
      wasDrawn = false;
      options.ask({ act: 'breaks', revision: its.revision, where: starts });
    } else if (sheet.clientHeight > 0 && wasDrawn && !its.drawn) options.ask({ act: 'breaks', revision: its.revision, where: starts });
    wasDrawn = its.drawn;
    const page = pageAt(starts, its.spot);
    set(sheet, onPage(words, starts, page));
    // It keeps its room, or the sheet would become larger without it and have other pages.
    pages.style.visibility = starts.length < 2 ? 'hidden' : '';
    set(at, labels.page(page + 1, starts.length));
    before.classList.toggle('cannot', page === 0);
    next.classList.toggle('cannot', page === starts.length - 1);
  };
  const again = (): void => {
    if (facts?.text && has === facts.text.revision) lay(facts.text);
  };
  view?.addEventListener('resize', again);

  const turn = (event: WheelEvent): void => {
    if (!facts?.text) return;
    turned = Math.sign(turned) === Math.sign(event.deltaY) ? turned + event.deltaY : event.deltaY;
    if (Math.abs(turned) < NOTCH) return;
    ask('turn', { steps: Math.sign(turned) });
    turned = 0;
  };
  sheet.addEventListener('wheel', turn as (event: Event) => void);

  text.addEventListener('input', () => {
    ask('type', { words: text.value });
    typed = sent;
  });
  // What they type is no key of the game, nor of anything else on the page.
  const onKey = (event: KeyboardEvent): void => {
    event.stopPropagation();
    if (event.isComposing || event.type !== 'keydown' || event.defaultPrevented) return;
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) ask('keep');
    else if (event.key === 'Escape') {
      if (!event.repeat) ask('back');
    } else return;
    event.preventDefault();
  };
  for (const name of ['keydown', 'keyup', 'keypress'] as const) text.addEventListener(name, onKey);
  // A click on a letter or a button leaves the cursor in the note.
  element.addEventListener('mousedown', (event) => {
    if (typing && event.target !== text) event.preventDefault();
  });

  const type = (on: boolean): void => {
    if (typing === on) return;
    typing = on;
    options.types?.(on);
    if (on) text.focus();
    else text.blur();
  };

  const drawLines = (now: readonly JournalLineFacts[]): void => {
    const wanted = JSON.stringify(now.map((one) => [one.id, one.under]));
    if (wanted !== order) {
      order = wanted;
      const gone = new Set(lines.keys());
      const all: HTMLElement[] = [];
      let under = '';
      for (const one of now) {
        if (one.under !== under || all.length === 0) {
          under = one.under;
          const heading = make('h3', 'under');
          heading.textContent = under;
          all.push(heading);
        }
        gone.delete(one.id);
        let its = lines.get(one.id);
        if (!its) {
          its = make('div', 'line');
          its.setAttribute('role', 'option');
          its.addEventListener('click', () => (facts?.chosen === one.id ? ask('open') : ask('choose', { id: one.id })));
          lines.set(one.id, its);
        }
        all.push(its);
      }
      for (const id of gone) lines.delete(id);
      list.replaceChildren(...all);
    }
    for (const one of now) set(lines.get(one.id)!, one.name);
  };

  const drawLetters = (now: JournalWritingFacts): void => {
    const wanted = JSON.stringify([now.rows, now.large]);
    if (wanted !== pad) {
      const rows = [...now.rows.map((row) => [...row].map((letter) => (now.large ? letter.toUpperCase() : letter))), labels.below];
      // Only what is written on them changes with large letters, and the one under the pointer stays the same.
      if (padded.length !== rows.length || rows.some((row, i) => padded[i]!.length !== row.length)) {
        padded.length = 0;
        letters.replaceChildren(
          ...rows.map((row, r) => {
            const line = make('div', 'row');
            padded.push(row.map((_, column) => button('letter', line, '', () => ask('letter', { row: r, column }))));
            return line;
          }),
        );
      }
      rows.forEach((row, r) => row.forEach((letter, column) => set(padded[r]![column]!, letter)));
      pad = wanted;
    }
    padded.forEach((row, r) => row.forEach((one, column) => {
      // With a keyboard nobody is on any of them.
      one.classList.toggle('chosen', !now.types && r === now.row && column === now.column);
      one.classList.toggle('on', now.large && r === padded.length - 1 && column === 2);
    }));
  };

  const syncModeVisibility = (): void => {
    const hasQuests = facts?.quests !== undefined && facts.quests.length > 0 && facts.text === null && facts.writing === null;
    modeTabs.hidden = !hasQuests;
    questTabBtn.classList.toggle('on', activeMode === 'quests');
    questTabBtn.setAttribute('aria-selected', String(activeMode === 'quests'));
    archiveTabBtn.classList.toggle('on', activeMode === 'archive');
    archiveTabBtn.setAttribute('aria-selected', String(activeMode === 'archive'));
    const showQuests = hasQuests && activeMode === 'quests';
    questPane.hidden = !showQuests;
    if (showQuests) {
      list.hidden = true;
      nothing.hidden = true;
      acts.hidden = true;
      questListScrollbar.update();
      questDetailScrollbar.update();
    } else if (facts) {
      list.hidden = !facts.lines?.length;
      nothing.hidden = facts.lines?.length !== 0;
      acts.hidden = facts.writing !== null;
    }
  };

  const renderQuestPane = (now: JournalFacts): void => {
    const all = now.quests ?? [];
    for (const { status, btn } of questFilterBtns) {
      const count = status === 'all' ? all.length : all.filter((q) => q.status === status).length;
      const base = status === 'all' ? 'All' : `${status[0]!.toUpperCase()}${status.slice(1)}`;
      set(btn, `${base} (${count})`);
      btn.classList.toggle('on', questFilter === status);
      btn.setAttribute('aria-pressed', String(questFilter === status));
    }
    const query = questSearch.trim().toLowerCase();
    const filtered = all
      .filter((q) => questFilter === 'all' || q.status === questFilter)
      .filter((q) => {
        if (query === '') return true;
        return q.title.toLowerCase().includes(query)
          || q.summary.toLowerCase().includes(query)
          || (q.location?.toLowerCase().includes(query) ?? false)
          || (q.giver?.toLowerCase().includes(query) ?? false);
      });
    const sorted = [...filtered].sort((a, b) => {
      if (questSort === 'tracked') {
        const at = a.id === now.trackedQuestId ? 0 : 1;
        const bt = b.id === now.trackedQuestId ? 0 : 1;
        if (at !== bt) return at - bt;
      }
      if (questSort === 'title') return a.title.localeCompare(b.title);
      return 0;
    });
    if (!sorted.some((q) => q.id === selectedQuestId)) {
      selectedQuestId = sorted[0]?.id ?? null;
    }
    const listNodes = sorted.map((q) => {
      const row = make('div', `quest-item status-${q.status}`);
      row.setAttribute('role', 'option');
      row.setAttribute('aria-selected', String(q.id === selectedQuestId));
      row.classList.toggle('chosen', q.id === selectedQuestId);
      row.classList.toggle('tracked', q.id === now.trackedQuestId);
      const badge = q.status === 'active' ? '◆ ' : q.status === 'completed' ? '✓ ' : '✗ ';
      const pin = q.id === now.trackedQuestId ? '★ ' : '';
      const heading = make('div', 'quest-item-title', row);
      heading.textContent = `${pin}${badge}${q.title}`;
      const sub = make('div', 'quest-item-meta', row);
      sub.textContent = [q.location, q.giver, q.deadline].filter(Boolean).join(' · ') || q.status;
      row.addEventListener('click', () => {
        selectedQuestId = q.id;
        options.onSelectQuest?.(q.id);
        if (facts) renderQuestPane(facts);
      });
      return row;
    });
    if (listNodes.length === 0) {
      const empty = make('p', 'nothing');
      empty.textContent = query ? 'No quests match your search.' : 'No quests in this category.';
      questList.replaceChildren(empty);
    } else {
      questList.replaceChildren(...listNodes);
    }
    if (questListScrollbar.track.parentElement !== questList) questList.append(questListScrollbar.track);
    questListScrollbar.update();

    const active = sorted.find((q) => q.id === selectedQuestId) ?? null;
    if (!active) {
      questDetail.replaceChildren();
      return;
    }
    const detailHead = make('div', 'quest-detail-head');
    const detailTitle = make('h3', 'quest-detail-title', detailHead);
    detailTitle.textContent = active.title;
    const isTracked = active.id === now.trackedQuestId;
    if (active.status === 'active' && options.onPinQuest) {
      const pinBtn = button(isTracked ? 'pin on' : 'pin', detailHead, isTracked ? '★ Tracked' : '☆ Track', () => {
        options.onPinQuest?.(isTracked ? null : active.id);
      });
      pinBtn.setAttribute('aria-pressed', String(isTracked));
    }
    const metaRow = make('div', 'quest-meta-chips');
    for (const [label, value] of [
      ['Status', active.status.toUpperCase()],
      ['From', active.giver],
      ['Place', active.location],
      ['Due', active.deadline],
      ['Reward', active.reward],
    ] as const) {
      if (!value) continue;
      const chip = make('span', `quest-chip ${label.toLowerCase()}`, metaRow);
      chip.textContent = `${label}: ${value}`;
    }
    const summaryEl = make('p', 'quest-summary');
    summaryEl.textContent = active.summary;
    const objTitle = make('h4', 'under');
    objTitle.textContent = 'Objectives';
    const objList = make('ul', 'quest-objectives');
    for (const obj of active.objectives) {
      const li = make('li', `objective status-${obj.status}`, objList);
      const mark = obj.status === 'completed' ? '✓ ' : obj.status === 'failed' ? '✗ ' : obj.status === 'optional' ? '○ ' : '• ';
      li.textContent = `${mark}${obj.text}${obj.status === 'optional' ? ' (Optional)' : ''}`;
    }
    const nodes: HTMLElement[] = [detailHead, metaRow, summaryEl, objTitle, objList];
    if (active.chronicle.length > 0) {
      const chTitle = make('h4', 'under');
      chTitle.textContent = 'Chronicle';
      nodes.push(chTitle);
      const chList = make('div', 'quest-chronicle');
      for (const entry of active.chronicle) {
        const p = make('p', 'chronicle-entry', chList);
        p.textContent = entry.date ? `[${entry.date}] ${entry.text}` : entry.text;
      }
      nodes.push(chList);
    }
    questDetail.replaceChildren(...nodes);
    if (questDetailScrollbar.track.parentElement !== questDetail) questDetail.append(questDetailScrollbar.track);
    questDetailScrollbar.update();
  };

  return {
    element,
    show(now) {
      const was = facts;
      facts = now;
      element.hidden = now === null;
      if (!now) {
        (has = null), (told = ''), (broken = ''), (words = ''), (shownLine = null), (turned = 0);
        hasAutoSwitchedQuests = false;
        type(false);
        if (was) options.opened?.(false);
        return;
      }
      if (!was) options.opened?.(true);
      if (now.quests && now.quests.length > 0 && !hasAutoSwitchedQuests && now.text === null && now.writing === null) {
        activeMode = 'quests';
        hasAutoSwitchedQuests = true;
      } else if (!now.quests || now.quests.length === 0) {
        activeMode = 'archive';
      }
      // A page that has only just been loaded counts on from the one before.
      if (now.asked > sent) sent = now.asked;
      const its = now.text;
      if (its && its.words !== null && has !== its.revision) (words = its.words), (has = its.revision);
      if (its) {
        const news = has !== its.revision ? `want ${its.revision}` : its.words !== null ? `have ${its.revision}` : '';
        if (news && news !== told) options.ask(has !== its.revision ? { act: 'want' } : { act: 'have', revision: its.revision });
        if (news) told = news;
      }

      const name = its?.title ?? (now.writing ? (now.writing.isNew ? labels.fresh : labels.change) : labels.title);
      element.setAttribute('aria-label', name);
      set(title, name);
      back.hidden = !now.back;
      list.hidden = !now.lines?.length;
      nothing.hidden = now.lines?.length !== 0;
      if (now.lines) {
        drawLines(now.lines);
        for (const [id, one] of lines) {
          one.classList.toggle('chosen', id === now.chosen);
          one.setAttribute('aria-selected', `${id === now.chosen}`);
        }
        if (now.chosen !== shownLine) lines.get(now.chosen ?? '')?.scrollIntoView?.({ block: 'nearest' });
      }
      shownLine = now.lines ? now.chosen : null;

      reading.hidden = !its;
      if (its) {
        by.hidden = its.by === '';
        set(by, `${labels.by}${its.by}`);
        if (has === its.revision) lay(its);
        else set(sheet, labels.waits);
      }

      writing.hidden = !now.writing;
      if (now.writing) {
        text.maxLength = now.writing.most;
        text.readOnly = !now.writing.types;
        // What they have typed since is further than what the game has, and stays.
        if ((!was?.writing || now.asked >= typed) && text.value !== now.writing.words) text.value = now.writing.words;
        drawLetters(now.writing);
      }
      set(said, now.said);
      set(keys, now.keys);
      acts.hidden = now.writing !== null;
      const kind = its ? (its.own ? 'note' : 'text') : now.kind;
      read.hidden = its !== null || kind === '' || kind === 'mark';
      fresh.hidden = its !== null;
      change.hidden = kind !== 'note';
      up.hidden = down.hidden = its !== null || kind !== 'note';
      remove.hidden = its !== null || (kind !== 'note' && kind !== 'mark');
      set(remove, now.asks ? labels.sure : labels.remove);
      if (now.quests && now.quests.length > 0 && now.text === null && now.writing === null) renderQuestPane(now);
      syncModeVisibility();
      if (listScrollbar.track.parentElement !== list) list.append(listScrollbar.track);
      listScrollbar.update();
      type(now.writing?.types === true);
    },
    back() {
      if (facts === null) return false;
      if (document.activeElement === searchInput) {
        searchInput.blur();
        return true;
      }
      ask('back');
      return true;
    },
    dispose() {
      type(false);
      listScrollbar.dispose();
      questListScrollbar.dispose();
      questDetailScrollbar.dispose();
      view?.removeEventListener('resize', again);
      element.remove();
    },
  };
}
