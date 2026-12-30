# From Asset Studio into a game: a person

Everybody in Crossroads has a real body: on the island, in the village with the raiders, in the street at night, along the wagon's road and the
causeway, in the parish, and in the ring. The street by day is drawn in small cubes, with figures of small cubes in it. When it is
drawn in boxes, its people have their bodies too. They show how a game gets its people: a body, its clothes and its motions are made in Asset Studio,
from files that stay in the game's repository, and the game's code only says who somebody is and what they do. There are nine bodies for all of them,
handed out so that those who stand near each other differ. The animals are still boxes, and so is the rat in the ring.

| File | What it is |
| --- | --- |
| `crossroads/Bodies/recipes/*.json` | One recipe for each body: its shape, clothes, hair and colours, as Studio's Parahuman editor saves them |
| `crossroads/Bodies/motions/*.motion.json` | One spec for each motion, made with the handles of Studio's Motion Studio |
| `crossroads/Bodies/motions/fights/*.motion.json` | The same for the ring: guard, blows, spells, flinching, staggering and falling |
| `crossroads/Bodies/make-people.mjs` | The one command that makes all models again |
| `crossroads/content/people/` | What it made, and [where it all comes from](../crossroads/content/people/LICENSES.md) |
| `crossroads/Bodies/moves.json` | The table: which bodies there are with their files, which motion plays which move, and who has which body |
| `crossroads/Bodies/Bodies.cs` | Draws them |
| `crossroads/Bodies/Fighting.cs` | What a fight says about a body: the move, and where the hands are |
| `crossroads/Ring/FightingBody.cs` | Says that for an enemy in the ring |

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
   Near by, the top and the trousers or skirt are kept whole under what covers them, because an arm that goes up shows what was hidden under it. Look at
   a new body in its widest moves, with an arm up and in a deep step. If the legs come through a tunic there, give its hem some `outfit.hemFlare`.
4. Say in `people` who has it: by their whole name, or by its first part for "Tam Birch" and "raider-3". Whoever isn't there has no body, and
   the scene draws them in its own way.
5. Add its licences to `LICENSES.md`. This repository is public: what has no clear licence stays out. Clothes, shoes and hair that Studio
   makes in code are fine. Ready-made ones and Mixamo's motions are not.

The cheapest way to another person is other clothes, hair and colours on a frame there is already: the same height, build and face shape. Those
bodies have their joints in the same places, so one file of motions does for all of them. The nine stand on four frames. The command stops when
a body names the motions of another frame.

## A new motion

1. Make it in Motion Studio and save its spec in `motions/`. The `name` in it is the clip's name.
2. Run the command. With `--motions` it leaves the bodies alone and takes two seconds for a frame. It solves every motion on every frame's own bones, into one file for each. With the motions of another frame the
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

## Somebody who fights

In the ring the weapon itself meets you, so it is drawn exactly where the fight has it. The body follows the fight and is never asked anything:

```csharp
bodies.Show(id, "enemy-sword", new Fighting(Move.Above, into) { Right = sword, Left = nothing }, feet, yaw, now);
```

- The fight says how far along the move is. A blow's motion has one second for drawing back, one for the strike and one for the recovery, and each
  is played as fast as that part of the fight goes. So the times stay the fight's, whatever a slider does.
- Legs, hips, back and head come from the motion. The hands are put where the fight has them, and the elbows follow.
- `Grip` says where a hand is and which way the weapon goes on from it. Where the arm is too short, `TooFar` says what gives way: the whole body
  comes after the hand, the hand lets go, or the arm is only stretched out that way. Make the motion lean and turn far enough and none of them is
  seen much.
- An elbow hangs, unless `ElbowUp` says that it is out to the side, as when a bow is drawn.
- A spell is `Bolt`, short and with one hand, or `Fireball`, long and with both hands over the head. It has the same three parts, and leaves the hand at
  the end of the first. The hands come from the motion, so leave `Right` and `Left` empty. A clock with nothing between letting go and recovering
  leaves the second part out. `HoldsSpell` is for one that is ready and waits. A broken one is a stagger or a fall like any other.
- Only while he staggers or lies on the floor is it the other way round, and his weapon goes along with his arm. Nothing counts then.
- `FightingBodyTests` fight against all six kinds. A fist may be a centimetre from where the fight has it, and the fight has to go the same to the
  last digit with and without a body.
- On the ring's page "They are drawn as" changes between people and the boxes they once were.

The motions for the ring are in a file of their own, `fights` in the table. A body that has one brings it along into every scene: the Engine has each
model only once, and one that is on show already takes no more motions. So the ring couldn't be opened from a village that hadn't loaded them.

Four of them are for whoever loses heart: `shies`, `run`, `runsLooking` and `kneel`. Both runs go as fast as he really gets on and step for step alike, so he can look back in the middle of
one. Kneeling has three parts of a second each, for letting go and going down, for kneeling, and for getting up. In these his arms are the motion's own, and his weapon goes along with his hand.

## Near and far

Whoever is more than 18 m from `SeenFrom` has the plainer body, and gets the other one back at 16 m. The Engine has no such levels for bodies
that move, so `Bodies` changes the model itself.

## What is missing

- Helping somebody up, striking, running and kneeling have no motion outside the ring. A run there is a fast walk, and a raider's blow shows only the blade. The gunner on the
  causeway lifts his rammer, but it doesn't come down.
- Whoever sleeps has their eyes open and their shoes on.
- Going to bed and getting up from it happen at once.
- Only the bodies on the man's frame have the motions for a fight. Your own hands in the ring are still boxes, and so are all weapons.
