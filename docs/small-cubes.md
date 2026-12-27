# Small cubes

Patch asked for this on 2026-12-26: the simple things in Crossroads drawn as models of small cubes instead of plain boxes. It is a new look, and also a comparison. A game with many small cubes had moments where it stuck, and here you can see the same place with them and without.

So far it is for the street, by day. The ground stays as it was.

**Only the drawing changes.** The boxes still decide what you walk into, hit and use. A model has nothing to say there, however it looks.

## Comparing

Start the street, open the [developer menu](developer-tools.md#the-menu) with the key left of the 1, and take the page "Small cubes". What you choose there is drawn at once, where you stand, and nothing begins again.

| On the page | What it draws |
| --- | --- |
| Boxes | The plain boxes, as before |
| Small cubes, as shared meshes | Every model is one mesh, drawn as often as it stands there. This is how it starts |
| Small cubes, as a voxel scene | Walls, houses and whatever else never moves lie together in one scene of voxels. Doors, people and small things are meshes |
| Small cubes, as cube objects | Every part of every model is an object of the Engine's own kind for cubes. It is only drawn, so it is in nobody's way |
| The sun throws shadows | On or off, for the boxes too. They are on at the start |

The choice stays when you start the street again, load a game or go to another scene. It is in no save.

A tool chooses with `cubes.draw boxes`, `meshes`, `voxels` or `objects`, and with `cubes.shadows true` or `false`.

**What it costs** is best read from the Engine: `engine.renderer`, typed on the menu's Console, or sent by a tool. It has the last 120 frames with what each part of them took, and what the graphics card spent on each step. Compare only what was measured on one machine, in the same window and the same view. Start the game twice first, because the first start after an update still has things to prepare. And go through all the ways once before you compare them, because the first use of a way in each run costs more. On the Windows test machine, cube objects held up one frame for 0.18 seconds when they were first chosen after another way. The page [Slow moments](developer-tools.md#slow-moments) shows what the game itself took.

On 2026-12-26 it cost this, in milliseconds. It was measured on the shared Windows test machine (RTX 3080, Vulkan), in a window of 2560 × 1369 pixels at 60 frames per second, with the sun's shadows, standing where the street begins:

| Drawn as | Drawing on the processor, usual | Longest | On the graphics card, usual | At most | Longest from one frame to the next |
| --- | --- | --- | --- | --- | --- |
| Boxes | 0.9 | 3.6 | 2.4 | 5.1 | 19 |
| Shared meshes | 1.1 | 3.8 | 4.9 | 10.1 | 20 |
| A voxel scene | 1.2 | 4.0 | 3.7 | 8.0 | 20 |
| Cube objects | 1.3 | 4.2 | 4.7 | 9.4 | 20 |

A frame comes every 17 milliseconds there, so none was left out. Walking through the street looked the same. The graphics card ran far below its full speed, because it had so little to do, so its times are only roughly comparable.

## Changing a model

The models are made in the Voxel Lab of Asset Studio, which has them under "Voxel Lab" in this project.

1. Choose a model at the left. Add, carve or paint cubes on its layers or in the picture at the right.
2. Save.
3. If Crossroads runs from this checkout with `rusty dev`, it builds again and starts anew by itself. Otherwise you see it the next time you start it.

If a model can't be used, the build stops and says why.

- `crossroads/models/street.json` has the models, and `crossroads/models/surfaces.json` what they are made of: colours, how rough they are, their patches and the small cuts in stone and wood.
- A cube is 6.25 cm wide in a wall or a house, and half or a quarter of that in doors, people and small things.
- A model faces north, which is up when you see it from above in the Lab. The middle of its foot stands where the middle of its box's foot is.
- Keep it about as big as its box. You can walk through whatever sticks out, and where it is smaller you walk into nothing you can see.
- Some models have parts that move: `lid` for the chest and the barrel, and `head`, `left_leg`, `right_leg`, `left_arm` and `right_arm` for people and the fox. Each turns about its hinge. If such a part is missing or has another name, the rest is drawn and nothing moves there.

## Adding one

Make the model in the Lab, in the same file. What stands there for good goes into the list `InCubes` in `crossroads/Street/StreetMap.cs`, with its place and how often it is turned by a quarter. Its box says `HasModel`, so that it isn't drawn as well. What moves, or comes and goes, goes into `AlsoInCubes`, and the street shows it where it would draw the box.
