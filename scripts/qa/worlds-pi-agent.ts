#!/usr/bin/env node
/**
 * Autonomous blind QA playtest runner for Rusty Worlds / Crossroads over `pi --mode rpc`.
 *
 * Wraps `scripts/qa/pi-worlds-harness.ts` (strictly Channel 1 tools over `scripts/play.sh qa`
 * NDJSON bridge) with Strix Halo Lemonade health/pre-load checks, thinking-spiral detection &
 * recovery, auto-nudging, wall-clock timeout handling, and a final Channel 1 + Channel 2 summary.
 *
 * Usage:
 *   node scripts/qa/worlds-pi-agent.ts --scene street --model lemonade-23/Muse-Glimmer-1.5-30B-Q8_0 \
 *     --seed qa-street-1 --out /tmp/qa-street-1 --timeout 900
 */

import { type ChildProcess, spawn } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import readline from "node:readline";
import { fileURLToPath } from "node:url";
import { detectThinkingSpiral } from "./pi-worlds-core.ts";

const SCRIPT_DIR = path.dirname(fileURLToPath(import.meta.url));
const REPO_ROOT = path.resolve(SCRIPT_DIR, "..", "..");
const HARNESS_EXT_PATH = path.join(SCRIPT_DIR, "pi-worlds-harness.ts");

const LEMONADE_ENDPOINTS: Record<string, string> = {
  "lemonade-23": "http://192.168.1.23:13305",
  "lemonade-24": "http://192.168.1.24:13305",
};

interface CliOptions {
  scene: string;
  model: string;
  thinking: string;
  seed: string;
  outDir: string;
  dllPath: string;
  goal: string;
  interviewPath: string;
  timeoutSec: number;
  maxToolCalls: number;
  maxActions: number;
  mapRadius: number;
  compactTokens: number;
  hardCompactTokens: number;
  maxThinkingChars: number;
  maxThinkingSec: number;
  maxSpiralRecoveries: number;
  includeTooFar: boolean;
  noMap: boolean;
  noFlagStuck: boolean;
  quiet: boolean;
}

function printUsage(): void {
  console.error(`Usage:
  node scripts/qa/worlds-pi-agent.ts --scene <name> --model <provider/id> [options]

Options:
  --scene <name>                Crossroads scene name (e.g. street, wagon, yard, road, hill, village, parish, night)
  --model <provider/id>         Pi model (e.g. lemonade-23/Muse-Glimmer-1.5-30B-Q8_0, lemonade-24/Qwen4-35B-A3B-GGUF-UD-Q8_K_XL)
  --thinking <level>            Optional Pi thinking effort (off, minimal, low, medium, high)
  --seed <id>                   Seed label recorded in QaRepro metadata (default: qa-<scene>-<timestamp>)
  --out <dir>                   Output directory for Channel 2 artifacts + notes + report
  --dll <path>                  Pre-built Crossroads.Words.dll path (avoids scripts/play.sh rebuild during runs)
  --goal <text>                 Custom QA goal prompt for the playtester
  --interview <path>            Path where worlds_report writes the final Markdown QA report (default: <out>/report.md)
  --timeout <sec>               Wall-clock run timeout in seconds (default: 900)
  --max-tool-calls <n>          Soft cap on tool calls before instructing agent to wrap up (default: 90)
  --max-actions <n>             Max actions in Observation.Actions (default: 40)
  --map-radius <n>              Local explored map window radius (default: 10)
  --compact-tokens <n>          Soft compaction prod threshold (default: 32000)
  --hard-compact-tokens <n>     Hard LLM compaction safety valve (default: 48000)
  --max-thinking-chars <n>      Thinking-spiral char cutoff (default: 14000; 0 disables)
  --max-thinking-sec <n>        Thinking-spiral time cutoff in seconds (default: 180; 0 disables)
  --max-spiral-recoveries <n>   Max thinking-spiral recoveries per run (default: 12)
  --include-too-far             Include RefusalKind.TooFar actions in Observation
  --no-map                      Disable Observation.Navigation
  --no-flag-stuck               Do not flag GoingState.Stuck as an oracle violation
  --quiet                       Reduce stderr progress logs
  -h, --help                    Show this help`);
}

