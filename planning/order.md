# The order to move things in

Proposed by the Worlds lead, and agreed by Patch on 2026-12-24. The order is
settled. Building still waits for his yes on each piece: a short page first,
then a trial in Crossroads, then the games.

## Seven pieces to design afresh

For most features one game's version is a good start. Seven are too marked by
where they came from, or too small in both games for what Patch wants of them.
They get a design of their own and both games move to it:

- **Actors:** built and tried in Crossroads, from [docs/actors.md](../docs/actors.md). Everyone in Wandering is one on its `worlds` branch. Dagger doesn't use them yet.
- **Time:** the old game's minutes and rounds in Dagger, counted steps in Wandering. Built and tried in Crossroads, from [docs/time.md](../docs/time.md), with a world that can wait for you at its centre. Neither game uses it yet.
- **Places:** one active site in Dagger, separate spaces added on in Wandering. Built and tried in Crossroads, from [docs/places.md](../docs/places.md). Neither game uses it yet.
- **Things you can use:** a class for each kind in Dagger, no use key yet in Wandering. To be tried in Crossroads, from [docs/things.md](../docs/things.md). The list of actions built for [playing in words](../docs/playing-in-words.md) is the first half of it.
- **Noticing:** a skill roll in Dagger, a fixed distance in Wandering. Patch wants one system that can grow much richer, in which each game adds its own influences on the chance of being noticed. Its design isn't written yet.
- **Whose things are:** Dagger only tells yours from not yours, and Wandering nothing. People with lives of their own need it as much as stealing does. It is on the same page as things you can use, and tried with it.
- **Quests:** more than 200 scripts in Dagger, none in Wandering. Worlds takes the common handling and leaves the scripts. Its design isn't written yet.

The Features page shows everything Worlds makes new under "Made new".

The test is whether Crossroads would have to know about Daggerfall or blocks to
use it. Each design starts from the fixes both games have already made, so they
aren't lost. Everything else follows the rule below.

## What Patch decided on 2026-12-24

He ticked 55 more features, many of which looked like each game's own. **Worlds
has the common core, both games branch out from it, and the faults in it are
mended once.** A feature belongs here when one of these is so:

- one game has it, and the other is going to;
- a later game of this kind will need it;
- it is easier to test outside either game.

That Wandering doesn't have something today is no reason to leave it in Dagger.
The Features page has all 55 sorted into pieces, with what Worlds would have of
each and what Patch wrote about it.

## When the two games disagree

1. **One version becomes the base, and the other game takes it.** That includes how it behaves, not just the code. The better parts of the other version go into the base first.
2. **Numbers, content and looks always stay with each game.** How fast, how much, which sounds, what it is called.
3. **A difference in behaviour survives only if Patch would miss it in play.** Then Worlds offers both as a choice. Without that, it goes.
4. **The old copy is deleted in the same piece of work.** Until both games have switched, there are three versions instead of two.

The base is the version that works in play today, has tests, and has the least of
its own game tied into it. For the 116 features marked to move, that is Dagger's
for 48, Wandering's for 24, the best of both for 26, and a new one for 18.

Old saves needn't be kept. Quick starts are scripted in both games, so neither
game converts anything.

### The clashes

| Clash | Dagger | Wandering | What Worlds does |
| --- | --- | --- | --- |
| How a blow lands | The blade has to cross a body | A cone picks a target, then a roll | Dagger's way. Wandering's melee was test code, and all of it goes |
| Noticing the player | A skill roll when out of sight | Distance and kind of creature | A new system. Being closer raises the chance, no distance settles it alone, and each game adds its own influences |
| How weather is chosen | Drawn at midnight for a whole climate | Moving fronts you can see coming | Wandering's fronts. Dagger takes as much of them as it wants |
| What effort costs | Fighting costs stamina | Climbing does, fighting doesn't | Dagger's stamina and exhaustion, with every cost set by the game, down to nothing |
| Climbing | Dice, on any wall | Shows what will hold, spends stamina | Not decided. Wandering's is suggested |

## The foundations

Each effort is one foundation and what stands on it.

