// The Features page: an overview of every feature with where each game and Rusty Worlds stand, and a page for each one.
const GAMES = [
  { id: 'dagger', title: 'Dagger', repo: 'https://github.com/FuzzySlipper/rusty-dagger' },
  { id: 'wandering', title: 'Wandering', repo: 'https://github.com/FuzzySlipper/rusty-wandering' },
];
// The overview compares the two original games. A feature can also document a Chaos caller.
const CHAOS = { id: 'chaos', title: 'Chaos', repo: 'https://github.com/FuzzySlipper/worlds-chaos' };
const gamesOf = (feature) => feature.games.chaos ? [...GAMES, CHAOS] : GAMES;
const STATE = {
  yes: { mark: 'yes', text: 'Works today' },
  partly: { mark: 'half', text: 'Partly there' },
  planned: { mark: 'soon', text: 'Not there yet, but planned' },
  no: { mark: 'no', text: 'Not there' },
  unwanted: { mark: 'never', text: 'Left out on purpose' },
};
const PLAN = {
  planned: { mark: 'yes', text: 'Planned for Worlds' },
  candidate: { mark: 'maybe', text: 'Could move, not decided' },
  stays: { mark: 'no', text: 'Stays in the games' },
  engine: { mark: 'no', text: 'Belongs in the Engine' },
};
const START = { dagger: "Dagger's version", wandering: "Wandering's version", both: 'the best of both' };
const DEN = {
  backlog: 'In the backlog', planned: 'Planned', in_progress: 'Being worked on', review: 'In review',
  blocked: 'Blocked', done: 'Done', cancelled: 'Cancelled',
};
const FILTERS = [
  { id: 'all', title: 'All', test: () => true },
  { id: 'both', title: 'In both games', test: (f) => has(f, 'dagger') && has(f, 'wandering') },
  { id: 'dagger', title: 'Only Dagger', test: (f) => has(f, 'dagger') && !has(f, 'wandering') },
  { id: 'wandering', title: 'Only Wandering', test: (f) => has(f, 'wandering') && !has(f, 'dagger') },
  { id: 'planned', title: 'Planned for Worlds', test: (f) => f.worlds.plan === 'planned' },
  { id: 'candidate', title: 'Not decided', test: (f) => f.worlds.plan === 'candidate' },
  { id: 'new', title: 'Made new', test: (f) => f.worlds.startFrom === 'neither' },
  { id: 'moved', title: 'In Worlds', test: (f) => Boolean(f.worlds.release) },
];

const has = (feature, game) => ['yes', 'partly'].includes(feature.games[game].state);

/** Children worth showing: a part left out by a condition is false, null or undefined. */
const real = (children) => children.flat(Infinity).filter((child) => child !== null && child !== undefined && child !== false);

/** Builds an element: h('p', { class: 'x', onclick }, 'text', child). */
function h(tag, props = {}, ...children) {
  const element = document.createElement(tag);
  for (const [name, value] of Object.entries(props ?? {})) {
    if (value === undefined || value === null || value === false) continue;
    if (name.startsWith('on')) element.addEventListener(name.slice(2), value);
    else element.setAttribute(name, value === true ? '' : value);
  }
  element.append(...real(children));
  return element;
}

