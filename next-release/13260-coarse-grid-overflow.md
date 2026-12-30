## What a game has to change

Nothing.

## What looks, behaves or costs differently

- `FieldNetwork.Routes(...)` and `FieldNetwork.Prepare(...)` no longer overflow `int32` and hang when called after an incomplete incremental `FieldNetwork.PrepareStep(...)` in either the cell-sampling or edge-linking phase (#13260).
