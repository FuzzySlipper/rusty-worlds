## What a game has to change

- Nothing. Games that use W2a (`RoadNetwork` and `RoadTravel`) alone for road-only travel are unaffected.

## What looks, behaves or costs differently

- Nothing changes for existing road-only trips.
- Until the Engine exposes directed edges on `Spatial.ReplaceNavigation` (rusty-engine #13209), steep asymmetric drops on coarse open ground are refused in both directions (`"too steep to come down"`).
- Known and not fixed yet: on a trip over open ground, when a footbridge open by the hour (`ScheduledCrossingOpen`) shuts before the traveller can reach it, no route may be found although a road bridge further along would lead there. The fix comes with the next release.

## What is new

- Open-ground map travel and road joins (`FieldNetwork`, `IOpenGround`, `IFieldRoutePolicy`, `TravelPoint`, `FieldCrossing`, `FieldArea`, `FieldRoad`, `FieldRoadState`, `GroundSurface`, `GroundPoint`) in `RustyWorlds.Roads` (#13148).
- Coarse open-ground routing runs through Rusty Engine's weighted planar search (`ReplaceNavigation` + `RequestWeightedNavigationPath`) in a dedicated `SpatialSession` without mutating live ground or requiring fine voxel terrain, supports ahead-of-time/stepped preparation (`Prepare`, `PrepareStep`, `IsPrepared`) and localized dirty-region updates (`InvalidateRegion`), keeps river-split coarse cells from joining opposite banks, isolates stacked bridge/underpass layers, smooths away staircase inflation before pricing with shared `TravelMath` arithmetic, separates known from actual crossings and numbered hazard areas, supports waypoint routing and mid-field save/restore as world points only, and rejects unreachable pointer-hover targets in O(1).
- Crossroads `field` scene (`crossroads/Field/`, `words/scripts/field.txt`) and named checks (`FieldTravelTests`, `FieldTravelProofTests`) demonstrating walker off-road/footbridge crossings, wagon waiting, underpass elevation separation, river-split bank checks, unreachable island refusal, and mid-field save parity.
