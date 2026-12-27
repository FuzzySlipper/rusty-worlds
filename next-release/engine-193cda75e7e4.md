## What a game has to change

- **The Engine moves from `0.1.0-dev.0546dbaa5578` to `0.1.0-dev.193cda75e7e4`.** No call of the Engine's or of Worlds' changes. What follows
  counts for a game that comes from `0546dbaa5578`; one from an older pair reads the notes of the releases in between as well. (#12946)

## What looks, behaves or costs differently

- **A storm region's `Glow` now lights the cloud about it as well,** and shows in the flat layer of clouds too. A game that sets no `Glow` sees no
  difference. (rusty-engine #12916)
- **On a page in the browser weather and whatever is made in the background now work:** the land under the weather, deferred meshes, partitions and
  navigation grids. They are made by the call that asks for them, so a page can stand still for a moment there. A desktop build is as before. Fires,
  blasts, crowds, water fields and voxel places still can't run on a page. (rusty-engine #12929)

## What is new

- **On a page in the browser the developer menu's tab Commands lists the commands,** and they are offered while typing. (rusty-engine #12930)
- **A light within the clouds,** such as lightning in a storm on the horizon: `engine.CameraView.SetCloudLight`. Worlds doesn't use it yet.
  `docs/skies.md` of the Engine says how. (rusty-engine #12916)
- **A developer tool can be told of every Engine call and how long it took:** `EngineCalls.Listener`. Worlds' Slow moments doesn't use it yet.
  `docs/runtime-profiling.md` of the Engine says how. (rusty-engine #12914)
