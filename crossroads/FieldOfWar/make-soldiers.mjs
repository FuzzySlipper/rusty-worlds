// Bakes the blue-coat and red-coat soldier GLBs for Crossroads' field-of-war trial scene, plus the Load motion clip:
//   STUDIO=/home/agent/dev/asset-studio node crossroads/FieldOfWar/make-soldiers.mjs [--motions]
// Produces per soldier variant:
//   - Near (~3,100 tris, 512px atlas, 125 joints):  people/<name>.glb
//   - Mid merged (~1,000 tris, 1 part, 256px atlas, 22 core joints): people/<name>-mid.glb
//   - Mid merged 125-joint control (~1,000 tris, 1 part, 125 joints): people/<name>-mid125.glb (for -a variants)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import { registerHooks } from 'node:module';
import os from 'node:os';
import path from 'node:path';
import { createInterface } from 'node:readline';
import { fileURLToPath, pathToFileURL } from 'node:url';

const studio = process.env.STUDIO;
if (!studio) throw new Error('Set STUDIO to the folder of an Asset Studio checkout.');
const here = path.dirname(fileURLToPath(import.meta.url));
const bodiesDir = path.join(here, '../Bodies');
const contentDir = path.join(here, '../content');

registerHooks({
  resolve(name, from, next) {
    try { return next(name, from); }
    catch (none) { if (!name.startsWith('.')) throw none; return next(`${name}.js`, from); }
  },
});
const { makeLightCopy } = await import(pathToFileURL(path.join(studio, 'packages/parahuman/dist/light/index.js')).href);

// Note: at 5.4k tris one inner white shirt/waistcoat vertex can still peek as a small splinter on soldier-blue-a's upper back,
// and thinned hair shows scalp on lighter heads; trial 1 keeps these trial coats as-is — real games author proper hats and coats.
const SOLDIERS = ['soldier-blue-a', 'soldier-blue-b', 'soldier-red-a', 'soldier-red-b'];
const NEAR = { triangles: 4200, picture: 512 };
const MID = { triangles: 1000, picture: 256 };

// 22 core body joints with an unbroken parent chain so AssociateAnimationClipPackByJointNames binds tall-man clips cleanly.
const CORE_JOINTS = new Set([
  'Root', 'pelvis',
  'spine_01', 'spine_02', 'spine_03', 'spine_04',
  'neck_01', 'head',
  'clavicle_l', 'upperarm_l', 'lowerarm_l', 'hand_l',
  'clavicle_r', 'upperarm_r', 'lowerarm_r', 'hand_r',
  'thigh_l', 'calf_l', 'foot_l',
  'thigh_r', 'calf_r', 'foot_r',
]);

function readJson(file) {
  return JSON.parse(fs.readFileSync(file, 'utf8'));
}

