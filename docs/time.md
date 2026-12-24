# Time

A proposal from the Worlds lead, 2026-12-24, for Patch to read. Nothing here is built, and neither game changes until he agrees. Two questions for him are at [the end](#for-patch-to-decide).

**The idea:** there is one clock and one way to move it. When hours pass at once, the clock goes to the next thing that is due, lets it happen, and goes on, until the hours are up or something wants the player.

A night's sleep, a journey, a prison sentence and an ordinary minute of play then all work the same way. Rusty Tales already does this, and several rules here come from [what it learned](https://github.com/FuzzySlipper/rusty-tales/blob/main/docs/migrations/time-in-due-order.md).

## Why

- **In Dagger, the size of the step changes what happens.** It has one clock and one good list of everything that follows it, about twenty things. But a rest goes minute by minute, a journey by ten minutes and a prison sentence in one go. Fourteen days in one go lift a hireling's mood once, not fourteen times.
- **In Wandering, there is no list.** Sleeping, camping and marching each tell the clock, hunger and tiredness by hand, in different orders. The rest notice later or never: rain that came and went while you slept leaves the ground dry, and a march through a storm neither wets nor chills you.
- **Both count time in too many ways:** steps, seconds, rounds, minutes, days. Whatever counts in steps doesn't notice that a night has passed.

## Two kinds of time

| Kind | What it is | Examples |
| --- | --- | --- |
| World time | The hours and days on the clock. It passes while you sleep | Hunger, healing, a poison, rent, weather, a shopkeeper's day |
| Play time | Seconds you play. A night's sleep doesn't touch it | A swing, a cooldown, a dodge, the moment of safety after you get up |

The test is simple: should it go on while you sleep? Nothing counts steps.

Both stand still when the world does: in a menu, in a conversation, or while the world waits for you to move. Music and the screens themselves go on.

## Four ways to follow time

Everything that cares about time picks one.

| Way | How it works | Examples |
| --- | --- | --- |
| Worked out | Follows from the time alone, so there is nothing to catch up | Sun, moon, seasons, opening hours, where a shopkeeper would be |
| Due | Names the moment it wants to be told | Rent runs out, a quest ends, a shop restocks, someone gets up again |
| Steady | Grows or fades, and is told how long has passed and in what conditions | Hunger, healing, wetness, snow, a herd recovering |
| Play time | Counts seconds of play and ignores the rest | A swing, a cooldown |

**It must not matter how the time is cut up.** Eight hours in one go, hour by hour or minute by minute end in the same world. That one rule catches most of the faults in the table below, and it can be tested for everything at once.

## How time passes

1. **Find the next moment that matters:** something due, or a change in conditions such as dawn, dusk or the weather turning.
2. **Go there.** Everything steady is told about that stretch, during which nothing changed.
3. **Let what is due happen,** with the clock reading that very moment. It may make something else due, even later the same night.
4. **If something wants the player, stop.** Otherwise go on.

Conditions that change bit by bit, such as a storm coming in, are read afresh at least every few minutes. The game says how often.

In ordinary play the same thing happens in tiny stretches, and mostly nothing is due.

## Seven rules

1. **One way to move the clock.** Play, sleeping, waiting, camping, journeys, lessons, prison and a developer's command all use it. None of them keeps a list of its own.
2. **One written order for things due at the same moment.** The game writes it in one place. It matters less than it does today, because few things share a moment.
3. **Anything can ask for the player:** an enemy, a message, a storm reaching a poor shelter, an empty stomach, death. The rest or journey stops there, says why and how much is left, and can be taken up again or given up. The game says what may interrupt what.
4. **Time inside time is added.** A lesson of three hours that begins during a journey takes three hours, and then the journey goes on.
5. **What is far away costs nothing until its moment comes.** People who are away are worked out when they next matter, as [actors](actors.md) says. If the game needs the exact moment, such as a caravan's arrival, it makes it due.
6. **The clock and what follows it are saved together.** Loading isn't time passing, and nothing in a save can be later than its clock.
7. **People are where they should be when you look.** They are told of each stretch as it passes. When the hours are up, everyone here is set where their day has taken them, before you see them.

## How it plays out

- **You sleep in a bare pass.** A storm comes at two, and you wake wet and cold with three hours of sleep. In a cave you would have slept through.
- **You sleep off a poison.** It ends at one in the morning, and from one on your wounds begin to heal. Neither waits for the morning.
- **You serve thirty days in prison.** The rent runs out on the ninth, the quest fails on the twelfth, and your hireling leaves when too many wages are owed. You hear about it in that order.
- **A wolf finds the camp at three.** The clock says three, and what was due at four hasn't happened. If you win, you can go back to sleep.
- **You open a menu in the middle of a fight.** Nothing moves, not even the time until your next blow.

## What each game would change

- **Dagger keeps its clock and its list.** What is on the list says when it next wants to be told, where it now works out what it missed. Prison, lessons and becoming a vampire go the same way as a night's rest. It keeps minutes as its rounds, and its choice to stop working out effects after two days if it wants that.
- **Wandering gains the list.** Sleeping, camping, marching and the inn become one request. Hunger, warmth, wetness, tiredness and the ground follow from it, so weather counts wherever you are. What counts steps today changes to world time or play time.
- **The games keep** the length of a day, the calendar and its names, what each hour costs or heals, what may interrupt, and how passing time looks on the screen.

## Fixes that must not be lost

Each becomes a test in Worlds before any game switches.

| What was fixed | Where |
| --- | --- |
| A long rest moves couriers and distant bands Sunday by Sunday, before each Sunday's news | Dagger #11055 |
| Distant bands meet the hazards of each day they travel, not of the last one | Dagger #11178 |
| Training inside a quest passes its time once, not two or three times | Dagger 3b8ce86cb |
| Attack cooldowns don't run out behind a menu | Dagger #10738 |
| City gates open in the morning after a night's rest | Dagger #10866 |
| The fade when you die goes on although the world stands still | Dagger #11462 |
| Waiting for the ground to load takes no time | Dagger #10885 |
| A save made at any moment can be loaded, whatever fraction of a second the clock holds | Dagger d5d9534ca |
| Rivers rise and fall while you travel on the map, and aren't started afresh on loading | Wandering #9878 |
| Carried food is eaten on a march and in a camp | Wandering #9469 |
| A forecast for a journey counts the storms that will arrive on the way | Wandering #9739 |
| Stopping a wait early doesn't count as having waited | Wandering #9902 |
| Running time fast for a test moves everything, not only the clock | Wandering #11666 |

What happens to people who slept or were away is in the table in [actors.md](actors.md).

## What Crossroads has to show

- **The same night three ways.** Eight hours in one go, by the hour and by the minute. Hunger, wounds, wet ground, rent and the shopkeeper come out the same.
- **A night that is broken.** The hunter comes at three. What was due before has happened, and nothing later has. You go back to sleep, and the rest of the night follows.
- **One thing leads to another.** A poison ends in the night, and healing starts from that moment.
- **Weather that came and went.** You sleep once in the open and once under a roof, through the same storm.
- **Time inside time.** A lesson during a journey, and a story that passes an hour during a night's sleep.
- **Nothing moves behind a menu,** including cooldowns.
- **A save in the middle of the night,** loaded and slept to the end, gives the same morning.

## What it should cost

A fortnight that passes at once, with a thousand things due and a hundred people here, should fit in a tenth of a second. That is a target; nothing has been measured. In ordinary play a step in which nothing is due should cost next to nothing.

## Left out

- **What an effect does,** and what a second dose does. That belongs with effects, which will stand on this.
- **How the weather is chosen.** Time only needs to know when it changes.
- **The journey itself:** the way, the pace and the stops.
- **A world that lives on its own while you are away,** such as wars and trade. It can use the same clock, but each game decides how much of it there is.

## For Patch to decide

1. **In Wandering, can something wake you, and does the night's weather count?** Today neither does, so a bare ridge is as good as a cave. Its own design wants the campsite to matter. *Suggested: yes to both.*
2. **Should Wandering let you wait an hour or two on foot, without lying down?** Dagger does. It comes almost free with this. *Suggested: yes.*
