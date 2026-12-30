## What looks, behaves or costs differently

- When a scheduled open-ground crossing closes during a road approach, `FieldNetwork` now rescans road joins, exits, and cross-branch anchors with that crossing excluded (using O(1) reduced components) so upstream road bridges remain reachable while retaining scheduled crossing options (#13148, R13148-12).
