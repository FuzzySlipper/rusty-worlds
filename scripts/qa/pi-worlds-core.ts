/**
 * Pure, dependency-free formatting, stale-observation pruning, plan state, and
 * thinking-spiral detection helpers for Rusty Worlds' Pi blind QA harness.
 * Kept free of external imports so `node --test` runs directly.
 */

export interface ThinkingSpiralOptions {
  maxChars?: number;
  maxSec?: number;
  repeatThreshold?: number;
}

export interface ThinkingSpiralResult {
  spiraled: boolean;
  reason?: "chars_limit" | "time_limit" | "repetition_loop";
  detail?: string;
}

export function detectThinkingSpiral(
  thinkingText: string,
  elapsedMs: number,
  options?: ThinkingSpiralOptions,
): ThinkingSpiralResult {
  const maxChars = options?.maxChars ?? 14000;
  const maxSec = options?.maxSec ?? 180;
  const repeatThreshold = options?.repeatThreshold ?? 4;

  if (maxChars > 0 && thinkingText.length >= maxChars) {
    return {
      spiraled: true,
      reason: "chars_limit",
      detail: `thinking reached ${thinkingText.length} chars (>= ${maxChars} limit) without emitting a tool call`,
    };
  }

  if (maxSec > 0 && elapsedMs >= maxSec * 1000) {
    return {
      spiraled: true,
      reason: "time_limit",
      detail: `thinking ran for ${Math.round(elapsedMs / 1000)}s (>= ${maxSec}s limit) without emitting a tool call`,
    };
  }

  if (thinkingText.length >= 240) {
    const counts = new Map<string, number>();
    const chunks = thinkingText
      .split(/[\n.!?]+/)
      .map((s) => s.toLowerCase().replace(/\s+/g, " ").trim())
      .filter((s) => s.length >= 36);
    for (const chunk of chunks) {
      const key = chunk.slice(0, 120);
      const next = (counts.get(key) ?? 0) + 1;
      counts.set(key, next);
      if (next >= repeatThreshold) {
        return {
          spiraled: true,
          reason: "repetition_loop",
          detail: `repeated thinking phrase ${next}x: "${key.slice(0, 64)}..."`,
        };
      }
    }
  }

  return { spiraled: false };
}

export interface WorldsObservation {
  sequence: number;
  scene: string;
  played: number;
  faces: string;
  focus?: { mode?: string; screen?: string | null; acceptsWorldActions?: boolean };
  you?: Array<{ name: string; value: unknown; words?: string }>;
  sees?: Array<{
    name: string;
    kind?: string;
    at?: { far?: number; way?: string; wind?: string; up?: number };
    facts?: Array<{ name: string; value: unknown; words?: string }>;
    can?: string[];
    hostile?: boolean;
  }>;
  knows?: Array<{
    name: string;
    kind?: string;
    at?: { far?: number; way?: string; wind?: string; up?: number };
    ago?: number | null;
    onMap?: boolean;
  }>;
  reports?: Array<{
    matter: string;
    what: string;
    kind: string;
    ageSeconds: number;
    source: string;
    how: string;
    sure: string;
    beganBy?: string | null;
    at?: { far?: number; way?: string; wind?: string } | null;
    within?: number | null;
    giveOrTake?: number | null;
  }>;
  actions?: Array<{
    command: string;
    verb: string;
    says?: string;
    target?: string | null;
    choice?: string | null;
    available?: boolean;
    refusalKind?: string | null;
    refused?: string | null;
    minded?: boolean;
  }>;
  changes?: Array<{ number: number; at: number; what: string; said: string; after?: number }>;
  alerts?: Array<{ kind: string; who?: string | null; said: string }>;
  holds?: { busyWith?: string | null; heldBy?: string | null; underWay?: string[]; any?: boolean };
  lastRefusal?: { kind: string; why: string; meant?: string[]; ofTheWords?: boolean } | null;
  lastEventNumber?: number;
  navigation?: {
    offset?: { east: number; north: number; up: number };
    map?: { rows: string[]; names?: Record<string, string> } | null;
    frontiers?: Array<{ wind: string; far: number; says: string }>;
  } | null;
  summary?: { pack?: string | null; worn?: string | null; journal?: string | null } | null;
  omittedActions?: number | null;
}

export interface WorldsRequestStatus {
  requestId: string;
  outcome: string;
  command?: string | null;
  took?: number;
  came?: string | null;
  refused?: { kind: string; why: string; meant?: string[]; ofTheWords?: boolean } | null;
  cutShort?: boolean;
  happened?: Array<{ number: number; said: string; after?: number }>;
  alerts?: Array<{ kind: string; who?: string | null; said: string }>;
}

