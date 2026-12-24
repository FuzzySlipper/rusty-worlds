// Checks planning/features/*.json against planning/README.md. usage: node planning/check.mjs [id…]
import { readFileSync, readdirSync } from 'node:fs';
import { basename, join } from 'node:path';

const here = import.meta.dirname;
const areas = new Set(JSON.parse(readFileSync(join(here, 'areas.json'), 'utf8')).map((area) => area.id));
const GAMES = ['dagger', 'wandering'];
const STATES = ['yes', 'partly', 'planned', 'no', 'unwanted'];
const PLANS = ['planned', 'candidate', 'stays', 'engine'];
const STARTS = ['dagger', 'wandering', 'both', 'neither'];
const FIELDS = {
  feature: ['id', 'title', 'area', 'summary', 'about', 'games', 'compare', 'worlds'],
  game: ['state', 'how', 'gaps', 'code', 'tasks', 'usesWorlds', 'checked'],
  worlds: ['plan', 'reason', 'startFrom', 'needs', 'tasks', 'release', 'notes'],
};

const files = readdirSync(join(here, 'features')).filter((name) => name.endsWith('.json'));
const ids = new Set(files.map((name) => basename(name, '.json')));
const wanted = new Set(process.argv.slice(2));
const problems = [], titles = new Map();
let checked = 0;

for (const name of files) {
  const id = basename(name, '.json');
  if (wanted.size && !wanted.has(id)) continue;
  checked++;
  const say = (text) => problems.push(`${id}: ${text}`);
  const text = (value, field, most) => {
    if (typeof value !== 'string' || !value.trim()) say(`${field} is empty`);
    else if (most && value.length > most) say(`${field} is ${value.length} characters, over ${most}`);
  };
  const only = (value, known, field) => {
    for (const key of Object.keys(value ?? {})) if (!known.includes(key)) say(`${field} has an unknown field '${key}'`);
  };
  const oneOf = (value, known, field) => { if (!known.includes(value)) say(`${field} is '${value}', not one of ${known.join(', ')}`); };
  const numbers = (value, field) => {
    if (value !== undefined && !(Array.isArray(value) && value.every(Number.isInteger))) say(`${field} must be a list of task numbers`);
  };

  let feature;
  try { feature = JSON.parse(readFileSync(join(here, 'features', name), 'utf8')); } catch (error) { say(`is not JSON: ${error.message}`); continue; }
  only(feature, FIELDS.feature, 'the feature');
  if (feature.id !== id) say(`id is '${feature.id}'`);
  if (!/^[a-z0-9]+(-[a-z0-9]+)*$/.test(id)) say('the file name must be lower-case words joined by hyphens');
  text(feature.title, 'title', 60);
  text(feature.summary, 'summary', 170);
  text(feature.about, 'about');
  if (!areas.has(feature.area)) say(`area '${feature.area}' is not in areas.json`);
  const title = String(feature.title).toLowerCase();
  if (titles.has(title)) say(`has the same title as ${titles.get(title)}`);
  titles.set(title, id);

  only(feature.games, GAMES, 'games');
  for (const game of GAMES) {
    const entry = feature.games?.[game];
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
  if (worlds.startFrom !== undefined) oneOf(worlds.startFrom, STARTS, 'worlds.startFrom');
  numbers(worlds.tasks, 'worlds.tasks');
  if (worlds.plan === 'planned' && !worlds.tasks?.length) say("worlds.plan is 'planned' but names no task");
  for (const need of worlds.needs ?? []) if (!ids.has(need)) say(`worlds.needs names '${need}', which is not a feature`);
}

for (const problem of problems) console.error(problem);
console.log(`${checked} features checked, ${problems.length} problems.`);
process.exit(problems.length ? 1 : 0);
