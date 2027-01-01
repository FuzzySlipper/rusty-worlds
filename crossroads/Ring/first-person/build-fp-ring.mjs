// Rebuilds Crossroads' Ring first-person fp-view-68 arms, sword, weapon rig, and combat clip pack via Asset Studio CLI:
//   STUDIO=/path/to/asset-studio node crossroads/Ring/first-person/build-fp-ring.mjs [--clips-only] [--preview-dir DIR]
// No local paths are hardcoded into runtime game files; outputs go to crossroads/content/first-person/.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, '../../..');
const studioDir = process.env.STUDIO;
if (!studioDir) throw new Error('Set STUDIO to the folder of a built Asset Studio checkout (containing bin/studio).');
const studioBin = path.join(studioDir, 'bin/studio');
if (!fs.existsSync(studioBin)) throw new Error(`Asset Studio CLI not found at ${studioBin}`);

const args = process.argv.slice(2);
const clipsOnly = args.includes('--clips-only');
const previewIdx = args.indexOf('--preview-dir');
const previewDir = previewIdx >= 0 ? path.resolve(args[previewIdx + 1]) : null;

const contentDir = path.join(repoRoot, 'crossroads/content/first-person');
fs.mkdirSync(contentDir, { recursive: true });

const recipePath = path.join(repoRoot, 'crossroads/Bodies/recipes/guard.json');
const armsGlb = path.join(contentDir, 'ring-arms.glb');
const swordGlb = path.join(contentDir, 'ring-sword.glb');
const swordMeta = path.join(here, 'ring-sword.meta.json');
const swordRig = path.join(here, 'ring-sword.weapon-rig.json');
const fpsContext = path.join(here, 'fps-context.json');
const clipsPackGlb = path.join(contentDir, 'ring-sword-clips.glb');

const clipSpecs = [
  'fps_sword_idle.motion.json',
  'fps_sword_slash_rl.motion.json',
  'fps_sword_slash_lr.motion.json',
  'fps_sword_overhead.motion.json',
  'fps_sword_guard.motion.json',
  'fps_sword_guard_jolt.motion.json',
  'fps_sword_open.motion.json',
];

function runStudio(studioArgs) {
  const out = execFileSync(studioBin, studioArgs, {
    cwd: studioDir,
    encoding: 'utf8',
    maxBuffer: 1 << 26,
    stdio: ['ignore', 'pipe', 'inherit'],
  });
  return out;
}

