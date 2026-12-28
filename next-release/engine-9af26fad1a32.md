## What a game has to change

- Nothing. **The Engine moves from `0.1.0-dev.3e7b4509cca3` to `0.1.0-dev.9af26fad1a32`,** and no call changes. What follows counts for a game that comes
  from `3e7b4509cca3`; one from an older pair reads the notes of the releases in between as well. (#13024)

## What looks, behaves or costs differently

- **Voxel ground shows footprints.** Where a game has named a layer of its ground as soft with `GroundMarks.SetSurfaces`, marks were kept in a voxel scene
  but never drawn. They are drawn now, so mud, sand or lasting snow can look different where somebody walks. (rusty-engine #12998)
- **Behind another window a game draws at most 60 frames a second.** The world goes on at full speed. The options menu has "Frame rate in the background" and,
  for a game with sound, "Sound in the background". A game leaves them out with `hide: ['backgroundFrameRate', 'backgroundSound']`. On a page there is
  neither. (rusty-engine #12950)
- **A frame rate measured while another window is in front** is the limited one. `window.behind` in `engine.renderer` says so. (rusty-engine #12950)
- **The picture no longer stops** when a voxel body starts to move for the first time. (rusty-engine #12925)
- **The water of a voxel place no longer stops for good** when a room changes behind a wall or floor four or eight voxels thick, or when one place with
  water gives way to another. (rusty-engine #13008)
- **Less graphics memory** on a Radeon under Linux: 360 MB less in a large scene. (rusty-engine #12963)

## What is new

- Nothing.
