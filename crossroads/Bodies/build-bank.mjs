// Builds Crossroads' canonical ue5-core-82 motion bank via Asset Studio (`studio motion build-bank`).
//
// Keeps one thin Crossroads-specific pre-step until Asset Studio adds native `sitOn`:
//   - generates per-frame `motions/sit-<frame>.motion.json` fitted to Crossroads' 0.48 m seat height
//     from each frame's `ue5-core-82` reference skeleton.
//
// Usage:
//   STUDIO=/path/to/asset-studio node crossroads/Bodies/build-bank.mjs [--cache-dir <dir>] [--motions-only] [--only <pack>] [--force]
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const outDir = path.resolve(here, '../content/people');
const bankPath = path.join(here, 'bank.json');
const bank = JSON.parse(fs.readFileSync(bankPath, 'utf8'));

const SeatHeightM = 0.48;
const FleshShareOfPelvis = 0.087;

function worldJointsOf(glbFile) {
  const bytes = fs.readFileSync(glbFile);
  const doc = JSON.parse(bytes.toString('utf8', 20, 20 + bytes.readUInt32LE(12)));
  const nodes = doc.nodes;
  const parent = new Map(nodes.flatMap((n, i) => (n.children ?? []).map(c => [c, i])));
  const qMul = (a, b) => [
    a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
    a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
    a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
    a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
  ];
  const qRot = ([x, y, z, w], [a, b, c]) => {
    const t = [2 * (y * c - z * b), 2 * (z * a - x * c), 2 * (x * b - y * a)];
    return [a + w * t[0] + y * t[2] - z * t[1], b + w * t[1] + z * t[0] - x * t[2], c + w * t[2] + x * t[1] - y * t[0]];
  };
  return name => {
    const chain = [];
    for (let i = nodes.findIndex(n => n.name === name); i !== undefined && i >= 0; i = parent.get(i)) chain.push(nodes[i]);
    chain.reverse();
    let p = [0, 0, 0], q = [0, 0, 0, 1];
    for (const n of chain) {
      const t = n.translation ?? [0, 0, 0];
      const r = n.rotation ?? [0, 0, 0, 1];
      const tp = qRot(q, t);
      p = [p[0] + tp[0], p[1] + tp[1], p[2] + tp[2]];
      q = qMul(q, r);
    }
    return p;
  };
}

function sitOn(spec, seat, at) {
  const far = (a, b) => Math.hypot(...at(a).map((v, i) => v - at(b)[i]));
  const hips = at('pelvis')[1];
  const hip = seat + FleshShareOfPelvis * hips;
  const drop = at('thigh_l')[1] - hip;
  const knee = at('foot_l')[1] + far('calf_l', 'foot_l');
  const bend = Math.acos(Math.min(1, Math.max(-0.2, (hip - knee) / far('thigh_l', 'calf_l')))) * 180 / Math.PI;
  return {
    ...spec,
    stance: {
      ...spec.stance,
      values: {
        ...spec.stance.values,
        'pelvis.height': +(-drop).toFixed(5),
        'L.leg.raise': +bend.toFixed(4),
        'R.leg.raise': +bend.toFixed(4),
        'L.knee.bend': +bend.toFixed(4),
        'R.knee.bend': +bend.toFixed(4),
      },
    },
  };
}

function generatePerFrameSitSpecs() {
  const baseSit = JSON.parse(fs.readFileSync(path.join(here, 'motions/sit.motion.json'), 'utf8'));
  for (const [frameId, frame] of Object.entries(bank.frames)) {
    const refBody = bank.bodies[frame.referenceBody];
    const refGlb = path.join(outDir, refBody.model ?? `${frame.referenceBody}.glb`);
    if (!fs.existsSync(refGlb)) continue;
    const fitted = sitOn(baseSit, SeatHeightM, worldJointsOf(refGlb));
    fitted.id = `sit-${frameId}`;
    fitted.description = `Sitting upright fitted to ${SeatHeightM} m seat for frame ${frameId} (generated from sit.motion.json by build-bank.mjs).`;
    fs.writeFileSync(path.join(here, `motions/sit-${frameId}.motion.json`), JSON.stringify(fitted, null, 2) + '\n');
  }
}

const studio = process.env.STUDIO;
if (!studio) throw new Error('Set STUDIO to the folder of an Asset Studio checkout (e.g. STUDIO=/path/to/asset-studio).');
const studioBin = path.join(studio, 'bin/studio');

const args = process.argv.slice(2);
const hasFlag = flag => args.some(a => a === flag || a.startsWith(`${flag}=`));
const ownsCacheDir = !hasFlag('--cache-dir');
const cacheDir = ownsCacheDir ? fs.mkdtempSync(path.join(os.tmpdir(), 'crossroads-motion-bank-')) : null;
const defaultFlags = [
  ...(cacheDir ? ['--cache-dir', cacheDir] : []),
  ...(!hasFlag('--report-path') ? ['--report-path', 'none'] : []),
];

try {
  const missingBody = Object.values(bank.frames).some(
    f => !fs.existsSync(path.join(outDir, bank.bodies[f.referenceBody].model ?? `${f.referenceBody}.glb`)),
  );
  if (missingBody && !hasFlag('--motions-only')) {
    execFileSync(studioBin, ['motion', 'build-bank', bankPath, '--out-dir', outDir, ...defaultFlags, '--only', 'tall-man:base'], { stdio: 'inherit' });
  }
  generatePerFrameSitSpecs();
  execFileSync(studioBin, ['motion', 'build-bank', bankPath, '--out-dir', outDir, ...defaultFlags, ...args], { stdio: 'inherit' });
} finally {
  if (cacheDir) fs.rmSync(cacheDir, { recursive: true, force: true });
}
