import { commandOffered, isDeveloper, quoted, type Command, type CommandLink, type CommandResult } from './words-line.js';
import type { MountPanel } from './words-console.js';

/** Something the shell shows, which it has gone again when it closes. */
interface Mounted {
  dispose(): void;
}

/** A panel of the Engine's shell that a page fills itself. */
export interface MenuPanel {
  readonly kind: 'product';
  readonly title: string;
  mount(element: HTMLElement): Mounted;
}

/** The Engine's developer shell, as `mountDeveloperShell` mounts it. */
export interface MenuShell extends Mounted {
  readonly isOpen: boolean;
  open(): Promise<void>;
  close(): void;
}

export interface DeveloperMenuOptions<Panel> {
  /** `mountDeveloperShell` of `@rusty-engine/live-debug`. */
  readonly mountShell: (host: HTMLElement, options: {
    readonly panels: readonly (Panel | MenuPanel)[];
    readonly presentation: 'tabs';
    readonly side: 'right';
    readonly transport: CommandLink;
    readonly onClose: () => void;
  }) => MenuShell;
  /** `mountLiveDebugPanel` of the same: the Engine's console, for the tab of that name. */
  readonly mountConsole: MountPanel;
  /** `linkHere(createLiveDebugHttpTransport())`, the second of the same. Without `linkHere` there is no menu in a game that is built for the browser. */
  readonly link: CommandLink;
  /** What the game has beside this in the shell: panels of its own, or more of the Engine's. */
  readonly panels?: readonly Panel[];
  /**
   * Gives the keys back to the game: `context.ui.setInteractionMode('gameplay')`, then `context.ui.focusGameplay()`. After a click leave out
   * the second, for the Engine does that for the click into the game, whether it was this one or comes next. Asked for twice, the pointer is let go for a moment, and the
   * options menu opens as if by Escape.
   */
  readonly focusGame: (clicked: boolean) => void;
  /** Takes the keys from the game while the mouse is in the menu: `context.ui.setInteractionMode('interface')`. */
  readonly leaveGame: () => void;
}

export interface DeveloperMenu {
  /**
   * For the game's key: opens it, or closes it. When somebody has gone back into the game while it stays open, it brings them back to it.
   * A game whose host takes no commands has none, and then it says so.
   */
  toggle(): Promise<void>;
  /** Whether the menu is currently open, even while the player has clicked back into the game. */
  isOpen(): boolean;
  /** Closes the menu if it is open. Returns true when it was open. */
  close(): boolean;
  /** Whether the keys belong to it, and the game gets none. */
  hasKeys(): boolean;
  /**
   * For another screen that opened over it and closes now, such as the line to type in: brings the cursor back to the menu when the keys
   * are the menu's. Otherwise it is false, and they go back to the game.
   */
  takesBack(): boolean;
  dispose(): void;
}

/** What `RustyWorlds.Developing.PageLines` writes. */
type Choice = { readonly label: string; readonly command: string };
type Line = { readonly text: string; readonly hint?: string } & (
  | { readonly kind: 'says' | 'under' }
  | { readonly kind: 'panel'; readonly lines: readonly string[] }
  | { readonly kind: 'picture'; readonly svg: string }
  | { readonly kind: 'button'; readonly command: string; readonly whyNot: string | null }
  | { readonly kind: 'switch'; readonly isOn: boolean; readonly on: string; readonly off: string }
  | { readonly kind: 'choice'; readonly now: string | null; readonly choices: readonly Choice[] }
  | { readonly kind: 'slider'; readonly command: string; readonly value: number; readonly least: number; readonly most: number; readonly step: number; readonly unit: string }
  | { readonly kind: 'ask'; readonly command: string; readonly numbers: boolean }
  | { readonly kind: 'row'; readonly about: string; readonly isNow: boolean; readonly choices: readonly Choice[] }
);
type LineOf<Kind> = Line & { readonly kind: Kind };

interface Facts {
  readonly pages: readonly { readonly name: string; readonly title: string }[];
  readonly page: string | null;
  readonly lines: readonly Line[];
}

