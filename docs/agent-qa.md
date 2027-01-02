# Agent-native QA loop

A trainer-ready guide to running and training small model helpers against Rusty Worlds and Crossroads without a window, GPU, or screenshot pipeline.

> The Engine guarantees. Worlds behaves. The game decides.

Everything in this guide lives in `RustyWorlds.Playing` (`src/RustyWorlds/Playing/`). It builds directly on [playing-in-words.md](playing-in-words.md): the same player-facing `Actions`, `Sight`, `PlayTime`, and `Typist` loop that powers headless scripts and the in-window text console, split cleanly into two channels so a model plays strictly blind while the test runner checks ground truth and invariants on every step.

---

## 1. Overview and strict two-channel architecture

Automated game QA breaks down when the agent playing the game can peek at hidden state. If a model sees an NPC's coordinates behind a closed door, a guard's private belief table, or an unforecast storm, it stops testing what a real player experiences: it walks straight to targets it never spotted, hides information-leak bugs, and learns brittle shortcuts that fail as soon as the cheat channel is removed.

Worlds solves this by splitting the QA loop into two strictly separate channels:

- **Channel 1 (`AgentSession`) — player-blind observation and action.** Safe to hand directly to a small model, scripted policy, or external harness. Exposes only what the player currently sees, remembers, hears, reads, or can do, serialized as compact JSON (`Observation` / `RequestStatus`).
- **Channel 2 (`QaRunner`) — runner-only ground truth, invariant oracles, and repros.** Wraps Channel 1 (`runner.Agent`) alongside separate omniscient world inspection (`QaTruth`), continuous per-step invariant checks (`IQaOracle` / `QaOracles`), and deterministic transcript capture and replay (`QaRepro` / `QaObservationDiff`).

```mermaid
flowchart LR
    subgraph C1["Channel 1 — Player-blind (model-facing)"]
        OBS["Observation JSON\n(Sees, Knows, Reports, Actions,\nChanges, Alerts, Holds, Focus)"]
        MODEL["Small model / policy"]
        CMD["Text command + requestId"]
        SESSION["AgentSession\n(Observe, Act / Begin-Go-Finish, Status)"]
        OBS --> MODEL --> CMD --> SESSION
        SESSION --> OBS
    end

    GAME["ITypedGame + Typist\n(real Engine, Sight, Actions, PlayTime)"]
    SESSION <--> GAME

    subgraph C2["Channel 2 — Runner-only (never fed to model)"]
        RUNNER["QaRunner\n(wraps runner.Agent)"]
        TRUTH["QaTruth\n(Stock, Carried, Actors,\nWitnesses, Extra)"]
        ORACLES["QaOracles / IQaOracle\n(conservation, carrying,\nplacement, silent refusals)"]
        REPRO["QaRepro + Replay\n(ToJson, ToScript,\nQaObservationDiff)"]
        GRADE["Harness grading, reward shaping,\nbug triage & regression export"]
        RUNNER --> TRUTH --> ORACLES
        RUNNER --> ORACLES
        RUNNER --> REPRO
        TRUTH --> GRADE
        ORACLES --> GRADE
        REPRO --> GRADE
    end

    GAME -. "omniscient read" .-> TRUTH
    RUNNER -->|"exposes only runner.Agent"| SESSION
    C2 --x|"HARD BOUNDARY: never sent to model context"| MODEL
```

**The core boundary:** Channel 2 (`QaTruth`, `QaViolation`, `QaStepTrace`, witness beliefs, live positions of hidden actors, raw container stock) is **never** fed into the model's prompt, observation history, offered commands, or refusal text. Channel 2 exists strictly for harness grading, RL/eval reward shaping, continuous bug detection, and deterministic repro export.

---

## 2. Channel 1 — What the model sees and emits

Channel 1 is implemented by `AgentSession` (`src/RustyWorlds/Playing/AgentSession.cs`) over `ITypedGame` and `Typist`, with data records in `Observation.cs`, `Answer.cs`, `Refusal.cs`, `PlayerAction.cs`, and `Thing.cs`.

### Session setup and options

```csharp
using AgentSession session = new(
    game,
    typist: null, // creates and attaches a Typist to game.Typist if omitted
    options: new AgentSessionOptions
    {
        Focus = () => stage.Opened is string screen ? FocusState.OnScreen(screen) : null,
        Reports = () => BuildPlayerReports(game),
        IncludeUnavailableActions = true, // default: true
        KeptEvents = 500,                 // default: 500 (must be >= 1)
        KeptRequests = 200,               // default: 200 (must be >= 1)
    });
```

`AgentSessionOptions` fields:

| Property | Type | Default | Purpose |
| --- | --- | --- | --- |
| `Focus` | `Func<FocusState?>?` | `null` | Optional override for `ITypedGame.Focus`; returning `null` falls back to game/modal/world focus. |
| `Reports` | `Func<IReadOnlyList<Reported>>?` | `null` | Optional override for `ITypedGame.Reports`. Must return only player-known records. |
| `Summary` | `Func<PlayerInventorySummary?>?` | `null` | Optional compact 1–2 line pack/worn/journal summary provider (`Journal` automatically falls back to `ITypedGame.Journal` when omitted). |
| `IncludeUnavailableActions` | `bool` | `true` | When `true`, `Observation.Actions` includes currently refused actions alongside their `RefusalKind` and `Refused` text. |
| `IncludeTooFarActions` | `bool` | `false` | When `false` (default), omits `RefusalKind.TooFar` refusals (`go <target>` already tells the agent to walk closer) while preserving non-distance refusals like `AgainstTheRules` and `NotReady`. |
| `MaxActions` | `int?` | `null` | Optional cap on `Observation.Actions` count (prioritizing available actions, open screen/modal choices, and nearest targets; records overflow in `Observation.OmittedActions`). |
| `IncludeNavigation` | `bool` | `true` | When `true`, attaches `Observation.Navigation` (relative offset from scene start, bounded explored-only local ASCII map window, and player-blind unexplored frontier hints). |
| `MapWindowRadius` | `int` | `10` | Half-width in metres of the local explored map window in `Observation.Navigation` (default `10` -> at most `21×21` m). |
| `KeptEvents` | `int` | `500` | Maximum retained *acknowledged* events in the session log. Unread events are never evicted, even when unread count exceeds `KeptEvents`. |
| `KeptRequests` | `int` | `200` | Maximum completed `RequestStatus` records retained for `Status(requestId)` and idempotent replay. |

### Exact lifecycle

`AgentSession` supports both single-call execution (`Act`) and step-by-step execution (`Begin` / `Go` / `Finish`):

1. **Observe (zero game time):**
   - `session.Observe(bool acknowledge = true)` returns an `Observation` snapshot without advancing `game.Played` or mutating world state. When `acknowledge` is `true` (default), all events up to `LastEventNumber` are marked read and unread `Alerts` are cleared after being included in the snapshot.
   - `session.Peek()` is shorthand for `Observe(acknowledge: false)`. It never drops unread events or alerts.
   - `session.ObserveSince(long afterEventNumber)` returns all retained events with `Told.Number > afterEventNumber` without advancing or dropping the unread cursor.
   - `session.Acknowledge(long eventNumber)` explicitly advances the read cursor up to `eventNumber` (and trims acknowledged history to `KeptEvents`).
   - Session properties: `Script` (`IReadOnlyList<string>`), `UnderWay` (`bool`), `LastEventNumber` (`long`), `UnreadEventCount` (`int`).
