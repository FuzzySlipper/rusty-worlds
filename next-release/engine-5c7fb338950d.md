## What a game has to change

- **The Engine moves from `0.1.0-dev.1c3895e091a1` to `0.1.0-dev.5c7fb338950d`.** Worlds' own calls stay as they were. What follows counts for a
  game that comes from `1c3895e091a1`; each pair's own release page says more. (#12884)
- **Code that gives every value of `CharacterMotion` in order** adds `false` for the new `Wedged`, after `Grounded`. The short constructor and `with`
  are as before. (rusty-engine #12827)
- **A game that refuses a jump itself when the character isn't on the ground** asks for `Grounded || Wedged`. If it saves only on the ground, or has
  the world wait only there, the same goes for that. (rusty-engine #12827)

## What looks, behaves or costs differently

- **Somebody stuck between steep faces can get out:** they are `Wedged`, and can jump and step up from there. Before, they could hang there for good.
  It doesn't count as a landing. (rusty-engine #12827)
- **With software drawing the picture should no longer stand still for minutes** after a scene with very many far trees. Trees far off appear once
  their pictures are baked. A first run with an empty shader store still has a long first scene outdoors. (rusty-engine #12874)
- **A character that pushes a loose voxel body in the update that removes it** no longer ends the update with an error. (rusty-engine #12837)
- **Loose pieces and new scenes cost the physics less.** (rusty-engine #12819, #12864)
