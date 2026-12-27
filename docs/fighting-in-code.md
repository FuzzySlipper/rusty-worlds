# Fighting in code

For whoever builds [fighting](fighting.md), and part of the same proposal. Nothing here is built before Patch agrees.

## One place, and where a game hooks in

**Everything that hurts goes one road.** There is one piece of code for it in Worlds, and a game gives it answers and values. It doesn't write a second one beside it.

| Along the road | The game says | Without an answer |
| --- | --- | --- |
| **What there is to do** | A list of blows, kicks, bites, shots and touches: times, path, reach, cost, how many | Nobody can strike |
| **May it begin?** | No, and why: too tired, hands full, powder wet | Yes |
| **Commitment** | Nothing. It is only told | |
| **Whom may it meet?** | Whom it goes past | One's own side |
| **How is this person struck at?** | A set of values: seen from inside, or from outside | From outside |
| **How does the striker aim?** | A value too: by the crosshair, or by the blade | By the blade |
| **Whose turn is it?** | The values of the [pressure](fighting.md#whose-turn-it-is) on whoever is seen from inside | Everybody strikes and hits as well as they can |
| **How does this person guard?** Asked when a guard goes up, before anybody strikes | Whether they may at all, with which values, and how their arms are | As their values have it |
| **What does this [guard](#what-a-guard-does-is-the-games-to-say) do against this blow?** Asked once for each blow that meets one | What share it stops, what that costs, whether the guard breaks, and what follows for either side | From the front all of it, at a cost that goes by how tired the guard is. From elsewhere nothing |
| **The [nine steps](fighting.md#from-the-hit-to-the-wound)** | Its own formula, Worlds' own, or nothing. More steps between them | The step isn't there |
| **What is told** | Nothing any more. It hears began, committed, met, missed and what came of it, and makes sounds, blood and practice of that | |

**Whatever hurts without a blow gets on further along.** A spell that is cast or a drawn bow starts at the top. Fire, a trap and an exploding spell get on at "whom may it meet?". A fall, drowning, poison and hunger get on at step 7, because nobody aimed them. A death that a story wants has a way of its own, which [exists already](actors.md#hurt-but-not-killed) and has to be given a reason.

**A step is a small piece of the game's own code.** It is given the blow, who struck, who was struck and from which side, what has come of it so far, and that struck person's set of values. It may change the harm or the push, or turn the blow aside. Numbers such as accuracy or powder are the game's, and Worlds doesn't know their names. So a game can add a step, replace one or leave one out, and bring in a number, and Worlds stays as it is.

How that could look, for one thing in each game. The names aren't settled.

```csharp
// Dagger: a dodge is a chance, and both it and a guard only halve a strike with a blunt weapon.
guards.Meets = (ref GuardedBlow blow, ref Exchange of) => { if (of.With.Is(Blunt)) blow.Stops *= .5f; };
steps.Aside  = (ref Hit hit) => { if (dice.Under(DodgeChance(hit.Struck))) hit.TurnAside(hit.With.Is(Blunt) ? .5f : 1f); };
steps.Armour = (ref Hit hit) => hit.Harm -= ArmourOn(hit.Struck, dice.BodyPart());
```

```csharp
// Wandering: no dodge, and a guard as Worlds has it. Accuracy makes critical blows likelier, and gunpowder brings a step of its own.
steps.Aside    = null;
steps.Critical = (ref Hit hit) => { if (dice.Under(Accuracy(hit.Striker) * .01f)) hit.Harm *= 2; };
steps.After(Step.Armour, "powder burn", (ref Hit hit) => { if (hit.With.Is(Gun) && hit.Distance < 2) hit.Harm += 3; });
```

```csharp
// The new game: soldiers. No critical blows, and a ball doesn't care about a coat.
steps.Critical = null;
steps.Armour   = (ref Hit hit) => { if (!hit.With.Is(Musket)) hit.Harm *= CoatOf(hit.Struck); };
rules.MayBegin = (who, blow) => blow.Is(Musket) && !Loaded(who) ? "not loaded" : null;
```

```csharp
// Empty hands hold off fists like a boxer. A weapon they can only turn aside, in the first moments of a fresh guard.
guards.Raises = (ref RaisedGuard guard) =>
{
    if (guard.Holds.IsNothing) (guard.AtFirst, guard.AtFirstFor, guard.Pose) = (OpenHands, .25f, Fists);
};
guards.Meets = (ref GuardedBlow blow, ref Exchange of) =>
{
    if (!of.Holds.IsNothing || !of.With.IsWeapon || blow.Stops <= 0) return;   // as Worlds does it
    if (blow.Up <= .25f && blow.Fresh) of.OpensFor = 1.2f;                         // the weapon is turned aside
    else (blow.Stops, blow.Costs, of.Why) = (0, 0, "hands up too long to turn a sword");
};
```

```csharp
// All three: how you are struck at and how you aim are values on whoever plays, and no step asks who that is.
person.Add(Aims.ByCrosshair);
person.Add(StruckAt.SeenFromInside with { ComesTo = 1.8f, LeastTime = .37f });
```

**What a game doesn't do beside it:**

- take health away itself
- keep a clock of its own for a blow, or look for whom it meets
- ask an animation anything: how long it is, how far it has got, or whether it has ended
- ask in a step whether somebody is the player. What is special about first person is in those two values, and what is special about steering is over before the blow begins
- change something when it is told what happened. If a hit has consequences for the fight, it is a step. If they start another blow, that one goes down the road after this one

**How that is kept.** Worlds brings a test that each game runs with its usual check. It reads the built game and fails, with file and line, when anything outside the road lowers health, looks for bodies in order to strike them, reads the length or the end of an animation inside a fight, or compares somebody with the player inside a step. Exceptions are on a list in the game, each with a reason. Dagger begins with all of today's places on it. The list may only get shorter, and Dagger's change is done when nothing old is left on it.

### What a guard does is the game's to say

Patch, on 2026-12-25: "you can kungfu parry against weapons when you are unarmed but you cannot hold block like a boxer (though that works vs unarmed attacks)". And: "make sure that kind of specialized logic is possible where product can change the logic of how a guard works based on the guarding character and the attacking character." No game has to have it yet.

So there are two questions. Each comes with Worlds' answer already in it, and the game changes what it wants.

| | A guard goes up | A blow meets it |
| --- | --- | --- |
| **The game is told** | Who guards, and what they hold and wear | The same, and who strikes with what, which blow, from which side, how long the guard has been up, how tired it is, and whether it is still fresh |
| **It can say** | That they can't, and why. Other values, such as how fast it rises, how far it covers and when it tires. How the arms are, and how else for the first moments | What share is stopped. What that costs. Whether the guard breaks. How long the striker is open because the weapon was turned aside, or a stagger for either. And why, for the sentence on the screen |

- **The first question can't know the attacker,** so the picture can't either. What it can show is what this guard is good for right now. Empty hands go up open, and close to fists when the time for a parry is over.
- **Two attackers get two answers from one guard.** The one with fists is held off, and the one with a sword gets through.
- **Tapping is no way round it.** "How long up" begins anew with each tap, and "fresh" doesn't. A rule with a short window has to ask for both, or whoever taps quickly parries most blows without looking.
- **It is the same for everybody.** Neither question says who is the player. A monk turns your sword aside the same way, and then you are the one who is open.
- **Far away nobody has raised a guard.** So Worlds throws for it at the moment of the blow, from the two numbers that person has near you as well: how often they answer a blow with their guard, and how often they have it up already, and for how long. That gives whether it is up, and since when. With this the second question is asked as always, and the game writes its rule once. Far fights aren't built, so this part hasn't been tried.

**The rest has been tried** in [the ring](fighting.md#the-ring), where the example above is Crossroads' own code. The stagger as an answer is the only thing missing there.

**Both questions are the game's own code,** and Worlds never asks them. Its guard doesn't know weapons, so who strikes and with what is in a type of the game's, `Exchange` in the ring.

### How a game takes the guard

`Actors/Guard.cs` in Worlds is the guard of one person or creature. The ring runs on it, for you and for whoever fights you, and `crossroads/Ring/YourSide.cs` and `Fighter.cs` show both. The guard has no stamina, no weapons, no dice and no clock. The game gives each person one, and calls it:

```csharp
// The key.
if (pressed) guard.Press();
if (released) guard.Release();

// Once in each update, however long that is.
GuardNow now = new() { Values = ValuesOf(who), Breath = who.Stamina, Hands = HandsOf(who), Forbidden = who.Holds.Is(Bow) };
GuardStep step = guard.Step(seconds, now);
who.Stamina -= step.Spends;                                         // while it is 0, stamina may come back
if (step.Rose) who.EndsSwing();                                     // what gave way for it

// A blow reaches them. Now is made anew if their stamina has changed.
GuardedBlow blow = guard.Meets(now, Guard.Off(who.At, who.Looks, striker.At), costs: 20);
if (weapon.Is(Blunt)) blow.Stops *= .5f;                            // the game's rule, or none
GuardMet met = guard.Takes(now, ref blow);
who.Stamina -= blow.Spends;
harm *= 1 - blow.Stops;

// Their own swing begins.
guard.Swings();
```

- **`Hands` is where the game's own swing comes in.** `Taken`: the guard waits, and one that is up comes down. `GiveWay`: a new press breaks the swing off, and one from before waits. `Free`: nothing is in the way, and that is also the rest of a blow that a guard may cut short.
- **`Step(0, now)` makes what was just asked for happen now,** for a game that decides within an update.
- **A long update comes to the same as many short ones,** to within the length of the step at which you look. A game that wants the very moments cuts its time at `Until(now)`.
- **`Height` is what is drawn, and `Counts` goes by it.** So what is seen and what is true can't part.
- **A world that waits** goes on while `WantsTime` is true. A press isn't lost, however late the next step comes.
- **`KeptDown` says why it stays down,** and `GuardStep.Kept` also why a tap came to nothing.
- **A window for a well-timed guard** is the game's: `Counted` is for how long it has counted, and `WasDown` how long it was down before. Without the second, quick tapping opens the window again and again.
- **A shot asks like a blow.** Whether a sword stops an arrow is the game's rule, so in the ring it sets `Stops` to 0 first.
- **In a save** goes `guard.State`, which is all of it. A game that doesn't save the keys calls `Drops()` after loading: the guard comes down, and stays as tired or broken as it was.

### One state, and the animation after it

[What somebody is doing](fighting.md#what-somebody-is-doing), for whoever builds it:

- **The state is one part of a person,** and the only one who writes it is the road. It holds which state, how long it has lasted, how long it will, and the blow with its hit point, its commitment and whom it has met. A flinch, a stagger or a fall puts a new state in its place, and the blow has nowhere else to be. A shot or a spell that has left is a thing of its own and stays.
- **Who draws reads it and never writes.** It gets the state, how far along it is from 0 to 1, and a number that goes up with each new state, so that the same one twice is drawn twice. It looks up the motion and blends.
- **The times are in the game's files,** written by the tool: `length`, `back`, `strike`, `hit`, `end`, and `way`, the direction at the hit point. A value that the game has set itself says so, and the tool leaves it alone.
- **The test needs no pictures and no window.** It reads the motions' files and the values, and fails where they are more than 0.03 seconds apart. That is a first guess, two pictures at sixty a second.

`Actors/Doing.cs` in Worlds is most of the way there: a new attack takes the place of the old one, and it holds how far along it is. It has no flinch, stagger or fall yet, the [guard](#how-a-game-takes-the-guard) is beside it, and calls the attack `Striking` from beginning to end.

**Where the times could come from:** Dagger's `authoring/tools/people/strike_marks.py` finds two marks in a clip, when the arm is back and when the blow meets, and writes them into the pack of assets. The player's held weapons have four marks each. That is the beginning of the tool. It lacks where the strike begins and which way it goes, does only an enemy's melee blows, and nobody corrects what it finds.

### How a shot ended

`Strikes` tells the game once of every shot in `IStrikeRules.Ended`: where it ended, on what and why. Holes, dust and sounds come from that, and nobody has to ask a second time what a shot met.

```csharp
void IStrikeRules.Ended(in ShotEnd end)
{
    if (end is { On: EndedOn.Wall, Wall: SpatialHit wall }) Chips(wall.Point, wall.Normal);   // in the coordinates of the scene
    else if (end.On == EndedOn.Somebody) Thuds(end.Shot.Place, end.Shot.At);                  // in those of its place
}
```

- **There are five ends:** somebody, something that can be struck, something solid, as far as it flies, and where the ground isn't ready.
- **Where the ground isn't ready, nobody knows what it would have met.** So that is never called a miss, neither to the game, nor to the mind of whoever shot (`NewsKind.Lost`), nor in the [log of blows](developer-tools.md).
- **Speed changes nothing about the end.** A ball that goes thirty metres in one step stops at the same edge as an arrow that takes a second for them. It is asked at each whole metre of the flight, so a gap between two of those stops neither.
- **A game that wants to shoot further than its ground is ready** has to make more of it ready. Worlds doesn't guess what lies beyond.

## What Dagger has today

Read in its code on 2026-12-25 (`worlds` at `09de98029`). Nothing was run for it, so what follows from numbers alone says so. Its lead added to it, and then checked the whole table against `main` at `ee3893036`. Not looked at closely: a monster's several hits, the drift of spectres, the curses of quest foes, spells that an item casts on a strike, and fights of whole bands out of sight. **Keep** means that it is Dagger's own. **Move** means that Worlds does it for everybody. **Delete** means that it is old, unused, or a second way to do the same thing.

### Ideas that are half mixed

1. **Two clocks.** Your swing has a clock of its own, and beside it an older cooldown of 0.1 seconds that never matters. An enemy has only the cooldown. Going by the numbers, it ends before his motion does: 1.2 seconds against 1.32 for people, 1.5 against 1.85 for large ones. So his next blow could begin while the last was still ending. Patch says that wasn't intended, and since Dagger #12808 the next blow also [waits for the end](fighting.md#what-somebody-is-doing) of the last strike, shot or cast. The second clock is still there.
2. **A target picked beforehand, and a blade that has to meet somebody.** As you press, a cone in front of you picks a target. Later the swing finds its own. The first one still decides whether your swing also bashes a door, even when the blade misses that person. The key for the dice and the Wabbajack read it too, so they have to change before it can go. An enemy breaks off his blow when the one he picked steps out of reach, but his box hits whoever is in it.
3. **A flinch that stopped nothing.** An enemy you hit showed it, and his own blow still landed, because its hit point is on a list beside his state (`DaggerfallActorActivities._strikes`). So you were hit by something you couldn't see. Patch says that was never intended. It is mended in Dagger #12808: a light hit leaves his strike in the state and in sight, and its blow lands. A stagger, a fall or a shove ends the strike and drops its blow on the same step. The list is still there.
4. **Remains of a roll to hit.** The step is still there, and nothing in the game calls it.
5. **Two ways to find a body.** Yours are lines along a cut that stop at the first one. An enemy's is one box at one moment, for all in it.
6. **Times from the old flat figures.** Blows have times of their own. Shots and flinches still last as long as the old pictures did, and the old figure picks which of several motions a blow uses, for the new bodies too.
7. **Arrows and spells fly in two separate systems,** each with its own test whether the way is free.
8. **An enemy's spell has no warning.** Yours takes 0.3 seconds. His leaves at once, and the motion comes after it.
9. **Much is the player's alone:** guard, push, stagger, critical blows, striking the unaware, and paying stamina. How many parts of a monster's attack land goes by your reflexes, even when it attacks another monster.
10. **Two ways to decide how an enemy fights.** The old one serves nearly everyone, and inside it a switch chooses between two sets of movement. The newer one serves the battlemage, the ranger and the grizzly bear.
11. **Dice that a save doesn't know.** Most of a fight's rolls are drawn by the count of steps since the game was started, and a save doesn't keep that. So a fight that is loaded probably rolls differently (#12449).

### Every place, and what becomes of it

| What | Where | Today | Becomes |
| --- | --- | --- | --- |
| **Starts and times a blow** | `DaggerfallPlayerAttackClock.cs`, `DaggerfallPlayerAttack.cs` | Your swings, kicks, shots and casts | Move the timing. Keep tap, hold and chain |
| | `Kit/Combat/AttackExecution.cs` | The blow on its way, and the cooldown | Move, as the one clock. Delete the cooldown |
| | `Kit/Combat/AttackCapabilities.cs` | Picks your target and starts your blow. Another start for enemies | Delete. One start for all |
| | `DaggerfallActorActivities.cs`, `Kit/Actors/ActorActivity.cs` | An enemy's times and when his blow lands, on a list of its own | Move into the state. Delete the list, and the times from old pictures |
| | `Kit/Ai/PursuitCoordinator.cs` | Can start a blow itself, which Dagger never lets it, and breaks one off when the target leaves | Delete both |
| | `DaggerfallEnemySpellRelease.cs` | An enemy's spell, ready and gone in one step | Delete. One way for all, with a warning |
| | `Actors/DaggerfallEnemyBehaviorModule.cs`, the two tactics | What an enemy does next, one thing a step | Keep. Two tactics exist, and the old one serves all kinds but three |
| | The same module, `Session/DaggerfallSession.Composition.cs` | Breaks off a blow under way, besides a stagger or a fall: when a feud is settled, somebody is removed, an enemy loses his target, goes after you or begins a spell | Move. The one clock has a way in for each, with the reason |
| **Finds whom it meets** | `Kit/Combat/SwingSweep.cs` | Your lines along the cut | Delete. The crosshair takes its place |
| | `Kit/Combat/ActorContact.cs`, `DaggerfallContactVolume.cs` | Asks the Engine for bodies in a box or on a line | Move the asking. Delete the box |
| | `DaggerfallTargetingPolicy.cs` | The cone that picks your target | Delete for fights |
| | `Kit/Combat/PosedActorBodies.cs` | Limbs as they were last drawn | Move, and ask for the pose without drawing |
| | `DaggerfallStrikeAim.cs` | Where a blow starts, and whom it goes past | Move the first. Keep the second |
| | `DaggerfallContactTouch.cs` | Whom a touch spell meets | Move |
| | `DaggerfallContactDelivery.cs` (arrows), `Magic/DaggerfallSpellFlights.cs` | Two kinds of flight | Move, as one |
| | `Magic/DaggerfallSpellTargets.cs` | Who stands within 4 m of a burst, through walls too, as in the old game | Move. Whether walls stop it is Dagger's to say |
| **From hit to wound** | `DaggerfallContactDelivery.cs`, `Connect` | The order that is really used | Move the order. Keep every formula |
| | `Kit/Combat/CombatResolution.cs`, `Kit/Combat/Harm.cs` | The same order again, with the roll to hit | Delete the roll. The rest becomes the nine steps |
| | `DaggerfallContactMitigation.cs`, `DaggerfallMonsterHitPolicy.cs`, `DaggerfallCombatRules.cs` | Dodging, armour, a monster's several hits, weapon and strength | Keep, as steps |
| | `DaggerfallCombatRules.Artifacts.cs` | Artifacts. One has a road of its own | Keep, on the common road |
| | `Magic/DaggerfallCasting.cs` | Resisting, absorbing and reflecting spells | Keep, as steps |
| **Takes health** | `ApplyToHealth` in `CombatResolution.cs` | The one way in fights, called in 14 places | Becomes Worlds' one way to be hurt |
| | `Condition/DaggerfallVitalityConsequences.cs` | Lasting spells, falls, fire, drowning, poison, sun, exhaustion. Most skip armour and dodging | Keep the rules. They get on the road at step 7 |
| | `Interiors/DaggerfallDungeonHazardActions.cs`, `DaggerfallTraps.cs` | Traps, which armour doesn't help against | Keep, unless Patch wants armour to count |
| | `DaggerfallHazards.cs` | Fire, with its own sum for resistance | Move the meeting. Delete the sum |
| | `Afflictions/DaggerfallDiseasePolicy.cs` | Disease, day by day | Keep, at step 7 |
| | `Quests/DaggerfallQuestFoes.cs` | Deaths a quest wants | Keep, as a deliberate death with a reason |
| | `Session/DaggerfallSession.Update.cs` | A court sentence sets health to 1 directly | Keep, on the exception list or on the road |
| | `Actors/DaggerfallActorRoster.cs` | Health is set to 0 when somebody who is recorded as dead is put back, in two places | Keep, on the exception list. Nobody is hurt there |
| **Guard** | `DaggerfallContactGuard.cs` | Yours only, from every side, and a blow that it stops costs nothing | Delete. [Worlds' guard](#how-a-game-takes-the-guard) takes its place, for anyone |
| **Pushes** | `DaggerfallStrikes.cs`, `Kit/Actors/ActorReactions.cs` | Only from you, straight away from you, and never at you | Move, for anyone, the way of the blade |
| | `Kit/Presentation/EnemySplatCrowd.cs` | How the dead fall, away from whoever killed them | Keep the drawing. The way comes from the blow |
| **Throws the dice** | `DaggerfallCombatRules.cs`, `DaggerfallContactMitigation.cs`, `DaggerfallActorActivities.cs` | By the count of steps, which a save loses | Each blow brings its own dice, by who strikes and which of their blows it is. Both are saved |
| **Asks whether it is the player** | Many places in and around `Combat/` | Many only look something up in another place when it is about you: your weapon, your body, your blow under way | Those go. The rest are rules of Dagger's about you, such as your race, your curse or who falls ill, and stay as steps |

Where no folder is given, it is `src/WorldRpg.Rulesets.Daggerfall/Combat/`. `Kit/` is `src/WorldRpg.Kit/`, and the other folders are beside `Combat/`.

**Nothing in the game calls these any more:** the roll to hit and everything that only it used, `ResolveExplicit` and `ResolveExplicitMelee`, and the start of a blow inside `PursuitCoordinator`. Two switches in `Kit/Combat` are always on in Dagger, so their other side goes as well: `untargetedSwingsWaitForImpact` and `impactsOutliveTheirTarget`. Tests still use some of it, in close to fifty places, and have to be rewritten.

### Flat figures, and who could show a guard

Patch is right: no flat figure can fight today. Every creature and every kind of fighter has a new body. Eight people are still flat and marked as able to fight, six necromancers in Scourg Barrow and two summoners in the Mantellan Crux. None of them has an attack. You can strike them, and they can't strike back. Only whoever turns the new bodies off sees flat figures fight.

**Townspeople who are drawn into a feud** keep their looks and get a fighter's blows. They have no motion for a blow, so they hurt you while they stand still. That is read from the code and hasn't been seen in the game. Whether guards of a convoy do the same nobody has followed to the end. So they need a motion, or may not strike.

**No body has a motion for blocking yet.** People already stand in a pose cut from a sword and shield guard, and there are unused block motions for them among the assets. For creatures with a skeleton of their own nothing was found. So people could have the switch first. New motions come from Asset Studio, and making new bodies is paused there at the moment.

### Questions from it for Dagger, later

None of these holds up the design: whether traps go on ignoring armour, whether an enemy pays the full price of a spell as you do (today any magicka at all is enough), and which of the two tactics stays. Turning (rusty-dagger #12778) is a [set of values](fighting.md#how-he-turns) now, which come from the ring.

## Five faults of Dagger's guard

Patch found that Dagger's guard sometimes doesn't seem to answer. These are the reasons, read in its code at `1d24c1ed9`. Nothing was run for them. Dagger's lead looked for the reasons behind them (#11411), and only the first half of the fifth has one. They stay behind when the guard moves. Dagger's guard stays as it is until then, and then the one from the ring takes its place whole. [The ring](fighting.md#the-guard-in-the-ring) can switch each of them on.

1. **It is only a chance.** A raised guard adds 25 points to a roll, and a shield 15 more. With a Dodging of 20 that comes to 36 percent, or 51 with a shield. With 60 in both Dodging and Agility it is 50 and 65. It doesn't matter where the blow comes from.
2. **A failed one looks like one that worked.** The arms are driven in and the view is knocked less whenever the guard is up, whatever the roll said. The harm is whole.
3. **Your own swing holds it back** until the blow has fallen, which takes 0.45 seconds with a long blade and 0.5 with an axe, before skill and speed. A press that is still waiting for its turn counts as a swing. And while you hold the key for a heavy blow, the guard can't come up at all.
4. **Out of breath it flickers.** It costs 5 stamina a second. At 16 it falls, and one second later 8 a second come back. As soon as there are more than 16 it comes up again, for a step or two. Going by the numbers that is about 0.05 seconds, once a second, for as long as you hold the key.
5. **What counts and what you see part at both ends.** It counts from the first step, and the arms take 0.3 seconds to come up. It ends as you let go, and they take 0.35 to come down. It counts at once because a press has to answer at once, and a quick rise does that too. The gap itself was never wanted.

What Patch asked for on 2026-12-04 comes along as tests: a press always shows a guard, a hold lasts until the key comes up or your breath is gone, state and motion always agree, and mouse, keyboard and controller do the same.

## Fixes that must not be lost

Each becomes a test before a game switches.

| What was fixed | Where |
| --- | --- |
| An enemy winds up, holds and strikes fast. The harm fell as the strike ended, and now falls where the path meets you, never before the fast part | Dagger #11473 |
| How a creature is drawn never decides a fight, and it strikes from the front of its body | Dagger #11354 |
| Blows, arrows and spells spare one's own side | Dagger #11202 |
| Whether your blow can harm townspeople is settled as it begins, for as long as it lasts | Dagger #10602 |
| A press during the strike waits until the blow is decided, and never plays a swing without a blow | Dagger #10591 |
| Below the winded limit an attack takes no stamina | Dagger #10594 |
| Only a kick or a heavy blow knocks down, and a kick pushes even when it is turned aside | Dagger #10595 |
| A spell can follow from a swing's recovery, and nothing starts until the cast has recovered | Dagger #10596 |
| An archer holds a shot that someone or a wall would stop, and aims ahead of whoever moves | Dagger #10085 |
| A tapped guard shows whole, and one asked for during a swing rises after the blow | Dagger #11411 |
| A place round someone is where a strike really reaches, and whoever can't get to one doesn't keep the others out | Dagger #11470 |
| What you do while an enemy's blow lands comes after it, and isn't lost | Dagger #9614 |
| Losing the keys drops a heavy blow and doesn't strike it | Dagger #10592 |
| Behind a screen that holds the world, nobody recovers or draws back | Dagger #10738, #10885 |
| The dead are thrown by the blow that killed them, and don't sink to their knees. So far they go away from whoever killed them. From now on they go the way of the blade, and away from the killer only where nothing says which way the blow went | Dagger #11469, #11474 |
| The oldest bodies go first, also after a save | Dagger #11351 |
| A blow or bite doesn't reach someone on another floor | Wandering #10876 |
| Swings, shots, bites and grabs need a clear line at the moment they land, with no wall or shut door between | Wandering #10615, #12708 |
| Whatever holds you can be struck wherever you look. So far it is struck before anyone else. From now on whoever is under the crosshair comes first, and what holds you gets the blow when nobody is there | Wandering #12607 |
| A blow breaks off what a creature was about, and can cut its seal across a doorway | Wandering #10961 |
| Townspeople who happen to stand by aren't struck | Wandering #12612 |
| Early strikes are kept, but not while your hands are busy with a bandage | Wandering #12724, #12730 |
| Held, a pickaxe digs swing by swing, and a swing that struck a creature doesn't dig | Wandering #12727 |
| When the world is held, a held swing ends too | Wandering #12728 |

## What it should cost

- **Today:** in Dagger a whole step with a hundred attackers in the open took 32 to 39 thousandths of a second, where a game has 16.7. That was measured for #12548. Most of it isn't blows. Only about three of the hundred were striking at any moment, and the rest waited or walked. Since then #12744 has made what they ask of doors about ten times cheaper. Dagger measures the whole again in #12722.
- **In a battle everybody has an opponent,** so far more strike at once. If each does so for a tenth of the time, that is ten paths a step.
- **The aim:** a hundred who all fight each other cost less than one thousandth of a second a step for the blows alone, and use no new memory. Walking and choosing come on top, and are the greater part.
- **Far away** a pair costs nothing until its moment. A thousand pairs with a blow every three seconds are about six a step.

The last three are reckoned and not measured.

## Where it is in the code

When this is agreed, [playing in words](playing-in-words.md) has to change too: it says that a swing isn't saved.

Dagger's paths start at `src/WorldRpg.Rulesets.Daggerfall/Combat/` and Wandering's at `src/CraftSurvive.Game/Modules/`, both on their `worlds` branches, where nothing else is said. Those of Worlds start at `src/RustyWorlds/`.

| | Dagger | Wandering | Worlds and Crossroads |
| --- | --- | --- | --- |
| Times of a blow | `DaggerfallPlayerAttackClock.cs`, `DaggerfallAttackTuning.cs`; `src/WorldRpg.Kit/Combat/AttackExecution.cs` | `Combat/CombatModule.cs`, `Creatures/HunterRules.cs` | `Actors/Strikes.cs`, `Actors/Doing.cs` |
| What it meets | `src/WorldRpg.Kit/Combat/ActorContact.cs` | `Combat/StrikeRules.cs`, `Combat/PlayerStrike.cs` | `Actors/Strikes.cs`: an arc across the floor, which becomes a path |
| Hit to wound | `DaggerfallContactDelivery.cs` | `Rpg/CombatRules.cs` | `Actors/Harm.cs`: the harm only |
| Guard | `DaggerfallContactGuard.cs` | None | `Actors/Guard.cs`; what is around it in `crossroads/Ring/` |
| Force | `DaggerfallStrikes.cs`; `src/WorldRpg.Kit/Actors/ActorReactions.cs` | `Creatures/CreatureModule.Combat.cs` | None |
| Feel | `DaggerfallStrikeFeel.cs` | `Combat/FirstPersonHeldView.cs` | None. Engine: `Rusty.Engine.FirstPerson` |
| The dead | `src/WorldRpg.Rulesets.Daggerfall/Items/DaggerfallCorpseLootModule.cs` | `Creatures/` | None |
| Turns | `src/WorldRpg.Kit/Ai/PursuitCoordinator.cs` | None | `Walking/MeleeCircle.cs`: who may come close. Nothing about who may hurt you next, nor about shots |
| Far fights | None | None | `crossroads/Causeway/SmallFight.cs` |