function startWorker() {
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

function readGlb(bytes) {
  const jsonLen = bytes.readUInt32LE(12);
  const doc = JSON.parse(bytes.toString('utf8', 20, 20 + jsonLen));
  const binStart = 20 + jsonLen;
  const binLen = bytes.readUInt32LE(binStart);
  const blob = Buffer.from(bytes.subarray(binStart + 8, binStart + 8 + binLen));
  return { doc, blob };
}

function writeGlb(doc, parts) {
  let at = 0;
  const views = [];
  const aligned = [];
  for (const { view, data } of parts) {
    const pad = Buffer.alloc((4 - (data.length % 4)) % 4);
    const chunk = pad.length ? Buffer.concat([data, pad]) : data;
    aligned.push(chunk);
    views.push({ ...view, byteOffset: at, byteLength: data.length });
    at += chunk.length;
  }
  doc.bufferViews = views;
  doc.buffers = [{ byteLength: at }];
  let text = Buffer.from(JSON.stringify(doc));
  const textPad = (4 - (text.length % 4)) % 4;
  if (textPad) text = Buffer.concat([text, Buffer.alloc(textPad, 0x20)]);
  const bin = Buffer.concat(aligned);
  const chunk = (kind, data) => {
    const head = Buffer.alloc(8);
    head.writeUInt32LE(data.length, 0);
    head.write(kind, 4, 'latin1');
    return Buffer.concat([head, data]);
  };
  const body = Buffer.concat([chunk('JSON', text), chunk('BIN\0', bin)]);
  const head = Buffer.alloc(12);
  head.write('glTF', 0, 'latin1');
  head.writeUInt32LE(2, 4);
  head.writeUInt32LE(12 + body.length, 8);
  return Buffer.concat([head, body]);
}

function accessorSlice(doc, blob, accessorIdx) {
  const acc = doc.accessors[accessorIdx];
  const bv = doc.bufferViews[acc.bufferView];
  const offset = (bv.byteOffset ?? 0) + (acc.byteOffset ?? 0);
  return { acc, bv, offset };
}

// Strips morph targets + embedded animations, optionally keeps only the single primary `figure` mesh (one part, one texture),
// and optionally prunes the skin skeleton down to CORE_JOINTS by remapping vertex weights to each removed joint's nearest kept ancestor.
function packSoldierGlb(bytes, { singlePart = false, pruneJoints = false } = {}) {
  const { doc, blob } = readGlb(Buffer.from(bytes));

  // Strip morph targets and animations.
  for (const mesh of doc.meshes ?? []) {
    delete mesh.weights;
    for (const part of mesh.primitives) delete part.targets;
  }
  delete doc.animations;

  // For single-part merged mid tier, drop secondary tiny meshes (hair strands/face overlay) and keep only the main baked `figure` mesh.
  if (singlePart && doc.meshes?.length > 1) {
    const figureIdx = doc.meshes.findIndex(m => m.name === 'figure');
    if (figureIdx >= 0) {
      for (const node of doc.nodes) {
        if (node.mesh !== undefined && node.mesh !== figureIdx) {
          delete node.mesh;
          delete node.skin;
        }
      }
    }
  }

  // Optionally prune skin joints to CORE_JOINTS, remapping JOINTS_0/WEIGHTS_0 onto the nearest kept ancestor.
  const skin = doc.skins?.[0];
  let newIbmBuf = null;
  if (pruneJoints && skin) {
    const parent = new Map();
    doc.nodes.forEach((n, i) => (n.children ?? []).forEach(c => parent.set(c, i)));

    const oldJointNodes = skin.joints;
    const nodeToOldJoint = new Map(oldJointNodes.map((ni, ji) => [ni, ji]));
    const keptOldIndices = [];
    const oldToNewJoint = new Int32Array(oldJointNodes.length).fill(-1);

    for (let ji = 0; ji < oldJointNodes.length; ji++) {
      if (CORE_JOINTS.has(doc.nodes[oldJointNodes[ji]].name)) {
        oldToNewJoint[ji] = keptOldIndices.length;
        keptOldIndices.push(ji);
      }
    }
    // Map every pruned joint to its nearest kept ancestor joint.
    for (let ji = 0; ji < oldJointNodes.length; ji++) {
      if (oldToNewJoint[ji] >= 0) continue;
      let cur = parent.get(oldJointNodes[ji]);
      while (cur !== undefined) {
        const pji = nodeToOldJoint.get(cur);
        if (pji !== undefined && oldToNewJoint[pji] >= 0) {
          oldToNewJoint[ji] = oldToNewJoint[pji];
          break;
        }
        cur = parent.get(cur);
      }
      if (oldToNewJoint[ji] < 0) oldToNewJoint[ji] = 0;
    }

    // Build reduced inverseBindMatrices buffer (16 floats = 64 bytes per joint).
    const ibm = accessorSlice(doc, blob, skin.inverseBindMatrices);
    newIbmBuf = Buffer.alloc(keptOldIndices.length * 64);
    for (let k = 0; k < keptOldIndices.length; k++) {
      const srcOff = ibm.offset + keptOldIndices[k] * 64;
      blob.copy(newIbmBuf, k * 64, srcOff, srcOff + 64);
    }

    // Remap every active mesh primitive's JOINTS_0 / WEIGHTS_0 in-place in `blob`, merging duplicate joint influences.
    const activeMeshes = new Set(doc.nodes.filter(n => n.mesh !== undefined).map(n => n.mesh));
    for (const mi of activeMeshes) {
      for (const prim of doc.meshes[mi].primitives) {
        if (prim.attributes.JOINTS_0 === undefined || prim.attributes.WEIGHTS_0 === undefined) continue;
        const jSlice = accessorSlice(doc, blob, prim.attributes.JOINTS_0);
        const wSlice = accessorSlice(doc, blob, prim.attributes.WEIGHTS_0);
        const jStride = jSlice.bv.byteStride || (jSlice.acc.componentType === 5121 ? 4 : 8);
        const wStride = wSlice.bv.byteStride || 16;
        const u8 = jSlice.acc.componentType === 5121;
        for (let v = 0; v < jSlice.acc.count; v++) {
          const jOff = jSlice.offset + v * jStride;
          const wOff = wSlice.offset + v * wStride;
          const merged = new Map();
          for (let k = 0; k < 4; k++) {
            const oldJ = u8 ? blob.readUInt8(jOff + k) : blob.readUInt16LE(jOff + k * 2);
            const wt = blob.readFloatLE(wOff + k * 4);
            if (wt <= 0) continue;
            const newJ = oldToNewJoint[oldJ];
            merged.set(newJ, (merged.get(newJ) ?? 0) + wt);
          }
          const entries = [...merged.entries()].sort((a, b) => b[1] - a[1]).slice(0, 4);
          let sum = entries.reduce((s, e) => s + e[1], 0);
          if (sum <= 0) { entries.push([0, 1]); sum = 1; }
          for (let k = 0; k < 4; k++) {
            const [nj, wt] = entries[k] ?? [0, 0];
            if (u8) blob.writeUInt8(nj, jOff + k);
            else blob.writeUInt16LE(nj, jOff + k * 2);
            blob.writeFloatLE(wt / sum, wOff + k * 4);
          }
        }
      }
    }

    // Prune non-kept joint nodes from children arrays so the runtime skeleton has only CORE_JOINTS.
    const keptNodeSet = new Set(keptOldIndices.map(ji => oldJointNodes[ji]));
    for (const node of doc.nodes) {
      if (node.children) node.children = node.children.filter(c => !nodeToOldJoint.has(c) || keptNodeSet.has(c));
    }
    skin.joints = keptOldIndices.map(ji => oldJointNodes[ji]);
  }

  // Garbage-collect unused meshes, materials, textures, images, accessors, and bufferViews.
  const keep = list => {
    const map = new Map();
    return [
      idx => (map.has(idx) ? map.get(idx) : (map.set(idx, map.size), map.size - 1)),
      () => [...map.keys()].map(idx => list[idx]),
    ];
  };
  const [meshMap, meshes] = keep(doc.meshes ?? []);
  for (const node of doc.nodes) if (node.mesh !== undefined) node.mesh = meshMap(node.mesh);
  doc.meshes = meshes();

  const [matMap, mats] = keep(doc.materials ?? []);
  const [accMap, accs] = keep(doc.accessors ?? []);
  for (const mesh of doc.meshes) {
    for (const prim of mesh.primitives) {
      if (prim.material !== undefined) prim.material = matMap(prim.material);
      if (prim.indices !== undefined) prim.indices = accMap(prim.indices);
      for (const key in prim.attributes) prim.attributes[key] = accMap(prim.attributes[key]);
    }
  }
  if (skin && !newIbmBuf) skin.inverseBindMatrices = accMap(skin.inverseBindMatrices);
  doc.materials = mats();

  const [texMap, texs] = keep(doc.textures ?? []);
  for (const mat of doc.materials) {
    for (const slot of [mat.pbrMetallicRoughness?.baseColorTexture, mat.pbrMetallicRoughness?.metallicRoughnessTexture, mat.normalTexture, mat.occlusionTexture, mat.emissiveTexture]) {
      if (slot?.index !== undefined) slot.index = texMap(slot.index);
    }
  }
  doc.textures = texs();
  const [imgMap, imgs] = keep(doc.images ?? []);
  for (const tex of doc.textures) if (tex.source !== undefined) tex.source = imgMap(tex.source);
  doc.images = imgs();

  doc.accessors = accs();
  const parts = [];
  const oldViewToNew = new Map();
  const copyView = oldIdx => {
    if (oldViewToNew.has(oldIdx)) return oldViewToNew.get(oldIdx);
    const bv = doc.bufferViews[oldIdx];
    const off = bv.byteOffset ?? 0;
    const data = Buffer.from(blob.subarray(off, off + bv.byteLength));
    const idx = parts.length;
    parts.push({ view: { ...bv }, data });
    oldViewToNew.set(oldIdx, idx);
    return idx;
  };
  for (const one of [...doc.accessors, ...doc.images]) {
    if (one.bufferView !== undefined) one.bufferView = copyView(one.bufferView);
  }
  if (skin && newIbmBuf) {
    const newBvIdx = parts.length;
    parts.push({ view: { buffer: 0, byteLength: newIbmBuf.length }, data: newIbmBuf });
    const newAccIdx = doc.accessors.length;
    doc.accessors.push({ bufferView: newBvIdx, componentType: 5126, count: skin.joints.length, type: 'MAT4' });
    skin.inverseBindMatrices = newAccIdx;
  }

  return writeGlb(doc, parts);
}

function stats(file) {
  const bytes = fs.readFileSync(file);
  const { doc } = readGlb(bytes);
  const tris = (doc.meshes ?? []).reduce((s, m) => s + m.primitives.reduce((ps, p) => ps + (doc.accessors[p.indices]?.count ?? 0) / 3, 0), 0);
  const prims = (doc.meshes ?? []).reduce((s, m) => s + m.primitives.length, 0);
  const joints = doc.skins?.[0]?.joints?.length ?? 0;
  return `${Math.round(bytes.length / 1024)} KB, ${tris} tris, ${prims} prim(s), ${joints} joints`;
}

const work = fs.mkdtempSync(path.join(os.tmpdir(), 'soldiers-'));
async function bakeOne(name) {
  const w = startWorker();
  try {
    const recipe = readJson(path.join(bodiesDir, `recipes/${name}.json`));
    const whole = path.join(work, `${name}.glb`);
    await w.ask('parahuman.export_glb', { ...recipe, out: whole, onlyVisible: true });
    const raw = new Uint8Array(fs.readFileSync(whole));
    // Keep legs/boots/coat whole under dangling coat hem, but DO let covered waistcoat/shirt faces behind the coat be trimmed
    // so white waistcoat triangles never poke through simplified coat backs.
    const keepCovered = ['garment.breeches', 'garment.tall-boots', 'garment.coat'];

    // 1. Near tier (~3,100-4,000 tris, 512px atlas, full 125 joints, legs/boots kept whole under coat hem)
    const nearCopy = await makeLightCopy(raw, { triangles: NEAR.triangles, picture: NEAR.picture, keepCovered });
    const nearPath = path.join(contentDir, `people/${name}.glb`);
    fs.writeFileSync(nearPath, packSoldierGlb(nearCopy.glb, { singlePart: false, pruneJoints: false }));
    console.log(`people/${name}.glb:`, stats(nearPath));

    // 2. Mid tier (~1,000-2,000 tris, 1 part, 256px atlas, pruned 22 joints)
    const midCopy = await makeLightCopy(raw, { triangles: MID.triangles, picture: MID.picture, keepCovered, cleanFace: false });
    const midPath = path.join(contentDir, `people/${name}-mid.glb`);
    fs.writeFileSync(midPath, packSoldierGlb(midCopy.glb, { singlePart: true, pruneJoints: true }));
    console.log(`people/${name}-mid.glb:`, stats(midPath));

    // 3. Control mid tier (same merged mesh, keeping all 125 joints) for A/B joint-count measurement on -a variants
    if (name.endsWith('-a')) {
      const mid125Path = path.join(contentDir, `people/${name}-mid125.glb`);
      fs.writeFileSync(mid125Path, packSoldierGlb(midCopy.glb, { singlePart: true, pruneJoints: false }));
      console.log(`people/${name}-mid125.glb:`, stats(mid125Path));
    }
  } finally {
    w.end();
  }
}

try {
  if (!process.argv.includes('--motions')) {
    await Promise.all(SOLDIERS.map(bakeOne));
  }
  if (!process.argv.includes('--bodies-only')) {
    const w = startWorker();
    try {
      const manRecipe = readJson(path.join(bodiesDir, 'recipes/man.json'));
      const loadClip = readJson(path.join(bodiesDir, 'motions/fights/load.motion.json'));
      const outLoad = path.join(contentDir, 'people/soldier-load.glb');
      const baked = await w.ask('motion.bake', { ...manRecipe, clips: [loadClip], out: outLoad, rig: 'mpfb-123', skeletonOnly: true });
      console.log('people/soldier-load.glb:', baked.clips.map(c => c.name).join(', '), `${Math.round(fs.statSync(outLoad).size / 1024)} KB`);
    } finally {
      w.end();
    }
  }
} finally {
  fs.rmSync(work, { recursive: true, force: true });
}
