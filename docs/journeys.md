# Journeys

Patch wants this built in Worlds and tried in Crossroads (#12684). The planner drew it up as one wagon on a bent road, and [the end](#what-differs-from-the-draft) says where this page differs from that draft. Nothing is built yet.

**The idea:** a wagon that has set out travels on, whether or not anybody watches. Far from you its road says where it is. Near you its driver brings it along on real ground. It is one wagon with the same grain all the time, and watching it doesn't make it late.

A journey is a road, a speed, and what can stop it. It isn't the driver, so it goes on when somebody else takes the reins. Later the player's own way across the map is to be the same thing.

## Why

- **In Dagger, a grain convoy you have met doesn't ride on,** unless you were hired to guard it. On Sunday the game looks at it. If anyone aboard has died, all the grain is lost. Otherwise all of it arrives, whatever happened to it.
- **What Dagger's bands run into depends on how long you sleep.** Near you they go by the hour, in 48 pieces at most, and the last piece takes all that is left.
- **Wandering's explorers can be anywhere on their round, and that is all.** Where they are follows from the date, so nothing can stop them or hold them up.
- **Each game has written the player's own journey for itself,** and the village in Crossroads counts its kilometres in a third way.

## The road

A road is a line of points in one place. Each point has its own height, because far away there is no ground to ask. Gates are marked on it by how many metres along they stand. It answers two questions:

- **Where is 42 metres along?** Halfway up the second leg, facing north, at the height of the line there. No ground has to be loaded for that.
- **How far along is this spot,** on the road or beside it? That is looked for from where the wagon last was on its road, in both directions for as long as it gets nearer, and never past a gate. So a wagon that is pushed across a bend, or beneath a bridge of its own road, still belongs to the stretch it was on.

**Length is measured flat, as on a map.** The real floor is rarely as high as the line says, and that mustn't change when the wagon arrives.

**Where the line comes from isn't asked.** Crossroads writes its own. The trails that are coming to the land package (#12670) are lines too. In Wandering they have no heights today, so whoever hands one over adds them. The land knows its height anywhere, loaded or not.

## Who moves the wagon

The ledger says it already, and nothing else does:

| What it says of the driver | Who moves the wagon | Where the wagon is |
| --- | --- | --- |
| Directed by the journey | Its road | Worked out from the time |
| Here and awake | The driver | Where it really stands |

The guards keep the driver company. The grain stays in the wagon's own container, near and far. What time does to people who are away is worked out as for anyone else, so a journey neither feeds nor heals them.

**Coming into play.** Once the ground by the wagon is ready, the driver is sent for, to the spot where the wagon is at that moment. The guards are asked for with them. The road leads until the driver really stands there. If there is no room, it goes on leading from the same moment, and a little further on it is tried again. So a blocked spot has the wagon appear later and further along, and costs it no time.

**A guard who finds no room** is still in the driver's company, and comes as soon as there is some. The wagon doesn't wait. Nobody can be in two places, because only one thing says where they are.

**Going back to the road.** First it is read where the wagon stands. Then the driver is directed by the journey again, and each guard is told to leave. Only then may the ground go. In another order the driver would be left behind there, or the guards would stand about where the wagon was.

**Beside the road.** A wagon that was pushed off its road has to come back to it first, at its own speed. The game says whether there is a way. If not, it waits where it stands. This is the same in play, far away and after a load.

**Before hours pass at once,** every wagon in play goes back to its road, and its people really leave. Bodies don't move while you sleep, so a wagon in front of your camp would stand there all night. When you see the world again, whoever is near comes into play. A wagon that passes in the night doesn't wake you.

**A driver is never here and asleep,** as other people in view may be. Whoever sleeps takes no steps. The road takes over instead.

## What can happen on the way

- **A gate.** The game is asked whether the wagon may pass. If not, it waits there, and whoever opens the gate says so.
- **The end of the road.** The game is told, and unloads as much as there is room for. Then the journey is over. What didn't fit stays on the wagon, and nobody waits for room.
- **Nobody holds the reins.** The game names who takes over and how long that takes. The others keep the new driver company from then on. If there is nobody, the journey is over. The wagon is then a thing that stands in that place with its grain, to be searched.
- **Somebody died on the way, and nobody has noticed.** What a wound does to someone who is away is only worked out when somebody looks at them. So before anything happens to a journey, it looks at all its people. The dead lie where the wagon was when they died. If it was the driver, the wagon stopped there and then, and the next one took over from that moment. So it can't happen that the grain has arrived and the driver turns out to have died two days before.

**All journeys together are one line on the clock's list,** which names the earliest moment of any of them. The gates have a line before it. So a gate that shuts at the very moment the wagon gets there is shut. Journeys that are due at one moment are all dealt with in one go, always in the same order.

## What "the same moment" means

- **How far it has come is worked out from its last stop,** and never added up. Looking at it, saving, and cutting the time into pieces change nothing, not even the last digit. Only a stop, another speed or some time in play begins it anew.
- **Moments are rounded to a thousandth of a second.** 84 metres at 1.4 a second take 60 seconds if you add up the legs, and 60.00000000000001 if you don't. Without rounding, a gate that shuts at 60 would sometimes be in time and sometimes not.
- **In play it may arrive up to one second of play late, and never early.** A body gets there at the end of a step.

**The speed is given once, in metres for each second of the world.** How fast the wagon rolls before your eyes follows from it and from the pace of the clock. If both were set by hand, watching a wagon at pace 30 could make it 29 minutes late.

| When it arrives, in seconds of the world | Pace 1 | Pace 30 |
| --- | --- | --- |
| Nobody watches | 60 | 1,800 |
| Somebody watches all the way, or the middle third | 60 to 61 | 1,800 to 1,830 |

## What Worlds gets

- **`Road`,** with its two answers.
- **`Journey`,** plain values that can be saved: its road, how far it had come and since when, its speed, the last gate passed, until when it is held up, where it stands if that is beside the road, and its people in the order in which they would take over. Where those people are, what is on the wagon and whether it is in play aren't among them. The ledger and the containers know that, and are saved in the same part.
- **`Journeys`,** all of them, with the line for the clock.

| What a game can ask or say | What it is asked or told |
| --- | --- |
| Set out | May it pass this gate? |
| Where is it now? | Is the ground there ready? |
| This gate is open now | Who takes over, and how long does that take? |
| Its speed is different from now on | Is there a way back to the road from here? |
| Everyone back to the road, for hours are about to pass | It has arrived |
| Read and restore | It is over, and stands here |

**One thing changes in the roster.** `IRosterRules.Directed` is also given the moment it is asked about. Otherwise a guard who died on the second day would lie where the wagon is on the tenth. Neither game answers that question today, so neither has to change anything yet.

## What Crossroads has to show

**The scene:** a road that goes 28 metres east, 28 north and 28 east. A gate stands at the second bend, 56 metres along, and a store at the end. There is a wagon with fourteen grain, a driver and two guards, and you with a pack, a sword and a bow. What is further from you than about 20 metres counts as far away, so the wagon can come into play and leave it twice on one short road. The page beside the view says whether the road or the driver moves it.

| | What happens | What comes out |
| --- | --- | --- |
| 1 | Nobody watches, somebody watches all the way, or only the middle third | 14 arrive, as in the table above |
| 2 | You take six on the way | 8 arrive, on time |
| 3 | The driver is killed after 20 seconds | A guard needs 10 seconds to take over, and the wagon arrives at 70. With no guards it stands 28 metres along with all its grain |
| 4 | The store has room for three | 3 are in the store and 11 stay on the wagon. Coming back later changes neither |
| 5 | The gate shuts at 40 seconds, just as the wagon gets there, and opens at 100 | It arrives at 120 |
| 6 | It is pushed 10 metres east when it has come 50 | The last leg is only 6 metres away then, but that is behind the gate. It goes the 10 metres back to its own leg, and arrives at 67.14 |
| 7 | One guard finds no room | They come later, and are only ever in one place. The wagon is on time |
| 8 | Pace 30 | As in the table above |
| 9 | You lie down beside the wagon | It arrives while you sleep |
| 10 | The driver has a wound and dies of it unseen after 20 seconds | As in 3, and the driver lies 28 metres along, whenever somebody first looks |

Each is tried with one jump in time, in pieces cut at random, and with a save in the middle. In 3 the driver is killed once before your eyes and once far away. 1 to 8 are the task's own cases, and 9 and 10 were added when this page was written.

You can play the scene in the window and in words. A road with a bridge over itself is tested without a scene. All of it runs in the normal check.

**What it should cost.** A step in which no journey is due looks at one number, however many there are. That will be measured with a thousand of them.

## Fixes that must not be lost

| What was fixed | Where |
| --- | --- |
| One long rest and the same hours one by one bring convoys to the same place, and each arrival or loss has its own moment | Dagger #11178 |
| Someone who found no room comes later, also after a load, and only once | Dagger #11080 |
| Travellers keep their number, their people and their place on the way through a save | Dagger #11018, #11178 |
| Without a permitted way a convoy waits, and never strikes out across country | Dagger #11180 |

In Dagger only some wait for room, such as the raiders in a fight. A convoy's own people are set down 1.5 metres apart, and nobody asks whether they fit. So a guard who comes late is new there, and so are the eight of fourteen.

## What two planned features would still need

**Travelling on the map,** which is the player's own journey:

- **The player as the one who travels.** The ledger can direct someone who is away, but the player is always here. What the player is while the map is open has to be said first.
- **A speed that changes along the way:** forest, hills, night, rain, tiredness. Each change is a moment of its own, like a gate.
- **Halting, turning back and choosing another place,** from wherever you are.
- **What it will cost, before you set out.** It has to be the same sum as the journey itself.
- **Something in the way** that stops you and asks what you will do.
- **The way itself.** Each game finds its own today, and a journey only takes the line.

The village's way to the town would be a first use. It is 16 kilometres each way, slower in the rain, and goes on only while you travel. It would become a road and two journeys with a lesson between them, and the rain would say when the speed changes.

**Other people on the road:**

- **Several roads one after another,** with days in between, as Wandering's explorers have.
- **People who are worked out from the date.** They need only the road. The game works out how many metres along they are, and no line on the clock is needed.
- **Another way when the road is shut.** This wagon only waits.
- **Meeting each other out of your sight,** such as raiders and a convoy.
- **Showing them** on the map and from far off, and finding quickly who is near you when there are many.

## What differs from the draft

1. **A blocked spot costs no time.** The draft lets it delay the wagon. But then the wagon is late because you were near, and at pace 30 two seconds of loading would cost it a minute.
2. **The guards have to be moved as well.** The first review said that sending the driver is enough. It isn't when the wagon comes into ground that is there already, nor when it goes back to its road and the ground stays.
3. **A wagon in play goes back to its road before hours pass.** The draft only has one that is far away while you sleep.
4. **A driver may have died before anybody noticed,** and that counts from when it happened.
5. **"The same moment" is said exactly,** with a second of play allowed for a wagon in play.
6. **Length is measured flat,** and trails need heights added.
7. **The gate stands at the second bend,** so that case 6 also tests that nobody gets round it.

## Left out

- The gun, the battle, the gate of voxels, and powers that compete with each other. Those are later steps of the draft.
- A driver who goes down and gets up again on the way. The ledger only keeps what became of someone last. In this scene people die or stay on their feet.
- Raiders. Nobody but you takes grain here.
- A wagon that is unloaded later, when the store has room again.
- How fast time runs in a game. That is Patch's to decide for his new one.
