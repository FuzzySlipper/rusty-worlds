// Generates crossroads/content/first-person/ring-sword.glb: a lightweight procedural medieval arming sword
// oriented in canonical melee prop space (+Y hilt -> blade tip, +Z primary cutting edge, origin at grip center).
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const outPath = process.argv[2] ?? path.resolve(here, '../../content/first-person/ring-sword.glb');

function sub(a, b) { return [a[0] - b[0], a[1] - b[1], a[2] - b[2]]; }
function cross(a, b) { return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]; }
function norm(v) {
  const l = Math.hypot(v[0], v[1], v[2]) || 1;
  return [v[0] / l, v[1] / l, v[2] / l];
}

class MeshBuilder {
  constructor() {
    this.pos = [];
    this.nrm = [];
    this.uv = [];
    this.idx = [];
  }

  addTri(a, b, c, nA, nB, nC, uvA = [0, 0], uvB = [1, 0], uvC = [0, 1]) {
    const base = this.pos.length / 3;
    const faceN = nA ?? norm(cross(sub(b, a), sub(c, a)));
    this.pos.push(...a, ...b, ...c);
    this.nrm.push(...(nA ?? faceN), ...(nB ?? faceN), ...(nC ?? faceN));
    this.uv.push(...uvA, ...uvB, ...uvC);
    this.idx.push(base, base + 1, base + 2);
  }

  addQuad(a, b, c, d, nA, nB, nC, nD) {
    const faceN = nA ?? norm(cross(sub(b, a), sub(c, a)));
    this.addTri(a, b, c, nA ?? faceN, nB ?? faceN, nC ?? faceN, [0, 0], [1, 0], [1, 1]);
    this.addTri(a, c, d, nA ?? faceN, nC ?? faceN, nD ?? faceN, [0, 0], [1, 1], [0, 1]);
  }

  addBox(cx, cy, cz, sx, sy, sz) {
    const hx = sx / 2, hy = sy / 2, hz = sz / 2;
    const p = (dx, dy, dz) => [cx + dx * hx, cy + dy * hy, cz + dz * hz];
    // +X, -X, +Y, -Y, +Z, -Z (CCW outward)
    this.addQuad(p(1, -1, 1), p(1, -1, -1), p(1, 1, -1), p(1, 1, 1), [1, 0, 0], [1, 0, 0], [1, 0, 0], [1, 0, 0]);
    this.addQuad(p(-1, -1, -1), p(-1, -1, 1), p(-1, 1, 1), p(-1, 1, -1), [-1, 0, 0], [-1, 0, 0], [-1, 0, 0], [-1, 0, 0]);
    this.addQuad(p(-1, 1, 1), p(1, 1, 1), p(1, 1, -1), p(-1, 1, -1), [0, 1, 0], [0, 1, 0], [0, 1, 0], [0, 1, 0]);
    this.addQuad(p(-1, -1, -1), p(1, -1, -1), p(1, -1, 1), p(-1, -1, 1), [0, -1, 0], [0, -1, 0], [0, -1, 0], [0, -1, 0]);
    this.addQuad(p(-1, -1, 1), p(1, -1, 1), p(1, 1, 1), p(-1, 1, 1), [0, 0, 1], [0, 0, 1], [0, 0, 1], [0, 0, 1]);
    this.addQuad(p(1, -1, -1), p(-1, -1, -1), p(-1, 1, -1), p(1, 1, -1), [0, 0, -1], [0, 0, -1], [0, 0, -1], [0, 0, -1]);
  }

  addCylinderY(y0, y1, rx0, rz0, rx1, rz1, segs = 12) {
    for (let i = 0; i < segs; i++) {
      const a0 = (i / segs) * Math.PI * 2;
      const a1 = ((i + 1) / segs) * Math.PI * 2;
      const c0 = Math.cos(a0), s0 = Math.sin(a0);
      const c1 = Math.cos(a1), s1 = Math.sin(a1);
      const b0 = [c0 * rx0, y0, s0 * rz0];
      const b1 = [c1 * rx0, y0, s1 * rz0];
      const t1 = [c1 * rx1, y1, s1 * rz1];
      const t0 = [c0 * rx1, y1, s0 * rz1];
      const n0 = norm([c0 / rx0, 0, s0 / rz0]);
      const n1 = norm([c1 / rx1, 0, s1 / rz1]);
      // Winding outward around +Y: b0 -> t0 -> t1 -> b1
      this.addQuad(b0, t0, t1, b1, n0, n0, n1, n1);
      // Caps
      this.addTri([0, y0, 0], b0, b1, [0, -1, 0], [0, -1, 0], [0, -1, 0]);
      this.addTri([0, y1, 0], t1, t0, [0, 1, 0], [0, 1, 0], [0, 1, 0]);
    }
  }
}