| Effort | The foundation | What stands on it |
| --- | --- | --- |
| **Actors** | One kind of actor for player, enemy, animal and townsperson | Fighting, Noticing and minds, and People, and walking in Wandering |
| **Actions** | Named actions instead of keys, and one list of what can be done with a thing | Controller sticks, changing keys, the use key, pointing, doors and locks, picking up and searching, using things from the pack, hotbar |
| **Screens** | Moving round a screen by keys and controller, and the small controls | Dragging items, arranging the pack, command ring, compass, interface size, the two-sided view, maps, books and notes |
| **Time and effects** | Hours passing at once, and effects that wear off | Skills that improve with use, resting, hunger, cold, stamina and exhaustion, breath |
| **Fighting** | The timing of an attack, and the steps from a hit to a wound | Attack moves, blocking, the weapon in your hands, feeling blows land, bows and guns, how blows connect, armour, knockback, warnings, special hits, burning, fallen bodies |
| **Noticing and minds** | One system for being noticed, and what a creature chooses | Hunting by sound, sound through walls, choosing an attack, hunting in packs, sleeping when far, sides and allies, herds, farm animals |
| **Things** | Whose a thing is, and what it can be | Worn gear, the limit on what you carry, wear and repair, the light you carry, loot, stealing, a house of your own |
| **Trade** | Money, prices and a trade that can't half happen | Shops, banks and loans, crafting, gathering |
| **People** | Remembering what changed about a person | Daily routines, feelings about you, talking, news, companions |
| **Quests** | Steps that wait for something, and time limits | Offering, tracking and finishing work |
| **Being in a place** | Arriving safely, and causes that have effects | Solid ground, loading, freeing a stuck player, levers and moving walls, loose things, dungeon map |
| **Surroundings** | One plain statement of conditions here: hour, weather, wind, warmth, kind of land | Weather fronts, forecasts, what weather does to play, falling rain and snow, wet ground, lying snow, waves, thunder, background sounds, music, footsteps, birds |
| **Journeys and land** | One journey across the map, with stops | Trouble on the road, camping, other travellers, finding places and your way, roads, towns from far away, gullies |

Some things are too small to be an effort and can come whenever someone is near
them: walking speeds and crouching, view settings, the sway of the hands,
measuring speed, and the studio controls. Developer overlays and named starting
places come with each effort.

## The order

1. **Prove the whole path once, with containers.** Both games use them on their `worlds` branches, and their old copies are deleted. The switch took a bit over an hour in Wandering, for the pack and the sled, and about two and a half in Dagger, for everything that holds items. Dagger's code got about 1,500 lines shorter and Wandering's about 60. What paid off most was recording a long fixed run on the old code first, and comparing it afterwards. Dagger can take walking next. Wandering's waited for actors, or it would have been connected to several classes and then done again.
2. **Actors,** built and tried in Crossroads. Both games move to them before places, because actors only need a name for the place someone is in, and until places are built each game gives that itself. In Wandering they come straight after containers, and in Dagger after walking. The move goes one kind at a time, such as creatures, then townspeople. **Wandering has moved,** in eight landings and about eight hours, where the plan had said 17 to 24. Its code got about 200 lines longer, with people who can be hurt and life underground that fights in it, and its tests about 3,500. The recorded runs paid off again: they showed everything a landing changed, down to the player coming round 4 cm from where they used to.
3. **Actions, Screens, and Time and effects.** The most other work stands on these, and they touch different files, so they can run side by side. **One journey comes between them:** after the trial of the actions, and before the screens and the effects, a wagon goes on trial in Crossroads that travels on without you (#12684). Patch chose that on 2026-12-25, because the first new game on Worlds needs it. **A small fight follows it,** with a gun, a gate and that wagon, from [docs/far-fights.md](../docs/far-fights.md) (#12740). Patch chose that too on 2026-12-25, and the new game starts after it.
4. **Fighting, Noticing and minds, and People.** Fighting first: Wandering's was only ever test code, so it has nothing to lose by changing.
5. **Things, Trade, and Quests.** Trade needs somebody to own the goods, and quests need people, time and a journal.
6. **Being in a place, Surroundings, and Journeys and land.** These need little from the others, so any of them can come sooner if Patch wants it. The first piece of journeys does, as the third point says.

A game should take one switch at a time. The building in Worlds can run in
parallel; the switching can't, because it all lands in the same two games.
