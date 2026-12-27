## What a game has to change

- **The Engine moves from `0.1.0-dev.6a01b7f5d002` to `0.1.0-dev.0546dbaa5578`.** No call of the Engine's or of Worlds' changes. What follows
  counts for a game that comes from `6a01b7f5d002`; one from an older pair reads the notes of the releases in between as well. (#12927)
- **A hand-written `IWeatherService`** needs `DrawAtOnce`. Other services written by hand for tests still build as they are.
  (rusty-engine #12908, #12886)

## What looks, behaves or costs differently

- **A frame that was held up says so in the terminal:** `the frame of step N was held up: …`, for one with a stage of 100 ms or more, with its stages
  and the graphics driver's calls that took 50 ms or more meanwhile. `slow driver calls: none` means that no call of the Engine's to the driver took
  that long. `docs/performance.md` of the Engine says more. (rusty-engine #12866)
- **On Windows a display that stands still for a second or more no longer costs the game its graphics card.** Until now everything was made anew
  then. What makes such a display stand still isn't found. (rusty-engine #12866)
- **`rusty dev` no longer loads the page again and again** when a build writes one of the watched files as it was, for instance on a drive that
  Windows and Linux share. (rusty-engine #12866)

## What is new

- **Weather that is set outright can be seen at once:** `engine.Weather.DrawAtOnce()` after `SetFronts` or `SetFair`. Without it new clouds follow after
  8 to 12 seconds, as before. Worlds doesn't use it yet, so the Weather page's clouds still follow. (rusty-engine #12908)
- **38 calls that a game asks every step can answer in the game's own memory,** such as `Spatial.SampleLight` and `Audio.QueryArrival`, and then make
  no new memory. `docs/csharp-product-style.md` of the Engine says how. Worlds doesn't use them yet. (rusty-engine #12886)
