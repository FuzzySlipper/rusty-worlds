import { WordsLine, commandOffered, isDeveloper, quoted, type Catalog, type CommandLink, type CommandResult, type OfferedLine, type WordsEntry, type WordsState } from './words-line.js';
import type { EscapeInputPort } from './worlds-escape.js';

/** The Engine's console, as `mountLiveDebugPanel` mounts it. Used only in legacy live-debug-only mode when `ask` is omitted. */
export type MountPanel = (host: HTMLElement, options: {
  readonly enabled: boolean;
  readonly transport: CommandLink;
  readonly presentation: 'inline';
  readonly history: { entries: readonly string[] };
  readonly suggest: (line: string) => Promise<readonly OfferedLine[]>;
  readonly sendWhileRunning: boolean;
  readonly compact: boolean;
}) => Promise<{ focus(): void; refreshSuggestions(): void; dispose(): void }>;

/** What kind of line stands in the lower-left text panel (`RustyWorlds.Playing.TextKind`). */
export type TextKind = 'speech' | 'happened' | 'deed' | 'refusal' | 'notice' | 'typed' | 'answer' | 'script' | 'developer';

export interface WordsPanelEntry {
  readonly number: number;
  readonly kind: TextKind;
  readonly text: string;
  readonly speaker: string | null;
  readonly wrong: boolean;
}

export interface WordsOfferFacts {
  readonly seq: number;
  readonly items: readonly { readonly line: string; readonly description: string; readonly refusal: string | null }[];
}

/** What `RustyWorlds.Presentation.WordsPage` publishes. */
export interface WordsFacts {
  readonly generation: number;
  readonly last: number;
  readonly kept: number;
  readonly entries: readonly WordsPanelEntry[];
  readonly open: boolean;
  readonly atTheLine: boolean;
  readonly waits: boolean;
  readonly loads: boolean;
  readonly doing: string | null;
  readonly heldBy: string | null;
  readonly script: {
    readonly line: number;
    readonly says: string;
    readonly of: number;
    readonly speed: number;
    readonly rests: string | null;
    readonly wrong: number;
  } | null;
  readonly offers: WordsOfferFacts | null;
  readonly scroll: { readonly seq: number; readonly lines: number } | null;
}

/** What the panel asks of the game via `worlds.words` intent (no `--live-debug` required). */
export interface WordsRequest {
  readonly act: 'open' | 'close' | 'at-the-line' | 'type' | 'suggest' | 'stop' | 'go-on' | 'have' | 'want';
  readonly line?: string;
  readonly so?: boolean;
  readonly generation?: number;
  readonly last?: number;
  readonly offerSeq?: number;
}

export const WORDS_INTENT = 'worlds.words';
export const WORDS_CONTRACT = 'worlds.words.v1';

export interface WordsConsoleOptions {
  /**
   * Sends requests to `RustyWorlds.Presentation.WordsPage` via UI intents:
   * `(data) => context.intents?.claim(WORDS_INTENT, { kind: 'product-payload', contract: WORDS_CONTRACT, data })`.
   * When provided, the panel is always present at the lower left and works without `--live-debug`.
   */
  readonly ask?: (request: WordsRequest) => void;
  /** `mountLiveDebugPanel` of `@rusty-engine/live-debug`. Needed only when `ask` is omitted. */
  readonly mountPanel?: MountPanel;
  /**
   * `linkHere(createLiveDebugHttpTransport())`. Optional when `ask` is provided: when present and available, developer
   * commands (with a dot in their name) are also suggested and can be executed from the same line.
   */
  readonly link?: CommandLink;
  /**
   * Gives the keys back to the game: `context.ui.setInteractionMode('gameplay')`, then `context.ui.focusGameplay()`. After a click into the
   * game leave out the second, for the Engine does that for the click. Asked for twice, the pointer is let go for a moment, and the
   * options menu opens as if by Escape.
   */
  readonly focusGame: (clicked: boolean) => void;
  /**
   * Takes the keys from the game while the cursor is in the line: `context.ui.setInteractionMode('interface')`. A game with the
   * Engine's options menu needs it. That menu opens when the game loses the pointer, unless the page has the keys.
   */
  readonly leaveGame?: () => void;
  /** Optional Engine `context.input` for controller scrolling while the panel has focus in interface mode. */
  readonly input?: EscapeInputPort;
  /** Kinds of text this game chooses to leave out of the panel. */
  readonly leaveOut?: readonly TextKind[];
  /** Milliseconds of quiet before the passive HUD panel fades and shrinks. Default 8000; 0 disables quiet fading. */
  readonly quietMs?: number;
  /** The game's own lines about time, for the buttons. */
  readonly time: {
    readonly runs: string;
    readonly waits: string;
    readonly pass: readonly { readonly label: string; readonly line: string }[];
  };
}

export interface WordsConsole {
  /**
   * For the game's key: opens the typing line, or closes it. When the player has gone back into the game while it stays open,
   * it brings them back to the line.
   */
  toggle(): Promise<void>;
  /** Feeds projection facts from `RustyWorlds.Presentation.WordsPage` in unified panel mode. */
  show(facts: WordsFacts | null): void;
  /** Whether the pointer is free (for example while talking or in a screen), so the passive log can be scrolled by mouse. */
  setUnlocked(unlocked: boolean): void;
  /**
   * Whether a screen lies where the log is, such as a pack or a journal. The resting log is out of sight until it is gone, and then shows
   * what came meanwhile. The line in which one types stays, for whoever opened it wants it over the screen. Leave a conversation out: what
   * is said in it stands in the log.
   */
  setCovered(covered: boolean): void;
  /** Scrolls the text history by so many lines (negative scrolls up into history, positive scrolls down). */
  scroll(lines: number): void;
  /** Whether the typing line currently has keyboard focus. */
  hasKeys(): boolean;
  /** Collapses the typing line if it is open. Returns true when it was open. */
  back(): boolean;
  /** Told by the game whether its console is open, so that the page shows one which somebody opened from outside. */
  follow(open: boolean): void;
  dispose(): void;
}

