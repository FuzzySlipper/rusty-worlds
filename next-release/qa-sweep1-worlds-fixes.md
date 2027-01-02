## What looks, behaves or costs differently

- `AgentSession` now surfaces `PlayerAction.WhileHeld` actions (including `Plain` choice actions such as `travel`) in `Observation.Actions` while the world is held (`Holds.HeldBy != null` or `Focus.Mode == Modal`), preventing focus softlocks where the only exit verbs were hidden.
- `AgentSession` now populates `RequestStatus.Came` with the formatted player-facing reply for structured asides (`help`, `help <verb>`, `look <target>`, `map`, `compass`, and `deal` offers) instead of leaving `Came` null.
- `QaOracles.NoStuckOrOutOfPlaceActors` now flags `GoingState.Stuck` only on steps that executed a walking command (`go ...` or `within <seconds> go ...`) rather than re-flagging stale stuck state on subsequent non-walk commands.
