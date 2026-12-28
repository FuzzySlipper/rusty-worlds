// Makes the bodies in crossroads/content/people and their motions again, from the recipes and the motion specs beside this file:
//   STUDIO=/path/to/asset-studio node crossroads/Bodies/make-people.mjs
// Studio has to be built, with its GNM body installed (its docs/pipelines/parahuman-proxy.md says how).
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createInterface } from 'node:readline';
import { fileURLToPath } from 'node:url';

const studio = process.env.STUDIO, here = path.dirname(fileURLToPath(import.meta.url)), into = path.join(here, '../content/people');
if (!studio) throw new Error('Set STUDIO to the folder of an Asset Studio checkout.');
const Triangles = 18000, Picture = 1024, read = file => JSON.parse(fs.readFileSync(path.join(here, file), 'utf8'));

const work = fs.mkdtempSync(path.join(os.tmpdir(), 'people-'));
const worker = spawn(process.execPath, [path.join(studio, 'apps/node-worker/dist/main.js')], { cwd: studio, stdio: ['pipe', 'pipe', 'inherit'] });
const waiting = new Map();
let last = 0;
createInterface({ input: worker.stdout }).on('line', line => {
  let answer;
  try { answer = JSON.parse(line); } catch { return; }
  const [done, failed] = waiting.get(answer.id) ?? [];
  if (answer.ok) done?.(answer.result); else failed?.(new Error(answer.error));
});
worker.on('exit', code => { for (const [, failed] of waiting.values()) failed(new Error(`Studio's worker ended with ${code}`)); });
const ask = (method, params) => new Promise((done, failed) => {
  waiting.set(++last, [done, failed]);
  worker.stdin.write(JSON.stringify({ id: last, method, params }) + '\n');
});

try {
  const bodies = fs.readdirSync(path.join(here, 'recipes')).sort().map(file => path.join(into, file.replace('.json', '.glb')));
  for (const body of bodies) {
    const name = path.basename(body, '.glb'), whole = path.join(work, `${name}.glb`);
    await ask('parahuman.export_glb', { ...read(`recipes/${name}.json`), out: whole, onlyVisible: true });
    // Studio's light copy: all clothes one mesh with one picture, and far fewer triangles.
    const light = await ask('parahuman.light_copy', { in: whole, out: body, triangles: Triangles, picture: Picture, cleanFace: true, pictures: [] });
    console.log(name, light.triangles, light.parts, `${fs.statSync(body).size} bytes`, light.pieces.filter(piece => piece.lossMm > 10).map(piece => `${piece.name} ${piece.lossMm} mm`).join(', '), ...light.notes);
  }
  // All motions in one file, fitted to the bones of the first body. The Engine fits them to the others by the names of the joints. The name of a clip is its spec's.
  const clips = fs.readdirSync(path.join(here, 'motions')).sort().map(file => ({ spec: read(`motions/${file}`) }));
  const made = await ask('motion.bake', { clips, out: path.join(into, 'motions.glb'), rig: 'mpfb-123', skeletonOnly: true, referenceRig: path.join(work, path.basename(bodies[0])) });
  console.log('motions', Object.keys(made), JSON.stringify(made).slice(0, 300));
} finally {
  worker.stdin.end();
  worker.kill();
  fs.rmSync(work, { recursive: true });
}
