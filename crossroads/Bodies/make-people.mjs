// Makes the bodies in crossroads/content/people and their motions again, from the recipes and the motion specs beside this file:
//   STUDIO=/path/to/asset-studio node crossroads/Bodies/make-people.mjs [--motions | --village] [name of a body ...]
// With --motions it leaves the bodies as they are, which takes seconds instead of minutes.
// With --village it makes only the motions of the pack, and leaves all others as they are, those of the fights among them.
// What people do in a village comes from Studio's library of motions, by way of its pack runner (packs/village.pack.json).
// Studio has to be built, with its GNM body installed (its docs/pipelines/parahuman-proxy.md says how).
import { execFile, spawn } from 'node:child_process';
import fs from 'node:fs';
import { registerHooks } from 'node:module';
import os from 'node:os';
import path from 'node:path';
import { createInterface } from 'node:readline';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { promisify } from 'node:util';

const studio = process.env.STUDIO, here = path.dirname(fileURLToPath(import.meta.url));
if (!studio) throw new Error('Set STUDIO to the folder of an Asset Studio checkout.');
// Studio's packages are built to be bundled, and name their own files without the ending that Node asks for.
registerHooks({ resolve(name, from, next) { try { return next(name, from); } catch (none) { if (!name.startsWith('.')) throw none; return next(`${name}.js`, from); } } });
const { makeLightCopy } = await import(pathToFileURL(path.join(studio, 'packages/parahuman/dist/light/index.js')).href);
const read = file => JSON.parse(fs.readFileSync(path.join(here, file), 'utf8'));

// For the copies that are seen near by and far away: about how many triangles, how wide the picture of the clothes at most, and from how many millimetres lost it is worth a word.
const Near = [36000, 1024, 10], Far = [6000, 256, 40];
// How much flesh is between the hip joint and the seat, as a share of how high the hips are.
const Flesh = .087;

const work = fs.mkdtempSync(path.join(os.tmpdir(), 'people-'));

// One of Studio's workers. It does one thing after another.
function start() {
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
  return {
    ask: (method, params) => new Promise((done, failed) => {
      waiting.set(++last, [done, failed]);
      worker.stdin.write(JSON.stringify({ id: last, method, params }) + '\n');
    }),
    end() { worker.stdin.end(); worker.kill(); },
  };
}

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

