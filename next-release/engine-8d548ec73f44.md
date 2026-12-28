## What a game has to change

- **The Engine moves from `0.1.0-dev.a33f93140352` to `0.1.0-dev.8d548ec73f44`.** No call changes. (rusty-engine #13101)

## What looks, behaves or costs differently

- **Long walls of small cubes have no gaps any more.** A mesh from `CreateCubeMesh` that was more than 124 cubes wide along x could lack whole strips of its faces, so that you saw through the wall. With relief it could happen at
  some widths from 93 cubes. Such a mesh has more triangles now, because the missing ones are there. (rusty-engine #13101)
