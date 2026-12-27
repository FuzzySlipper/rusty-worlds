import { WordsLine, type CommandLink, type CommandResult, type OfferedLine, type WordsEntry, type WordsState } from './words-line.js';

/** The Engine's console, as `mountLiveDebugPanel` mounts it. The line, its suggestions and the answers are the Engine's. */
export type MountPanel = (host: HTMLElement, options: {
  readonly enabled: boolean;
  readonly transport: CommandLink;
  readonly presentation: 'inline';
  readonly history: { entries: readonly string[] };
  readonly suggest: (line: string) => Promise<readonly OfferedLine[]>;
  readonly sendWhileRunning: boolean;
  readonly compact: boolean;
}) => Promise<{ focus(): void; refreshSuggestions(): void; dispose(): void }>;

export interface WordsConsoleOptions {
  /** `mountLiveDebugPanel` of `@rusty-engine/live-debug`. */
  readonly mountPanel: MountPanel;
  /** `linkHere(createLiveDebugHttpTransport())`, the second of the same. Without `linkHere` nobody can type in a game that is built for the browser. */
  readonly link: CommandLink;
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
  /** The game's own lines about time, for the buttons. */
  readonly time: {
    readonly runs: string;
    readonly waits: string;
    readonly pass: readonly { readonly label: string; readonly line: string }[];
  };
}

export interface WordsConsole {
  /**
   * For the game's key: opens it, or closes it. When the player has gone back into the game while it stays open, it brings them
   * back to the line. A game that takes nothing from its page has none, and then nothing happens.
   */
  toggle(): Promise<void>;
  /** Told by the game whether its console is open, so that the page shows one which somebody opened from outside. */
  follow(open: boolean): void;
  dispose(): void;
}

const STYLE = `
  .worlds-words { position: absolute; left: 16px; bottom: 16px; width: clamp(24rem, 40%, 44rem); max-height: calc(100% - 32px); display: flex; flex-direction: column; box-sizing: border-box; background: rgb(20 22 26 / 92%); color: #f0f3f5; border: 1px solid #4b5563; border-radius: 6px; font: 13px/1.45 ui-monospace, Menlo, monospace; text-shadow: none; outline: none; color-scheme: dark; }
  .worlds-words[hidden], .worlds-words [hidden] { display: none !important; }
  .worlds-words__happened { flex: 0 1 10rem; min-height: 4rem; overflow: auto; margin: 0; padding: 8px 12px; list-style: none; user-select: text; cursor: text; }
  .worlds-words__happened:empty { display: none; }
  .worlds-words__happened li { white-space: pre-wrap; overflow-wrap: anywhere; }
  .worlds-words__typed { color: #b8c5d6; }
  .worlds-words__script { color: #d8a657; }
  .worlds-words__developer { color: #8ab4f8; }
  .worlds-words__wrong { color: #ffb4ab; }
  .worlds-words__bar { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; padding: 6px 12px; border-top: 1px solid #4b5563; }
  .worlds-words__bar button { font: inherit; color: inherit; background: #2a2f37; border: 1px solid #4b5563; border-radius: 4px; padding: 1px 8px; cursor: pointer; }
  .worlds-words__bar span { flex: 1 1 100%; color: #b8c5d6; }
  .worlds-words__line { --rusty-live-debug-height: 19rem; }
  .worlds-words__line .rusty-live-debug-panel { background: transparent; border-width: 1px 0 0; border-radius: 0; }
`;

/** How often it looks while it is open. Closed, it never does. */
const LOOK_MS = 100;
const LOOK_AGAIN_MS = 1000;
const MOST_ENTRIES = 300;

/**
 * A line in the game's own window, in which one plays by typing. What happened runs above it in the words of
 * `RustyWorlds.Playing`, then come the buttons for time, and below them the Engine's console with the line. A developer's
 * command goes in the same line, and is always marked as one.
 *
 * The game decides everything: this only sends what is typed and shows what comes back.
 */