2. **Execute a command (two forms):**
   - **Whole command:** `ActionResult result = session.Act(string command, Func<bool> step, string? requestId = null)` submits `command`, steps until `Typist.UnderWay` is `false`, and returns `ActionResult(Request, Answer, Observation, Duplicate)`.
   - **Stepped execution:**
     - `string id = session.Begin(string command, string? requestId = null)` begins `command` and returns its request ID (caller-supplied or auto-generated `req-1`, `req-2`, ...).
     - `session.Go(int steps, Func<bool> step)` advances up to `steps` ticks while `session.UnderWay` is `true`. While running, `session.Peek()` and `session.Status(id)` can inspect mid-action state (`Holds.BusyWith`, `RequestOutcome.InProgress`) at zero game time.
     - `ActionResult result = session.Finish()` finalizes the command once `UnderWay` is `false`.
   - Both `Act(...)` and `Finish()` build their returned `ActionResult.Observation` non-destructively (`acknowledge: false, consumeAlerts: false`), so unread events stay queued until the caller explicitly calls `Observe()` or `Acknowledge(...)`.
3. **Check uncertain delivery (zero game time):**
   - `RequestStatus status = session.Status(string requestId)` answers "what became of request X?" without mutating state or dropping unread events.
   - Returns `RequestOutcome.Unknown` if never seen, `RequestOutcome.InProgress` while in flight (with live elapsed `Took` and `Alerts`), or the recorded final `RequestStatus`.

### Idempotent `requestId` replay semantics

Networked model runners and tool wrappers occasionally time out without knowing whether an action executed. `AgentSession` handles uncertain delivery deterministically:

- Calling `Act(command, step, requestId)` again with an already-completed `requestId` and the **same trimmed command** returns the cached `ActionResult` with `Duplicate = true` without re-executing anything in the game.
- Reusing a completed or in-flight `requestId` for a **different** command throws `InvalidOperationException`.
- Calling `Begin(...)` with a `requestId` that has already completed throws `InvalidOperationException` (use `Act(...)` for idempotent replay or `Status(requestId)` to inspect the recorded outcome).
- Calling `Act(...)` with a `requestId` that is currently in flight throws `InvalidOperationException`.
- When `requestId` is omitted or whitespace, `AgentSession` generates `req-1`, `req-2`, ... while automatically skipping any IDs already claimed by the caller.

### Complete Channel 1 data model

#### `Observation`

| Field | C# Type | JSON Key | Meaning |
| --- | --- | --- | --- |
| `Sequence` | `long` | `sequence` | Monotonically increasing observation counter (starts at 1, increments on every `Observe`, `Peek`, `ObserveSince`, and post-action snapshot). |
| `Scene` | `string` | `scene` | Current scene name (`ITypedGame.Scene`). |
| `Played` | `double` | `played` | Elapsed play clock in seconds (rounded to 2 decimal places). |
| `Faces` | `string` | `faces` | Compass wind the player currently faces (`"north"`, `"north-east"`, `"east"`, `"south-east"`, `"south"`, `"south-west"`, `"west"`, `"north-west"`). |
| `Focus` | `FocusState` | `focus` | Current screen and input focus from the player's point of view. |
| `You` | `IReadOnlyList<Fact>` | `you` | Player self-state, clock hour, weather, and scene facts visible to the player (`ISightRules.Here`). |
| `Sees` | `IReadOnlyList<Shown>` | `sees` | Everything currently in view, ordered nearest first. |
| `Knows` | `IReadOnlyList<Shown>` | `knows` | Remembered out-of-view sightings and `Thing.OnMap` places, ordered nearest first. |
| `Reports` | `IReadOnlyList<Reported>` | `reports` | Secondhand reports, dispatches, tracks, and dated sightings with explicit age and source. |
| `Actions` | `IReadOnlyList<AvailableAction>` | `actions` | Candidate commands built strictly from player-known sightings and declared `Actions`. |
| `Changes` | `IReadOnlyList<Told>` | `changes` | Numbered events noticed since the cursor (`afterEvent`). |
| `Alerts` | `IReadOnlyList<Alert>` | `alerts` | Unread interrupt alerts raised during recent actions. |
| `Holds` | `ActiveHolds` | `holds` | What currently keeps the player busy or holds the world still. |
| `LastRefusal` | `Refusal?` | `lastRefusal` | Most recent command refusal (`null` / omitted if the last completed command succeeded). |
| `LastEventNumber` | `long` | `lastEventNumber` | Cursor watermark of the highest event number reflected in this observation. |
| `Navigation` | `NavigationSlice?` | `navigation` | Optional player-blind local spatial summary: coarse `Offset` (`east`, `north`, `up` from scene start), bounded explored-only `Map` window (`SeenGround.DrawWindow`), and `Frontiers` (`SeenGround.Frontiers`). |
| `Summary` | `PlayerInventorySummary?` | `summary` | Optional compact `pack`, `worn`, and `journal` lines so long-running agents stay anchored across compactions. |
| `OmittedActions` | `int?` | `omittedActions` | Count of additional candidate actions omitted by `AgentSessionOptions.MaxActions` (omitted when `0` / uncapped). |

Methods: `Observation.ToJson()` and `Observation.FromJson(string json)`.

#### `FocusState` and `InputFocusMode`

- `InputFocusMode` enum values (serialized camelCase):
  - `World` (`"world"`) — ordinary first-person play.
  - `Screen` (`"screen"`) — an in-game panel is open (pack, chest/stall search, journal, map, command ring, conversation).
  - `Modal` (`"modal"`) — world is held by a modal prompt, pause, or waiting question.
  - `Loading` (`"loading"`) — ground or another scene is loading (`Actions` is empty while loading).
- `FocusState(InputFocusMode Mode, string? Screen = null, bool AcceptsWorldActions = true)` with factories `FocusState.World`, `FocusState.OnScreen(string screen, bool acceptsWorldActions = false)`, `FocusState.Modal(string heldBy)`, `FocusState.Loading(string? reason = null)`.
- Resolution precedence inside `AgentSession`: `game.Loads || game.Loading != null` -> `options.Focus` -> `game.Focus` -> `now.HeldBy` (`FocusState.Modal`) -> `FocusState.World`.

#### `Fact`, `Shown`, `ThingKind`, and `Bearing`

- `Fact(string Name, object Value, string Words)`: structured key/value paired with player phrasing (`Words` may be empty when not worth printing).
- `Shown(string Name, ThingKind Kind, Bearing At, IReadOnlyList<Fact> Facts, IReadOnlyList<string> Can)` plus init properties:
  - `Hostile` (`bool`) — whether up and hostile to the player.
  - `Ago` (`double?`) — seconds since last seen (`null` when currently in view or known from a map).
  - `OnMap` (`bool`) — `true` when out of view and known via `Thing.OnMap`.
  - `Name` is always the player-known name (e.g., `"keeper"`, `"inn-door"`, or first-sight numbered `"wolf-1"`), never a hidden internal `Thing.Id`.
