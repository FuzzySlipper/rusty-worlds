# Actors

Patch agreed on 2026-12-24 to try this in Crossroads. Both game leads and the planner looked for holes in it first. The trial is built (#12420), and this page now says what it taught. Neither game changes until Patch agrees to that too. What he has decided so far is at [the end](#what-patch-has-decided).

**The idea:** the player, an enemy, a deer, a shopkeeper and a hired sword are all the same kind of thing, an actor. Anything that works on one works on all of them. They differ in the parts they are made of and the mind that drives them. Rusty Tales already works this way, and several rules here come from [what it learned](https://github.com/FuzzySlipper/rusty-tales/blob/main/docs/characters.md).

## Why

- **Wandering has five separate ways to be someone:** player, hunting creature, grazing animal, townsperson, traveller on the trail. Its weapons only look through the hunting creatures, so they can't hit a deer, and the attack that pays out for a kill isn't the one weapons use.
- **Dagger already has one kind of actor,** built from parts on the Engine's own entity store. But the player's position is kept somewhere else, so anything that asks where people stand needs a special case, and there is a separate route for almost every way a person can turn up.
- **Both already remember people the same way,** so that part is a merge, not an invention.

## Three layers

| Layer | Answers | Holds |
| --- | --- | --- |
| Ledger | Who are they? | A number for life, where they came from, what has changed about them |
| Parts | What are they? | Health, body, pack, side, mind and so on |
| Roster | Who is here? | Everyone in the places around the player, living or dead |

### Ledger

- **Four origins:** someone the world's seed puts in a place, someone named, someone made on the spot, or someone born into a herd. Both games have the first three today.
- **Only changes are kept, and any change can be:** wounds, strength, gear, a grudge. That holds for a deer as much as for a shopkeeper. An untouched villager takes no room in a save and is worked out again from the seed.
- **Being away from home is one of those changes:** in another place, with the player, on the road, or out of the story for a reason the game gives.
- **What someone holds against one other person is kept here,** and comes before what their sides think of each other. It lasts through a change of parts and a save.
- **The game can add its own notes,** such as a hireling's contract, and an entry stays for as long as it has one. A note can be about someone you have never met: "ask Mara at the west gate".
- **A herd is one entry:** how many it began with, how many are lost, and since when it has been recovering. An animal counts as lost when it dies or leaves for good, wherever that happens. One born to replace it is someone new, with a number of its own, so a herd that is whole again keeps its entry and never gives a number out twice. A wounded animal gets its own entry, keeps its place in the herd so that it isn't made twice, and loses the entry once healed.

### A post is not a person

A place has posts, such as its ruler, its shopkeeper and the guard at the west gate. Each has a usual holder and sometimes someone standing in. When a shopkeeper is arrested, a cousin stands at the counter under their own number, and steps back when the first one returns. The game says when to look at the posts again, such as when you arrive or after a rest. Otherwise the cousin takes over the stall in the middle of the raid.

### Parts

A missing part is something that actor doesn't do. A ghost without health can't be hurt. Code asks for the part, never for the kind of person: if it has to know whether someone is a monster, a part is missing.

| Part | Comes from |
| --- | --- |
| Health and other numbers, pack, worn gear | The Engine, today |
| Effects: what is on it for a while | Worlds has the list, because the Engine's knows neither time nor a strength that changes; the numbers they change are the Engine's |
| Position, facing, movement | The Engine, today |
| Body: its size, and whether it walks, flies, swims, crawls, hangs or is rooted | Worlds |
| Side: whom it fights beside | Worlds; the sides themselves are the game's |
| Who may hurt it, if it has health: anyone, or ask the game at that moment | Worlds |
| What it is doing now: standing, walking, striking, falling | Worlds |
| Mind: what it wants to do next | Worlds has the place for it and some minds; games add theirs |
| Group: its herd, pack or fight, and what they share, such as a leader, an alarm, or whose turn it is to strike | Worlds has turns in melee; the rest is the game's |
| Out of sight: here, but can't be seen or hit, such as indoors or under water | Worlds |
| Family, rank, speech, a glowing crest | The game |

**An actor can change and stay the same one.** A promoted guard, a villager who joins you and a creature turned into another keep their number and their entry. What happens to wounds, gear and effects is a choice the game states each time: kept, scaled or fresh. Wounds are worked out last, after the gear and effects that were kept, so someone whom only a spell kept standing falls when it goes. Everything else refers to an actor by its number, so nothing breaks when its parts are replaced. A game that saves someone's number leaves a note about them too, so that the number still means someone after loading.

### Roster

Two questions are kept apart, because someone can die where you can't see it:

| Question | Answers |
| --- | --- |
| Are they here? | Awake: taking part in every step. Asleep: here, perhaps in view, but costing nothing each step. Away: at most a line in the ledger. |
| What became of them? | Alive, down, dead, or removed for good. Down is beaten but not dead, and healing ends it. The game says which one it means to have no health left. |

A dead guard can be here or away. The ledger remembers the death, the place and what is left in their pack. The game decides whether there is a body to search when you get there. Once a body is cleared away, someone made on the spot is forgotten, but someone in particular stays dead. Removing someone who is already dead only clears the body.

**Only one thing says where someone is.** If they are here, their body does. If not, the first of these that applies: the player's company, if they travel with it; whatever is directing them; the ledger. A caravan or a war can direct someone who is away. They don't come in with "these belong here": the game asks where they are, and sends them in when you come near. It decides only where they go. Their wounds and belongings stay their own, and it hands them back before you arrive.

Being here is decided for each actor, not for a whole place, because a neighbouring town can be in view.

### Hurt but not killed

A game can protect someone from dying by chance. Everyone who lives in one of Wandering's towns is protected; another game can protect nobody but a few people, or only the player, or nobody at all.

- **It is a mark on who someone is,** not one of their parts, so no change of parts can lose it. The game can say it of everyone in a town at once, and can mark or unmark one person. That is saved, and anything can ask about it.
- **They can be hurt and downed like anyone else.** Harm that would have killed them leaves them down, and more harm while they are down doesn't change that.
- **It covers every kind of harm,** because all harm goes one way: a blade, a fall, the cold, a spell, a change of shape, the time you were away, a raid nobody saw.
- **They get up again.** The game says when and how, such as after a day or when someone helps. Being down is saved, and it passes while you are away.
- **Only a deliberate act can kill them.** It is a separate request that names its reason, such as a step in a story. No amount of damage turns into one, and ordinary harm has no way to ask for it. Taking someone out of the world for good needs a reason too (`Roster.Remove` takes the protected out of the world as well, and is never the consequence of something in play).
- **Who struck can matter too.** When someone has no health left, the game answers down or dead, knowing who did it. A wolf may only ever knock a deer down, while you can kill it.
- **Attackers can tell.** A mind sees that someone is down, so raiders move on and don't stand there hitting them.
- **What lasts can be added later.** A scar or a lame leg would be one more change kept about that person, with its own time to heal. The trial leaves room for it and doesn't build it.

A raid on a village can then leave everyone on the ground and nobody missing.

## Seven rules

1. **One door in and out.** The game can ask for two things: "these belong here", which makes each of them once, or "make this now, near here", which may answer that there is no room. It can ask at any time and gets the number at once, but the coming or going happens between steps. Nobody is set down or woken until the ground there is loaded. Someone made before that waits in the ledger and comes in when it is. Someone who goes through a door to a place that is ready is moved whole, not taken apart and made again.
2. **One way to be hurt, healed or given new health.** A blade, a spell, a fall, the cold, a night's rest and a transformation all go through it. It names who did it and reports someone going down, or dying, once, and then the game does what follows in its own order. It also keeps the protected alive. Someone who is away can be hurt or healed too: their parts are brought back for the moment without a body, so the ground there never has to be loaded. Things that can be broken but aren't actors, such as a sealed doorway, can be hit the same way.
3. **A mind chooses and never acts.** It is shown what the actor can know, answers with what it wants, and is told what came of it. The player's controls are one mind; a hunter, a grazing animal and a shopkeeper's day are others. Someone who follows you is always told where you are, however far off, or they would be lost as soon as you were out of sight. Whoever drives, the same wish has the same cost and timing.
4. **One position: where the body really is,** including which way it is turned, in the place's own coordinates. Those stay put when the scene's origin moves. The floor beneath is worked out only for finding a way, because some of Wandering's creatures live on ceilings.
5. **Pictures and sounds follow the actor.** How it is drawn never decides how it fights. A drawn body may lend its shape so that blows land where they look like they land.
6. **A jump in time is told to everyone here,** awake or asleep: how long it was, and what time it is now. Everyone catches up with nobody there to be hurt by it. The ledger remembers how far each of them has been worked out, so no stretch of time counts twice, and the game is told whether they were here or away for it. In ordinary play the game gives everyone awake the step's time first, and only then lets people come and go, because whoever comes in is already caught up to now. Then the mind may say where the actor would be by now. A shopkeeper woken at ten at night is at home. Each game says what runs on: Dagger pauses a poison on someone you leave behind, and that stays so.
7. **Ties are told.** Whatever is bound to an actor is told when it falls asleep, dies, leaves or goes through a door, while the actor can still be read. The game says whether the tie ends, and what happens to the things they carried. A held player is freed and a stolen light comes back, but a mage's spell on you keeps running when you walk away.

## The player

An actor like any other, with four differences: its mind is the controls, it never sleeps, it belongs to no place, so where it is is always saved, and the game decides what its death means. "Did the player do it?" stays a real question, because crime, reputation and experience need the answer.

## How it plays out

- **You shoot a deer.** Its mind learns that it was hurt and chooses to run, and the alarm spreads through its group. If it dies, the herd has lost one, and the game pays out the meat, hide and experience.
- **You hire a guard in a tavern.** The same guard gets a new side and a mind that follows you. The ledger says they are with you, so the tavern doesn't make another. If they die on the road, their body lies there.
- **You come back to a village after a month.** Most people are worked out afresh. The one you wronged remembers it, the one you saw die isn't there, and someone else has the post.
- **Monsters raid a village while you are away.** You come back to people limping, some still in bed, and a stand-in at the forge. Nobody is dead.
- **You walk back into a ruin after three days.** Its creatures are told so. What had been spent has recovered, and nothing hurts you for the time you were away.

## What each game would change

- **Wandering changes most and gains most.** Its creatures, animals, people and travellers become actors. That is what mends its weapons and kills. Its townspeople can be hurt but not killed by chance, its creatures can fight each other, and a wounded animal stays wounded. Its records of herds, its handling of time asleep and its waiting for loaded ground become the shared ones.
- **Dagger keeps its structure.** Its actors, parts, ledger and way to be hurt are the starting point. Its many routes in become one door, the player's position joins everyone else's, and healing goes the same way as harm. Classic creature numbers stay as Dagger's own content, which its rules may use.
- **What is already built stays.** Walking asks for a few facts about a walker, and an actor supplies them. Systems go on asking only for the facts they use, so they still work without this. The line in [design.md](design.md) saying that Worlds has no actor class would change.
- **Voxel ground derives where it changes.** `WalkGrid.CollisionChanged` says whether the ground has changed in the grid's box or right beside it, for solid meshes and for voxels: what was dug, built, loaded or let go there. Chunks that load elsewhere don't count. The game then calls `WalkGrid.Derive`, and the Engine derives only the columns that have changed.

**The games keep** what the numbers are called and how damage is worked out, who lives where, who may be hurt, names and looks, speech, special attacks, and what a death sets off.

## Fixes that must not be lost

Each is a test in Worlds or Crossroads now, listed in #12420. Those about routes, shut doors and crowding belong to walking.

| What was fixed | Where |
| --- | --- |
| Someone who has moved or joined you never also appears at home | Dagger #11015 |
| Two named people of the same faction aren't taken for each other when one moves | Dagger #11156 |
| A guard promoted on the spot has the same number, name and place after a save | Dagger #11014 |
| A hireling who turned on you is still hostile after a save | Dagger #11101 |
| Someone whose starting gear was taken isn't given it again | Dagger #11105 |
| Someone removed while others are still being set down doesn't break the arrival | Dagger #11372 |
| Arrivals in a place you aren't in don't join the fight where you are | Dagger #11018 |
| Everyone stands on the ground before their first step | Dagger #11459 |
| A pack whose ground is half loaded gets the rest when it loads | Wandering #10925 |
| Blows, arrows and spells spare allies | Dagger #11202 |
| How a creature is drawn doesn't change how it fights | Dagger #11354 |
| A swing doesn't reach the floor above or below | Wandering #10876 |
| A hunter that only hears you still needs a clear line to strike | Wandering #10985 |
| A quest's ghost can be sent away and raised again without counting as dead | Dagger #11395 |
| The oldest bodies are cleared first, also after a save | Dagger #11351 |
| Each step looks actors up and doesn't rebuild the whole list | Dagger #12139 |
| A roof doesn't lift the creature beneath it | Wandering #9734 |
| What was spent stays spent while asleep, and recovers with nobody there | Wandering #10963 |
| Someone who went into an inn comes out of the inn | Wandering #11640 |
| A half-made seal goes when its maker dies, and a stolen light comes back | Wandering #10961, #10966 |
| A creature in a cave you have left still counts in its herd if it dies | Wandering #10876 |
| A hunted herd stays hunted between sessions | Wandering #10567 |
| A number used again is never mistaken for the one who had it before | Wandering #10926 |
| Untouched people save nothing | Dagger #11015, Wandering #11638 |

Two more come from faults in Wandering today: any weapon can hit any actor that may be hurt, and every kill pays out the same way.

## What it should cost

A hundred awake actors step without using new memory of their own, and a thousand asleep cost next to nothing. A test holds the first. For the second, a step with a thousand asleep and nobody awake takes less than a thousandth of a millisecond.

Measured on 2026-12-24 on a nearly idle 32-thread machine, with 1,200 steps in each of five runs, a hundred awake took 0.8 to 2.1 ms a step at the median, and 1.0 to 2.4 ms with a thousand asleep beside them. A game has 16.7 ms for everything at 60 steps a second. One small drawing job was running beside it. The figures fall into two bands, about 1 and about 2.3 ms, and nobody has looked into why yet.

The roster keeps a list of who is awake and reads each one's current parts every step, because a mind or a body may have been replaced since the last one. It doesn't ask the Engine's store who has a part each step, because that makes a new list every time.

## What Crossroads has to show

All of these work there now, with a player, a hunter, a herd, a guard and a shopkeeper:

- **A death out of sight.** The guard is killed while you are away. You visit, take one thing from the body, leave, save and come back. There was one death, there is no living copy, and only the rest of their things are left.
- **Anyone can be driven.** The guard is handed to the player's controls, uses their own weapon, and is handed back with a shot in the air. No key stays held down, nobody strikes twice, and the shot is still the guard's. It is a developer's test, not a feature for either game.
- **Time counts once.** A creature needs ten minutes to recover. You leave, four pass, something happens to it, you save and load, three more pass, and you return. It needs three more.
- **Parts can be swapped while awake.** The guard gets a new mind and a new body, and the next step uses only the new ones.
- **One shopkeeper's whole story.** She keeps a stall, is attacked, fights back, makes peace, joins you and later leaves. She is one person throughout, with the same wounds and the same hammer. It has to work under two sets of rules that share nothing, one like Dagger's and one like Wandering's.
- **A raid that kills nobody.** Monsters overrun a protected village, once in front of you and once while you are away. Everyone who was hit is down, and nobody is dead. They get up again, also after a save. Then one of them is killed on purpose, and stays dead.
- **A post changes hands.** The shopkeeper is taken away, someone stands in, and the first one comes back.

## Left out

- **Not built in the trial:** a drawn body lending its shape to blows, and saving an arrow in the air. Every body is upright and round for now.
- **Riding and being carried.** That needs its own design. Being seized is covered, because Wandering only notes who holds you.
- **Birds, fish and insects that can't be touched.** They are scenery.
- **Bands and travellers met only on the map.** Today Dagger doesn't kill anyone when a band is beaten out of view. That belongs with the map journey.
- **[Time](time.md) and [places](places.md)** have designs of their own, proposed. Until those are built the game gives the time and a name for each place.

## What Patch has decided

On 2026-12-24:

1. **An animal is the same kind of actor as anyone else,** so what has changed about it is saved in the same way. A wounded animal stays wounded until it heals.
2. **In Wandering, townspeople can be hurt and creatures can fight each other.** Both already happen in Dagger. How it plays out is the game's. As Wandering's lead has it from him: underground, different kinds really fight, such as a ruin's guardians and cave predators. Above ground, hunters and grazing animals mostly keep apart, and a chase later on may knock prey down but never kill it.
3. **All of Wandering's townspeople are protected.** Anything that happens in play can hurt or down them. A raid downs everyone and doesn't empty the town. Killing one has to be a deliberate, intended act.

How fast wounds heal, and how long someone stays down, are each game's numbers.

Old saves would end once in each game, when it switches. Both games' own rules already allow that.
