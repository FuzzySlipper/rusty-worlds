/** What `RustyWorlds.Presentation.TalkPage` publishes, or null while no conversation is open. */
export interface TalkTopicFacts {
  readonly id: string;
  readonly label: string;
  readonly words: string;
  readonly whyNot: string;
  readonly asked: boolean;
}

export interface TalkFacts {
  readonly who: string;
  readonly title: string;
  readonly chosen: number;
  readonly topics: readonly TalkTopicFacts[];
  readonly said: string;
  readonly keys: string;
}

export interface TalkRequest {
  readonly act: 'choose' | 'point' | 'back' | 'close';
  readonly who?: string;
  readonly line?: number;
  readonly id?: string;
  readonly words?: string;
}

export interface TalkOptions {
  /** Asks the game: `(data) => context.intents?.claim(TALK_INTENT, { kind: 'product-payload', contract: TALK_CONTRACT, data })`. */
  readonly ask: (request: TalkRequest) => void;
  /** Told when a conversation opens and closes, so the pointer is free while it is shown. */
  readonly opened?: (open: boolean) => void;
  /** Scrolls the lower-left text log when the player presses PageUp / PageDown while talking. */
  readonly scrollLog?: (lines: number) => void;
  /** True while a higher modal (options menu, typing line, developer menu) has the keyboard. */
  readonly busy?: () => boolean;
  readonly labels?: Partial<{ readonly leave: string; readonly asked: string }>;
}

export interface MountedTalk {
  readonly element: HTMLElement;
  show(facts: TalkFacts | null): void;
  back(): boolean;
  dispose(): void;
}

export const TALK_INTENT = 'worlds.talk';
export const TALK_CONTRACT = 'worlds.talk.v1';

/**
 * Draws the questions of an open conversation (`TalkView`) in one compact panel beside the lower-left text log.
 * Questions stay in stable order across answers, disabled topics remain reachable with their reason, and every question
 * can be chosen by mouse click, number key (1–9), arrow keys + Enter/Space/E, or controller.
 *
 * Elements stay the same DOM nodes across redraws so clicks in progress are never lost.
 */
export function mountTalk(root: HTMLElement, options: TalkOptions): MountedTalk {
  const document = root.ownerDocument;
  const labels = { leave: 'Leave', asked: '✓', ...options.labels };
  const make = <K extends keyof HTMLElementTagNameMap>(tag: K, className: string, parent?: HTMLElement): HTMLElementTagNameMap[K] => {
    const made = document.createElement(tag);
    made.className = className;
    parent?.append(made);
    return made;
  };

  // Does not cover the lower-left text panel so the player can scroll and re-read earlier answers while talking.
  const element = make('section', 'worlds-talk');
  element.setAttribute('role', 'dialog');
  element.setAttribute('data-rusty-ui-interactive', '');
  element.hidden = true;
  Object.assign(element.style, { pointerEvents: 'auto', userSelect: 'none' });

  const head = make('header', 'head', element);
  const title = make('h2', 'title', head);
  const leaveBtn = make('div', 'button leave', head);
  leaveBtn.setAttribute('role', 'button');
  leaveBtn.textContent = labels.leave;
  leaveBtn.addEventListener('click', () => options.ask({ act: 'close' }));

  const list = make('div', 'topics', element);
  list.setAttribute('role', 'listbox');
  const said = make('p', 'said', element);
  said.setAttribute('role', 'status');
  const keys = make('p', 'keys', element);
  root.append(element);

  interface Row {
    readonly element: HTMLElement;
    readonly badge: HTMLElement;
    readonly text: HTMLElement;
    readonly mark: HTMLElement;
    readonly why: HTMLElement;
  }

  const rows: Row[] = [];
  let facts: TalkFacts | null = null;

  const set = (part: HTMLElement, text: string): void => {
    if (part.textContent !== text) part.textContent = text;
  };

  const makeRow = (index: number): Row => {
    const whole = make('div', 'topic', list);
    whole.setAttribute('role', 'option');
    const badge = make('span', 'number', whole);
    const text = make('span', 'text', whole);
    const mark = make('span', 'asked-mark', whole);
    const why = make('span', 'why', whole);
    whole.addEventListener('mousedown', (event) => event.preventDefault());
    whole.addEventListener('click', () => {
      const topic = facts?.topics[index];
      if (!facts || !topic) return;
      options.ask({ act: 'choose', who: facts.who, line: index, id: topic.id, words: topic.words });
    });
    return { element: whole, badge, text, mark, why };
  };

  const onDown = (event: PointerEvent): void => {
    event.preventDefault();
    if (event.button === 2) options.ask({ act: 'back' });
  };
  const onMenu = (event: Event): void => event.preventDefault();
  const onKeyDown = (event: KeyboardEvent): void => {
    if (facts === null || event.defaultPrevented || options.busy?.() === true) return;
    const tag = (event.target as { readonly tagName?: string } | null)?.tagName?.toUpperCase();
    if (tag === 'INPUT' || tag === 'TEXTAREA') return;
    if (event.key === 'PageUp') {
      event.preventDefault();
      options.scrollLog?.(-5);
      return;
    }
    if (event.key === 'PageDown') {
      event.preventDefault();
      options.scrollLog?.(5);
      return;
    }
    if (event.repeat) return;
    if (event.key === 'Enter') {
      const topic = facts.topics[facts.chosen];
      if (topic === undefined) return;
      event.preventDefault();
      event.stopPropagation();
      options.ask({ act: 'choose', who: facts.who, line: facts.chosen, id: topic.id, words: topic.words });
    }
  };

  element.addEventListener('pointerdown', onDown);
  element.addEventListener('mousedown', onMenu);
  element.addEventListener('contextmenu', onMenu);
  document.addEventListener('keydown', onKeyDown, true);

  return {
    element,
    show(now) {
      const was = facts !== null;
      facts = now;
      element.hidden = now === null;
      if (now === null) {
        if (was) options.opened?.(false);
        return;
      }
      element.setAttribute('aria-label', `Talking to ${now.title}`);
      set(title, now.title);
      while (rows.length > now.topics.length) rows.pop()!.element.remove();
      now.topics.forEach((topic, index) => {
        const row = rows[index] ?? (() => {
          const made = makeRow(index);
          rows.push(made);
          return made;
        })();
        set(row.badge, topic.label);
        row.badge.hidden = topic.label === '';
        set(row.text, topic.words);
        set(row.mark, topic.asked ? labels.asked : '');
        row.mark.hidden = !topic.asked;
        set(row.why, topic.whyNot);
        row.why.hidden = topic.whyNot === '';
        const chosen = index === now.chosen;
        row.element.classList.toggle('chosen', chosen);
        row.element.classList.toggle('cannot', topic.whyNot !== '');
        row.element.classList.toggle('asked', topic.asked);
        row.element.setAttribute('aria-selected', String(chosen));
      });
      set(said, now.said);
      set(keys, now.keys);
      if (!was) options.opened?.(true);
    },
    back() {
      if (facts === null) return false;
      options.ask({ act: 'back' });
      return true;
    },
    dispose() {
      document.removeEventListener('keydown', onKeyDown, true);
      element.remove();
    },
  };
}