function parseArgs(argv: string[]): CliOptions | null {
  const opts: CliOptions = {
    scene: "",
    model: "",
    thinking: "",
    seed: "",
    outDir: "",
    dllPath: "",
    goal: "",
    interviewPath: "",
    timeoutSec: 900,
    maxToolCalls: 90,
    maxActions: 40,
    mapRadius: 10,
    compactTokens: 32000,
    hardCompactTokens: 48000,
    maxThinkingChars: 14000,
    maxThinkingSec: 180,
    maxSpiralRecoveries: 12,
    includeTooFar: false,
    noMap: false,
    noFlagStuck: false,
    quiet: false,
  };

  const take = (flag: string, i: number): string => {
    if (i + 1 >= argv.length) throw new Error(`Missing value for ${flag}`);
    return argv[i + 1];
  };

  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "-h" || a === "--help") {
      printUsage();
      return null;
    } else if (a === "--scene") opts.scene = take(a, i++);
    else if (a === "--model") opts.model = take(a, i++);
    else if (a === "--thinking") opts.thinking = take(a, i++);
    else if (a === "--seed") opts.seed = take(a, i++);
    else if (a === "--out") opts.outDir = take(a, i++);
    else if (a === "--dll") opts.dllPath = take(a, i++);
    else if (a === "--goal") opts.goal = take(a, i++);
    else if (a === "--interview") opts.interviewPath = take(a, i++);
    else if (a === "--timeout") opts.timeoutSec = Number(take(a, i++));
    else if (a === "--max-tool-calls") opts.maxToolCalls = Number(take(a, i++));
    else if (a === "--max-actions") opts.maxActions = Number(take(a, i++));
    else if (a === "--map-radius") opts.mapRadius = Number(take(a, i++));
    else if (a === "--compact-tokens") opts.compactTokens = Number(take(a, i++));
    else if (a === "--hard-compact-tokens") opts.hardCompactTokens = Number(take(a, i++));
    else if (a === "--max-thinking-chars") opts.maxThinkingChars = Number(take(a, i++));
    else if (a === "--max-thinking-sec") opts.maxThinkingSec = Number(take(a, i++));
    else if (a === "--max-spiral-recoveries") opts.maxSpiralRecoveries = Number(take(a, i++));
    else if (a === "--include-too-far") opts.includeTooFar = true;
    else if (a === "--no-map") opts.noMap = true;
    else if (a === "--no-flag-stuck") opts.noFlagStuck = true;
    else if (a === "--quiet") opts.quiet = true;
    else throw new Error(`Unknown argument: ${a}`);
  }

  if (!opts.scene) throw new Error("--scene is required.");
  if (!opts.model) throw new Error("--model is required.");
  const stamp = new Date().toISOString().replace(/[:.]/g, "-").slice(0, 19);
  if (!opts.seed) opts.seed = `qa-${opts.scene}-${stamp}`;
  if (!opts.outDir) opts.outDir = path.join(os.tmpdir(), `worlds-qa-${opts.scene}-${stamp}`);
  if (!opts.interviewPath) opts.interviewPath = path.join(opts.outDir, "report.md");
  return opts;
}