function fmtBearing(at?: { far?: number; way?: string; wind?: string; up?: number } | null): string {
  if (!at) return "";
  const far = typeof at.far === "number" ? `${at.far} m` : "";
  const up = typeof at.up === "number" && Math.abs(at.up) >= 1 ? `, ${Math.abs(at.up)} m ${at.up > 0 ? "up" : "down"}` : "";
  return [far, at.way, at.wind].filter(Boolean).join(", ") + up;
}

/**
 * Formats a Channel 1 Observation into a compact, structured, LLM-friendly text block
 * that preserves every player-blind detail at ~45-55% of raw JSON token cost.
 */
export function formatObservationForAgent(obs: WorldsObservation, planInline?: string): string {
  const lines: string[] = [];
  const off = obs.navigation?.offset;
  const offStr = off ? ` | offset [E:${off.east}, N:${off.north}, U:${off.up}]` : "";
  const focus = obs.focus;
  const focusStr =
    focus?.mode && focus.mode !== "world"
      ? ` | focus=${focus.mode}${focus.screen ? `(${focus.screen})` : ""}`
      : "";
  lines.push(
    `[OBS seq=${obs.sequence} scene=${obs.scene} played=${obs.played}s faces=${obs.faces}${offStr}${focusStr}]`,
  );

  if (obs.you && obs.you.length > 0) {
    const selfBits = obs.you.map((f) => (f.words && f.words.trim() ? `${f.name}=${f.value} (${f.words})` : `${f.name}=${f.value}`));
    lines.push(`You: ${selfBits.join(" | ")}`);
  }

  if (obs.summary) {
    const sumBits: string[] = [];
    if (obs.summary.pack) sumBits.push(`pack: ${obs.summary.pack}`);
    if (obs.summary.worn) sumBits.push(`worn: ${obs.summary.worn}`);
    if (obs.summary.journal) sumBits.push(`journal: ${obs.summary.journal}`);
    if (sumBits.length > 0) lines.push(`Summary: ${sumBits.join(" | ")}`);
  }

  if (obs.holds?.any) {
    const holdBits: string[] = [];
    if (obs.holds.busyWith) holdBits.push(`busy=${obs.holds.busyWith}`);
    if (obs.holds.heldBy) holdBits.push(`heldBy=${obs.holds.heldBy}`);
    if (obs.holds.underWay && obs.holds.underWay.length > 0) holdBits.push(`underWay=[${obs.holds.underWay.join(", ")}]`);
    lines.push(`Holds: ${holdBits.join(" | ")}`);
  }

  if (obs.alerts && obs.alerts.length > 0) {
    lines.push(`Alerts: ${obs.alerts.map((a) => `[${a.kind}] ${a.said}`).join(" ; ")}`);
  }

  if (obs.changes && obs.changes.length > 0) {
    lines.push("Changes:");
    for (const c of obs.changes.slice(-12)) {
      lines.push(`  #${c.number}: ${c.said}`);
    }
    if (obs.changes.length > 12) {
      lines.push(`  (... ${obs.changes.length - 12} earlier changes omitted)`);
    }
  }

  if (obs.lastRefusal) {
    const meant = obs.lastRefusal.meant && obs.lastRefusal.meant.length > 0
      ? ` (meant: ${obs.lastRefusal.meant.slice(0, 10).join(", ")})`
      : "";
    lines.push(`LastRefusal [${obs.lastRefusal.kind}]: ${obs.lastRefusal.why}${meant}`);
  }

  const sees = obs.sees ?? [];
  if (sees.length === 0) {
    lines.push("Sees: (nothing)");
  } else {
    lines.push(`Sees (${sees.length}):`);
    for (const s of sees.slice(0, 24)) {
      const facts = (s.facts ?? [])
        .map((f) => (f.words && f.words.trim() ? f.words : `${f.name}=${f.value}`))
        .filter(Boolean);
      const flags: string[] = [];
      if (s.hostile) flags.push("HOSTILE");
      if (facts.length > 0) flags.push(...facts);
      const can = s.can && s.can.length > 0 ? ` [${s.can.join(", ")}]` : "";
      lines.push(`  - ${s.name}: ${fmtBearing(s.at)}${flags.length > 0 ? ` | ${flags.join(", ")}` : ""}${can}`);
    }
    if (sees.length > 24) {
      lines.push(`  ... +${sees.length - 24} further targets`);
    }
  }

  const knows = obs.knows ?? [];
  if (knows.length > 0) {
    const knowStrs = knows.slice(0, 14).map((k) => {
      const meta = k.onMap ? "onMap" : typeof k.ago === "number" ? `${k.ago}s ago` : "";
      return `${k.name} (${fmtBearing(k.at)}${meta ? `, ${meta}` : ""})`;
    });
    lines.push(`Knows (${knows.length}): ${knowStrs.join("; ")}${knows.length > 14 ? ` (+${knows.length - 14} more)` : ""}`);
  }

  const reports = obs.reports ?? [];
  if (reports.length > 0) {
    lines.push(`Reports (${reports.length}):`);
    for (const r of reports) {
      const at = r.at ? ` @ ${fmtBearing(r.at)}` : "";
      const unc = [r.within ? `±${r.within}m` : "", r.giveOrTake ? `±${r.giveOrTake}s` : ""].filter(Boolean).join(" ");
      lines.push(
        `  - [${r.kind}] ${r.matter}: ${r.what}${at} (age=${r.ageSeconds}s, src=${r.source}${r.beganBy ? ` via ${r.beganBy}` : ""}, ${r.how}/${r.sure}${unc ? `, ${unc}` : ""})`,
      );
    }
  }

  const nav = obs.navigation;
  if (nav?.map && nav.map.rows.length > 0) {
    lines.push("Map (1m/cell, N=up, @=you, .=open, #=wall, blank=unseen):");
    for (const row of nav.map.rows) {
      lines.push(`  ${row}`);
    }
    if (nav.map.names && Object.keys(nav.map.names).length > 0) {
      const legend = Object.entries(nav.map.names)
        .map(([k, v]) => `${k}=${v}`)
        .join(", ");
      lines.push(`  Legend: ${legend}`);
    }
  }
  if (nav?.frontiers && nav.frontiers.length > 0) {
    lines.push(`Frontiers (unexplored): ${nav.frontiers.map((f) => f.says).join(", ")}`);
  }

  const actions = obs.actions ?? [];
  const available = actions.filter((a) => a.available);
  const refused = actions.filter((a) => !a.available);
  if (available.length > 0) {
    lines.push(
      `Actions (available=${available.length}${obs.omittedActions ? `, +${obs.omittedActions} omitted` : ""}): ` +
        available.map((a) => (a.minded ? `${a.command} [MINDED]` : a.command)).join(" | "),
    );
  } else {
    lines.push("Actions (available=0)");
  }
  if (refused.length > 0) {
    lines.push(
      `Unavailable (${refused.length}): ` +
        refused
          .slice(0, 10)
          .map((a) => `${a.command} [${a.refusalKind}: ${a.refused ?? ""}]`)
          .join(" ; "),
    );
  }

  if (planInline) {
    lines.push(`Plan: ${planInline}`);
  }

  return lines.join("\n");
}