export function mountWordsConsole(root: HTMLElement, options: WordsConsoleOptions): WordsConsole {
  const document = root.ownerDocument;
  const { time } = options;
  const history: { entries: readonly string[] } = { entries: [] };
  // Whether the page shows it, which is what the player wants, and whether the game has it open, as far as the page has told it.
  let shown = false, opened = false;
  // Whether the game was told that the page has the keys now.
  let tookKeys = false;
  let settling: Promise<void> | null = null;
  let disposed = false, here = true, followed = false;
  let waits = true, doing: string | undefined;
  let panel: Awaited<ReturnType<MountPanel>> | null = null;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const line = new WordsLine(options.link, show);
  const link: CommandLink = { catalog: (signal) => options.link.catalog(signal), execute: type };

  const style = document.createElement('style');
  style.textContent = STYLE;
  const section = element('section', 'worlds-words');
  section.setAttribute('data-rusty-ui-interactive', '');
  section.setAttribute('aria-label', 'Play by typing');
  // So that a click on its text leaves the keys here.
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
  // Another window in front isn't the player going back into the game. Where the cursor went is known only afterwards.
  section.addEventListener('focusout', () => setTimeout(() => {
    if (!shown || !document.hasFocus() || section.contains(document.activeElement)) return;
    atTheLine(false);
    if (!isOnScreen(document.activeElement)) giveBackKeys(false);
    // The other screen has them now, and gives them back itself. Whoever comes back here takes them anew.
    else tookKeys = false;
  }));
  // While the page has the keys the game doesn't take a click. It gets them before it hears of the click, and takes the pointer
  // with it.
  document.addEventListener('pointerdown', onPointerDown, true);
  section.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') {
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

  /** Whether that is part of this or of another screen over the game, such as the options menu, and not the game itself. */
  function isOnScreen(what: Element | null): boolean {
    return what?.closest('[data-rusty-ui-interactive]') != null;
  }

  /** Puts the cursor in the line. The game lets go of the pointer as that happens, so the keys are taken first. */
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
      // Other things fit now than when it was sent.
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

  /**
   * Has the game do what the player wants, and goes on until it has. Somebody may press the key again while the game still opens
   * it. Only one of these is ever under way, so that no closing passes an opening.
   */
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
    // Somebody may have opened it from outside and left the keys with the game.
    await line.atTheLine(true);
    panel ??= await options.mountPanel(below, {
      enabled: true, transport: link, presentation: 'inline', history, sendWhileRunning: true, compact: true,
      suggest: (typed) => line.suggest(typed),
    });
    if (disposed) panel.dispose();
    if (!shown) return;
    toTheLine();
    void look();
  }

  async function closes(): Promise<void> {
    // Said first, so that nobody takes the game's closing for somebody else's. The player may already want it open again.
    opened = false;
    await line.close();
  }

  function hide(): void {
    const keys = tookKeys || section.contains(document.activeElement);
    tookKeys = false;
    shown = false;
    section.hidden = true;
    clearTimeout(timer);
    // Nobody else gives them back, whoever closed it.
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
      // Whoever has scrolled back to read isn't pulled away.
      const atEnd = happened.scrollHeight - happened.scrollTop - happened.clientHeight < 8;
      happened.append(...news.filter((entry) => entry.says.length > 0).map(entryOf));
      while (happened.childElementCount > MOST_ENTRIES) happened.firstElementChild?.remove();
      if (atEnd) happened.scrollTop = happened.scrollHeight;
    }
    if (changed) panel?.refreshSuggestions();
    // Somebody else may have closed it.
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

  /** What a button does with the line. The cursor stays where it is. */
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
    follow(now) {
      if (now === followed) return;
      followed = now;
      // What the game says here may be older than what the page has just asked for. So it lets that be done, and asks. That it
      // was closed the page sees for itself while it is open.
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