const STYLE = `
  .worlds-words { position: absolute; left: 16px; bottom: 16px; width: clamp(22rem, 36vw, 38rem); max-width: calc(100% - 32px); max-height: calc(100% - 32px); display: flex; flex-direction: column; box-sizing: border-box; background: rgb(16 20 24 / 92%); color: #f0f3f5; border: 1px solid #4b5563; border-radius: 6px; font: 13.5px/1.45 system-ui, sans-serif; text-shadow: none; outline: none; color-scheme: dark; transition: opacity .35s ease, background-color .25s ease; }
  .worlds-words[hidden], .worlds-words [hidden] { display: none !important; }
  .worlds-words.passive { background: rgb(16 20 24 / 58%); border-color: rgb(75 85 99 / 55%); pointer-events: none; }
  .worlds-words.passive.unlocked .worlds-words__happened, .worlds-words.passive.unlocked .worlds-words__peek { pointer-events: auto; }
  .worlds-words.passive.quiet { opacity: .36; }
  /* It keeps its size and how far it is scrolled, and takes no click. */
  .worlds-words.passive.covered, .worlds-words.passive.covered * { visibility: hidden; pointer-events: none; }
  .worlds-words.passive.quiet .worlds-words__happened { max-height: 4.5rem; }
  .worlds-words.passive:hover { opacity: 1; }
  .worlds-words__happened { flex: 0 1 auto; max-height: 16rem; min-height: 0; overflow-y: auto; margin: 0; padding: 8px 12px; list-style: none; user-select: text; cursor: text; transition: max-height .3s ease; }
  .worlds-words.passive .worlds-words__happened { max-height: 9.5rem; padding: 6px 10px; }
  .worlds-words__happened:empty { display: none; }
  .worlds-words__happened li { white-space: pre-wrap; overflow-wrap: anywhere; padding: 1px 0; }
  .worlds-words.passive .worlds-words__happened li.worlds-words__old { opacity: .72; }
  .worlds-words.passive.scrolled .worlds-words__happened li.worlds-words__old, .worlds-words.passive:hover .worlds-words__happened li.worlds-words__old { opacity: 1; }
  .worlds-words__mark { opacity: .82; font-weight: 600; margin-right: 4px; }
  .worlds-words__speaker { font-weight: 700; color: #f4d69c; margin-right: 4px; }
  .worlds-words__speech { color: #f7f1e3; padding-left: 8px !important; border-left: 2px solid #d8a657; margin: 2px 0; }
  .worlds-words__happened-item { color: #e5e7eb; }
  .worlds-words__deed { color: #cde2c6; }
  .worlds-words__refusal { color: #ffb4ab; font-style: italic; }
  .worlds-words__notice { color: #b8c5d6; font-style: italic; }
  .worlds-words__typed { color: #b8c5d6; font-family: ui-monospace, Menlo, monospace; font-size: 12.5px; }
  .worlds-words__answer { color: #e5e7eb; font-family: ui-monospace, Menlo, monospace; font-size: 12.5px; padding-left: 6px !important; border-left: 2px solid rgb(184 197 214 / 35%); }
  .worlds-words__script { color: #d8a657; font-family: ui-monospace, Menlo, monospace; font-size: 12.5px; }
  .worlds-words__developer { color: #8ab4f8; font-family: ui-monospace, Menlo, monospace; font-size: 12.5px; }
  .worlds-words__wrong { color: #ffb4ab; }
  .worlds-words__peek { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 3px 10px 5px; font-size: 12px; color: #b8c5d6; border-top: 1px solid rgb(75 85 99 / 35%); }
  .worlds-words__peek button { font: inherit; color: inherit; background: rgb(42 47 55 / 80%); border: 1px solid #4b5563; border-radius: 4px; padding: 1px 7px; cursor: pointer; }
  .worlds-words__peek button:hover { border-color: #d8a657; color: #f2eee4; }
  .worlds-words__bar { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; padding: 6px 12px; border-top: 1px solid #4b5563; font-size: 12.5px; }
  .worlds-words__bar button { font: inherit; color: inherit; background: #2a2f37; border: 1px solid #4b5563; border-radius: 4px; padding: 1px 8px; cursor: pointer; }
  .worlds-words__bar button:hover { border-color: #d8a657; }
  .worlds-words__bar span { flex: 1 1 100%; color: #b8c5d6; }
  .worlds-words__offers { max-height: 11rem; overflow-y: auto; margin: 0; padding: 4px 8px; list-style: none; border-top: 1px solid #374151; background: rgb(12 16 20 / 90%); font: 12.5px/1.4 ui-monospace, Menlo, monospace; }
  .worlds-words__offers:empty { display: none; }
  .worlds-words__offer { display: flex; flex-wrap: wrap; gap: 4px 8px; padding: 3px 6px; border-radius: 3px; cursor: pointer; }
  .worlds-words__offer:hover, .worlds-words__offer.chosen { background: rgb(216 166 87 / 22%); }
  .worlds-words__offer-line { font-weight: 600; color: #f0f3f5; }
  .worlds-words__offer-badge { padding: 0 4px; border: 1px solid #8ab4f8; border-radius: 3px; color: #8ab4f8; font-size: 11px; }
  .worlds-words__offer-desc { color: #b8c5d6; font-family: system-ui, sans-serif; }
  .worlds-words__offer-refusal { color: #ffb4ab; font-family: system-ui, sans-serif; }
  .worlds-words__prompt { display: flex; align-items: center; gap: 6px; padding: 6px 10px; border-top: 1px solid #4b5563; font: 13px/1.4 ui-monospace, Menlo, monospace; }
  .worlds-words__prompt-mark { color: #d8a657; font-weight: 700; }
  .worlds-words__input { flex: 1; min-width: 0; font: inherit; color: #f0f3f5; background: #101418; border: 1px solid #4b5563; border-radius: 4px; padding: 4px 8px; }
  .worlds-words__input:focus { outline: none; border-color: #d8a657; }
  .worlds-words__send { font: inherit; color: inherit; background: #2a2f37; border: 1px solid #4b5563; border-radius: 4px; padding: 4px 10px; cursor: pointer; }
  .worlds-words__send:hover { border-color: #d8a657; }
  .worlds-words__line { --rusty-live-debug-height: 19rem; }
  .worlds-words__line .rusty-live-debug-panel { background: transparent; border-width: 1px 0 0; border-radius: 0; }
  @media (prefers-reduced-motion: reduce) {
    .worlds-words, .worlds-words__happened { transition: none; }
  }
`;