- `ThingKind` enum: `Someone` (`"someone"`), `Something` (`"something"`), `Place` (`"place"`).
- `Bearing(double Far, string Way, string Wind, double Up)`:
  - `Far`: horizontal floor distance in metres to the thing's body edge (rounded to `0.1`).
  - `Way`: player-relative direction — `"ahead"`, `"ahead to the right"`, `"to the right"`, `"behind to the right"`, `"behind"`, `"behind to the left"`, `"to the left"`, `"ahead to the left"`.
  - `Wind`: compass bearing — `"north"` (`-Z`), `"north-east"`, `"east"`, `"south-east"`, `"south"`, `"south-west"`, `"west"`, `"north-west"`.
  - `Up`: height difference in metres (rounded to `0.1`).

#### `Reported` (dated sightings, tracks, and secondhand reports)

`Reported` represents information that may already be stale. Its `At` bearing points to the **frozen reported spot**, never live coordinates of a moving party.

| Field | Type | JSON Key | Meaning |
| --- | --- | --- | --- |
| `Matter` | `string` | `matter` | Subject of the report (e.g., `"wagon"`, `"raider"`). |
| `What` | `string` | `what` | What the report states happened. |
| `Kind` | `string` | `kind` | CamelCase `SightingKind`: `"live"`, `"lastSeen"`, `"trail"`, or `"report"`. |
| `EventAt` | `double` | `eventAt` | Game clock seconds when the reported event occurred. |
| `LearnedAt` | `double` | `learnedAt` | Game clock seconds when the player learned of it. |
| `AgeSeconds` | `double` | `ageSeconds` | `Math.Max(0, now - EventAt)` rounded to `0.1` s. |
| `Source` | `string` | `source` | Immediate source (`From ?? Began`, e.g., `"dispatch"`, `"scout"`, `"player"`). |
| `How` | `string` | `how` | CamelCase `Noticing.How`: `"saw"`, `"heard"`, `"smelled"`, `"felt"`, `"found"`, `"reasoned"`, `"read"`, `"told"`. |
| `Sure` | `string` | `sure` | CamelCase `Noticing.Sure`: `"hardly"`, `"fairly"`, `"certain"`. |
| `BeganBy` | `string?` | `beganBy` | Originator of a secondhand account, or omitted when `null`. |
| `At` | `Bearing?` | `at` | Bearing from the player to the frozen reported `Spot`, or omitted when `null`. |
| `Within` | `float?` | `within` | Spatial uncertainty radius in metres (`> 0`), or omitted when exact. |
| `GiveOrTake` | `double?` | `giveOrTake` | Time uncertainty around `EventAt` in seconds (`> 0`), or omitted when exact. |

Games build `Reported` items directly from player-owned records via `Reported.From(SightingRecord, now, playerFeet, playerYaw, beginningOf)` or `Reported.From(Learned, now, what, playerFeet, playerYaw, beginningOf)`.

#### `AvailableAction`

Built strictly inside `game.Actions.AtOneLook(...)` from three player-blind passes (and returns `[]` while `Focus.Mode == InputFocusMode.Loading`):

