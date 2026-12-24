// Gives the Features page its records and the live state of their Den tasks. Asset Studio starts it.
// usage: node planning/server.mjs --port <port>
import { execFile } from 'node:child_process';
import { readFile, readdir } from 'node:fs/promises';
import { createServer } from 'node:http';
import { join } from 'node:path';
import { promisify } from 'node:util';
import { problemsIn } from './check.mjs';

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
  return { areas: await json('areas.json'), features: read.filter(Boolean), unreadable };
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

async function check(request) {
  let text = '';
  for await (const part of request) text += part;
  const { record, recordId } = JSON.parse(text);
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
    else if (request.method !== 'GET') send(405, { error: 'This helper changes nothing.' });
    else if (url.pathname === '/health') send(200, { ok: true });
    else if (url.pathname === '/features') send(200, await features());
    else if (url.pathname === '/tasks') send(200, await readTasks(url.searchParams.get('ids')));
    else send(404, { error: `Nothing at ${url.pathname}` });
  } catch (error) {
    send(500, { error: error.message });
  }
}).listen(port, '127.0.0.1', () => console.log(`Features helper on ${port}`));
