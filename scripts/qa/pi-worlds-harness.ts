/**
 * Pi extension for strictly player-blind QA playtesting against Rusty Worlds / Crossroads.
 *
 * Spawns ONE persistent `scripts/play.sh qa` (or pre-built `Crossroads.Words.dll qa`) child
 * process over stdio NDJSON and exposes strictly Channel 1 tools (no `bash`, no arbitrary file reads):
 *
 *   - `worlds_observe(acknowledge?)`          Zero-time player-blind observation snapshot
 *   - `worlds_act(command, request_id?)`      Execute one player command (auto-acknowledges cursor)
 *   - `worlds_status(request_id)`             Zero-time delivery check for a requestId
 *   - `worlds_notes(op, name?, text?)`        Per-run Markdown notebook inside `<out>/notes/`
 *   - `worlds_plan(op, ...)`                  Active goal & checklist pinned in tool output tail
 *   - `playtest_compact(notes_updated, ...)`  Instant 0ms zero-LLM handoff compaction + safety valve
 *   - `worlds_report(markdown)`               (Optional, when WORLDS_QA_INTERVIEW_PATH is set) Write exit report
 *
 * Channel 2 truth, invariant oracles, `violations.jsonl`, `repro.json`, and `repro.txt` stay strictly
 * inside the host `QaBridge` process and are NEVER returned to the model.
 */

import { type ChildProcess, spawn } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import readline from "node:readline";
import { fileURLToPath } from "node:url";
import {
  type ExtensionAPI,
  estimateTokens,
  generateSummaryWithUsage,
} from "@earendil-works/pi-coding-agent";
import { Type } from "typebox";
import {
  type PlanState,
  type WorldsObservation,
  type WorldsRequestStatus,
  applyPlanAction,
  formatActResultForAgent,
  formatObservationForAgent,
  formatPlanInline,
  planStaleObservationPrunes,
  sanitizeNoteName,
} from "./pi-worlds-core.ts";

const SCRIPT_DIR = path.dirname(fileURLToPath(import.meta.url));
const REPO_ROOT = path.resolve(SCRIPT_DIR, "..", "..");

function envPositiveInt(name: string, fallback: number): number {
  const raw = process.env[name];
  if (!raw) return fallback;
  const parsed = Number(raw);
  return Number.isFinite(parsed) && parsed > 0 ? Math.floor(parsed) : fallback;
}

class PersistentQaBridge {
  private proc: ChildProcess | null = null;
  private rl: readline.Interface | null = null;
  private queue: Array<{ resolve: (v: any) => void; reject: (e: Error) => void }> = [];
  private closed = false;
  private stderrTail: string[] = [];

  private readonly scene: string;
  private readonly seed: string;
  private readonly outDir: string;
  private readonly dllPath: string;
  private readonly maxActions: number;
  private readonly mapRadius: number;
  private readonly includeTooFar: boolean;
  private readonly noMap: boolean;
  private readonly noFlagStuck: boolean;

  constructor() {
    this.scene = (process.env.WORLDS_QA_SCENE || "street").trim();
    this.seed = (process.env.WORLDS_QA_SEED || "").trim();
    this.outDir = (process.env.WORLDS_QA_OUT || "").trim();
    this.dllPath = (process.env.WORLDS_QA_DLL || "").trim();
    this.maxActions = envPositiveInt("WORLDS_QA_MAX_ACTIONS", 40);
    this.mapRadius = envPositiveInt("WORLDS_QA_MAP_RADIUS", 10);
    this.includeTooFar = process.env.WORLDS_QA_INCLUDE_TOO_FAR === "1";
    this.noMap = process.env.WORLDS_QA_NO_MAP === "1";
    this.noFlagStuck = process.env.WORLDS_QA_NO_FLAG_STUCK === "1";
  }

