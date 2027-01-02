## What a game has to change

- Nothing. All changes are inside Crossroads' own scenes, presentation helpers, and docs; no Worlds public API changed.

## What looks, behaves or costs differently

- Fights outside the ring (`raid`, `robber`, and self-defense) now play directional side flinch/stagger reactions (`Stagger-Left` / `Stagger-Right` / `Flinch` / `Stagger`) matching the blow's side without changing hit timing or simulation effects, and leave dropped weapons resting flat on the ground for both lethal kills and non-lethal knockdowns (`Fate.Down`), reclaiming them cleanly if a downed defender recovers.
- Village helpers (`TownAnswers`) no longer accept late `Helps` assignments after a shot victim is already back on their feet, and both helpers return cleanly to their scheduled posts.
- Village station polish: bean workers tend their beds between crate hauls instead of standing idle between crates, the smith's anvil iron cools smoothly in 16 cached heat steps from glowing orange to dark non-shining iron when paused or unattended, and the woodcutter's chopping log splits into two outward-leaning halves under each axe blow.
- Over-the-counter handoffs: a shopkeeper behind the counter hands a wrapped parcel across the counter top to a mid-morning villager customer and performs a counter handoff when the player buys goods.
- Sleepers in village beds now lie under a draped wool blanket with a folded linen cuff, pillow, and neatly placed bedside boots (zero extra GLB assets, avoiding +23.3 MB of barefoot body duplicates).
- Actors placed after a time jump (`PassTo` / `TownLife.Room`) now reject standing atop or inside small props (bean beds, barn straw, chopping blocks, benches, stools, beds, and lying crates) and snap onto clear walkable floor.
