/**
 * A small menu with tabs, in which the pack is one of them, as in a game that has a menu of its own. It is there to try that out: the developer
 * menu's page "The goods" switches it on. The game knows nothing of the tabs. It opens and closes the pack as one of them comes and goes.
 */
import { mountPack, type PackFacts, type PackOptions } from './worlds/worlds-pack.js';

const STYLE = `
  .tabbed[hidden], .tabbed [hidden] { display: none !important; }
  .tabbed { position: fixed; inset: 0; pointer-events: auto; background: rgb(8 12 16 / .55); color: #f2eee4; font: max(15px, 1.4vh)/1.4 system-ui, sans-serif; cursor: default; }
  .tabbed .panel { position: absolute; left: 50%; top: 50%; transform: translate(-50%, -50%); width: min(54em, 94vw); height: min(56em, 92vh); display: flex; flex-direction: column; overflow: hidden; box-sizing: border-box; padding: 14px 18px; background: rgb(24 20 16 / .97); border: 2px solid #8a6a3a; border-radius: 10px; }
  .tabbed .tabs { display: flex; gap: 6px; border-bottom: 2px solid #8a6a3a; }
  .tabbed .tab { padding: 6px 16px; border-radius: 6px 6px 0 0; background: #3a3026; cursor: pointer; }
  .tabbed .tab.now { background: #8a6a3a; }
  .tabbed .leaves { margin-left: auto; background: none; }
  .tabbed .page { flex: 1; min-height: 0; overflow: auto; padding-top: 12px; white-space: pre-line; }
`;

export interface Tabbed {
  /** What the pack shows, or null while it is closed, and what stands on the other tab. */
  show(facts: PackFacts | null, about: string): void;
  /** Steps back in the pack tab (letting go of what is carried first), or closes the menu. False when closed. */
  back(): boolean;
  dispose(): void;
}

export function mountTabbed(root: HTMLElement, options: { readonly ask: PackOptions['ask']; readonly opened: (open: boolean) => void }): Tabbed {
  const document = root.ownerDocument;
  const make = (className: string, parent: HTMLElement): HTMLElement => {
    const element = document.createElement('div');
    element.className = className;
    parent.append(element);
    return element;
  };
  const menu = document.createElement('div');
  menu.className = 'tabbed';
  menu.hidden = true;
  menu.setAttribute('role', 'dialog');
  menu.setAttribute('data-rusty-ui-interactive', '');
  const style = document.createElement('style');
  style.textContent = STYLE;
  menu.append(style);
  const panel = make('panel', menu), tabs = make('tabs', panel);
  const tab = (words: string, act: () => void, more = ''): HTMLElement => {
    const made = make(`tab ${more}`, tabs);
    made.textContent = words;
    made.setAttribute('role', 'button');
    made.addEventListener('click', act);
    return made;
  };
  let onPack = false;
  const open = (): void => {
    const is = onPack || other.classList.contains('now');
    if (menu.hidden === !is) return;
    menu.hidden = !is;
    options.opened(is);
  };
  const forPack = tab('Your pack', () => pack.open());
  const other = tab('Where you are', () => {
    other.classList.toggle('now', true);
    pack.close();
  });
  tab('Close', () => {
    other.classList.toggle('now', false);
    if (onPack) pack.close();
    open();
  }, 'leaves');
  const page = make('page', panel), words = make('words', page);
  const pack = mountPack(page, { ask: options.ask, inside: true });
  // Nothing in it takes the keys from the game.
  menu.addEventListener('mousedown', (event) => event.preventDefault());
  root.append(menu);

  return {
    show(facts, about) {
      onPack = facts !== null;
      if (onPack) other.classList.toggle('now', false);
      forPack.classList.toggle('now', onPack);
      words.hidden = onPack;
      if (words.textContent !== about) words.textContent = about;
      pack.show(facts);
      open();
    },
    back() {
      if (onPack) return pack.back();
      if (!other.classList.contains('now')) return false;
      other.classList.toggle('now', false);
      open();
      return true;
    },
    dispose() {
      pack.dispose();
      menu.remove();
    },
  };
}