/** How often the legacy live-debug mode polls while open. */
const LOOK_MS = 100;
const LOOK_AGAIN_MS = 1000;
const MOST_ENTRIES = 300;
const DEFAULT_QUIET_MS = 8000;
const FRESH_COUNT = 4;
const MOST_DEV_OFFERS = 8;
const SCROLL_PX_PER_LINE = 24;

/**
 * The lower-left text and input panel: speech, what happened, deeds, refusals, short notices, and the line to type in.
 *
 * When given `ask`, it is always present at the lower left and works completely without `--live-debug`: passive and compact
 * during play (`pointer-events: none` while the pointer is locked), fading/shrinking after quiet, scrollable by mouse,
 * keyboard (`PageUp`/`PageDown`) and controller, and expanding into the full typing line with suggestions and time buttons.
 * When `ask` is omitted, it falls back to the legacy live-debug-only console so existing standalone callers keep working.
 */
export function mountWordsConsole(root: HTMLElement, options: WordsConsoleOptions): WordsConsole {
  if (options.ask !== undefined) return mountUnifiedPanel(root, options, options.ask);
  return mountLegacyConsole(root, options);
}

/** Unified always-present lower-left text & input panel driven by `WorldsPage` intents + projection (no `--live-debug` needed). */
function mountUnifiedPanel(root: HTMLElement, options: WordsConsoleOptions, ask: (request: WordsRequest) => void): WordsConsole {
  const document = root.ownerDocument;
  const { time } = options;
  const omitted = new Set<TextKind>(options.leaveOut ?? []);
  const quietMs = options.quietMs ?? DEFAULT_QUIET_MS;

  let expanded = false;
  let here = false;
  let tookKeys = false;
  let unlocked = false;
  let disposed = false;
  let waits = true;
  let doing: string | null = null;
  let generation = -1;
  let lastSeen = 0;
  let kept = MOST_ENTRIES;
  let offerSeq = 0;
  let lastScrollSeq = 0;
  // Tracks whether the player is following live text at the bottom; survives quiet-mode and expand/collapse height changes.
  let following = true;
  let lastClientHeight = 0;
  let unreadBelow = false;
  let hovered = false;
  let quietTimer: ReturnType<typeof setTimeout> | undefined;
  let devCommands: Catalog['commands'] = [];
  let devAvailable = false;
  let gameOffers: readonly OfferedLine[] = [];
  let renderedOffers: readonly OfferedLine[] = [];
  let chosenOffer = -1;
  const cmdHistory: string[] = [];
  let historyCursor = -1;
  let localCounter = 0;

  const element = <K extends keyof HTMLElementTagNameMap>(tag: K, className?: string): HTMLElementTagNameMap[K] => {
    const made = document.createElement(tag);
    if (className !== undefined) made.className = className;
    return made;
  };

  const button = (label: string, act: () => void): HTMLButtonElement => {
    const made = element('button');
    made.type = 'button';
    made.textContent = label;
    made.addEventListener('mousedown', (event) => event.preventDefault());
    made.addEventListener('click', act);
    return made;
  };

  const style = element('style');
  style.textContent = STYLE;
  const section = element('section', 'worlds-words passive');
  section.setAttribute('data-rusty-ui-interactive', '');
  section.setAttribute('aria-label', 'Text log and command line');
  section.tabIndex = -1;
  section.hidden = true;

  const happened = element('ol', 'worlds-words__happened');
  happened.setAttribute('role', 'log');
  happened.setAttribute('aria-live', 'polite');
  happened.setAttribute('aria-label', 'What happened and what was said');

  const peek = element('div', 'worlds-words__peek');
  peek.hidden = true;
  const latestBtn = button('↓ Latest', () => {
    following = true;
    pinToBottom();
    setScrolled(false);
  });
  latestBtn.hidden = true;
  const openBtn = button('Type (/)', () => void open());
  peek.append(openBtn, latestBtn);

  const bar = element('div', 'worlds-words__bar');
  bar.hidden = true;
  const world = button('', () => sendCommand(waits ? time.runs : time.waits));
  const stopBtn = button('Stop', () => ask({ act: 'stop' }));
  const goOnBtn = button('Go on', () => ask({ act: 'go-on' }));
  const status = element('span');
  status.setAttribute('aria-live', 'polite');
  bar.append(world, ...time.pass.map((one) => button(one.label, () => sendCommand(one.line))), stopBtn, goOnBtn, status);

  const offersList = element('ul', 'worlds-words__offers');
  offersList.setAttribute('role', 'listbox');
  offersList.hidden = true;

  const prompt = element('form', 'worlds-words__prompt');
  prompt.hidden = true;
  const promptMark = element('span', 'worlds-words__prompt-mark');
  promptMark.textContent = '>';
  promptMark.setAttribute('aria-hidden', 'true');
  const input = element('input', 'worlds-words__input');
  input.type = 'text';
  input.autocomplete = 'off';
  input.placeholder = 'Type a command (e.g. look, help, go …)';
  input.setAttribute('aria-label', 'Command line');
  const sendBtn = button('Send', () => void submit());
  sendBtn.className = 'worlds-words__send';
  prompt.append(promptMark, input, sendBtn);

  section.append(happened, peek, bar, offersList, prompt);
  root.append(style, section);

  // Silently probe live-debug once so developer commands work in the same line when --live-debug is running, without ever
  // producing an error when --live-debug is absent.
  if (options.link !== undefined) {
    void options.link.catalog().then((catalog) => {
      if (disposed || !catalog.available) return;
      devAvailable = true;
      devCommands = catalog.commands;
    }, () => { /* Ordinary play without --live-debug. */ });
  }

  const isOnScreen = (what: Element | null): boolean => what?.closest?.('[data-rusty-ui-interactive]') != null;

  const takeKeys = (): void => {
    if (tookKeys || options.leaveGame === undefined) return;
    tookKeys = true;
    options.leaveGame();
  };

  const giveBackKeys = (clicked: boolean): void => {
    if (!tookKeys) return;
    tookKeys = false;
    options.focusGame(clicked);
  };

  const atTheLine = (so: boolean): void => {
    if (so === here) return;
    here = so;
    if (expanded) ask({ act: 'at-the-line', so });
  };

  const isAtEnd = (): boolean => happened.scrollHeight - happened.scrollTop - happened.clientHeight < 8;

  const pinToBottom = (): void => {
    happened.scrollTop = happened.scrollHeight;
    lastClientHeight = happened.clientHeight;
    unreadBelow = false;
  };

  const setScrolled = (back: boolean): void => {
    if (!back) unreadBelow = false;
    section.classList.toggle('scrolled', back);
    latestBtn.hidden = !back || !unreadBelow;
    updatePeek();
    if (back) wake();
    else armQuiet();
  };

  const updatePeek = (): void => {
    peek.hidden = expanded || (!unlocked && !unreadBelow);
    openBtn.hidden = !unlocked;
    latestBtn.hidden = !unreadBelow;
  };

  const wake = (): void => {
    section.classList.remove('quiet');
    if (following) pinToBottom();
    clearTimeout(quietTimer);
    if (!expanded && quietMs > 0 && !hovered && following && !unreadBelow) {
      quietTimer = setTimeout(() => {
        if (!disposed && !expanded && !hovered && following && !unreadBelow) {
          section.classList.add('quiet');
          pinToBottom();
        }
      }, quietMs);
    }
  };

  const armQuiet = (): void => {
    clearTimeout(quietTimer);
    if (!expanded && quietMs > 0 && !hovered && following && !unreadBelow) {
      quietTimer = setTimeout(() => {
        if (!disposed && !expanded && !hovered && following && !unreadBelow) {
          section.classList.add('quiet');
          pinToBottom();
        }
      }, quietMs);
    }
  };

  const markAge = (): void => {
    const count = happened.childElementCount;
    for (let i = 0; i < count; i++) {
      const child = happened.children[i];
      if (child !== undefined) child.classList.toggle('worlds-words__old', i < count - FRESH_COUNT);
    }
  };

  const appendEntry = (entry: WordsPanelEntry): void => {
    if (omitted.has(entry.kind) || entry.text.length === 0) return;
    const stick = following || isAtEnd();
    happened.append(renderEntry(document, entry));
    while (happened.childElementCount > kept) happened.firstElementChild?.remove();
    markAge();
    section.hidden = false;
    if (stick) {
      following = true;
      section.classList.remove('quiet');
      pinToBottom();
      section.classList.remove('scrolled');
    } else {
      unreadBelow = true;
    }
    updatePeek();
    wake();
  };

  const requestOffers = (line: string): void => {
    if (!expanded) return;
    offerSeq++;
    ask({ act: 'suggest', line, offerSeq });
    renderOffers(line);
  };

  const mergeOffers = (line: string): readonly OfferedLine[] => {
    const [word = '', ...rest] = line.trimStart().split(' ');
    const dev: OfferedLine[] = !devAvailable || word.length === 0 ? [] : devCommands
      .filter(({ name }) => !name.startsWith('words.') && (rest.length > 0 ? name === word : name.startsWith(word)))
      .slice(0, MOST_DEV_OFFERS)
      .map((command): OfferedLine => ({ ...commandOffered(command, line), label: 'developer' }));
    return [...gameOffers, ...dev];
  };

  const renderOffers = (line: string): void => {
    renderedOffers = mergeOffers(line);
    chosenOffer = -1;
    offersList.replaceChildren(...renderedOffers.map((offer, i) => {
      const item = element('li', 'worlds-words__offer');
      item.setAttribute('role', 'option');
      const main = element('span', 'worlds-words__offer-line');
      main.textContent = offer.line;
      item.append(main);
      if (offer.label !== undefined) {
        const badge = element('span', 'worlds-words__offer-badge');
        badge.textContent = offer.label;
        item.append(badge);
      }
      if (offer.description.length > 0) {
        const desc = element('span', 'worlds-words__offer-desc');
        desc.textContent = offer.description;
        item.append(desc);
      }
      if (offer.refusal !== undefined) {
        const ref = element('span', 'worlds-words__offer-refusal');
        ref.textContent = `— ${offer.refusal}`;
        item.append(ref);
      }
      item.addEventListener('mousedown', (event) => event.preventDefault());
      item.addEventListener('click', () => {
        input.value = offer.line;
        input.focus();
        if (!offer.line.endsWith(' ')) void submit();
        else requestOffers(input.value);
      });
      item.addEventListener('pointerenter', () => {
        chosenOffer = i;
        highlightOffer();
      });
      return item;
    }));
    offersList.hidden = !expanded || renderedOffers.length === 0;
  };

  const highlightOffer = (): void => {
    for (let i = 0; i < offersList.childElementCount; i++) {
      offersList.children[i]?.classList.toggle('chosen', i === chosenOffer);
    }
  };

  const sendCommand = (line: string): void => {
    ask({ act: 'type', line });
  };

  const submit = async (): Promise<void> => {
    const raw = input.value.trim();
    input.value = '';
    historyCursor = -1;
    if (raw.length > 0 && cmdHistory[cmdHistory.length - 1] !== raw) {
      cmdHistory.push(raw);
      if (cmdHistory.length > 50) cmdHistory.shift();
    }
    if (raw.length > 0 && isDeveloper(raw)) {
      if (devAvailable && options.link !== undefined) {
        appendEntry({ number: --localCounter, kind: 'developer', text: raw, speaker: null, wrong: false });
        try {
          await options.link.execute(`words.developer ${quoted(raw)}`);
          const res = await options.link.execute(raw);
          appendEntry({ number: --localCounter, kind: 'answer', text: res.message || 'Done.', speaker: null, wrong: !res.succeeded });
        } catch (problem: unknown) {
          appendEntry({ number: --localCounter, kind: 'refusal', text: problem instanceof Error ? problem.message : String(problem), speaker: null, wrong: true });
        }
      } else {
        appendEntry({ number: --localCounter, kind: 'refusal', text: 'Developer commands need --live-debug.', speaker: null, wrong: true });
      }
      requestOffers('');
      return;
    }
    sendCommand(raw);
    requestOffers('');
  };

  const setExpanded = (now: boolean, notifyGame: boolean): void => {
    if (now === expanded) return;
    expanded = now;
    section.classList.toggle('passive', !now);
    bar.hidden = !now;
    prompt.hidden = !now;
    offersList.hidden = !now || renderedOffers.length === 0;
    updatePeek();
    if (now) {
      section.hidden = false;
      clearTimeout(quietTimer);
      section.classList.remove('quiet');
      if (following) pinToBottom();
      here = true;
      if (notifyGame) ask({ act: 'open' });
      takeKeys();
      input.focus();
      requestOffers(input.value);
    } else {
      const hadKeys = tookKeys || section.contains(document.activeElement);
      here = false;
      tookKeys = false;
      input.blur();
      if (notifyGame) ask({ act: 'close' });
      if (hadKeys) options.focusGame(false);
      if (happened.childElementCount === 0) section.hidden = true;
      if (following) pinToBottom();
      armQuiet();
    }
  };

  const open = async (): Promise<void> => {
    if (disposed) return;
    if (!expanded) setExpanded(true, true);
    else {
      takeKeys();
      atTheLine(true);
      input.focus();
    }
  };

  const close = (): void => {
    if (!expanded) return;
    setExpanded(false, true);
  };

  const scrollByLines = (lines: number): void => {
    if (lines === 0) return;
    happened.scrollTop = Math.max(0, Math.min(happened.scrollHeight, happened.scrollTop + lines * SCROLL_PX_PER_LINE));
    lastClientHeight = happened.clientHeight;
    following = isAtEnd();
    setScrolled(!following);
    wake();
  };

  // Listeners.
  happened.addEventListener('scroll', () => {
    if (happened.clientHeight !== lastClientHeight) {
      lastClientHeight = happened.clientHeight;
      if (following) {
        pinToBottom();
        return;
      }
    }
    following = isAtEnd();
    setScrolled(!following);
  });
  happened.addEventListener('transitionend', () => {
    lastClientHeight = happened.clientHeight;
    if (following) pinToBottom();
  });
  const resizeObserver = typeof ResizeObserver === 'function'
    ? new ResizeObserver(() => {
      lastClientHeight = happened.clientHeight;
      if (following) pinToBottom();
    })
    : null;
  if (resizeObserver !== null && typeof happened.getBoundingClientRect === 'function') resizeObserver.observe(happened);
  section.addEventListener('pointerenter', () => {
    hovered = true;
    section.classList.remove('quiet');
    if (following) pinToBottom();
    clearTimeout(quietTimer);
  });
  section.addEventListener('pointerleave', () => {
    hovered = false;
    armQuiet();
  });
  section.addEventListener('focusin', () => {
    if (!expanded) return;
    takeKeys();
    atTheLine(true);
  });
  section.addEventListener('focusout', () => setTimeout(() => {
    if (!expanded || !document.hasFocus() || section.contains(document.activeElement)) return;
    atTheLine(false);
    if (!isOnScreen(document.activeElement)) giveBackKeys(false);
    else tookKeys = false;
  }));

  const onPointerDown = (event: Event): void => {
    if (!expanded) return;
    if (!isOnScreen(event.target as Element | null)) giveBackKeys(true);
  };
  document.addEventListener('pointerdown', onPointerDown, true);

  prompt.addEventListener('submit', (event) => {
    event.preventDefault();
    void submit();
  });

  input.addEventListener('input', () => {
    historyCursor = -1;
    requestOffers(input.value);
  });

  section.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') {
      if (event.repeat || event.defaultPrevented) return;
      event.preventDefault();
      event.stopPropagation();
      close();
      return;
    }
    if (event.key === 'PageUp') {
      event.preventDefault();
      scrollByLines(-5);
      return;
    }
    if (event.key === 'PageDown') {
      event.preventDefault();
      scrollByLines(5);
      return;
    }
    if (event.target === input) {
      if (event.key === 'Tab' && renderedOffers.length > 0) {
        event.preventDefault();
        const pick = renderedOffers[chosenOffer >= 0 ? chosenOffer : 0];
        if (pick !== undefined) {
          input.value = pick.line;
          requestOffers(input.value);
        }
      } else if (event.key === 'ArrowUp' && cmdHistory.length > 0) {
        event.preventDefault();
        historyCursor = historyCursor < 0 ? cmdHistory.length - 1 : Math.max(0, historyCursor - 1);
        input.value = cmdHistory[historyCursor] ?? '';
        requestOffers(input.value);
      } else if (event.key === 'ArrowDown' && historyCursor >= 0) {
        event.preventDefault();
        historyCursor = historyCursor + 1 < cmdHistory.length ? historyCursor + 1 : -1;
        input.value = historyCursor < 0 ? '' : (cmdHistory[historyCursor] ?? '');
        requestOffers(input.value);
      }
    } else if (expanded && event.target === section && event.key.length === 1 && !event.ctrlKey && !event.metaKey) {
      input.focus();
    }
  });

  // Controller scrolling while the panel is active in interface mode.
  let stickTimer: ReturnType<typeof setInterval> | undefined;
  let stickDir = 0;
  const setStick = (dir: number): void => {
    if (dir === stickDir) return;
    stickDir = dir;
    clearInterval(stickTimer);
    if (dir !== 0) {
      scrollByLines(dir * 2);
      stickTimer = setInterval(() => scrollByLines(stickDir * 2), 120);
    }
  };
  const unsubscribeInput = options.input?.subscribe(({ fact }) => {
    if (!expanded || !tookKeys) {
      setStick(0);
      return;
    }
    if (fact.kind === 'controller-button' && fact.edge === 'pressed') {
      if (fact.button === 'button-12' || fact.button === 'button-6') scrollByLines(-4);
      else if (fact.button === 'button-13' || fact.button === 'button-7') scrollByLines(4);
    } else if (fact.kind === 'controller-axis' && (fact.button === undefined)) {
      const axis = (fact as { readonly axis?: string; readonly value?: number }).axis;
      const val = (fact as { readonly value?: number }).value ?? 0;
      if (axis === 'axis-1' || axis === 'axis-3') setStick(Math.abs(val) >= 0.55 ? Math.sign(val) : 0);
    }
  });

  return {
    async toggle() {
      if (!expanded) await open();
      else if (here) close();
      else {
        takeKeys();
        atTheLine(true);
        input.focus();
      }
    },
    show(facts) {
      if (facts === null) {
        section.hidden = true;
        return;
      }
      kept = Math.max(1, facts.kept);
      if (facts.generation !== generation) {
        generation = facts.generation;
        lastSeen = 0;
        happened.replaceChildren();
        following = true;
        unreadBelow = false;
        section.classList.remove('scrolled');
      }
      let newest = lastSeen;
      for (const entry of facts.entries) {
        if (entry.number <= lastSeen) continue;
        appendEntry(entry);
        if (entry.number > newest) newest = entry.number;
      }
      const needsHave = newest > lastSeen || (facts.offers !== null && facts.offers.seq > 0);
      if (newest > lastSeen) lastSeen = newest;
      if (facts.last > lastSeen && facts.entries.length === 0) {
        ask({ act: 'want' });
      } else if (needsHave) {
        ask({ act: 'have', generation, last: lastSeen, offerSeq: facts.offers?.seq ?? 0 });
      }
      if (facts.offers !== null) {
        gameOffers = facts.offers.items.map((one): OfferedLine => ({
          line: one.line,
          description: one.description,
          ...(one.refusal === null ? {} : { refusal: one.refusal }),
        }));
        renderOffers(input.value);
      }
      if (facts.scroll !== null && facts.scroll.seq !== lastScrollSeq) {
        lastScrollSeq = facts.scroll.seq;
        scrollByLines(facts.scroll.lines);
      }
      waits = facts.waits;
      doing = facts.doing;
      world.textContent = waits ? 'Run' : 'Wait';
      goOnBtn.hidden = facts.script?.rests == null;
      stopBtn.hidden = facts.script === null && doing === null;
      status.textContent = standing({
        open: facts.open,
        atTheLine: facts.atTheLine,
        last: facts.last,
        entries: [],
        waits: facts.waits,
        loads: facts.loads,
        ...(facts.doing === null ? {} : { doing: facts.doing }),
        ...(facts.heldBy === null ? {} : { heldBy: facts.heldBy }),
        ...(facts.script === null ? {} : {
          script: {
            line: facts.script.line,
            says: facts.script.says,
            of: facts.script.of,
            speed: facts.script.speed,
            wrong: facts.script.wrong,
            ...(facts.script.rests === null ? {} : { rests: facts.script.rests }),
          },
        }),
      });
      if (facts.open !== expanded) setExpanded(facts.open, false);
      section.hidden = !expanded && happened.childElementCount === 0;
    },
    setUnlocked(now) {
      if (now === unlocked) return;
      unlocked = now;
      section.classList.toggle('unlocked', now);
      updatePeek();
    },
    setCovered(now) {
      if (now === section.classList.contains('covered')) return;
      section.classList.toggle('covered', now);
      // What came while nobody could see it is as new to them as what comes now.
      if (!now) wake();
    },
    scroll: scrollByLines,
    hasKeys: () => expanded && (tookKeys || section.contains(document.activeElement)),
    back() {
      if (!expanded) return false;
      close();
      return true;
    },
    follow(openNow) {
      if (openNow && !expanded) setExpanded(true, false);
      else if (!openNow && expanded) setExpanded(false, false);
    },
    dispose() {
      disposed = true;
      clearTimeout(quietTimer);
      clearInterval(stickTimer);
      resizeObserver?.disconnect();
      unsubscribeInput?.();
      document.removeEventListener('pointerdown', onPointerDown, true);
      if (expanded) setExpanded(false, false);
      style.remove();
      section.remove();
    },
  };
}

