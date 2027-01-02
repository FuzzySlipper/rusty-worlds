import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  type WorldsObservation,
  applyPlanAction,
  detectThinkingSpiral,
  formatActResultForAgent,
  formatObservationForAgent,
  formatPlanInline,
  planStaleObservationPrunes,
  sanitizeNoteName,
} from "./pi-worlds-core.ts";

describe("pi-worlds-core", () => {
  it("detects char-limit, time-limit, and repetition-loop thinking spirals", () => {
    assert.equal(detectThinkingSpiral("short thought", 1000).spiraled, false);

    const byChars = detectThinkingSpiral("x".repeat(15000), 1000, { maxChars: 14000 });
    assert.equal(byChars.spiraled, true);
    assert.equal(byChars.reason, "chars_limit");

    const byTime = detectThinkingSpiral("pondering", 185_000, { maxSec: 180 });
    assert.equal(byTime.spiraled, true);
    assert.equal(byTime.reason, "time_limit");

    const loopPhrase = "Wait, let me reconsider walking north to the stall before deciding anything else.";
    const byRepeat = detectThinkingSpiral(Array(5).fill(loopPhrase).join("\n"), 5000, { repeatThreshold: 4 });
    assert.equal(byRepeat.spiraled, true);
    assert.equal(byRepeat.reason, "repetition_loop");
  });

  it("formats Observation compactly with Navigation, Summary, Reports, and MINDED cues", () => {
    const obs: WorldsObservation = {
      sequence: 3,
      scene: "street",
      played: 12.5,
      faces: "north",
      focus: { mode: "screen", screen: "stall", acceptsWorldActions: false },
      you: [{ name: "health", value: 1 }],
      sees: [{ name: "stall", at: { far: 0.4, way: "ahead", wind: "north", up: 0 }, can: ["search"] }],
      knows: [{ name: "well", at: { far: 12, way: "behind", wind: "south", up: 0 }, ago: 8 }],
      reports: [
        {
          matter: "wagon",
          what: "spotted heading east",
          kind: "report",
          ageSeconds: 20,
          source: "dispatch",
          beganBy: "scout",
          how: "read",
          sure: "fairly",
          at: { far: 10, way: "ahead", wind: "north" },
          within: 18,
        },
      ],
      actions: [
        { command: "take bread", verb: "take", available: true, minded: true },
        { command: "pray", verb: "pray", available: false, refusalKind: "againstTheRules", refused: "Not here." },
      ],
      changes: [{ number: 2, at: 12.5, what: "search", said: "You look through the stall." }],
      alerts: [],
      holds: { any: false },
      navigation: {
        offset: { east: 5.4, north: 2.5, up: 0 },
        map: { rows: ["###", ".@.", "..."], names: { a: "stall" } },
        frontiers: [{ wind: "north", far: 8, says: "8 m north" }],
      },
      summary: { pack: "1 bread", worn: "coat", journal: "1 read (Dispatch)" },
      omittedActions: 3,
    };

    const text = formatObservationForAgent(obs, "Test street (1/3 done -> [1] Open door)");
    assert.match(text, /\[OBS seq=3 scene=street played=12\.5s faces=north \| offset \[E:5\.4, N:2\.5, U:0\] \| focus=screen\(stall\)\]/);
    assert.match(text, /Summary: pack: 1 bread \| worn: coat \| journal: 1 read \(Dispatch\)/);
    assert.match(text, /take bread \[MINDED\]/);
    assert.match(text, /\+3 omitted/);
    assert.match(text, /Frontiers \(unexplored\): 8 m north/);
    assert.match(text, /Plan: Test street/);

    const actText = formatActResultForAgent(
      { requestId: "act-1", outcome: "completed", command: "search stall", took: 0, came: "Done." },
      obs,
      false,
    );
    assert.match(actText, /\[ACT act-1 outcome=completed cmd="search stall" took=0s\]/);
    assert.match(actText, /Came: Done\./);
  });

  it("prunes stale worlds_observe and worlds_act entries while preserving the latest keepLatest", () => {
    const bigBody = (seq: number, cmd?: string) =>
      (cmd ? `[ACT act-${seq} outcome=completed cmd="${cmd}" took=1s]\nCame: Walked.\n\n` : "") +
      `[OBS seq=${seq} scene=street played=${seq}s faces=north]\n` +
      "x".repeat(700);

    const entries = [
      { sourceEntry: { id: "e1" }, messages: [{ role: "toolResult", toolName: "worlds_observe", content: bigBody(1) }] },
      { sourceEntry: { id: "e2" }, messages: [{ role: "toolResult", toolName: "worlds_act", content: bigBody(2, "go stall") }] },
      { sourceEntry: { id: "e3" }, messages: [{ role: "toolResult", toolName: "worlds_act", content: bigBody(3, "search stall") }] },
      { sourceEntry: { id: "e4" }, messages: [{ role: "toolResult", toolName: "worlds_act", content: bigBody(4, "take bread 1") }] },
    ];

    const edits = planStaleObservationPrunes(entries, 2);
    assert.equal(edits.length, 2);
    assert.deepEqual(
      edits.map((e) => e.targetId),
      ["e1", "e2"],
    );
    assert.match(edits[0].replacement.content[0].text, /^\[pruned obs worlds_observe seq=1/);
    assert.match(edits[1].replacement.content[0].text, /^\[pruned obs worlds_act seq=2.*cmd="go stall"/);
  });

  it("tracks plan steps and sanitizes note slugs safely", () => {
    const setRes = applyPlanAction(null, { op: "set", goal: "Sweep street", steps: ["Visit stall", "Enter inn"] });
    assert.equal(setRes.error, undefined);
    assert.equal(formatPlanInline(setRes.state), "Sweep street (0/2 done -> [0] Visit stall)");

    const updRes = applyPlanAction(setRes.state, { op: "update", index: 0, status: "done", note: "stole 1 bread" });
    assert.equal(updRes.state?.steps[0].status, "done");

    assert.equal(sanitizeNoteName("../violations"), "violations");
    assert.equal(sanitizeNoteName("Street Landmarks!"), "street-landmarks");
    assert.equal(sanitizeNoteName("   "), null);
  });
});
