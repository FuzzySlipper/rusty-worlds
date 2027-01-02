## Minds 4 — Crossroads Yard & Road Group Combat (#13206)

### Added in Crossroads
- Added the `yard` scene (`Crossroads.Yard`): four raiders (leader, archer, and two melee raiders) fighting as a coordinated `CombatGroup` in a farmyard with a barn, cart, well, and open/shut gate behind the player.
  - Demonstrates truthful callouts (`Spotted`, `Flanks`, `Covers`, `FetchesHelp`, `LeaderFell`) with zero omniscience, `GroupTurns` over `MeleeCircle` (with switchable `PreferInFront` from `#13006`), `Pressure` (with `FirstMisses` for the archer's first arrow), smooth `Presses -> Next` handoffs, `LeaderFallPause`, morale contagion (`Courage`), yielding when cornered with the gate shut (`Yields`), and an unseen flanker behind the barn retaining courage until witnessing the leader's fall.
- Added the `road` scene (`YardScenario.Wolves`, also switchable via `scenario wolves` / `scenario raiders` inside `yard`): three wolves on a dark night road with a companion fighting beside the player.
  - Demonstrates wolf howl propagation, pack flanking without covering or fetching help, independent `MeleeCircle` and `Pressure` turns for the companion, pack-size-dependent wolf courage breaking when the companion kills one wolf, and animals fleeing to the woodline without yielding.
- Added the `V` overhead tactical view (`yard-view`, `IScene.OverheadCamera`) displaying each fighter's `GroupPart`, melee circle slot / waiting ring place, companion's independent melee circle, and active turn holder, with full save/restore support (`SceneList.From`).

### Game migration notes
- No breaking changes to `RustyWorlds` public APIs (Crossroads consumes the published `RustyWorlds v0.1.143-dev` NuGet package unchanged).
