/**
 * What the scene `ring` shows beside its words: the sliders, the look from above at what counted in a blow, a flash and a sound for a hit,
 * and a crosshair that says whether a blow would reach. The game decides everything. This draws what it publishes, and sends what is
 * changed here as commands.
 */

interface Link {
  execute(command: string): Promise<{ readonly succeeded: boolean; readonly message: string }>;
}

interface Sliders {
  refresh(): Promise<void>;
  dispose(): void;
}

export interface RingOptions {
  /** `mountTunablesPanel` of `@rusty-engine/live-debug`. */
  readonly mountSliders: (host: HTMLElement) => Sliders;
  readonly link: Link;
  /** What the scene says at the top, and the help at the bottom. The look from above stands between them. */
  readonly under: HTMLElement;
  readonly over: HTMLElement;
  readonly aim: HTMLElement;
  /** Whether something else has the keys. */
  readonly busy: () => boolean;
  readonly toGame: () => void;
  readonly toPage: () => void;
  /** Closes the look from above without needing `--live-debug`. */
  readonly closeLook?: () => void;
}

/** When, his place and facing, how far it counts, his hand, the tip, your place and the way you look, for a swing the far ends of the blade's line and of its front, how far up your guard is, whether it counts, and how tired it is from 0 to 1, or null if it is one that doesn't tire. */
type Moment = readonly [number, number, number, number, number, number, number, number, number, number, number, number, number, number, number, number, number, number, number | null];

interface Blow {
  readonly number: number;
  readonly who: string;
  /** How it was decided: 'Curve' as the page has it, or one of the comparisons. */
  readonly counts: string;
  readonly wide: number;
  readonly kind: string;
  readonly came: string;
  readonly says: string;
  readonly drawn: number;
  readonly climax: number;
  readonly toSide: number;
  /** Whether it comes round from the side, and counts where the blade is. */
  readonly swings: boolean;
  readonly hitsAt: number;
  readonly warning: number;
  readonly committed: number | null;
  readonly ended: number;
  readonly moments: readonly Moment[];
  /** At each moment: whether you knew about him, how long no shot might hit you yet, and four numbers for each of the others: where, whether you knew about them, and whether they had a blow under way. */
  readonly around: readonly (readonly number[])[];
  /** Where a shot is aimed, and 1 if it is meant to hit you. */
  readonly aimed: readonly [number, number, number] | null;
  readonly guard: Guard;
}

/** Your guard while he struck. The times are those of his blow, and below 0 is before it. */
interface Guard {
  readonly asked: number | null;
  readonly counted: number | null;
  readonly down: number | null;
  readonly covers: number;
  /** In the comparison with Dagger it is a chance, from every side. */
  readonly dice: boolean;
  readonly came: string;
  /** How tired it was at the end of his blow, from 0 to 1, or null if it is one that doesn't tire, and if it stopped it, what that cost and how long it had been up. */
  readonly tired: number | null;
  readonly cost: number | null;
  readonly up: number | null;
  readonly heldBack: string | null;
}

interface RingFacts {
  readonly scene: 'ring';
  readonly looking: boolean;
  readonly reach: boolean;
  readonly revision: number;
  readonly wrong: number;
  readonly sounds: boolean;
  readonly happened: number;
  readonly events: readonly string[];
  /** Where each draws back whom you don't see, in degrees to your right, with a space between. */
  readonly unseen: string;
  /** For each of them a word, how much of it is over in percent, and where it goes: from the middle to the right and up, in half heights. */
  readonly states: string;
  /** What you are at, how much of it is over and your breath in percent, whether you are out of it, how tired your guard is, and what keeps it down. */
  readonly you: string;
  readonly thrown: readonly [number, number, number];
  readonly blow: Blow | null;
}

interface Control {
  readonly id: string;
  readonly label: string;
  readonly kind: string;
  readonly min: number;
  readonly max: number;
  readonly step: number;
  value: number;
}

