// Makes the bodies in crossroads/content/people and their motions again, from the recipes and the motion specs beside this file:
//   STUDIO=/path/to/asset-studio node crossroads/Bodies/make-people.mjs [name of a body ...]
// Studio has to be built, with its GNM body installed (its docs/pipelines/parahuman-proxy.md says how).
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createInterface } from 'node:readline';
import { fileURLToPath } from 'node:url';

const studio = process.env.STUDIO, here = path.dirname(fileURLToPath(import.meta.url)), into = path.join(here, '../content/people');
if (!studio) throw new Error('Set STUDIO to the folder of an Asset Studio checkout.');
// Flesh is how much of it is between the hip joint and the seat, as a share of how high the hips are.
const Triangles = 18000, Picture = 1024, Flesh = .087, read = file => JSON.parse(fs.readFileSync(path.join(here, file), 'utf8'));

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

// Where the joints of a model rest, in metres over the floor.
function joints(file) {
  const bytes = fs.readFileSync(file), { nodes } = JSON.parse(bytes.toString('utf8', 20, 20 + bytes.readUInt32LE(12)));
  const parent = new Map(nodes.flatMap((node, i) => (node.children ?? []).map(child => [child, i])));
  const turn = ([x, y, z, w], [a, b, c]) => {
    const t = [2 * (y * c - z * b), 2 * (z * a - x * c), 2 * (x * b - y * a)];
    return [a + w * t[0] + y * t[2] - z * t[1], b + w * t[1] + z * t[0] - x * t[2], c + w * t[2] + x * t[1] - y * t[0]];
  };
  return name => {
    let at = [0, 0, 0];
    for (let i = nodes.findIndex(node => node.name === name); i !== undefined; i = parent.get(i))
      at = turn(nodes[i].rotation ?? [0, 0, 0, 1], at).map((value, axis) => value + (nodes[i].translation?.[axis] ?? 0));
    return at;
  };
}

// Specs turn joints, so the same one has a tall and a short person sit at different heights. Here the hips come down onto the seat and
// the knees bend until the feet are flat on the floor.
function sitOn(spec, seat, at) {
  const far = (a, b) => Math.hypot(...at(a).map((value, axis) => value - at(b)[axis])), hips = at('pelvis')[1];
  const hip = seat + Flesh * hips, drop = at('thigh_l')[1] - hip, knee = at('foot_l')[1] + far('calf_l', 'foot_l');
  const bend = Math.acos(Math.min(1, Math.max(-.2, (hip - knee) / far('thigh_l', 'calf_l')))) * 180 / Math.PI;
  const fits = { 'pelvis.height': -drop, 'L.leg.raise': bend, 'R.leg.raise': bend, 'L.knee.bend': bend, 'R.knee.bend': bend };
  return { ...spec, stance: { ...spec.stance, values: { ...spec.stance.values, ...fits } } };
}

try {
  const names = process.argv.length > 2 ? process.argv.slice(2) : fs.readdirSync(path.join(here, 'recipes')).map(file => path.basename(file, '.json')).sort();
  const seats = new Map(Object.values(read('moves.json').moves).filter(move => move.seat).map(move => [move.clip, move.seat]));
  for (const name of names) {
    const recipe = read(`recipes/${name}.json`), whole = path.join(work, `${name}.glb`), body = path.join(into, `${name}.glb`), motions = path.join(into, `${name}-motions.glb`);
    await ask('parahuman.export_glb', { ...recipe, out: whole, onlyVisible: true });
    // Studio's light copy: all clothes one mesh with one picture, and far fewer triangles.
    const light = await ask('parahuman.light_copy', { in: whole, out: body, triangles: Triangles, picture: Picture, cleanFace: true, pictures: [] });
    console.log(name, light.triangles, light.parts, `${fs.statSync(body).size} bytes`, light.pieces.filter(piece => piece.lossMm > 10).map(piece => `${piece.name} ${piece.lossMm} mm`).join(', '), ...light.notes);

    // The motions are solved on this very body, for with those of another one the feet sink in or float. A clip's name is its spec's.
    const clips = fs.readdirSync(path.join(here, 'motions')).sort().map(file => read(`motions/${file}`))
      .map(spec => ({ spec: seats.has(spec.name) ? sitOn(spec, seats.get(spec.name), joints(body)) : spec }));
    const made = await ask('motion.bake', { ...recipe, clips, out: motions, rig: 'mpfb-123', skeletonOnly: true });
    console.log(name, made.clips.map(clip => JSON.stringify(clip).slice(0, 200)).join('\n  '), `${fs.statSync(motions).size} bytes`);
  }
} finally {
  worker.stdin.end();
  worker.kill();
  fs.rmSync(work, { recursive: true });
}
