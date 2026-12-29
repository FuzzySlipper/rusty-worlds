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

## Crossroads proof and what comes later

Crossroads' `wagon` scene exercises `RoadTravel` and `Crossings` through the public API (`tests/Crossroads.Tests/Wagon/RoadTravelProofTests.cs`) and a typed sequence (`words/scripts/wagon-travel.txt`):

- Setting out both ways and midway along the 84 m bent road, halting, waiting, reversing, and stepping down midway while keeping the same player and carried grain.
- Gate at 56 m open, shut at the exact due moment, and opening at the exact due moment, in both directions.
- The wagon passing right over the abandoned body while the player waits at 84 m, with no arrival and no sighting there (including across a reload).
- Failing a landing for lack of room, reloading, retrying, interrupting mid-load with a second reload, and landing with zero extra time charged.
- Matching position, clock, cargo, and single arrival across a long advance, small pieces, two playback speeds at fixed world pace (`Pace = 30`), and saves in motion and at a stop.

Multi-road routing, forks, changing destinations or travel speeds mid-trip, and travel costs belong to W2a (#13140). Pairwise range entry/exit belongs to W3 (#13141), and stepping into live road meetings belongs to W4a (#13143).
