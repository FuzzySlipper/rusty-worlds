/**
 * What the scene `night` shows beside its words: a mark at the edge of the picture on the side from which somebody is getting uneasy about
 * the player, how much each has taken in over their heads, and lines that say why and who knows what. The game decides everything. This
 * draws what it publishes.
 */

interface NightFacts {
  readonly scene: 'night';
  /** For each: how far to the right they are in degrees, how much they have taken in in percent, and how it stands with them. Between two stands '|'. */
  readonly marks: string;
  /** For each: who, how much in percent, how it stands, and where it goes: from the middle to the right and up, in half heights. */
  readonly heads: string;
  readonly lines: string;
}

const STYLE = `
  .night[hidden], .night [hidden] { display: none !important; }
  .night { position: fixed; inset: 0; pointer-events: none; color: #f2eee4; font: max(14px, 1.3vh)/1.45 system-ui, sans-serif; --unaware: #cfd6dc; --uneasy: #f0b441; --knows: #f0523a; }
  .night .unaware { --how: var(--unaware); } .night .uneasy { --how: var(--uneasy); } .night .knows { --how: var(--knows); }
  .night__mark { position: absolute; left: 50%; top: 50%; width: 0; height: 0; transform: rotate(var(--to)); }
  .night__mark i { position: absolute; left: -7vh; top: -39vh; width: 14vh; height: 1.5vh; border-radius: 50% 50% 0 0; background: rgb(20 22 26 / 55%); overflow: hidden; }
  .night__mark i::before { content: ''; position: absolute; inset: 0; margin: auto; width: var(--much); background: var(--how); }
  .night__mark b { position: absolute; left: -1em; top: calc(-39vh - 1.5em); width: 2em; text-align: center; font-size: 2.4vh; color: var(--how); text-shadow: 0 0 4px #000; transform: rotate(calc(-1 * var(--to))); }
  .night__head { position: absolute; transform: translate(-50%, -100%); min-width: 7em; padding: 1px 8px 4px; text-align: center; background: rgb(20 22 26 / 80%); border-radius: 4px; }
  .night__head i { display: block; height: 5px; background: linear-gradient(90deg, var(--how) var(--much), #4b5563 0); border-radius: 2px; }
  .night__lines { position: absolute; right: 28px; top: 4.5em; width: min(38em, 44vw); max-height: 70vh; overflow: hidden; margin: 0; padding: 8px 12px; box-sizing: border-box; white-space: pre-wrap; background: rgb(20 22 26 / 85%); border: 1px solid #4b5563; border-radius: 6px; }
`;

const SAYS: Readonly<Record<string, string>> = { unaware: '', uneasy: '?', knows: '!' };

export function mountNight(root: HTMLElement): { show(panel: string): void; dispose(): void } {
  const document = root.ownerDocument;
  const night = document.createElement('div');
  night.className = 'night';
  night.hidden = true;
  const style = document.createElement('style');
  style.textContent = STYLE;
  const marks = document.createElement('div'), heads = document.createElement('div'), lines = document.createElement('p');
  lines.className = 'night__lines';
  night.append(style, marks, heads, lines);
  root.append(night);
  const each = (all: string): string[][] => all === '' ? [] : all.split('|').map((one) => one.split(' '));
  let shown = '';

  return {
    show(panel) {
      if (panel === shown) return;
      shown = panel;
      night.hidden = panel === '';
      if (panel === '') return;
      const facts = JSON.parse(panel) as NightFacts;
      marks.replaceChildren(...each(facts.marks).map(([right = '0', much = '0', how = 'unaware']) => {
        const mark = document.createElement('div'), bar = document.createElement('i'), says = document.createElement('b');
        mark.className = `night__mark ${how}`;
        mark.style.setProperty('--to', `${right}deg`);
        mark.style.setProperty('--much', `${much}%`);
        says.textContent = SAYS[how] ?? '';
        mark.append(bar, says);
        return mark;
      }));
      heads.replaceChildren(...each(facts.heads).map(([who = '', much = '0', how = 'unaware', right = '0', up = '0']) => {
        const head = document.createElement('div'), bar = document.createElement('i');
        head.className = `night__head ${how}`;
        head.style.left = `calc(50% + ${Number(right) * 50}vh)`;
        head.style.top = `${50 - Number(up) * 50}%`;
        head.style.setProperty('--much', `${much}%`);
        head.append(`${who}: ${how}`, bar);
        return head;
      }));
      lines.hidden = facts.lines === '';
      lines.textContent = facts.lines;
    },
    dispose() { night.remove(); },
  };
}