async function ensureLemonadeModelLoaded(modelSpec: string, log: (m: string) => void): Promise<void> {
  const slash = modelSpec.indexOf("/");
  if (slash <= 0) return;
  const provider = modelSpec.slice(0, slash);
  const modelName = modelSpec.slice(slash + 1);
  const baseUrl = LEMONADE_ENDPOINTS[provider];
  if (!baseUrl) return;

  try {
    const res = await fetch(`${baseUrl}/api/v1/health`, { signal: AbortSignal.timeout(5000) });
    if (!res.ok) {
      log(`[worlds-pi-agent] warning: ${provider} health returned HTTP ${res.status}`);
      return;
    }
    const health = (await res.json()) as any;
    const loaded: string[] = Array.isArray(health?.all_models_loaded)
      ? health.all_models_loaded.map((m: any) => String(m?.model_name || ""))
      : [];
    if (health?.model_loaded === modelName || loaded.includes(modelName)) {
      log(`[worlds-pi-agent] ${provider} ready (${modelName} already loaded)`);
      return;
    }
    log(`[worlds-pi-agent] ${provider} has model_loaded=${health?.model_loaded ?? "null"}; pre-loading ${modelName}...`);
    const loadRes = await fetch(`${baseUrl}/api/v1/load`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ model_name: modelName }),
      signal: AbortSignal.timeout(180000),
    });
    if (!loadRes.ok) {
      const body = await loadRes.text().catch(() => "");
      throw new Error(`Failed to pre-load ${modelName} on ${provider}: HTTP ${loadRes.status} ${body}`);
    }
    log(`[worlds-pi-agent] ${provider} loaded ${modelName} cleanly`);
  } catch (err: any) {
    throw new Error(`Lemonade pre-check failed for ${modelSpec}: ${err?.message || err}`);
  }
}

class PiRpcRunner {
  private proc: ChildProcess | null = null;
  private reqSeq = 0;
  private readonly pending = new Map<string, { resolve: (v: any) => void; reject: (e: Error) => void }>();
  private readonly settledWaiters: Array<() => void> = [];
  private busy = false;
  private lastAssistantText = "";
  private totalToolCalls = 0;
  private spiralRecoveries = 0;
  private thinkingBuf = "";
  private thinkingStartedAt = 0;
  private toolCallStartedInMsg = false;
  private spiralCutInFlight = false;
  private pendingSpiralReason: string | null = null;
  private suppressNextSettled = false;
  private spiralTimer: NodeJS.Timeout | null = null;
  private wrapUpSent = false;
  private stopPromise: Promise<void> | null = null;

  private readonly opts: CliOptions;
  private readonly log: (m: string) => void;

  constructor(opts: CliOptions, log: (m: string) => void) {
    this.opts = opts;
    this.log = log;
  }

  get toolCalls(): number {
    return this.totalToolCalls;
  }
  get spirals(): number {
    return this.spiralRecoveries;
  }
  get lastText(): string {
    return this.lastAssistantText;
  }

  private resetThinking(): void {
    this.thinkingBuf = "";
    this.thinkingStartedAt = 0;
    this.toolCallStartedInMsg = false;
  }

  private checkSpiral(): void {
    if (this.spiralCutInFlight || this.toolCallStartedInMsg || !this.thinkingStartedAt) return;
    if (this.opts.maxThinkingChars <= 0 && this.opts.maxThinkingSec <= 0) return;
    if (this.spiralRecoveries >= this.opts.maxSpiralRecoveries) return;

    const elapsedMs = Date.now() - this.thinkingStartedAt;
    const check = detectThinkingSpiral(this.thinkingBuf, elapsedMs, {
      maxChars: this.opts.maxThinkingChars,
      maxSec: this.opts.maxThinkingSec,
    });
    if (!check.spiraled) return;

    this.spiralCutInFlight = true;
    this.spiralRecoveries += 1;
    this.pendingSpiralReason = `${check.reason}: ${check.detail}`;
    this.log(
      `[worlds-pi-agent] thinking spiral #${this.spiralRecoveries}/${this.opts.maxSpiralRecoveries} (${this.pendingSpiralReason}) — aborting turn`,
    );
    this.resetThinking();
    this.abort().catch(() => {});
  }

