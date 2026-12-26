# Time

Patch agreed on 2026-12-24 to try this in Crossroads. Both game leads looked for holes in it first. The trial is built (#12446, #12452), and this page now says what it taught. Neither game changes until Patch agrees to that too. What he has decided so far is at [the end](#what-patch-has-decided).

**The idea:** there is one clock and one way to move it. When hours pass at once, the clock goes to the next thing that is due, lets it happen, and goes on, until the hours are up or something wants the player.

A night's sleep, a journey, a prison sentence and an ordinary minute of play then all work the same way. Rusty Tales already does this, and several rules here come from [what it learned](https://github.com/FuzzySlipper/rusty-tales/blob/main/docs/migrations/time-in-due-order.md).

## Why

- **In Dagger, the size of the step changes what happens.** It has one clock and one good list of nearly everything that follows it, about twenty things. But a rest goes minute by minute, a journey by ten minutes and a prison sentence in one go. An illness that should kill you on the ninth day of thirty kills you on the thirtieth.
- **In Wandering, there is no such list for hours that pass at once.** Sleeping, marching and a detour each tell the clock, hunger and tiredness by hand, in different orders. Rivers, lying snow and the weather itself come out right. Wet ground doesn't: rain that came and went while you slept leaves it dry. And a march through a storm neither wets nor chills you.
- **Both count time in too many ways:** steps, seconds, rounds, minutes, days. What counts steps gets it wrong both ways in Wandering. A night's sleep doesn't grow anything back, and a long talk uses up the moment of safety after you get up.

## Three kinds of time

| Kind | What it is | Examples |
| --- | --- | --- |
| Your time | The seconds in the room you are sitting in. It never stops | Screens, typing, turning the view, music |
| Play time | Seconds the world lives through. It moves only when the world does | A step, a swing, a fall, an arrow, a cooldown, an animation |
| World time | The hours and days on the clock. It goes along with play time, and passes at once while you sleep | Hunger, healing, a poison, rent, weather, a shopkeeper's day |

Two questions settle which one something needs. Should it go on in a menu? Then it is your time. Should it go on while you sleep? Then it is world time. Everything else is play time.

No rule of the game reads your time, and none counts steps. How often it saves or looks for a path isn't time, and may.

## Does the world move?

**One place answers that, and nobody else asks.** Nothing in the game checks whether the pack is open or the game is paused. It is told how much time has passed, or it isn't told anything. Whoever refuses something because the world is held asks that one place for the reason, and never does the thing in another way instead.

The answer comes from three short lists. Each part of the game adds its own line once:

| List | Lines on it | What it means |
| --- | --- | --- |
| Holds the world | A question, ground still loading, the pause key, [the line you type in](playing-in-words.md#the-line-in-the-window) | The world stands still, whatever else is going on |
| Takes time | Walking, a swing until you can act again, a fall, your arrow until it lands, a door opening | Something you did is under way, until it says it is done |
| Changes the speed | The slowed instant of a heavy blow | Play time goes slower than your own |

**A line that takes time also says whether you can do something else meanwhile.** You can while you walk, fall or have an arrow in the air. You can't in the middle of a swing. A waiting world goes on for both, but "until you can act again" waits only for the second kind.

**Running the world fast isn't on the list.** It is several ordinary steps where there would be one, never longer ones. Then everything still happens step by step and people really walk.

**A screen has one line of its own, with one of three values.** The game chooses it in one place, and nothing else changes with it:

| While the screen is open | What it means | For example |
| --- | --- | --- |
| The world goes on | As it would without the screen | A pack with a wolf about |
| It waits | It stands still while you look, sort and read. What takes time lets that time pass, behind the open screen, and then it waits again | A pack in peace |
| It is held | No time passes at all, and what takes time is refused with the reason | The options menu, the title |

With two screens open the stricter one counts.

**A deed is the same wherever you ask for it.** A bandage put on in play, from an open pack or in a pause begins the same way, takes as long, and is broken off by the same things. A blow that was already coming can land meanwhile. So there is nothing to gain by stopping the world first.

**The world either runs or waits.** That is one setting, and a player may choose it too.

- **It runs:** it goes on by itself unless something holds it.
- **It waits:** it stands still until you do something that takes time. That time passes by itself, and then the world stands still again, as in the game Superhot. You think for as long as you like, and never have to stop or start anything.

It works the same in both:

- **You can always look.** The view turns, screens open and you can read, while a wolf hangs in mid-leap.
- **You can let time pass by hand:** one step, half a second, until you can act again, or until something happens. That works while paused too, but not behind a menu or while ground is loading.
- **A pause goes by the same idea.** What the game still allows in it, such as eating from your pack, lets its own time pass, and then it is paused again. What you were at before the pause stays where it was. The pause key pressed meanwhile stops that as well.
- **An action says once how long it takes,** beside its name. Taking none is an answer too.
- **What can't be taken back runs to its end.** A swing that has begun is finished, even if you are hit halfway. Walking can stop at any moment.
- **Only what you do keeps a waiting world going.** An enemy's swing doesn't, or a fight would never wait.
- **Thinking costs nothing.** Cooldowns, hunger and breath stand still with the rest.
- **It always goes in whole steps of the same length,** so the same deeds give the same world.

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

**What is steady can't ask for the player.** It hears about a stretch afterwards, so it doesn't know at which moment something was reached. An empty stomach, a whole hour of rest or an arrival is a line of its own, as due.

**Many things of one kind need only one line.** A thousand rents can be one line that names the earliest. Something needs its own line only if it needs its own place in the order.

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

A rest or a journey may have no length: a march until you arrive, or a rest until you are whole. Then something on the list has to be able to end it. If nothing can, the clock says so by name and doesn't go on for ever.

## Seven rules

1. **One way to move the clock.** Play, sleeping, waiting, camping, journeys, lessons and prison all use it. None of them keeps a list of its own. A developer can pass hours the same way, or run the world fast, which is ordinary play sped up, with everyone really walking.
2. **One written order for things due at the same moment.** The game writes it in one place. In Dagger, for example, blessings end first, the weather comes before the light, and a quest's deadline comes before its tasks.
3. **Anything can ask for the player** while hours pass: an enemy, a message, a storm reaching a poor shelter, an empty stomach, death. The rest or journey stops there, everyone here is set where they are by now, and it says why it stopped and how much is left. It goes on only if it is taken up again. If you do something else instead, the game gives it up. The game says what may interrupt what. In a cell it may be nothing but death. What only happens in play today, such as guards noticing a wanted player, doesn't start happening in your sleep unless the game asks for it.
4. **Time inside time is added.** A lesson of three hours that begins during a journey takes three hours, and then the journey goes on.
5. **What is far away or slow is worked out when it matters.** People who are away are worked out when you meet them, as [actors](actors.md) says. Snow and rivers may be worked out on the side and catch up when someone looks. Each knows how far it has got. If the game needs the exact moment, such as a caravan's arrival, it makes it due.
6. **Everything saved says what time it had reached.** A game may save its parts a few seconds apart, as Wandering does so that you don't feel it. On loading, the clock starts at the latest of them and the others catch up. What a part missed then happens at its own moment, not at the latest one. Things that change one another, such as a poison and the wounds it keeps from healing, are saved in one part. So only what nothing else depends on, such as wet ground, may be saved apart. Apart from that, loading isn't time passing.
7. **People are where they should be when you look.** They are told of each stretch as it passes. When the hours are up, or something stops them, everyone here is set where their day has taken them, before you see them. Whoever was sent to you, such as the wolf that woke you, is there at that moment too, and not a step later. A waiting world takes no step until you act.

## How it plays out

- **You sleep in a bare pass.** A storm comes at two, and you wake wet and cold with three hours of sleep. In a cave you would have slept through.
- **You sleep off a poison.** It ends at one in the morning, and from one on your wounds begin to heal. Neither waits for the morning.
- **You serve thirty days in prison.** The rent runs out on the ninth, the quest fails on the twelfth, and your hireling leaves when too many wages are owed. You hear about it in that order.
- **A wolf finds the camp at three.** The clock says three, and what was due at four hasn't happened. If you win, you can go back to sleep. Whether that is for the hours you had left or until morning is up to the game: Dagger counts hours, Wandering sleeps until morning.
- **You open a menu in the middle of a fight.** Nothing moves, not even the time until your next blow.
- **You fight with the world waiting.** Two wolves close in while you swing, and hang there while you look round. You step back, and they come on for just as long as your step takes.

## What each game would change

- **Dagger already lets a player choose a waiting world.** One place decides it, but that place knows eleven screens and questions by name and goes through them again to say why the world is still. Each would add its own line instead.
- **Dagger keeps its clock and its list.** What is on the list says when it next wants to be told, where it now works out what it missed. Prison, lessons and becoming a vampire go day by day like everything else, which [you would notice](#what-patch-has-decided). It keeps minutes as its rounds. It no longer stops working out effects after two days: Patch decided that what is on your body goes on through a whole month in prison, as [effects](effects.md#what-patch-has-decided) has it. What follows a lesson inside a quest moves to the end of the lesson. Healing goes by time rested, so two minutes across the hour no longer count as an hour.
- **Wandering gains a world that can wait.** Today more than a dozen of its files ask for themselves whether the game is paused or the map or a town is open.
- **Wandering gains the list.** Sleeping, camping, marching, detours and the inn all use it. Hunger, warmth, wetness, tiredness and the ground follow from it, so weather counts wherever you are. Its map journey keeps running before your eyes at one, two or four times the speed. Pods, seals and the workings of a ruin change to world time, so they go on while you sleep. What may happen on a march is rolled at fixed moments, where it now goes by the length of each frame, so that watching a march can't change it. Its save has to keep hunger, wounds and the pack in one part. How it divides them today hasn't been checked.
- **The games keep** the length of a day, the calendar and its names, what each hour costs or heals, what may interrupt, and how passing time looks on the screen.

## Fixes that must not be lost

Each is now a test in Worlds or Crossroads, except the fade when you die. That counts your own seconds, which the clock has no part in, so the test there is that the view still turns while the world stands still. Which test holds which row is in #12446.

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

All of this is tested. "The same" means equal to the last digit for whatever is worked out from when it last changed, and equal to a millionth for health, which is added up piece by piece. A night is also cut and saved at random moments with everything the village has in it. The village has been played in its window, running and waiting, with a night broken by a wolf and a journey watched on the way. The inn, its storyteller and the errand haven't been. Nights aren't drawn darker than days and rain isn't drawn, so both are told in words only.

- **The same night three ways.** Eight hours in one go, by the hour and by the minute. Hunger, wounds, wet ground, rent and the shopkeeper come out the same.
- **The same journey two ways.** In one go, and in a thousand small pieces while you watch. It ends the same, and what happens at the end happens once.
- **A night that is broken.** The hunter comes at three. What was due before has happened, and nothing later has. You go back to sleep, and the rest of the night follows.
- **One thing leads to another.** A poison ends in the night, and healing starts from that moment.
- **Weather that came and went.** You sleep once in the open and once under a roof, through the same storm.
- **Time inside time.** A lesson during a journey, and a story that passes an hour during a night's sleep.
- **Nothing moves behind a menu,** including cooldowns.
- **The world waits.** However long you stand and look, nothing changes. A swing passes exactly its own time, and walking only as long as you walk.
- **Running or waiting, the same deeds at the same moments of play** end in the same world.
- **By hand.** A second in one go and in sixty steps comes to the same.
- **A new screen stops the world with one line,** and nothing else in the game changes.
- **A save in the middle of the night,** loaded and slept to the end, gives the same morning. So does one whose parts were saved a few seconds apart.

## What it should cost

A fortnight that passes at once, with a thousand things due and a hundred people here, should fit in a tenth of a second. In ordinary play a step in which nothing is due should cost next to nothing.

Measured on 2026-12-24 on a nearly idle machine, with 20 tries in each of five runs, this is what it took at the median, from the fastest run to the slowest:

| What passes at once | With a hundred people here | With nobody here |
| --- | --- | --- |
| A fortnight, with a thousand things due | 26 to 27 ms | 12 ms |
| A month in which something happens every minute | 480 to 536 ms | 7 to 8 ms |

So the fortnight takes about a quarter of the time it may. The month by the minute shows what to avoid: each of its 43,200 stops brings all hundred people up to date, and the slowest try took 640 ms. What changes steadily should be worked out over the whole stretch, not minute by minute. What an ordinary step costs hasn't been measured.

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
4. **A world that waits for you is central to how time works,** and not a pause added on top. What stops or moves the world is decided in one place. An action that takes time lets that time pass by itself. You can also pass time by hand, look around while the world stands still, and use every screen.

The first three say what the games do once they switch. That still needs his yes for each game.