/** Formats one log entry with non-colour cues so every kind is distinguishable without relying on colour alone. */
function renderEntry(document: Document, entry: WordsPanelEntry): HTMLElement {
  const item = document.createElement('li');
  const kindClass = entry.kind === 'happened' ? 'worlds-words__happened-item' : `worlds-words__${entry.kind}`;
  item.className = kindClass;
  if (entry.wrong) item.classList.add('worlds-words__wrong');

  const mark = (glyph: string, label: string): HTMLSpanElement => {
    const span = document.createElement('span');
    span.className = 'worlds-words__mark';
    span.textContent = glyph;
    span.setAttribute('aria-label', label);
    return span;
  };

  if (entry.kind === 'speech') {
    if (entry.speaker !== null && !entry.text.startsWith(`${entry.speaker}:`)) {
      const who = document.createElement('strong');
      who.className = 'worlds-words__speaker';
      who.textContent = `${entry.speaker}:`;
      item.append(who, document.createTextNode(entry.text));
      return item;
    }
    const colon = entry.text.indexOf(':');
    if (colon > 0 && colon < 32 && !entry.text.slice(0, colon).includes('"')) {
      const who = document.createElement('strong');
      who.className = 'worlds-words__speaker';
      who.textContent = entry.text.slice(0, colon + 1);
      item.append(who, document.createTextNode(entry.text.slice(colon + 1).trimStart()));
      return item;
    }
    item.append(mark('«', 'Speech'), document.createTextNode(entry.text));
    return item;
  }

  switch (entry.kind) {
    case 'deed':
      item.append(mark('•', 'Deed'), document.createTextNode(entry.text));
      break;
    case 'refusal':
      item.append(mark('!', 'Refused'), document.createTextNode(entry.text));
      break;
    case 'notice':
      item.append(mark('—', 'Note'), document.createTextNode(entry.text));
      break;
    case 'typed':
      item.append(mark('>', 'Typed'), document.createTextNode(entry.text));
      break;
    case 'answer':
      item.append(mark('↳', 'Answer'), document.createTextNode(entry.text));
      break;
    case 'script':
      item.append(mark('[script]', 'Script'), document.createTextNode(entry.text));
      break;
    case 'developer':
      item.append(mark('[dev]', 'Developer'), document.createTextNode(entry.text));
      break;
    default:
      item.textContent = entry.text;
      break;
  }
  return item;
}

