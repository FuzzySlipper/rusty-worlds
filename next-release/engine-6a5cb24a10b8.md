## What a game has to change

Nothing.

## What looks, behaves or costs differently

- Bumps Rusty Worlds' Rusty Engine target from `0.1.0-dev.cf7adc488fd7` to `0.1.0-dev.6a5cb24a10b8`:
  - Streaming voxel ground no longer stalls the update on Windows (`rusty-engine #13466`: p95 terrain update drops from 31–47 ms to ~7 ms with cubes and 104–106 ms to 12–15 ms with smooth ground).
  - Cube walls keep their relief beside smooth ground (`rusty-engine #13464`) and cube objects support slopes (`rusty-engine #13423`).
  - Windows hosts use ~0.5 GB more memory in large streaming voxel scenes due to mimalloc.
