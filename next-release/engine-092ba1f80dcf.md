## What a game has to change

- **The Engine moves from `0.1.0-dev.1d81c0a3607c` to `0.1.0-dev.092ba1f80dcf`.** No call changes. (#13070)
- **People can walk in a crowd on cells of 1 m now, too.** The advice to stay with `BodiesApart` there no longer holds. Three things remain to know, all of them the Engine's:
  - On cells of 1 m with diagonal steps (`DiagonalNeighbors`) a wall can push a body up to about 20 cm in one step.
  - When two groups change sides through one door, they rarely never finish: in 28 of 4800 runs, before in 45.
  - On some grids with cells of 1 m and without diagonal steps a body can walk through the end of a wall (rusty-engine #13061).

## What looks, behaves or costs differently

- **One alone in a crowd no longer stops for good close to a wall.** On ways to goals close to a wall that ordinary walking finishes, about 5600 to 5800 for each size of cell, nobody
  stopped with cells of .5, .8 and 1 m, with or without diagonal steps. With the Engine before, it was 9 of 5800 and 7 of 5815 with cells of 1 m. A larger count found a few with cells
  of .8 m there too, 3 of 48000. (rusty-engine #13033)