1. **In-view target actions** for every `Shown` in `Sees` (excluding `Plain` actions other than `go`, and skipping actions with `NeedsMuch == true`).
2. **Remembered/on-map target actions** for every `Shown` in `Knows` where `action.On == ActsOn.WhatIsKnown` (uses the player's frozen remembered sighting, never live coordinates).
3. **Targetless and choice-based non-plain actions** (`ActsOn.Nothing` without `NeedsMuch`, and `ActsOn.AChoice` or any non-plain action with `Choices`, filling `Much.Least` when `NeedsMuch` is true).

| Field | Type | JSON Key | Meaning |
| --- | --- | --- | --- |
| `Command` | `string` | `command` | Exact command line to send (e.g., `"go stall"`, `"take bread"`). |
| `Verb` | `string` | `verb` | Action name (`PlayerAction.Name`). |
| `Says` | `string` | `says` | Player-relative bearing (`AnswerWords.Where`) for target actions, or the first sentence of `PlayerAction.Says` for targetless/choice actions. |
| `Target` | `string?` | `target` | Stable player-known target name (e.g., `"stall"`, `"inn-door"`, `"wolf-1"`), or omitted when targetless. |
| `Choice` | `string?` | `choice` | Choice word for `ActsOn.AChoice` / `Choices` actions, or omitted. |
| `Available` | `bool` | `available` | `true` when `game.Actions.WouldRefuse(...)` returned `null`. |
| `RefusalKind` | `RefusalKind?` | `refusalKind` | Refusal category when `Available` is `false`, else omitted. |
| `Refused` | `string?` | `refused` | Player-facing refusal sentence when `Available` is `false`, else omitted. |
| `Minded` | `bool` | `minded` | `true` when available and somebody would mind the action (ownership/social-norm cue visible to the player — never leaks witness presence). |

#### `ActiveHolds`, `Told`, `Alert`, and `Refusal`

- **`ActiveHolds`**: `BusyWith` (`string?`), `HeldBy` (`string?`), `UnderWay` (`IReadOnlyList<string>`), and computed `Any` (`bool`, serialized as `"any"`).
- **`Told`** (items in `Observation.Changes` and `RequestStatus.Happened`):
  - `Number` (`long`, starts at 1, never repeats), `At` (`double`), `What` (`string`), `Said` (`string`), `After` (`double`, seconds since command began).
  - Optional nullable fields: `Who`, `By`, `With`, `Why` (`string?`), `Much`, `Of` (`double?`), `Heard` (`Bearing?`, present when only heard without sight).
- **`Alert`** (items in `Observation.Alerts` and `RequestStatus.Alerts`): `Kind` (`AlertKind`), `Who` (`string?`), `Said` (`string`).
  - `AlertKind`: `Hostile` (`"hostile"`), `Attack` (`"attack"`), `Hurt` (`"hurt"`), `WithinReach` (`"withinReach"`), `Held` (`"held"`), `LongEnough` (`"longEnough"`).
- **`Refusal`**: `Kind` (`RefusalKind`), `Why` (`string`), `Meant` (`IReadOnlyList<string>`), and computed `OfTheWords` (`bool`, serialized as `"ofTheWords"`, `true` for the first three kinds):
  - Faults of the words (`OfTheWords == true`): `NoSuchCommand` (`"noSuchCommand"`), `NothingByThatName` (`"nothingByThatName"`), `WhichOne` (`"whichOne"`).
  - World/game rules (`OfTheWords == false`): `TooFar` (`"tooFar"`), `AgainstTheRules` (`"againstTheRules"`), `NotReady` (`"notReady"`), `QuestionWaiting` (`"questionWaiting"`), `Changed` (`"changed"`).

#### `ActionResult`, `RequestStatus`, and `RequestOutcome`

- **`ActionResult(RequestStatus Request, Answer Answer, Observation Observation, bool Duplicate = false)`**
- **`RequestOutcome`**: `Unknown` (`"unknown"`), `Pending` (`"pending"`), `InProgress` (`"inProgress"`), `Completed` (`"completed"`), `Refused` (`"refused"`), `CutShort` (`"cutShort"`).
- **`RequestStatus`**: `RequestId`, `Outcome`, optional `Command`, `StartedAt`, `FinishedAt`, `Took` (`double`), optional `Came`, optional `Refused`, `CutShort` (`bool`), `Happened` (`IReadOnlyList<Told>`), `Alerts` (`IReadOnlyList<Alert>`), optional `ObservationSequence` (`long?`), and `ToJson()`.

#### Serialization rules (`AnswerWords.Json`)

`AnswerWords.Json(...)` has overloads for `Answer`, `Observation`, `RequestStatus`, and `QaRepro`. All four share `AnswerWords.Plain`:

- `JsonSerializerDefaults.Web` (camelCase property names, case-insensitive deserialization)
- `JsonStringEnumConverter(JsonNamingPolicy.CamelCase)` (enums serialize as camelCase strings)
- `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull` (`null` properties are omitted; non-null `false`, `0`, and `[]` are emitted)
- `UnsafeRelaxedJsonEscaping` and `DefaultJsonTypeInfoResolver` (single-line, browser/WASM-safe JSON)

### Schema-accurate JSON examples

On the wire, `Observation.ToJson()` and `RequestStatus.ToJson()` emit single-line JSON. Pretty-printed below for readability, matching the exact camelCase keys, enum strings, null omission, and computed booleans (`any`, `ofTheWords`) of `AnswerWords.Plain`:

#### Example `Observation.ToJson()`

```json
{
  "sequence": 4,
  "scene": "street",
  "played": 35.4,
  "faces": "north",
  "focus": {
    "mode": "screen",
    "screen": "stall",
    "acceptsWorldActions": false
  },
  "you": [
    { "name": "hour", "value": 10, "words": "ten in the morning" },
    { "name": "health", "value": 1, "words": "" }
  ],
  "sees": [
    {
      "name": "stall",
      "kind": "something",
      "at": { "far": 0.4, "way": "ahead", "wind": "north", "up": 0 },
      "facts": [],
      "can": ["search"],
      "hostile": false,
      "onMap": false
    },
    {
      "name": "inn-door",
      "kind": "place",
      "at": { "far": 6.2, "way": "ahead to the right", "wind": "north-east", "up": 0 },
      "facts": [{ "name": "door", "value": "shut", "words": "shut" }],
      "can": [],
      "hostile": false,
      "onMap": false
    }
  ],
  "knows": [
    {
      "name": "well",
      "kind": "something",
      "at": { "far": 14.5, "way": "behind", "wind": "south", "up": 0 },
      "facts": [],
      "can": [],
      "hostile": false,
      "ago": 8.2,
      "onMap": false
    }
  ],
  "reports": [
    {
      "matter": "wagon",
      "what": "spotted heading east",
      "kind": "report",
      "eventAt": 15,
      "learnedAt": 35,
      "ageSeconds": 20.4,
      "source": "dispatch",
      "how": "read",
      "sure": "fairly",
      "beganBy": "scout",
      "at": { "far": 12, "way": "ahead", "wind": "north", "up": 0 },
      "within": 18,
      "giveOrTake": 5
    }
  ],
  "actions": [
    {
      "command": "take bread",
      "verb": "take",
      "says": "Takes something from what you are searching.",
      "choice": "bread",
      "available": true,
      "minded": true
    },
    {
      "command": "open inn-door",
      "verb": "open",
      "says": "6.2 m, ahead to the right, north-east",
      "target": "inn-door",
      "available": false,
      "refusalKind": "tooFar",
      "refused": "inn-door is 6.2 m away, and to open you have to be within 2 m.",
      "minded": false
    },
    {
      "command": "go inn-door",
      "verb": "go",
      "says": "6.2 m, ahead to the right, north-east",
      "target": "inn-door",
      "available": true,
      "minded": false
    }
  ],
  "changes": [
    {
      "number": 3,
      "at": 35.4,
      "what": "search",
      "said": "You look through the stall.",
      "after": 0
    }
  ],
  "alerts": [],
  "holds": {
    "underWay": [],
    "any": false
  },
  "lastRefusal": {
    "kind": "nothingByThatName",
    "why": "You know of no 'bed' here.",
    "meant": ["stall", "inn-door", "well"],
    "ofTheWords": true
  },
  "lastEventNumber": 3
}
```

#### Example `RequestStatus.ToJson()`

Completed request:

```json
{
  "requestId": "req-take-bread",
  "outcome": "completed",
  "command": "take bread 1",
  "startedAt": 35.4,
  "finishedAt": 36.4,
  "took": 1,
  "came": "Done.",
  "cutShort": false,
  "happened": [
    {
      "number": 4,
      "at": 36.4,
      "what": "take",
      "said": "You take 1 bread from the stall.",
      "after": 1
    }
  ],
  "alerts": [],
  "observationSequence": 6
}
```

Unknown request (zero-time check for uncertain delivery):

```json
{
  "requestId": "never-sent",
  "outcome": "unknown",
  "took": 0,
  "cutShort": false,
  "happened": [],
  "alerts": []
}
```

### Text command grammar (`Asked`, `Actions`, `Typist`)

Commands sent to `AgentSession.Act` or `Begin` are parsed by `Typist` and `Actions.Read` (`Asked.Read`) using one uniform grammar:

```text
<verb> [target | choice] [amount]
```

Parsing rules verified against `PlayerAction.cs`, `Actions.cs`, and `Typist.cs`:

- **Verb:** First whitespace-delimited token, lowercased. Two-word hyphenated verbs can be typed with a space (`strike hard wolf` -> `strike-hard wolf`) when that hyphenated action exists and the second word does not match a known thing name.
- **Filler words:** Leading `to`, `at`, `with`, and `the` right after the verb are ignored (`deal with the keeper` == `deal keeper`).
- **Target / choice:** Remaining non-numeric words are joined with `-` (`go inn door` == `go inn-door`). If a trailing integer belongs to a numbered known name with a space (such as `shop 7`), `Actions.Read` keeps it as the target (`shop-7`) rather than treating it as `Much`.
- **Amount (`Much`):** The first finite invariant-culture number (`take bread 1`, `wait 30`, `go north 10`). Bounds are checked against `PlayerAction.Much` (`Amount(Unit, Least, Most)`).
- **Target resolution (`Actions.Point`):** Matches against `Sight.Known` only. If a word matches several targets, prefers those in view, then those within reach, then those standing beside (`<= 2.5 m`); if still ambiguous, refuses with `RefusalKind.WhichOne` and lists candidates in `Refusal.Meant`.
- **Zero-time built-in asides (`Typist.Asides`):** Never collide with game verbs (`Actions.NoName` forbids it):
  - `look` / `look <name>` — inspect everything in view or one known thing
  - `map` (plus `compass` and `map mark ...` when `ITypedGame.Maps` is provided)
  - `help` / `help <word>` — list all commands (`PlayerAction.Form` + `Says`) or inspect one
  - `note <words>` / `mark [words]` — annotate the script
  - `within <seconds> <command>` — cap a command's duration without cutting a blow mid-swing
  - `expect [not] <condition>` — player-blind assertion (`expect wolf-1`, `expect wolf-1 dead`, `expect health over 0.5`, `expect told <words>`, `expect came <words>`)
  - Optional game-enabled asides: `keys ...` (`Controls`), `hotbar ...` / `commands ...` (`Hotbar`/`OwnCommands`), `journal ...` (`Journal`).
- **Script markers:** Lines starting with `#` are comments, `= <10-hex-fingerprint>` verifies world state parity, and `! ...` marks non-repeatable manual/developer input.
- **Common Crossroads / Worlds verbs:** `go <target|wind> [metres]`, `wait <seconds|ready|news>`, `use [target]`, `deal [target]`, `search <target>`, `take <item> [count]`, `put <item|all> [count]`, `drop <item> [count]`, `pack`, `eat <item> [count]`, `open <target>`, `close <target>`, `read <target>`, `strike [target]`, `shoot [target]`, `hold <direction> <seconds>`, `turn <degrees>`, `reload`, `save`, `saves`, `load <slot>`.
- **Time cap and interrupts:** By default no command runs longer than `Typist.LongEnough` (`30` seconds) unless explicitly given a longer duration in seconds. Ongoing commands stop early (`CutShort = true`) when a new `Alert` arrives (`Hostile`, `Attack`, `Hurt`, `WithinReach`, `Held`, `LongEnough`), never mid-blow while `PlayTime.BusyWith` is set.
- **Live completions (`Offers`):** The interactive typing line uses `Offers.For(game, line)`, which draws from the exact same `Sight.Known` + `Actions.WouldRefuse` boundary and never leaks unseen entities.

### Multi-input equivalence

In Worlds, there is **one** list of `PlayerAction` definitions per scene (`ITypedGame.Actions`), and **one** entry point (`ITypedGame.Ask(Asked)`):

- Pressing the `Use` key (`Pointing` + `UseKey`) builds an `Asked` with the pointed `Thing.Id`.
- Clicking or holding inside the `Search` / `Pack` screen or command ring (`RadialPlace`) dispatches the same verb, ownership (`Minded`), quantity, and `PlayTime` hold.
- A blind agent calling `AgentSession.Act("take bread 1", step)` goes through the exact same `Actions.Ask` -> `PlayerAction` -> `PlayTime` -> container/ownership/witness code path.

For a trainer, this means training and evaluating a small model on Channel 1 tests the **real game rules** players hit with keyboard, mouse, and controller — not a simplified simulator or separate text-adventure layer.

---

## 3. Channel 2 — Runner-only ground truth, oracles, and repros

Channel 2 is implemented by `QaRunner` (`src/RustyWorlds/Playing/QaRunner.cs`) and `QaOracles` / `QaTruth` (`src/RustyWorlds/Playing/QaOracles.cs`).

### `QaRunner` setup and execution

```csharp
QaRunMetadata metadata = new(
    Game: "Crossroads",
    Version: "dev",
    Build: "local",
    Scene: "street",
    Seed: "street-qa-1");

using QaRunner runner = new(
    game: stage,
    metadata: metadata,
    agentOptions: new AgentSessionOptions
    {
        Focus = () => stage.Opened is string open ? FocusState.OnScreen(open) : null,
    },
    truth: () => BuildStreetTruth(stage, street),
    oracles: QaOracles.Standard(street.Contents.Histories));
```

Key members on `QaRunner`:

- `runner.Agent` — the Channel 1 `AgentSession`. **Pass only `runner.Agent` (or `Observation` JSON) to the model.**
- `runner.Metadata` — `QaRunMetadata(Game, Version, Build, Scene, Seed?, StartingState?)`. If `StartingState` is omitted, `QaRunner` populates it automatically with `Typist.Print()` (a 10-hex-character SHA-256 fingerprint of `game.Everything()`).
- `runner.Observe(bool acknowledge = true)` — convenience wrapper around `runner.Agent.Observe(acknowledge)`.
- `runner.Truth()` — Channel 2 snapshot of current ground truth (`QaTruth?`). Never pass this to the model.
- `runner.AddOracle(IQaOracle oracle)` — registers an additional continuous invariant check.
- `runner.Run(string command, Func<bool> step, string? requestId = null)` -> `QaStepResult(Step, Action, Truth, Violations)`:
  1. Captures `worldBefore = game.Everything()` and previous `QaTruth`.
  2. Executes `command` through Channel 1 (`Agent.Act`).
  3. Captures `worldAfter`, `worldPrint`, and updated `QaTruth`.
  4. Evaluates every registered `IQaOracle` against `QaStepContext(Step, Command, Action, Observation, PreviousTruth, Truth, Trace)`.
  5. Records non-duplicate steps into `Transcript` (`IReadOnlyList<QaReproStep>`).
- `runner.CheckInvariants(string? note = null)` — runs all oracles at the current state without submitting a command (useful at scene start or after manual ticks).
- `runner.CaptureRepro(QaRepro? baseline = null)` -> `QaRepro`.
- `runner.Replay(QaRepro recorded, Func<bool> step)` -> `QaReplayResult`.
- `runner.Steps`, `runner.Violations`, `runner.Transcript`.

### Ground truth (`QaTruth`)

`QaTruth(double Played)` carries runner-only snapshots that Channel 1 never sees:

| Property | Type | Built-in helper |
| --- | --- | --- |
| `Stock` | `IReadOnlyList<QaStockEntry>` | `QaTruth.ReadStock(containers, nameOf)` — reads every non-zero `Lot` from `HoldsThings` containers with ownership `Mark` formatted as `"owner:Leave"` or `"owner"`. |
| `RecordedCauses` | `IReadOnlyList<QaStockCause>` | Explicit net item count changes in the current step (`new QaStockCause("bread", -1, Became.UsedUp)`). |
| `Actors` | `IReadOnlyList<QaActorTruth>` | `QaTruth.ReadActors(roster, nameOf, isStuck, isOutOfPlace)` — real `Place`, `Feet`, `Awake`, `Stuck`, `OutOfPlace`, optional `Note`. |
| `Witnesses` | `IReadOnlyList<QaWitnessTruth>` | `QaTruth.ReadWitnesses(knowledge, holders, now)` — ground-truth NPC beliefs (`Witness`, `Subject`, `Knows`, `At`). |
| `Carried` | `IReadOnlyList<QaCarryTruth>` | `QaTruth.ReadCarrying(carrying, things, roster, nameOf)` — `Id`, `CarryPhase`, `Carrier`, `HasBody`, `CarrierPresent`, `TrackedThingExists`, `Centre`. |
| `Extra` | `IReadOnlyDictionary<string, string>` | Arbitrary game-specific truth key/values (e.g., `"wagon-live-metres"`, `"unforecast-storm"`). |

### Built-in invariant oracles (`QaOracles`)

`QaOracles.Standard(Histories? histories = null, bool flagPlayerStuck = true)` enables all seven built-in continuous oracles:

| Factory | Oracle `Name` | What it catches |
| --- | --- | --- |
| `QaOracles.ItemConservation(Histories? histories = null)` | `"item-conservation"` | Sums `QaStockEntry.Count` per item across `PreviousTruth.Stock` and `Truth.Stock` and compares against `Truth.RecordedCauses`. Flags any unexpected duplication/creation, vanishing, or blank `QaStockCause.Cause`. When `histories` is passed, also calls `histories.Look()` and flags any tracked item whose last event is `Became.Lost`. |
| `QaOracles.NoOrphanedCarryingBodies()` | `"no-orphaned-carrying-bodies"` | Inspects `Truth.Carried`: flags non-finite `Centre`, `!TrackedThingExists`, `CarryPhase.Held` with missing or away carrier, `CarryPhase.Settled` with a stray carrier, and `CarryPhase.Airborne` or `CarryPhase.Settling` without a live physics body (`!HasBody`). |
| `QaOracles.NoStuckOrOutOfPlaceActors(bool flagPlayerStuck = true)` | `"no-stuck-or-out-of-place-actors"` | Flags `Trace.GoingStateAfter == GoingState.Stuck` (when `flagPlayerStuck` is `true`), plus any `QaActorTruth` with non-finite `Feet`, empty `Place`, `Stuck == true`, or `OutOfPlace == true`. |
| `QaOracles.NoSilentRefusals()` | `"no-silent-refusals"` | Skips duplicate replays, blank commands, and `#` comments. Flags any `Refusal` with blank `Why`, any `RequestOutcome.Refused` missing a `Refusal`, and any non-aside, non-plain command accepted with zero elapsed time, unchanged `WorldBefore`/`WorldAfter`, zero `Happened`, zero `New` alerts, no `Offers`, no `About`/`Map`/`Points`/`Commands`/`Holds`, and no `GameOutcome`. |
| `QaOracles.ActionContractCoherence()` | `"action-contract-coherence"` | Flags when `Observation.Actions` advertises a command with `available: true` and executing that exact command immediately (with no intervening world change) fails with `OfTheWords`, `AgainstTheRules`, `NotReady`, `TooFar`, or `QuestionWaiting`. |
| `QaOracles.NoFocusSoftlock(int maxHeldSteps = 10)` | `"no-focus-softlock"` | Flags when `Focus.Mode` is `Screen` or `Modal` (or `Holds.HeldBy != null`) with zero `available: true` actions, or when `Holds.Any` persists across `maxHeldSteps` consecutive steps without clearing. |
| `QaOracles.NoLeakageOrRawIds(IEnumerable<string>? forbiddenTokens = null)` | `"no-leakage-or-raw-ids"` | Continuously scans `Observation.ToJson()` and `Refusal.Why` on every step for raw CLR type/namespace names, GUIDs, unresolved template markers, `QaTruth.HiddenTokens`, caller `forbiddenTokens`, hidden Channel 2 witness beliefs, and unseen internal actor identifiers. |

#### Plugging in custom game invariants

Games can add domain-specific invariants via `QaOracles.Custom(name, check)` or by implementing `IQaOracle`:

```csharp
runner.AddOracle(QaOracles.Custom("no-door-teleport", (ctx, violations) =>
{
    if (ctx.PreviousTruth is null || ctx.Truth is null) return;
    QaActorTruth? before = ctx.PreviousTruth.Actors.FirstOrDefault(a => a.Id == "player");
    QaActorTruth? after = ctx.Truth.Actors.FirstOrDefault(a => a.Id == "player");
    if (before is not null && after is not null && before.Place == after.Place
        && Vector3.Distance(before.Feet, after.Feet) > 50f)
    {
        violations.Add(new QaViolation(
            "no-door-teleport",
            ctx.Step,
            ctx.Command,
            $"Player jumped {Vector3.Distance(before.Feet, after.Feet):0.1} m in one command."));
    }
}));
```

### Repro capture, script export, and replay (`QaRepro`, `QaObservationDiff`)

Every `QaRunner` records a compact `QaRepro(Metadata, Steps, FirstViolation?, FirstDiff?)` where each `QaReproStep` holds `(Step, RequestId, Command, WorldPrint, ObservationJson)`.

- **`repro.ToJson()` / `QaRepro.FromJson(string)`** — round-trips the full structured transcript as single-line JSON.
- **`repro.ToScript()`** — exports a plain Worlds script with header comments, violation/diff annotations, commands, and `= <worldPrint>` fingerprint marks, ready for `scripts/play.sh run` or a Crossroads regression test:

```text
# Crossroads. dev, build local.
# scene: street, seed: street-qa-1, start: a1b2c3d4e5
go stall
= 0f9e8d7c6b
search stall
= 1a2b3c4d5e
take bread 1
= 9876543210
```

- **`QaRepro.Compare(int step, string command, Observation expected, Observation actual)`** — compares two observations field-by-field across 13 semantic fields (`scene`, `played`, `faces`, `focus`, `you`, `sees`, `knows`, `reports`, `actions`, `changes`, `alerts`, `holds`, `lastRefusal`) and returns the first `QaObservationDiff(Step, Command, Difference, Expected, Actual)` or `null`. (`sequence` and `lastEventNumber` are intentionally excluded so semantically identical replays match even if extra `Peek()` calls occurred.)
- **`runner.Replay(QaRepro recorded, Func<bool> step)`** — replays every recorded step with its original `RequestId` on a fresh runner, checks both `QaRepro.Compare` and `worldPrint`, runs all attached oracles, and returns `QaReplayResult(Matched, Violations, FirstDiff, Repro)`.

#### Promoting a failing rollout into a regression test

```csharp
// Save when an agent rollout triggers any oracle violation:
if (runner.Violations.Count > 0)
{
    File.WriteAllText("failing-repro.json", runner.CaptureRepro().ToJson());
    File.WriteAllText("failing-repro.txt", runner.CaptureRepro().ToScript());
}

// Promote straight into a named xUnit regression test:
QaRepro repro = QaRepro.FromJson(File.ReadAllText("failing-repro.json"));
QaReplayResult replay = freshRunner.Replay(repro, () => stage.Step(1f / 60f));
Assert.True(replay.Matched, replay.FirstDiff?.ToString());
Assert.Empty(replay.Violations);
```

---

## 4. Training and evaluating small model helpers

This section is written for trainers building compact policy models or LLM helpers (e.g., 1B–9B models) to playtest Worlds-based games.

### The episode loop

Keep the policy isolated from `QaRunner` — pass only `Observation` JSON (or `runner.Agent`) into the model adapter, and keep `QaTruth`, `Violations`, and reward calculation inside the harness:

```csharp
using QaRunner runner = MakeRunner(stage);
Observation obs = runner.Observe(); // zero game time

for (int turn = 0; turn < maxTurns; turn++)
{
    // CHANNEL 1 ONLY: model sees strictly player-blind Observation JSON.
    (string command, string requestId) = policy.Decide(obs.ToJson());

    // Execute through runner so Channel 2 truth + oracles evaluate every step.
    QaStepResult step = runner.Run(command, () => stage.Step(1f / 60f), requestId);

    // CHANNEL 2 ONLY: compute reward, check bugs, decide episode termination.
    double reward = ScoreStep(step.Truth, step.Violations, obs, step.Action.Observation);
    trajectoryLog.Record(obs.ToJson(), command, requestId); // Channel 1 dataset
    harnessLog.Record(step.Step, reward, step.Violations);  // Channel 2 telemetry

    if (step.Violations.Count > 0 || IsGoalReached(step.Truth))
        break;

    // Acknowledge unread events once before the next model turn.
    obs = runner.Observe();
}

QaRepro repro = runner.CaptureRepro();
```

### Compact context budget and structured action grounding

Small models perform dramatically better when the observation stays small and outputs are grounded in structured candidates:

- **Markov-friendly state:** Every `Observation` already summarizes `Focus`, `You`, `Sees`, `Knows`, `Reports`, `Actions`, `Holds`, `LastRefusal`, and unread `Changes`. You do not need to keep 50 turns of full observation JSON in context; keep the latest `Observation` plus a short sliding window of `(command, came/refused, changes)` summaries.
- **Ground commands on `Observation.Actions`:** Prefer constraining or prompting the model to pick from `Actions` (filtering `available == true` first) and visible/known names in `Sees`/`Knows`. This eliminates hallucinated verbs and nonexistent targets.
- **Handle amounts cleanly:** `BuildActions` intentionally omits `NeedsMuch == true` target/targetless actions from `Actions` (and fills `Much.Least` for choice actions that require an amount), while optional-amount actions like `take bread` appear without a number. Teach the model that numeric arguments follow the target/choice (`take bread 1`, `wait 5`, `go north 10`), and that `help <verb>` or `Refusal.Meant` always reveals exact `PlayerAction.Form` syntax at zero game time.
- **Respect `Focus` and `Holds`:**
  - If `focus.mode == "loading"`, wait/step until loading finishes (`actions` will be empty).
  - If `focus.mode == "screen"` (e.g., `"stall"` search open), `acceptsWorldActions` may be `false`; use the screen's offered actions (`take ...`, `put ...`, or close) rather than issuing world movement blindly.
  - If `focus.mode == "modal"` or `holds.heldBy != null`, answer or dismiss the active prompt first.
  - Notice `availableAction.minded == true` — it tells the model (just as the UI tells a player) that somebody will mind the action, without leaking whether a guard is currently watching.

### Handling stale `Reported` facts and `Refusal` responses

- **Treat `Reports` as hypotheses, not truth:** Every `Reported` entry carries `kind` (`"report"`, `"trail"`, `"lastSeen"`), `ageSeconds`, `source`, `beganBy`, `how`, `sure`, and optional `within`/`giveOrTake`. Train the model to check `ageSeconds` and verify on the ground (walk to the reported spot, inspect tracks, read dispatches) rather than assuming a moving target is still at `at`.
- **Treat `Refusal` as zero-cost repair feedback:** A refused command spends `0` seconds of game time. Branch cleanly on `refusal.ofTheWords`:
  - `ofTheWords == true` (`noSuchCommand`, `nothingByThatName`, `whichOne`): pick from `refusal.meant` or check `help` / `Sees` / `Knows`.
  - `tooFar`: issue `go <target>` first, then retry.
  - `notReady`: issue `wait ready` (check `holds.busyWith`).
  - `questionWaiting`: inspect `focus.screen` / `holds.heldBy` and resolve the modal hold.
  - `againstTheRules` / `changed`: read `refusal.why` and `refusal.meant`, re-observe, and adapt.

### Reward and pass/fail shaping with zero leakage

- **Compute all rewards and pass/fail signals from Channel 2:** Use `QaTruth` (actual container stock, actor positions, witness state, `Extra`) and `QaViolation` counts to shape training rewards and evaluate scenario completion.
- **Keep datasets strictly separated:** Never append `QaTruth`, oracle violation messages, or reward explanations into the model's prompt or conversation history.
- **Test for zero leakage automatically:** Include an automated harness check (modeled on `AgentQaLoopTests`) asserting that hidden IDs, live positions of out-of-view actors, witness tables, and `QaTruth.Extra` values never appear in `Observation.ToJson()` or `Refusal.Why`.

### Deterministic seeded rollouts and fast headless execution

- **No GPU, no window, no computer-use stack:** `QaRunner` runs directly on `EngineTestHost` with fixed timestep (`1f / 60f`) and `stage.Play.Waits = true`.
- **Latency-independent physics:** Because the world waits while the model thinks, a 10 ms small model and a 5 s remote model get identical game physics, timers, and RNG rolls for the same sequence of commands.
- **High throughput:** Headless scripts and agent rollouts run 20–50x faster than real time on CPU, allowing large parallel evaluation batches, exact A/B comparisons across checkpoints on identical seeds, and bit-for-bit replay of every rollout.

### Triaging model failures vs real game bugs

When a QA episode fails, use Channel 2 outputs to separate game defects from model mistakes:

| Signal | Likely cause | Next action |
| --- | --- | --- |
| Any `QaViolation` (`item-conservation`, `no-orphaned-carrying-bodies`, `no-stuck-or-out-of-place-actors`, `no-silent-refusals`, or custom oracle) | **Real game or Worlds bug** — even if the model took bizarre actions (weird play exposing an invariant break is the goal of QA). | Save `CaptureRepro().ToJson()` + `ToScript()` and promote into a named regression test. |
| `QaReplayResult.Matched == false` on the same build and seed | **Determinism bug** (time-dependent RNG, unsaved state, or frame-rate dependence). | Inspect `replay.FirstDiff` (`Step`, `Command`, `Difference`, `Expected`, `Actual`). |
| Repeated `Refusal.OfTheWords` with zero violations | **Model grounding / prompting error**, or **unclear player-facing wording**. | Check whether a reasonable player would have typed the same line; if the wording misled the model, fix the game's words rather than patching prompts. |
| Repeated `TooFar` / `AgainstTheRules` where an action should succeed | **Gameplay bug or input-channel mismatch**. | Compare the blind command against real `Use` key / UI screen controls on the same scene. |
| Model chases stale `Reported` target forever or stalls without `Violations` | **Policy capability gap** (missing exploration, epistemic tracking, or termination). | Inspect the Channel 1 transcript and refine training data / reward shaping. |

---

## 5. Concrete Crossroads walkthrough

Two end-to-end reference proofs live in `tests/Crossroads.Tests/Playing/AgentQaLoopTests.cs` (alongside unit tests on the lightweight `YardGame` fixture in `tests/RustyWorlds.Tests/Playing/AgentQaLoopTests.cs`).

### Walkthrough 1 — Owned item, doorway, 3-way input parity, and replay (`street`)

Test: `Street_owned_item_and_doorway_agree_across_use_pack_and_blind_agent_with_invariants`

1. **Channel 1 blind run + Channel 2 invariants (`MakeStreetRunner`):**
   - Starts on `street` with `QaOracles.Standard(street.Contents.Histories)` and a `QaTruth` provider reading all street containers + actor packs (`ReadStock`), carrying bodies (`ReadCarrying`), actors (`ReadActors`), and witness knowledge for `Night.Guard`, `"keeper"`, and `"neighbour"` (`ReadWitnesses`).
   - Confirms zero indoor leakage before opening the door: `bed` is absent from both `start.Sees` and `start.Actions`.
   - Runs `go stall` -> `search stall`. The blind `Observation` reports `Focus.Mode == InputFocusMode.Screen` and offers `take bread` with `Available == true` and `Minded == true`.
   - Runs `take bread 1` with `requestId: "req-take-bread"`, checks `runner.Agent.Status("req-take-bread").Outcome == RequestOutcome.Completed`, and resends the same `requestId` to verify `Duplicate == true` without double-taking.
   - Runs `pack`, while Channel 2 `runner.Truth()` independently confirms exact item conservation (`player` holds `1` `bread` marked `"shop:No"`, `stall` holds `13`) and that `Night.Guard` witnessed the theft (`:stole`, `Attitude.Hostile`).
   - Crosses the doorway: `go inn-door` -> `open inn-door` -> `wait 1` -> `go bed`, confirming `bed` is now in `Sees` with zero oracle violations.
2. **Real `Use` key + `Search`/`Pack` screen parity:**
   - On a fresh identical `street` scene, drives `hands.Pointing.Look`, `hands.Key.Update` (tap to open stall, `search.More` to select 1 loaf, tap refused with `RefusalKind.AgainstTheRules` on the `Minded` steal, hold for `hands.Key.HoldFor` to steal, `search.ShowPack` to inspect the pack, tap `UseKey` to open `inn-door`).
   - Asserts exact agreement between blind agent and real player controls across reach, `Minded`, elapsed take duration, pack summary, ownership `Mark`, remaining stall count, guard witness + attitude, door state, and final feet position (`< 0.05 m`).
3. **Deterministic repro round-trip:**
   - Exports `QaRepro.FromJson(captured.ToJson())`, verifies `ToScript()` contains `take bread 1` and `open inn-door`, and replays it on a third fresh `street` scene via `replayRunner.Replay(...)`, asserting `Matched == true`, `FirstDiff == null`, and zero violations.

### Walkthrough 2 — Stale secondhand dispatch with zero live-position leakage (`wagon`)

Test: `Wagon_sightings_blind_agent_follows_stale_report_to_empty_road_without_live_leaks`

1. Configures `QaRunner` on scene `wagon` (seed `"wagon-sightings"`) with Channel 1 `Reports` built via `Reported.From(record, wagon.Clock.Now, stage.Player.Feet, yaw)` and Channel 2 `QaTruth.Extra` holding `"wagon-live-metres"` and `"wagon-live-heading"`.
2. Blind agent starts seeing `wagon`, runs `wait 30` until `wagon` rounds the bend out of sight (`Changes` notes losing sight of the wagon), then runs `go dispatch` and `read dispatch`.
3. `afterDispatch.Reports` exposes the dated secondhand report (`kind: "report"`, `source: "dispatch"`, `beganBy: "scout"`, `how: "read"`, `eventAt: 15.0`, `ageSeconds > 5.0`), while Channel 2 `runner.Truth()` confirms the real wagon is already past `28 m` heading `north`.
4. Asserts zero leakage in `afterDispatch.ToJson()`: neither the wagon's live road metres nor `"heading north"` appears anywhere in Channel 1 JSON.
5. Blind agent follows the stale eastbound report (`go bend`), finds an empty road and dated northbound wheel tracks (`kind: "trail"`, `ageSeconds > 0`), with zero violations and a clean `QaRepro.ToScript()` export.

### Live CLI / NDJSON bridge (`scripts/play.sh qa`)

External LLM playtesters, harnesses, and subagents can drive Crossroads headless over line-delimited JSON (NDJSON) on `stdin`/`stdout` without writing C#:

```bash
scripts/play.sh qa street --seed run-1 --out /tmp/qa-street-1
```

Options: `--seed S`, `--out DIR`, `--max-actions N` (default `40`, `0` = unlimited), `--map-radius N` (default `10` for `21×21` m), `--include-too-far`, `--no-map`, `--no-flag-stuck`.

**Channel 1 (`stdin` -> `stdout`, strictly player-blind):**
- `{"op":"observe","acknowledge":true}` -> `{"ok":true,"op":"observe","observation":{...}}`
- `{"op":"peek"}` -> `{"ok":true,"op":"peek","observation":{...}}`
- `{"op":"observeSince","afterEventNumber":3}` -> `{"ok":true,"op":"observeSince","observation":{...}}`
- `{"op":"acknowledge","eventNumber":3}` -> `{"ok":true,"op":"acknowledge","lastEventNumber":3,"unreadEventCount":0}`
- `{"op":"act","command":"go stall","requestId":"r1","acknowledge":true}` -> `{"ok":true,"op":"act","request":{...},"observation":{...},"duplicate":false}` (`acknowledge` defaults to `false`; set `true` to advance the unread cursor atomically)
- `{"op":"status","requestId":"r1"}` -> `{"ok":true,"op":"status","request":{...}}`
- `{"op":"close"}` (or EOF) -> `{"ok":true,"op":"close","steps":4,"played":5.2}`

**Channel 2 (`--out DIR`, host-only — never emitted on `stdout`):**
- `trajectory.jsonl` — per-step Channel 1 observations and requests (clean dataset for policy evaluation and helper distillation)
- `violations.jsonl` — per-step `QaViolation` records from `QaOracles.Standard(...)` flushed immediately
- `repro.json` and `repro.txt` — deterministic `QaRepro` snapshot and Worlds script (updated on violation and on close)
- `meta.json` — run metadata, step count, elapsed play time, and violation count

### Autonomous blind QA runner (`scripts/qa/worlds-pi-agent.ts`)

Drive `scripts/play.sh qa` automatically with a local or remote LLM via `pi --mode rpc` (strictly Channel 1 tools, no `bash`, stale-observation pruning, thinking-spiral cutoffs, and instant handoff compaction):

```bash
node scripts/qa/worlds-pi-agent.ts \
  --scene street \
  --model lemonade-23/Muse-Glimmer-1.5-30B-Q8_0 \
  --seed qa-street-1 \
  --out /tmp/qa-street-1 \
  --timeout 900
```

### Running the tests locally

Run the Crossroads end-to-end proofs (including the `QaBridge` NDJSON bridge tests):

```bash
dotnet test tests/Crossroads.Tests/Crossroads.Tests.csproj --filter "FullyQualifiedName~AgentQaLoopTests|FullyQualifiedName~QaBridgeTests"
```

When developing against local changes under `src/`, point Crossroads at the checkout with `WorldsSource`:

```bash
WorldsSource="$PWD" dotnet test tests/Crossroads.Tests/Crossroads.Tests.csproj --filter "FullyQualifiedName~AgentQaLoopTests|FullyQualifiedName~QaBridgeTests"
```

Run the fast synthetic (`YardGame`) Worlds unit suite covering `AgentSession`, `Observation`, `RequestStatus`, all seven built-in `QaOracles`, and `QaRepro` diffing:

```bash
dotnet test tests/RustyWorlds.Tests/RustyWorlds.Tests.csproj --filter "FullyQualifiedName~AgentQaLoopTests"
```
