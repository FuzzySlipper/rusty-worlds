# How enemies think, in code

For whoever builds it. The player-facing design and [starting defaults](minds.md#starting-defaults) are on [the page about minds](minds.md). **Built so far** are the choice itself, `Choice`, `Worth`, `Chooser`, `Dice` and `ChoosingMind` (#13203), reactive ring trial (#13204), `Courage` and `Yields` (#13205), `CombatGroup`, `GroupTurns`, and the Crossroads `yard` and `road` trials (#13206), and the Crossroads `hill` Watch-vs-Raiders near/far trial with `YardFarRule` (#13207). Where something else isn't built yet, its names and structure are suggestions.

## What is there already, and what becomes of it

| | Today | With this |
| --- | --- | --- |
| `Minds`, `IMind`, `Wish` | Asks everybody awake at each step. A mind chooses and never acts | Stay. A `ChoosingMind` is one more `IMind`, round a `Chooser`. Asked at a step in which nothing is due, it wants the same still |
| `Minds.Follow`, `IExplains` | Keeps thirty decisions with a reason | Stay, and get the whole list with what each was worth |
| `Pursuit`, `Fleeing` | Carry out hold, chase, retreat, strafe, flee and search | Stay. The game still turns a choice into a `PursuitOrder` in `IMindRules.Carry` |
| `Strikes`, `Doing`, `Lunge` | Time and carry out a blow, a cast or a shot | Stay. They are asked what is possible now, and go on refusing what isn't |
| `Pressure` | Who may strike next at somebody seen from inside | Stays, with all its values. The group may only name who asks first |
| `MeleeCircle`, `IMeleeTurns` | Who may come close, and where the rest stand | Stay. An `IMeleeTurns` of the group stands in front of the circle and names the side and who comes next |
| `Sides`, `Knowledge`, `Noticing` | Who is a foe, and what somebody knows | Stay, and are the only source of what a choice sees |
| `Responses` | What somebody does about a matter they have learned of, once, after a fright | Stays apart. It has no body and no reach, and may last for days. The form is the same on purpose: a list of the game's, what each is worth, how many it takes, and an answer to why |
| `Feelings` | Liking and fear between people, each a sum of reasons | Stays. Courage reads the fear and tells it afterwards what happened |
| `Herd` | Counts members and losses | Stays. A pack that hunts is a group of the fight, made from who is there |

## The parts

**A choice** is a line on the game's list.

```csharp
Choice<Moment>[] list =
[
    new("strike from above", (in Moment now) => now.Far > 2 ? Worth.Cannot("too far") : Worth.Of(40, "in reach").And(now.Guarded ? 20 : 0, "a guard is up")),
    new("raise the guard", (in Moment now) => now.ArmBack ? Worth.Of(50, "their arm is back") : Worth.Cannot("nothing comes")),
    new("keep the distance", (in Moment now) => Worth.Of(10, "it can always be done")) { AtLeast = .5f },
];
Chooser<Moment> chooser = new(list, new ChooserValues { Nearly = .8f, Clearly = 1.25f, Every = .33f, Answers = .3f }, new Dice(seed));
```

A game may give its own choices more to say by a record that inherits from `Choice<T>`, as the ring does with which blow it is. Still to come are which attack a choice begins, so that Worlds asks `Strikes` and `Pressure` itself whether it could begin now, and how many of a group it takes.

- **Whoever has a roster** puts a `ChoosingMind` round it. **Whoever has none,** as the ring, calls `Step`, `Happens`, `Sees`, `Ends` and `Look` themselves.
- **A hand that acts by itself** has a chooser of its own, with the same dice as the other.

- **`Worth` is a number and up to a few reasons,** each a name and its share. It is a plain value with room for a fixed number, so a look makes no new memory.
- **`T` is the game's own view of the moment,** a small value made once for a look. It is to have what Worlds knows: the foe as this one knows them, distance, clear line, what the foe's body shows and since when, turn, place, part in the group, courage.
- **The chooser** takes the choices that are possible, keeps those within a margin of the best, and draws once among them by their worth. With one and the same worth for all, that is a flat draw. If only one is left there is no draw. When nothing has happened, only what is clearly better than what they are at is in the draw.
- **Dice belong to the person and to the decision.** They are a saved stream. Dagger's are keyed by the step today, so how many steps there are changes what is chosen. Chaos' aren't saved.
- **What happened** arrives through `IMind.Told`, or from the game. What somebody has to see for themselves is held back for as long as their kind needs (`Answers`), as a moment. A look is due at the earliest of those moments, at the end of a deed, and otherwise at the beat.
- **If one step is longer than the time to the next look,** the looks in it are taken one after another at their moments. Where people stand between two steps is known only as exactly as walking knows it.

**Courage** is one somebody's heart. The game adds up its reasons as a `Worth` and gives it at a look. What can't be read from the world is kept: whom they saw fall or run in this fight, whether they know that the leader fell, how often they have broken, since when they have been safe.

```csharp
Courage heart = new(new CourageValues { Wavers = 40, Breaks = 20, WaversFor = .8f, Rests = 6, Returns = 1 });

heart.Sees(Loss.Fell, .35f);                    // a friend fell, and they could see it
if (heart.Step(seconds, isSafe: false) || due)  // something was seen, or the time is up
    if (heart.Look(Worth.Of(55, "what he has").And(-20, "his wounds").And(-10 * heart.Of(Loss.Fell), "whom he saw fall")))
        Changes(heart.Is);                      // Steady, Wavering or Broken
```

- **It says what somebody feels and never what they do.** Running, yielding and holding back are choices on the game's list, and what is worth more to a coward the game says there.
- **`Look` answers true only when the word has changed.** Between two words lies a margin, `Clearly`, so that nobody goes to and fro at the line.
- **`WaversFor`** is how long somebody wavers at least before they break. At 0 one look may take them from steady to broken, for those whom nobody sees.
- **Whoever broke** is steady again only after `Rests` seconds in safety, clearly above the line, and no more than `Returns` times.
- **`Stands`** is for whoever is cornered. They fight on and never waver again.
- **Any scale will do,** 0 to 1 as well as 0 to 100. Set the three lines to match.
- **Fear from before** is one more reason on the sum. The game reads it from `Feelings` as somebody comes into the fight, and tells `Feelings` when they are home again. The ring's `Hearsay` shows both.
- **What takes heart is told once.** Who is still with them has to go by what they have seen too. Else a friend's fall behind a wall takes his share away before anybody knows of it.
- **It may stand for a company.** Who counts as a loss, and how near a friend has to be, is the game's.

**Who has yielded** is a fact beside the ledger's, with whom they yielded to and since when. It is no `Fate`: whoever has yielded is alive, and `Harm` alone decides who goes down or dies. `Strikes` asks it where it asks whom a blow goes past: `new Strikes(...) { Yields = yields }`. Then a blow goes past them unless it was begun with them as its `at`. A shot, a spell and a blast still meet them. `Add` says who yielded to whom, `Ends` takes it back, and `Restore` belongs to a save. Without `Yields` everything is as before.

**A group** is made for each side and foe out of those who know of both. It gives everybody at most one part, when its members or turns change and at most once a second. It owns no knowledge, moves nobody and strikes nobody.

## What a save needs

For each person: the choice, since when, the next look, news not yet seen, the dice, courage's kept facts, and whether they ran or yielded and from whom. For each group: its members and their parts. The places in the circle settle by themselves within a second, as today. After a load the one in reach has the turn (#12954).

## Far away

A pair has one line on the clock with its next moment, as [the trial of the border](far-fights.md#the-rules-that-came-of-it) has it. At that moment courage is asked with the same reasons, from facts that need no body. A person who breaks leaves the pair, with a moment at which they are home. Coming near reads what is there and draws nothing.

In Crossroads' `hill` trial (`YardScenario.Watch` + `YardFarRule`, #13207), four raiders fight four of the village watch in the same farmyard without `Pressure` turn throttling. Leaving the north hill overlook (by walking past 26 m, `away far`, or `rest`) drains active swings/arrows cleanly and continues on discrete 0.5 s moments on the clock with the exact same per-person wounds, arrows, `Courage`, `Yields`, fleeing progress, and saved `Dice` (never re-rolling on transitions). Once settled, hours pass analytically with zero combat ticks, binding yielded raiders at the well and advancing fled survivors down the road.

## What it should cost

- **A hundred who look three times a second** make about five looks a step. Today everybody awake is asked at every step.
- **A look** is some ten short sums from what is known already, and at most one question whether the line is clear. Noticing already has a budget for those.
- **The aim** is under 0.1 milliseconds a step for a hundred, the group included, and no new memory. Walking stays the greater part.
- **A volley doesn't make everybody think in one step,** because each needs their own moment to see it.

**Measured for the choice alone,** on 2026-12-29: a hundred with ten choices of five reasons each take 0.005 milliseconds a step at three looks a second, and 0.08 if everybody looks at every step. They use no new memory. `Crowd` in the tests, a hundred who walk and fight, takes as long with a list as without one. What a game asks to fill in `T` comes on top of that. The rest is reckoned.

## Checks

- **The ring:** its 168 seeded fights of a minute each, with the list in place of the dice, before and after. They have to be equal at every step. They are from before the mage, so he and the spellsword have 108 of their own. All are equal with the list (#13203), and with the switches for answering (#13204) and for hearts (#13205) off.
- **Blows:** the 800 seeded fights through `Strikes` in the test game, before and after. They show that nothing underneath has changed, and say nothing about who chose what. Equal with #13203.
- **Walking:** the 64 recorded fights of #13087, which are 32 seeds in an open room and 32 at a door, before and after the group stands in front of the circle. They have to be equal for whoever doesn't take the group.
- **Time:** the same fight in steps of a sixtieth, a thirtieth and unequal ones, with a world that stops now and then, and with a save after every step. What is chosen, and when, is the same in all of them. In the ring a stop changes nothing at all. A step of another length moves feet by a last digit, as it did before there was a list, and now and then a blow then meets or misses. A save still loses a little of a mage or a spellsword who has fallen or flinched, which has nothing to do with what they choose.
- **Knowledge:** somebody behind a wall behaves the same whether you stand still or walk away.
- **To and fro:** nobody changes a choice more than a few times a second, and nobody walks to and fro between two places.
- **Cost:** a hundred who fight each other, with the memory counted, against [the aim](#what-it-should-cost).
- **Near and far:** some hundred fights of each, compared by who won, who fell and who ran. **Measured in Crossroads `hill` (#13207)** across 100 seeded Watch vs. Raiders fights (seeds 1–100, `YardFarValues.Measured`, 0.81 s total in `YardWatchTests`):

| 100 fights (seeds 1–100) | Watch wins | Raider wins | Draws | Watch fallen | Watch fled | Watch yielded | Raider fallen | Raider fled | Raider yielded | Duration | Arrows spent |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| **Near (watched from hill)** | 71 (71.0%) | 27 (27.0%) | 2 | 0.53 | 1.13 | 0.29 | 1.91 | 0.54 | 0.77 | 11.8 s | 3.21 |
| **Far (counted on clock)** | 69 (69.0%) | 28 (28.0%) | 3 | 0.53 | 1.09 | 0.32 | 1.59 | 1.02 | 0.62 | 10.9 s | 3.47 |

## Fixes that must not be lost

Good regression cases to keep covered with tests as games switch over. [Blows](fighting-in-code.md#fixes-that-must-not-be-lost) and [noticing](noticing.md) have lists of their own.

| What was fixed | Where |
| --- | --- |
| Whoever loses you looks where they last saw you | Dagger #9701, Wandering #12746 |
| Whoever has a bow or a ready spell keeps the distance for it and doesn't run in | Dagger #9706, #9856 |
| A shot is held while a friend or a wall is in the line | Dagger #10085 |
| Whoever has no place close to you doesn't push through to you, and doesn't block it for others | Dagger #11470 |
| A chosen shot never turns into a blow with the blade because the arrows are gone. It isn't chosen | Dagger #10934 |
| Whoever ran and got away leaves you alone until you strike them. A second flight is worth less than the first. Cornered, they fight | Dagger #10934 |
| A spell goes at whoever is being fought, and not always at the player | Dagger #10928 |
| Every decision can be asked for its reasons | Dagger #10927, #10934 |
| Companions follow through doorways without blocking them, and remember who hit them | Dagger #11101, #11105, #11109 |
| A flyer that is perched takes off first | Dagger #11353 |
| A pack is called only by one that could see you itself | Wandering #10626 |
| A pack comes round you and doesn't pile up on one spot | Wandering #10878 |
| Of two foes it goes for the nearer and keeps to it. It gives up on one it can't reach, and warns you before it turns on you | Wandering #12610 |
| Whoever only hears you needs a clear line to bite | Wandering #10985 |
| Whoever circles breaks off to strike when you come within reach | Wandering #10986 |
| A call for help can be cut short by a blow, and comes again only after a while | Wandering #10962 |
| A blow that a stagger broke off doesn't land after all | Wandering #13109 |