export function formatActResultForAgent(
  request: WorldsRequestStatus,
  obs: WorldsObservation,
  duplicate: boolean,
  planInline?: string,
): string {
  const headerBits = [
    `[ACT ${request.requestId} outcome=${request.outcome}${duplicate ? " DUPLICATE" : ""}`,
    `cmd="${request.command ?? ""}"`,
    typeof request.took === "number" ? `took=${request.took}s` : "",
    request.cutShort ? "CUT_SHORT" : "",
  ].filter(Boolean);
  const lines: string[] = [`${headerBits.join(" ")}]`];

  if (request.refused) {
    const meant = request.refused.meant && request.refused.meant.length > 0
      ? ` (meant: ${request.refused.meant.slice(0, 10).join(", ")})`
      : "";
    lines.push(`Refused [${request.refused.kind}]: ${request.refused.why}${meant}`);
  }
  if (request.came) {
    lines.push(`Came: ${request.came}`);
  }
  if (request.alerts && request.alerts.length > 0) {
    lines.push(`New Alerts: ${request.alerts.map((a) => `[${a.kind}] ${a.said}`).join(" ; ")}`);
  }
  lines.push("");
  lines.push(formatObservationForAgent(obs, planInline));
  return lines.join("\n");
}

export interface StalePruneEdit {
  type: "context_edit";
  targetId: string;
  replacement: {
    content: Array<{ type: "text"; text: string }>;
  };
}

const PRUNED_MARKER = "[pruned obs";
const MIN_PRUNE_CHARS = 500;

function extractText(content: unknown): string {
  if (typeof content === "string") return content;
  if (!Array.isArray(content)) return "";
  let out = "";
  for (const part of content) {
    if (part && typeof part === "object" && (part as any).type === "text" && typeof (part as any).text === "string") {
      out += (part as any).text;
    }
  }
  return out;
}

