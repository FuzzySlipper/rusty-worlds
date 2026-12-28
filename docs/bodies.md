# From Asset Studio into a game: a person

Everybody in Crossroads has a real body, but for the fighters in the ring: on the island, in the village with the raiders, in the street at night,
along the wagon's road and the causeway, and in the parish. The street by day is drawn in small cubes, with figures of small cubes in it. When it is
drawn in boxes, its people have their bodies too. They show how a game gets its people: a body, its clothes and its motions are made in Asset Studio,
from files that stay in the game's repository, and the game's code only says who somebody is and what they do. There are nine bodies for all of them,
handed out so that those who stand near each other differ. The animals are still boxes, and so are the fighters in the ring.

| File | What it is |
| --- | --- |
| `crossroads/Bodies/recipes/*.json` | One recipe for each body: its shape, clothes, hair and colours, as Studio's Parahuman editor saves them |
| `crossroads/Bodies/motions/*.motion.json` | One spec for each motion, made with the handles of Studio's Motion Studio |
| `crossroads/Bodies/make-people.mjs` | The one command that makes all models again |
| `crossroads/content/people/` | What it made, and [where it all comes from](../crossroads/content/people/LICENSES.md) |
| `crossroads/Bodies/moves.json` | The table: which bodies there are with their files, which motion plays which move, and who has which body |
| `crossroads/Bodies/Bodies.cs` | Draws them |

## A new body

1. Make it in Studio's Parahuman editor and save its recipe as `recipes/<name>.json`. Set `frame.basis` to `gnm`, and `pose` to
   `{ "name": "bind", "rotations": {} }`.
2. Add it to `bodies` in `moves.json` with its three files: the `model`, a plainer one for `far` away, and its `motions`.
3. Run the command. It makes three at a time, and all nine take about two minutes. With names behind it, it makes only those.

   ```bash
   STUDIO=/path/to/asset-studio node crossroads/Bodies/make-people.mjs
   ```

   It says how much shape each piece lost when it was thinned out. Look at anything that lost more than a centimetre.
   Bodies are thinned out to 36,000 triangles. With 18,000 the waistcoat got a hole, and skin came through the shirt. The far one has 6,000.
   With 2,500 pieces of clothing lost up to 20 cm.
4. Say in `people` who has it: by their whole name, or by its first part for "Tam Birch" and "raider-3". Whoever isn't there has no body, and
   the scene draws them in its own way.
5. Add its licences to `LICENSES.md`. This repository is public: what has no clear licence stays out. Clothes, shoes and hair that Studio
   makes in code are fine. Ready-made ones and Mixamo's motions are not.

The cheapest way to another person is other clothes, hair and colours on a frame there is already: the same height, build and face shape. Those
bodies have their joints in the same places, so one file of motions does for all of them. The nine stand on four frames. The command stops when
a body names the motions of another frame.

## A new motion

1. Make it in Motion Studio and save its spec in `motions/`. The `name` in it is the clip's name.
2. Run the command. It solves every motion on every frame's own bones, into one file for each. With the motions of another frame the
   feet sink into the ground or float, and the fingers are bent wrong. We tried that with two bodies 30 cm apart in height.
3. Give a move that clip in `moves.json`. Three things can stand beside it:
   - `goes`: it goes somewhere. The game measures how far the feet take each body, and plays it as fast as somebody really gets on.
   - `seat`: how high the seat is, in metres. The command lowers the hips onto it and bends the knees until the feet are on the floor.
   - `laid`: Motion Studio's handles can't lay a body down, so a motion for lying is made upright. The game turns it onto its back, with the
     middle of the body this many metres above the bed.
4. Run `BodiesTests`. They say which body has its feet off the ground.

## In the game's code

The game names somebody and a move, and never a body, a clip, a bone or a file:

```csharp
bodies.Show(id, "Ada", Move.Sit, seat, yaw, clock.Played);
```

It says so anew for every picture, with the world's own time. So people stand still while the world waits, and a walk goes as far as somebody
really went, at any speed.

It can say which way they look too. The head turns that far over whatever they do, and past what a neck can do all of them turns.

Whoever is more than 18 m from `SeenFrom` has the plainer body, and gets the other one back at 16 m. The Engine has no such levels for bodies
that move, so `Bodies` changes the model itself.

## What is missing

- Helping somebody up, striking and running have no motion. A run is a fast walk, and a raider's blow shows only the blade. The gunner on the
  causeway lifts his rammer, but it doesn't come down.
- Whoever sleeps has their eyes open and their shoes on.
- Lying down and getting up happen at once.