  start(args: string[], env: Record<string, string>, cwd: string): Promise<void> {
    return new Promise((resolve, reject) => {
      const proc = spawn("pi", ["--mode", "rpc", ...args], {
        cwd,
        env: { ...process.env, ...env },
        stdio: ["pipe", "pipe", "pipe"],
      });
      this.proc = proc;

      proc.on("error", reject);
      proc.on("exit", (code, signal) => {
        if (this.spiralTimer) {
          clearInterval(this.spiralTimer);
          this.spiralTimer = null;
        }
        this.busy = false;
        this.spiralCutInFlight = false;
        this.pendingSpiralReason = null;
        this.flushSettled();
        for (const [, p] of this.pending) {
          p.reject(new Error(`pi RPC exited (code=${code}, signal=${signal})`));
        }
        this.pending.clear();
      });

      this.spiralTimer = setInterval(() => this.checkSpiral(), 2000);

      const rlOut = readline.createInterface({ input: proc.stdout! });
      rlOut.on("line", (line) => {
        const t = line.trim();
        if (!t) return;
        try {
          this.handleMessage(JSON.parse(t));
        } catch {
          // ignore non-JSON
        }
      });

      const rlErr = readline.createInterface({ input: proc.stderr! });
      rlErr.on("line", (line) => {
        if (line.trim()) this.log(`[pi] ${line}`);
      });

      this.request({ type: "get_state" })
        .then(() => resolve())
        .catch(reject);
    });
  }

  private handleMessage(msg: any): void {
    if (msg.type === "response" && typeof msg.id === "string") {
      const entry = this.pending.get(msg.id);
      if (entry) {
        this.pending.delete(msg.id);
        if (msg.success) entry.resolve(msg.data);
        else entry.reject(new Error(msg.error || `RPC '${msg.command}' failed`));
      }
      return;
    }
    if (msg.type === "agent_start") {
      this.busy = true;
      return;
    }
    if (msg.type === "turn_start" || msg.type === "message_start") {
      this.resetThinking();
      return;
    }
    if (msg.type === "message_update") {
      const ev = msg.assistantMessageEvent;
      if (ev?.type === "thinking_start") {
        if (!this.thinkingStartedAt) this.thinkingStartedAt = Date.now();
      } else if (ev?.type === "thinking_delta" && typeof ev.delta === "string") {
        if (!this.thinkingStartedAt) this.thinkingStartedAt = Date.now();
        this.thinkingBuf += ev.delta;
        this.checkSpiral();
      } else if (ev?.type === "toolcall_start" || ev?.type === "toolcall_end") {
        this.toolCallStartedInMsg = true;
        this.resetThinking();
      }
      return;
    }
    if (msg.type === "tool_execution_start") {
      this.resetThinking();
      this.totalToolCalls += 1;
      const name = String(msg.toolName || "?");
      const brief = msg.args ? JSON.stringify(msg.args).slice(0, 120) : "";
      this.log(`[tool #${this.totalToolCalls}] ${name}(${brief})`);
      if (name === "worlds_report") {
        this.wrapUpSent = true;
      }
      if (!this.wrapUpSent && this.opts.maxToolCalls > 0 && this.totalToolCalls >= this.opts.maxToolCalls) {
        this.wrapUpSent = true;
        this.steer(
          `You have reached ${this.totalToolCalls} tool calls. Please wrap up now: save any final observations to worlds_notes, call worlds_report with your complete QA report, and reply with FINAL_STOP.`,
        ).catch(() => {});
      }
      return;
    }
    if (msg.type === "message_end" && msg.message?.role === "assistant") {
      this.resetThinking();
      const content = msg.message.content;
      if (typeof content === "string") this.lastAssistantText = content;
      else if (Array.isArray(content)) {
        const txt = content
          .filter((p: any) => p?.type === "text" && typeof p.text === "string")
          .map((p: any) => p.text)
          .join("\n")
          .trim();
        if (txt) this.lastAssistantText = txt;
      }
      return;
    }
    if (msg.type === "agent_settled" || msg.type === "agent_end") {
      if (msg.type === "agent_settled" && this.suppressNextSettled) {
        this.suppressNextSettled = false;
        return;
      }
      this.resetThinking();
      if (this.pendingSpiralReason) {
        const reason = this.pendingSpiralReason;
        this.pendingSpiralReason = null;
        this.spiralCutInFlight = false;
        if (msg.type === "agent_end") this.suppressNextSettled = true;
        const msgText =
          `[SPIRAL RECOVERY — previous reasoning turn cut (${reason}); game state is intact.]\n` +
          `Keep reasoning very brief and immediately emit ONE concrete tool call (save a short note with worlds_notes or issue one worlds_act command).`;
        this.prompt(msgText).catch((err) => {
          this.log(`[worlds-pi-agent] spiral recovery failed: ${err?.message || err}`);
          this.suppressNextSettled = false;
          this.busy = false;
          this.flushSettled();
        });
        return;
      }
      if (msg.type === "agent_end") this.suppressNextSettled = true;
      this.busy = false;
      this.flushSettled();
    }
  }

