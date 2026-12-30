#!/usr/bin/env node
// Starts every scene once on Crossroads' page in the browser, and fails if one doesn't start. A page is a trimmed build, in which something can be
// missing that every other check has.
//
//     scripts/every-scene-starts.mjs ADDRESS [scene ...] [--at-once N] [--pictures FOLDER]
//
//   ADDRESS            where the page is, built with --live-debug
//   scene ...          only these. Otherwise all that the page itself names
//   --at-once N        in so many pages side by side (2)
//   --pictures FOLDER  leaves a picture of each scene there
//
// It draws with this machine's graphics card, in a browser without a window, and takes about a minute. It needs Playwright with its Chromium. If that
// isn't installed where this is started, PLAYWRIGHT is a folder in which it is.
import { mkdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import path from 'node:path';

// Longer than the 30 seconds after which the loading screen itself says what is wrong.
const PATIENCE = 45_000, LOOKS = 250, GOES = 1_500;

function stop(why) {
    console.error(why);
    process.exit(2);
}

const wanted = [];
let address, atOnce = 2, pictures;
for (let left = process.argv.slice(2); left.length > 0;) {
    const one = left.shift();
    if (one === '--at-once') atOnce = Number(left.shift());
    else if (one === '--pictures') pictures = left.shift();
    else if (one.startsWith('--')) stop(`There is no '${one}'.`);
    else if (address === undefined) address = one;
    else wanted.push(one);
}
if (address === undefined || !(atOnce >= 1)) stop('Say where the page is: scripts/every-scene-starts.mjs ADDRESS [scene ...] [--at-once N] [--pictures FOLDER]');
if (pictures !== undefined) mkdirSync(pictures, { recursive: true });

let chromium;
const find = createRequire(path.join(path.resolve(process.env.PLAYWRIGHT ?? '.'), 'package.json'));
for (const name of ['playwright', '@playwright/test', 'playwright-core']) {
    try { ({ chromium } = find(name)); break; } catch { /* The next, perhaps. */ }
}
if (chromium === undefined) stop('Playwright is not here. Say in PLAYWRIGHT in which folder it is installed.');

const browser = await chromium.launch({
    headless: true, channel: 'chromium',
    args: ['--enable-unsafe-webgpu', '--enable-features=Vulkan', '--use-angle=vulkan', '--ignore-gpu-blocklist'],
});

/** A page of its own, with what it has complained about since it was last asked. */
async function open() {
    const page = await (await browser.newContext({ viewport: { width: 1280, height: 720 } })).newPage();
    const faults = [];
    page.on('pageerror', error => faults.push(String(error)));
    page.on('console', said => { if (said.type() === 'error' && !said.text().startsWith('Failed to load resource')) faults.push(said.text()); });
    await page.goto(address);
    await page.waitForFunction(() => globalThis.rustyDebug, null, { timeout: PATIENCE });
    const ask = async command => {
        const answer = await page.evaluate(line => globalThis.rustyDebug.execute(line), command);
        return typeof answer === 'string' ? answer : JSON.stringify(answer);
    };
    return { page, faults, ask };
}

const listed = /([a-z][a-z0-9-]*(?:, [a-z][a-z0-9-]*)+); now playing ([a-z0-9-]+)/;

/** Null when it has started, or what kept it from that. */
async function start({ page, faults, ask }, scene) {
    faults.length = 0;
    const answer = await ask(`scene.start ${scene}`);
    if (answer.includes('There is no scene')) return `There is no scene '${scene}' on this page.`;
    // It has started when it is the one that is played, nothing covers it any more, and it goes on for a while without a word. The game says that it
    // plays the scene before its first picture is there, and until then the loading screen lies over the page.
    for (let waited = 0, since = null; ; waited += LOOKS) {
        await page.waitForTimeout(LOOKS);
        const { text, loads, trouble } = await page.evaluate(() => {
            const cover = document.querySelector('.worlds-loading'), stuck = cover?.querySelector('.trouble');
            const loads = cover?.checkVisibility() ? cover.querySelector('.says')?.textContent || 'loading' : null;
            return { text: document.body.innerText, loads, trouble: loads !== null && stuck?.checkVisibility() ? stuck.textContent : null };
        });
        const refused = /That came to nothing[^\n]*/.exec(text);
        if (refused) return refused[0];
        if (trouble) return `It stands still at "${loads}". ${trouble}`;
        if (faults.length > 0) return faults[0];
        const plays = loads === null && listed.exec(await ask('scene.list'))?.[2] === scene;
        since = plays ? since ?? waited : null;
        if (since !== null && waited - since >= GOES) return null;
        if (waited >= PATIENCE) return `It hasn't come within ${PATIENCE / 1000} seconds${loads === null ? '' : `, and the loading screen still says "${loads}"`}.`;
    }
}

let failed = 0;
try {
    const first = await open();
    const names = wanted.length > 0 ? wanted : listed.exec(await first.ask('scene.list'))?.[1].split(', ');
    if (names === undefined) throw new Error('The page names no scenes.');
    const left = [...names];
    await Promise.all(Array.from({ length: Math.min(atOnce, names.length) }, async (_, at) => {
        let own = at === 0 ? first : await open();
        for (let scene; (scene = left.shift()) !== undefined;) {
            const why = await start(own, scene);
            if (pictures !== undefined) await own.page.screenshot({ path: path.join(pictures, `${scene}.png`) });
            console.log(`${scene}: ${why === null ? 'starts' : `DOES NOT START. ${why.slice(0, 400)}`}`);
            if (why === null) continue;
            failed++;
            // Whatever is wrong with this one isn't to be the next one's fault.
            await own.page.context().close();
            own = await open();
        }
    }));
    console.log(failed === 0 ? `All ${names.length} scenes start.` : `${failed} of ${names.length} scenes don't start.`);
} finally {
    await browser.close();
}
process.exitCode = failed === 0 ? 0 : 1;