const STYLE = `
  .ring[hidden], .ring [hidden] { display: none !important; }
  .ring { position: fixed; inset: 0; pointer-events: none; color: #f2eee4; font: 13px/1.45 system-ui, sans-serif; }
  .ring__side { position: absolute; top: 60px; right: 16px; bottom: 16px; width: 430px; max-width: 45vw; display: flex; flex-direction: column; gap: 6px; padding: 10px 12px; box-sizing: border-box; background: rgb(20 22 26 / 88%); border: 1px solid #4b5563; border-radius: 6px; }
  .ring__side.away { opacity: .55; bottom: auto; }
  .ring__side.away .ring__sliders, .ring__side.away .ring__save { display: none; }
  .ring__side p { margin: 0; }
  .ring__sliders { flex: 1 1 auto; min-height: 0; overflow: auto; }
  .ring__save { display: flex; gap: 6px; }
  .ring__save input { flex: 1; min-width: 0; font: inherit; color: inherit; background: #11151a; border: 1px solid #4b5563; border-radius: 4px; padding: 2px 6px; }
  .ring button { font: inherit; color: inherit; background: #2a2f37; border: 1px solid #4b5563; border-radius: 4px; padding: 2px 8px; cursor: pointer; }
  .ring__dial { position: absolute; bottom: 22%; left: 50%; transform: translateX(-50%); margin: 0; padding: 4px 12px; background: rgb(20 22 26 / 80%); border-radius: 4px; font-size: 16px; white-space: nowrap; }
  .ring__above { position: absolute; left: 28px; top: 192px; width: 386px; box-sizing: border-box; display: flex; flex-direction: column; padding: 10px 12px; background: rgb(20 22 26 / 92%); border: 1px solid #4b5563; border-radius: 6px; }
  .ring__above svg { display: block; width: 100%; aspect-ratio: 380 / 400; flex: 0 1 auto; min-height: 120px; }
  .ring__above input { width: 100%; }
  .ring__above p { margin: 4px 0 0; }
  .ring__flash { position: absolute; inset: 0; opacity: 0; background: radial-gradient(ellipse at center, transparent 35%, rgb(190 30 20 / 75%) 100%); }
  .ring__unseen i { position: absolute; left: 50%; top: 50%; width: 0; height: 0; }
  .ring__unseen i::before { content: ''; position: absolute; left: -44px; top: -41vh; width: 88px; height: 16px; border-radius: 50% 50% 0 0; background: #e8542f; }
  .ring__state { position: absolute; transform: translate(-50%, -100%); min-width: 76px; padding: 1px 8px 3px; text-align: center; font-size: 15px; background: rgb(20 22 26 / 80%); border-radius: 4px; }
  .ring__state small { display: block; width: max-content; max-width: 340px; margin: 0 auto; font-size: 13px; line-height: 1.25; white-space: pre-line; color: #dcd6c8; }
  .ring__state small:first-line { font-size: 16px; font-weight: 600; color: #fff; }
  .ring__state small:empty, .ring__state.quiet span, .ring__state.quiet i { display: none; }
  .ring__state i { display: block; height: 3px; background: #d8a657; transform-origin: left; }
  .ring__you { position: absolute; left: 50%; bottom: 34%; transform: translateX(-50%); width: 170px; margin: 0; text-align: center; font-size: 14px; text-shadow: 0 1px 2px #000; }
  .ring__you i { display: block; height: 5px; margin-bottom: 3px; --fresh: color-mix(in srgb, #dcd6c8 var(--tired, 0%), #4fd487); background: linear-gradient(90deg, var(--fresh) var(--breath), rgb(20 22 26 / 80%) 0); border-radius: 3px; }
  .ring__you.winded i { background: linear-gradient(90deg, #d0603a var(--breath), rgb(20 22 26 / 80%) 0); }
  .ring__caught { position: absolute; inset: 0; opacity: 0; }
  .ring__tried { margin: 0; white-space: pre-wrap; }
  .ring__slash { position: absolute; left: 50%; top: 50%; width: 70vmin; height: 10px; margin: -5px 0 0 -35vmin; opacity: 0; border-radius: 5px; background: linear-gradient(90deg, transparent, #ffd9c8); }
`;

const SVG = 'http://www.w3.org/2000/svg';
const MOUSE = 'KeyM';
const ARROWS = ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight'];