  private flushSettled(): void {
    const waiters = this.settledWaiters.splice(0, this.settledWaiters.length);
    for (const fn of waiters) fn();
  }

  request(command: Record<string, unknown>): Promise<any> {
    if (!this.proc || !this.proc.stdin || this.proc.killed) {
      return Promise.reject(new Error("pi RPC process is not running"));
    }
    const id = `req_${++this.reqSeq}`;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.proc!.stdin!.write(JSON.stringify({ id, ...command }) + "\n", "utf8");
    });
  }

  async prompt(message: string, streamingBehavior?: "steer" | "followUp"): Promise<any> {
    this.busy = true;
    try {
      const req: Record<string, any> = { type: "prompt", message };
      if (streamingBehavior) req.streamingBehavior = streamingBehavior;
      const res = await this.request(req);
      if (res?.disposition === "handled") {
        this.busy = false;
        this.flushSettled();
      }
      return res;
    } catch (err) {
      this.busy = false;
      this.flushSettled();
      throw err;
    }
  }

  async steer(message: string): Promise<any> {
    return this.request({ type: "steer", message });
  }

  async abort(): Promise<void> {
    if (!this.proc || this.proc.killed) return;
    try {
      await this.request({ type: "abort" });
    } catch {
      // ignore
    }
  }

  waitForSettled(): Promise<void> {
    if (!this.busy) return Promise.resolve();
    return new Promise((resolve) => this.settledWaiters.push(resolve));
  }

  requestWrapUp(reason: string): void {
    if (this.wrapUpSent || !this.proc || this.proc.killed) return;
    this.wrapUpSent = true;
    this.log(`[worlds-pi-agent] requesting wrap-up (${reason})`);
    this.steer(
      `${reason}. Please wrap up now: save any final observations to worlds_notes, call worlds_report with your complete QA report, and reply with FINAL_STOP.`,
    ).catch(() => {});
  }

  async stop(): Promise<void> {
    if (this.stopPromise) return this.stopPromise;
    this.stopPromise = this.doStop();
    return this.stopPromise;
  }

  private async doStop(): Promise<void> {
    if (this.spiralTimer) {
      clearInterval(this.spiralTimer);
      this.spiralTimer = null;
    }
    this.pendingSpiralReason = null;
    if (!this.proc || this.proc.killed) return;
    await this.abort();
    const proc = this.proc;
    this.proc = null;
    if (!proc || proc.killed) return;
    try {
      proc.stdin?.end();
    } catch {
      // ignore
    }
    await new Promise<void>((resolve) => {
      const timer = setTimeout(() => {
        try {
          proc.kill("SIGTERM");
        } catch {
          // ignore
        }
        resolve();
      }, 2500);
      proc.once("exit", () => {
        clearTimeout(timer);
        resolve();
      });
    });
  }
}