const STYLE = `
  /* Only as wide as what is in it: the page gives it every click on it, and the rest of the game is beside it. */
  .worlds-developer { position: absolute; top: 0; right: 0; bottom: 0; width: clamp(26rem, 38%, 40rem); max-width: 100%; z-index: 5; --rusty-shell-width: 100%; }
  .worlds-developer[hidden] { display: none; }
  .worlds-developer:focus { outline: none; }
  .worlds-developer__note { position: absolute; z-index: 5; top: 12px; right: 12px; max-width: 24rem; margin: 0; padding: 8px 12px; color: #f0f3f5; background: rgb(20 22 26 / 92%); border: 1px solid #4b5563; border-radius: 4px; }
  .worlds-developer__note[hidden] { display: none; }
  .worlds-developer__menu { flex: 1; min-height: 0; display: grid; grid-template: minmax(0, 1fr) auto / auto minmax(0, 1fr); color: #f0f3f5; background: rgb(20 22 26 / 94%); border: 1px solid #4b5563; border-radius: 4px; }
  .worlds-developer__tabs { display: flex; flex-direction: column; gap: 2px; padding: 6px; border-right: 1px solid #4b5563; overflow: auto; }
  .worlds-developer__menu button { font: inherit; color: inherit; background: #2a2f37; border: 1px solid #4b5563; border-radius: 4px; padding: 3px 10px; cursor: pointer; }
  .worlds-developer__menu button:hover { background: #3a424d; }
  .worlds-developer__menu button:disabled { opacity: .5; cursor: default; }
  .worlds-developer__tabs button { text-align: left; background: transparent; border-color: transparent; }
  .worlds-developer__menu button.now { border-color: #d8a657; color: #f0c987; }
  .worlds-developer__page { display: flex; flex-wrap: wrap; align-content: flex-start; align-items: center; gap: 6px; padding: 8px 10px; overflow: auto; }
  .worlds-developer__says, .worlds-developer__under, .worlds-developer__panel, .worlds-developer__switch, .worlds-developer__choice, .worlds-developer__slider, .worlds-developer__ask, .worlds-developer__row, .worlds-developer__picture { flex: 1 1 100%; margin: 0; }
  .worlds-developer__says { white-space: pre-wrap; }
  .worlds-developer__panel { margin-bottom: 4px; padding: 8px 10px; box-sizing: border-box; background: #181c22; border: 1px solid #4b5563; border-left: 3px solid #d8a657; border-radius: 4px; }
  .worlds-developer__panel-title { margin: 0 0 4px; font-size: .95em; font-weight: 600; color: #f0c987; }
  .worlds-developer__panel-line { margin: 4px 0 0; color: #d5dce6; white-space: pre-wrap; overflow-wrap: anywhere; }
  .worlds-developer__picture { display: block; min-width: 0; width: 100%; height: auto; border-radius: 3px; }
  .worlds-developer__under { margin-top: 8px; font-size: .9em; font-weight: 600; color: #b8c5d6; }
  .worlds-developer__switch { display: grid; grid-template-columns: auto 1fr; gap: 0 8px; cursor: pointer; }
  .worlds-developer__hint { grid-column: 2; color: #b8c5d6; font-size: .9em; }
  .worlds-developer__choice, .worlds-developer__does { display: flex; flex-wrap: wrap; gap: 4px; align-items: center; }
  .worlds-developer__slider, .worlds-developer__ask { display: grid; grid-template-columns: 6.5em minmax(0, 1fr) auto; gap: 8px; align-items: center; }
  .worlds-developer__menu input[type=text], .worlds-developer__menu input[type=search] { font: inherit; color: inherit; background: #14161a; border: 1px solid #4b5563; border-radius: 4px; padding: 3px 8px; min-width: 0; }
  .worlds-developer__row { display: grid; grid-template-columns: 1fr auto; gap: 2px 8px; align-items: center; padding: 5px 8px; box-sizing: border-box; background: #20242b; border-left: 3px solid transparent; border-radius: 3px; }
  .worlds-developer__row.now { border-left-color: #d8a657; }
  .worlds-developer__title { font-weight: 600; overflow-wrap: anywhere; }
  .worlds-developer__about { grid-column: 1 / -1; color: #b8c5d6; font-size: .9em; }
  .worlds-developer__about:empty { display: none; }
  /* The rest of a long one is there for whoever rests the mouse on it. */
  .worlds-developer__menu .worlds-developer__about { display: -webkit-box; -webkit-box-orient: vertical; -webkit-line-clamp: 2; overflow: hidden; }
  .worlds-developer__commands .worlds-developer__about { -webkit-line-clamp: none; }
  .worlds-developer__console { flex: 1; min-height: 0; --rusty-live-debug-height: 100%; }
  .worlds-developer__console > * { height: 100%; }
  .worlds-developer__console input, .worlds-developer__console form button { font: inherit; color: inherit; background: #14161a; border: 1px solid #4b5563; border-radius: 4px; padding: 3px 8px; }
  .worlds-developer__answer { grid-column: 1 / -1; max-height: 14rem; overflow: auto; margin: 0; padding: 8px 10px; white-space: pre-wrap; overflow-wrap: anywhere; user-select: text; border-top: 1px solid #4b5563; font: .9em/1.4 ui-monospace, monospace; }
  .worlds-developer__answer:empty { display: none; }
  .worlds-developer__answer.wrong { color: #ffb4ab; }
  .worlds-developer__commands { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 6px; padding: 8px; }
  .worlds-developer__commands .worlds-developer__page { flex: 1; min-height: 0; padding: 0; }
  .worlds-developer__opener { position: absolute; top: 0; right: 28px; margin: 0; padding: 1px 12px 2px; font: 12px/1.4 system-ui, sans-serif; color: #e5e7eb; background: #14161acc; border: 1px solid #4b5563; border-top: 0; border-radius: 0 0 5px 5px; cursor: pointer; }
  .worlds-developer__opener:hover { border-color: #d8a657; }
  .worlds-developer__opener[hidden] { display: none; }
`;

