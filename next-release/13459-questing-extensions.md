## What a game has to change

- Nothing. All new properties and saved-state fields are optional with backward-compatible defaults; existing quest kinds and saves keep working unchanged.

## What is new

- `QuestStep.Closes` and `QuestStep.Stops` close open waits and stop running limits before `Opens` and `Starts` apply, with full `QuestKind.Check` validation.
- `Wait.Repeats` and edge-triggered `Wait.Retriggers` (with `QuestWaits.Armed` persisted in saves so mid-window reloads never double-fire).
- Durable per-quest facts on `Quest` (`Fact`, `SetFact`, `ClearFact`, `Facts`), saved in `QuestState.Facts`, shown in `Quests.Why`, and guarded against mutation inside read-only predicates.
- `LimitCounts.PlaySeconds` limits with `Quests.NextPlayAt` and `Quests.SettlePlayAt`, independent of world-hours fast travel and sleep.
- Quest-scoped prompt holds via `Quests.Hold` / `Quests.Release` (`Quest.HeldBy`, `Quest.IsHeld`, persisted in `QuestState`) that pause only the held quest and shift its `Hours` and `PlaySeconds` deadlines forward on release.
