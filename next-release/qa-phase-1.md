## What looks, behaves or costs differently

- `AgentSessionOptions.IncludeTooFarActions` now defaults to `false`, omitting `RefusalKind.TooFar` entries from `Observation.Actions` while keeping non-distance refusals (`AgainstTheRules`, `NotReady`, etc.) and `go <target>` visible. Set `IncludeTooFarActions = true` to restore the previous full list.
- `AgentSession` now orders `Observation.Actions` with available actions ahead of unavailable refusals and prioritizes screen/modal choice actions when `Focus.Mode` is `Screen` or `Modal`, and `Observation.Navigation` is populated by default (set `IncludeNavigation = false` to omit it).
- `QaOracles.Standard(...)` now includes seven built-in continuous Channel 2 oracles (adding `ActionContractCoherence`, `NoFocusSoftlock`, and `NoLeakageOrRawIds` alongside the existing four).
- `Typist` now appends a player-blind blocker hint (`Blocked near <name>` or `Blocked by terrain or geometry`) when `go` ends in `GoingState.Stuck`.

## What is new

- `SeenGround.DrawWindow(feet, radius)` and `SeenGround.Frontiers(feet, maxHints)` provide bounded player-blind explored-ground ASCII windows and unexplored frontier bearings computed purely from `SeenGround` without peeking at hidden world geometry.
- `Observation` gains optional `Navigation` (`NavigationSlice`: coarse relative `Offset`, local `Map` window, `Frontiers`), `Summary` (`PlayerInventorySummary`: compact `Pack`/`Worn`/`Journal` lines with automatic `ITypedGame.Journal` fallback), and `OmittedActions` (when capped by `AgentSessionOptions.MaxActions`).
- Three new Channel 2 oracles in `QaOracles`: `ActionContractCoherence()`, `NoFocusSoftlock(maxHeldSteps)`, and `NoLeakageOrRawIds(forbiddenTokens)` (plus `QaTruth.HiddenTokens` and `AnswerWords.Json(QaViolation)`).
- `scripts/play.sh qa <scene> [--seed S] [--out DIR]` exposes `QaRunner` over a strictly Channel 1 NDJSON stdio bridge (`observe`, `peek`, `observeSince`, `acknowledge`, `act`, `status`, `close`) while silently running Channel 2 truth + oracles and writing `trajectory.jsonl`, `violations.jsonl`, `repro.json`, `repro.txt`, and `meta.json` to `--out`.
