## What a game has to change

- Nothing. Crossroads consumes the published `RustyWorlds v0.1.143-dev` public API unchanged.

## What is new

- Added the Crossroads `yard` scene (#13206): four raiders (leader, archer, two melee) in a farmyard with barn, cart, well, and open/shut gate behind the player, coordinating via `CombatGroup`, `GroupTurns`, `MeleeCircle` (`PreferInFront` toggleable for #13006), `Pressure` (`FirstMisses`), `Chooser`, `Courage`, and `Yields`.
- Added the Crossroads `road` scene (`scenario wolves`): three wolves on a dark night road with a companion holding an independent `MeleeCircle` and `Pressure`, demonstrating howl propagation, pack flanking without cover/help, pack-size morale breaking, and animals fleeing without yielding.
- Added the `V` overhead tactical view (`yard-view`, `IScene.OverheadCamera`) displaying every fighter's `GroupPart`, melee circle slot / waiting ring place, companion's independent circle, and active turn holder, with full save/restore support.
