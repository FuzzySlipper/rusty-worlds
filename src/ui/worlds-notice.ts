/** What `RustyWorlds.Presentation.SampleNotice` publishes. */
export interface WorldsNoticeFacts {
  readonly version: string;
  readonly greeting: string;
}

/** Fixed text of this file, so a page shows which copy of it the game compiled. */
export const NOTICE_TITLE = 'Rusty Worlds';

/**
 * A small notice naming the Worlds version a game is running. It exists to show that the package's TypeScript and its
 * C# both reached the game, and goes when the first real control arrives.
 */
export function worldsNotice(document: Document): { readonly element: HTMLElement; show(facts: WorldsNoticeFacts): void } {
  const element = document.createElement('div');
  element.className = 'worlds-notice';
  return {
    element,
    show(facts) {
      element.textContent = `${NOTICE_TITLE} ${facts.version}: ${facts.greeting}`;
    },
  };
}
