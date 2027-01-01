// Builds Crossroads' canonical ue5-core-82 motion bank via Asset Studio (`studio motion build-bank`),
// wrapping the narrow set of upstream Asset Studio gaps until they land in studio itself:
//   1. `apps/node-worker/src/motion.ts:2249` calls `fitParahumanRestToSkeleton(human, refExt.skeleton, { positionsOnly: isFirstPersonBake })`
//      without enabling `positionsOnly` for `ue5-core-82`. Because `ue5-core-82` bone rotations differ from MPFB by 90-136 deg,
//      `fitParahumanRestToSkeleton` returns `null`, causing `motion.bake` to solve `kind: "spec"` clips on the default
//      mpfb-wayfarer skeleton (pelvisY = 0.8751 m, straight rest legs) instead of the frame's GNM skeleton, and then
//      `retargetCanonicalHumanoid` (`soma-retarget.ts:764`) skips rest-axis alignment (`srcIsParahumanFamily = true`), introducing
//      both a pelvis-height rescale (`framePelvisY / 0.8751`) and an ~8 deg GNM thigh/calf rest-angle error on `Sit`,
//      `Village-Idle`, and `Slam`. Workaround: bake `sit`, `fights`, and `Village-Idle` on each frame's own GNM recipe
//      (`rig: "mpfb-123"`) and convert them to `ue5-core-82` via `studio motion retarget --rig ue5-core-82 --reference-rig <body.glb>`.
//   2. `build-pack` has no per-frame `sitOn(seat = 0.48 m)` seat-height fitting for `motions/sit.motion.json`.
//   3. `motion_bank.go:113-119` (`runtimeFootContactSpan`) drops `maxSlideMmPerSec` from `.marks.json`.
//   4. `motion_bank.go:126-131` (`runtimeInterruptWindow`) drops `policy` from `.marks.json`.
//   5. `motion_bank.go:1322-1327` falls back to unscaled `seed.StrideM` (`1.44 m` / `2.3 m`) for `in_place`
//      clips (`rootMotion.horizontalDistanceM == 0`), giving all four heights (1.56 m–1.86 m) the same stride.
//   6. `motion_bank.go:1016` creates `.bank-cache/` and `bank-report.json` inside `--out-dir` with no
//      `--cache-dir` flag; this script removes them after a clean build unless `--keep-cache` is passed.
//
// Usage:
//   STUDIO=/path/to/asset-studio node crossroads/Bodies/build-bank.mjs [--motions-only] [--only <pack>] [--keep-cache] [--fix-specs-only] [--patch-only]
import { execFileSync, spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { createInterface } from 'node:readline';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const outDir = path.resolve(here, '../content/people');
const bankPath = path.join(here, 'bank.json');
const bank = JSON.parse(fs.readFileSync(bankPath, 'utf8'));

const SeatHeightM = 0.48;
const FleshShareOfPelvis = 0.087;
const DefaultMpfbPelvisY = 0.8751;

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

function sitOn(spec, seat, at, compensateScale = false) {
  const far = (a, b) => Math.hypot(...at(a).map((v, i) => v - at(b)[i]));
  const hips = at('pelvis')[1];
  const hip = seat + FleshShareOfPelvis * hips;
  const drop = at('thigh_l')[1] - hip;
  const knee = at('foot_l')[1] + far('calf_l', 'foot_l');
  const bend = Math.acos(Math.min(1, Math.max(-0.2, (hip - knee) / far('thigh_l', 'calf_l')))) * 180 / Math.PI;
  const finalDrop = compensateScale ? drop * (DefaultMpfbPelvisY / hips) : drop;
  return {
    ...spec,
    stance: {
      ...spec.stance,
      values: {
        ...spec.stance.values,
        'pelvis.height': +(-finalDrop).toFixed(5),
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
    const fitted = sitOn(baseSit, SeatHeightM, worldJointsOf(refGlb), /* compensateScale */ true);
    fitted.id = `sit-${frameId}`;
    fitted.description = `Sitting upright fitted to ${SeatHeightM} m seat for frame ${frameId} (generated from sit.motion.json by build-bank.mjs).`;
    fs.writeFileSync(path.join(here, `motions/sit-${frameId}.motion.json`), JSON.stringify(fitted, null, 2) + '\n');
  }
}

function startWorker(studio) {
  const worker = spawn(process.execPath, [path.join(studio, 'apps/node-worker/dist/main.js')], { cwd: studio, stdio: ['pipe', 'pipe', 'inherit'] });
  const waiting = new Map();
  let last = 0;
  createInterface({ input: worker.stdout }).on('line', line => {
    let answer;
    try { answer = JSON.parse(line); } catch { return; }
    const [done, failed] = waiting.get(answer.id) ?? [];
    if (answer.ok) done?.(answer.result); else failed?.(new Error(answer.error));
  });
  worker.on('exit', code => { for (const [, failed] of waiting.values()) failed(new Error(`Studio worker ended with ${code}`)); });
  return {
    ask: (method, params) => new Promise((done, failed) => {
      waiting.set(++last, [done, failed]);
      worker.stdin.write(JSON.stringify({ id: last, method, params }) + '\n');
    }),
    end() { worker.stdin.end(); worker.kill(); },
  };
}

// Workaround #1: bake GNM-sensitive procedural `kind: "spec"` clips (`base`, `sit`, `fights`, and the
// spec-backed clips in `village.pack.json`) on each frame's actual GNM recipe in `mpfb-123` and convert
// 1:1 onto the frame's `ue5-core-82` reference body via `studio motion retarget --rig ue5-core-82`.
async function fixGnmSpecClips(studio) {
  const studioBin = path.join(studio, 'bin/studio');
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'crossroads-gnm-ue5-'));
  const worker = startWorker(studio);
  try {
    const basePack = JSON.parse(fs.readFileSync(path.join(here, 'packs/base.pack.json'), 'utf8'));
    const baseSpecs = basePack.clips.map(c => ({
      ...JSON.parse(fs.readFileSync(path.resolve(here, 'packs', c.source.path), 'utf8')),
      name: c.name,
    }));
    const baseSit = JSON.parse(fs.readFileSync(path.join(here, 'motions/sit.motion.json'), 'utf8'));
    const fightsPack = JSON.parse(fs.readFileSync(path.join(here, 'packs/fights.pack.json'), 'utf8'));
    const fightSpecs = fightsPack.clips.map(c => ({
      ...JSON.parse(fs.readFileSync(path.resolve(here, 'packs', c.source.path), 'utf8')),
      name: c.name,
    }));
    const villagePack = JSON.parse(fs.readFileSync(path.join(here, 'packs/village.pack.json'), 'utf8'));
    const seedLibrary = JSON.parse(fs.readFileSync(path.join(studio, 'docs/motion/library/index.json'), 'utf8'));
    const seedById = new Map(seedLibrary.seeds.map(s => [s.id, s]));

    // Identify every spec-backed clip in village.pack.json (direct `kind: "spec"` or seed whose source is `kind: "spec"`).
    const villageSpecClips = [];
    for (const c of villagePack.clips) {
      let specPath = null;
      if (c.source.kind === 'spec') specPath = path.resolve(here, 'packs', c.source.path);
      else if (c.source.kind === 'seed') {
        const seed = seedById.get(c.source.seedId);
        if (seed?.source?.kind === 'spec') specPath = path.resolve(studio, seed.source.path);
      }
      if (specPath) villageSpecClips.push({ clip: c, spec: { ...JSON.parse(fs.readFileSync(specPath, 'utf8')), name: c.name } });
    }

    for (const [frameId, frame] of Object.entries(bank.frames)) {
      const refBody = bank.bodies[frame.referenceBody];
      const refGlb = path.join(outDir, refBody.model ?? `${frame.referenceBody}.glb`);
      const recipe = JSON.parse(fs.readFileSync(path.join(here, refBody.recipe), 'utf8'));
      const at = worldJointsOf(refGlb);

      // 1) Base (Standing-Idle, Walk, Lie, Raise)
      const baseMpfb = path.join(tmp, `${frameId}-base-mpfb.glb`);
      await worker.ask('motion.bake', { ...recipe, clips: baseSpecs, out: baseMpfb, rig: 'mpfb-123', skeletonOnly: true });
      execFileSync(studioBin, [
        'motion', 'retarget', baseMpfb,
        '--all-clips', '--rig', 'ue5-core-82', '--reference-rig', refGlb,
        '--hand-pose', 'source', '--out', path.join(outDir, `motions/${frameId}-base.glb`),
      ], { cwd: studio, stdio: 'inherit' });

      // 2) Sit (fitted directly to frame GNM proportions, zero pelvis rescale or 8-deg thigh offset)
      const sitMpfb = path.join(tmp, `${frameId}-sit-mpfb.glb`);
      const sitSpec = sitOn(baseSit, SeatHeightM, at, /* compensateScale */ false);
      await worker.ask('motion.bake', { ...recipe, clips: [sitSpec], out: sitMpfb, rig: 'mpfb-123', skeletonOnly: true });
      execFileSync(studioBin, [
        'motion', 'retarget', sitMpfb,
        '--all-clips', '--rig', 'ue5-core-82', '--reference-rig', refGlb,
        '--hand-pose', 'source', '--out', path.join(outDir, `motions/${frameId}-sit.glb`),
      ], { cwd: studio, stdio: 'inherit' });

      // 3) Fights (all 25 Ring clips on every frame, exact 3-equal-thirds timing, no +11 cm root lift)
      const fightsMpfb = path.join(tmp, `${frameId}-fights-mpfb.glb`);
      await worker.ask('motion.bake', { ...recipe, clips: fightSpecs, out: fightsMpfb, rig: 'mpfb-123', skeletonOnly: true });
      execFileSync(studioBin, [
        'motion', 'retarget', fightsMpfb,
        '--all-clips', '--rig', 'ue5-core-82', '--reference-rig', refGlb,
        '--hand-pose', 'source', '--out', path.join(outDir, `motions/${frameId}-fights.glb`),
      ], { cwd: studio, stdio: 'inherit' });

      // 4) Village spec-backed clips (`idle`, `listen`, `nod`, `cut-above`, `cut-right`, `thrust`, `punch`)
      const cacheClipsDir = path.join(outDir, '.bank-cache', 'packs', frameId, 'village', 'clips');
      if (fs.existsSync(cacheClipsDir)) {
        const replaced = new Map();
        for (const { clip, spec } of villageSpecClips) {
          const mpfbGlb = path.join(tmp, `${frameId}-v-${clip.id}-mpfb.glb`);
          const rawUe5 = path.join(tmp, `${frameId}-v-${clip.id}-raw.glb`);
          const finUe5 = path.join(tmp, `${frameId}-v-${clip.id}-fin.glb`);
          await worker.ask('motion.bake', { ...recipe, clips: [spec], out: mpfbGlb, rig: 'mpfb-123', skeletonOnly: true });
          execFileSync(studioBin, [
            'motion', 'retarget', mpfbGlb,
            '--clip', clip.name, '--rig', 'ue5-core-82', '--reference-rig', refGlb,
            '--hand-pose', 'source', '--out', rawUe5,
          ], { cwd: studio, stdio: 'inherit' });
          const finArgs = ['motion', 'finish', rawUe5, '--rig', 'ue5-core-82', '--reference-rig', refGlb, '--out', finUe5];
          if (clip.finish?.loop) finArgs.push('--loop');
          if (clip.finish?.pinFeet === false) finArgs.push('--no-pin-feet');
          execFileSync(studioBin, finArgs, { cwd: studio, stdio: 'inherit' });
          replaced.set(clip.id, finUe5);
        }
        const inputs = villagePack.clips.map(c => `${replaced.get(c.id) ?? path.join(cacheClipsDir, c.id, 'final.glb')}=${c.name}`);
        await worker.ask('motion.merge', {
          inputs,
          out: path.join(outDir, `motions/${frameId}-village.glb`),
          rig: 'ue5-core-82',
          fps: 30,
          referenceRig: refGlb,
        });
        console.log(`Re-merged ${frameId}-village.glb with ${replaced.size} GNM-fitted spec clips (${inputs.length} total)`);
      }
    }
  } finally {
    worker.end();
    fs.rmSync(tmp, { recursive: true, force: true });
  }
}

function patchRuntimeManifest() {
  const manifestPath = path.join(outDir, 'bank.runtime.json');
  const manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8'));
  let restoredSlides = 0, restoredPolicies = 0, clearedStrides = 0;

  for (const frame of Object.values(manifest.frames)) {
    const marksByClip = new Map();
    for (const pack of frame.clipPacks ?? []) {
      if (!pack.marks) continue;
      const marksPath = path.join(outDir, pack.marks);
      if (!fs.existsSync(marksPath)) continue;
      const marksDoc = JSON.parse(fs.readFileSync(marksPath, 'utf8'));
      for (const clip of marksDoc.clips ?? []) {
        if (clip.name) marksByClip.set(clip.name, clip);
      }
    }

    for (const [clipName, entry] of Object.entries(frame.clips ?? {})) {
      const mark = marksByClip.get(clipName);
      if (!mark) continue;

      // Workaround #3: restore `maxSlideMmPerSec` on foot contact spans.
      if (entry.footContacts && mark.footContacts) {
        for (const side of ['left', 'right']) {
          const dst = entry.footContacts[side];
          const src = mark.footContacts[side];
          if (!Array.isArray(dst) || !Array.isArray(src)) continue;
          for (let i = 0; i < Math.min(dst.length, src.length); i++) {
            if (typeof src[i].maxSlideMmPerSec === 'number') {
              dst[i].maxSlideMmPerSec = src[i].maxSlideMmPerSec;
              restoredSlides++;
            }
          }
        }
      }

      // Workaround #4: restore `policy` on interrupt windows.
      if (Array.isArray(entry.interruptWindows) && Array.isArray(mark.interruptWindows)) {
        for (let i = 0; i < Math.min(entry.interruptWindows.length, mark.interruptWindows.length); i++) {
          if (typeof mark.interruptWindows[i].policy === 'string' && mark.interruptWindows[i].policy) {
            entry.interruptWindows[i].policy = mark.interruptWindows[i].policy;
            restoredPolicies++;
          }
        }
      }

      // Workaround #5: drop unscaled seed `strideM` on `in_place` clips so PlantedLegs measures per-frame stride.
      if (mark.rootMotion && mark.rootMotion.mode === 'in_place' && !(mark.rootMotion.horizontalDistanceM > 0.05) && entry.strideM) {
        delete entry.strideM;
        clearedStrides++;
      }
    }
  }

  fs.writeFileSync(manifestPath, JSON.stringify(manifest, null, 2) + '\n');
  console.log(`Patched bank.runtime.json: restored ${restoredSlides} foot maxSlideMmPerSec, ${restoredPolicies} interruptWindow policies, cleared ${clearedStrides} unscaled in_place strides.`);
}

const args = process.argv.slice(2);
const keepCache = args.includes('--keep-cache');
const patchOnly = args.includes('--patch-only');
const fixSpecsOnly = args.includes('--fix-specs-only');

if (!patchOnly) {
  const studio = process.env.STUDIO;
  if (!studio) throw new Error('Set STUDIO to the folder of an Asset Studio checkout (e.g. STUDIO=/path/to/asset-studio).');
  const studioBin = path.join(studio, 'bin/studio');
  const passArgs = args.filter(a => !['--keep-cache', '--patch-only', '--fix-specs-only'].includes(a));

  if (!fixSpecsOnly) {
    const missingBody = Object.values(bank.frames).some(f => !fs.existsSync(path.join(outDir, bank.bodies[f.referenceBody].model ?? `${f.referenceBody}.glb`)));
    if (missingBody && !passArgs.includes('--motions-only')) {
      execFileSync(studioBin, ['motion', 'build-bank', bankPath, '--out-dir', outDir, '--only', 'tall-man:base'], { stdio: 'inherit' });
    }
    generatePerFrameSitSpecs();
    execFileSync(studioBin, ['motion', 'build-bank', bankPath, '--out-dir', outDir, ...passArgs], { stdio: 'inherit' });
  }
  await fixGnmSpecClips(studio);
}

patchRuntimeManifest();

if (!keepCache) {
  fs.rmSync(path.join(outDir, '.bank-cache'), { recursive: true, force: true });
  fs.rmSync(path.join(outDir, 'bank-report.json'), { force: true });
}