  private ensureStarted(): void {
    if (this.proc && !this.proc.killed && !this.closed) return;
    if (this.closed) throw new Error("QA bridge session has already been closed.");

    const qaArgs: string[] = ["qa", this.scene, "--max-actions", String(this.maxActions), "--map-radius", String(this.mapRadius)];
    if (this.seed) qaArgs.push("--seed", this.seed);
    if (this.outDir) qaArgs.push("--out", this.outDir);
    if (this.includeTooFar) qaArgs.push("--include-too-far");
    if (this.noMap) qaArgs.push("--no-map");
    if (this.noFlagStuck) qaArgs.push("--no-flag-stuck");

    const useDll = this.dllPath && fs.existsSync(this.dllPath);
    const cmd = useDll ? "dotnet" : path.join(REPO_ROOT, "scripts", "play.sh");
    const args = useDll ? [this.dllPath, ...qaArgs] : qaArgs;

    const proc = spawn(cmd, args, {
      cwd: REPO_ROOT,
      env: { ...process.env, MSBUILDDISABLENODEREUSE: "1" },
      stdio: ["pipe", "pipe", "pipe"],
    });
    this.proc = proc;

    const rlErr = readline.createInterface({ input: proc.stderr! });
    rlErr.on("line", (line) => {
      const t = line.trim();
      if (!t) return;
      this.stderrTail.push(t);
      if (this.stderrTail.length > 20) this.stderrTail.shift();
      console.error(`[qa-bridge] ${t}`);
    });

    const rlOut = readline.createInterface({ input: proc.stdout! });
    this.rl = rlOut;
    rlOut.on("line", (line) => {
      const t = line.trim();
      if (!t) return;
      const waiter = this.queue.shift();
      if (!waiter) return;
      try {
        waiter.resolve(JSON.parse(t));
      } catch (err: any) {
        waiter.reject(new Error(`Malformed NDJSON from QA bridge: ${err?.message || err} (line: ${t.slice(0, 120)})`));
      }
    });

    proc.on("error", (err) => {
      this.rejectAll(new Error(`QA bridge spawn error: ${err.message}`));
    });

    proc.on("exit", (code, signal) => {
      this.proc = null;
      this.rl?.close();
      this.rl = null;
      const detail = this.stderrTail.length > 0 ? ` (${this.stderrTail.slice(-3).join(" | ")})` : "";
      this.rejectAll(new Error(`QA bridge exited unexpectedly (code=${code}, signal=${signal})${detail}`));
    });
  }

  private rejectAll(err: Error): void {
    const pending = this.queue.splice(0, this.queue.length);
    for (const item of pending) item.reject(err);
  }

  send(payload: Record<string, unknown>, timeoutMs = 90000): Promise<any> {
    this.ensureStarted();
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        const idx = this.queue.findIndex((q) => q.resolve === onResolve);
        if (idx >= 0) this.queue.splice(idx, 1);
        reject(new Error(`QA bridge timed out after ${Math.round(timeoutMs / 1000)}s on op=${String(payload.op)}`));
      }, timeoutMs);

      const onResolve = (val: any) => {
        clearTimeout(timer);
        resolve(val);
      };
      const onReject = (err: Error) => {
        clearTimeout(timer);
        reject(err);
      };

      this.queue.push({ resolve: onResolve, reject: onReject });
      try {
        this.proc!.stdin!.write(JSON.stringify(payload) + "\n", "utf8");
      } catch (err: any) {
        const idx = this.queue.findIndex((q) => q.resolve === onResolve);
        if (idx >= 0) this.queue.splice(idx, 1);
        clearTimeout(timer);
        reject(new Error(`Failed writing to QA bridge stdin: ${err?.message || err}`));
      }
    });
  }

  async close(): Promise<void> {
    if (this.closed) return;
    this.closed = true;
    if (!this.proc || this.proc.killed) return;
    const proc = this.proc;
    try {
      await new Promise<void>((resolve) => {
        const timer = setTimeout(() => {
          try {
            proc.kill("SIGTERM");
          } catch {
            // ignore
          }
          resolve();
        }, 4000);
        proc.once("exit", () => {
          clearTimeout(timer);
          resolve();
        });
        try {
          proc.stdin?.write(JSON.stringify({ op: "close" }) + "\n", "utf8");
          proc.stdin?.end();
        } catch {
          // ignore
        }
      });
    } catch {
      // ignore
    }
  }
}

function extractTextContent(content: unknown): string {
  if (typeof content === "string") return content;
  if (!Array.isArray(content)) return "";
  return content
    .filter((p: any) => p?.type === "text" && typeof p.text === "string")
    .map((p: any) => p.text)
    .join("\n");
}

