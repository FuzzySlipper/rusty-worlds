# Journeys

Patch wants this built in Worlds and tried in Crossroads (#12684). The planner drew it up as one wagon on a bent road, and [the end](#what-differs-from-the-draft) says where this page differs from that draft. The code is in `RustyWorlds.Roads`, and the scene is `wagon`.

**The idea:** a wagon that has set out travels on, whether or not anybody watches. The journey says how far it has come, near you and far away. Near you it is also a body on real ground, and that body goes where the journey has it. It is one wagon with the same grain all the time, and it arrives at the same moment whoever looks.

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

## The journey leads

How far the wagon has come is worked out from the time. Each stop has one moment on the clock, watched or not. At that moment it is settled whether the wagon passes the gate, and what is unloaded.

| What the ledger says of the driver | What there is of the wagon |
| --- | --- |
| Directed by the journey | No body. It is where its road has it |
| Here | A body with the driver on it, which rolls to where its road has it |

The guards keep the driver company and walk beside the wagon. The grain stays in the wagon's own container, near and far. What time does to people who are away is worked out as for anyone else, so a journey neither feeds nor heals them.

**Coming into play.** Once the ground by the wagon is ready, the driver is sent for, to the spot where the wagon is at that moment. The guards are asked for with them. If there is no room, the driver is directed by the journey again in the same moment, and a little further on it is tried again. So a blocked spot has the wagon appear later and further along, and costs it no time.

**A guard who finds no room** is still in the driver's company, and comes as soon as there is some. The wagon doesn't wait. Nobody can be in two places, because only one thing says where they are.

**Going back to the road.** The driver is directed by the journey again, and each guard is told to leave. Only then may the ground go, or the driver would be left behind there. Nothing is measured: the journey knew all the time how far it had come.

**Before hours pass at once,** every wagon in play goes back to its road like that, and its people really leave. Bodies don't move while you sleep. When you see the world again, whoever is near comes into play. A wagon that passes in the night doesn't wake you.

**A driver is never here and asleep,** as other people in view may be. The wagon goes back to its road instead.

## Held up, or only a step behind?

A wagon in view can stand a little short of the gate when its moment comes. **How far short it is says nothing. What counts is whether something stands in its way, and that is asked outright.**

1. In each step of play, before the clock goes on, the wagon rolls along its road to where it should be when the step is over, but not past its next stop.
2. The game answers one of two things: it got there, or it was stopped, by what, and how many metres along.
3. **It got there:** the journey isn't touched. Every moment it has named stays the same to the last digit.
4. **It was stopped:** the journey has come no further than that, and names a later moment for its next stop. The clock hasn't reached the old one yet, so nothing can be settled too early.

The game is only ever asked about a straight stretch, up to a bend and then on from it. Otherwise it would depend on where a step happens to end whether a log just beyond a bend is in the way.

Nothing else compares the body with the journey. The body can be behind only when a gate is passed or opened in the middle of a step, and then the next step makes up for it. So what you see is never early at a stop, and late by one step at most.

| The wagon is in view and a little short of the gate, and its moment comes | What happens |
| --- | --- |
| The stretch is clear, and only the picture is late | It passes at its moment |
| Something solid stands on the stretch | It doesn't pass, even if all it lacks is a centimetre and less than a step. It passes when that is gone and it has rolled the rest |
| It has passed, and the gate shuts right after | The gate is shut for everyone else from then on. It closes behind this wagon and not on it, as [doors](things.md#doors) do with anyone who stands in them. So the wagon you can touch is never left on the wrong side, after a load either. If nobody was near, the gate has closed. Whoever comes just then sees the wagon once it is through |

If you step in front of it in the gateway, it stops there, and the gate stays open until it is through. If you leave, it goes on from beyond the gate, and the gate closes.

**What can be in the way:** you, somebody else, or a thing somebody put there. The game decides that, and has to name it. A deer on the road is a real delay too, though there may only be one when you are near. A game that doesn't want that leaves deer out.

**What never is:** the wagon's own people, or a guard who stumbles in front of it would make it late only when you watch. The gate itself, which has its own question. A spot without room, a picture that is late, and ground that isn't loaded. If the ground ahead isn't ready, the wagon goes back to its road and loses nothing.

**If it goes back to its road while something holds it up,** the game is asked whether that stays in the way. You don't. A tree across the road does, and the wagon waits for it as for a gate.

**What somebody lays across the road beforehand** counts too, though nobody sees the wagon come. The game says so with `LiesAcross`: what it is, and how far the wagon gets with that there. That is a stop like a gate, at the same moment near and far, until `TryAgain` with its name. The game looks along the road when something was laid down or taken away and when somebody sets out, and not in every step. In Crossroads that is `LooksAlongTheRoad` in `WagonGame.cs`.

**A road must not lead through a rock.** Near you the rock would stop the wagon, and far away nothing would. That is a mistake in the road, and a game can find it by having a wagon roll along each of its roads once in play.

**A push off the road** is something the game tells the journey, with where the wagon stands now. It has to come back first, at its own speed, and each stop gets a later moment. The game says whether there is a way back. If not, it waits. This is the same near, far and after a load.

## What can happen on the way

- **A gate.** The game is asked whether the wagon may pass. If not, it waits there, and whoever opens the gate says so.
- **The end of the road.** The game is told, and unloads as much as there is room for. Then the journey is over. What didn't fit stays on the wagon, and nobody waits for room.
- **Nobody holds the reins.** The game names who takes over and how long that takes. The others keep the new driver company from then on. If there is nobody, the journey is over. The wagon is then a thing that stands in that place with its grain, to be searched. Only the dead, the removed and those whom the game sends somewhere else are lost to a journey. Someone who is merely down still holds the reins.
- **Somebody died on the way, and nobody has noticed.** What a wound does to someone who is away is only worked out when somebody looks at them. So before anything happens to a journey, it looks at all its people. The dead lie where the wagon was when they died. If it was the driver, the wagon stopped there and then, and the next one took over from that moment. So it can't happen that the grain has arrived and the driver turns out to have died two days before.
- **The game ends the journey on the road (`End`).** When a bridge collapses under a wagon or an event cuts one journey short, `Journeys.End(one)` settles anything due for that journey strictly before the roster's present moment (losses of reins, gates, or arrival), leaves everyone still on it off `DirectedBy`/`InCompanyOf` at where they stand on the road (or where their bodies already stand in play), removes only that journey without touching any other, and calls `IJourneyRules.Ended` (`journey.People` stays populated so a game can tell this apart from losing all drivers). It works near and far, and may be called from inside a rule or `MayPass`.

**All journeys together are one line on the clock's list,** which names the earliest moment of any of them. The gates have a line before it. So a gate that shuts at the very moment the wagon gets there is shut. Journeys that are due at one moment are all dealt with in one go, always in the same order.

## What "the same moment" means

- **A moment is named once** and changes only with the journey: a stop, another speed, another driver, a push, or something in the way. Being seen, coming into play and leaving it, a save, and time cut into pieces change nothing, not even the last digit.
- **Moments are rounded to a thousandth of a second.** 84 metres at 1.4 a second take 60 seconds if you add up the legs, and 60.00000000000001 if you don't. Without rounding, a gate that shuts at that moment would sometimes be in time and sometimes not.
- **The speed is given once,** in metres for each second of the world. How fast the wagon rolls before your eyes follows from it, because the body only goes where the journey has the wagon. With a second speed for the body, watching a wagon at pace 30 could make it 29 minutes late.

| In seconds of the world, however much of it anybody watches | Pace 1 | Pace 30 |
| --- | --- | --- |
| It passes the gate | 40 | 1,200 |
| It arrives | 60 | 1,800 |

## What Worlds gets

- **`Road`,** with its two answers.
- **`Journey`,** one of them under way: how far it is at any moment, where that is, what holds it up, and whether it is in play.
- **`JourneyState`,** what a save has of it, all plain values: its road, how far it had come and since when, its speed, how many gates it has passed, what holds it up, what lies across its way, its way back if it stands beside the road, and its people in the order in which they would take over. Where those people are, what is on the wagon and whether it is in play aren't among them. The ledger and the containers know that, and are saved in the same part.
- **`Journeys`,** all of them, with the line for the clock.

| What a game says or asks | |
| --- | --- |
| `SetOut` | These people set out on this road, at this speed |
| `Step` | Roll everyone in play, and have those come and go whose ground does. In every step, before the clock |
| `Where` | Where is its driver at this moment? The roster asks for that |
| `TryAgain` | This gate is open now, or this tree is gone |
| `LiesAcross` | This lies across its way from now on, and it gets so far |
| `Pushed` | It was pushed, and stands here now |
| `SetSpeed` | Its speed is different from now on |
| `End` | This one journey is over here and now, without touching any other |
| `BackToTheRoad` | Everyone back to the road, for hours are about to pass |
| `Read`, `Restore` | For a save |

| What it is asked or told (`IJourneyRules`) | |
| --- | --- |
| `MayPass` | May it pass this gate? |
| `Roll` | Roll it from here to there, straight ahead. Did it get there, or what stopped it? |
| `StaysInTheWay` | Does that stay in the way when nobody is near? |
| `WayBack` | Is there a way back to the road from here? |
| `TakesOver` | Who takes over, and how long does that take? |
| `Came`, `Went` | It has a body now, or none any more |
| `Arrived`, `Ended` | It is at the end of its road, or stands here with nobody to lead it |

A game puts it together like this:

```csharp
// On the clock's list. The gates come before the journeys, and whoever is near is there again after a jump in time.
new Steady("people", stretch => { if (stretch.Doing is null) roster.Lived(stretch.To); else roster.Pass(stretch.To); }),
new Due("the gate is shut", () => gate.Shuts, _ => gate.Shut()),
new Due("journeys", () => journeys.NextAt, journeys.SettleAt),
new AtAStop("everyone", _ => { roster.Place(); journeys.Step(0); }),

// In every step of play.
journeys.Step(seconds, clock.Pace);
clock.Step(seconds);
roster.Step(clock.Now);

// Before hours pass at once.
journeys.BackToTheRoad();
```

**One thing changes in the roster.** `IRosterRules.Directed` is also given the moment it is asked about, by the time of whoever was asked for first. Otherwise a guard who died on the second day would lie where the wagon is on the tenth. Neither game answers that question today, so neither has to change anything yet.

## What Crossroads has to show

**The scene:** a road that goes 28 metres east, 28 north and 28 east. A gate stands at the second bend, 56 metres along, and a store at the end. There is a wagon with fourteen grain, a driver who walks in front of it and two guards who walk behind, and you with a pack, a sword and a bow. What is further from you than about 20 metres counts as far away, so the wagon can come into play and leave it twice on one short road. The page beside the view says how far it has come, and whether it is in play.

| | What happens | What comes out |
| --- | --- | --- |
| 1 | Nobody interferes | It passes the gate at 40 seconds, and 14 arrive at 60 |
| 2 | You take six on the way | 8 arrive at 60 |
| 3 | You take six, and the driver is killed after 20 seconds | A guard needs 10 seconds to take over, and 8 arrive at 70. With no guards it stands 28 metres along, and the 8 are there for whoever searches it |
| 4 | You take six, and the store has room for three | 3 are in the store and 5 stay on the wagon. Coming back later changes neither |
| 5 | The gate shuts at 40, and opens at 100 | The gate wins. It waits, and arrives at 120 |
| 6 | The gate shuts at 40.001 | The wagon wins. It arrives at 60, and the gate closes behind it |
| 7 | Something solid stands a centimetre short of the gate from before 40 until 45 | It passes just after 45, and arrives just after 65 |
| 8 | It is pushed 10 metres east when it has come 50 | The last leg is only 6 metres away then, but that is behind the gate. It goes the 10 metres back to its own leg, and arrives at 67.14. So it does if you are gone in the very step in which you pushed it |
| 9 | It is pushed back round the first bend, from 30 metres along to 26 | It arrives at 62.86 |
| 10 | One guard finds no room | They come later, and are only ever in one place. It arrives at 60 |
| 11 | You lie down beside the wagon | It arrives at 60, while you sleep |
| 12 | The driver has a wound and dies of it unseen after 20 seconds | As in 3, and the driver lies 28 metres along, whenever somebody first looks |

- **1, 5 and 6** are tried with nobody watching, with somebody watching all the way, and with only the middle third watched, all three at pace 1 and at pace 30. There the gate shuts at 1,200 and at 1,201.
- **Every case** is tried with one jump in time where nobody has to be near, in pieces cut at random, and with a save in the middle. In 8 the save is halfway back to the road. In 3 the driver is killed once before your eyes and once far away.
- **Without a scene:** a road that runs beneath a bridge of its own. While the wagon is far away, where it is can be told without asking for any ground. Then the scene's origin moves, and the wagon comes into play on the real floor below the bridge, which lies a little higher than the line.

You can play the scene in the window and in words. All of it runs in the normal check.

**What it costs.** The clock looks at one number, however many journeys there are. Each step also asks for each wagon that has no body whether there is ground by it now. For a thousand of them that took 0.08 milliseconds on a very busy machine, and 0.09 with fifty of them in play. It takes no new memory.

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

1. **The journey also leads in play.** In the draft the real cart does, and its spot is read when it leaves. Here only what stops or pushes it changes the journey. Then being watched can't.
2. **A spot without room costs no time.** The draft lets it delay the wagon. At pace 30 two seconds of loading would cost it a minute.
3. **The guards have to be moved as well.** The first review said that sending the driver is enough. It isn't when the wagon comes into ground that is there already, nor when it goes back to its road and the ground stays.
4. **A wagon in play goes back to its road before hours pass.** The draft only has one that is far away while you sleep.
5. **A driver may have died before anybody noticed,** and that counts from when it happened.
6. **Length is measured flat,** and trails need heights added.
7. **The gate stands at the second bend,** so that case 8 also tests that nobody gets round it.

## Left out

- The gun, the battle, the gate of voxels, and powers that compete with each other. Those are later steps of the draft.
- A driver who goes down and gets up again on the way. The ledger only keeps what became of someone last, so the wagon goes on as if nothing had happened. In this scene people die or stay on their feet.
- Raiders. Nobody but you takes grain here.
- A wagon that is unloaded later, when the store has room again.
- How fast time runs in a game. That is Patch's to decide for his new one.
