## What a game has to change

- **The Engine moves from `0.1.0-dev.77249d540e40` to `0.1.0-dev.1d81c0a3607c`.** No call changes. (#13057)
- **People can walk in a crowd now where the cells of the grid are up to .8 m. With cells of 1 m wait for the Engine's next version** (rusty-engine #13033), and stay with
  `BodiesApart` until then: there one alone can still stop for good close to a wall although there is a way. This takes the place of the earlier warning against crowds. (#13057)

## What looks, behaves or costs differently

- **One alone in a crowd gets through a gap between two walls, and no longer stops for good on cells up to .8 m.** On ways to goals close to a wall that ordinary walking
  finishes, 5600 to 5800 for each size of cell, nobody stopped with cells of .5 m and .8 m. With 1 m it was 9 of 5800 where the grid lets a route pass aslant
  (`DiagonalNeighbors`) and 7 of 5815 where it doesn't. (rusty-engine #13033)
- **Where nobody can stand at the goal itself,** one in a crowd stands at the nearest place at once instead of going to and fro. The Engine's `State` is `Stands` there too, and
  `DistanceLeft` says how far it still is. (rusty-engine #13033)