const work = fs.mkdtempSync(path.join(os.tmpdir(), 'crossroads-fp-ring-'));
try {
  if (!clipsOnly) {
    console.log('1. Exporting headless guard GLB and converting onto fp-view-68...');
    const headlessGlb = path.join(work, 'guard-headless.glb');
    runStudio([
      'parahuman', 'export-glb',
      '--recipe', recipePath,
      '--headless',
      '--triangle-budget', '20000',
      '--max-weights', '4',
      '--out', headlessGlb,
      '--json',
    ]);
    const conv = JSON.parse(runStudio([
      'motion', 'convert-rig',
      headlessGlb,
      '--rig', 'fp-view-68',
      '--out', armsGlb,
      '--json',
    ]));
    if (!conv.ok || conv.targetJointCount !== 68) {
      throw new Error(`convert-rig failed or wrong joint count: ${JSON.stringify(conv)}`);
    }
    console.log(`   ring-arms.glb: ${conv.targetJointCount} joints, ${conv.bytes} bytes, eyeAnchorM=${JSON.stringify(conv.eyeAnchorM)}`);

    console.log('2. Generating procedural arming sword GLB & solving grip on fp-view-68...');
    execFileSync(process.execPath, [path.join(here, 'make-sword.mjs'), swordGlb], { stdio: 'inherit' });
    runStudio([
      'motion', 'weapon-init',
      swordGlb,
      '--recipe', 'sword',
      '--handle-axis', '+Y',
      '--out', swordMeta,
      '--json',
    ]);
    const grip = JSON.parse(runStudio([
      'motion', 'grip',
      swordGlb,
      '--rig-glb', armsGlb,
      '--recipe', 'sword',
      '--weapon-rig', swordMeta,
      '--stop', 'mid',
      '--weapon-scale', '1.35',
      '--out-weapon-rig', swordRig,
      ...(previewDir ? ['--proof', path.join(previewDir, 'ring-sword-grip-proof.png'), '--weapon-gizmos'] : []),
      '--json',
    ]));
    console.log(`   grip score=${grip.gripJson?.fit?.score}, maxPenetrationMm=${grip.gripJson?.fit?.maxPenetrationMm}`);
  }

  console.log('3. Validating all 7 Ring combat clip specs (studio motion validate)...');
  for (const specFile of clipSpecs) {
    const specPath = path.join(here, specFile);
    const val = JSON.parse(runStudio([
      'motion', 'validate',
      specPath,
      '--fps',
      '--weapon-rig', swordRig,
      '--fps-context', fpsContext,
      '--json',
    ]));
    if (!val.report?.ok || !val.fpsReport?.ok) {
      throw new Error(`validate failed for ${specFile}: ${JSON.stringify({ errors: val.report?.errors, fpsIssues: val.fpsReport?.issues })}`);
    }
    const pen = val.fpsReport?.gripClosure?.penetrationMm ?? 0;
    const issues = val.fpsReport?.issues?.length ?? 0;
    console.log(`   ${specFile}: ok (fpsIssues=${issues}, gripPenMm=${pen})`);
  }

  console.log('4. Baking all 7 Ring combat clips onto fp-view-68...');
  const bakedPaths = [];
  for (const specFile of clipSpecs) {
    const specPath = path.join(here, specFile);
    const outClip = path.join(work, specFile.replace(/\.motion\.json$/, '.glb'));
    const bake = JSON.parse(runStudio([
      'motion', 'bake',
      specPath,
      '--rig', 'fp-view-68',
      '--skeleton-only',
      '--reference-rig', armsGlb,
      '--weapon-rig', swordRig,
      '--fps-context', fpsContext,
      '--out', outClip,
      '--json',
    ]));
    if (!bake.report?.ok) {
      throw new Error(`bake failed for ${specFile}: ${JSON.stringify(bake.report?.errors)}`);
    }
    const wik = bake.report?.weaponIk ?? {};
    console.log(`   ${bake.report.name}: ${bake.bytes} bytes, posErr=${wik.maxPosErrorMm ?? 0}mm, rotErr=${wik.maxRotErrorDeg ?? 0}deg`);
    bakedPaths.push(outClip);
  }

  console.log('5. Merging clips into ring-sword-clips.glb (preserving weapon mount extras)...');
  const merged = JSON.parse(runStudio([
    'motion', 'merge',
    ...bakedPaths,
    '--rig', 'fp-view-68',
    '--reference-rig', armsGlb,
    '--fps', '60',
    '--out', clipsPackGlb,
    '--json',
  ]));
  if (!merged.ok) throw new Error(`merge failed: ${JSON.stringify(merged)}`);
  console.log(`   ring-sword-clips.glb: ${merged.clips.length} clips, ${merged.bytes} bytes`);

  console.log('6. Verifying grip quality across all baked clips (studio motion grip-check --limit-mm 3)...');
  const check = JSON.parse(runStudio([
    'motion', 'grip-check',
    '--rig-glb', armsGlb,
    '--weapon-glb', swordGlb,
    '--weapon-rig', swordRig,
    '--clips-glb', clipsPackGlb,
    '--limit-mm', '3',
    ...(previewDir ? ['--sheet', path.join(previewDir, 'ring-sword-grip-check.png')] : []),
    '--json',
  ]));
  if (!check.ok) throw new Error(`grip-check failed: ${JSON.stringify(check)}`);
  console.log(`   grip-check OK (weaponOn=${check.weaponOn}, limitMm=${check.limitMm}, clips=${check.clips.length})`);

  if (previewDir) {
    fs.mkdirSync(previewDir, { recursive: true });
    console.log(`7. Rendering fp-view-68 WYSIWYG fps+side preview contact sheets to ${previewDir}...`);
    const previews = [
      ['FPS_Sword_Slash_RL', '0.0,0.10,0.14,0.22,0.42', 'ring-fp-slash-rl.png'],
      ['FPS_Sword_Overhead', '0.0,0.16,0.22,0.32,0.56', 'ring-fp-overhead.png'],
      ['FPS_Sword_Guard', '0.0,0.15,0.30,0.40', 'ring-fp-guard.png'],
    ];
    for (const [clipName, times, pngName] of previews) {
      runStudio([
        'motion', 'preview',
        '--glb', armsGlb,
        '--clips-glb', clipsPackGlb,
        '--clip', clipName,
        '--fps-context', fpsContext,
        '--views', 'fps+side',
        '--times', times,
        '--out', path.join(previewDir, pngName),
        '--json',
      ]);
      console.log(`   wrote ${path.join(previewDir, pngName)}`);
    }
  }
} finally {
  fs.rmSync(work, { recursive: true, force: true });
}
