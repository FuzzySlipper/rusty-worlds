## What a game has to change

- Nothing. Crossroads consumes the published `RustyWorlds v0.1.143-dev` public API unchanged.

## What looks, behaves or costs differently

- Added the Crossroads `hill` scene (`YardScenario.Watch`, also switchable via `scenario watch` in `yard`, #13207): four raiders against four of the village watch in the same farmyard, watched from the raised north hill overlook with walkable terraces out past the near/far boundary.
- NPC-vs-NPC fights in `hill` use `Chooser`, `Courage` (including the `+30` home-defense bonus for the village watch), `Yields`, `CombatGroup` (with watch runners able to fetch help), and `MeleeCircle` places without `Pressure` turn throttling.
- Added `YardFarRule` for counted off-screen Watch vs. Raiders combat on discrete clock moments using only `Courage` (same reasons and thresholds), leader status, who goes for whom, real arrow counts, and saved per-person `Dice` — with seamless near/far continuity (no dice re-rolling), `F` (`rest` / `rest 60`) and `away` commands, settled aftermath (yielded raiders bound at the well, fallen in the yard, fled survivors advancing along the road), and full save/restore support.
- Measured 100-fight near vs. far parity in `YardWatchTests` (71% vs. 69% watch win rate, 0.53 vs. 0.53 watch fallen, 1.91 vs. 1.59 raider fallen) and recorded the table in `docs/minds-in-code.md`.
