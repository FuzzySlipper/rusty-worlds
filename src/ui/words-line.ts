/** A developer's command, as the Engine's catalogue has it. */
export interface Command {
  readonly name: string;
  readonly description: string;
  readonly parameters: readonly { readonly name: string }[];
}

/** What the Engine's live-debug transport can do, as far as the line needs it. */
export interface CommandLink {
  catalog(signal?: AbortSignal): Promise<Catalog>;
  execute(command: string, signal?: AbortSignal): Promise<CommandResult>;
}

export interface Catalog {
  available: boolean;
  commands: { name: string; description: string; parameters: { name: string; type: string }[] }[];
  /** Why there are more commands than these, when nobody could say which. */
  whyNotAll?: string;
}

export interface CommandResult {
  readonly succeeded: boolean;
  readonly message: string;
}

/** What a page made by `rusty build --web --live-debug` has in place of the host's routes. An Engine that can list the commands has `catalog` as well. */
interface PageDebug {
  execute(command: string): Promise<CommandResult>;
  catalog?(): Promise<Catalog>;
}

/**
 * How commands are given on this page: by the page itself where no host is behind it, as in the browser build, and otherwise by the link to the host.
 * @param host `createLiveDebugHttpTransport()` of `@rusty-engine/live-debug`.
 */
export function linkHere(host: CommandLink): CommandLink {
  const page = (globalThis as { rustyDebug?: PageDebug }).rustyDebug;
  if (page === undefined) return host;
  return {
    execute: (command) => page.execute(command),
    async catalog() {
      if (page.catalog !== undefined) return page.catalog();
      // It can't list them. So the game is asked for the two that the menu and the line to type in need. Neither changes anything.
      const commands: Catalog['commands'] = [];
      for (const [name, question] of [['menu.data', 'menu.data ""'], ['words.type', 'words.since 0']] as const) {
        if ((await page.execute(question)).succeeded) commands.push({ name, description: '', parameters: [{ name: 'line', type: 'string' }] });
      }
      return { available: commands.length > 0, commands, whyNotAll: 'A page in the browser can\'t list its commands yet. The console takes all of them.' };
    },
  };
}

/** One line that is offered, as the Engine's console shows it. */
export interface OfferedLine {
  readonly line: string;
  readonly description: string;
  readonly label?: string;
  readonly refusal?: string;
}

/** `RustyWorlds.Playing.ConsoleEntry`. */
export interface WordsEntry {
  readonly number: number;
  readonly kind: 'typed' | 'answer' | 'told' | 'script' | 'developer';
  readonly says: string;
  readonly to?: number;
  readonly wrong?: boolean;
}

/** `RustyWorlds.Playing.ConsoleState`. */
export interface WordsState {
  readonly open: boolean;
  readonly atTheLine: boolean;
  readonly last: number;
  readonly entries: readonly WordsEntry[];
  readonly doing?: string;
  readonly waits: boolean;
  readonly heldBy?: string;
  readonly busy?: string;
  readonly loads: boolean;
  readonly script?: {
    readonly line: number;
    readonly says: string;
    readonly of: number;
    readonly speed: number;
    readonly rests?: string;
    readonly mark?: number;
    readonly wrong: number;
  };
}

/** How many developer commands are offered after what a player can type. */
const MOST_COMMANDS = 8;

/**
 * The line of `RustyWorlds.Playing.PlayConsole` as a page sees it: it sends what somebody types to the game, which is a
 * player's line unless its first word has a dot, and hands each answer to whoever waits for it.
 *
 * One question goes out at a time. So an answer never comes before the number of the line that it answers.
 */
export class WordsLine {
  readonly #link: CommandLink;
  readonly #show: (state: WordsState, news: readonly WordsEntry[]) => void;
  readonly #waiting = new Map<number, (answer: CommandResult) => void>();
  readonly #own = new Set<number>();
  #turn: Promise<unknown> = Promise.resolve();
  #commands: Catalog['commands'] = [];
  #last = 0;

  /** @param show Told how the console stands after each look, and what is new in it. What was typed with `type` and its answer aren't in that. */
  constructor(link: CommandLink, show: (state: WordsState, news: readonly WordsEntry[]) => void) {
    this.#link = link;
    this.#show = show;
  }

  /** Whether the game takes anything from a page at all. A released game usually doesn't. */
  async available(): Promise<boolean> {
    const catalog = await this.#link.catalog();
    this.#commands = offeredFrom(catalog);
    return catalog.available && catalog.commands.some((command) => command.name === 'words.type');
  }

  open(): Promise<void> {
    return this.#tell('words.open');
  }