/** Paragraphs, bullet lists, **bold** and `code`: all the records use. */
function prose(text) {
  const inline = (line) => line.split(/(`[^`]+`|\*\*[^*]+\*\*)/).map((part) =>
    part.startsWith('`') ? h('code', {}, part.slice(1, -1)) : part.startsWith('**') ? h('strong', {}, part.slice(2, -2)) : part);
  return String(text ?? '').split(/\n{2,}/).filter((block) => block.trim()).map((block) => {
    const lines = block.split('\n');
    return lines.every((line) => /^\s*[-*] /.test(line))
      ? h('ul', {}, lines.map((line) => h('li', {}, inline(line.replace(/^\s*[-*] /, '')))))
      : h('p', {}, inline(lines.join(' ')));
  });
}

const box = (mark, label) => h('span', { class: `wf-box wf-${mark}`, role: 'img', 'aria-label': label, title: label });

/** How far a move has got, from its release and its Den tasks. */
function progress(feature, tasks) {
  const { plan, release, tasks: ids = [] } = feature.worlds;
  if (release) return { mark: 'yes', text: `In Worlds since ${release}` };
  if (plan !== 'planned') return { mark: 'no', text: 'Not in Worlds' };
  const known = ids.map((id) => tasks[id]).filter((task) => task?.status);
  if (!known.length) return { mark: 'no', text: 'Not in Worlds yet' };
  if (known.every((task) => task.status === 'done')) return { mark: 'half', text: 'Linked tasks done, no release recorded' };
  if (known.some((task) => task.status === 'blocked')) return { mark: 'half', text: 'Blocked' };
  if (known.some((task) => ['in_progress', 'review', 'done'].includes(task.status))) return { mark: 'half', text: 'Being built in Worlds' };
  return { mark: 'no', text: 'Not started in Worlds' };
}

const STYLE = `
.wf { height: 100%; overflow: auto; padding: 24px clamp(14px, 3vw, 40px) 64px; box-sizing: border-box; color: var(--text); font: 15px/1.55 var(--font-ui); }
.wf * { box-sizing: border-box; }
.wf h1 { font-size: 26px; line-height: 1.2; margin: 0 0 6px; font-weight: 650; }
.wf h2 { font-size: 17px; margin: 0; font-weight: 650; }
.wf p { margin: 0 0 10px; max-width: 72ch; }
.wf ul { margin: 0 0 10px; padding-left: 20px; max-width: 72ch; }
.wf code { font: 13px var(--font-mono); background: var(--surface-2); padding: 1px 5px; border-radius: 4px; }
.wf a { color: var(--blue); text-underline-offset: 3px; }
.wf button, .wf input, .wf select { font: inherit; color: inherit; }
.wf :focus-visible { outline: 2px solid var(--blue); outline-offset: 2px; }
.wf-dim { color: var(--text-dim); }
.wf-tools { display: flex; flex-wrap: wrap; gap: 8px; margin: 18px 0 10px; }
.wf-tools input, .wf-tools select { background: var(--surface); border: 1px solid var(--border); border-radius: 7px; padding: 7px 11px; }
.wf-tools input { flex: 1 1 220px; max-width: 360px; }
.wf-pick { background: none; border: 1px solid var(--border); border-radius: 7px; padding: 6px 12px; cursor: pointer; color: var(--text-dim); }
.wf-pick:hover { border-color: var(--border-hi); color: var(--text); }
.wf-pick[aria-pressed="true"] { background: var(--surface-3); color: var(--text); border-color: var(--border-hi); }
.wf-legend { display: flex; flex-wrap: wrap; gap: 6px 18px; margin: 0 0 14px; color: var(--text-dim); font-size: 13px; }
.wf-legend span { display: inline-flex; align-items: center; gap: 7px; }
.wf-table { width: 100%; border-collapse: collapse; }
.wf-table thead th { position: sticky; top: -24px; background: var(--bg); z-index: 1; font-size: 13px; font-weight: 600; color: var(--text-dim); padding: 10px 6px; border-bottom: 1px solid var(--border-hi); }
.wf-table th:first-child { text-align: left; }
.wf-mark { width: 92px; text-align: center; vertical-align: middle; }
.wf-area th { padding: 26px 6px 8px; border-bottom: 1px solid var(--border); }
.wf-area small { font-weight: 400; color: var(--text-muted); margin-left: 8px; font-size: 13px; }
.wf-row { cursor: pointer; }
.wf-row td { border-bottom: 1px solid var(--border); padding: 9px 6px; }
.wf-row:hover td { background: var(--surface); }
.wf-row button { all: unset; cursor: pointer; font-weight: 600; }
.wf-row button:focus-visible { outline: 2px solid var(--blue); outline-offset: 2px; border-radius: 3px; }
.wf-row p { margin: 1px 0 0; color: var(--text-dim); font-size: 14px; max-width: 90ch; }
.wf-row .wf-tick { padding: 9px 14px; margin: -9px 0; line-height: 0; border-radius: 7px; }
.wf-row .wf-tick:hover { background: var(--surface-3); }
.wf-row .wf-tick[disabled] { opacity: .5; }
.wf-box { display: inline-block; position: relative; width: 19px; height: 19px; flex: none; border: 1.5px solid var(--border-hi); border-radius: 5px; vertical-align: middle; }
.wf-yes { background: var(--teal); border-color: var(--teal); }
.wf-yes::after { content: ''; position: absolute; left: 5px; top: 1px; width: 5px; height: 10px; border: solid var(--bg); border-width: 0 2.5px 2.5px 0; transform: rotate(42deg); }
.wf-half { border-color: var(--teal); }
.wf-half::after { content: ''; position: absolute; left: 3px; right: 3px; top: 6.5px; height: 3px; background: var(--teal); border-radius: 2px; }
.wf-soon { border-style: dashed; border-color: var(--amber); }
.wf-maybe { border-color: var(--amber); }
.wf-maybe::after { content: '?'; position: absolute; inset: 0; text-align: center; font: 700 13px/16px var(--font-ui); color: var(--amber); }
.wf-never::after { content: ''; position: absolute; left: 1px; right: 1px; top: 7px; height: 2px; background: var(--text-muted); transform: rotate(-45deg); }
.wf-back { background: none; border: 0; padding: 4px 0; margin-bottom: 14px; cursor: pointer; color: var(--blue); }
.wf-head { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 12px 24px; align-items: flex-start; }
.wf-now { display: flex; flex-wrap: wrap; gap: 8px 26px; margin: 16px 0 26px; padding: 13px 0; border-block: 1px solid var(--border); }
.wf-now div { display: flex; align-items: center; gap: 9px; }
.wf-section { margin: 0 0 30px; }
.wf-section > h2 { margin-bottom: 8px; }
.wf-games { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 380px), 1fr)); gap: 28px 40px; }
.wf-games h2 { display: flex; align-items: center; gap: 10px; margin-bottom: 8px; }
.wf h3 { font-size: 14px; margin: 16px 0 4px; font-weight: 650; }
.wf .wf-list { list-style: none; padding: 0; margin: 0 0 10px; }
.wf-list li { padding: 3px 0; overflow-wrap: anywhere; }
.wf-list a { font: 13px var(--font-mono); }
.wf-task { display: grid; grid-template-columns: auto 1fr; gap: 0 12px; }
.wf-task b { font-weight: 600; }
.wf-item { padding: 14px 0 16px; border-bottom: 1px solid var(--border); max-width: 86ch; }
.wf-item > button { all: unset; cursor: pointer; font-weight: 600; }
.wf-item > button:hover { text-decoration: underline; text-underline-offset: 3px; }
.wf-item > button:focus-visible { outline: 2px solid var(--blue); outline-offset: 2px; border-radius: 3px; }
.wf-item p { margin: 3px 0 0; }
.wf-ask { border-left: 3px solid var(--amber); padding-left: 11px; }
.wf-item .wf-ask { margin-top: 9px; }
.wf-piece { margin: 38px 0 0; }
.wf-piece > p { margin: 4px 0 4px; color: var(--text-dim); }
.wf-words { display: block; margin-top: 10px; max-width: 72ch; }
.wf-words textarea { display: block; width: 100%; field-sizing: content; min-height: 42px; max-height: 60vh; resize: vertical; background: var(--surface); border: 1px solid var(--border); border-radius: 7px; padding: 9px 11px; font: inherit; color: inherit; }
.wf-words textarea::placeholder { color: var(--text-muted); opacity: 1; }
.wf-words span { display: block; min-height: 20px; font-size: 13px; }
.wf-problem { border: 1px solid var(--red); border-radius: 8px; padding: 12px 16px; margin: 14px 0; }
@media (max-width: 720px) {
  .wf-mark { width: 46px; }
  .wf-table thead .wf-mark { font-size: 11px; padding-inline: 1px; line-height: 1.25; }
  .wf-row p { display: none; }
}`;

export async function mount(container, ctx) {
  const root = h('div', { class: 'wf' }, h('style', {}, STYLE), h('p', { class: 'wf-dim' }, 'Reading the features…'));
  container.replaceChildren(root);
  let gone = false, data, tasks = {};
  const view = { search: '', area: '', filter: 'all', scroll: 0, home: '/', asked: false };
  const show = (...children) => { if (!gone) root.replaceChildren(h('style', {}, STYLE), ...real(children)); };

  const read = async (path) => {
    const response = await fetch(`${ctx.extBase}/${path}`);
    if (!response.ok) throw new Error((await response.json().catch(() => ({}))).error ?? `The helper answered ${response.status}`);
    return response.json();
  };
  const readTasks = async (ids) => {
    if (ids.length) Object.assign(tasks, await read(`tasks?ids=${[...new Set(ids)].join(',')}`));
  };

  const write = async (path, change) => {
    const response = await fetch(`${ctx.extBase}/${path}`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(change) });
    const saved = await response.json();
    if (!response.ok) throw new Error(saved.error ?? `The helper answered ${response.status}`);
    return saved;
  };

  // Unticking goes back to what a feature was before it was ticked here, or to undecided.
  const before = new Map();
  async function toggle(feature) {
    const { plan } = feature.worlds, next = plan === 'planned' ? before.get(feature.id) ?? 'candidate' : 'planned';
    try {
      const saved = await write('plan', { id: feature.id, plan: next });
      if (next === 'planned') before.set(feature.id, plan);
      feature.worlds = saved.worlds;
      return true;
    } catch (error) {
      ctx.toast(`${feature.title} wasn't changed: ${error.message}`);
      return false;
    }
  }

  /** Words not saved yet, by feature, so that drawing the page again never loses any. */
  const drafts = new Map();

  /** Where Patch writes what he wants of a feature. It saves itself, a moment after he stops typing and when he leaves the box. */
  function words(feature) {
    const note = h('span', { class: 'wf-dim', 'aria-live': 'polite' });
    let timer, saving = Promise.resolve();
    const now = () => area.value.trim(), kept = () => feature.worlds.said ?? '';
    const save = () => {
      clearTimeout(timer);
      saving = saving.then(async () => {
        const said = now();
        if (said === kept()) return;
        note.textContent = 'Saving…';
        try {
          feature.worlds = (await write('said', { id: feature.id, said })).worlds;
          if (now() === said) drafts.delete(feature.id);
          note.textContent = now() === said ? 'Saved' : 'Not saved yet';
        } catch (error) {
          note.textContent = `Not saved: ${error.message}. Your words are still here; type or click outside the box to try again.`;
        }
      });
    };
    const area = h('textarea', {
      rows: 1, maxlength: 4000, 'aria-label': `Your words on ${feature.title}`, placeholder: feature.worlds.question ? 'Your answer' : 'Only if this is wrong, or to add something',
      oninput: () => { clearTimeout(timer); drafts.set(feature.id, area.value); note.textContent = now() === kept() ? '' : 'Not saved yet'; timer = setTimeout(save, 800); }, onblur: save,
    });
    area.value = drafts.get(feature.id) ?? kept();
    return h('div', { class: 'wf-words' }, area, note);
  }

  const wanted = () => {
    const words = view.search.toLowerCase().split(/\s+/).filter(Boolean);
    const test = FILTERS.find((filter) => filter.id === view.filter).test;
    return data.features.filter((feature) => (!view.area || feature.area === view.area) && test(feature)
      && words.every((word) => `${feature.title} ${feature.summary} ${feature.about}`.toLowerCase().includes(word)));
  };

  const open = (id) => { view.scroll = root.scrollTop; ctx.navigate(`/${id}`); draw(`/${id}`); };

  /** The box that marks a feature to move. Its row stays put when ticked, so a second press undoes the first. */
  function tick(feature, changed) {
    const plan = PLAN[feature.worlds.plan];
    const button = h('button', {
      type: 'button', class: 'wf-tick', role: 'checkbox', title: plan.text,
      'aria-checked': { yes: 'true', maybe: 'mixed' }[plan.mark] ?? 'false', 'aria-label': `Move ${feature.title} to Worlds. ${plan.text}`,
      onclick: async (event) => {
        event.stopPropagation();
        button.disabled = true;
        const saved = await toggle(feature);
        button.disabled = false;
        if (!saved) return;
        const fresh = tick(feature, changed);
        button.replaceWith(fresh);
        fresh.focus();
        changed();
      },
    }, box(plan.mark, plan.text));
    return button;
  }

  function table(changed) {
    const list = wanted();
    if (!list.length) return h('p', { class: 'wf-dim' }, 'No feature matches. Clear the search or choose All.');
    const row = (feature) => {
      const done = progress(feature, tasks);
      return h('tr', { class: 'wf-row', onclick: () => open(feature.id) },
        h('td', {}, h('button', { type: 'button' }, feature.title), h('p', {}, feature.summary)),
        GAMES.map((game) => {
          const state = STATE[feature.games[game.id].state], uses = feature.games[game.id].usesWorlds;
          return h('td', { class: 'wf-mark' }, box(state.mark, `${game.title}: ${state.text}${uses ? ', using the Worlds version' : ''}`));
        }),
        h('td', { class: 'wf-mark', onclick: (event) => event.stopPropagation() }, tick(feature, changed)),
        h('td', { class: 'wf-mark' }, box(done.mark, done.text)));
    };
    return h('table', { class: 'wf-table' },
      h('thead', {}, h('tr', {}, h('th', { scope: 'col' }, 'Feature'),
        ['Dagger', 'Wandering', 'Planned for Worlds', 'In Worlds'].map((title) => h('th', { class: 'wf-mark', scope: 'col' }, title)))),
      data.areas.map((area) => {
        const inside = list.filter((feature) => feature.area === area.id);
        return inside.length > 0 && h('tbody', {},
          h('tr', { class: 'wf-area' }, h('th', { colspan: 5, scope: 'rowgroup' }, h('h2', {}, area.title, h('small', {}, inside.length)))),
          inside.map(row));
      }));
  }

  const ticked = () => data.features.filter((feature) => feature.worlds.plan === 'planned' && (feature.worlds.marked || feature.worlds.piece));

  /** What Patch ticked, sorted into pieces, with a guess at what each would be in Worlds and room for his own words. */
  function sorted() {
    view.home = '/pieces';
    const all = ticked(), asked = all.filter((feature) => feature.worlds.question), list = view.asked ? asked : all;
    const pieces = [...data.pieces, { title: 'Not sorted yet', text: 'You ticked these last, and they have no plan yet.' }];
    const pick = (title, on) => h('button', { type: 'button', class: 'wf-pick', 'aria-pressed': String(view.asked === on), onclick: () => { view.asked = on; view.scroll = 0; sorted(); } }, title);
    show(
      h('button', { type: 'button', class: 'wf-back', onclick: () => { view.scroll = 0; ctx.navigate('/'); draw('/'); } }, '← All features'),
      h('h1', {}, 'What you ticked, in pieces'),
      h('p', { class: 'wf-dim' }, `Under each name is what Worlds would have. Write in the box when something is wrong or missing. What you type is saved by itself.${asked.length ? ` ${asked.length} of the ${all.length} have a question for you.` : ''}`),
      (asked.length > 0 || view.asked) && h('div', { class: 'wf-tools' }, pick(`All ${all.length}`, false), pick(asked.length === 1 ? 'Only the question' : `Only the ${asked.length} questions`, true)),
      pieces.map((piece) => {
        const inside = list.filter((feature) => feature.worlds.piece === piece.id);
        return inside.length > 0 && h('section', { class: 'wf-piece' }, h('h2', {}, piece.title), h('p', {}, piece.text), inside.map((feature) => h('div', { class: 'wf-item' },
          h('button', { type: 'button', onclick: () => open(feature.id) }, feature.title),
          h('p', {}, feature.worlds.core ?? feature.summary),
          feature.worlds.question && h('p', { class: 'wf-ask' }, feature.worlds.question),
          words(feature))));
      }));
    root.scrollTop = view.scroll;
  }

  function overview() {
    view.home = '/';
    const mine = ticked().length;
    const count = (test) => data.features.filter(test).length;
    const recount = () => picks.forEach((pick, at) => { pick.textContent = `${FILTERS[at].title} ${count(FILTERS[at].test)}`; });
    const results = h('div', {}, table(recount));
    const again = () => results.replaceChildren(table(recount));
    const picks = FILTERS.map((filter) => h('button', {
      type: 'button', class: 'wf-pick', 'aria-pressed': String(view.filter === filter.id),
      onclick: (event) => {
        view.filter = filter.id;
        for (const pick of picks) pick.setAttribute('aria-pressed', String(pick === event.currentTarget));
        again();
      },
    }, `${filter.title} ${count(filter.test)}`));
    const area = h('select', { 'aria-label': 'Area', onchange: (event) => { view.area = event.target.value; again(); } },
      h('option', { value: '' }, 'Every area'), data.areas.map((entry) => h('option', { value: entry.id }, entry.title)));
    area.value = view.area;
    const search = h('input', { type: 'search', placeholder: 'Find a feature', 'aria-label': 'Find a feature', oninput: (event) => { view.search = event.target.value; again(); } });
    search.value = view.search;
    show(
      h('h1', {}, 'Features'),
      h('p', { class: 'wf-dim' }, 'Everything Dagger and Wandering do, listed once, and what is meant to move to Rusty Worlds. Choose a feature to read about it, or tick its box to mark it to move.'),
      mine > 0 && h('p', {}, h('button', { type: 'button', class: 'wf-back', style: 'margin:0', onclick: () => { view.scroll = 0; ctx.navigate('/pieces'); draw('/pieces'); } }, `The ${mine} you ticked, sorted into pieces, with what Worlds would have of each →`)),
      data.unreadable.length > 0 && h('div', { class: 'wf-problem' }, `These files can't be read, so their features are missing: ${data.unreadable.map((file) => file.file).join(', ')}.`),
      h('div', { class: 'wf-tools' }, search, area),
      h('div', { class: 'wf-tools' }, picks),
      h('div', { class: 'wf-legend' },
        [['yes', 'yes'], ['half', 'partly, or being built'], ['soon', 'the game plans it'], ['maybe', 'not decided'], ['no', 'no'], ['never', 'left out on purpose']]
          .map(([mark, text]) => h('span', {}, box(mark, text), text))),
      results);
    root.scrollTop = view.scroll;
  }

  const taskList = (ids) => h('ul', { class: 'wf-list' }, ids.map((id) => {
    const task = tasks[id];
    return h('li', { class: 'wf-task' }, h('b', {}, `#${id}`),
      !task ? h('span', { class: 'wf-dim' }, 'Asking Den…')
        : task.error ? h('span', { class: 'wf-dim' }, `Den didn't answer: ${task.error}`)
          : h('span', {}, h('b', {}, DEN[task.status] ?? task.status), ` · ${task.title}`));
  }));

  function gameSection(feature, game) {
    const entry = feature.games[game.id], state = STATE[entry.state];
    return h('section', {},
      h('h2', {}, box(state.mark, state.text), `${game.title}: ${state.text.toLowerCase()}`),
      entry.usesWorlds && h('p', {}, h('strong', {}, 'It runs the Worlds version.')),
      prose(entry.how),
      entry.gaps && [h('h3', {}, 'Missing or wrong'), prose(entry.gaps)],
      entry.tasks?.length > 0 && [h('h3', {}, 'Tasks'), taskList(entry.tasks)],
      entry.code?.length > 0 && [h('h3', {}, 'Main files'), h('ul', { class: 'wf-list' }, entry.code.map((path) =>
        h('li', {}, h('a', { href: `${game.repo}/blob/${entry.checked ?? 'main'}/${path}`, target: '_blank', rel: 'noreferrer' }, path))))],
      entry.checked && h('p', { class: 'wf-dim' }, `Read at ${entry.checked}.`));
  }

  function detail(feature) {
    const { worlds } = feature, plan = PLAN[worlds.plan], done = progress(feature, tasks);
    const games = gamesOf(feature);
    const list = wanted(), at = list.findIndex((other) => other.id === feature.id);
    const step = (offset, text) => list[at + offset] && at >= 0 && h('button', { type: 'button', class: 'wf-pick', onclick: () => { ctx.navigate(`/${list[at + offset].id}`); draw(`/${list[at + offset].id}`); } }, text);
    show(
      h('button', { type: 'button', class: 'wf-back', onclick: () => { ctx.navigate(view.home); draw(view.home); } }, view.home === '/' ? '← All features' : '← What you ticked, in pieces'),
      h('div', { class: 'wf-head' },
        h('div', {}, h('h1', {}, feature.title), h('p', { class: 'wf-dim' }, data.areas.find((area) => area.id === feature.area)?.title)),
        h('div', { class: 'wf-tools', style: 'margin:0' }, step(-1, 'Previous'), step(1, 'Next'),
          h('button', { type: 'button', class: 'wf-pick', onclick: async () => { if (await toggle(feature)) detail(feature); } }, worlds.plan === 'planned' ? "Don't move it" : 'Move to Worlds'),
          h('button', { type: 'button', class: 'wf-pick', onclick: () => ctx.openDataRecord('features', feature.id) }, 'Edit'))),
      h('div', { class: 'wf-now' },
        games.map((game) => { const state = STATE[feature.games[game.id].state]; return h('div', {}, box(state.mark, state.text), `${game.title}: ${state.text.toLowerCase()}`); }),
        h('div', {}, box(plan.mark, plan.text), plan.text),
        h('div', {}, box(done.mark, done.text), done.text)),
      h('div', { class: 'wf-section' }, prose(feature.about)),
      h('div', { class: 'wf-section' }, h('h2', {}, worlds.core ? 'What Worlds would have' : 'Your words'), worlds.core && prose(worlds.core),
        worlds.question && h('p', { class: 'wf-ask' }, worlds.question), words(feature)),
      h('div', { class: 'wf-section' },
        worlds.marked && h('p', {}, h('strong', {}, `Marked to move on ${worlds.marked}.`), ' What follows was written before that.'),
        h('h2', {}, { planned: worlds.marked ? 'What was said before' : 'Why it moves to Worlds', candidate: 'Why it could move to Worlds', stays: 'Why it stays in the games', engine: 'Why it belongs in the Engine' }[worlds.plan]),
        prose(worlds.reason),
        worlds.startFrom && h('p', {}, worlds.startFrom === 'neither' ? 'It is made new for Worlds, and not taken from either game.' : `The better start is ${START[worlds.startFrom]}.`),
        worlds.design && h('p', {}, h('a', { href: `?p=rusty-worlds&tab=docs&doc=${encodeURIComponent(worlds.design)}` }, 'Read the design')),
        worlds.needs?.length > 0 && [h('h3', {}, 'Has to move first'), h('ul', { class: 'wf-list' }, worlds.needs.map((id) => {
          const need = data.features.find((other) => other.id === id);
          return h('li', {}, h('button', { type: 'button', class: 'wf-back', style: 'margin:0', onclick: () => { ctx.navigate(`/${id}`); draw(`/${id}`); } }, need?.title ?? id));
        }))]),
      feature.compare && h('div', { class: 'wf-section' }, h('h2', {}, 'How they differ'), prose(feature.compare)),
      (worlds.plan === 'planned' || worlds.release) && h('div', { class: 'wf-section' }, h('h2', {}, 'Where the move stands'),
        h('ul', { class: 'wf-list' },
          [[done.mark, done.text], ...games.map((game) => [feature.games[game.id].usesWorlds ? 'yes' : 'no', `${game.title} ${feature.games[game.id].usesWorlds ? 'uses the Worlds version' : 'has no complete switch recorded'}`])]
            .map(([mark, text]) => h('li', {}, box(mark, text), ` ${text}`))),
        worlds.tasks?.length > 0 && taskList(worlds.tasks), worlds.notes && prose(worlds.notes)),
      h('div', { class: 'wf-games' }, games.map((game) => gameSection(feature, game))));
    root.scrollTop = 0;
  }

  let drawn = 0;
  async function draw(route) {
    const id = decodeURIComponent(String(route ?? '').replace(/^\/+/, ''));
    const feature = data.features.find((entry) => entry.id === id);
    const turn = ++drawn;
    if (id === 'pieces') return sorted();
    if (!feature) return overview();
    detail(feature);
    const ids = [...(feature.worlds.tasks ?? []), ...gamesOf(feature).flatMap((game) => feature.games[game.id].tasks ?? [])];
    if (ids.some((task) => !tasks[task])) {
      try { await readTasks(ids); } catch (error) { for (const task of ids) tasks[task] ??= { error: error.message }; }
      const again = () => { if (turn === drawn && !gone) { const { scrollTop } = root; detail(feature); root.scrollTop = scrollTop; } };
      // Not under someone's hands: a box they are typing in is drawn again once they leave it.
      const typing = root.querySelector('textarea:focus');
      if (typing) typing.addEventListener('blur', () => setTimeout(again), { once: true }); else again();
    }
  }

  const stop = ctx.onRouteChange((route) => { if (data) draw(route); });
  try {
    data = await read('features');
    const order = new Map(data.areas.map((area, at) => [area.id, at]));
    data.features.sort((a, b) => order.get(a.area) - order.get(b.area) || a.title.localeCompare(b.title));
    // The overview is useful without Den; its last column fills in when Den answers.
    draw(ctx.route);
    readTasks(data.features.flatMap((feature) => feature.worlds.tasks ?? []))
      .then(() => { if (!gone && root.querySelector('.wf-table')) { view.scroll = root.scrollTop; overview(); } })
      .catch((error) => ctx.toast(`Den didn't answer, so progress is missing: ${error.message}`));
  } catch (error) {
    show(h('h1', {}, 'Features'), h('div', { class: 'wf-problem' }, `The features can't be read: ${error.message}. Restart this page's helper from the bar above, or run "node planning/check.mjs" in rusty-worlds.`));
  }
  return () => { gone = true; stop(); };
}