/** Legacy live-debug-only console mode, kept when a caller passes `link` + `mountPanel` without `ask`. */
function mountLegacyConsole(root: HTMLElement, options: WordsConsoleOptions): WordsConsole {
  const document = root.ownerDocument;
  const { time } = options;
  const commandLink = options.link!;
  const mountPanel = options.mountPanel!;
  const history: { entries: readonly string[] } = { entries: [] };
  let shown = false, opened = false;
  let tookKeys = false;
  let settling: Promise<void> | null = null;
  let disposed = false, here = true, followed = false;
  let waits = true, doing: string | undefined;
  let panel: Awaited<ReturnType<MountPanel>> | null = null;
  let timer: ReturnType<typeof setTimeout> | undefined;

  // Lazy import avoids changing WordsLine construction order in legacy mode.
  const line = new WordsLine(commandLink, show);
  const link: CommandLink = { catalog: (signal) => commandLink.catalog(signal), execute: type };

  const style = document.createElement('style');
  style.textContent = STYLE;
  const section = element('section', 'worlds-words');
  section.setAttribute('data-rusty-ui-interactive', '');
  section.setAttribute('aria-label', 'Play by typing');
  section.tabIndex = -1;
  section.hidden = true;
  const happened = element('ol', 'worlds-words__happened');
  happened.setAttribute('role', 'log');
  happened.setAttribute('aria-label', 'What happened');
  const bar = element('div', 'worlds-words__bar');
  const world = button('', () => line.press(waits ? time.runs : time.waits));
  const stop = button('Stop', () => line.stop());
  const goOn = button('Go on', () => line.goOn());
  const status = element('span');
  status.setAttribute('aria-live', 'polite');
  bar.append(world, ...time.pass.map((one) => button(one.label, () => line.press(one.line))), stop, goOn, status);
  const below = element('div', 'worlds-words__line');
  section.append(happened, bar, below);
  root.append(style, section);

  section.addEventListener('focusin', () => {
    takeKeys();
    atTheLine(true);
  });
  section.addEventListener('focusout', () => setTimeout(() => {
    if (!shown || !document.hasFocus() || section.contains(document.activeElement)) return;
    atTheLine(false);
    if (!isOnScreen(document.activeElement)) giveBackKeys(false);
    else tookKeys = false;
  }));
  document.addEventListener('pointerdown', onPointerDown, true);
  section.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') {
      if (event.repeat || event.defaultPrevented) return;
      event.preventDefault();
      event.stopPropagation();
      void close();
    } else if (event.target === section && event.key.length === 1 && !event.ctrlKey && !event.metaKey) panel?.focus();
  });

  function onPointerDown(event: Event): void {
    if (!isOnScreen(event.target as Element | null)) giveBackKeys(true);
  }

  function takeKeys(): void {
    if (tookKeys || options.leaveGame === undefined) return;
    tookKeys = true;
    options.leaveGame();
  }

  function giveBackKeys(clicked: boolean): void {
    if (!tookKeys) return;
    tookKeys = false;
    options.focusGame(clicked);
  }

  function isOnScreen(what: Element | null): boolean {
    return what?.closest('[data-rusty-ui-interactive]') != null;
  }

  function toTheLine(): void {
    takeKeys();
    panel?.focus();
  }

  function atTheLine(so: boolean): void {
    if (so === here) return;
    here = so;
    void attempt(() => line.atTheLine(so));
  }

  async function type(typed: string): Promise<CommandResult> {
    try {
      return await line.type(typed);
    } finally {
      setTimeout(() => panel?.refreshSuggestions());
    }
  }

  function open(): Promise<void> {
    if (shown || disposed) return Promise.resolve();
    shown = here = true;
    section.hidden = false;
    return settle();
  }

  function close(): Promise<void> {
    if (!shown) return Promise.resolve();
    hide();
    return settle();
  }

  function settle(): Promise<void> {
    return settling ??= attempt(async () => {
      while (shown !== opened) await (shown ? opens() : closes());
    }).finally(() => { settling = null; });
  }

  async function opens(): Promise<void> {
    if (!await line.available()) {
      hide();
      return;
    }
    await line.open();
    opened = true;
    await line.atTheLine(true);
    panel ??= await mountPanel(below, {
      enabled: true, transport: link, presentation: 'inline', history, sendWhileRunning: true, compact: true,
      suggest: (typed) => line.suggest(typed),
    });
    if (disposed) panel.dispose();
    if (!shown) return;
    toTheLine();
    void look();
  }

  async function closes(): Promise<void> {
    opened = false;
    await line.close();
  }

  function hide(): void {
    const keys = tookKeys || section.contains(document.activeElement);
    tookKeys = false;
    shown = false;
    section.hidden = true;
    clearTimeout(timer);
    if (keys) options.focusGame(false);
  }

  async function look(): Promise<void> {
    clearTimeout(timer);
    let next = LOOK_MS;
    try {
      await line.look();
    } catch (problem: unknown) {
      say(problem);
      next = LOOK_AGAIN_MS;
    }
    if (!shown || disposed) return;
    clearTimeout(timer);
    timer = setTimeout(() => void look(), next);
  }

  function show(state: WordsState, news: readonly WordsEntry[]): void {
    const changed = news.length > 0 || state.waits !== waits || state.doing !== doing;
    ({ waits, doing } = state);
    world.textContent = waits ? 'Run' : 'Wait';
    goOn.hidden = state.script?.rests === undefined;
    stop.hidden = state.script === undefined && doing === undefined;
    status.textContent = standing(state);
    if (news.length > 0) {
      const atEnd = happened.scrollHeight - happened.scrollTop - happened.clientHeight < 8;
      happened.append(...news.filter((entry) => entry.says.length > 0).map(entryOf));
      while (happened.childElementCount > MOST_ENTRIES) happened.firstElementChild?.remove();
      if (atEnd) happened.scrollTop = happened.scrollHeight;
    }
    if (changed) panel?.refreshSuggestions();
    if (!state.open && shown && opened) {
      opened = false;
      hide();
    }
  }

  function entryOf(entry: WordsEntry): HTMLElement {
    const item = element('li', `worlds-words__${entry.kind}`);
    if (entry.wrong === true) item.classList.add('worlds-words__wrong');
    item.textContent = entry.kind === 'typed' ? `> ${entry.says}` : entry.kind === 'developer' ? `developer: ${entry.says}` : entry.says;
    return item;
  }

  function button(label: string, act: () => Promise<void>): HTMLButtonElement {
    const made = element('button');
    made.type = 'button';
    made.textContent = label;
    made.addEventListener('mousedown', (event) => event.preventDefault());
    made.addEventListener('click', () => void attempt(act));
    return made;
  }

  function element<K extends keyof HTMLElementTagNameMap>(tag: K, className?: string): HTMLElementTagNameMap[K] {
    const made = document.createElement(tag);
    if (className !== undefined) made.className = className;
    return made;
  }

  async function attempt(act: () => Promise<void>): Promise<void> {
    try {
      await act();
    } catch (problem: unknown) {
      say(problem);
    }
  }

  function say(problem: unknown): void {
    status.textContent = problem instanceof Error ? problem.message : String(problem);
  }

  return {
    async toggle() {
      if (!shown) await open();
      else if (here) await close();
      else toTheLine();
    },
    show() {},
    setUnlocked() {},
    setCovered() {},
    scroll(lines) {
      happened.scrollTop = Math.max(0, Math.min(happened.scrollHeight, happened.scrollTop + lines * SCROLL_PX_PER_LINE));
    },
    hasKeys: () => shown && (tookKeys || section.contains(document.activeElement)),
    back() {
      if (!shown) return false;
      void close();
      return true;
    },
    follow(now) {
      if (now === followed) return;
      followed = now;
      if (now) void attempt(async () => {
        await settling;
        if (!shown && (await line.look()).open) await open();
      });
    },
    dispose() {
      disposed = true;
      document.removeEventListener('pointerdown', onPointerDown, true);
      hide();
      panel?.dispose();
      style.remove();
      section.remove();
    },
  };
}

/** One sentence about what goes on now. */
export function standing(state: WordsState): string {
  const { script } = state;
  if (script !== undefined) {
    const at = `Script, line ${script.line} of ${script.of}`;
    if (script.rests !== undefined) return `${at}. ${script.rests}`;
    return `${at}, ${script.speed === 1 ? 'in real time' : `${script.speed} times as fast`}: ${script.says}`;
  }
  if (state.loads) return 'Something is loading, and no time passes.';
  if (state.doing !== undefined) return `Under way: ${state.doing}`;
  if (state.heldBy !== undefined) return `The world is held by ${state.heldBy}.`;
  return state.waits ? 'The world waits for you.' : 'The world runs.';
}
