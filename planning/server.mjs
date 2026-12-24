// Gives the Features page its records and the live state of their Den tasks. Asset Studio starts it.
// usage: node planning/server.mjs --port <port>
import { execFile } from 'node:child_process';
import { readFile, readdir, rename, writeFile } from 'node:fs/promises';
import { createServer } from 'node:http';
import { join } from 'node:path';
import { promisify } from 'node:util';
import { PLANS, problemsIn } from './check.mjs';

const run = promisify(execFile);
const here = import.meta.dirname;
const port = Number(process.argv[process.argv.indexOf('--port') + 1]);
const FRESH_MS = 30_000, MOST_IDS = 400, AT_ONCE = 8;
const tasks = new Map();

const json = async (...path) => JSON.parse(await readFile(join(here, ...path), 'utf8'));

async function features() {
  const names = (await readdir(join(here, 'features'))).filter((name) => name.endsWith('.json')).sort();
  const unreadable = [];
  const read = await Promise.all(names.map(async (name) => {
    try { return await json('features', name); } catch (error) { unreadable.push({ file: name, why: error.message }); return null; }
  }));
  return { areas: await json('areas.json'), pieces: await json('pieces.json'), features: read.filter(Boolean), unreadable };
}

async function readTask(id) {
  const kept = tasks.get(id);
  if (kept && Date.now() - kept.at < FRESH_MS) return kept.task;
  let task;
  try {
    const { stdout } = await run('den-tool', ['den', 'get_task', '--task-id', String(id)], { timeout: 10_000, maxBuffer: 32 * 1024 * 1024 });
    const outer = JSON.parse(stdout);
    const inner = outer.content ? JSON.parse(outer.content[0].text) : outer;
    const found = inner.task ?? inner;
    task = { id, title: found.title, status: found.status, project: found.project_id, updated: found.updated_at };
    if (!task.status) throw new Error('Den gave no status');
  } catch (error) {
    task = { id, error: String(error.message).split('\n')[0].slice(0, 200) };
  }
  tasks.set(id, { at: Date.now(), task });
  return task;
}

async function readTasks(text) {
  const ids = [...new Set((text ?? '').split(',').filter((id) => /^\d{1,7}$/.test(id)).map(Number))].slice(0, MOST_IDS);
  const found = {}, waiting = [...ids];
  await Promise.all(Array.from({ length: AT_ONCE }, async () => {
    for (let id = waiting.shift(); id !== undefined; id = waiting.shift()) found[id] = await readTask(id);
  }));
  return found;
}

async function body(request) {
  let text = '';
  for await (const part of request) text += part;
  return JSON.parse(text);
}

/** Changes what one record says of Worlds. Everything else in it stays as it was. */
async function change(id, alter) {
  if (!/^[a-z0-9]+(-[a-z0-9]+)*$/.test(id ?? '')) throw new Error('That is not a feature.');
  const feature = await json('features', `${id}.json`);
  feature.worlds = alter(feature.worlds);
  const problems = problemsIn(feature, id);
  if (problems.length) throw new Error(problems.join('; '));
  const file = join(here, 'features', `${id}.json`);
  await writeFile(`${file}.new`, `${JSON.stringify(feature, null, 2)}\n`);
  await rename(`${file}.new`, file);
  return feature;
}

/** Writes one feature's plan, as ticking its box on the page does. */
async function setPlan(request) {
  const { id, plan } = await body(request);
  if (!PLANS.includes(plan)) throw new Error(`'${plan}' is not a plan.`);
  return change(id, ({ plan: before, marked, ...rest }) => {
    if (before === 'planned' && plan !== 'planned' && (rest.release || rest.tasks?.length)) throw new Error('Work on this has started, so it has to be changed with Edit.');
    const day = new Date(), today = [day.getFullYear(), day.getMonth() + 1, day.getDate()].map((part) => String(part).padStart(2, '0')).join('-');
    return { plan, ...(plan === 'planned' && { marked: before === 'planned' ? marked : today }), ...rest };
  });
}

/** Writes what Patch typed beside a feature, word for word, or takes it out when he cleared it. */
async function setSaid(request) {
  const { id, said } = await body(request);
  if (typeof said !== 'string') throw new Error('There are no words in that.');
  return change(id, ({ said: before, ...rest }) => (said.trim() ? { ...rest, said: said.trim() } : rest));
}

async function check(request) {
  const { record, recordId } = await body(request);
  const errors = problemsIn(record, recordId || record.id).map((message) => ({ message }));
  return { ok: !errors.length, errors };
}

createServer(async (request, response) => {
  const url = new URL(request.url, 'http://localhost');
  const send = (status, body) => {
    response.writeHead(status, { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store' });
    response.end(JSON.stringify(body));
  };
  try {
    if (request.method === 'POST' && url.pathname === '/check') send(200, await check(request));
    else if (request.method === 'POST' && url.pathname === '/plan') send(200, await setPlan(request));
    else if (request.method === 'POST' && url.pathname === '/said') send(200, await setSaid(request));
    else if (request.method !== 'GET') send(405, { error: `Nothing to change at ${url.pathname}` });
    else if (url.pathname === '/health') send(200, { ok: true });
    else if (url.pathname === '/features') send(200, await features());
    else if (url.pathname === '/tasks') send(200, await readTasks(url.searchParams.get('ids')));
    else send(404, { error: `Nothing at ${url.pathname}` });
  } catch (error) {
    send(500, { error: error.message });
  }
}).listen(port, '127.0.0.1', () => console.log(`Features helper on ${port}`));
