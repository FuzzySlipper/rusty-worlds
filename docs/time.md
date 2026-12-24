# Time

Patch agreed on 2026-12-24 to try this in Crossroads. Both game leads have looked for holes in it, and what they found is worked in. Neither game changes until the trial works and Patch agrees to that too. What he has decided so far is at [the end](#what-patch-has-decided).

**The idea:** there is one clock and one way to move it. When hours pass at once, the clock goes to the next thing that is due, lets it happen, and goes on, until the hours are up or something wants the player.

A night's sleep, a journey, a prison sentence and an ordinary minute of play then all work the same way. Rusty Tales already does this, and several rules here come from [what it learned](https://github.com/FuzzySlipper/rusty-tales/blob/main/docs/migrations/time-in-due-order.md).

## Why

- **In Dagger, the size of the step changes what happens.** It has one clock and one good list of nearly everything that follows it, about twenty things. But a rest goes minute by minute, a journey by ten minutes and a prison sentence in one go. An illness that should kill you on the ninth day of thirty kills you on the thirtieth.
- **In Wandering, there is no such list for hours that pass at once.** Sleeping, marching and a detour each tell the clock, hunger and tiredness by hand, in different orders. Rivers, lying snow and the weather itself come out right. Wet ground doesn't: rain that came and went while you slept leaves it dry. And a march through a storm neither wets nor chills you.
- **Both count time in too many ways:** steps, seconds, rounds, minutes, days. What counts steps gets it wrong both ways in Wandering. A night's sleep doesn't grow anything back, and a long talk uses up the moment of safety after you get up.

## Two kinds of time

| Kind | What it is | Examples |
| --- | --- | --- |
| World time | The hours and days on the clock. It passes while you sleep | Hunger, healing, a poison, rent, weather, a shopkeeper's day |
| Play time | Seconds you play. A night's sleep doesn't touch it | A swing, a cooldown, a dodge, the moment of safety after you get up |

The test is simple: should it go on while you sleep? No rule of the game counts steps. How often it saves or looks for a path isn't time, and may.

Both stand still when the world does: in a menu, in a conversation, or while the world waits for you to move. Music and the screens themselves go on.

## Seven ways to follow time

Everything that cares about time picks one.

| Way | How it works | Examples |
| --- | --- | --- |
| Worked out | Follows from the time alone, so there is nothing to catch up | Sun, moon, seasons, a weather front, where a shopkeeper would be |
| Due | Names the moment it wants to be told | Rent runs out, a quest's deadline, a shop restocks, someone gets up again |
| Steady | Grows or fades evenly while conditions stay the same, and is told how long that was | Hunger, healing, wetness, a herd recovering |
| In steps | Goes by fixed moments of the clock, such as every hour | Daily wages, a roll for who may come, a chill that feeds on wetness |
| Looks again | Can't name a moment, because it waits for more than time. It is asked whenever something has happened, when the hours are up, and when the game says so, as when you arrive somewhere | A quest's tasks, an invitation that comes once you are outdoors |
| At the end | Happens once when the hours are up, however they were cut | Your skills rise, today's holiday is announced, a quest goes on after its lesson |
| Play time | Counts seconds of play and ignores the rest | A swing, a cooldown |

**It must not matter how the time is cut up.** Eight hours in one go, hour by hour or minute by minute end in the same world. That one rule catches most of the faults in the table below, and it can be tested for everything at once.

**So whatever goes in steps does so at fixed moments of the clock,** such as on the hour, and never counted from when you lay down. Wandering's rivers already work like that. It also suits Dagger's bands on the road, which move by the quarter day.

**Steps are also for what feeds on something else that is growing.** A chill depends on how wet you are, and that changes all the time. Told of a long stretch it would come out differently than told of many short ones.

**What is earned is counted by how long you did it.** Dagger heals you for each whole hour of rest. The time rested is itself something that grows, and each whole hour of it is due.

## How time passes

1. **Find the next moment that matters:** something due, a change in conditions such as dawn or the weather turning, or the next fixed moment.
2. **Go there.** Everything steady is told about that stretch, during which nothing changed: the weather, the light, the shelter, and what you are doing. Resting, marching, riding along and sitting in a cell tire you differently.
3. **Let what is due happen,** with the clock reading that very moment. It may make something else due, even later the same night. Then ask whatever looks again.
4. **If something wants the player, stop.** Otherwise go on.

In ordinary play the same thing happens in tiny stretches, and mostly nothing is due. A journey you watch on the map does too, a little each frame at whatever speed the map runs. It has a beginning and an end like a night's sleep, so what happens at the end still happens once.

## Seven rules

1. **One way to move the clock.** Play, sleeping, waiting, camping, journeys, lessons and prison all use it. None of them keeps a list of its own. A developer can pass hours the same way, or run the world fast, which is ordinary play sped up, with everyone really walking.
2. **One written order for things due at the same moment.** The game writes it in one place. In Dagger, for example, blessings end first, the weather comes before the light, and a quest's deadline comes before its tasks.
3. **Anything can ask for the player:** an enemy, a message, a storm reaching a poor shelter, an empty stomach, death. The rest or journey stops there, everyone here is set where they are by now, and it says why it stopped and how much is left. It goes on only if it is taken up again. If you do something else instead, the game gives it up. The game says what may interrupt what. In a cell it may be nothing but death. What only happens in play today, such as guards noticing a wanted player, doesn't start happening in your sleep unless the game asks for it.
4. **Time inside time is added.** A lesson of three hours that begins during a journey takes three hours, and then the journey goes on.
5. **What is far away or slow is worked out when it matters.** People who are away are worked out when you meet them, as [actors](actors.md) says. Snow and rivers may be worked out on the side and catch up when someone looks. Each knows how far it has got. If the game needs the exact moment, such as a caravan's arrival, it makes it due.
6. **Everything saved says what time it had reached.** A game may save its parts a few seconds apart, as Wandering does so that you don't feel it. On loading, the clock starts at the latest of them and the others catch up. Apart from that, loading isn't time passing.
7. **People are where they should be when you look.** They are told of each stretch as it passes. When the hours are up, or something stops them, everyone here is set where their day has taken them, before you see them.

## How it plays out

- **You sleep in a bare pass.** A storm comes at two, and you wake wet and cold with three hours of sleep. In a cave you would have slept through.
- **You sleep off a poison.** It ends at one in the morning, and from one on your wounds begin to heal. Neither waits for the morning.
- **You serve thirty days in prison.** The rent runs out on the ninth, the quest fails on the twelfth, and your hireling leaves when too many wages are owed. You hear about it in that order.
- **A wolf finds the camp at three.** The clock says three, and what was due at four hasn't happened. If you win, you can go back to sleep. Whether that is for the hours you had left or until morning is up to the game: Dagger counts hours, Wandering sleeps until morning.
- **You open a menu in the middle of a fight.** Nothing moves, not even the time until your next blow.

## What each game would change

- **Dagger keeps its clock and its list.** What is on the list says when it next wants to be told, where it now works out what it missed. Prison, lessons and becoming a vampire go day by day like everything else, which [you would notice](#what-patch-has-decided). It keeps minutes as its rounds, and its choice to stop working out effects after two days, which saves time but also stops a curse from hurting.
- **Wandering gains the list.** Sleeping, camping, marching, detours and the inn all use it. Hunger, warmth, wetness, tiredness and the ground follow from it, so weather counts wherever you are. Its map journey keeps running before your eyes at one, two or four times the speed. Pods, seals and the workings of a ruin change to world time, so they go on while you sleep.
- **The games keep** the length of a day, the calendar and its names, what each hour costs or heals, what may interrupt, and how passing time looks on the screen.

## Fixes that must not be lost

Each becomes a test in Worlds before any game switches.

| What was fixed | Where |
| --- | --- |
| A long rest moves couriers and distant bands Sunday by Sunday, before each Sunday's news | Dagger #11055 |
| Distant bands meet the hazards of each day they travel, not of the last one | Dagger #11178 |
| Training inside a quest passes its time once, not two or three times | Dagger 3b8ce86cb |
| A quest's deadline that falls due while that quest is acting waits its turn | Dagger 3b8ce86cb |
| A journey over three holidays announces only the one it ends on | Dagger #9910 |
| Attack cooldowns don't run out behind a menu | Dagger #10738 |
| Time on the map stands still while anything else holds the world | Dagger #10935 |
| A halt on the map doesn't tire you, and a camp rests you | Dagger 5171ad638 |
| City gates open in the morning after a night's rest | Dagger #10866 |
| After a rest or an arrival, people are where the hour puts them | Dagger #11108 |
| The fade when you die goes on although the world stands still | Dagger #11462 |
| Waiting for the ground to load takes no time | Dagger #10885 |
| A save made at any moment can be loaded, whatever fraction of a second the clock holds | Dagger d5d9534ca |
| Rivers rise and fall while you travel on the map, and aren't started afresh on loading | Wandering #9878 |
| Carried food is eaten on a march and in a camp | Wandering #9469 |
| Every way of resting also rests you from the march | Wandering #9553 |
| The weather shown is the weather now, also with the map open | Wandering #9738 |
| A forecast for a journey counts the storms that will arrive on the way | Wandering #9739 |
| After waiting out a wind, for however long, the wind is judged again | Wandering #9902 |
| New snow is worked out a little at a time, so walking on doesn't stall | Wandering #10068 |
| Talking in a town takes no time | Wandering #11405 |
| Running time fast for a test moves everything, and people walk | Wandering #11666 |

What happens to people who slept or were away is in the table in [actors.md](actors.md).

## What Crossroads has to show

- **The same night three ways.** Eight hours in one go, by the hour and by the minute. Hunger, wounds, wet ground, rent and the shopkeeper come out the same.
- **The same journey two ways.** In one go, and in a thousand small pieces while you watch. It ends the same, and what happens at the end happens once.
- **A night that is broken.** The hunter comes at three. What was due before has happened, and nothing later has. You go back to sleep, and the rest of the night follows.
- **One thing leads to another.** A poison ends in the night, and healing starts from that moment.
- **Weather that came and went.** You sleep once in the open and once under a roof, through the same storm.
- **Time inside time.** A lesson during a journey, and a story that passes an hour during a night's sleep.
- **Nothing moves behind a menu,** including cooldowns.
- **A save in the middle of the night,** loaded and slept to the end, gives the same morning. So does one whose parts were saved a few seconds apart.

## What it should cost

A fortnight that passes at once, with a thousand things due and a hundred people here, should fit in a tenth of a second. That is a target; nothing has been measured. In ordinary play a step in which nothing is due should cost next to nothing.

## Left out

- **What an effect does,** and what a second dose does. That belongs with effects, which will stand on this.
- **How the weather is chosen.** Time only needs to know when it changes.
- **The journey itself:** the way, the pace and the stops.
- **A world that lives on its own while you are away,** such as wars and trade. It can use the same clock, but each game decides how much of it there is.

## What Patch has decided

On 2026-12-24:

1. **In Wandering, something can wake you at night, and the night's weather counts.** Today only the start is checked: no enemy near, and night. After that a bare ridge is as good as a cave.
2. **Wandering lets you wait an hour or two on foot,** without lying down. Dagger does already.
3. **In Dagger, a month in prison goes by day by day.** An illness can kill you on its ninth day, a werewolf changes in the cell at the full moon, and a quest can move on without you. The game can still spare you any of them.

These say what the games do once they switch. That still needs his yes for each game.