// 1. Leather-wrapped slightly oval hilt (y = -0.115 .. +0.075, grip center at y = -0.02, radius ~0.014-0.017)
const hilt = new MeshBuilder();
hilt.addCylinderY(-0.115, -0.02, 0.0125, 0.0155, 0.0135, 0.0175, 14);
hilt.addCylinderY(-0.02, 0.075, 0.0135, 0.0175, 0.014, 0.0185, 14);

// 2. Brass crossguard & wheel pommel (guard extends along Z in blade plane, y = +0.082)
const brass = new MeshBuilder();
brass.addBox(0, 0.082, 0, 0.024, 0.018, 0.165);
// Slight flared quillon tips
brass.addBox(0, 0.082, 0.086, 0.028, 0.022, 0.014);
brass.addBox(0, 0.082, -0.086, 0.028, 0.022, 0.014);
// Pommel collar & wheel
brass.addCylinderY(-0.128, -0.112, 0.015, 0.018, 0.013, 0.016, 12);
brass.addCylinderY(-0.156, -0.126, 0.020, 0.025, 0.022, 0.027, 14);

// 3. Tapered double-edged diamond-section steel blade (y = 0.091 .. 0.84, sharp edges at +Z and -Z)
const blade = new MeshBuilder();
const sections = [
  { y: 0.091, hx: 0.0060, hz: 0.025 },
  { y: 0.34,  hx: 0.0052, hz: 0.022 },
  { y: 0.62,  hx: 0.0044, hz: 0.017 },
  { y: 0.74,  hx: 0.0036, hz: 0.013 },
];
const ring = (s) => [
  [0, s.y, s.hz],   // +Z front cutting edge
  [s.hx, s.y, 0],   // +X right ridge
  [0, s.y, -s.hz],  // -Z back edge
  [-s.hx, s.y, 0],  // -X left ridge
];
for (let i = 0; i < sections.length - 1; i++) {
  const r0 = ring(sections[i]);
  const r1 = ring(sections[i + 1]);
  for (let k = 0; k < 4; k++) {
    const kn = (k + 1) % 4;
    // Outward winding looking from outside: r0[k] -> r0[kn] -> r1[kn] -> r1[k]
    blade.addQuad(r0[k], r0[kn], r1[kn], r1[k]);
  }
}
// Pointed tip at y = 0.85
const tip = [0, 0.85, 0];
const topRing = ring(sections[sections.length - 1]);
for (let k = 0; k < 4; k++) {
  const kn = (k + 1) % 4;
  blade.addTri(topRing[k], topRing[kn], tip);
}
// Base cap of blade inside guard
const botRing = ring(sections[0]);
blade.addTri(botRing[0], botRing[2], botRing[1], [0, -1, 0], [0, -1, 0], [0, -1, 0]);
blade.addTri(botRing[0], botRing[3], botRing[2], [0, -1, 0], [0, -1, 0], [0, -1, 0]);

// Pack into glTF 2.0 binary GLB
const binParts = [];
let byteOffset = 0;
const bufferViews = [];
const accessors = [];

function pushBuffer(typedArray, target) {
  const raw = Buffer.from(typedArray.buffer, typedArray.byteOffset, typedArray.byteLength);
  const pad = (4 - (raw.length % 4)) % 4;
  const buf = pad ? Buffer.concat([raw, Buffer.alloc(pad)]) : raw;
  const viewIdx = bufferViews.length;
  const view = { buffer: 0, byteOffset, byteLength: raw.length };
  if (target) view.target = target;
  bufferViews.push(view);
  binParts.push(buf);
  byteOffset += buf.length;
  return viewIdx;
}