/** How often it looks how things stand while a page is to be seen. Closed, it never does. */
const LOOK_MS = 1000;

/** How often it asks a game that has just begun whether it takes commands, and how many times. */
const ASKS_MS = 2000, ASKS = 15;

/** How many commands the console offers for what is typed. */
const MOST_OFFERED = 12;

/** The commands that fit what is typed: those whose name begins with it, then those that have it further on, or in what they do. */
export function fitting(commands: readonly Command[], line: string): readonly Command[] {
  const [word = '', ...rest] = line.trimStart().toLowerCase().split(' ');
  if (word === '') return [];
  if (rest.length > 0) return commands.filter(({ name }) => name === word);
  const rank = ({ name, description }: Command): number => name.startsWith(word) ? 0 : name.includes(word) ? 1 : description.toLowerCase().includes(word) ? 2 : 3;
  return [0, 1, 2].flatMap((wanted) => commands.filter((command) => rank(command) === wanted)).slice(0, MOST_OFFERED);
}

/** What a command answers that is meant for a tool. To whoever clicked it says nothing. */
const isData = (says: string): boolean => says.startsWith('{') || says.startsWith('[');

/**
 * The menu for whoever works on the game: pages with buttons, boxes, lists and sliders at the side of the game, in the Engine's developer shell. The game
 * says what is on each page (`RustyWorlds.Developing.DeveloperPage`), so a new one needs nothing here. Everything on it is a command.
 */
