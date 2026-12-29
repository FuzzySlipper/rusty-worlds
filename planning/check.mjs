// Checks planning/features/*.json against planning/README.md. usage: node planning/check.mjs [id…]
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { basename, join } from 'node:path';

const here = import.meta.dirname;
const areas = new Set(JSON.parse(readFileSync(join(here, 'areas.json'), 'utf8')).map((area) => area.id));
const pieces = new Set(JSON.parse(readFileSync(join(here, 'pieces.json'), 'utf8')).map((piece) => piece.id));
const GAMES = ['dagger', 'wandering', 'chaos'];
const STATES = ['yes', 'partly', 'planned', 'no', 'unwanted'];
export const PLANS = ['planned', 'candidate', 'stays', 'engine'];
const STARTS = ['dagger', 'wandering', 'both', 'neither'];
const FIELDS = {
  feature: ['id', 'title', 'area', 'summary', 'about', 'games', 'compare', 'worlds'],
  game: ['state', 'how', 'gaps', 'code', 'tasks', 'usesWorlds', 'checked'],
  worlds: ['plan', 'marked', 'piece', 'core', 'question', 'said', 'design', 'reason', 'startFrom', 'needs', 'tasks', 'release', 'notes'],
};

const featureNames = () => readdirSync(join(here, 'features')).filter((name) => name.endsWith('.json')).map((name) => basename(name, '.json'));

/** What is wrong with one record, in plain words. `known` holds every feature's id. */
export function problemsIn(feature, id, known = new Set(featureNames())) {
  const problems = [];
  const say = (problem) => problems.push(problem);
  const text = (value, field, most) => {
    if (typeof value !== 'string' || !value.trim()) say(`${field} is empty`);
    else if (most && value.length > most) say(`${field} is ${value.length} characters, over ${most}`);
  };
  const only = (value, names, field) => {
    for (const key of Object.keys(value ?? {})) if (!names.includes(key)) say(`${field} has an unknown field '${key}'`);
  };
  const oneOf = (value, names, field) => { if (!names.includes(value)) say(`${field} is '${value}', not one of ${names.join(', ')}`); };
  const numbers = (value, field) => {
    if (value !== undefined && !(Array.isArray(value) && value.every(Number.isInteger))) say(`${field} must be a list of task numbers`);
  };

  only(feature, FIELDS.feature, 'the feature');
  if (feature.id !== id) say(`id is '${feature.id}'`);
  if (!/^[a-z0-9]+(-[a-z0-9]+)*$/.test(id)) say('the file name must be lower-case words joined by hyphens');
  text(feature.title, 'title', 60);
  text(feature.summary, 'summary', 170);
  text(feature.about, 'about');
  if (!areas.has(feature.area)) say(`area '${feature.area}' is not in areas.json`);

  only(feature.games, GAMES, 'games');
  for (const game of GAMES) {
    const entry = feature.games?.[game];
    if (game === 'chaos' && entry === undefined) continue;
    if (!entry) { say(`games.${game} is missing`); continue; }
    only(entry, FIELDS.game, `games.${game}`);
    oneOf(entry.state, STATES, `games.${game}.state`);
    text(entry.how, `games.${game}.how`);
    numbers(entry.tasks, `games.${game}.tasks`);
    if (entry.state === 'yes' || entry.state === 'partly') {
      if (!entry.code?.length) say(`games.${game}.code names no file`);
      if (!entry.checked) say(`games.${game}.checked is missing`);
    }
    if (entry.state === 'partly' && !entry.gaps) say(`games.${game} is 'partly' but gaps doesn't say what is missing`);
  }

  const worlds = feature.worlds ?? {};
  only(worlds, FIELDS.worlds, 'worlds');
  oneOf(worlds.plan, PLANS, 'worlds.plan');
  text(worlds.reason, 'worlds.reason');
  for (const field of ['core', 'question']) if (worlds[field] !== undefined) text(worlds[field], `worlds.${field}`);
  if (worlds.said !== undefined) text(worlds.said, 'worlds.said', 4000);
  if (worlds.piece !== undefined && !pieces.has(worlds.piece)) say(`worlds.piece '${worlds.piece}' is not in pieces.json`);
  if (worlds.startFrom !== undefined) oneOf(worlds.startFrom, STARTS, 'worlds.startFrom');
  numbers(worlds.tasks, 'worlds.tasks');
  if (worlds.design !== undefined && !(/^docs\/[a-z-]+\.md$/.test(worlds.design) && existsSync(join(here, '..', worlds.design)))) say(`worlds.design names '${worlds.design}', which is not a page in docs`);
  if (worlds.marked !== undefined && !/^\d{4}-\d\d-\d\d$/.test(worlds.marked)) say('worlds.marked must be a date such as 2026-12-24');
  for (const need of worlds.needs ?? []) if (!known.has(need)) say(`worlds.needs names '${need}', which is not a feature`);
  return problems;
}

if (process.argv[1] === import.meta.filename) {
  const known = new Set(featureNames()), wanted = process.argv.slice(2), titles = new Map(), problems = [];
  const chosen = [...known].filter((id) => !wanted.length || wanted.includes(id));
  for (const id of chosen) {
    let feature;
    try { feature = JSON.parse(readFileSync(join(here, 'features', `${id}.json`), 'utf8')); } catch (error) { problems.push(`${id}: is not JSON: ${error.message}`); continue; }
    problems.push(...problemsIn(feature, id, known).map((problem) => `${id}: ${problem}`));
    const title = String(feature.title).toLowerCase();
    if (titles.has(title)) problems.push(`${id}: has the same title as ${titles.get(title)}`);
    titles.set(title, id);
  }
  for (const problem of problems) console.error(problem);
  console.log(`${chosen.length} features checked, ${problems.length} problems.`);
  process.exit(problems.length ? 1 : 0);
}
