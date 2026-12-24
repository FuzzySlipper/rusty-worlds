# The order to move things in

A proposal from the Worlds lead, 2026-12-24. Patch hasn't agreed to it yet, and
nothing in it is a go-ahead to build.

## Four pieces to design afresh

For most features one game's version is a good start. Four foundations are too
marked by where they came from, Daggerfall's old code or a world of blocks, so
they get a design of their own and both games move to it:

- **Actors:** built and tried in Crossroads, from [docs/actors.md](../docs/actors.md). Neither game uses them yet.
- **Time:** the old game's minutes and rounds in Dagger, counted steps in Wandering. On trial in Crossroads, from [docs/time.md](../docs/time.md), with a world that can wait for you at its centre.
- **Places:** one active site in Dagger, separate spaces added on in Wandering. Proposed in [docs/places.md](../docs/places.md).
- **Things you can use:** a class for each kind in Dagger, no use key yet in Wandering. Its design isn't written yet. The list of actions being built for [playing in words](../docs/playing-in-words.md) is the first half of it.

The Features page shows everything Worlds makes new under "Made new".

The test is whether Crossroads would have to know about Daggerfall or blocks to
use it. Each design starts from the fixes both games have already made, so they
aren't lost. Everything else follows the rule below.

## What Patch ticked on 2026-12-24

He ticked 55 more. Many of them looked like each game's own, and the point is
another: **Worlds has the common core, both games branch out from it, and the
faults in it are mended once.** Quests are his example. Handling a quest can be
common without Dagger's scripts and guilds.

The Features page has them sorted into ten pieces, with a guess at the core of
each and room for his words. This page and the table below follow once he has
been through them.

## When the two games disagree

1. **One version becomes the base, and the other game takes it.** That includes how it behaves, not just the code. The better parts of the other version go into the base first.
2. **Numbers, content and looks always stay with each game.** How fast, how much, which sounds, what it is called.
3. **A difference in behaviour survives only if Patch would miss it in play.** Then Worlds offers both as a choice. Without that, it goes.
4. **The old copy is deleted in the same piece of work.** Until both games have switched, there are three versions instead of two.

The base is the version that works in play today, has tests, and has the least of
its own game tied into it. For the 115 features marked to move, that is Dagger's
for 34, Wandering's for 19, the best of both for 17, and a new one for 15. For the other 30 it is still open:
Patch ticked them against the advice on the page.

Taking the other game's behaviour can end old saves, because neither game
converts them.

### Four clashes that need Patch

Patch has ticked the first three to move, which doesn't say yet which way wins.
They are questions on the Features page. Climbing is still undecided.

| Clash | Dagger | Wandering | Suggested base |
| --- | --- | --- | --- |
| How a blow lands | The blade has to cross a body | A cone picks a target, then a roll | Dagger's |
| How weather is chosen | Drawn at midnight for a whole climate | Moving fronts you can see coming | Wandering's |
| Noticing the player | A skill roll when out of sight | Distance and kind of creature | Undecided: it settles what sneaking is |
| Climbing | Dice, on any wall | Shows what will hold, spends stamina | Wandering's |

## The foundations

Each effort is one foundation and what stands on it. Most of what Patch ticked
last isn't in it yet.

| Effort | The foundation | What stands on it |
| --- | --- | --- |
| **Actors** | One kind of actor for player, enemy, animal and townsperson | Fighting, Creatures' minds and People, and walking in Wandering |
| **Actions** | Named actions instead of keys | Controller sticks, changing keys, the use key, doors and locks, hotbar |
| **Screens** | Moving round a screen by keys and controller, and the small controls | Dragging items, arranging the pack, command ring, compass, interface size, the two-sided view |
| **Time and effects** | Hours passing at once, and effects that wear off | Skills that improve with use, resting, hunger, cold, stamina |
| **Fighting** | The timing of an attack: warning, strike, recovery | Attack moves, blocking, the weapon in your hands, feeling blows land, bows and guns, how blows connect, knockback |
| **Creatures' minds** | What a creature notices and what it chooses | Choosing an attack, hunting in packs, sleeping when far, noticing, sides and allies, herds |
| **People** | Remembering what changed about a person | Daily routines, feelings about you, companions |
| **Being in a place** | Arriving safely, and causes that have effects | Solid ground, loading, freeing a stuck player, levers and moving walls, loose things, dungeon map |
| **Surroundings** | One plain statement of conditions here: hour, weather, wind, warmth, kind of land | Snow, waves, thunder, background sounds, music, footsteps, birds, how weather is chosen |
| **Journeys and land** | One journey across the map, with stops | Trouble on the road, roads, towns from far away, gullies, camping, other travellers |

Developer overlays and named starting places aren't an effort. Each effort brings
its own.

## The order

1. **Prove the whole path once, with containers.** They are built, but neither game uses them. Line the games and Worlds up on one Engine version, switch both games and delete the old copies. This shows what a switch really costs. Dagger can take walking next. Wandering's waits for actors, or it would be connected to several classes and then done again.
2. **Actors,** designed and tried in Crossroads while the containers switch.
3. **Actions, Screens, and Time and effects.** The most other work stands on these, and they touch different files, so they can run side by side.
4. **Fighting, Creatures' minds, and People.** Fighting first: Wandering's is half broken now, so it has the least to lose by changing.
5. **Being in a place, Surroundings, and Journeys and land.** These need little from the others, so any of them can come sooner if Patch wants it.

A game should take one switch at a time. The building in Worlds can run in
parallel; the switching can't, because it all lands in the same two games.
