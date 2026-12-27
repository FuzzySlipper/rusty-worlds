# Land

`RustyWorlds.Land` makes land from a seed: a coast, mountains worn down by rivers, lakes, rock, warmth and rain. It is a package of its own, and [the README](../README.md#make-land) says how a project gets it. It needs neither the Engine nor the rest of Worlds.

**The idea:** the land is made in steps, and each step is an ordinary method with plain numbers and arrays going in and coming out. A **recipe** is C# that calls them in order. There is nothing to register and nothing to inherit from. A game that wants one thing done differently writes its own recipe and does something else at that point.

The steps come from Rusty Wandering's generator, and make its small worlds again bit for bit. There is one exception: where a river runs into a lake or the sea, its banks end here, and its water comes down to the level it meets. There the banks go on through the water, and the river ends in a step. With `BanksRunOut = 0` and `LevelsOut = 0` in the `WaterSettings` it is so here as well.

## Three recipes to start from

- **`SmallWorld`** makes the whole land from the seed, for worlds of about 4 to 16 km. All its numbers are in `SmallWorldSettings`. If they are all you want to change, use it as it is:

  ```csharp
  SmallWorldSettings low = new() { Heights = new() { Peak = 150 } };
  LandFields fields = SmallWorld.Make(seed: 7, size: 8192, low);
  LandMap map = SmallWorld.Map(fields, seed: 7, low);
  ```

  Both need the same seed and settings.
- **[`CrescentIsland`](../tests/RustyWorlds.Land.Tests/CrescentIsland.cs)** draws its own coast and mountains, and puts one lake where it wants it. It is the one to copy for land with a shape of your own.
- **[`HighRange`](../tests/RustyWorlds.Land.Tests/HighRange.cs)** makes land of 100 to 550 km with a high range, wet country before it and desert behind it. It is the one to copy for [large land](#large-land).

## The steps, on the island

**1. A grid and a climate.** Everything is worked out on a square grid with the world's middle at 0, 0. X is metres east and Z metres south.

```csharp
LandGrid grid = LandGrid.For(size: 8192, spacing: 48);
Climate climate = new(seed, new() { WarmSide = 0.85, ColdSide = 0.5 });
```

**2. The drawing.** Two arrays with one value for each point: where there is land, from -1 in the deep sea to 1 inland, and how fast it rises. This is where a game's own idea of its world goes in. `SeededLand.Shape` makes both from the seed instead.

```csharp
land[i] = Math.Clamp(Math.Min(3300 - fromMiddle, fromBay - 1300) / 500, -1, 1);
uplift[i] = 0.4 + 1.2 * Math.Exp(-Math.Pow((fromBay - 2500) / 600, 2));
```

**3. Wear.** The land rises and rivers cut it, over and over, with the rain that such land would get. Hard rock stays behind as ridges.

```csharp
Relief relief = Relief.Start(grid, seed, new(land, uplift, SeaSides: [true, true, true, true]), Rock.Hardness(grid, seed, new()), new());
Erosion.Evolve(relief, h => climate.Rainfall(grid, h, relief.Sea), steps: 90, rainEvery: 30, new());
```

A large grid takes long. `SmallWorld` does most of the wearing on a coarse one and the rest after `Relief.Refine`.

**4. Metres.** Until here heights have no unit. Now nearly all land comes to lie below `HeightSettings.Peak`, the few summits above it are pressed together below `Ceiling`, and slopes that are too steep to hold slide down.

```csharp
double[] height = Heights.InMetres(relief, Metres);
Erosion.Slide(grid, height, relief.Sea, steepest: 0.84, passes: 40);
double[] rain = climate.Rainfall(grid, height, relief.Sea, metres: true);
```

**5. Lakes.** Rivers leave no hollows, so lakes are dug.

```csharp
LakeBeds lakes = new(relief, height, rain, Metres, seed);
lakes.SinkAt(LakeX, LakeZ, radius: 260, depth: 20);
lakes.DrownValleys(new() { Valleys = 3, ValleyCatchment = 0.7, Apart = 1200 });
```

**6. The end.** One step fills the hollows that hold no lake, leads the water off, and works out how warm and damp it is.

```csharp
LandFields fields = LandFields.Finish(relief, height, rain, climate, Metres, Water);
LandMap map = new(fields, seed, Metres, Water, new());
```

## Deciding one thing within a step

Some of the steps take one more thing from a recipe. Leave it out, and the step does it as above.

| What | How |
| --- | --- |
| A coast with bays that the coarse grid can't show | Draw it again on the fine one: `Relief.Refine(…, sea)` |
| Country that is drier or wetter than the wind makes it | A share for each point: `climate.Rainfall(…, share)` |
| Weather that depends on real heights | `ClimateSettings.Real`. Otherwise a land's highest hill has mountain weather, and there is always a driest tenth |
| Rivers that cut harder where snow melts | Multiply the rain that `Erosion.Evolve` asks for by more where `climate.SnowShare` is high |
| Great valleys through hard ranges | `ErosionSettings.RiversSoften` |
| Land that rises from the shore it has | Raise it with `grid.DistanceFrom(sea)` |
| Heights measured by the recipe, for example so that a range gets the height it was drawn with | `Heights.InMetres(…, scale)` |
| Country without salt lakes | Say for each basin whether it may lie there: `lakes.SinkBasins(…, (middle, nodes) => !nodes.Any(n => wet[n]))` |

They were made for land of some hundred kilometres, and work on any.

## Large land

A map of 500 km can only have a point for each kilometre. That is enough for its ranges, its weather and its great rivers, but nobody can walk on it. The ground between is made where somebody goes, from three parts:

| Part | What it is | When it is made |
| --- | --- | --- |
| `LandMap` | The map, by the same steps as above with longer lengths | Once. Its `LandFields` are what a game saves |
| `RiverNetwork` | Every river and brook of the whole land, with a point for each 250 m | Once each time a world is loaded, from the map |
| `LandPieces` | Ground with a point for each 32 m, in pieces 16 km wide | When somebody comes near |

```csharp
FineLandSettings fine = new() { NetworkErosion = new() { RiversSoften = 0.5 } };
(RiverNetwork rivers, _) = RiverNetwork.Make(map, fine);
LandPieces land = new(rivers);

await land.Prepare(x - 2000, z - 2000, x + 2000, z + 2000);
Ground here = land.At(x, z);
```

**Why the rivers come first.** A piece can't know how much water comes to it from outside. So the rivers are traced once for the whole land, and each piece shapes its valleys down to them. A river therefore goes on at the same height where the next piece begins, and has the same number there (`Ground.Reach`).

**No seams.** Neighbours overlap and blend over a kilometre. A piece is the same whenever and in whatever order it is made, so a game never saves one.

**Waiting.** `At` makes a piece that isn't there, and the thread that asked waits for it. `Prepare` makes pieces on other threads ahead of a walker, and `Ready` says whether they are there. The 16 asked for last are kept, or as many as `Keep` says.

**What a recipe can decide here:**

| What | How |
| --- | --- |
| How high the hills are between the map's points, how deep rivers cut and how wide their valleys open | `FineLandSettings` and its `Valleys` |
| Rivers that cut harder where snow melts | `RiverNetwork.Make(…, cutting)` |
| Country where rivers stay shallow, such as a marsh | `RiverNetwork.Make(…, depth)` |
| A canal, or a great river's bed laid by hand | Change the heights before the water looks for its way: `RiverNetwork.Make(…, before)` |
| A canyon | `rivers.Lowered(metres)` lowers a river and all below it. With `new LandPieces(…, gorge, stays)` it opens no valley and its rims stand |
| Streams that dry up or sink into the ground | `rivers.Dried(nodes)` leaves their beds without water |
| Ground of the game's own, cut in before the rivers | Change what `land.WithoutRivers(x, z)` says, then `map.Cut(…, river)` with the river from `land.RiverAt(x, z)` |

The lakes are the map's. Hollows between its points are filled up, so no small lakes appear in the pieces.

**What it costs** for `HighRange` at 512 km, on a hosted Linux machine with four processors (Windows took a fifth less):

| | Points | Time | Memory it keeps |
| --- | --- | --- | --- |
| The map | 263,000 | 6 s | 15 MB |
| Its rivers | 4.2 million | 20 s | 157 MB |
| One piece | 371,000 | 2.3 s | 20 MB |

The whole process never took more than 1.2 GB. The rivers need most of that while they are traced, and give it back.

`LAND_WORLDS=all dotnet test tests/RustyWorlds.Land.Tests --filter Costs --logger "console;verbosity=detailed"` measures it again.

## Rivers to travel on, and trails

Both read the rivers of a large land (`RiverNetwork`), so they work wherever those are.

```csharp
(RiverNetwork rivers, Flow flow) = RiverNetwork.Make(map, fine);
Waterways water = new(rivers, flow, new());

TrailSettings rules = new();
TrailRouter router = new(TrailGround.Of(water, rules, bridges: [(portX, portZ)]), rules);
router.LinkAll([new("Port", portX, portZ), new("Mill", millX, millZ), new("Mine", mineX, mineZ)]);
TrailPaths paths = new(router.Network, seed, new());
```

**`Waterways` says what each stretch of river is to people.** It says whether a canoe, a laden boat or a ship gets along it (`Reach.Class`), how fast it runs, how high its banks are, whether it can be waded, and where it meets others or runs through a lake. `BoatFromSea` says whether a boat can come up from the sea, and `BoatHeads` where it has to stop. `OnFloodPlain` says which land a high river covers. All of the numbers for this are in `WaterwaySettings`.

**`TrailRouter` lays trails that people on foot would tread.** They go round steep slopes, cross rivers where that is easy, and never go through the sea, a lake or a river too large to wade. Only near the places given as `bridges` do they cross such a river. A trodden trail is easier to follow, so later routes join earlier ones. The order in which places are linked therefore matters.

**`TrailPaths` says what somebody on foot sees**: a path a few metres wide that winds a little (`IsTrodden(x, z)`), wider where more routes use it. `Along(route.Nodes)` gives the way along a route, for somebody to follow.

**What a recipe can decide here:**

| What | How |
| --- | --- |
| How much a slope, a stream, a ford or a bridge puts people off | `TrailSettings`, all in metres of detour |
| Country nobody goes through | `TrailGround.Of(…, closed)` |
| Country that is hard to get through, such as a canyon | `TrailGround.Of(…, harder)`, in metres of detour |
| Which places are joined | `LinkAll` joins them all by short links, and each one to its nearest. `Link` joins two. `LinkToNearest` leads from one to the nearest trail |
| A road that the game draws itself | `router.Network.Add(route)`, before or after the others |
| How damp each country is, for how much its rivers rise | `new Waterways(…, moisture)` |

Where there is no way, `Link` gives `null` and `LinkToNearest` gives `false`, and no trail is laid. The place stays in `router.Network.Places` until `Forget`, so it can be linked to another one. `router.Reachable()` says for every point whether the trails can get there.

**How far it is worked out.** Trails go from one point of the river network to the next, 250 m apart, and their slope is measured between those points. A steep bank in between is not seen.

## Where people live

`PlaceFinder` chooses where a game's places stand. The game says what kinds there are and what each of them wants, and it makes its own object of every place that is found. It works on any grid. The other two parts of this section read the rivers of a large land.

```csharp
LivingLand land = new(water, new());
Pockets pockets = new(seed);
PlaceFinder<Town> finder = new(water.Grid, seed, town => (town.X, town.Z));

finder.Choose(new()
{
    Most = 12,
    Good = node => land.At(node) * pockets.At(water.Grid.X(node) / 40_000, water.Grid.Z(node) / 40_000),
    LeastGood = 0.3,
    Apart = other => 20_000,
}, water.Confluences.Select(meet => new PlaceCandidate(meet.Node, Weight: 1, Within: 8)), found => new Town(NextName(), found.X, found.Z));
```

**A candidate is somewhere to look,** such as a ford, a crossroads or a point on a ring about a town. The place stands on the nearest node that will do, no further away than `Within`. The best are taken first: how good the land is, times the candidate's `Weight`. One that has come too close to another by then is left out, so there can be fewer places than `Most`. Where several candidates lead to the same node, the strongest counts, or the first with `FirstCounts`, for a game that lists them in its own order of preference.

**Choose the largest kind first.** Each kind keeps its distance from all that are there (`Apart`), and a small one can ask for a large one near it (`Near`, `NearLeast`, `NearMost`). Places that the game sets itself go into `finder.Places` before that.

**`LivingLand` says how good land is to live on,** from 0 to 1: dry, level, not too high, neither parched nor frozen, and better near a river that a canoe can use. A kind that wants something else, such as a mine, gives another `Good`. `Shelter` says how well a harbour is protected from the open sea, and `FlatShare` how much level ground is about it.

**`Pockets` makes settled country lie together,** with emptier country between.

| Where to look | How |
| --- | --- |
| Where rivers meet, or a stream joins one | `water.Confluences`, `water.StreamJoins` |
| Where a river can be waded | `water.Fords(reach, every)` |
| At a mouth, or below a lake | `reach.Shore`, `water.Below(lake)` |
| Where boats have to stop | `water.BoatHeads`, `water.CanoeHeads` |
| Beside a trail, or where trails meet | `router.Network.Nodes`, `router.Network.Crossroads()` |
| About a place | `finder.Rings(…)` |

Trails and places can take turns: first the towns, then the trails between them, then inns along those, and at last farms with a path to the nearest trail. `HighRange.Settle` in the tests does that for a land of harbours and mines.

## Asking about a place

`map.At(x, z)` says how high the ground is, how warm, how damp and how rocky, and which river or lake is there. `Biomes.Of` turns that into a kind of country, and `Rock.Kind` names the rock. Several threads may ask at once.

A game may have a value of its own for each point of the grid, such as dampness round a town or ground nobody may build on. `map.Between(yours, x, z)` gives it for any place, as smooth as the land itself.

A picture of the whole map needs only the grid's points. `map.AtNode(i)` gives the land at one of them as it is, and costs much less than `At`.

## Ground to walk on

The large map has a point for every 30 to 50 m. `WalkedGround` makes from it the ground that one stands on: small bumps, places that lie level, and roads that are cut and filled into the slope and cross rivers. It answers for any point, and for a whole patch of points at once.

This is a road from a town to a mill, from the map to the ground that is drawn:

```csharp
// 1. The ground, with bumps of two sizes. The second keeps off bare rock.
WalkedGround ground = new(map, seed, new()
{
    Layers = [new(28, 1.1), new(9, 0.3) { Weight = at => at.Ground.Uneven * (1 - at.Ground.Rock) }],
});

// 2. Two level places, each as high as the ground there is on average.
LevelPlace town = LevelPlace.Round("town", townX, townZ, radius: 28, height: 0, skirt: 16);
LevelPlace mill = LevelPlace.Rectangle("mill", millX, millZ, length: 24, width: 14, turn: 0.6, height: 0, skirt: 8);
town = town with { Height = ground.NaturalHeight(town) };
mill = mill with { Height = ground.NaturalHeight(mill) };
ground.Add(town);
ground.Add(mill);

// 3. A road between them, along a line that the game has.
(double X, double Z)[] line = LevelPlace.Join(town, paths.Along(route.Nodes), mill);
LevelRoad road = ground.Plan("mill road", line, new() { Steepest = 0.09, HalfWidth = 2.5 });
ground.Add(road);

// 4. What the game builds where the road meets water.
foreach (RoadCrossing crossing in road.Crossings)
    if (!crossing.Ford) BuildBridge(crossing.From, crossing.To);

// 5. A chunk of ground, 34 points a side and 12.5 cm apart.
WalkedSpot[] spots = new WalkedSpot[34 * 34];
ground.Fill(new GroundPatch(west, north, 0.125, 34, 34), spots);
```

**One set of rules.** `At(x, z)` and `Fill` go through the same sums. A point has the same numbers to the last digit whoever asks and however far apart the patch's points are, so what is drawn, what is solid and what a walker is told never differ, and patches side by side meet without a seam. Several threads may ask at once.

**What it says about a point** (`WalkedSpot`):

| | |
| --- | --- |
| `Height` | The ground, under water too. Under a bridge it is the river's bed |
| `Water`, `WaterSurface` | Whether a river, a lake or the sea covers it, and how high that stands |
| `Slope`, `SlopeX`, `SlopeZ` | Rise over run, and how much of it is to the east and to the south |
| `Place`, `PlaceShare` | The level place it belongs to. 1 is on the place itself, and less is on its skirt |
| `Road`, `RoadShare` | The same for a road. A road is named in a place and on a crossing too, where it doesn't shape the ground |
| `Crossing` | The crossing that the road has there |
| `Land` | What the map has there: warmth, damp, rock, the river and its current |

`At` works out ten heights, nine of them for the slope, and takes 2 to 5 µs. `At(x, z, slope: false)` leaves the slope out and takes a tenth of that. `HeightAt` gives the height alone, in about 0.2 µs. `Natural` and `NaturalHeight` give the ground without places and roads. A place's height has to be worked out from those, or it would go by itself.

**Bumps** are layers of noise, each with a length and a height. Without a `Weight` there is as much of a layer as the map calls the ground uneven. They fade towards the sea and beside rivers. A layer can have another `Shape` than noise, and one with `ReadsSlope` is told how steep the map's land is there and which way it rises.

**Level places** are round, or rectangles turned any way. On the place the ground is exactly as high as it says. Beyond it the skirt leads back to the land.
- Where the skirts of two places meet, the ground leads from one to the other.
- Where two places lie on each other, the one added later holds.
- Places can touch, such as a town's blocks on a slope. Each is level at its own height right up to the edge between them, whichever was added first. The skirts are only around all of them. The edge itself belongs to the higher one.

**A road's height** comes from `Plan`, which changes nothing yet. The road follows the land as it is on average over `Evens` metres. Where that is too steep, it is cut as much as it is filled, and no other line of that steepness stays closer to it. At a level place, and at a road that is there already, it has their height. `Steepest`, `MostFilled` and `MostCut` say how it turned out. Add the places first and then the roads, the main ones before the others.

`road.Line` is the line you gave with heights, and with more points between. The same points make the `Road` that journeys go along:

```csharp
new Road("mill road", "island", road.Line.Select(p => new Vector3((float)p.X, (float)p.Height, (float)p.Z)));
```

**A crossing** is there wherever the line meets a river, a lake or the sea. The road stops on one bank and goes on from the other, and the water keeps its bed. `From` and `To` are the two banks, each with its height and how far along the road it is. They tell a bridge builder where the deck goes, and a wagon where to stop if the bridge is down. The game builds the bridge itself. Water no deeper than `FordTo` is a ford, and there the line goes down to the bed. It counts what water runs there: a river that is low has its shallow bed forded, and a dry bed is a ford with a `Deepest` of 0. A road along a low shore has no crossing.

**What gives way:**
- A deck is as far above the water as `RoadRules.Clearance` says, or as high as the road can climb by then. `RoadCrossing.Clearance` says what it came to. If that is too little for boats, choose another way or a steeper road.
- A road is steeper than its rules only where two places leave it no other way, or where a deck would otherwise lie in the water. It is then evenly so on that stretch.
- Skirts and roads leave ground under water alone. Only a level place fills a river, if you put it in one.

**Changing it while the game runs.** `Add` and `Remove` return the rectangle of land that isn't as it was, to be drawn again. A question that is being answered meanwhile gets the ground from before or from after, and never half of each. A road stays as it was planned when a place on it is taken away.

**What a patch costs.** It needs no new memory. These are for the chunk above, 34 by 34 points 12.5 cm apart, in microseconds, the quickest of many on one thread of a busy machine:

| | Open country | At a river, a road or a town |
| --- | --- | --- |
| On a `LandMap` | 150 to 200 | 240 to 510 |
| On `LandPieces` | 240 | 400 to 470 |

Eight threads at once hardly slow each other down. Slopes are measured over `SlopeOver` metres, on a grid of their own. A fine patch has few of those points. One whose points are further apart than that takes up to ten times as long for its slopes. For distant ground ask for the heights alone, or for everything but the slopes with `Fill(patch, spots, slopes: false)`.

**A game that changes the land first,** say for a deeper sea, gives its own `ILand`: the land without rivers, the river at a point, and how that cuts in. `LandMap` and `LandPieces` are the two that are there.

**Crossroads' island stands on it.** A trail leads from where you begin over a bridge to a shelter. The developer menu takes the trail away and brings it back, so you can see the same ground with it and without.
- [`IslandLand`](../crossroads/Island/IslandLand.cs) has the ground, with a deeper sea as an `ILand` of its own. What is drawn, what is solid, where plants grow and how somebody walks all come from it.
- [`IslandTrail`](../crossroads/Island/IslandTrail.cs) looks for a site behind a river, lays the trail and builds the bridge. A trail it doesn't like, with too long a bridge or too deep a cutting, it takes back and tries the next site.

## Giving it to the Engine's sea

The Engine can draw a sea with waves that break on the shore (`engine.Ocean`, explained in its `docs/ocean.md`). It has to know the land for that. A game gives it two numbers for each place of a grid, once, after the land is made:

```csharp
for (int at = 0; at < bed.Length; at++)
{
    (double x, double z) = Place(at);
    bed[at] = (float)(HeightOfTheGround(x, z) - map.Heights.WaterLevel);
    share[at] = OfTheSea(x, z);
}
engine.Ocean.SetCoast(new(ocean, corner, Spacing: 8, side, side, bed, default, share));
```

- **`bed`** is the ground as the game draws it, measured from the sea's level. The sea of a small world is only a few metres deep. If yours is to be deeper, lower the ground only where nobody can stand, or the shores move.
- **`share`** says how much of the water is the sea's, from 0 to 1. It is 1 out at sea and a few places up the beach, and 0 in lakes, in rivers and in low ground that the sea doesn't get to. To find it, start at the map's border and go on over all ground that lies below the sea.
- **At a river's mouth** a grid of 8 m is too coarse for the river's bed and banks. The sea would take a bank for dry land from shore to shore. So give `bed` the ground without its rivers there (`map.WithoutRivers`), and let `share` go from 0 to 1 in two ways, whichever is more: from the edge of the river's bed to 8 m beside it, as far up as the river stands at the sea's level (`map.RiverAt` says both), and where the beach goes under the sea, down to .3 m. If the river keeps more than that, its clear water shows from the air as a patch of sand without foam. `LevelsOut` brings the river down to the sea's level by there, so that no edge is seen.
- **The other water** stays with the ground, in the water channel of the Engine's heightfield. Leave that empty where `share` is 1.
- **Whoever swims** goes by `engine.Ocean.Sample`, which has the waves that are drawn. Whether somebody wades or swims, and where creatures can't go, is better decided by the level without waves. Otherwise each wave changes the answer.
- **A weak graphics card** needs a way to do without. Some can't draw the sea at all: the Engine's settings readout then gives a reason in `OceanRefusal`, and the game can put plain water there. Where the game makes no sea and fills the water channel everywhere, the sea is drawn like a lake. On the graphics part of a laptop's processor (Radeon 8060S, 1920 by 937) the waves took .2 to 1.4 ms of a frame, most where the beach fills the view.

Crossroads' island does all of this: [`IslandCoast`](../crossroads/Island/IslandCoast.cs) makes both numbers, [`IslandSea`](../crossroads/Island/IslandSea.cs) has the sea, and its option "Waves on the sea" turns it off.

## A lake that isn't there

Digging a bed doesn't promise a lake. `lakes.Check(fields, Water)` goes through every bed and gives the lake in it, or says why there is none. `SmallWorld.Make` hands the same to its `tell`.

| It says | What to do |
| --- | --- |
| The hollow is not deep enough | Dig deeper, or lower `WaterSettings.LeastLakeDepth` |
| It can't be dug deeper | The sea's level is just below. Choose a place where the whole rim stands higher |
| A later lake cuts into it, or covers the last of it | It would have filled without that one. Raise `LakeSettings.Apart`, or move one |
| The bed lies below the sea's level | It counts as sea. Only happens when you pass `lowest` yourself |
| It dries up | Too little water runs in. Choose a place where more rain or more land drains through |
| Nothing was dug | The sea is there, the border is too near, the radius is smaller than the grid can show, or the valley is too steep for `ValleyRise` |

On a slope a dug basin gets a steep edge uphill, because all of it lies below the lowest point of its rim.

## What stays with a game

- **The drawing,** and every rule about it: which countries touch, where the passes are, what may not be under water.
- **What people did to the land:** which kinds of places there are, their names, how they are built, their fields and their ruins. Where they stand and how trails run between them can be worked out here.
- **Drawing it and walking on it.** `LandMap` gives numbers. Turning them into ground, water and grass is the game's, with the Engine. The scene `island` in Crossroads shows one way to do it: its own recipe, ground and water to walk on, and long walks over land wider than one grid. Far off its ground is drawn in cells wider than any river, and there one picture over the whole island shows where they run ([`IslandRivers`](../crossroads/Island/IslandRivers.cs)).
- **How rough the ground is.** `Ground.Uneven` says where it may have bumps. How long and how high they are is for the game to say, in the layers of its `WalkedGround`.
- **Saving.** Worlds writes no files. `LandFields` holds what to save.

## The same seed, the same world

**On one version,** the same recipe, seed and numbers always make the same world. 31 recorded worlds are compared bit for bit, nine of them in every check.

**On another version,** a changed step changes every world made with it. The release that brings the change says so under "What looks, behaves or costs differently", in a point that begins "The same seed makes another world", and names the steps.

**On another machine,** it is nearly always the same, and nobody promises it. The 31 worlds were tried on Linux, Windows and macOS, on x64 and on ARM:

| Machines | What came out |
| --- | --- |
| Linux x64 and ARM, Windows ARM, macOS ARM | Everything the same, bit for bit |
| Windows x64 | The saved land and its lakes the same, bit for bit. One river point in a thousand is off, by less than a billionth of a millimetre |
| macOS on Intel | As on Windows x64, and in two worlds a saved dampness is off in its last digit as well: by 0.0000000000001 in the one measured |

On the last two, the steps before metres already differ in their last digits, and saving in single precision hides nearly all of it. It can't always: where two ways down are equally steep, a last digit could send a river the other way. None of the worlds tried did that.

So a game whose players share a world, or that keeps one for years, saves `LandFields` or sends them along, and not only the seed. Rivers and lakes are worked out from the fields each time a `LandMap` is made, and so are the network and the pieces of large land, which nobody has compared between machines yet. A change to those steps therefore still reaches a saved world, and on another machine a river may be off by the hair above. Don't compare two machines' rivers for being exactly equal.

## What it can't do yet

- **Small lakes in large land.** Only lakes that the map's points can show are there, so none is less than some kilometres long.
- **Deltas and fans.** Rivers only cut. What they carry off is gone.
- **Rivers that split.** Each point drains to one neighbour, so there are no islands in a river and no two mouths.
- **Lakes with a continent's numbers in a small world.** Such lakes lie 15 to 30 km from the sea. The numbers in `LakeSettings` were made for 4 to 16 km here.

## Changing a step

- `dotnet test tests/RustyWorlds.Land.Tests` compares nine recorded worlds. All 31 take a minute or two: `LAND_WORLDS=all dotnet test tests/RustyWorlds.Land.Tests`.
- **A cleaner step has to give the same bits.** The order in which numbers are added and multiplied is part of that. When a world differs, the test names the first steps that do.
- **A change that is meant to make other land** records the worlds anew, and its note in `next-release/` begins as said above.
- **What is only different by choice belongs in the settings,** with today's value as the default.
