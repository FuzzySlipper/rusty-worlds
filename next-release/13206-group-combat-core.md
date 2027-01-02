## What a game has to change

Nothing. Both front-facing melee slot preference (`MeleeCircleTuning.PreferInFront`) and group combat coordination (`CombatGroup` / `GroupTurns`) are strictly opt-in; existing callers keep bit-for-bit identical behavior.

## What looks, behaves or costs differently

- Added opt-in front-facing melee slot preference (#13006) via `MeleeCircleTuning.PreferInFront` (default `false`) and `MeleeClaim.TargetForward`, plus optional `MeleeClaim.PreferredBearing` and `MeleeClaim.WaitOnly` for group placement. When enabled, attackers picking a new slot prefer a free reachable slot in front of the target without shuffling already-held slots when the target turns.
- Added Worlds group combat core (#13206 Wave A) in `RustyWorlds.Actors`: `GroupPart`, `MemberCan`, `GroupMember`, `GroupRules`, `CombatGroup`, `GroupCallout` / `CalloutKind`, `GroupState` / `MemberPartState`, and `GroupTurns : IMeleeTurns` coordinating `MeleeCircle` slots, `Pressure` turn order, leader-fall pause/deputy handoff, truthful callouts, and independent companion targets at 0 B/step in steady state.