  /** Closes it. Whoever still waits for an answer is told what came of their line until now. */
  async close(): Promise<void> {
    await this.#tell('words.close');
    await this.look();
    for (const answer of this.#waiting.values()) answer({ succeeded: false, message: 'The line was closed.' });
    this.#waiting.clear();
  }

  /** Whether the keys belong to the line, or the player has gone back into the game while it stays open. */
  atTheLine(so: boolean): Promise<void> {
    return this.#tell(`words.at-the-line ${String(so)}`);
  }

  goOn(): Promise<void> {
    return this.#tell('words.go-on');
  }

  stop(): Promise<void> {
    return this.#tell('words.stop');
  }

  /** Types a line for a button. It and its answer are shown like everything else that happens. */
  press(line: string): Promise<void> {
    return this.#tell(`words.type ${quoted(line)}`);
  }

  /** Types a line, and answers once it is over. A developer's command is written down as one and then given. */
  async type(line: string): Promise<CommandResult> {
    if (isDeveloper(line)) {
      await this.#tell(`words.developer ${quoted(line)}`);
      return this.#ask(line);
    }
    const typed = await this.#ask(`words.type ${quoted(line)}`);
    if (!typed.succeeded) return typed;
    const { number } = JSON.parse(typed.message) as { readonly number: number };
    this.#own.add(number);
    return new Promise((answer) => this.#waiting.set(number, answer));
  }

  /** What fits what somebody has begun to type: first what a player can do, and then developer commands of that name. */
  async suggest(line: string): Promise<readonly OfferedLine[]> {
    const offered = await this.#ask(`words.offers ${quoted(line)}`);
    if (!offered.succeeded) throw new Error(offered.message);
    const lines = (JSON.parse(offered.message) as readonly { readonly line: string; readonly says: string; readonly refused?: string }[])
      .map((offer): OfferedLine => ({ line: offer.line, description: offer.says, ...(offer.refused === undefined ? {} : { refusal: offer.refused }) }));
    const [word = '', ...rest] = line.trimStart().split(' ');
    if (word.length === 0) return lines;
    const commands = this.#commands
      .filter(({ name }) => !name.startsWith('words.') && (rest.length > 0 ? name === word : name.startsWith(word)))
      .slice(0, MOST_COMMANDS)
      .map((command): OfferedLine => ({ ...commandOffered(command, line), label: 'developer' }));
    return [...lines, ...commands];
  }

  /** Looks how the console stands and what is new. */
  async look(): Promise<WordsState> {
    const seen = await this.#ask(`words.since ${this.#last}`);
    if (!seen.succeeded) throw new Error(seen.message);
    const state = JSON.parse(seen.message) as WordsState;
    if (state.last < this.#last) {
      // The game has been built anew meanwhile, and counts from the beginning again.
      this.#last = 0;
      this.#own.clear();
      for (const answer of this.#waiting.values()) answer({ succeeded: false, message: 'The game began anew before that was done.' });
      this.#waiting.clear();
      return this.look();
    }
    this.#last = state.last;
    const news = state.entries.filter((entry) => {
      const line = entry.kind === 'answer' ? entry.to : entry.number;
      if (line === undefined || !this.#own.has(line)) return true;
      if (entry.kind === 'answer') {
        this.#waiting.get(line)?.({ succeeded: entry.wrong !== true, message: entry.says.length > 0 ? entry.says : 'Done.' });
        this.#waiting.delete(line);
        this.#own.delete(line);
      }
      return false;
    });
    this.#show(state, news);
    return state;
  }

  async #tell(command: string): Promise<void> {
    const result = await this.#ask(command);
    if (!result.succeeded) throw new Error(result.message);
  }

  #ask(command: string): Promise<CommandResult> {
    const asked = this.#turn.then(() => this.#link.execute(command));
    this.#turn = asked.catch(() => undefined);
    return asked;
  }
}

/** What can be offered to whoever types. The two that a page has found by asking say nothing of what else there is. */
export function offeredFrom({ commands, whyNotAll }: Catalog): Catalog['commands'] {
  return whyNotAll === undefined ? commands : [];
}

/** A command as it is offered to whoever typed this much of a line. */
export function commandOffered({ name, description, parameters }: Command, line: string): OfferedLine {
  return {
    // With its arguments begun, the line stays as it is and only says what belongs there.
    line: line.trimStart().includes(' ') ? line : parameters.length > 0 ? `${name} ` : name,
    description: `${parameters.map((one) => `<${one.name}> `).join('')}${description}`,
  };
}

/** Whether a line is a developer's command. They have a dot in their name, and nothing a player types begins with a word that has one. */
export function isDeveloper(line: string): boolean {
  return (line.trim().split(' ')[0] ?? '').includes('.');
}

/** One argument of a command, whatever is in it. */
export function quoted(text: string): string {
  return `"${text.replaceAll('\\', '\\\\').replaceAll('"', '\\"')}"`;
}
