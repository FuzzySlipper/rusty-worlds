## What a game has to change

- **The Engine moves from `0.1.0-dev.a165639b8c92` to `0.1.0-dev.ff390e7e7bef`.** No public signature changed.
- **A test that states a grid's `ProjectionHash` or `DerivedColumnCount` can fail:** the same grid has another hash number
  now, and in a second equal session of one test process the count can be 0. (rusty-engine #12601)

## What looks, behaves or costs differently

- **`EngineTestHost` keeps the last eight whole walking grids of its process,** so tests that start in the same place take a
  copy instead of deriving it again. Crossroads' 512 tests took 38 seconds on GitHub instead of 1:09 minutes, and Worlds'
  whole check 2:22 instead of 2:38. (rusty-engine #12601)
