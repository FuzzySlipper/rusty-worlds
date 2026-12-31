# Travel

Map travel for the player on a road (#13137, part of #13136). The code lives in `RustyWorlds.Roads` beside [journeys](journeys.md), and Crossroads proves it on the `wagon` scene's 84 m bent road.

**The idea:** the player stays one present actor in the `Roster` with the same identity and belongings, never sent away as a wagon driver. While the player travels on a road, a saved trip record (`TravelState`) alongside `ClockState` is the single authority for where the player is. Stepping down uses a normal `Places.Trip` with `HoldsWorld = true`, and the trip record stays authoritative until the player actually stands on the new ground.

## Shared road arithmetic

`RoadCourse` holds the road arithmetic shared by `Journey` (wagons) and `RoadTravel` (the player):

- `RoadDirection` (`Forward` toward `Road.Length`, `Backward` toward `0`) and `Road.At(metres, direction)` give position and facing in either direction, matching a reversed road at every bend.
- `Passed` counts how many of `Road.Gates` lie on the `0`-side of the traveller (`0 <= Passed <= Gates.Count`). Going forward, the next gate is `Gates[Passed]`; going backward, it is `Gates[Passed - 1]`. Reversing keeps `Passed` unchanged, so turning back from a shut gate never tries to cross that gate.
- `At(moment)` and `Along(moment, from)` compute distance from `(Metres, Since, Speed)` without summing per-frame steps.
- `NextWhenMoving` rounds appointment times to three decimal places (`RoadCourse.TimeDigits = 3`), matching `Journey` so simultaneous gate and arrival moments agree regardless of step size, playback speed, or saves.

Reins, company, rolling bodies, and pushing off the road stay on `Journey` and `Journeys`.

## The trip record contract

`RoadTravel` owns the player's active trip and implements `IExplains` for the developer inspector.

| State | Authoritative location (`Where()`) | World time on `Advance` / `Step` |
| --- | --- | --- |
| On foot (`!IsActive`) | `Roster.Where(player)` | Ordinary play (`Clock.Step`) |
| `Moving` | `Course.SpotAt(Course.At(moment))` | Bounded `Clock.Pass`, player advances |
| `Paused` or `Blocked` or `Arrived` | `Course.SpotAt(Course.Metres)` | Zero (browsing and pausing pass no time) |
| `Waiting` | `Course.SpotAt(Course.Metres)` | Bounded `Clock.Pass`, world advances only |
| Stepping down (`IsSteppingDown`) | `Course.SpotAt(Course.Metres)` | Zero (`HoldsLoading` holds world time) |

### One answer to "where is the player?"

Proximity, weather, noticing, reports, and the inspector all ask `RoadTravel.Where()` (or `Where(double moment)`). Wire `Inspector.Where = who => who == player && travel.IsActive ? travel.Where() : null` so both structured (`Inspector.Data`) and text (`Inspector.Of`) reports match the trip record (including while loading) and switch back to the placed body once stepped down. The player's body stays `Presence.Awake` in `Roster` with the same `ActorId` and pack, and is never read while `IsActive` is true.

### Leaving the scene and keeping the old body quiet

1. `SetOut` calls `Journeys.BackToTheRoad()` first so every live wagon returns to its road, then calls `ITravelRules.LeftScene(course)` so the game can dismiss any other live actors near the abandoned body (keeping only the player in `Roster`).
2. While `Travel.IsActive`, `IRosterRules.GroundAt(spot)` must return `Ground.Elsewhere` for the old loaded ground — only the destination ground being loaded for a step-down `Places.Trip` becomes `Ground.Loading` and `Ground.Ready`. That guarantees a wagon passing right over the abandoned body never comes into play and never triggers a sighting there.
3. On the clock's `AtAStop` callback, skip live-scene activation (`Journeys.Step(0)`) while `Travel.IsActive`.
4. Register `Travel.HoldsPlay` and `Travel.HoldsLoading` in `PlayTime.Holds` (or `ITimeRules.HeldBy`). `HoldsPlay` is true whenever `IsActive` and outside `Advance`, preventing any concurrent ordinary `Clock.Step`.
5. `Playback` scales `Step(realSeconds)` as `realSeconds * Clock.Pace * Playback` and never modifies `Clock.Pace` or the trip's travel speed.
6. Put `new Due("travel", () => travel?.NextAt, at => travel!.SettleAt(at))` on the `Clock` list after gates. Requests (`Halt`, `Wait`, `Reverse`, `StepDown`) made while advancing defer through `Clock.Interrupt` so every event due at the same moment finishes before stopping; calls between advances settle any events already due at `Clock.Now` first.

### Saving and restoring

Save `Travel.Read()` (`TravelState?`) in the same atomic save part as `Clock.Read()`, `Ledger.Read()`, `Journeys.Read()`, and container state. `TravelState` holds:

- **Course and timing:** `Road`, `Metres`, `Since`, `Speed`, `Passed`, `Direction`, `WaitUntil`, `Playback`. Saving in motion keeps `(Metres, Since)` unchanged so rounded stop times do not drift across loads.
- **Pending choice:** `Phase`, `Held` (such as `Halt.Gate`), and `Pending` (`TravelStop`), so stopping at a gate, halt, or interruption stays awaiting the player's choice after reload.
- **Interrupted arrival and retry:** `Landing` (`TravelLanding?`) while a step-down `Places.Trip` was in flight, and `LastLanding` (`TripEnd?`) after a failed landing.

**Restore order:**

1. Restore `Ledger`, `Things`, `Clock`, and `Journeys`.
2. Place the player into `Roster` (`Roster.Send(player, ...); Roster.Step(Roster.Now)`) while `Travel.IsActive` is still false so the player enters `Roster` awake with their belongings.
3. Call `Travel.Restore(saved.Travel, roadLookup)`.
4. Only run live-scene activation (`Journeys.Step(0)`, `See()`, `Things.ComeAll()`) when `!Travel.IsActive`.

## The placement contract

Stepping down moves the player from the trip record onto real ground through `Places.Crossings`:

1. `StepDown(Spot? to = null, string? why = null)` halts motion or waiting (honouring events due at `Clock.Now`), records `PendingLanding`, and asks `Crossings.Ask(new Places.Trip(why, target) { HoldsWorld = true, Then = ... })`.
2. While loading, `HoldsLoading` is true (`Clock.Step` and `Advance` both hold time at zero) and `Travel.Where()` still answers from the trip record.
3. If `Crossings` succeeds (`TripEnd.Arrived`), `Roster.SetDown` places the player on the floor, `RoadTravel` clears the trip record and closes any remaining travel passage without repeating `ITravelRules.Arrived`, and calls `ITravelRules.SteppedDown(landed)` so the game can sync the camera/body and activate the new ground (`See()`, `Journeys.Step(0)`).
4. If `Crossings` fails (`NoRoom`, `NeverReady`, `Refused`, `OriginRefused`, `CalledOff`), `PendingLanding` clears, `LastLanding` records the failure, `ITravelRules.LandingFailed` runs, and the trip record stays intact at the exact same metres, clock, and phase. The player can retry `StepDown`, reload and retry, wait, reverse, or resume without paying time twice or firing arrival twice.
5. If saved while loading (`PendingLanding != null`), `HoldsLoading` is immediately true on reload and `Travel.Where()` stays authoritative; calling `Travel.ContinueLanding()` from the game's loading/meanwhile update (before `Crossings.Step()`) re-issues the `Places.Trip` and completes placement cleanly.

```csharp
// On the clock's list, after the gates:
new Due("travel", () => travel?.NextAt, at => travel!.SettleAt(at)),
new AtAStop("everyone", _ => { if (travel?.IsActive == true) return; roster.Place(); journeys.Step(0); }),

// Holds in PlayTime:
play.Holds("the way there", () => travel.HoldsLoading);
play.Holds("travelling", () => travel.HoldsPlay);

// Every loading/meanwhile update (even while held):
travel.ContinueLanding();
crossings.Step();
```

## Contrasting cases in Dagger and Wandering

Reading both games shaped what stays in Worlds and what stays in each game:

- **Dagger (`DaggerfallExpedition`, `DaggerfallTravelPolicy`):** travels pixel-by-pixel over an atlas with cautious/reckless/halt/camp modes, ships, lodging, and band encounters. It already uses a `HeldElsewhere` guard so menus freeze map time, refuses invalid landings (`Entry()` at sea), and saves open-map state including waiting encounters. Its pixel grid, fatigue, lodging, and encounter tables stay in Dagger; the shared part is a saved trip record, bounded clock advances, pending stops, and placement that preserves progress when refused.
- **Wandering (`PartyTravel`, `MapTravel`):** travels continuous 2D routes with fatigue, sled load, boat legs, night/weather multipliers, and deferred ground settlement (`SettleParty` / `ArrivalReady` / `ArriveWhenReady`). Because it stored position in the player continuation rather than a separate authoritative trip record, stopping on unready or blocked ground needed special cases to avoid snapping back to the old body or re-charging time. Giving the trip its own saved record and stepping down through `Places.Trip` with `HoldsWorld = true` solves that once for all games.

## Routes, forks, pricing, and belief vs reality (#13140)

W2a extends `RoadTravel` over an existing list of road connections supplied by the game without mutating land, clock, or supplies (unlike `TrailRouter.Link`, which lays trails into a `TrailNetwork`). Open-country navigation grid search stays in W2b (#13148), and `Journeys` stays single-road for now.

### Read-only road network (`RoadNetwork`)

Games supply existing `Road`s, `RoadJunction`s linking real positions (`OnRoad(Road, Metres, int? Passed)`), and optional named `RoadPlace`s into an immutable `RoadNetwork`:

- **Join anywhere, either way:** queries (`Routes`, `BestRoute`, `Price`, `TryPrice`) accept any `OnRoad` position along any road in the network — not only road ends or junctions — and search in both `Forward` and `Backward` directions without touching the clock, land, or supplies.
- **Preserving gate side on detour:** `RoadTravel.CurrentPoint` returns `OnRoad(course.Road, At(now), course.Passed)` so rerouting from right in front of a shut gate retreats away from that gate cleanly while still blocking passage forward through it.
- **Small, steady choices:** `Routes(..., maxRoutes)` returns up to `maxRoutes` distinct simple ways ordered by `IRoutePolicy.Score` (default: total duration), then arrival time, distance, and canonical road/metres order — completely independent of the order in which roads or junctions were supplied. Strictly worse detours that leave a road and rejoin the same road around an open, gate-free stretch are omitted. When no permitted way exists, `RouteChoices.WhyNot` and `RouteChoices.Refusals` state why.

### Belief vs physical reality — two questions, one sum

Previews and live movement share the exact same piecewise leg/condition arithmetic (`TravelMath`, `RoadCourse.TimeDigits = 3`), while keeping what the traveller **believes** separate from **actual** current conditions:

- **Preview (`IRoutePolicy`):** `MayUse(leg, out whyNot)` supplies permissions (such as walker vs wagon), `KnownMayPass(road, gate, moment, out whyNot)` checks gates from what the traveller knows, and `ExpectedConditionAt(road, direction, along, moment)` supplies expected speed, `TravelCostRate`s, and the next expected change (`Until` / `UntilMetres`). Hidden damage or an unforecast storm must never leak into `IRoutePolicy`.
- **Actual movement (`ITravelRules`):** `MayPass(course, gate, moment)` checks the real gate, and `ActualConditionAt(road, direction, along, moment)` (plus optional `ActualEntryCosts` and `ActualWaitingConditionAt`) supplies real current conditions. Call `RoadTravel.RefreshCondition()` if an unexpected live event changes speed or rates mid-stretch.
- **Condition changes and ties:** every `Until` / `UntilMetres` transition is scheduled as its own rounded moment on `Clock` via `RoadTravel.NextAt`, identical across a single long advance, small slices, playback speeds, and saves mid-stretch. When events fall on the exact same moment, the order is always **gate, then condition change, then arrival**.

### Costs are told, not charged

Worlds sums named `TravelCost(Kind, Amount)` entries (`PerMetre` and `PerTime` rates plus optional flat leg entry costs) and reports each committed slice once through `ITravelRules.CostsIncurred(added, moment)` as well as `RoadTravel.IncurredCosts` and `RoadTravel.CostOf(kind)`. Worlds never modifies packs, health, or needs directly:

- The game decides what to deduct when `CostsIncurred` fires (never repeated across a reload, because uncommitted slices are only committed once).
- If a game already drives `Living` needs (such as hunger or thirst) through `Roster.Pass` on the `Clock`, do **not** deduct those same needs a second time from `CostsIncurred`; keep `TravelCostRate` for travel-specific costs (fatigue, light fuel, load wear, tolls) or treat preview-only estimates as display-only.

### Multi-leg trips, rerouting, and saving at a fork

- `RoadTravel.SetOut(RoutePreview, ...)` and `SetOut(IReadOnlyList<RouteLeg>, ...)` carry a trip automatically across junctions, firing `ITravelRules.ChangedLeg(completed, next, moment)` at each junction.
- `RoadTravel.Reroute(RoutePreview / IReadOnlyList<RouteLeg>, resume, destination)` replaces only the remaining legs from the traveller's current spot (after discovering a closed deck, choosing another way at a fork, or changing destination) **without resetting `Elapsed`, `Distance`, or `IncurredCosts`**.
- `TravelState` saves remaining `Legs`, `LegIndex`, `Destination`, `Goal`, committed `Elapsed`/`Distance`/`Costs`, and the active slice anchor/rates/condition boundary (all optional with safe defaults so W1 saves remain compatible).

```csharp
// Preview using traveller knowledge (read-only: leaves clock, land, and supplies alone):
RouteChoices choices = network.Routes(travel.CurrentPoint ?? network.PlaceNamed("start"), "store", clock.Now, knownPolicy);
if (choices.HasRoute)
{
    if (travel.IsActive) travel.Reroute(choices.Options[0], resume: true, destination: "store");
    else travel.SetOut(choices.Options[0], destination: "store");
}
// When blocked at an unknown closed deck, record knowledge and re-query from travel.CurrentPoint:
// a walker detours via an alternate permitted road; a wagon with none waits or reverses, keeping incurred costs.
```

## Pairwise range entry and exit (#13141)

W3 answers one geometric question for two uses on W1 road legs: given timed movement along roads, when do two selected travellers enter and leave a chosen horizontal range (a short distance for contact, a longer distance for a possible sighting)? Choices to stop or enter play belong to W4a (#13143), terrain-dependent sightings to W4b (#13149), and escort/attack rules stay in the game.

### Selected pairs, subjects, and hysteresis

- **`RoadSubject`** binds a stable caller-chosen `Id` (and optional `ActorId`) to a live motion reader (`RoadMotion`: `Absent`, `Standing(Spot, until)`, or `Moving(RoadCourse, until)`). Built-in factories cover `RoadTravel`, `Journeys` by name, fixed `Standing` spots, and custom `RoadSubject.From` suppliers. A custom motion function must be deterministic and read-only: returning the same `RoadMotion` for the same moment whenever asked.
- **`RangeWatch`** registers only the pairs that matter (`Id`, `First`, `Second`, `Range`, optional `Kind`, `ExitRange`, `CheckEveryMetres`) — never all-pairs $N^2$ comparison. The same two travellers can carry separate watches for sighting and contact. Setting `ExitRange > Range` prevents enter/exit chatter when moving side by side near the edge; omitted, both thresholds are equal. Two spots in different `Place`s are never in range regardless of coordinates.

### Continuous analytical solver, barriers, and clock ordering

- **Exact across jumps and bends:** `RoadRanges` walks the piecewise-linear `Road.Points` polylines of both subjects in closed form (`|pA(t) - pB(t)|_xz² <= R²`) across bends, overtaking, waiting, and two moving travellers, rounding boundaries up to `RoadCourse.TimeDigits = 3`. A single `Clock.Pass` jump past both entry and exit reports both with identical timestamps, positions, directions, and stable identities — with zero `LooksAgain` hooks and independent of step size. Touches shorter than `0.001` s report both `Enter` and `Exit` at that moment in that order.
- **Game barriers (`IRangeRules.MayMeet`):** decides whether a river, height difference, or wall prevents contact. Inside a horizontal range interval, `MayMeet` is probed at road-anchored marks (multiples of `RangeWatch.CheckEveryMetres`, default `2.0 m`, belonging to each road rather than the call time) plus interval endpoints and closest approach, then bisected on flips — so cutting time differently never changes detection. Openings shorter than `CheckEveryMetres` are not guaranteed to be noticed. Call `RoadRanges.Refresh(subjectId?)` when an external barrier changes without moving either traveller.
- **Clock placement and deterministic tie order:** register `new Due("ranges", () => ranges?.NextAt, at => ranges!.SettleAt(at))` on `Clock` **after** gates, `travel`, and `journeys` so gate closures, halts, turns, and speed changes update affected predictions first. When multiple transitions share the exact same moment, they settle in fixed order: `Exit` before `Enter`; smaller `ExitRange` first on exit / larger `Range` first on entry (sighting wraps contact); then `RangeWatch.Id` (ordinal).
- **Arrival, vanishing, and save/restore idempotence:** a pair already within range when watched enters once at that moment; a meeting due at the exact moment a journey arrives or ends (`Journeys.End`) is still reported with both travellers where they met before exiting with `RangeExitReason.Absent` and the vanishing traveller's last spot (distinguishing `Absent` from `Parted` and `Blocked`). Save `RoadRanges.Read()` (`RangePairState`) alongside `ClockState`, `TravelState`, and `JourneyState`, and restore with `RoadRanges.Restore(...)` (before or after `Watch`). Saving or immediately resuming inside an active interval never emits a second `Enter`; leaving (`Exit`) and returning does.

```csharp
// On the clock's list, after gates, travel, and journeys:
new Due("travel", () => travel?.NextAt, at => travel!.SettleAt(at)),
new Due("journeys", () => journeys.NextAt, journeys.SettleAt),
new Due("ranges", () => ranges?.NextAt, at => ranges!.SettleAt(at)),

// Watch only selected pairs (short contact + longer sighting):
RoadSubject player = RoadSubject.Of("player", travel);
RoadSubject wagon = RoadSubject.Of("wagon", journeys, "wagon");
ranges.Watch(new RangeWatch("player:wagon:sight", player, wagon, range: 16, kind: "sighting", exitRange: 17));
ranges.Watch(new RangeWatch("player:wagon:contact", player, wagon, range: 4, kind: "contact"));
```

## Stepping into live road meetings (#13143)

W4a turns pairwise contact from W3 (`RoadRanges`) into an optional choice (`MeetingPhase.Offered`) and step-down landing (`MeetingPhase.Landing`) without introducing a second mode for wagons or parties on foot: **the journey still leads, near and far** ([journeys](journeys.md)).

### Offer, landing, and room for both before anyone moves

- **`RoadMeetings` (`IMeetingRules`):** receives `RangeEvent`s via `ContactEntered` / `ContactExited` (ignoring non-player pairs and contacts while on foot). The game decides `MeetingDecision.Pass`, `MeetingDecision.Offer`, or `MeetingDecision.MeetNow` (such as an ambush). `Offer` and `MeetNow` stop `RoadTravel` at the exact contact moment with zero extra time elapsed.
- **Going on means pass:** calling `RoadTravel.Resume`, `Reverse`, `Reroute`, or `Wait` (or `RoadMeetings.Pass`) clears an open offer and notifies `IMeetingRules.Passed`. Because `RoadRanges` keeps `InRange == true` across saves and immediate resumes, no second offer is invented within the same contact.
- **`Journeys.CouldCome(Journey)` and `ICrossingRules.AlsoFits`:** when stepping down into a meeting, `Crossings` checks `ICrossingRules.AlsoFits(trip, taken)` once ground is ready and the player's own spot is found (on the player's approach side via `RoadMeetings.IsOnApproachSide`). `RoadMeetings.AlsoFits(trip)` calls `Journeys.CouldCome(one)` — the exact same read-only ground and room check `Journeys.Step(0)` uses — without moving anyone. If either the player or the journey's driver has no room, `Crossings` fails with `TripOutcome.NoRoom` (naming who lacked room), nobody moves, and the paused trip and open offer stay intact for retry or reload. Guards without room come later as today.
- **One hand places each actor:** `Crossings` moves only the player; `ITravelRules.SteppedDown` calls `Journeys.Step(0)` at the same moment so the journey brings its driver, wagon, and guards into play. On foot there is no "in a meeting" state: the wagon rolls on unless stopped (`InTheWay` or `Journeys.SetSpeed(one, 0)`), and cargo stays in the wagon's own container.
- **One place to refuse setting out or going on:** `ITravelRules.RefusesToGo(bool settingOut)` (default `null`) is asked by `RoadTravel.SetOut` (`settingOut: true`) and by `Resume` / `Reverse` / `Reroute` / `Wait` (`settingOut: false`). It serves committed threats under way (blows or shots in `Strikes`), unresolved forced ambushes (`RoadMeetings.WhyNotGo`), and game travel restrictions alike.
- **Minimal save state:** `RoadMeetings.Read()` saves only an open `MeetingOffer?` (null when none is open or on foot). Everything else — the in-flight landing, active range intervals, journey, ledger, cargo, and `Strikes` — stays saved where it lives.

```csharp
// Wire contact events from IRangeRules into RoadMeetings:
void IRangeRules.Entered(RangeEvent entered) => meetings.ContactEntered(entered);
void IRangeRules.Exited(RangeEvent exited) => meetings.ContactExited(exited);

// Check room for the met journey's driver in ICrossingRules.AlsoFits before moving anyone:
ActorId? ICrossingRules.AlsoFits(Trip trip, IReadOnlyList<Arrival> taken) => meetings.AlsoFits(trip);

// Refuse leaving live play while a threat is under way, or escaping an unresolved ambush:
string? ITravelRules.RefusesToGo(bool settingOut) => settingOut ? ThreatUnderWay() : meetings.WhyNotGo;
```

## Terrain-dependent road sightings, reports, and tracks (#13149)

W4b builds on W3 (`RoadRanges`), `Noticing` (`Aware` / `Taking`), `Knowledge`, `Traces`, and the one `Clock` so a game can tell a **live sighting**, a **stale last-seen spot**, **old news (dated dispatch)**, and a **trail (tracks)** apart without imposing any map display, without `LooksAgain`, without all-pairs scanning, and without requiring the scene to be resident.

### Selected directed watches and anchored checks

- **`SightingWatch(Id, RangeWatchId, Observer, Target, CheckEvery, Matter?, ObserverHolder?)`:** attaches a directed observer-to-target watch to a longer-range geometric `RangeWatch` in `RoadRanges`. One geometric watch can drive `A -> B`, `B -> A`, or both under different ground, visibility, weather, sound, or stealth rules, allowing asymmetric discovery well before physical contact.
- **Explicit `CheckEvery` (no hidden default):** every watch states its own world-clock sampling interval in seconds (for example `10 s` of world time in Crossroads). Checks run only while the pair is inside its geometric `RangeWatch` interval — at geometric entry `t_enter` and at world-clock anchored multiples `k * CheckEvery`. Because both depend only on world time (never frame or slice cuts), arbitrary playback speeds and mid-sighting saves hit the exact same samples.
- **Two bounds, kept apart:**
  1. **Look bound (`CheckEvery`):** any continuous visible window strictly longer than `N` seconds is guaranteed to contain at least one anchored sample. At `N = 10 s`, that is **15 m** at walking speed (`1.5 m/s`) or **14 m** at wagon speed (`1.4 m/s`) against a stationary observer, and **28–30 m** of combined motion when two travellers approach head-on. When a single clear look suffices (`SightingCheck.Clear` with `Taking.Warns == 0`), this also guarantees spotting. Briefer glimpses shorter than `CheckEvery` may fall strictly between adjacent anchored ticks (`k * CheckEvery`, `(k + 1) * CheckEvery`) and go unnoticed.
  2. **Gradual noticing bound (`RoadSightings.GuaranteedNoticeWindow`):** when a watch uses gradual `Noticing` accumulation (finite `Brings > Taking.Fades` and/or `Taking.Warns > 0`), a window longer than `CheckEvery` guarantees a look (and may raise `Uneasy`), **not** `Awareness.Knows`. Reaching `Knows` requires a continuous visible window strictly longer than `RoadSightings.GuaranteedNoticeWindow(checkEvery, brings, enough, taking)` (accounting for the worst-case wait for the first anchored look plus consecutive ticks to reach `Enough` and `Taking.Warns`).

### No second memory, strict loss of sight, and silent ranges

- **`Knowledge` is the single memory:** every direct sighting (`How.Saw` / `How.Heard`), found track (`How.Found`), and secondhand dispatch (`How.Read` / `How.Told`) lives in `Knowledge`, keeping event time (`Account.At`), learning time (`Learned.Since`), source (`How`, `Began`, `From`), confidence (`Sure`), and last observed location (`Where`, `Within`) separate. `RoadSightings.Best` and `KnownBy` construct read-only `SightingRecord`s (`SightingKind.Live`, `LastSeen`, `Trail`, `Report`) straight from `Knowledge` so each game decides how to mark, list, or render sightings.
- **Loss of sight stops fresh updates everywhere:** the instant `ISightingRules.Check` returns `SightingCheck.None` (behind cover or stealthed) or `RangeExited` fires, `IsInSight` becomes `false`, `Knowledge.Keeps` stops immediately, `SightingRecord.Kind` flips `Live -> LastSeen`, and `EventAt` / `Where` stay frozen while `Within` widens naturally through `Knowledge`. Ordinary player HUD and words output must read from `SightingRecord` / `Knowledge`, never live hidden journey metres.
- **The range never gives away a hidden party:** entering or leaving geometric range while unnoticed raises no events, no warnings, no clock stops, and no arrival changes. `ISightingRules.React` chooses `Note`, `Warn`, or `Interrupt` (via `Clock.Interrupt`) only when something is actually noticed, lost, found, or reported, and an `Uneasy` warning names nothing not yet known.
- **Dated dispatches and empty-road tracks:** `ReceiveReport` wraps `Knowledge.Hears` so a late report describes a past spot and time without disclosing where a moving party is now (and never overrides a newer direct sighting in `Knowledge.GoesBy`). `CheckTraces` and `TraceWatch` inspect `Traces` at geometric arrival without polling; tracks record when (`Trace.At`) and which way (`Trace.Where.Yaw`) from the trace itself and never where the party is now, while washed-out traces leave a lost trail.
- **Measured cost (24 hours, 10 watched pairs, `CheckEvery = 10 s`):** on a full 86,400 s day of walking (`1.5 m/s`), 5 far out-of-range pairs cost **0** checks and 5 crossing caravans (300 m range) take **107 checks** in ~16 ms (~13 KB total). In the worst case where all 10 hidden pairs move continuously side-by-side inside range for 24 straight hours, **86,410 checks** complete in ~380 ms (~4.4 µs/check, 0 B/check steady state).

```csharp
// On the clock's list, right after ranges:
new Due("ranges", () => ranges?.NextAt, at => ranges!.SettleAt(at)),
new Due("sightings", () => sightings?.NextAt, at => sightings!.SettleAt(at)),

// One long-range geometric watch can serve asymmetric directed sighting watches:
ranges.Watch(new RangeWatch("player:wagon:sight", player, wagon, range: 30, kind: "sighting", exitRange: 32));
sightings.Watch(new SightingWatch("player->wagon", "player:wagon:sight", player, wagon, checkEvery: 10, matter: "wagon", observerHolder: "player"));
sightings.Watch(new SightingWatch("driver->player", "player:wagon:sight", wagon, player, checkEvery: 10, matter: "player", observerHolder: "driver"));
```

## Open-ground routes and joining roads on the right bank (#13148)

W2b extends W2a (`RoadNetwork` and `RoadTravel`) with field legs searched by Rusty Engine over a game-supplied coarse terrain contract (`IOpenGround`, `IFieldRoutePolicy`, `FieldNetwork`) in `RustyWorlds.Roads` (`src/RustyWorlds/Roads/Fields/`). A game using W2a alone for road-only travel does not need to touch any of these types.

### Engine search findings and missing Engine capability (`rusty-engine #13209`)

Measured against Engine `0.1.0-dev.dd895a0a4483` via `EngineTestHost`:

- **`Spatial.ReplaceNavigation` + `ReplaceNavigationTraversal` + `RequestWeightedNavigationPath`** (in a dedicated `SpatialSession`, zero fine voxels or collision geometry, live ground untouched):
  - `64×64` (16 m): build 3.4 ms, overlay 1.5 ms, weighted A* 3.2 ms, unreachable 1.3 ms.
  - `128×128` (16 m): build 3.9 ms, overlay 0.9 ms, weighted A* 4.5 ms, unreachable 7.4 ms.
  - `256×256` (16 m): build 24.0 ms, overlay 6.5 ms, weighted A* 8.9 ms, unreachable 59.7 ms (32,768 visited).
  - Explicit integer `Y` levels isolate bridges over underpasses at any `CellSize`.
- **`Spatial.ReplaceCollisionNavigation`** (coarse static mesh, 8 m cells): `64×64` derives in 37.3 ms (step 0.26 ms), `128×128` in 86.2 ms (step 0.46 ms), with diagonals, `MaximumDrop`, `NavigationArea.Solid`, and `NavComponents`, **but** cubic `Y = floor(supportY / CellSize)` collapses any bridge/underpass whose clearance is smaller than `CellSize` (`SameCell`).
- **`rusty-engine #13209`** requests exposing `DiagonalNeighbors`, directed `NavEdgeAdmission` (with per-edge costs), `NavComponents`, and multi-`GridId` on `ReplaceNavigation` (already present inside `svc-pathfinding`), plus a separate wish for decoupled vertical level quantization on collision-derived navigation.
- Until `#13209` lands, one internal adapter (`CoarseEngineGrid`) encodes blocked edges and stacked bridge/underpass layers into `ReplaceNavigation` (never exposed publicly and never saved), labels connected components so unreachable map pointer-hover previews reject in O(1) (**0.07–0.18 ms** on `128×128` / 2 km × 2 km, vs 7.4 ms raw Engine flood), and refuses steep asymmetric drops both ways with `"too steep to come down"`.

### Build cost, incremental preparation, and localized updates

Measured on `128×128` (2 km × 2 km at 16 m cells, `EngineTestHost`):

- **Cold full build:** ~130–146 ms (up to ~370 ms on a busy runner) when built on demand on the first query for a mode or after an unscoped revision change.
- **Ahead-of-time and stepped preparation (`Prepare`, `PrepareStep`, `IsPrepared`):** call `FieldNetwork.Prepare(policy, startTime)` when a place loads, or call `FieldNetwork.PrepareStep(policy, startTime, maxCells)` across update frames so the first pointer hover over the map never stalls the game (works on single-threaded browser builds as well). At `maxCells: 512`, `128×128` completes in 64 steps averaging **~2.0 ms/step** (plus one ~25 ms finalize/upload step to `Spatial.ReplaceNavigation`); any `Routes(...)` call before completion finishes only the remaining work.
- **Localized ground or hazard-area changes (`InvalidateRegion`):** when ground or a known hazard area changes in one place (such as a footbridge washing out or a causeway opening), call `FieldNetwork.InvalidateRegion(min, max)` after applying the change. Only coarse cells overlapping `[min..max]` (and their 1-cell border of adjacent edges) are re-sampled, then crossings, components, and the Engine grid are refreshed (~**26 ms** on `128×128`, vs ~130–146 ms full rebuild — mostly the Engine full-grid upload until `#13209` adds partial updates). Changes made without `InvalidateRegion` fall back safely to a full rebuild on revision change.
- **Pointer-hover previews once prepared:** **0.07–0.18 ms** on unreachable targets (O(1) component check + bounded direct barrier probe) and **1.6–3.9 ms** on cached reachable hover cells.

### Fields and roads together, on a country with many roads

A field leg can join any road anywhere, so a country with 20 roads has thousands of legs that could be part of a way. Searching for all of them took about 30 s a question. `FieldNetwork` now guesses first and searches afterwards:

1. Every possible leg starts as a guess: the straight line at the best pace that `ExpectedFieldConditionAt` gives on any ground at that time. Where the pace changes on the way, such as when rain stops, the guess follows `TravelCondition.Until`.
2. A small search over roads and guesses picks a way. Only the field legs on it are searched for by the Engine, and what they really take replaces the guess. A leg to one join also says how near the joins beside it can be at best.
3. This goes on until no way that is left could be more than 3 % better than the best real one, or until 24 field legs have been searched for. `RouteChoices.StoppedEarly` tells of the latter.
4. `RoadNetwork` prices what was found, so gates, hours, weather and costs count exactly as on roads alone.

The offers are the best way, the best one straight across the fields, the best one along roads, and then whatever else was found, up to `maxRoutes`. A way along roads crosses fields only to get to its first road and from its last. It gets up to 8 searches of its own and may be about 10 % longer than the best such way.

Finished field legs are kept until `IOpenGround.Revision` or `IFieldRoutePolicy.PolicyRevision` changes, so a pointer that moves over the map mostly pays for the legs near it. To spread one question over frames, ask it in steps:

```csharp
// Each time the pointer has moved to another place:
question = field.Ask(home, TravelPoint.Field(underPointer), clock.Now, knownFieldPolicy);

// Once a frame:
if (question.Answer is null && question.Step()) Show(question.Answer!);
```

Measured on a made country of 8,192 m with 128 by 128 cells, 24 roads and 5 bridges (`ManyRoadsTests`, on a Linux build machine):

| | Before | Now |
| --- | --- | --- |
| Searches for one question | about 1,465 | 3 to 25 |
| Time for one question | about 30 s | 12 to 290 ms, half of them under 120 ms |
| The next place under a pointer | about 30 s | half of them under 13 ms, 190 ms at most |

What this gives up, and what a game should know:

- A field leg that goes through a road's `Gate` meets it: the leg carries the gate too, and `KnownMayPass` and `ITravelRules.MayPass` are asked about it as on the road. That holds where the ground on both sides (3.5 m from the middle) keeps people from walking round. Where it doesn't, they do walk round, so a gate that is meant to hold somebody needs walls in `IOpenGround`.
- The best way can be up to about 3 % longer than the best there is. Against a search over every pair, on 492 questions in 17 smaller countries, the most was 2.3 %, and 36 stopped early.
- The guess looks at eight places of each `GroundPoint.Kind`. Where the pace differs much within one kind, by height for instance, a better way may be missed. Give such ground a kind of its own.
- A pace that gets better without `Until` saying so can't be foreseen, and a better way may be missed too.

### Connected coarse terrain, local checks, and exact smoothed pricing

- **No false shortcuts across water or bridges:** `IOpenGround.SurfacesAt` returns all surface layers at `(x, z)` (for example layer 0 underpass at `y = 0` and layer 1 bridge deck at `y = 3.5`). A coarse cell split by water or a barrier between two banks is never emitted as a single merged cell; points standing on either bank inside a split cell anchor locally only to their own bank. Joining or leaving a road requires matching actual elevation (`IFieldRoutePolicy.MaxJoinElevationDiff`), so an underpass never jumps onto a bridge deck overhead.
- **Smoothed way, not staircase cells:** Engine `RequestWeightedNavigationPath` owns 100% of open-ground search. Returned coarse paths are tightened only where local sub-cell checks pass and integrated weighted terrain cost does not increase, so a straight diagonal walk over open ground pays exact Euclidean distance and cost (never inflated by 4-neighbor stair-stepping) and close field-vs-road choices stay unbiased.
- **Belief vs reality and mid-field saves:** `FieldCrossing` entries (narrow footbridges, fords) become `Gate`s on the **dry entry bank** of generated field legs (`FieldRoad`). Previews consult only `IFieldRoutePolicy.KnownMayCross` and `KnowsArea` (leaving room for per-query area exclusions in Engine `#13088`). Live `RoadTravel` checks `ITravelRules.MayPass` and `FieldRoad.ConditionAt` on the exact same `TravelMath` arithmetic, replans only the remaining legs via `RoadTravel.Reroute` on discovery, and saves field legs purely as world points and gates (`FieldRoadState.Capture` / `FieldRoadState.Lookup`, zero grid cell numbers).

```csharp
// Warm up ahead of time when a place loads (or step incrementally with field.PrepareStep(policy, clock.Now, maxCells: 512)):
using FieldNetwork field = new(engine.Spatial, openGround, roadNetwork);
field.Prepare(knownFieldPolicy, clock.Now);

// Read-only mixed road + open-ground preview (leaves live ground, clock, and RoadNetwork untouched):
RouteChoices choices = field.RoutesVia(
    TravelPoint.FromTravel(travel, roadNetwork),
    TravelPoint.Field(underpassSpot, layer: 0),
    TravelPoint.Place("store"),
    clock.Now,
    knownFieldPolicy);

if (choices.HasRoute)
    travel.SetOut(choices.Best!, destination: "store");

// Save midway across a field (world points only, no grid cells) and restore:
IReadOnlyList<FieldRoadState> savedFieldLegs = FieldRoadState.Capture(travel, roadNetwork);
travel.Restore(savedTravel, FieldRoadState.Lookup(roadNetwork, savedFieldLegs));
```

## Crossroads proof and what comes later

Crossroads' `wagon` scene exercises `RoadTravel`, `RoadNetwork`, `RoadRanges`, `RoadMeetings`, `RoadSightings`, and `Crossings` through the public API (`tests/Crossroads.Tests/Wagon/RoadTravelProofTests.cs`, `tests/Crossroads.Tests/Wagon/RoadRoutingProofTests.cs`, `tests/Crossroads.Tests/Wagon/RoadRangesProofTests.cs`, `tests/Crossroads.Tests/Wagon/RoadMeetingsProofTests.cs`, `tests/Crossroads.Tests/Wagon/RoadSightingsProofTests.cs`) and typed sequences (`words/scripts/wagon-travel.txt`, `words/scripts/wagon-routes.txt`, `words/scripts/wagon-meeting.txt`, `words/scripts/wagon-sightings.txt`), and the dedicated `field` scene (`crossroads/Field/`, `tests/Crossroads.Tests/Field/FieldTravelProofTests.cs`, `words/scripts/field.txt`) exercises W2b open-ground travel and road joins:

- Setting out both ways and midway along the 84 m bent road, halting, waiting, reversing, and stepping down midway while keeping the same player and carried grain.
- Gate at 56 m open, shut at the exact due moment, and opening at the exact due moment, in both directions.
- The wagon passing right over the abandoned body while the player waits at 84 m, with no arrival and no sighting there (including across a reload).
- Failing a landing for lack of room, reloading, retrying, interrupting mid-load with a second reload, and landing with zero extra time charged.
- Matching position, clock, cargo, and single arrival across a long advance, small pieces, two playback speeds at fixed world pace (`Pace = 30`), and saves in motion and at a stop.
- A fork at 28 m with two existing ways to the store (`the road to the store` with a closable 56 m deck and walker-only `the footpath`) plus `the ridge lane` to `overlook`, with rain starting partway down a leg: forecast and outcome agree under good information across cuts/saves; an unknown break matches the intact preview until discovery, after which a walker detours and a wagon with no legal way waits; a wrong weather forecast does not leak actual rain into the preview; changing destination and reloading at the fork preserve remaining legs, elapsed time, and costs.
- Pairwise range detection (#13141): player and wagon from opposite ends at sighting and contact ranges, an overtaker passing both, two parties meeting while the player waits elsewhere, crossing on different levels and opposite banks rejected by `MayMeet`, and a gate closing before, at, or just after a predicted meeting — identical across long jumps past both ends, short advances, playback speeds, and saves before, during, and after contact.
- Road meetings (#13143): stepping down to meet the wagon from the opposite end (fast and slow ground, and words-only in `words/scripts/wagon-meeting.txt`), taking 6 of 14 sacks and parting so the remaining 8 arrive once with no invented second meeting; standing beside the rolling wagon so it arrives at the exact untouched moment (at pace 1 and pace 30); stopping it for ten minutes so it arrives exactly ten minutes later; occupied approach fallback on the approach side; blocked player or driver (`Journeys.CouldCome`) failing with `NoRoom` before anyone moves while a blocked guard joins later; saves at choice, mid-load, mid-meeting, and after parting; and committed blows or flying shots in `Strikes` refusing map travel and preserving exact timing across save/reload.
- Open-ground travel and road joins (#13148, `field` scene): a road fork, short field, 2 m river bisecting a 4 m coarse cell (false shortcut across water blocked on both banks), walker-only 1.0 m timber footbridge, wagon waiting when the stone bridge gate shuts (with plain player-facing refusal sentences on HUD and exact figures on the developer page), unknown shut bridge gate routing cleanly over the bridge until stopping in front of the gate and replanning across the field and footbridge, y = 0 m underpass beneath the y = 3.5 m stone bridge (including waypoint routing via the underpass), unreachable moat-ringed island, steep bluff drop refused with `"too steep to come down"`, hidden footbridge washout matching intact previews until discovery on the dry west bank before replanning only the remaining trip, and saving midway across the field with identical final position and costs.

- Road sightings (#13149): dated scout dispatch read after the wagon rounded the bend and turned north (past event time vs learning time, source, confidence, frozen eastbound spot); sightline gap longer than `CheckEvery = 10 s` spotting identically across `Playback = 1`, `Playback = 8`, long jumps, short steps, and mid-sighting saves vs a 6 s glimpse missing; disappearance behind the bend hedgerow freezing `Knowledge` and player words with zero live metres leaked; empty road with wheel tracks at the bend naming when and which way (north) while washed-out tracks leave a lost trail; asymmetric spotting before physical contact; and a hidden party inside sighting range leaving stops, happenings, and words identical to none being there.
