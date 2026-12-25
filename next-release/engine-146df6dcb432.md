## What a game has to change

- **The Engine moves from `0.1.0-dev.ff390e7e7bef` to `0.1.0-dev.146df6dcb432`.** Its release pages in between have the details.
- **An `IEngineContext` written by hand,** as a test's stand-in may be, needs the new property `PlayerOptions`. (rusty-engine #12620)
- **`VoxelScenePresentation.SetSmallestCube` is gone.** `RustyEngineProductSmallestCube` in the project or
  `RendererSettingsRequest.SmallestCube` sets it for all scenes at once. (rusty-engine #12619)
- **A `SmokeSource` or `SmokePuff` made with all its values** names one more at the end, `Steam`. (rusty-engine #12534)

## What looks, behaves or costs differently

- **A route begins and ends on the side of a thin wall where its positions are.** Where nothing open can be reached straight
  from a position, the Engine now answers `StartNotWalkable` or `GoalNotWalkable`. Before, it gave a route through the wall.
  (rusty-engine #12650)
- **Walking grids over hills** are derived in half the time, and one that follows somebody costs less. (rusty-engine #12649)
- **Far cubes of a voxel world** are drawn at least two pixels wide, which costs less and flickers less. Players can change it
  in the video options, and 0 draws every cube. (rusty-engine #12619)
- **Rain and snow** no longer need the fog's three textures, and auto exposure doesn't count them. (rusty-engine #12635)
- **Tab, the key left of the 1, punctuation, page keys, the number pad and a mouse's side buttons** reach the game while it
  holds the keyboard. Tab doesn't move the page's focus then. A page that listens for one of these keys itself still can, as
  Crossroads' does for typing. (rusty-engine #12620)
- **Sound lags on a busy four-core Linux machine,** as before. It isn't mended yet.

## What is new

- **An options menu with tabs, the player's own keys and volumes, and finding one's way round a screen with a controller** come
  with the Engine now. Worlds adds nothing to them yet. (rusty-engine #12620)