function captureInitialPrompt(ctx: any, contextMessages: any[]): string | null {
  const branch = ctx?.sessionManager?.getBranch?.();
  if (Array.isArray(branch)) {
    for (const entry of branch) {
      if (entry?.type === "message" && entry?.message?.role === "user") {
        const text = extractTextContent(entry.message.content).trim();
        if (text) return text;
      }
    }
  }
  for (const msg of contextMessages ?? []) {
    if (msg?.role === "user") {
      const text = extractTextContent(msg.content).trim();
      if (text) return text;
    }
  }
  return null;
}

function estimateContextTokens(ctx: any, contextMessages: any[]): number {
  const usage = ctx?.getContextUsage?.();
  if (usage && typeof usage.tokens === "number" && Number.isFinite(usage.tokens) && usage.tokens > 0) {
    return Math.round(usage.tokens);
  }
  let total = 0;
  for (const msg of contextMessages ?? []) {
    try {
      total += estimateTokens(msg);
    } catch {
      total += Math.ceil(JSON.stringify(msg ?? "").length / 4);
    }
  }
  return total;
}

export default function worldsQaHarness(pi: ExtensionAPI): void {
  const bridge = new PersistentQaBridge();
  const outDir = (process.env.WORLDS_QA_OUT || "").trim();
  const notesRoot = outDir
    ? path.join(outDir, "notes")
    : fs.mkdtempSync(path.join(os.tmpdir(), "worlds-qa-notes-"));
  fs.mkdirSync(notesRoot, { recursive: true });

  const interviewPath = (process.env.WORLDS_QA_INTERVIEW_PATH || "").trim();
  const softTokens = envPositiveInt("WORLDS_QA_COMPACT_TOKENS", 32000);
  const hardTokens = envPositiveInt("WORLDS_QA_HARD_COMPACT_TOKENS", 48000);
  const keepLatestObs = envPositiveInt("WORLDS_QA_KEEP_LATEST_OBS", 2);
  const prodCooldown = 6;
  const maxLengthRecoveries = 3;

  let plan: PlanState | null = null;
  let reqCounter = 0;
  let initialPrompt: string | null = null;
  let pendingHandoff: string | null = null;
  let compactionCount = 0;
  let lastProdTurn = -999;
  let lastCompactTurn = -999;
  let consecutiveLengthRecoveries = 0;

  const listNotes = (): string[] => {
    try {
      return fs
        .readdirSync(notesRoot)
        .filter((f) => f.endsWith(".md"))
        .map((f) => f.slice(0, -3))
        .sort();
    } catch {
      return [];
    }
  };

  process.once("beforeExit", () => {
    void bridge.close();
  });
  process.once("SIGINT", () => {
    void bridge.close();
  });
  process.once("SIGTERM", () => {
    void bridge.close();
  });

  pi.on("session_shutdown", async () => {
    await bridge.close();
  });

  pi.registerTool({
    name: "worlds_observe",
    label: "Observe Worlds scene",
    description:
      "Inspect the current player-blind state of the Crossroads scene at zero game time (sees, knows, reports, local explored map window, unexplored frontiers, pack/worn/journal summary, and available actions).",
    parameters: Type.Object({
      acknowledge: Type.Optional(
        Type.Boolean({ description: "Whether to mark unread events as read (default true)." }),
      ),
    }),
    async execute(_toolCallId, params) {
      const ack = params.acknowledge !== false;
      const res = await bridge.send({ op: "observe", acknowledge: ack });
      if (!res?.ok || !res.observation) {
        return {
          isError: true,
          content: [{ type: "text", text: `worlds_observe error: ${res?.error || "unknown error"}` }],
          details: res,
        };
      }
      const text = formatObservationForAgent(res.observation as WorldsObservation, formatPlanInline(plan));
      return {
        content: [{ type: "text", text }],
        details: { sequence: res.observation.sequence, scene: res.observation.scene, played: res.observation.played },
      };
    },
  });

  pi.registerTool({
    name: "worlds_act",
    label: "Act in Worlds scene",
    description:
      "Execute ONE player command in the Crossroads scene (e.g. 'go stall', 'search stall', 'take bread 1', 'open inn-door', 'wait 5', 'strike raider-1', 'shoot wolf-1', 'help'). " +
      "Uses uniform grammar '<verb> [target|choice] [amount]'. Refusals spend 0 game time. Returns the action outcome and updated player-blind observation.",
    parameters: Type.Object({
      command: Type.String({ description: "Exact player command line to execute." }),
      request_id: Type.Optional(
        Type.String({ description: "Optional idempotent request ID (auto-generated if omitted)." }),
      ),
    }),
    async execute(_toolCallId, params) {
      const command = (params.command || "").trim();
      if (!command) {
        return {
          isError: true,
          content: [{ type: "text", text: "worlds_act error: command must be non-empty." }],
        };
      }
      const requestId = (params.request_id || "").trim() || `act-${++reqCounter}`;
      const res = await bridge.send({ op: "act", command, requestId, acknowledge: true });
      if (!res?.ok || !res.request || !res.observation) {
        return {
          isError: true,
          content: [{ type: "text", text: `worlds_act error: ${res?.error || "unknown error"}` }],
          details: res,
        };
      }
      const text = formatActResultForAgent(
        res.request as WorldsRequestStatus,
        res.observation as WorldsObservation,
        Boolean(res.duplicate),
        formatPlanInline(plan),
      );
      return {
        content: [{ type: "text", text }],
        details: {
          requestId: res.request.requestId,
          outcome: res.request.outcome,
          played: res.observation.played,
          sequence: res.observation.sequence,
        },
      };
    },
  });

  pi.registerTool({
    name: "worlds_status",
    label: "Check request status",
    description: "Zero-time delivery check for a previously submitted worlds_act request_id.",
    parameters: Type.Object({
      request_id: Type.String({ description: "The request_id to inspect." }),
    }),
    async execute(_toolCallId, params) {
      const res = await bridge.send({ op: "status", requestId: params.request_id });
      if (!res?.ok || !res.request) {
        return {
          isError: true,
          content: [{ type: "text", text: `worlds_status error: ${res?.error || "unknown error"}` }],
        };
      }
      return {
        content: [{ type: "text", text: JSON.stringify(res.request) }],
        details: res.request,
      };
    },
  });

  pi.registerTool({
    name: "worlds_notes",
    label: "Session QA notebook",
    description:
      "Save or read persistent Markdown notes (map landmarks, tested interactions, suspicious behavior/bugs, plan) that survive context compactions.",
    parameters: Type.Object({
      op: Type.Union([Type.Literal("list"), Type.Literal("get"), Type.Literal("set"), Type.Literal("delete")]),
      name: Type.Optional(Type.String({ description: "Page slug (letters, digits, hyphens, underscores)." })),
      text: Type.Optional(Type.String({ description: "Markdown text for op='set'." })),
    }),
    async execute(_toolCallId, params) {
      if (params.op === "list") {
        const pages = listNotes();
        return {
          content: [{ type: "text", text: pages.length > 0 ? `Notes: ${pages.join(", ")}` : "Notes: (none yet)" }],
        };
      }
      const slug = sanitizeNoteName(params.name || "");
      if (!slug) {
        return { isError: true, content: [{ type: "text", text: "Invalid note name; use letters, digits, hyphens, or underscores." }] };
      }
      const file = path.join(notesRoot, `${slug}.md`);
      if (params.op === "get") {
        if (!fs.existsSync(file)) {
          return { content: [{ type: "text", text: `Note '${slug}' does not exist.` }] };
        }
        return { content: [{ type: "text", text: fs.readFileSync(file, "utf8") }] };
      }
      if (params.op === "set") {
        fs.writeFileSync(file, params.text ?? "", "utf8");
        return { content: [{ type: "text", text: `Saved note '${slug}' (${(params.text ?? "").length} chars).` }] };
      }
      if (params.op === "delete") {
        if (fs.existsSync(file)) fs.unlinkSync(file);
        return { content: [{ type: "text", text: `Deleted note '${slug}'.` }] };
      }
      return { isError: true, content: [{ type: "text", text: `Unknown op '${String(params.op)}'.` }] };
    },
  });

  pi.registerTool({
    name: "worlds_plan",
    label: "QA exploration plan",
    description: "Maintain your current exploration/testing goal and step checklist (pinned in tool outputs).",
    parameters: Type.Object({
      op: Type.Union([Type.Literal("get"), Type.Literal("set"), Type.Literal("update"), Type.Literal("clear")]),
      goal: Type.Optional(Type.String()),
      steps: Type.Optional(Type.Array(Type.String())),
      index: Type.Optional(Type.Number()),
      status: Type.Optional(
        Type.Union([Type.Literal("pending"), Type.Literal("in_progress"), Type.Literal("done"), Type.Literal("skipped")]),
      ),
      note: Type.Optional(Type.String()),
    }),
    async execute(_toolCallId, params) {
      const res = applyPlanAction(plan, params as any);
      if (res.error) {
        return { isError: true, content: [{ type: "text", text: res.error }] };
      }
      plan = res.state;
      if (!plan) return { content: [{ type: "text", text: "Plan cleared." }] };
      const body = [
        `Goal: ${plan.goal}`,
        ...plan.steps.map((s, i) => `  [${i}] (${s.status}) ${s.title}${s.note ? ` — ${s.note}` : ""}`),
      ].join("\n");
      return { content: [{ type: "text", text: body }] };
    },
  });

  if (interviewPath) {
    pi.registerTool({
      name: "worlds_report",
      label: "Write final QA exit report",
      description:
        "Write your final blind QA exit interview / bug report Markdown once you finish exploring and stress-testing the scene.",
      parameters: Type.Object({
        markdown: Type.String({ description: "Complete Markdown QA report covering outcome, tested mechanics, bugs/friction, and suggestions." }),
      }),
      async execute(_toolCallId, params) {
        const text = (params.markdown || "").trim();
        if (!text) {
          return { isError: true, content: [{ type: "text", text: "worlds_report requires non-empty markdown." }] };
        }
        fs.mkdirSync(path.dirname(path.resolve(interviewPath)), { recursive: true });
        fs.writeFileSync(interviewPath, text + "\n", "utf8");
        return {
          content: [{ type: "text", text: `Saved final QA report (${text.length} chars). Reply briefly with FINAL_STOP to end the run.` }],
        };
      },
    });
  }

  pi.registerTool({
    name: "playtest_compact",
    label: "Compact QA context",
    description:
      "Instantly reset conversation context (0ms) after saving durable discoveries and bugs into worlds_notes. Pass notes_updated=true and a concise handoff summary.",
    parameters: Type.Object({
      notes_updated: Type.Boolean(),
      handoff: Type.String(),
    }),
    async execute(_toolCallId, params) {
      if (params.notes_updated !== true) {
        return {
          isError: true,
          content: [{ type: "text", text: "Compaction blocked: update worlds_notes first and pass notes_updated=true." }],
        };
      }
      const handoff = (params.handoff || "").trim();
      if (!handoff) {
        return { isError: true, content: [{ type: "text", text: "Compaction blocked: provide a non-empty handoff summary." }] };
      }
      pendingHandoff = handoff;
      return {
        content: [{ type: "text", text: "Compaction scheduled at end of turn; stop issuing further commands this turn." }],
      };
    },
  });

  pi.on("turn_end", async (event, ctx) => {
    // Discard aborted tool-less spiral turns so runaway reasoning never poisons context.
    if (event.outcome === "aborted" && event.toolResults.length === 0 && event.messageEntryId) {
      return {
        entries: [...event.entries, { type: "context_edit", targetId: event.messageEntryId, replacement: null }],
      };
    }
    if (event.outcome !== "completed") return;

    if (!initialPrompt) {
      initialPrompt = captureInitialPrompt(ctx, event.context?.contextMessages ?? []);
    }

    const stopReason = (event.message as any)?.stopReason;
    if (stopReason === "length" && event.toolResults.length === 0) {
      if (consecutiveLengthRecoveries < maxLengthRecoveries) {
        consecutiveLengthRecoveries += 1;
        return {
          entries: [
            ...event.entries,
            { type: "context_edit", targetId: event.messageEntryId, replacement: null },
            {
              type: "custom_message",
              customType: "worlds-qa-length-recovery",
              content:
                "Previous response hit the output token limit before emitting a tool call and was discarded. " +
                "Keep reasoning brief and emit ONE concrete tool call now (worlds_act, worlds_observe, playtest_compact, or worlds_report).",
              display: true,
            },
          ],
          continue: true,
        };
      }
      return;
    }
    consecutiveLengthRecoveries = 0;

    const hasPending = pendingHandoff !== null;
    const isActiveToolLoop = event.toolResults.length > 0;
    if (!hasPending && !isActiveToolLoop) return;

    const tokens = estimateContextTokens(ctx, event.context?.contextMessages ?? []);
    const shouldHardCompact = !hasPending && isActiveToolLoop && tokens >= hardTokens && event.turnIndex - lastCompactTurn >= 3;

    if (hasPending || shouldHardCompact) {
      const handoff = pendingHandoff;
      pendingHandoff = null;
      const pages = listNotes();

      if (handoff) {
        compactionCount += 1;
        lastCompactTurn = event.turnIndex;
        lastProdTurn = event.turnIndex;
        const summary = [
          initialPrompt ? `## Original QA Goal\n${initialPrompt}` : "",
          `## QA Handoff (Compaction #${compactionCount})\n${handoff}`,
          `## Saved Notes\n${pages.length > 0 ? pages.join(", ") : "(none yet)"}`,
        ]
          .filter(Boolean)
          .join("\n\n");

        console.error(`[worlds-qa-harness] compacted #${compactionCount} mode=handoff tokensBefore=${tokens}`);
        return {
          entries: [
            ...event.entries,
            { type: "compaction", summary, firstKeptEntryId: null, details: { compactionCount, tokensBefore: tokens } },
            {
              type: "custom_message",
              customType: "worlds-qa-compact-resume",
              content: `Instant compaction #${compactionCount} complete (from ~${tokens} tokens). Run worlds_observe if needed and continue QA testing.`,
              display: true,
            },
          ],
          continue: true,
        };
      }

      if (ctx.model) {
        const auth = await ctx.modelRegistry.getApiKeyAndHeaders(ctx.model);
        if (auth.ok) {
          try {
            const result = await generateSummaryWithUsage(
              event.context.contextMessages,
              ctx.model,
              undefined,
              auth.apiKey,
              auth.headers,
              undefined,
              "Summarize this blind Rusty Worlds QA session: scene, current location/offset, tested interactions, suspicious behavior or bugs found, saved worlds_notes names, and immediate next step.",
            );
            compactionCount += 1;
            lastCompactTurn = event.turnIndex;
            lastProdTurn = event.turnIndex;
            console.error(`[worlds-qa-harness] compacted #${compactionCount} mode=llm tokensBefore=${tokens}`);
            return {
              entries: [
                ...event.entries,
                { type: "compaction", summary: result.text, firstKeptEntryId: null, usage: result.usage },
                {
                  type: "custom_message",
                  customType: "worlds-qa-compact-resume",
                  content: `Automatic safety-valve compaction #${compactionCount} ran at ~${tokens} tokens. Call worlds_observe to verify live state and continue testing.`,
                  display: true,
                },
              ],
              continue: true,
            };
          } catch (err: any) {
            console.error(`[worlds-qa-harness] hard compaction failed: ${err?.message || err}`);
          }
        }
      }
    }

    const pruneEdits = isActiveToolLoop ? planStaleObservationPrunes(event?.context?.contextEntries ?? [], keepLatestObs) : [];

    if (isActiveToolLoop && tokens >= softTokens && event.turnIndex - lastProdTurn >= prodCooldown) {
      lastProdTurn = event.turnIndex;
      console.error(`[worlds-qa-harness] soft compact prod turn=${event.turnIndex} tokens=${tokens}/${softTokens}`);
      return {
        entries: [
          ...event.entries,
          ...pruneEdits,
          {
            type: "custom_message",
            customType: "worlds-qa-compact-prod",
            content:
              `[Context check: ~${tokens} tokens used (soft target ${softTokens}, hard auto-compact ${hardTokens}). ` +
              `Save your findings/landmarks to worlds_notes and call playtest_compact(notes_updated=true, handoff=...) for an instant 0ms reset.]`,
            display: true,
          },
        ],
      };
    }

    if (pruneEdits.length > 0) {
      return { entries: [...event.entries, ...pruneEdits] };
    }
  });
}