// Takes out of a far copy what nobody can see from there: the face's moving shapes, and the clips Studio adds for the hands. Whatever nothing asks
// for any more leaves the file with them. The shade of the scalp becomes a cap in the colour of the hair, because thinned hair has gaps, and the
// hair is lit as if it lay on a ball round the head, because what is left of the strands points every way.
function plain(file) {
  const bytes = fs.readFileSync(file), end = 20 + bytes.readUInt32LE(12), doc = JSON.parse(bytes.toString('utf8', 20, end)), blob = bytes.subarray(end + 8);
  const partOf = name => doc.meshes.find(mesh => mesh.name === name)?.primitives[0], cap = partOf('hair.scalp'), hair = partOf('hair.main');
  if (cap && hair) {
    cap.material = hair.material;
    delete cap.attributes.COLOR_0;
    delete hair.attributes.TANGENT;
    const { min, max } = doc.accessors[cap.attributes.POSITION], middle = min.map((value, axis) => (value + max[axis]) / 2);
    const at = ({ bufferView, byteOffset = 0 }) => (doc.bufferViews[bufferView].byteOffset ?? 0) + byteOffset;
    const points = doc.accessors[hair.attributes.POSITION], from = at(points), to = at(doc.accessors[hair.attributes.NORMAL]);
    const vector = (start, i) => [0, 4, 8].map(axis => blob.readFloatLE(start + 12 * i + axis));
    for (let i = 0; i < points.count; i++) {
      const point = vector(from, i), out = [point[0] - middle[0], Math.max(0, point[1] - middle[1]), point[2] - middle[2]], long = Math.hypot(...out) || 1;
      out.forEach((value, axis) => blob.writeFloatLE(value / long, to + 12 * i + 4 * axis));
    }
    // Each piece of it shows its face outwards.
    const corners = doc.accessors[hair.indices], wide = corners.componentType === 5125 ? 4 : 2, first = at(corners);
    for (let i = 0; i < corners.count; i += 3) {
      const [a, b, c] = [0, 1, 2].map(k => blob.readUIntLE(first + (i + k) * wide, wide)), [p, q, r] = [a, b, c].map(k => vector(from, k)), way = vector(to, a);
      const [u, v] = [q.map((value, axis) => value - p[axis]), r.map((value, axis) => value - p[axis])];
      if ((u[1] * v[2] - u[2] * v[1]) * way[0] + (u[2] * v[0] - u[0] * v[2]) * way[1] + (u[0] * v[1] - u[1] * v[0]) * way[2] >= 0) continue;
      blob.writeUIntLE(c, first + (i + 1) * wide, wide);
      blob.writeUIntLE(b, first + (i + 2) * wide, wide);
    }
  }
  for (const mesh of doc.meshes) { delete mesh.weights; for (const part of mesh.primitives) delete part.targets; }
  delete doc.animations;
  // Numbers what is still asked for anew, in the order it is met.
  const keep = list => { const now = new Map(); return [index => now.get(index) ?? (now.set(index, now.size), now.size - 1), () => [...now.keys()].map(index => list[index])]; };
  const [accessor, accessors] = keep(doc.accessors), [view, views] = keep(doc.bufferViews), [mesh, meshes] = keep(doc.meshes);
  for (const node of doc.nodes) if (node.mesh !== undefined) node.mesh = mesh(node.mesh);
  doc.meshes = meshes();
  for (const { primitives } of doc.meshes) for (const part of primitives) {
    part.indices = accessor(part.indices);
    for (const name in part.attributes) part.attributes[name] = accessor(part.attributes[name]);
  }
  for (const skin of doc.skins) skin.inverseBindMatrices = accessor(skin.inverseBindMatrices);
  doc.accessors = accessors();
  for (const one of [...doc.accessors, ...doc.images ?? []]) if (one.bufferView !== undefined) one.bufferView = view(one.bufferView);
  let at = 0;
  const parts = [];
  doc.bufferViews = views().map(({ byteOffset = 0, ...one }) => {
    const part = Buffer.alloc(Math.ceil(one.byteLength / 4) * 4);
    blob.copy(part, 0, byteOffset, byteOffset + one.byteLength);
    parts.push(part);
    at += part.length;
    return { ...one, byteOffset: at - part.length };
  });
  doc.buffers = [{ byteLength: at }];
  let text = Buffer.from(JSON.stringify(doc));
  text = Buffer.concat([text, Buffer.alloc((4 - text.length % 4) % 4, ' ')]);
  const chunk = (kind, data) => { const head = Buffer.alloc(8); head.writeUInt32LE(data.length, 0); head.write(kind, 4, 'latin1'); return Buffer.concat([head, data]); };
  const body = Buffer.concat([chunk('JSON', text), chunk('BIN\0', Buffer.concat(parts))]), head = Buffer.alloc(12);
  head.write('glTF', 0, 'latin1'); head.writeUInt32LE(2, 4); head.writeUInt32LE(12 + body.length, 8);
  fs.writeFileSync(file, Buffer.concat([head, body]));
}

// People on one frame differ in clothes, hair and colours alone. Then their joints are in the same places, and one file of motions does for all.
function sameFrame(one, other) {
  const rest = file => {
    const bytes = fs.readFileSync(file), { nodes, skins } = JSON.parse(bytes.toString('utf8', 20, 20 + bytes.readUInt32LE(12)));
    return JSON.stringify(skins[0].joints.map(i => [nodes[i].name, ...[...nodes[i].translation ?? [], ...nodes[i].rotation ?? []].map(value => Math.round(value * 1e4) + 0)]));
  };
  return rest(one) === rest(other);
}

const { bodies, moves } = read('moves.json'), seats = new Map(Object.values(moves).filter(move => move.seat).map(move => [move.clip, move.seat]));
const into = file => path.join(here, '../content', file);
const recipeOf = name => read(`recipes/${name}.json`), first = name => Object.keys(bodies).find(other => bodies[other].motions === bodies[name].motions);

