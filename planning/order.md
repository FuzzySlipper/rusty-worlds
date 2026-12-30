# The order to move things in

Proposed by the Worlds lead, and agreed by Patch on 2026-12-24. Each piece needs
his agreement. It starts with a short page and a Crossroads trial before
the games adopt it.

## Seven designs shared across games

These are the seven systems chosen for a fresh design. Each feature page names
the first release of its shared part and the game code that uses it. A release
can precede a game's switch by quite a while.

- **[Actors](../docs/actors.md).** Wandering uses the ledger and roster for the player, creatures, herds, townsfolk and travellers. Chaos uses them in the valley and at Winter Porte. Dagger connects its own actors to shared walking and guarding.
- **[Time](../docs/time.md).** Chaos puts gates, wagons, reports and grain on one clock. Wandering uses PlayTime for pack actions in a pause and keeps its expedition clock. Dagger keeps its own minutes and rounds.
- **[Places](../docs/places.md).** Chaos uses the atlas, stretches of loaded ground and crossings for the valley and the Watchhouse. Dagger and Wandering still manage their own arrivals.
- **[Things you can use](../docs/things.md).** Wandering and Chaos ask the shared use key about doors, stores and the pack. Dagger still offers actions through its own classes. Sharing named requests is one step towards [playing in words](../docs/playing-in-words.md).
- **[Noticing](../docs/noticing.md).** [How enemies think and fight together](../docs/minds.md) uses what each fighter has noticed to choose a move, help a companion or retreat. Wandering uses the shared senses for hunters, wildlife and town witnesses. Chaos uses accounts for the receipt and traces for wheel marks. Dagger keeps its own perception and stealth rules.
- **[Whose things are](../docs/things.md).** Wandering carries the owner's mark through shops, the pack and the sled. Dagger uses shared item details and retains its own ownership rules. Chaos stores goods and has no general permission check yet.
- **[Quests](../docs/quests.md).** The shared design covers offers, reserved roles, deadlines and how word of an outcome reaches the person who asked. A game can also follow what became of a thing. In Chaos, the factor can ask how many sacks arrived if the receipt is late. Dagger keeps its scripts.

The Features page groups the fresh designs under “Made new”. Crossroads
exercises a shared rule with small examples that need none of a game's data.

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

The starting point is the version that works in play, has tests, and has the
least of its own game tied into it. Each feature records that choice separately
from whether the game has switched.

Old saves needn't be kept. Quick starts are scripted in both games, so neither
game converts anything.

### Differences that shaped the original choices

| Clash | Dagger | Wandering | What Worlds does |
| --- | --- | --- | --- |
| How a blow lands | The blade has to cross a body | Originally a cone and a roll | Dagger's way. Wandering's melee was test code, and all of it goes |
| Noticing the player | A skill roll when out of sight | Originally distance and kind of creature | A new system. Being closer raises the chance, no distance settles it alone, and each game adds its own influences |
| How weather is chosen | Drawn at midnight for a whole climate | Moving fronts you can see coming | Wandering's fronts. Dagger takes as much of them as it wants |
| What effort costs | Fighting costs stamina | Climbing and the melee guard have separate costs | Dagger's stamina and exhaustion, with every cost set by the game, down to nothing |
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
| **[Noticing](../docs/noticing.md) and [minds](../docs/minds.md)** | One system for being noticed, and what a creature chooses | Hunting by sound, sound through walls, choosing an attack, hunting in packs, sleeping when far, sides and allies, herds, farm animals |
| **Things** | Whose a thing is, and what it can be | Worn gear, the limit on what you carry, wear and repair, the light you carry, loot, stealing, a house of your own |
| **Trade** | Money, prices and a trade that can't half happen | Shops, banks and loans, crafting, gathering |
| **People** | Remembering what changed about a person | Daily routines, feelings about you, talking, news, companions |
| **[Quests](../docs/quests.md)** | Steps that wait for something, and time limits | Offering, tracking and finishing work |
| **Being in a place** | Arriving safely, and causes that have effects | Solid ground, loading, freeing a stuck player, levers and moving walls, loose things, dungeon map |
| **Surroundings** | One plain statement of conditions here: hour, weather, wind, warmth, kind of land | Weather fronts, forecasts, what weather does to play, falling rain and snow, wet ground, lying snow, waves, thunder, background sounds, music, footsteps, birds |
| **Journeys and land** | One journey across the map, with stops | Trouble on the road, camping, other travellers, finding places and your way, roads, towns from far away, gullies |

Some things are too small to be an effort and can come whenever someone is near
them: walking speeds and crouching, view settings, the sway of the hands,
measuring speed, and the studio controls. Developer overlays and named starting
places come with each effort.

## The order

1. **Containers.** Dagger and Wandering switched first. Dagger supplies item details and Wandering keeps the pack and sled in one store. Chaos uses containers for the wagon, granary and pack.
2. **Actors.** Wandering moved one kind at a time, with recorded runs to catch small changes in position and timing. Dagger uses Wayfinder, Pursuit, MeleeCircle and WalkCrowd with its own actors. Chaos uses shared actors, including people who can take over a post.
3. **Actions, screens, time and effects.** These can proceed in parallel. Wandering and Chaos use the pack and hotbar. [The wagon](../docs/journeys.md) proved the first journey between those pieces and [the causeway](../docs/far-fights.md) carried shots and supplies across the boundary. A player changing course or meeting a convoy on the map still needs more.
4. **[Fighting](../docs/fighting-in-code.md), [noticing](../docs/noticing.md), [minds](../docs/minds.md) and [people](../docs/people.md).** All three games use the guard. Wandering has shared melee, senses and days. Chaos uses the soldier’s lunge and the port’s daily routines. Crossroads also shows what happens when somebody hears a shot, tells a friend, changes their mind and answers a question. Those are separate switches.
5. **[Goods and trade](../docs/goods.md), then [quests](../docs/quests.md).** Wandering uses deals, stock and prices. Each game still decides what has value and what it means to owe something. Conversations, a journal and timed events give quests somewhere to start.
6. **Places, surroundings, journeys and land.** These can come earlier where needed. Wandering and Chaos use [land generation](../docs/land.md). Chaos uses [weather](../docs/weather.md) and routes the wagon over the ground it draws. [Towns](../docs/towns.md) supplies both places for people and an optional block layout. Taking one does not require taking the other.

The [casting trials](../docs/casting.md) also share the blast used by
Wandering and Chaos. A game can use that part while keeping its own weapons
and spells.

Work in Worlds can proceed in parallel. Each game takes one switch at a time
where the changes would touch the same callers.