function buildInitialPrompt(opts: CliOptions): string {
  const goal =
    opts.goal ||
    `Thoroughly blind-playtest the Crossroads scene '${opts.scene}'. Explore the scene (follow unexplored frontiers and landmarks), inspect and interact with NPCs, containers, doors, objects, reports/tracks, or combat encounters as appropriate, test edge cases (owned items, doors, screens, refusals, combat/waiting/reloading), and look for bugs, softlocks, contradictory verbs, stuck walks, or confusing wording.`;

  return `You are an independent blind QA playtester testing the Crossroads scene \`${opts.scene}\` in Rusty Worlds. You have strictly player-blind game tools (no shell/bash access).

Available tools:
- \`worlds_observe()\`: Zero-time snapshot of what you see, remember, reports, explored local ASCII map, unexplored frontiers, pack/worn/journal summary, and available actions.
- \`worlds_act(command)\`: Run one player command (\`<verb> [target|choice] [amount]\`). Check \`Actions\` in your observation for exact available commands. Use \`help\` or \`help <verb>\` at zero game time if unsure. Refusals cost 0 game time; read the refusal reason and adapt instead of blindly retrying.
- \`worlds_status(request_id)\`: Zero-time check for an earlier request.
- \`worlds_notes(op, name?, text?)\`: Persistent notebook for landmarks, tested interactions, and suspected bugs.
- \`worlds_plan(op, ...)\`: Track your exploration/testing checklist.
- \`playtest_compact(notes_updated, handoff)\`: Instant 0ms context reset once notes are saved.
- \`worlds_report(markdown)\`: Write your final QA report when done (or when asked to wrap up).

QA testing guidelines:
- Stay concise in your reasoning — prefer taking concrete actions over long speculation.
- Pay attention to \`[MINDED]\` actions, \`Focus\` modes (close open screens when done), \`Reports\` ages (reports can be stale!), and \`Frontiers\` for unexplored areas.
- Note any bug, stuck walk, self-contradictory action, missing feedback, or confusing player text in \`worlds_notes\`.
- Aim for ~25–50 purposeful actions covering the scene's core loop and edge cases, then call \`worlds_report\` with a candid Markdown report (Outcome, What Worked, Bugs/Friction Found with exact commands, and Suggestions) and finish with \`FINAL_STOP\`.

Goal:
${goal}

Start by calling \`worlds_observe\` to see where you are, set a short \`worlds_plan\`, and begin testing.`;
}