async function makeBody({ ask }, name) {
  const whole = path.join(work, `${name}.glb`);
  await ask('parahuman.export_glb', { ...recipeOf(name), out: whole, onlyVisible: true });
  // Studio's light copies: all clothes one mesh with one picture, and far fewer triangles. The far one is for whoever is no bigger than a thumb.
  // They leave out what is covered while a figure stands with its arms held out, and a shirt with a hole under the sleeve shows it as soon as the arm goes
  // up. So near by, what is worn on top and on the legs stays whole.
  const { 'outfit.top': top, 'outfit.bottom': bottom } = recipeOf(name).params, keepCovered = [`garment.${top}`, `garment.${bottom}`];
  for (const [file, triangles, picture, most] of [[bodies[name].model, ...Near], [bodies[name].far, ...Far]]) {
    const { glb, report: light } = await makeLightCopy(new Uint8Array(fs.readFileSync(whole)), { triangles, picture, ...file === bodies[name].model && { keepCovered } });
    fs.writeFileSync(into(file), glb);
    if (file === bodies[name].far) plain(into(file));
    console.log(file, light.triangles.after, `triangles ${light.parts.after} parts ${fs.statSync(into(file)).size} bytes`,
      light.pieces.filter(piece => piece.lossMm > most).map(piece => `${piece.name} ${piece.lossMm} mm`).join(', '), ...light.notes);
  }
}

// The motions are solved on this very frame, for with those of another one the feet sink in or float. A clip's name is its spec's.
async function makeMotions({ ask }, name) {
  if (process.argv.includes('--village')) return makePack(name);
  const at = joints(into(bodies[name].model));
  await bake('motions', bodies[name].motions, spec => seats.has(spec.name) ? sitOn(spec, seats.get(spec.name), at) : spec);
  await makePack(name);
  if (bodies[name].fights) await bake('motions/fights', bodies[name].fights, spec => spec);

  async function bake(folder, out, fit) {
    const file = into(out), clips = fs.readdirSync(path.join(here, folder)).filter(spec => spec.endsWith('.json')).sort().map(spec => fit(read(`${folder}/${spec}`)));
    const made = await ask('motion.bake', { ...recipeOf(name), clips, out: file, rig: 'mpfb-123', skeletonOnly: true });
    console.log(out, made.clips.map(clip => clip.name).join(', '), `${fs.statSync(file).size} bytes`);
  }
}

// Studio's runner fits each motion of the pack to this frame, puts the feet down, and refuses one that slides, sinks or jerks. Whatever it objects to ends the command.
async function makePack(name) {
  const out = path.join(work, `${name}-village`), file = into(bodies[name].village);
  const run = await promisify(execFile)(path.join(studio, 'bin/studio'), ['motion', 'build-pack', path.join(here, 'packs/village.pack.json'), '--reference-rig', into(bodies[name].model), '--out-dir', out, '--json'],
    { cwd: studio, maxBuffer: 1 << 26 }).catch(failed => failed);
  const report = path.join(out, 'pack-report.json'), { ok, clips } = fs.existsSync(report) ? JSON.parse(fs.readFileSync(report, 'utf8')) : { ok: false, clips: [] };
  if (!ok) throw new Error(`${bodies[name].village}: ${clips.filter(clip => !clip.ok).map(clip => `${clip.name}: ${clip.issues.filter(issue => issue.startsWith('[error]')).join(' ')}`).join('\n') || run.stderr}`);
  fs.copyFileSync(path.join(out, 'village.glb'), file);
  // When each foot is down, and where a motion may be broken off: for whoever works on them, the game doesn't read it.
  fs.copyFileSync(path.join(out, 'village.marks.json'), file.replace(/\.glb$/, '.marks.json'));
  console.log(bodies[name].village, clips.map(clip => clip.name).join(', '), `${fs.statSync(file).size} bytes`);
}

// Three at a time.
async function all(work, names) {
  const left = [...names];
  await Promise.all(Array.from({ length: Math.min(3, left.length) }, async () => {
    const worker = start();
    try { while (left.length > 0) await work(worker, left.shift()); } finally { worker.end(); }
  }));
}

try {
  const asked = process.argv.slice(2).filter(word => !word.startsWith('--')), names = asked.length > 0 ? asked : Object.keys(bodies);
  if (!process.argv.includes('--motions') && !process.argv.includes('--village')) await all(makeBody, names);
  for (const name of names) if (!sameFrame(into(bodies[name].model), into(bodies[first(name)].model))) throw new Error(`${name} has another frame than ${first(name)}, and needs a file of motions of its own.`);
  await all(makeMotions, new Set(names.map(first)));
} finally {
  fs.rmSync(work, { recursive: true });
}