export function mountDeveloperMenu<Panel = never>(root: HTMLElement, options: DeveloperMenuOptions<Panel>): DeveloperMenu {
  const document = root.ownerDocument;
  const { link } = options;
  const history: { entries: readonly string[] } = { entries: [] };
  // Whoever opens it again finds the page they had.
  let page = '';
  let shell: MenuShell | null = null;
  let deciding: Promise<void> | null = null;
  let keys = false, disposed = false;
  // Whether what was done last was done with the mouse.
  let byMouse = false;

  const make = <Tag extends keyof HTMLElementTagNameMap>(tag: Tag, name = '', text = ''): HTMLElementTagNameMap[Tag] => {
    const made = document.createElement(tag);
    if (name !== '') made.className = `worlds-developer__${name}`;
    if (text !== '') made.textContent = text;
    return made;
  };
  const button = (label: string, act: () => void): HTMLButtonElement => {
    const made = make('button', '', label);
    made.type = 'button';
    made.addEventListener('click', act);
    return made;
  };

  const style = make('style');
  style.textContent = STYLE;
  const host = make('div');
  host.className = 'worlds-developer';
  host.setAttribute('data-rusty-ui-interactive', '');
  host.tabIndex = -1;
  host.hidden = true;
  const note = make('p', 'note');
  note.setAttribute('role', 'status');
  note.hidden = true;
  // For whoever has only the mouse in hand. Once the game has the pointer nobody could click on it.
  const opener = button('Developer', () => void toggle());
  opener.className = 'worlds-developer__opener';
  opener.setAttribute('data-rusty-ui-interactive', '');
  opener.hidden = true;
  let takesCommands = false;
  let asking: ReturnType<typeof setTimeout> | undefined;
  const offer = (): void => { opener.hidden = !takesCommands || shell?.isOpen === true || document.pointerLockElement != null; };
  root.append(style, opener, host, note);

  /** Gives a command. The game's script says of a developer's that it was given, for it is no longer only a player's game. */
  async function give(command: string): Promise<CommandResult> {
    try {
      if (isDeveloper(command) && !/^(words|menu)\./.test(command)) await link.execute(`words.developer ${quoted(command)}`);
      return await link.execute(command);
    } catch (problem: unknown) {
      return { succeeded: false, message: problem instanceof Error ? problem.message : String(problem) };
    }
  }

  function mountPages(slot: HTMLElement): Mounted {
    const menu = make('div', 'menu'), tabs = make('nav', 'tabs'), lines = make('div', 'page'), answer = make('pre', 'answer');
    answer.setAttribute('role', 'status');
    menu.append(tabs, lines, answer);
    slot.append(menu);
    let gone = false, tabsAre = '', shown = '', asked = 0;
    let timer: ReturnType<typeof setTimeout> | undefined;
    let rows = new Map<string, { readonly element: HTMLElement; update(line: Line): void }>();

    const run = async (command: string): Promise<void> => {
      const { succeeded, message } = await give(command);
      if (gone) return;
      answer.classList.toggle('wrong', !succeeded);
      answer.textContent = succeeded && isData(message) ? 'Done.' : message;
      await look();
    };

    const choicesIn = (into: HTMLElement): ((choices: readonly Choice[], now?: string | null) => void) => {
      let buttons: { readonly element: HTMLButtonElement; readonly label: string }[] = [], commands: readonly string[] = [];
      return (choices, now = null) => {
        commands = choices.map((one) => one.command);
        if (choices.map((one) => one.label).join('\n') !== buttons.map((one) => one.label).join('\n')) {
          buttons = choices.map(({ label }, i) => ({ label, element: button(label, () => void run(commands[i] ?? '')) }));
          into.replaceChildren(...buttons.map((one) => one.element));
        }
        for (const { label, element } of buttons) element.classList.toggle('now', label === now);
      };
    };

    const makers: { readonly [Kind in Line['kind']]: () => { element: HTMLElement; update(line: LineOf<Kind>): void } } = {
      says: () => words('says'),
      under: () => words('under'),
      panel: () => {
        const element = make('section', 'panel'), title = make('h3', 'panel-title'), body = make('div', 'panel-body');
        element.append(title, body);
        let shownLines = '';
        return {
          element,
          update(line) {
            title.textContent = line.text;
            const next = JSON.stringify(line.lines);
            if (next === shownLines) return;
            shownLines = next;
            body.replaceChildren(...line.lines.map((one) => make('p', 'panel-line', one)));
          },
        };
      },
      picture: () => {
        // As an image nothing in it can do anything.
        const element = make('img', 'picture');
        let drawn = '';
        return {
          element,
          update(line) {
            element.alt = line.text;
            if (line.svg === drawn) return;
            drawn = line.svg;
            element.src = `data:image/svg+xml;charset=utf-8,${encodeURIComponent(line.svg)}`;
          },
        };
      },
      button: () => {
        let command = '';
        const element = button('', () => void run(command));
        return {
          element,
          update(line) {
            command = line.command;
            element.textContent = line.text;
            element.disabled = line.whyNot !== null;
            element.title = line.whyNot ?? line.hint ?? '';
          },
        };
      },
      switch: () => {
        const element = make('label', 'switch'), box = make('input'), name = make('span'), hint = make('span', 'hint');
        box.type = 'checkbox';
        element.append(box, name, hint);
        let now: LineOf<'switch'> | null = null, sending = 0;
        box.addEventListener('change', () => {
          if (now === null) return;
          sending++;
          // However it went, the next look says how it is.
          void run(box.checked ? now.on : now.off).finally(() => { sending--; void look(); });
        });
        return {
          element,
          update(line) {
            now = line;
            name.textContent = line.text;
            hint.textContent = line.hint ?? '';
            if (sending === 0) box.checked = line.isOn;
          },
        };
      },
      choice: () => {
        const element = make('div', 'choice'), name = make('span'), does = make('div', 'does'), show = choicesIn(does);
        element.append(name, does);
        return { element, update(line) { name.textContent = line.text; show(line.choices, line.now); } };
      },
      slider: () => {
        const element = make('label', 'slider'), name = make('span'), bar = make('input'), says = make('span');
        bar.type = 'range';
        element.append(name, bar, says);
        let command = '', unit = '', held = false;
        const say = (): void => { says.textContent = `${bar.value}${unit === '' ? '' : ` ${unit}`}`; };
        bar.addEventListener('input', () => { held = true; say(); });
        bar.addEventListener('change', () => void run(command.replaceAll('{value}', bar.value)).finally(() => { held = false; void look(); }));
        return {
          element,
          update(line) {
            ({ command, unit } = line);
            name.textContent = line.text;
            // Whoever drags it isn't pulled back to where it was.
            if (held) return;
            bar.min = String(line.least);
            bar.max = String(line.most);
            bar.step = String(line.step);
            bar.value = String(line.value);
            say();
          },
        };
      },
      ask: () => {
        const element = make('label', 'ask'), name = make('span'), text = make('input');
        let command = '', numbers = false;
        const send = (): void => {
          const typed = text.value.trim();
          if (typed !== '') void run(command.replaceAll('{value}', () => numbers ? typed : quoted(typed)));
        };
        text.type = 'text';
        text.addEventListener('keydown', (event) => { if (event.key === 'Enter') send(); });
        element.append(name, text, button('Do it', send));
        return {
          element,
          update(line) {
            ({ command, numbers } = line);
            name.textContent = line.text;
            text.placeholder = line.hint ?? '';
            text.title = line.hint ?? '';
          },
        };
      },
      row: () => {
        const element = make('div', 'row'), title = make('span', 'title'), does = make('div', 'does'), about = make('span', 'about'), show = choicesIn(does);
        element.append(title, does, about);
        return {
          element,
          update(line) {
            title.textContent = line.text;
            about.textContent = line.about;
            about.title = line.about;
            element.classList.toggle('now', line.isNow);
            show(line.choices);
          },
        };
      },
    };

    function words(name: string): { element: HTMLElement; update(line: Line): void } {
      const element = make('p', name);
      return { element, update(line) { element.textContent = line.text; } };
    }

    function show(facts: Facts): void {
      const tabsNow = JSON.stringify([facts.pages, facts.page]);
      if (tabsNow !== tabsAre) {
        tabsAre = tabsNow;
        tabs.replaceChildren(...facts.pages.map(({ name, title }) => {
          const tab = button(title, () => { page = name; void look(); });
          tab.classList.toggle('now', name === facts.page);
          return tab;
        }));
      }
      if (facts.page !== shown) {
        shown = facts.page ?? '';
        rows = new Map();
        lines.replaceChildren();
        lines.scrollTop = 0;
      }
      // Each line keeps its element for as long as it is there, so that a click that has begun counts, and nobody loses what they type.
      const next: typeof rows = new Map(), times = new Map<string, number>();
      for (const line of facts.lines) {
        // What a page says changes, and stays the same line.
        const kind = line.kind === 'says' || line.kind === 'panel' ? line.kind : `${line.kind} ${line.text}`, time = times.get(kind) ?? 0, key = `${kind} ${time}`;
        times.set(kind, time + 1);
        const row = rows.get(key) ?? (makers[line.kind] as () => { element: HTMLElement; update(line: Line): void })();
        row.update(line);
        next.set(key, row);
      }
      // None that stays is taken out for it, or whoever types in one would lose the cursor.
      for (const [key, { element }] of rows) if (!next.has(key)) element.remove();
      let at = 0;
      for (const { element } of next.values()) {
        const there = lines.children[at++] ?? null;
        if (there !== element) lines.insertBefore(element, there);
      }
      rows = next;
    }

    async function look(): Promise<void> {
      clearTimeout(timer);
      // An answer that another look has overtaken is out of date.
      const mine = ++asked;
      if (!slot.hidden) {
        const seen = await give(`menu.data ${quoted(page)}`);
        if (gone || mine !== asked) return;
        if (seen.succeeded) show(JSON.parse(seen.message) as Facts);
        else {
          answer.classList.toggle('wrong', true);
          answer.textContent = seen.message;
        }
      }
      if (gone) return;
      clearTimeout(timer);
      timer = setTimeout(() => void look(), LOOK_MS);
    }

    void look();
    return { dispose() { gone = true; clearTimeout(timer); slot.replaceChildren(); } };
  }

  // Whoever turns to the console finds the cursor in its line.
  let consoleSlot: HTMLElement | null = null, atConsole = false, toTheLine = (): void => {};
  function followConsole(): void {
    const now = consoleSlot?.hidden === false;
    if (now && !atConsole) toTheLine();
    atConsole = now;
  }
  // The shell has shown another tab by the time its click comes up here.
  host.addEventListener('click', followConsole);

  function mountConsole(slot: HTMLElement): Mounted {
    const inside = make('div', 'console');
    slot.append(inside);
    let gone = false, mounted: Awaited<ReturnType<MountPanel>> | null = null, wanted = false;
    const commands = link.catalog().then((catalog) => catalog.commands);
    consoleSlot = slot;
    toTheLine = () => {
      wanted = true;
      mounted?.focus();
    };
    void options.mountConsole(inside, {
      enabled: true, transport: { catalog: (signal) => link.catalog(signal), execute: give }, presentation: 'inline', history, sendWhileRunning: true, compact: true,
      suggest: async (line) => fitting(await commands, line).map((command) => commandOffered(command, line)),
    }).then((console) => {
      if (gone) console.dispose();
      else mounted = console;
      if (wanted && !gone) console.focus();
    }, (problem: unknown) => { inside.textContent = String(problem); });
    return {
      dispose() {
        gone = true;
        consoleSlot = null;
        atConsole = false;
        mounted?.dispose();
        slot.replaceChildren();
      },
    };
  }

  /** Every command there is, with what it does. One that takes nothing can be given here. */
  function mountCommands(slot: HTMLElement): Mounted {
    const all = make('div', 'menu'), inside = make('div', 'commands'), search = make('input'), count = make('span', 'hint'), list = make('div', 'page'), answer = make('pre', 'answer');
    search.type = 'search';
    search.placeholder = 'Search by name or by what it does';
    search.setAttribute('aria-label', 'Search the commands');
    all.style.gridTemplateColumns = 'minmax(0, 1fr)';
    inside.append(search, count, list);
    all.append(inside, answer);
    slot.append(all);
    let rows: { readonly words: string; readonly element: HTMLElement }[] = [];
    const show = (): void => {
      const words = search.value.toLowerCase().split(/\s+/).filter((word) => word !== '');
      let found = 0;
      for (const { words: has, element } of rows) {
        element.hidden = !words.every((word) => has.includes(word));
        element.style.display = element.hidden ? 'none' : '';
        if (!element.hidden) found++;
      }
      count.textContent = `${found} of ${rows.length}`;
    };
    search.addEventListener('input', show);
    void link.catalog().then(({ commands }) => {
      rows = [...commands].sort((one, other) => one.name.localeCompare(other.name)).map(({ name, description, parameters }) => {
        const element = make('div', 'row'), does = make('div', 'does');
        if (parameters.length === 0) does.append(button('Run', () => void give(name).then(({ succeeded, message }) => {
          answer.classList.toggle('wrong', !succeeded);
          answer.textContent = message;
        })));
        element.append(make('span', 'title', [name, ...parameters.map((one) => `<${one.name}>`)].join(' ')), does, make('span', 'about', description));
        return { words: `${name} ${description}`.toLowerCase(), element };
      });
      list.replaceChildren(...rows.map((row) => row.element));
      show();
    }, (problem: unknown) => { count.textContent = String(problem); });
    return { dispose() { slot.replaceChildren(); } };
  }

  function takeKeys(): void {
    if (keys) return;
    keys = true;
    options.leaveGame();
  }

  function giveBackKeys(clicked: boolean): void {
    if (!keys) return;
    keys = false;
    options.focusGame(clicked);
  }

  const isIn = (what: EventTarget | null): boolean => host.contains(what as Node | null);
  const isOnScreen = (what: EventTarget | null): boolean => (what as Element | null)?.closest('[data-rusty-ui-interactive]') != null;
  /** Whether that is part of another screen over the game, such as the options menu or the line to type in. */
  const isElsewhere = (what: EventTarget | null): boolean => !isIn(what) && isOnScreen(what);
  // While the page has the keys the game doesn't take a click. It gets them before it hears of the click, and takes the pointer with it.
  const onPointerDown = (event: Event): void => {
    if (shell?.isOpen !== true) return;
    byMouse = true;
    if (isIn(event.target)) takeKeys();
    else if (!isOnScreen(event.target)) giveBackKeys(true);
  };
  document.addEventListener('pointerdown', onPointerDown, true);
  // The page may have the cursor nowhere, such as after a click on something that went away. Its Escape is the menu's all the same.
  const onKeyDown = (event: KeyboardEvent): void => {
    byMouse = false;
    if (event.key !== 'Escape' || event.repeat || event.defaultPrevented || !keys || shell?.isOpen !== true || isElsewhere(event.target)) return;
    event.preventDefault();
    event.stopPropagation();
    shell.close();
  };
  document.addEventListener('keydown', onKeyDown, true);
  document.addEventListener('pointerlockchange', offer);
  // What is typed here is no key of the game, nor of anything else on its page.
  host.addEventListener('keydown', (event) => event.stopPropagation());

  /** Why the game has no menu, or null. */
  function whyNot(): Promise<string | null> {
    return link.catalog().then(({ available, commands }) => available && commands.some((one) => one.name === 'menu.data') ? null : 'the game takes no commands', (problem: unknown) => problem instanceof Error ? problem.message : String(problem));
  }

  /** Shows the button once the game takes commands. Whoever plays it as it is given to players never sees one. */
  async function ask(left: number): Promise<void> {
    takesCommands = await whyNot() === null;
    if (disposed) return;
    offer();
    if (!takesCommands && left > 1) asking = setTimeout(() => void ask(left - 1), ASKS_MS);
  }
  void ask(ASKS);

  async function open(): Promise<void> {
    const refused = await whyNot();
    if (disposed) return;
    note.hidden = refused === null;
    if (refused !== null) {
      note.textContent = `The developer menu needs a game that was started with --live-debug: ${refused}.`;
      setTimeout(() => { note.hidden = true; }, 6000);
      return;
    }
    shell ??= options.mountShell(host, {
      presentation: 'tabs',
      side: 'right',
      transport: link,
      onClose: () => {
        host.hidden = true;
        // After a click the pointer stays free, for the button. The next click into the game takes it.
        giveBackKeys(byMouse);
        offer();
      },
      panels: [
        { kind: 'product', title: 'Menu', mount: mountPages },
        { kind: 'product', title: 'Console', mount: mountConsole },
        { kind: 'product', title: 'Commands', mount: mountCommands },
        ...(options.panels ?? []),
      ],
    });
    // Said first: the game lets go of the pointer as the page takes the focus.
    takeKeys();
    host.hidden = false;
    await shell.open();
    offer();
    host.focus();
    followConsole();
  }

  function toggle(): Promise<void> {
    if (shell?.isOpen === true) {
      if (keys && !isElsewhere(document.activeElement)) shell.close();
      else {
        takeKeys();
        host.focus();
      }
      return Promise.resolve();
    }
    return deciding ??= open().finally(() => { deciding = null; });
  }

  return {
    toggle,
    isOpen: () => shell?.isOpen === true,
    close() {
      if (shell?.isOpen !== true) return false;
      byMouse = false;
      shell.close();
      return true;
    },
    hasKeys: () => keys,
    takesBack() {
      if (!keys || shell?.isOpen !== true) return false;
      host.focus();
      return true;
    },
    dispose() {
      disposed = true;
      document.removeEventListener('pointerdown', onPointerDown, true);
      document.removeEventListener('keydown', onKeyDown, true);
      document.removeEventListener('pointerlockchange', offer);
      clearTimeout(asking);
      shell?.dispose();
      style.remove();
      opener.remove();
      host.remove();
      note.remove();
    },
  };
}
