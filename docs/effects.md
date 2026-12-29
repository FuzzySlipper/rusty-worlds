# Effects, and what hours do to a body

Patch agreed on 2026-12-25 to try this in Crossroads. The trial is built (#12732), and this page now says what it taught. Neither game changes until he agrees to that too. What he has decided so far is at [the end](#what-patch-has-decided). The code is in `RustyWorlds.Living`.

**The idea:** a body lives through time in one way. A step of play, a night's sleep, a march and ten days while you are elsewhere all go through the same rules. They are told how long it was and what held meanwhile. Whatever changes a body for a while is an effect, and anyone can carry one.

This stands on [the clock](time.md) and on [actors](actors.md). Resting, hunger, cold, stamina and tiredness, breath, and skills that improve with use stand on it in turn.

## Why

- **Wandering forgets the weather when hours pass at once.** Sleep and marches use the rules of play, but neither ever wets or chills you. You sleep in the rain and stay dry, and wet clothes dry as slowly in an inn as in the open.
- **Short effects stand still while hours pass.** In Wandering, numbness that lasts ten seconds is still there after a night's sleep.
- **Harm that says what time it is can say it wrong.** After your first defeat in a session of Wandering, a storm or an accident on the march, and hunger while you marched or slept, said that they hurt you and didn't. They gave the time as zero, and that fell within the moment of safety after you get up. Wandering has mended that since (#12608).
- **Dagger times its effects in three ways:** by rounds, by days, and by the date they end. When more than two days pass in one go, as in prison, it counts only two. What hurts by the minute then does so for two days of a month, and an effect with three days left still has one.
- **Much of it belongs to the player alone.** In Wandering every effect does, and so do hunger, cold and breath. In Dagger stamina and breath do, while its spells and poisons work on anyone.

## Hours slept and hours lived

**The same hours under the same conditions do the same to you, however they pass.**

So nothing works out "a night's sleep". The rules of the body are told of a stretch of time: how long it was, what you were doing, and what the shelter, the weather and the water were. A step of play is one short stretch. A night is several, because the clock already stops wherever something changes: the rain begins, a poison ends, your stomach is empty.

**Light is such a condition, like rain.** It holds for a stretch, not for its end. So the clock also stops at dawn, at dusk and when the moon turns full, for anyone whom that harms, heals or changes. Where they are counts as well: whoever sits in a cell is indoors.

A harm that acts every minute doesn't need that stop. Each of its times knows its own hour, so a month at once counts the daylight of thirty days and none of the nights, also for someone who was away.

Where the result still differs, this is why:

| What differs | Why |
| --- | --- |
| You do other things | Asleep you don't run, climb or fight. Each game sets its rates for sleeping, marching, waiting and sitting in a cell. A rate belongs to what you do, never to how the time passes. |
| The same road takes different hours | On easy ground, Wandering's map covers 500 metres an hour and your own feet 350. So the map costs less hunger for the same road. Walking tires you by the metre, the same both ways, and that stays. |
| People who are away | Nobody followed them, so the game says what held: at home, indoors, resting. It also says for each effect whether it runs on, waits or is over. Dagger lets effects wait on people you leave behind, and that stays. |
| Dagger's skills | They rise when a rest or a journey is over, by one point at most. That is Daggerfall's rule. It counts rests, not hours. |
| Dagger's worn magic items | They cast their spells anew once a rest or a journey is over, if six hours have gone by since the last time. That counts rests too. |
| The wear on those items | Every four minutes in play, every hour while you rest, and none in other hours that pass at once. It goes by what you do, only on a thing. |

### Two kinds of time on one body

- **What a body spends on its own motion is play time,** counted together with that motion: climbing, hanging on, struggling free, swinging, guarding, and holding your breath.
- **What wears off, comes back or follows the calendar is world time:** numbness, a mark, the moment of safety, getting stamina and breath back, hunger, wetness, healing.

In ordinary play that is the same. It differs when a game makes its day longer or shorter, and when hours pass at once.

- **How far a full bar carries you never depends on the length of the day.** Wandering checks that its towers have a rest within one full bar's climb. If climbing cost stamina by the hour, a longer day would break that, and nobody would be told.
- **While hours pass at once nobody climbs, fights or dives,** so only the second kind goes on.
- **Breath fits, if you can't lie down under water.** Time you let pass by hand is play time, so half a second costs half a second of air. But neither game's rules for resting ask about water today, and in Wandering a rest down there even fills your lungs. So no hours pass at once while your head is under.
- **A game may write either kind in seconds of play.** The clock turns the second kind into world time. Ten seconds in Wandering are twelve minutes of its day, so numbness is gone long before morning.
- **Tiredness stays as each game has it:** by the minute of the clock in Dagger, by the metre on foot in Wandering. What a swing adds comes with the swing.

### Harm that isn't done

Wandering's fault is gone since its player is hurt in Worlds' way (#12608). Three things keep it from coming back anywhere:

1. **Nobody who hurts or heals says what time it is.** There is one way to be hurt, and it has no place for a time.
2. **The moment of safety is an effect,** so the clock ends it. It also names what it holds off. I'd say blows and what a ruin's workings do to you, and not hunger, cold or a storm. Today it holds off everything. Creatures can still ask about it before they strike. The wait before you get up goes by the clock too.
3. **You are told of the health you really lost,** not of the harm that was meant.

### Wounds that heal while you are away

- **Healing is one rule, and the game says how fast this person mends just now.** In Wandering everyone but the player mends from nearly dead to whole in two days, as the actors plan has it. It counts from the wound, also while you watch. The player mends as today: fed, calm, out of a storm, and paying with food.
- **Hours away go in order.** Someone poisoned for two days and gone for ten gets worse for two and mends for eight.
- **What happens to them happens on its own day.** Say a poison brings someone down on the second day, and you come back on the tenth. They got up again long ago. Worlds can date a fall like that since #12602, if the game says how far it has got while it works out those days. Effects have to say it for every fall they cause. So whoever leads [a wagon](journeys.md) and dies of a poison on the road lies where the wagon was then, and it stopped there.
- **Being down for three hours is a moment on the clock,** so hours you sleep or march count. Nobody mends while they are down, and being hurt again doesn't start the three hours afresh.

## What an effect is

It says what it is, who carries it, who or what caused it, how strong it is, and how long it lasts. It ends in one of three ways, whichever comes first:

| It lasts | Examples |
| --- | --- |
| For a time | A potion, numbness, a blessing |
| As long as something holds | A ring you wear, a fire you stand in, a creature that has seized you |
| Until something happens | Water washes it off, a cure, a shield that has soaked up all it can |

- **It may begin later,** as Dagger's poisons do.
- **What it changes is undone, and what it harms stays harmed.** When a drug wears off, exactly what it added is taken away again, also after loading a save. The health a poison took stays lost.
- **It may act at fixed moments,** such as every minute or every day. The game says whether it also acts at once, and whether that counts as the first time. In Dagger it does, so its short effects stay exactly as long as they are, paralysis above all.
- **Its strength may change while it runs.** Healing takes off a part, and what is left of the healing goes on to the next one. A shield loses what it soaks up. A rule of the game may raise or lower it, as a werewolf's hunger grows until an innocent dies.
- **Its end is a moment on the clock.** Whatever waited for it, such as healing, begins right then.
- **It says why it ended:** it ran out, was cured, was washed off or was replaced, its cause is gone, or its carrier fell or changed.
- **A save keeps the moment it ends.** Loading carries on from there and applies nothing a second time.
- **When its carrier falls, dies, changes shape or is left behind,** the game says for each effect whether it stays, waits or ends. No time passes for the dead: what stays on a body is as it was when they died, like the poison in a deer's meat.
- **A thing can have such a time too.** When a creature in Wandering drinks your lantern dark, that sits on the lantern and not on you. It goes by the same clock, so the lantern is lit again after a sleep. Today its dark time stands still while you sleep.

### A second dose

The game says what counts as the same effect. In Dagger, a potion and a spell that do the same don't. If it isn't the same, both work side by side.

If it is, the game chooses twice, once for the time and once for the strength: **keep the longer or stronger, add, start again, replace, or do nothing.** Added strength can have a limit, which the game sets.

| Second dose of | Time | Strength |
| --- | --- | --- |
| Numbness in Wandering | The longer | Stays |
| The spore mark in Wandering | Starts again | Stays |
| A poison in Dagger | The longer | The longer one's. What the other did stays |
| A light spell in Dagger | Adds | Stays |
| A shield in Dagger | Adds | Adds, up to what the first one began with |
| A spell in Dagger that drains strength | Until it is healed | Adds, but never takes the last point |
| A temple's blessing in Dagger | Replaced | Replaced |
| An infection in Dagger you already have | Nothing | Nothing |

**The game may decide this before anybody gets to resist.** In Dagger, whoever already carries the spell gets no saving throw against more of it.

## What a body has

These rise and fall with the clock. Anyone can have them, and someone without one doesn't need it: a ghost doesn't breathe.

| | What Worlds counts | Dagger | Wandering |
| --- | --- | --- | --- |
| **Hunger** | A stomach that empties, and meals | You never starve. A tavern meal heals, once in four hours | A full stomach lasts a day and a half. Starving never takes your last point of health |
| **Wet and cold** | How wet and how chilled you are. What shelters you and what clothes keep off is each game's own for now | Nothing yet | Both make you hungrier, and nothing heals in weather that wounds |
| **Breath** | Air that runs out and comes back | About eight seconds, then you drown | Twenty seconds, then it hurts until you come up |
| **Stamina** | A short bar that deeds use up. It comes back after a quiet moment | Swings, kicks and guarding | Climbing, hanging on, and struggling free. Fighting is free. So is sprinting, which costs food instead: you hunger twice as fast. But you can't sprint while numb or exhausted |
| **Tiredness** | A slow one that only rest takes away, or whatever else the game allows | Every minute costs some, by what you do. At the end you collapse | Marching and walking. At the end you are slower and meet more trouble |

- **Every cost is the game's, down to nothing,** as Patch asked.
- **Stamina and tiredness are two things.** The game may let one press on the other. In Dagger a tired fighter has a smaller bar that fills more slowly.
- **You are told when a mark is reached,** such as hungry, freezing or exhausted. You are told once, and again only after it has got better in between.
- **An empty stomach, freezing and collapse can stop a rest or a journey,** if the game says so.

## One list of what is on you

Effects and the marks above go into one list, for anyone, each with its strength and the time it has left. The game gives them names, pictures and words. Wandering's planned icons and character sheet (#11091) can read this list, and so can Dagger's spell icons.

## Skills that improve with use

Worlds counts uses. Whatever let the deed happen reports it: who did it, which skill, against whom. The game says what a use is worth, which may be nothing, how often it can count, and when a skill rises.

**Hours don't earn anything by themselves, only what you did in them.** Running for a minute in Dagger counts once, however the minute is cut up.

Wandering hasn't decided how its characters grow. Dagger's counting can move without waiting for that.

## What stays each game's

All numbers, names, pictures and words, and these, which each game builds on the above:

| | What it can be built from |
| --- | --- |
| Diseases | An effect that acts once a day until it is cured |
| Poisons | An effect that begins later and acts every minute. What it takes from your strength stays until you are cured |
| Potions | An effect in a bottle |
| Paid lessons | Three hours that pass, some tiredness, and a skill that rises by one |
| Wintering and breakthroughs | A long stretch with rates of its own, and something that happens when it is over. Their rules aren't settled |

## What the trial taught

- **Worlds looks ahead to the moment when something comes of it.** That is someone going down or getting up, a mark reached, an effect that ends, or a deed of the game's. The clock stops there and nowhere else. `Bodies.Next` covers everyone awake; when a game cares about particular people who are away (such as a bleeding post holder), `Bodies.NextFor(who)` visits them and returns their next moment — reckoning effects that wait or end while away, bounded by look-ahead so a long run may name an intermediate check-in — without scanning anyone else who is away. Ask again whenever harm, healing, an effect, what they do, or their presence changes.
- **Whatever a look ahead went by can change before it comes true.** Armour is taken off, a ring makes the bar longer, a roof is gone. So the game is asked again before time goes on, and Worlds looks ahead anew when an answer has changed. All the faults that reviews found in this were of that kind.
- **A stretch of time includes its last moment, for everyone.** Otherwise the last minute of a poison is worked out for whoever is looked at and not for whoever stands beside them.
- **The Engine keeps the amounts.** Food, wetness and stamina are its tracks, and what an effect adds to a number is its modifier. Worlds adds how fast an amount changes, which marks somebody is told of, and how long nothing comes back after a cost.
- **Worlds keeps its own list of effects.** The Engine's knows how they stack, but neither how long they last nor a strength that changes.
- **Hunger that costs health has to stand still while someone lies there beaten.** Otherwise it takes more than they mend, and they never get up. The game says so with one word.
- **Someone with other numbers has other gauges.** Whoever becomes a ghost under water stops choking at once, and what the choking brought about is over.
- **A longer bar that is half full is half full when it is short again.** That holds when a potion makes it longer, and in another shape.

## How it plays out

- **You march through cold rain.** You arrive wet and chilled, and hungrier for it, as if you had walked it yourself. If you make camp under a roof on the way, you begin to dry there.
- **You are numbed, and make camp.** After twelve minutes it is over. You wake with your stamina back.
- **You fall, get up and march on hungry.** Hunger costs you what it would have cost before you fell.
- **A deer you wounded runs off with your poison in it.** The game decides whether the poison goes with it. If it does, the deer gets worse until the poison ends, and mends from then on.
- **You drink a second potion of strength.** You are as strong as the game says two should make you. When the last one ends, you have exactly your own strength again.

## What each game would change

- **Dagger's effects are the starting point,** and most of what they do stays. Rounds become minutes of the clock. Diseases and blessings are timed like the rest.
- **In Dagger, what is on your body goes on through any stretch,** a month in prison too. Today it stops after two days.
- **In Dagger, healing and harm take turns, minute by minute.** Today all the healing a character does by nature comes first, much of it wasted on full health, and then all the harm. Some would survive what kills them today. In prison, where you begin with one point of health, it can go the other way.
- **In Dagger, light counts while it shines.** Today the game looks once, at the end of a stretch, and counts that for all of it. The full moon too: a werewolf changes only if the stretch ends under one.
- **In Dagger, stamina comes back by the clock.** Today any hours that pass fill it at once. You'd hardly notice.
- **Wandering's sleep and marches are told what the weather and the shelter are.** Numbness, the mark, being seized and the moment of safety become effects, which anyone can carry. Its save keeps them, which it doesn't today.
- **In Wandering, a storm on the march stops you from healing.** Today you can heal while it cuts you.
- **In Wandering, short rests add up to a full one.** Today six hours in one go take away all your tiredness, and three rests of two hours only about half.
- **In both games you can't rest under water.** Today the rules for resting don't ask.
- **In Wandering, a defeat ends numbness and the mark.** A note in its code says so, but it doesn't happen.
- **Wandering's extra hunger for marching in hard weather goes,** if wet and cold count there. They make you hungrier themselves, and it would count twice.

## Fixes that must not be lost

| What was fixed | Where |
| --- | --- |
| A second poison doesn't heal what the first one did, and a cure takes away both | Dagger c66e4f8b7 |
| A poison taken after loading rolls its own dice, not those of one already at work | Dagger 2e0a7b514 |
| What a poison took from your strength survives a save and is given back exactly | Dagger 6f28078ef |
| When a drug or poison changes your attributes, how tired you can get and how much magic you hold follow, and go back when it ends | Dagger c68499960, a9e4f9a45 |
| A blessing you paid for lasts its full time by the clock, also through a journey | Dagger 835bfe10a, e494a173e |
| Time inside a lesson or a quest is counted once | Dagger 3b8ce86cb |
| Tiredness goes away only by rest and magic | Dagger b3317ab45 |
| Stamina and tiredness are two things, and stamina keeps fractions | Dagger #10605 |
| A room rests you four times as well as a camp | Dagger #10606 |
| A halt on the map doesn't tire you, and a camp rests you | Dagger 5171ad638 |
| A gallop ends before the rider collapses | Dagger #10623 |
| A minute of swimming counts once for the skill, also over several steps | Dagger ae31f3b66 |
| Loading doesn't repeat what an effect does at the start | Dagger, `Start` and `Restore` in `DaggerfallEffectLifecycle.cs` |
| Healing an attribute mends what a spell drained, not what a poison or a disease took | Dagger, `Heal` in `DaggerfallAttributeDrainEffects.cs` |
| If water breathing ends under water, you begin with a full breath | Dagger, `Complete` in `DaggerfallSwimmingPolicy.cs` |
| On the travel map the sun harms you only under the open sky, not where you lodge | Dagger, `AdvancePassiveRounds` in `DaggerfallSession.Update.cs` |
| Carried food is eaten in a camp and on the march, and only missing food hurts | Wandering #9469 |
| Walking tires you as the map does, and every rest helps | Wandering #9553 |
| A roof shelters you after the rain too, and so does a tree's crown | Wandering #9741 |
| Nothing heals in weather that wounds | Wandering #9741 |
| Starving never takes the last point | Wandering #8603 |
| The same harm is told once, and told again after you had recovered | Wandering #11785 |
| A forecast for a march counts the night, your tiredness, your load and the weather | Wandering #9739 |
| Warm and waterproof clothes help, by three quarters at most | Wandering #11804 |
| Water washes the spore mark off at once, and a second cloud starts it again | Wandering #10971 |
| While numb you get no stamina back, not even by bracing yourself, and can't sprint or take hold. Taking hold needs a quarter of the bar, and a poor grip costs more | Wandering #10963, #10126, #11785 |
| After a defeat you come back dry, warm, with full lungs and at least half fed, so that you don't fall again at once | Wandering, `SurvivalRules.cs:232` |
| You can't rest while down or within 24 metres of an enemy that is awake, nor sleep until morning by day. The screen gives the same reason | Wandering #11783 |
| With your head under water you are soaked at once. Under cover you dry twice as fast, and cold weather chills you a quarter as much | Wandering #9741 |
| The gentle difficulty turns off starving, drowning and harm by weather | Wandering, `SurvivalRules.cs:109` |

## What Crossroads has to show

Each of these is a test in the default check now, some with people in Worlds who have nothing but a body, and the others in the village. Nobody climbs or dives in Crossroads, so the climb and holding one's breath are only shown in Worlds.

`scripts/play.sh here village` lets you try the rest by typing, and `scripts/play.sh watch` plays its scripts in an open window: `venom`, `breath` and `cell` in `words/scripts`. The keys do the same:

- **Venom:** the wolves on the moor bite whatever they fight. A dead one has venom on it, to smear on your weapons for the next wound you give.
- **Stamina and tiredness:** hold the key for a strike and let go, three times in a row, and you are out of breath. The way to the town tires you.
- **Daylight:** eat a dead deer's venison raw. From then on the sun takes your health, but not under the stall's awning, in a room at the inn, or at night.
- **The cell:** strike somebody of the village, then hold the key for things at the guard and give yourself up. A month goes by in six seconds.
- **The moment of safety:** after you get up, no blow does anything to you for five seconds.

- **The same hours cut three ways,** in one go, by the hour and step by step, with everything on this page on one body. It ends the same.
- **The same climb with a day twice as long.** A full bar carries you to the same height, and numbness written as ten seconds still lasts ten seconds of play.
- **The same march in the rain,** on the map and on foot for the same hours. You are equally wet, chilled and hungry.
- **The same hungry march before and after a defeat.** It costs the same health.
- **The same month in a cell,** let out once by day and once by night. Someone whom the sun harms comes out the same.
- **Each kind of second dose,** saved and loaded in the middle. In the end nothing is left over.
- **An animal, a guard and the player** carry the same poison and lose the same.
- **Someone poisoned and left behind,** once with the poison running on and once with it waiting. If it brings them down on the second day, they are up and mending when you return on the tenth. If it kills an animal, its herd has been recovering since that day.
- **Three rests of two hours** take away as much tiredness as one of six.
- **A guard with stamina,** who has to stop for breath in a fight, beside a raider without it.
- **Every cost set to nothing.** Nobody tires, hungers or chokes, and nothing breaks. Only the tests can set that, because the scene has no switch for it.
- **A game that adds a disease** without any change to Worlds.

## What it should cost

- **An ordinary step** with a hundred people who each carry three effects should cost next to nothing, and take no new memory.
- **A month with a poison acting every minute** should fit in a tenth of a second, also with a hundred people here. With something due every minute the clock's trial took five times as long, because each of its stops brings everyone up to date. So a poison doesn't stop the clock every minute. What its rounds do is worked out for a whole stretch in one go, and the clock stops only where something comes of it: someone goes down, a mark is reached, or the effect ends.

Measured on 2026-12-25 on a nearly idle machine, in five runs, this is what it took at the median, from the fastest run to the slowest:

| What | Took |
| --- | --- |
| A step, a hundred people with nothing on them | 0.041 to 0.044 ms |
| A step, a hundred people with three effects each | 0.046 to 0.054 ms |
| A step, a hundred people with three effects and five gauges each | 0.23 to 0.27 ms |
| A month, a poison in one person who is alone | 1.3 ms |
| A month, a poison in one of a hundred people | 4.4 to 4.7 ms |
| A month, a poison in each of a hundred people | 0.13 s |
| The same with a stronger poison, and each of them goes down about once a week | 0.55 to 0.61 s |

- **Both are as they should be.** No step took new memory, with gauges or without. A gauge costs more than an effect, because the game is asked in every step how fast it changes. All of it together takes less than two hundredths of the time a step has.
- **A month in which everybody is poisoned takes a little longer than a tenth of a second,** and half a second or more when they keep going down, because the clock stops for each fall and each getting up. It is here to show where the cost lies.
- **To measure it again,** run `CostTests` in Worlds. The test says how.

## Left out

- **How it looks and sounds.**
- **What warmth, shelter and weather are like at a spot.** That belongs with [places](places.md) and with the surroundings, which come later. Until then the game says.
- **Fighting:** what a blow does, and who resists what.
- **Catching fire.** The harm of standing in a fire can be built on this, and has its own place in the order.
- **A driver whom a poison only brings down.** They still hold the reins, as [journeys](journeys.md) has it, until a game wants more.

## Where it is today

Dagger at 732b4c874 and Wandering at 91f37394, both on their `worlds` branches. The leads of both have read this page.

| What | Dagger | Wandering |
| --- | --- | --- |
| Effects | `WorldRpg.Kit/Effects/ActiveEffectLifecycle.cs`, `Magic/DaggerfallEffectLifecycle.cs` | `Modules/Player/PlayerHazards.cs`, `SporeMark.cs`; the list you see: `PlayerStatusEffects.cs` |
| Poisons, diseases, blessings | `Afflictions/DaggerfallPoisonRuntime.cs`, `DaggerfallDiseasePolicy.cs`, `Economy/DaggerfallTempleBlessingEffects.cs` | None |
| Second doses | `TryAdmitIncumbent` in `DaggerfallEffectLifecycle.cs`; drains and shields: `Magic/DaggerfallAttributeDrainEffects.cs`, `DaggerfallAlterationEffects.cs` | `PlayerHazards.cs`, `SporeMark.cs` |
| Light and moon | `AdvancePassiveRounds` in `Session/DaggerfallSession.Update.cs`; `Afflictions/DaggerfallLycanthropy.cs` | None |
| Prison | `BeginCourt` and `ServePrison` in `Session/DaggerfallSession.Update.cs`; `Society/DaggerfallLaw.cs` | None |
| Worn magic items | `Magic/DaggerfallItemCastTriggers.cs` | None |
| Hours that pass | `Session/DaggerfallSession.Update.cs` (`AdvanceElapsedTime`, `AdvanceRounds`) | `Modules/Survival/SurvivalRules.cs` (`Rest`, `March`), `SurvivalModule.cs` |
| The two-day limit | `MaximumElapsedCatchupRounds` in `DaggerfallEffectLifecycle.cs` | None |
| Effects on people left behind | `SuspendTargets` in `Actors/DaggerfallActorRoster.cs` | None |
| A fall dated by its own day | In Worlds: `Reach` and `TimeOf` in `src/RustyWorlds/Actors/Roster.cs` | |
| How the player is hurt | In Dagger's own way | `TakeHit` in `Modules/Player/PlayerVitals.cs`, through Worlds' `Harm`. The moment of safety there still counts steps |
| Rest | `Condition/DaggerfallRestPolicy.cs`, `DaggerfallRestRecoveryModule.cs`; map camps: `Travel/DaggerfallExpedition.cs` | `SurvivalModule.cs` (`Sleep`), `MapTravel.cs` (`CampHere`), `Towns.cs` |
| Stamina | `Condition/DaggerfallPlayerStamina.cs`, `DaggerfallStaminaTuning.cs` | `Modules/Player/PlayerStamina.cs` |
| Tiredness | `Character/DaggerfallLocomotionPolicy.cs`; collapse: `Condition/DaggerfallPlayerCondition.cs` | `Modules/Travel/PartyTravel.cs` |
| Breath | `Character/DaggerfallSwimmingPolicy.cs` | `SurvivalRules.cs` |
| Skills | `WorldRpg.Kit/Progression/ProgressionState.cs`, `Character/DaggerfallSkillUseReactions.cs` | None |

Dagger's paths start in `src/WorldRpg.Rulesets.Daggerfall`, or in `src` for the Kit. Wandering's start in `src/CraftSurvive.Game`.

## What Patch has decided

On 2026-12-25, as suggested:

1. **In Dagger, what is on your body goes on through a whole month in prison,** and not only for two days. A spell with three days left when you go in is over when you come out. He had decided before that an illness can kill in there on its ninth day, and this is the same.
   - It hardly makes prison more dangerous. No poison lasts longer than a day, so the two days never cut one short. One that goes for your health kills nearly anyone there within minutes, today as well, because the court leaves you with one point of health until you are let out. The game could spare you that.
2. **In Wandering, a march wets and chills you as walking does.** He had decided it for nights. It makes bad weather on the map matter more, and warm clothes and shelter with it.
3. **In Wandering, short rests add up to a full one.** You can break off a rest to deal with a wolf and go on with it afterwards, or stop for an hour whenever it suits you, and lose nothing by it.
4. **Worlds allows stamina for guards and enemies,** and both games begin with the player alone. No fight changes until a game wants it to.

The first three say what the games do once they switch. That still needs his yes for each game.