function addVec3Accessor(arr, withBounds = false) {
  const f32 = new Float32Array(arr);
  const viewIdx = pushBuffer(f32, 34962);
  const acc = { bufferView: viewIdx, componentType: 5126, count: arr.length / 3, type: 'VEC3' };
  if (withBounds) {
    const min = [Infinity, Infinity, Infinity], max = [-Infinity, -Infinity, -Infinity];
    for (let i = 0; i < arr.length; i += 3) {
      for (let k = 0; k < 3; k++) {
        if (arr[i + k] < min[k]) min[k] = arr[i + k];
        if (arr[i + k] > max[k]) max[k] = arr[i + k];
      }
    }
    acc.min = min;
    acc.max = max;
  }
  const idx = accessors.length;
  accessors.push(acc);
  return idx;
}

function addVec2Accessor(arr) {
  const f32 = new Float32Array(arr);
  const viewIdx = pushBuffer(f32, 34962);
  const idx = accessors.length;
  accessors.push({ bufferView: viewIdx, componentType: 5126, count: arr.length / 2, type: 'VEC2' });
  return idx;
}

function addIndexAccessor(arr) {
  const u16 = new Uint16Array(arr);
  const viewIdx = pushBuffer(u16, 34963);
  const idx = accessors.length;
  accessors.push({ bufferView: viewIdx, componentType: 5123, count: arr.length, type: 'SCALAR' });
  return idx;
}

function makePrimitive(builder, material) {
  return {
    attributes: {
      POSITION: addVec3Accessor(builder.pos, true),
      NORMAL: addVec3Accessor(builder.nrm, false),
      TEXCOORD_0: addVec2Accessor(builder.uv),
    },
    indices: addIndexAccessor(builder.idx),
    material,
  };
}

const doc = {
  asset: { version: '2.0', generator: 'crossroads-ring-sword/1' },
  scene: 0,
  scenes: [{ name: 'ring_sword', nodes: [0] }],
  nodes: [
    { name: 'ring_sword', children: [1, 2, 3] },
    { name: 'hilt', mesh: 0 },
    { name: 'guard', mesh: 1 },
    { name: 'blade', mesh: 2 },
  ],
  meshes: [
    { name: 'hilt', primitives: [makePrimitive(hilt, 0)] },
    { name: 'guard', primitives: [makePrimitive(brass, 1)] },
    { name: 'blade', primitives: [makePrimitive(blade, 2)] },
  ],
  materials: [
    { name: 'leather_grip', pbrMetallicRoughness: { baseColorFactor: [0.24, 0.14, 0.08, 1], metallicFactor: 0.05, roughnessFactor: 0.82 } },
    { name: 'brass_fittings', pbrMetallicRoughness: { baseColorFactor: [0.68, 0.54, 0.24, 1], metallicFactor: 0.78, roughnessFactor: 0.34 } },
    { name: 'forged_steel', pbrMetallicRoughness: { baseColorFactor: [0.76, 0.79, 0.84, 1], metallicFactor: 0.84, roughnessFactor: 0.26 } },
  ],
  accessors,
  bufferViews,
  buffers: [{ byteLength: byteOffset }],
};

const jsonRaw = Buffer.from(JSON.stringify(doc), 'utf8');
const jsonPad = (4 - (jsonRaw.length % 4)) % 4;
const jsonChunkData = jsonPad ? Buffer.concat([jsonRaw, Buffer.alloc(jsonPad, 0x20)]) : jsonRaw;
const binChunkData = Buffer.concat(binParts);

const totalLength = 12 + 8 + jsonChunkData.length + 8 + binChunkData.length;
const out = Buffer.alloc(totalLength);
out.write('glTF', 0, 'latin1');
out.writeUInt32LE(2, 4);
out.writeUInt32LE(totalLength, 8);
out.writeUInt32LE(jsonChunkData.length, 12);
out.write('JSON', 16, 'latin1');
jsonChunkData.copy(out, 20);
const binOff = 20 + jsonChunkData.length;
out.writeUInt32LE(binChunkData.length, binOff);
out.write('BIN\0', binOff + 4, 'latin1');
binChunkData.copy(out, binOff + 8);

fs.mkdirSync(path.dirname(outPath), { recursive: true });
fs.writeFileSync(outPath, out);
console.log(JSON.stringify({
  out: outPath,
  bytes: out.length,
  triangles: (hilt.idx.length + brass.idx.length + blade.idx.length) / 3,
}));
