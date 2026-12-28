# From Asset Studio into a game: a person

Two people of the island's old village have a real body, Ada and Bram; the other ten are still boxes, and the developer menu can give everybody a body. They show how a game gets its people:
a body, its clothes and its motions are made in Asset Studio, from files that stay in the game's repository, and the game's code only says what
somebody does.

| File | What it is |
| --- | --- |
| `crossroads/Bodies/recipes/*.json` | One recipe for each body: its shape, clothes, hair and colours, as Studio's Parahuman editor saves them |
| `crossroads/Bodies/motions/*.motion.json` | One spec for each motion, made with the handles of Studio's Motion Studio |
| `crossroads/Bodies/make-people.mjs` | The one command that makes all models again |
| `crossroads/content/people/` | What it made, and [where it all comes from](../crossroads/content/people/LICENSES.md) |
| `crossroads/Bodies/moves.json` | The table: which bodies there are with their files, and which motion plays which move |
| `crossroads/Bodies/Bodies.cs` | Draws them |

## A new body

1. Make it in Studio's Parahuman editor and save its recipe as `recipes/<name>.json`. Set `frame.basis` to `gnm`, and `pose` to
   `{ "name": "bind", "rotations": {} }`.
2. Run the command. It takes about a minute for each body. With names behind it, it makes only those.

   ```bash
   STUDIO=/path/to/asset-studio node crossroads/Bodies/make-people.mjs
   ```

   It says how much shape each piece lost when it was thinned out. Look at anything that lost more than a centimetre.
   Bodies are thinned out to 36,000 triangles. With 18,000 the waistcoat got a hole, and skin came through the shirt.
3. Add it to `bodies` in `moves.json`, and its licences to `LICENSES.md`. This repository is public: what has no clear licence stays out.
   Clothes, shoes and hair that Studio makes in code are fine. Ready-made ones and Mixamo's motions are not.

## A new motion

1. Make it in Motion Studio and save its spec in `motions/`. The `name` in it is the clip's name.
2. Run the command. It solves every motion on every body's own bones, into one file for each body. With the motions of another body the
   feet sink into the ground or float, and the fingers are bent wrong. We tried that with two bodies 30 cm apart in height.
3. Give a move that clip in `moves.json`. Three things can stand beside it:
   - `goes`: it goes somewhere. The game measures how far the feet take each body, and plays it as fast as somebody really gets on.
   - `seat`: how high the seat is, in metres. The command lowers the hips onto it and bends the knees until the feet are on the floor.
   - `laid`: Motion Studio's handles can't lay a body down, so a motion for lying is made upright. The game turns it onto its back, with the
     middle of the body this many metres above the bed.
4. Run `BodiesTests`. They say which body has its feet off the ground.

## In the game's code

The game names a move, and never a clip, a bone or a file:

```csharp
bodies.Show(id, "man", Move.Sit, seat, yaw, clock.Played);
```

It says so anew for every picture, with the world's own time. So people stand still while the world waits, and a walk goes as far as somebody
really went, at any speed.