function summarizePrunedObservation(toolName: string, text: string): string {
  const actMatch = text.match(/^\[ACT\s+(\S+)\s+outcome=(\S+)(?:\s+DUPLICATE)?\s+cmd="([^"]*)"[^\]]*\]/m);
  const obsMatch = text.match(/^\[OBS\s+seq=(\d+)\s+scene=(\S+)\s+played=([^\s\]]+)[^\]]*\]/m);
  const cameMatch = text.match(/^Came:\s*(.+)$/m);
  const refMatch = text.match(/^Refused\s+\[([^\]]+)\]:\s*(.+)$/m);
  const bits: string[] = [];
  if (obsMatch) bits.push(`seq=${obsMatch[1]} scene=${obsMatch[2]} t=${obsMatch[3]}`);
  if (actMatch) bits.push(`cmd="${actMatch[3]}" outcome=${actMatch[2]}`);
  if (refMatch) bits.push(`refused=${refMatch[1]}: ${refMatch[2].slice(0, 80)}`);
  else if (cameMatch) bits.push(`came="${cameMatch[1].slice(0, 80)}"`);
  return `${PRUNED_MARKER} ${toolName} ${bits.join(" | ")} (~${text.length} chars pruned)]`;
}

/**
 * Replaces older `worlds_observe` / `worlds_act` tool-result observations with
 * compact 1-line stubs while keeping the latest `keepLatest` full observations intact.
 */
export function planStaleObservationPrunes(
  contextEntries: Array<{ sourceEntry?: any; messages?: any[] }>,
  keepLatest = 2,
): StalePruneEdit[] {
  const candidates: Array<{ entryId: string; toolName: string; text: string }> = [];
  const prunable = new Set(["worlds_observe", "worlds_act"]);

  for (const projected of contextEntries ?? []) {
    const entryId = projected?.sourceEntry?.id;
    if (typeof entryId !== "string" || !entryId) continue;
    const msg = projected?.messages?.[0];
    if (!msg || msg.role !== "toolResult" || msg.isError === true) continue;
    const toolName = msg.toolName;
    if (typeof toolName !== "string" || !prunable.has(toolName)) continue;
    const text = extractText(msg.content);
    candidates.push({ entryId, toolName, text });
  }

  const cutoff = Math.max(0, candidates.length - Math.max(0, keepLatest));
  const edits: StalePruneEdit[] = [];
  for (let i = 0; i < cutoff; i++) {
    const item = candidates[i];
    if (item.text.startsWith(PRUNED_MARKER) || item.text.length < MIN_PRUNE_CHARS) continue;
    edits.push({
      type: "context_edit",
      targetId: item.entryId,
      replacement: {
        content: [{ type: "text", text: summarizePrunedObservation(item.toolName, item.text) }],
      },
    });
  }
  return edits;
}

export type PlanStepStatus = "pending" | "in_progress" | "done" | "skipped";

export interface PlanStep {
  title: string;
  status: PlanStepStatus;
  note?: string;
}

export interface PlanState {
  goal: string;
  steps: PlanStep[];
  updatedAt: string;
}

export interface PlanAction {
  op: "get" | "set" | "update" | "clear";
  goal?: string;
  steps?: string[];
  index?: number;
  status?: PlanStepStatus;
  note?: string;
}

export function applyPlanAction(
  current: PlanState | null,
  action: PlanAction,
  nowIso: string = new Date().toISOString(),
): { state: PlanState | null; error?: string } {
  if (action.op === "get") return { state: current };
  if (action.op === "clear") return { state: null };
  if (action.op === "set") {
    const goal = (action.goal ?? "").trim();
    const steps = (action.steps ?? []).map((s) => s.trim()).filter(Boolean);
    if (!goal) return { state: current, error: "worlds_plan set requires a non-empty goal." };
    return {
      state: {
        goal,
        steps: steps.map((title, idx) => ({ title, status: idx === 0 ? "in_progress" : "pending" })),
        updatedAt: nowIso,
      },
    };
  }
  if (action.op === "update") {
    if (!current) return { state: null, error: "No active plan to update; call worlds_plan set first." };
    const idx = action.index;
    if (typeof idx !== "number" || idx < 0 || idx >= current.steps.length) {
      return { state: current, error: `Invalid step index ${idx} (plan has ${current.steps.length} steps).` };
    }
    const nextSteps = current.steps.map((s, i) =>
      i === idx
        ? {
            ...s,
            status: action.status ?? s.status,
            note: action.note !== undefined ? action.note : s.note,
          }
        : s,
    );
    return { state: { ...current, steps: nextSteps, updatedAt: nowIso } };
  }
  return { state: current, error: `Unknown plan op '${String((action as any).op)}'.` };
}

export function formatPlanInline(plan: PlanState | null): string {
  if (!plan) return "";
  const active = plan.steps.findIndex((s) => s.status === "in_progress");
  const done = plan.steps.filter((s) => s.status === "done").length;
  const current = active >= 0 ? ` -> [${active}] ${plan.steps[active].title}` : "";
  return `${plan.goal} (${done}/${plan.steps.length} done${current})`;
}

export function sanitizeNoteName(raw: string): string | null {
  const cleaned = (raw || "").trim().toLowerCase().replace(/[^a-z0-9_-]+/g, "-").replace(/^-+|-+$/g, "");
  return cleaned.length > 0 && cleaned.length <= 64 ? cleaned : null;
}