async function main(): Promise<void> {
  let opts: CliOptions | null;
  try {
    opts = parseArgs(process.argv.slice(2));
  } catch (err: any) {
    console.error(`Error: ${err?.message || err}`);
    printUsage();
    process.exit(2);
  }
  if (!opts) return;

  const log = (msg: string) => {
    if (!opts!.quiet) console.error(msg);
  };

  fs.mkdirSync(opts.outDir, { recursive: true });
  await ensureLemonadeModelLoaded(opts.model, log);

  const tools = [
    "worlds_observe",
    "worlds_act",
    "worlds_status",
    "worlds_notes",
    "worlds_plan",
    "playtest_compact",
    "worlds_report",
  ];

  const piArgs = [
    "--no-session",
    "--no-mcp",
    "--no-prompt-templates",
    "-e",
    HARNESS_EXT_PATH,
    "--tools",
    tools.join(","),
    "--model",
    opts.model,
  ];
  if (opts.thinking) piArgs.push("--thinking", opts.thinking);

  const env: Record<string, string> = {
    WORLDS_QA_SCENE: opts.scene,
    WORLDS_QA_SEED: opts.seed,
    WORLDS_QA_OUT: path.resolve(opts.outDir),
    WORLDS_QA_INTERVIEW_PATH: path.resolve(opts.interviewPath),
    WORLDS_QA_MAX_ACTIONS: String(opts.maxActions),
    WORLDS_QA_MAP_RADIUS: String(opts.mapRadius),
    WORLDS_QA_COMPACT_TOKENS: String(opts.compactTokens),
    WORLDS_QA_HARD_COMPACT_TOKENS: String(opts.hardCompactTokens),
    WORLDS_QA_INCLUDE_TOO_FAR: opts.includeTooFar ? "1" : "0",
    WORLDS_QA_NO_MAP: opts.noMap ? "1" : "0",
    WORLDS_QA_NO_FLAG_STUCK: opts.noFlagStuck ? "1" : "0",
    MSBUILDDISABLENODEREUSE: "1",
  };
  if (opts.dllPath) env.WORLDS_QA_DLL = path.resolve(opts.dllPath);

  const rpc = new PiRpcRunner(opts, log);
  const startedAt = Date.now();
  let timedOut = false;

  const wrapLeadSec = opts.timeoutSec >= 180 ? Math.min(75, Math.floor(opts.timeoutSec * 0.15)) : 0;
  const wrapUpHandle =
    wrapLeadSec > 0
      ? setTimeout(() => {
          if (!fs.existsSync(opts!.interviewPath)) {
            rpc.requestWrapUp(`Approaching wall-clock timeout (${wrapLeadSec}s remaining)`);
          }
        }, (opts.timeoutSec - wrapLeadSec) * 1000)
      : null;

  const timeoutHandle =
    opts.timeoutSec > 0
      ? setTimeout(() => {
          timedOut = true;
          log(`[worlds-pi-agent] wall-clock timeout (${opts!.timeoutSec}s) reached — stopping cleanly`);
          void rpc.stop();
        }, opts.timeoutSec * 1000)
      : null;

  try {
    log(`[worlds-pi-agent] starting scene=${opts.scene} model=${opts.model} seed=${opts.seed} out=${opts.outDir}`);
    await rpc.start(piArgs, env, os.tmpdir());
    await rpc.prompt(buildInitialPrompt(opts));
    await rpc.waitForSettled();

    let nudges = 0;
    while (!timedOut && nudges < 4) {
      if (fs.existsSync(opts.interviewPath)) break;
      if (/\bFINAL_STOP\b/.test(rpc.lastText || "")) break;
      const before = rpc.toolCalls;
      nudges += 1;
      log(`[worlds-pi-agent] auto-nudge #${nudges} (tools=${before}, report missing)`);
      await rpc.prompt(
        `[AUTO-NUDGE #${nudges}] Continue testing with a tool call, OR if you are finished testing '${opts.scene}', call worlds_report with your final Markdown QA report and reply with FINAL_STOP.`,
        "followUp",
      );
      await rpc.waitForSettled();
      if (rpc.toolCalls === before) break;
    }
  } finally {
    if (wrapUpHandle) clearTimeout(wrapUpHandle);
    if (timeoutHandle) clearTimeout(timeoutHandle);
    await rpc.stop();
  }

  const elapsedSec = Math.round((Date.now() - startedAt) / 1000);
  const metaPath = path.join(opts.outDir, "meta.json");
  const violationsPath = path.join(opts.outDir, "violations.jsonl");
  let meta: any = null;
  if (fs.existsSync(metaPath)) {
    try {
      meta = JSON.parse(fs.readFileSync(metaPath, "utf8"));
    } catch {
      // ignore
    }
  }
  const violationCount =
    typeof meta?.violationCount === "number"
      ? meta.violationCount
      : fs.existsSync(violationsPath)
        ? fs.readFileSync(violationsPath, "utf8").split("\n").filter((l) => l.trim().length > 0).length
        : 0;

  const summary = {
    scene: opts.scene,
    model: opts.model,
    seed: opts.seed,
    outDir: path.resolve(opts.outDir),
    elapsedSec,
    timedOut,
    toolCalls: rpc.toolCalls,
    spiralRecoveries: rpc.spirals,
    steps: meta?.steps ?? null,
    playedSec: meta?.played ?? null,
    violationCount,
    reportWritten: fs.existsSync(opts.interviewPath),
  };
  console.log(JSON.stringify(summary, null, 2));
}

main().catch((err) => {
  console.error(`[worlds-pi-agent] fatal: ${err?.message || err}`);
  process.exit(1);
});