export function mountRing(root: HTMLElement, options: RingOptions): { show(panel: string): void; backSliders(): boolean; backLook(): boolean; dispose(): void } {
  const document = root.ownerDocument;
  const { link, aim } = options;
  const make = <K extends keyof HTMLElementTagNameMap>(tag: K, name: string, text = ''): HTMLElementTagNameMap[K] => {
    const element = document.createElement(tag);
    element.className = name;
    element.textContent = text;
    return element;
  };

  const ring = make('div', 'ring');
  ring.hidden = true;
  const style = document.createElement('style');
  style.textContent = STYLE;
  const flash = make('div', 'ring__flash');
  const slash = make('div', 'ring__slash');
  const caught = make('div', 'ring__caught');
  const you = make('p', 'ring__you');
  const breath = document.createElement('i'), doing = document.createElement('span');
  you.append(breath, doing);
  you.hidden = true;
  const unseen = make('div', 'ring__unseen');

  // The sliders.
  const side = make('div', 'ring__side away');
  side.dataset['rustyUiInteractive'] = '';
  const hint = make('p', 'ring__hint');
  const host = make('div', 'ring__sliders');
  const save = make('div', 'ring__save');
  const name = document.createElement('input');
  name.placeholder = 'a name for these values';
  name.maxLength = 40;
  const saves = make('button', '', 'Save');
  const copies = make('button', '', 'Copy');
  copies.title = 'All values as JSON, for a game';
  const tries = make('button', '', 'Try them');
  tries.title = 'A made-up player goes through a hundred of each of his blows';
  save.append(name, saves, copies, tries);
  const said = make('p', 'ring__said ring__tried');
  side.append(hint, host, save, said);

  // One value at a time, by the arrow keys, while one plays.
  const dial = make('p', 'ring__dial');
  dial.hidden = true;

  // The look from above.
  const above = make('div', 'ring__above');
  above.dataset['rustyUiInteractive'] = '';
  above.hidden = true;
  const picture = document.createElementNS(SVG, 'svg');
  picture.setAttribute('viewBox', '-190 -340 380 400');
  const scrub = document.createElement('input');
  scrub.type = 'range';
  scrub.min = '0';
  const when = make('p', '');
  const says = make('p', '');
  const guarded = make('p', '');
  above.append(picture, scrub, when, says, guarded);
  // It stands between what the scene says and the help, however many lines those take, and its picture gives way for them.
  const fits = (): void => {
    const top = Math.max(192, options.under.getBoundingClientRect().bottom + 10);
    above.style.top = `${top}px`;
    above.style.maxHeight = `${Math.max(0, options.over.getBoundingClientRect().top - top - 6)}px`;
  };
  const lines = new ResizeObserver(fits);
  lines.observe(options.under);
  lines.observe(options.over);
  const view = document.defaultView;
  view?.addEventListener('resize', fits);

  const states = make('div', 'ring__states');
  ring.append(style, flash, caught, slash, unseen, states, you, side, dial, above);
  root.append(ring);

  let sliders: Sliders | null = null;
  let facts: RingFacts | null = null;
  let last = '';
  let revision = -1;
  let heard = -1;
  let withMouse = false;
  let drawn = '';

  const send = async (command: string): Promise<string | null> => {
    try {
      const answer = await link.execute(command);
      if (!answer.succeeded) said.textContent = answer.message;
      return answer.succeeded ? answer.message : null;
    } catch {
      said.textContent = 'The game does not answer. It has to be started with --live-debug.';
      return null;
    }
  };

  const tellHint = (): void => {
    hint.textContent = withMouse ? 'M: back into the game' : 'M: sliders with the mouse. Arrow keys: change one while you play';
  };
  const giveMouse = (to: boolean): void => {
    withMouse = to;
    side.classList.toggle('away', !to);
    tellHint();
    void send(`ring.sliders ${to ? 'on' : 'off'}`);
    if (to) {
      dial.hidden = true;
      options.toPage();
      void sliders?.refresh();
    } else options.toGame();
  };
  tellHint();

  saves.addEventListener('click', () => {
    const called = name.value.trim().replace(/[^\p{L}\p{N}_-]+/gu, '-');
    if (called === '') said.textContent = 'Give them a name first.';
    else
      void send(`ring.save ${called}`).then((answer) => {
        if (answer === null) return;
        said.textContent = answer;
        void sliders?.refresh();
      });
  });
  copies.addEventListener('click', () => {
    void send('ring.values').then(async (answer) => {
      if (answer === null) return;
      try {
        await navigator.clipboard.writeText(answer);
        said.textContent = 'Copied.';
      } catch {
        said.textContent = 'The browser does not let the page copy here. The command ring.values shows them.';
      }
    });
  });

  tries.addEventListener('click', () => {
    said.textContent = 'Trying…';
    void send('ring.made-up').then((answer) => {
      if (answer !== null) said.textContent = `Share of blows that hit a made-up player:\n${answer}`;
    });
  });

  // The arrow keys.
  let controls: Control[] = [];
  let chosen = 0;
  let fades = 0;
  const describe = async (): Promise<void> => {
    const answer = await send('tunables.describe');
    if (answer === null) return;
    const page = JSON.parse(answer) as { groups: { controls: Control[] }[] };
    controls = page.groups.flatMap((group) => group.controls);
    chosen = Math.min(chosen, Math.max(0, controls.length - 1));
  };
  const showDial = (): void => {
    const now = controls[chosen];
    if (now === undefined) return;
    const value = now.kind === 'toggle' ? (now.value >= 0.5 ? 'yes' : 'no') : String(Number(now.value.toFixed(3)));
    dial.textContent = `↑↓ ${now.label}   ◂ ${value} ▸`;
    dial.hidden = false;
    clearTimeout(fades);
    fades = setTimeout(() => (dial.hidden = true), 3000) as unknown as number;
  };
  const arrow = async (code: string): Promise<void> => {
    if (controls.length === 0 || dial.hidden) {
      // The first press only shows which one it is.
      await describe();
      showDial();
      return;
    }
    const now = controls[chosen];
    if (now === undefined) return;
    if (code === 'ArrowUp' || code === 'ArrowDown') chosen = (chosen + (code === 'ArrowUp' ? controls.length - 1 : 1)) % controls.length;
    else {
      const to = Math.min(now.max, Math.max(now.min, now.value + (code === 'ArrowRight' ? now.step : -now.step)));
      now.value = Number(to.toFixed(4));
      showDial();
      await send(`tunables.set ${now.id} ${now.value}`);
      return;
    }
    showDial();
  };

  const onKeyDown = (event: KeyboardEvent): void => {
    if (ring.hidden || options.busy() || event.ctrlKey || event.altKey || event.metaKey) return;
    if (event.target instanceof HTMLInputElement && event.target.type !== 'range') return;
    if (event.code === MOUSE && !event.repeat) giveMouse(!withMouse);
    else if (!withMouse && ARROWS.includes(event.code)) void arrow(event.code);
    else return;
    event.preventDefault();
    event.stopPropagation();
  };
  document.addEventListener('keydown', onKeyDown, true);

  // The picture. He is at the bottom and strikes upward, a metre is a hundred units, and it is all as it was at one moment.
  const draw = (blow: Blow): void => {
    const at = blow.moments[Number(scrub.value)];
    if (at === undefined) return;
    const [time, foeX, foeZ, yaw, reaches, handX, handZ, tipX, tipZ, youX, youZ, looks] = at;
    const ahead = [Math.sin(yaw), -Math.cos(yaw)] as const, right = [Math.cos(yaw), Math.sin(yaw)] as const;
    const spot = (x: number, z: number): [number, number] => {
      const dx = x - foeX, dz = z - foeZ;
      return [(dx * right[0] + dz * right[1]) * 100, -(dx * ahead[0] + dz * ahead[1]) * 100];
    };
    const shapes: string[] = [];
    const wide = blow.toSide * 200;
    if (blow.counts === 'AimedAtYou') {
      // Anywhere within 72 degrees of where he faces, and only at the hit point.
      const r = blow.climax * 100, x = r * Math.sin((72 * Math.PI) / 180), y = -r * Math.cos((72 * Math.PI) / 180);
      const last = blow.moments[blow.moments.length - 1] === at;
      shapes.push(`<path d="M0 0 L${-x} ${y} A${r} ${r} 0 0 1 ${x} ${y} Z" fill="#c8402a" fill-opacity="${last ? 0.45 : 0}" stroke="#d8a657" stroke-dasharray="4 4"/>`);
    } else if (blow.kind !== 'Shot' && !blow.swings) shapes.push(`<rect x="${-wide / 2}" y="${-blow.climax * 100}" width="${wide}" height="${blow.climax * 100}" fill="none" stroke="#d8a657" stroke-dasharray="4 4"/>`);
    let side = wide / 2;
    if (blow.swings && blow.counts !== 'AimedAtYou') {
      // Where it has counted and will, faintly, and where it counts now. It goes round with the blade, and its front runs ahead.
      const wedge = (one: Moment, fill: string): string => {
        const [hx, hy] = spot(one[5], one[6]), [ax, ay] = spot(one[12], one[13]), [bx, by] = spot(one[14], one[15]);
        const r = Math.hypot(ax - hx, ay - hy);
        side = Math.max(side, Math.abs(ax), Math.abs(bx));
        return `<path d="M${hx} ${hy} L${ax} ${ay} A${r} ${r} 0 0 ${(ax - hx) * (by - hy) - (ay - hy) * (bx - hx) > 0 ? 1 : 0} ${bx} ${by} Z" ${fill}/>`;
      };
      for (const one of blow.moments) if (one[4] > 0) shapes.push(wedge(one, 'fill="#d8a657" fill-opacity=".05"'));
      if (reaches > 0) shapes.push(wedge(at, 'fill="#c8402a" fill-opacity=".6" stroke="#c8402a"'));
    } else if (reaches > 0 && blow.counts !== 'AimedAtYou') {
      const blade = Math.min(reaches, blow.drawn) * 100;
      shapes.push(`<rect x="${-wide / 2}" y="${-reaches * 100}" width="${wide}" height="${reaches * 100}" fill="#c8402a" fill-opacity=".45"/>`);
      shapes.push(`<rect x="${-wide / 2}" y="${-blade}" width="${wide}" height="${blade}" fill="#c8402a" fill-opacity=".35"/>`);
    }
    const path = blow.moments.map((one) => spot(one[9], one[10]).map((n) => n.toFixed(1)).join(',')).join(' ');
    shapes.push(`<polyline points="${path}" fill="none" stroke="#7fb4d8" stroke-width="2" stroke-opacity=".6"/>`);
    const [hx, hy] = spot(handX, handZ), [tx, ty] = spot(tipX, tipZ), [yx, yy] = spot(youX, youZ);
    const wideness = blow.wide * 100;
    shapes.push(`<circle r="${wideness}" fill="#6b332a"/><circle cy="${-wideness * 0.73}" r="5" fill="#ccA07a"/>`);
    shapes.push(`<line x1="${hx}" y1="${hy}" x2="${tx}" y2="${ty}" stroke="#f2eee4" stroke-width="5" stroke-linecap="round"/>`);
    // What your guard covers, about you: filled where it counts, and only an outline while it is on its way.
    const [height, counts, tired] = [at[16], at[17] === 1, at[18]];
    if (height > 0) {
      const wide = blow.guard.dice ? 180 : Math.min(180, blow.guard.covers), r = 62;
      const end = (degrees: number): string => {
        const to = looks + (degrees * Math.PI) / 180, [x, y] = spot(youX + (Math.sin(to) * r) / 100, youZ - (Math.cos(to) * r) / 100);
        return `${x.toFixed(1)} ${y.toFixed(1)}`;
      };
      // It pales as it tires, like the line of your breath.
      const colour = `color-mix(in srgb, #dcd6c8 ${Math.round((tired ?? 0) * 100)}%, #4fd487)`;
      const look = `style="fill:${colour};stroke:${colour}" fill-opacity="${counts ? 0.45 : 0.08}"${counts ? '' : ' stroke-dasharray="4 4"'}`;
      shapes.push(wide >= 180 ? `<circle cx="${yx}" cy="${yy}" r="${r}" ${look}/>` : `<path d="M${yx} ${yy} L${end(-wide)} A${r} ${r} 0 ${wide > 90 ? 1 : 0} 1 ${end(wide)} Z" ${look}/>`);
    }
    const [lx, ly] = spot(youX + Math.sin(looks) * 0.45, youZ - Math.cos(looks) * 0.45);
    shapes.push(`<line x1="${yx}" y1="${yy}" x2="${lx}" y2="${ly}" stroke="#7fb4d8" stroke-width="3"/>`);
    shapes.push(`<circle cx="${yx}" cy="${yy}" r="30" fill="#40738f" fill-opacity=".6" stroke="#7fb4d8"/><circle cx="${yx}" cy="${yy}" r="4" fill="#fff"/>`);
    // The others, and whom you know about: a full circle for one you do, and a dashed one for one you don't. A bright rim has a blow under way.
    const [knew = 1, pause = 0, ...others] = blow.around[Number(scrub.value)] ?? [];
    // A shot is drawn as far as all of them stand. A blow is near, and whoever stands further off is only at the edge of it.
    const spots: [number, number][] = [[yx, yy]], shot = blow.kind === 'Shot', edge = 380;
    for (let i = 0; i + 3 < others.length; i += 4) {
      const [sx, sy] = spot(others[i] ?? 0, others[i + 1] ?? 0), known = others[i + 2] === 1;
      const off = Math.hypot(sx - yx, sy - yy), near = shot || off <= edge ? 1 : edge / off, ox = yx + (sx - yx) * near, oy = yy + (sy - yy) * near;
      if (near < 1) shapes.push(`<text x="${ox}" y="${oy + 56}" fill="#dcd6c8" font-size="24" text-anchor="middle">${(off / 100).toFixed(0)} m</text>`);
      spots.push([ox, oy]);
      shapes.push(`<circle cx="${ox}" cy="${oy}" r="30" fill="#6b332a" fill-opacity="${known ? 0.9 : 0.15}" stroke="${others[i + 3] === 1 ? '#fadb73' : '#d8a657'}" stroke-width="${others[i + 3] === 1 ? 7 : 2}"${known ? '' : ' stroke-dasharray="6 5"'}/>`);
    }
    if (knew !== 1) shapes.push(`<circle r="${wideness + 9}" fill="none" stroke="#d8a657" stroke-width="3" stroke-dasharray="6 5"/>`);
    // A shot, from where it leaves to where it is aimed: red if it is meant to hit you, and pale and dashed if it is meant to miss.
    if (blow.aimed !== null && blow.committed !== null && time >= blow.committed - 0.0005) {
      const [ax, ay] = spot(blow.aimed[0], blow.aimed[1]), meant = blow.aimed[2] === 1;
      spots.push([ax, ay]);
      shapes.push(`<line x1="0" y1="0" x2="${ax}" y2="${ay}" stroke="${meant ? '#e8542f' : '#dcd6c8'}" stroke-width="4"${meant ? '' : ' stroke-dasharray="12 10"'}/><circle cx="${ax}" cy="${ay}" r="9" fill="none" stroke="${meant ? '#e8542f' : '#dcd6c8'}" stroke-width="4"/>`);
    }
    // As far back as it takes to have all of them in it.
    const far = Math.max(blow.climax * 100, 200, ...spots.map((one) => -one[1])) + 45, half = Math.max(side, 150, ...spots.map((one) => Math.abs(one[0]))) + 45, low = Math.max(50, ...spots.map((one) => one[1] + 70));
    picture.setAttribute('viewBox', `${-half} ${-far} ${half * 2} ${far + low}`);
    picture.style.maxHeight = '36vh';
    picture.innerHTML = shapes.join('');
    const left = blow.hitsAt - time;
    if (shot) {
      const settled = blow.committed !== null && time >= blow.committed - 0.0005 && blow.aimed !== null;
      when.textContent = `${left > 0.0005 ? `${left.toFixed(2)} s before it leaves` : 'It flies'}: ${!settled ? 'he still aims' : blow.aimed?.[2] === 1 ? 'it is meant to hit you' : 'it is meant to miss you'}.${ofTurns(knew, pause)}`;
      return;
    }
    const phase = blow.committed === null || time < blow.committed ? 'he still turns with you' : reaches > 0 ? `it counts ${reaches.toFixed(2)} m far` : 'he has committed himself';
    when.textContent = `${left > 0.0005 ? `${left.toFixed(2)} s before the hit point` : 'The hit point'}: ${phase}${height > 0 ? `. Your guard ${counts ? 'counts' : 'is on its way'}${howTired(tired)}` : ''}.${ofTurns(knew, pause)}`;
  };
  const ofTurns = (knew: number, pause: number): string => `${knew === 1 ? '' : ' You didn\'t know about him.'}${pause > 0 ? ` No shot may hit you for another ${pause.toFixed(1)} s.` : ''}`;
  const howTired = (tired: number | null): string => (tired === null ? ', at the flat cost' : tired <= 0 ? ', and is fresh' : `, ${Math.max(1, Math.round(tired * 100))} percent tired`);
  // When you pressed, from when it counted, how fresh it was, and what was in the way.
  const ofGuard = (blow: Blow): string => {
    const { asked, counted, down, heldBack, tired, cost, up } = blow.guard;
    const by = (at: number): string => (at <= blow.hitsAt ? `${(blow.hitsAt - at).toFixed(2)} s before the hit point` : `${(at - blow.hitsAt).toFixed(2)} s after it`);
    if (asked === null && counted === null) return '';
    return [
      asked === null ? '' : `You asked for your guard ${by(asked)}.`,
      counted === null ? '' : `It counted from ${by(counted)}.`,
      cost === null || up === null ? '' : `It had been up for ${up.toFixed(2)} s${howTired(tired).replace('and is', 'and was')}.`,
      down === null ? '' : `It was down again ${by(down)}.`,
      heldBack === null ? '' : `It was held back: ${heldBack}.`,
    ]
      .filter((one) => one !== '')
      .join(' ');
  };
  scrub.addEventListener('input', () => {
    if (facts?.blow) draw(facts.blow);
  });

  // What one hears. It is made here from noise, so that there is nothing to load.
  let sound: AudioContext | null = null;
  const noise = (seconds: number, from: number, to: number, loud: number): void => {
    try {
      sound ??= new AudioContext();
      const buffer = sound.createBuffer(1, Math.ceil(sound.sampleRate * seconds), sound.sampleRate);
      const samples = buffer.getChannelData(0);
      for (let i = 0; i < samples.length; i++) samples[i] = (Math.random() * 2 - 1) * Math.sin((Math.PI * i) / samples.length);
      const source = sound.createBufferSource(), filter = sound.createBiquadFilter(), gain = sound.createGain();
      source.buffer = buffer;
      filter.type = 'bandpass';
      filter.frequency.setValueAtTime(from, sound.currentTime);
      filter.frequency.exponentialRampToValueAtTime(to, sound.currentTime + seconds);
      gain.gain.value = loud;
      source.connect(filter).connect(gain).connect(sound.destination);
      source.start();
    } catch {
      // Without sound it can be played all the same.
    }
  };
  const clang = (loud: number): void => {
    noise(0.05, 3200, 2400, 1.6 * loud);
    noise(0.22, 5200, 4300, 0.9 * loud);
  };
  const SOUNDS: Readonly<Record<string, () => void>> = {
    'draws back': () => noise(0.25, 180, 320, 0.5),
    // One behind you is only heard, so it is louder.
    'draws back behind': () => noise(0.4, 140, 420, 1.6),
    // A string and what it sends, and a shot that is mostly noise.
    looses: () => noise(0.14, 420, 900, 0.9),
    fires: () => {
      noise(0.08, 2400, 500, 3);
      noise(0.6, 240, 45, 3);
    },
    // A spell hums as it is gathered. Where it ends it cracks or it rolls.
    casts: () => noise(0.45, 260, 900, 0.6),
    'casts behind': () => noise(0.6, 220, 1000, 1.8),
    'his spell hits': () => {
      noise(0.1, 2600, 700, 1.4);
      noise(0.4, 260, 50, 2.6);
    },
    'his spell misses': () => noise(0.35, 420, 90, 0.9),
    'your spell hits': () => noise(0.25, 900, 120, 1.6),
    'your spell misses': () => noise(0.3, 420, 90, 0.6),
    'loses his spell': () => noise(0.25, 900, 200, 0.7),
    'you lose your spell': () => noise(0.3, 800, 150, 1.1),
    // A shield rises, and rings when something meets it. A beam that is held to the last ends with a blow.
    'raises his shield': () => noise(0.3, 500, 1500, 0.6),
    'your shield stops it': () => noise(0.3, 1800, 900, 1.5),
    'his shield stops it': () => noise(0.3, 1500, 700, 1.1),
    'his beam ends': () => noise(0.35, 700, 60, 2.6),
    // A gasp from whoever wavers, a cry from whoever loses heart, and his feet as he runs. What he lets go of clatters on the floor.
    wavers: () => noise(0.22, 700, 1500, 1.1),
    'is steady again': () => noise(0.3, 420, 300, 0.7),
    'loses heart': () => noise(0.35, 1500, 600, 1.4),
    runs: () => {
      for (let i = 0; i < 4; i++) setTimeout(() => noise(0.07, 220, 90, 1.4), i * 170);
    },
    yields: () => {
      setTimeout(() => clang(0.5), 380);
      setTimeout(() => clang(0.25), 520);
    },
    'fights on': () => noise(0.45, 260, 520, 1.6),
    // From behind the gate, so that nobody comes back unheard.
    'calls that he comes back': () => {
      noise(0.35, 420, 760, 2);
      setTimeout(() => noise(0.45, 520, 380, 2), 420);
    },
    'comes back': () => noise(0.4, 160, 320, 1.8),
    'gets up again': () => noise(0.35, 300, 620, 1.3),
    hit: () => noise(0.18, 300, 60, 2.5),
    missed: () => noise(0.22, 700, 2200, 0.5),
    'you hit': () => noise(0.12, 500, 120, 1.6),
    'you miss': () => noise(0.18, 900, 2400, 0.35),
    // Steel on steel, high and short. A guard that breaks gives way with a long low one after it.
    stopped: () => clang(1),
    // A fresh one rings out, clear and longer.
    'stopped fresh': () => {
      clang(1);
      noise(0.5, 7600, 7000, 0.8);
    },
    broke: () => {
      clang(1.2);
      noise(0.5, 420, 70, 2.6);
    },
    'hit through': () => {
      noise(0.09, 2600, 900, 0.9);
      noise(0.24, 260, 50, 2.8);
    },
    'hit caught': () => clang(1),
    'he stops it': () => clang(0.7),
    'he stops it fresh': () => {
      clang(0.7);
      noise(0.4, 7600, 7000, 0.5);
    },
    'you break his guard': () => {
      clang(0.8);
      noise(0.4, 380, 80, 1.8);
    },
  };

  // A blow that your guard stopped is a bright spot in the middle and nothing red. One that broke it is a wide orange one that lasts.
  const stops = (broke: boolean): void => {
    caught.style.background = broke ? 'radial-gradient(circle at 50% 58%, rgb(255 190 90 / 85%) 0, rgb(230 120 30 / 55%) 40%, transparent 85%)' : 'radial-gradient(circle at 50% 55%, rgb(255 250 230 / 90%) 0, transparent 22%)';
    caught.animate([{ opacity: 1 }, { opacity: 0 }], { duration: broke ? 600 : 160, easing: 'ease-out' });
  };
  const hurt = (thrown: readonly [number, number, number], much = 0.9): void => {
    flash.animate([{ opacity: much }, { opacity: 0 }], { duration: 350, easing: 'ease-out' });
    // The way the weapon went, across what one sees. A thrust comes straight at one and has only the flash.
    if (Math.abs(thrown[0]) + Math.abs(thrown[1]) < 0.3) return;
    const angle = (Math.atan2(-thrown[1], thrown[0]) * 180) / Math.PI;
    slash.animate(
      [
        { opacity: 0.9, transform: `rotate(${angle}deg) translateX(-20vmin)` },
        { opacity: 0, transform: `rotate(${angle}deg) translateX(25vmin)` },
      ],
      { duration: 260, easing: 'ease-out' },
    );
  };

  // What each of them is doing and why, over his head, or at the edge of the picture if that is above it.
  const showStates = (all: string): void => {
    const each = all === '' ? [] : all.split('|');
    while (states.children.length > each.length) states.lastElementChild?.remove();
    each.forEach((one, i) => {
      const [now = '', why = ''] = one.split('\t');
      const [word = '', over = '0', right = '0', up = '0'] = now.split(' ');
      let label = states.children[i] as HTMLElement | undefined;
      if (label === undefined) {
        label = make('div', 'ring__state');
        label.append(make('span', ''), document.createElement('small'), document.createElement('i'));
        states.append(label);
      }
      label.hidden = word === '-' && why === '';
      label.classList.toggle('quiet', word === '-');
      (label.firstElementChild as HTMLElement).textContent = word.replace('-', ' ');
      (label.children[1] as HTMLElement).textContent = why;
      (label.lastElementChild as HTMLElement).style.transform = `scaleX(${Number(over) / 100})`;
      // Whole in the picture, and below the lines at the top if it is tall.
      const half = ring.clientHeight / 2, wide = label.offsetWidth / 2 + 6, tall = label.offsetHeight;
      label.style.left = `${Math.min(ring.clientWidth - wide, Math.max(wide, ring.clientWidth / 2 + Number(right) * half))}px`;
      label.style.top = `${Math.max(why === '' ? 40 : 150 + tall, half - Number(up) * half)}px`;
    });
  };

  const showYou = (now: string): void => {
    you.hidden = now === '';
    if (now === '') return;
    const [state = '', , left = '100', winded = '0', tired = '0', ...why] = now.split(' ');
    you.classList.toggle('winded', winded === '1');
    breath.style.setProperty('--breath', `${left}%`);
    breath.style.setProperty('--tired', `${tired}%`);
    doing.textContent = state === 'open' ? 'your weapon was turned aside' : why.join(' ') !== '' ? `no guard yet: ${why.join(' ')}` : state.startsWith('guard') ? state.replace('-', ' ') : state === 'casting' ? 'you cast' : state === 'ready' ? 'your spell is ready' : state === 'keeps-beam' ? 'you keep up a beam' : state === 'keeps-shield' ? 'you keep up a shield' : winded === '1' ? 'out of breath' : '';
  };

  return {
    show(panel) {
      if (panel === last) return;
      last = panel;
      facts = panel === '' ? null : (JSON.parse(panel) as RingFacts);
      ring.hidden = facts === null;
      const marks = (facts?.unseen ?? '').split(' ').filter((one) => one !== '');
      unseen.replaceChildren(
        ...marks.map((degrees) => {
          const mark = document.createElement('i');
          mark.style.transform = `rotate(${degrees}deg)`;
          return mark;
        }),
      );
      showStates(facts?.states ?? '');
      showYou(facts?.you ?? '');
      aim.style.boxShadow = facts?.reach ? '0 0 0 5px rgb(216 166 87 / 85%)' : '';
      if (facts === null) {
        if (withMouse) giveMouse(false);
        [revision, heard, drawn] = [-1, -1, ''];
        return;
      }
      sliders ??= options.mountSliders(host);
      if (facts.revision !== revision) {
        revision = facts.revision;
        // Another enemy has other sliders, so the arrow keys ask again once they are used anew.
        if (dial.hidden) controls = [];
      }
      // The number begins again with the scene, and what happened before the page looked is no longer worth a sound.
      const fresh = heard < 0 || facts.happened < heard ? 0 : Math.min(facts.happened - heard, facts.events.length);
      heard = facts.happened;
      for (const what of fresh === 0 ? [] : facts.events.slice(-fresh)) {
        if (facts.sounds) SOUNDS[what]?.();
        if (what === 'hit' || what === 'hit through' || what === 'his spell hits' || what === 'his beam ends') hurt(facts.thrown);
        else if (what === 'stopped' || what === 'stopped fresh' || what === 'broke') stops(what === 'broke');
        else if (what === 'hit caught') {
          // As in Dagger: it looks like a blow that was stopped, with the view knocked to 0.4 of the usual.
          stops(false);
          hurt([0, 0, 0], 0.36);
        }
      }
      const blow = facts.looking ? facts.blow : null;
      above.hidden = !facts.looking;
      if (!facts.looking) drawn = '';
      else if (blow === null) {
        picture.innerHTML = '';
        when.textContent = '';
        guarded.textContent = '';
        says.textContent = 'He has not struck yet.';
      } else if (drawn !== `${blow.number} ${blow.moments.length} ${blow.says}`) {
        drawn = `${blow.number} ${blow.moments.length} ${blow.says}`;
        scrub.max = String(blow.moments.length - 1);
        // It opens at the moment it met you, and a miss at the hit point.
        const met = ['Blade', 'Smear', 'Stopped', 'Broke', 'Shot'].includes(blow.came) ? blow.moments.findIndex((one) => one[0] >= blow.ended - 0.0005) : -1;
        scrub.value = met < 0 ? scrub.max : String(met);
        says.textContent = `${blow.kind}. ${blow.says}`;
        guarded.textContent = ofGuard(blow);
        draw(blow);
      }
    },
    backSliders() {
      if (ring.hidden || !withMouse) return false;
      giveMouse(false);
      return true;
    },
    backLook() {
      if (ring.hidden || !facts?.looking) return false;
      if (options.closeLook !== undefined) options.closeLook();
      else void send('words.do what-counted');
      return true;
    },
    dispose() {
      document.removeEventListener('keydown', onKeyDown, true);
      clearTimeout(fades);
      lines.disconnect();
      view?.removeEventListener('resize', fits);
      sliders?.dispose();
      void sound?.close();
      ring.remove();
    },
  };
}
