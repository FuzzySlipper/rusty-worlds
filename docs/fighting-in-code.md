# Fighting in code

For whoever builds [fighting](fighting.md), or takes it into a game.

**What is built,** and can be taken from Worlds: [the guard](#how-a-game-takes-the-guard), [what somebody is doing](#one-state-and-the-animation-after-it), [the nine steps](#how-a-game-takes-the-nine-steps) with the push, the flinch and the stagger, [an enemy's blow at you](#how-an-enemy-comes-at-you), [whose turn it is](#whose-turn-it-is), [how a shot ended](#how-a-shot-ended), [how it goes through cover](#how-a-shot-goes-through-cover), and [how something is cast](#how-something-is-cast). Patch chose this on 2026-12-27: the ring's enemy becomes shared code, and Crossroads' ring runs on it. For whoever is in a roster `Strikes` does all of it, but for passing the time of the guards. One soldier with one blow out of a game's file, with everything that the game answers for him, is `tests/RustyWorlds.Tests/Actors/OneSoldierTests.cs`. The rest of the page is still a proposal.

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

How that looks, for one thing in each game. The steps are built, and their lines here are tested as they stand. What a game says about guards and about beginning a blow is its own code.

```csharp
// Dagger: a dodge is a chance, and both it and a guard only halve a strike with a blunt weapon.
guards.Meets = (ref GuardedBlow blow, ref Exchange of) => { if (of.With.Is(Blunt)) blow.Stops *= .5f; };
steps.Aside  = (ref Impact<Exchange> hit) => { if (dice.Under(DodgeChance(hit.Of.Struck))) hit.TurnAside(hit.Of.With.Is(Blunt) ? .5f : 1f); };
steps.Armour = (ref Impact<Exchange> hit) => hit.Harm -= ArmourOn(hit.Of.Struck, dice.BodyPart());
```

```csharp
// Wandering: no dodge, and a guard as Worlds has it. Accuracy makes critical blows likelier, and gunpowder brings a step of its own.
steps.Aside    = null;
steps.Critical = (ref Impact<Exchange> hit) => { if (dice.Under(Accuracy(hit.Of.Striker) * .01f)) hit.Harm *= 2; };
steps.After(HitStep.Armour, "powder burn", (ref Impact<Exchange> hit) => { if (hit.Of.With.Is(Gun) && hit.Distance < 2) hit.Harm += 3; });
```

```csharp
// The new game: soldiers. No critical blows, and a ball doesn't care about a coat.
steps.Critical = null;
steps.Armour   = (ref Impact<Exchange> hit) => { if (!hit.Of.With.Is(Musket)) hit.Harm *= CoatOf(hit.Of.Struck); };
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
// All three: how you are struck at is a value on whoever plays, and no step asks who that is. How you aim becomes one too, and isn't built yet.
public StruckAt HowStruck(ActorId who, Actor actor) => who == player ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;
person.Add(Aims.ByCrosshair);
```

**What a game doesn't do beside it:**

- take health away itself
- keep a clock of its own for a blow, or look for whom it meets
- ask an animation anything: how long it is, how far it has got, or whether it has ended
- ask in a step whether somebody is the player. What is special about first person is in those two values, and what is special about steering is over before the blow begins
- change something when it is told what happened. If a hit has consequences for the fight, it is a step. If they start another blow, that one goes down the road after this one

**How that is kept.** Worlds will bring a test that each game runs with its usual check. It isn't built. It reads the built game and fails, with file and line, when anything outside the road lowers health, looks for bodies in order to strike them, reads the length or the end of an animation inside a fight, or compares somebody with the player inside a step. Exceptions are on a list in the game, each with a reason. Dagger begins with all of today's places on it. The list may only get shorter, and Dagger's change is done when nothing old is left on it.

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

**The rest has been tried** in [the ring](fighting.md#the-ring), where the example above is Crossroads' own code. A stagger as an answer hasn't been: the game would call `Takes(HitDoes.Stagger, …)` on what the striker is doing.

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

### How a game takes the nine steps

`Actors/HitSteps.cs` has the steps, and `Actors/Doing.cs` what somebody is doing. There are two ways to have them.

**With a roster,** [`Strikes`](actors.md) does it all. The game gives three answers about this in its `IStrikeRules`:

- **`Steps`** is the list with the game's formulas. As long as it is null a hit does its harm and nothing else, as before.
- **`ReelsOf`** says for each person how heavy they are, and how long they flinch and stagger.
- **`Guards`** settles the blow with their guard and sets `hit.Stops`. Without guards it stays empty.

`Attack` has the way the weapon goes (`Way`: to the striker's right, up, and ahead), how far it pushes (`Push`) and whether it is a heavy one (`Heavy`). Whoever moves the bodies adds `doing.Goes()` once in each step. Worlds moves nobody by itself.

**Without one,** as in the ring, the game passes the time and brings its own word for who strikes whom:

```csharp
// Somebody's time passes, in pieces that end where something happens.
for (float left = seconds; left > 0;)
{
    DoingStep step = who.Doing.Step(left);                          // goes no further than to the next moment
    who.Moves(who.Doing.Goes());                                    // a push, once, and walls stop it
    if (step.Hits) Meets();
    left = step.Left;
}

// Their blow meets somebody. The order matters.
Impact<Exchange> hit = new() { Of = of, Harm = 10, Way = way, Push = .4f };
if (steps.May(ref hit))                                             // 1: a friend's blow ends here, and tires no guard
{
    GuardedBlow blow = met.Guard.Meets(met.Now, off: 0, costs: 20);
    met.Guard.Takes(met.Now, ref blow);
    met.Stamina -= blow.Spends;
    hit.Stops = blow.Stops;                                         // before May it would be an error
    steps.Meets(ref hit, met.Doing, met.Reels);                     // 2 to 9
    met.Doing.Takes(hit, met.Reels);                                // they flinch, stagger or fall, and their blow is gone
}
```

- **Whether it may hurt them is asked before the guard.** So a friend's blow, or one that can't touch them, tires nobody's guard. Setting `Stops` too early is an error.
- **What was turned aside comes off as the harm is done,** so armour meets the blow as it came.
- **Harm is taken in one place.** With a roster that is `Harm`, and a `Harm` step of the game's own is an error there. Without one the game sets that step, and says in it how much was lost and whether they fell.
- **Harm without a blow gets on at step 7:** call `Harm.Hurt`. It breaks off whatever takes somebody time, and has nobody flinch. A game that wants that calls `Takes` when it is told of the harm.
- **The ninth step has an answer already:** the push by weight, a stagger from a heavy blow and a flinch from a light one. `steps.Push` is asked after it and may change both.
- **A push is said once.** It isn't kept for somebody who is held or stands at a wall. It comes to the same in long steps and short ones, and while the world waits it doesn't move.
- **Being thrown down alive isn't built for whoever is in a roster.** There, somebody is down only without health. A game that wants it from a kick gets an error for now, and can use a stagger.

### One state, and the animation after it

[What somebody is doing](fighting.md#what-somebody-is-doing) is `Actors/Doing.cs`:

- **The state is one part of a person,** and the only one who writes it is the road. `Is` says which state, `Lasted` and `Until` how long it has lasted and will, and `Over` how much of it is over. A flinch, a stagger or a fall puts a new state in its place, and the blow has nowhere else to be. A shot or a spell that has left is a thing of its own and stays.
- **Who draws reads it and never writes.** It gets the state, how far along it is from 0 to 1, and `Changes`, a number that goes up with each new state, so that the same one twice is drawn twice. It looks up the motion and blends.
- **`Now` is only how somebody carries themselves:** standing, walking, falling or striking. It is read from the same state and can't disagree with it.
- **Down is the ledger's word** for whoever is in one, whatever brought them down, and it is saved there only. Without a ledger the game or the count puts them down, and they get up when the time is over.
- **Two hands at once (`Hands`):** Every `Attack` carries `Hands` (`None`, `Right`, `Left`, or `Both`; default `Both`), and `Doing.GuardTakes` names which hands a guard uses (`Both` by default, `Right` for a blade guard, `Left` for an off-hand pistol guard). `Doing.Of(Hands)` returns a `HandState` for that hand (a `Hands.Both` deed reports on both `Right` and `Left`), `Doing.BusyHands` and `Doing.IsFree(Hands)` report availability, and `Doing.IsActing` is true when any lane is active (for moving a waiting `PlayTime`). Handless properties on `Doing` (`Is`, `Attack`, `Into`, `Until`, `Changes`, `At`, `Spot`, `Ready`) always speak of one and the same lane at any moment, and `Changes` on one hand never increments when the other hand acts. `Doing.MayRun` takes the worst of all active hands.
- **One person all the same:** Health, push, `sinceFlinch`, parry openings (`Opens`), stagger, fall, death, `Guard`, `Lunging` (at most one active lunge per actor), and `Pressure` stay per actor. A flinch evaluates each lane by its own rule (`Cast.FlinchBreaks` vs `ReelValues.FlinchStops`) while preventing either hand from beginning anything new; a stagger or fall ends all lanes without recalling flying shots; a parry opening lets the other hand finish what it is already at while blocking new starts in both hands. When multiple lanes are active, `Strikes.Step` cuts long steps at the earliest due moment across all active lanes first, and breaks same-moment ties in canonical order `Right` -> `Left` -> `None`.
- **Naming a hand or a deed:** `Strikes.Begin(..., out ulong started, ...)` returns the new `Attack.Deed` (`0` on refusal). `Strikes.Aim` (returning `bool`), `LetsGo`, `PutsAway` and `Drops` take optional `Hands? hand = null, ulong deed = 0`. When neither is named, they act only if exactly one lane can do what is asked, and otherwise do nothing and return `false`. `Strikes.Save`/`Restore` stores each active or held lane in `UnderWayState` using `Hand` (`null` for `Both`, `"right"`, `"left"`, `"none"`).
- **One turn covers both hands:** `ComingAt` includes every harmful active lane for other enemies' turn and spared-shot checks, while an actor's own other-hand deed or other-hand flying shot never blocks their own turn or spares their own shot. Only harmful deeds (`Attack.IsHarmful`) clear `Threat.Waited` on other opponents (`LeavesOthers`), so a non-harmful left self-ward keeps waiting time intact.
- **Each person has one clock per hand,** all driven together by `Strikes` for whoever is in a roster. A game that calls `Doing.Step` or `Doing.Begin` for them as well gets an error at the first call.
- **A save keeps `doing.State`:** a flinch, a stagger, a recovery and whether they are open in it, a push (and its unread step `Goes`), how long ago they flinched, their attack count, leap height, unseen-warning hold (`Longer`), and — when the game passes the time itself with `Doing.Step` — any blow under way (`BlowState`). Older saves without `Blow` simply have none. For actors in a roster, `Strikes.Save` keeps blows, casts, held-ready spells, kept-up casts, lunges and shots in the air; restore in order: ledger, roster, everybody here (with `Doing.State` and `Guard.State`), then `Strikes.Restore`, `Strikes.Restores` (pressure) and `Blasts.Restore`. Each attack begun through `Strikes` carries a monotonic `Attack.Deed` (and `Burst.Deed` / `Lit.Deed` for blasts and lit charges) across beats, penetrations and chain blasts, so games can key per-cast state by `Deed` (compare `Attack.Name`, never whole `Attack` records, and check `blast.Of.Name` alongside `Burst.Deed` so chained barrels don't inherit a fireball's power). After loading, if the player is no longer holding a key, call `Strikes.LetsGo` (kept-up cast), `Strikes.PutsAway` (held-ready or making-ready cast) or `Strikes.Drops` (drawn blow).
- **The times are to be in the game's files,** written by a tool that isn't built: `length`, `back`, `strike`, `hit`, `end`, and `way`, the direction at the hit point. A value that the game has set itself says so, and the tool leaves it alone.
- **The test needs no pictures and no window.** It reads the motions' files and the values, and fails where they are more than 0.03 seconds apart. That is a first guess, two pictures at sixty a second.

**Where the times could come from:** Dagger's `authoring/tools/people/strike_marks.py` finds two marks in a clip, when the arm is back and when the blow meets, and writes them into the pack of assets. The player's held weapons have four marks each. That is the beginning of the tool. It lacks where the strike begins and which way it goes, does only an enemy's melee blows, and nobody corrects what it finds.

### How an enemy comes at you

[An enemy's blow at you](fighting.md#an-enemys-blow-at-you) is `Actors/Lunge.cs`. A `Lunge` is one such blow, and all of it is the game's data: its times, the path of the hand, the curve, how he turns, and how near it brings him. This is the ring's man with a sword, who swings from his right:

```csharp
Lunge cut = new(
    new BlowTimes(Back: .4f, Strike: .12f, Recovery: .6f) { Holds = .48f },
    new BlowPath(From: new(.62f, 1.4f, -.1f), To: new(.05f, 1.3f, .5f), Right: 125, Up: 12),    // his hand, and how the blade is turned
    new BlowCurve(Drawn: 1.4f, Climax: 2) { From = SwingsFrom.Right, Leads = 16, OutAt = .6f },
    new TurnValues(InWarning: 60, Until: .6f, Between: 150, Smooth: .25f))
{
    ComesTo = 1.8f, ComesAtMost = 1.5f,
};
```

**Between two who are both seen from outside, `ComesTo` has to be no more than `BlowCurve.Drawn`.** There the drawn blade alone decides, and the smear that reaches further is only for whoever is seen from inside. The cut above stops 1.8 m away with a blade of 1.4 m. That hits you, and passes in front of another enemy who stands still. So a fight between others needs its own copy of the lunge, `cut with { ComesTo = 1.4f }`. [Ten against ten](far-fights.md#ten-against-ten) does it that way.

**With a roster** it is an attack like any other. `Strikes` has the clock, turns him, commits him and asks whom he meets. The game answers three questions in its `IStrikeRules`, and moves the body:

```csharp
Attack swing = new("sword", cut) { Push = .4f };                    // its times and its reach are the lunge's
strikes.Begin(soldier, "cut", at: player);                          // as any other attack

// In the game's IStrikeRules:
public StruckAt HowStruck(ActorId who, Actor actor) => who == player ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;

public void Comes(ActorId who, Actor actor, in LungeStep step, float seconds)
{
    Vector3 way = step.By + actor.Get<Doing>().Goes();              // his way in, and a push
    roster.Walk(who, StopsAtWalls(who, way), step.Yaw);             // at once, for the blow is asked from there
}

public float? GuardsIn(ActorId who, Actor actor, ActorId by) =>     // how soon a guard would count, if they asked for it now
    actor.TryGet(out Doing? doing) && doing.Guard is Guard guard && !guard.Counts(Values) ? (Values.CountsFrom - guard.Height) * Values.Rises : null;

if (doing.IsComing) return;                                     // in whatever walks him: his feet are the blow's
```

- **Its times and its reach are said once,** in the lunge. An `Attack` that has one and says its own as well is an error at once. `Attack.Reach` is how far off somebody can be when it begins: as far as he comes in and the curve then counts.
- **A long step comes to the same as many short ones,** because `Comes` is called for each small piece of it. As long as anybody is at such a blow, everybody goes through the step together, with ordinary swings and with the shots in the air. So whatever comes first also strikes first. What stands still during one of your steps, such as the one he strikes at, stands still here too. A game whose bodies move only after `Strikes` gives it shorter steps.
- **It is lost when the one it is meant for falls, sleeps or leaves,** as it is when he does himself. Then he is free, and neither a turn, a push nor a leap is left of it. That goes too for one that has met them and still waits for their guard. Whoever it fells has it end as it began. Nobody begins one at somebody who isn't there or is down: that is refused as "gone".
- **Whoever stands between is met by the drawn weapon,** unless the game says that they see it from inside. `Most` says how many it meets.
- **`Strikes.Aim` turns nobody faster.** At somebody it changes nothing. At nobody he turns that way as his values have it, until he commits himself.
- **`Ahead` and `InReach`** say whom he could meet if he began now, with his way in, by how they are struck at and as high as they stand. `Lunge.CouldMeet` says it of one person. **`Meets`** asks the hit point alone, from where he stands.
- **The log of blows** says by how many centimetres it missed, on which side, and whether it went over or under them, and draws where it counted.

**Without one,** as in the ring, the game passes the time. `Doing.Lunging` is what goes on. It has him turn, commit himself and come in, and moves nobody by itself:

```csharp
striker.Doing.Begin(cut.TimesFor(met.StruckAt));                    // it takes longer if they would have too little time
striker.Doing.Lunging.Begins(cut);

// In each step of the world:
for (float left = seconds, piece; left > 0; left -= piece)
{
    piece = MathF.Min(left, Lunging.Until(striker.Doing));          // a blow is cut finer, or its blade would go past somebody
    striker.Doing.Step(piece);
    LungeStep goes = striker.Doing.Lunging.Goes(piece, striker.Doing, striker.Stands, new LungeTarget(met.At, met.Going));
    striker.Yaw = goes.Yaw;                                         // toward them until the commitment, and then no more
    striker.Moves(goes.By + striker.Doing.Goes());                  // walls and other bodies stop it
    if (striker.Doing.Is != DoingIs.Strike || hasMet) continue;     // it meets each person once
    LungeNear near = cut.Near(striker.Doing.IntoStrike, striker.Stands, met.At, met.Body, met.StruckAt);
    if (!near.Meets || WallBetween(striker, met)) continue;
    hasMet = true;
    Meets();                                                        // their guard and the nine steps, as above
}
```

- **He turns only until he commits himself.** Then the way is fixed, and he comes in along it. No value changes that.
- **How somebody is struck at belongs to them** (`StruckAt`), and not to the blow. For whoever sees it from inside the curve counts, and they have at least 0.37 seconds to get away: where the blow leaves less, he holds it longer. For everybody else the drawn weapon alone decides. A game may make a set of its own.
- **It is asked all through the strike, and at last at exactly the hit point.** Whoever walks into the blade is met a moment sooner. It meets each person once, and the game keeps whom it has met, because only the game knows whether a wall was in between.
- **The smear meets them a little before the hit point,** which is what they see and hear. A guard that they ask for in between and that is up by the hit point has to count. So a blow that has met you is kept until either is sure, by `Strikes` with `GuardsIn`, and by the ring itself.
- **It is asked from where he really stands.** If a wall, another body or a push stopped him on his way, he strikes short.
- **The lane and the smear have an upper and a lower end:** from his feet up to as high as the weapon is at the hit point, and higher by a leap. So nobody is met who stands on a wall far above him or far below. `Low` and `High` change that for a blow.
- **While he draws back and strikes, his feet are the blow's.** Whoever walks him gives his walking up from the beginning of the warning until the hit point, or the two pull against each other. Between two blows he walks as he likes, and `Lunging.Between` turns him.
- **Turning is four values** (`TurnValues`). The sets that the ring calls calm and sharp are its own data.
- **A shot commits itself by a rule of the game's.** It can turn its shooter with `Lunging.InWarning`, as the ring does.
- **A save keeps it:** `Lunging.Save` and `Lunging.Restore` keep a lunge under way in place coordinates, and `Strikes.Save` includes it for actors in a roster.

### Whose turn it is

[Who may hurt you next](fighting.md#who-may-hurt-you-next) is `Actors/Pressure.cs`. There is one `Pressure` for each person who is seen from inside, and one `Threat` for each who is after them. How much comes at once is the game's data (`PressureValues`). So are the sets that the ring calls adventurous and tactical, and the page has [a table of them](fighting.md#each-game-chooses-how-hard).

```csharp
Pressure pressure = new(new() { Pause = 2, AtOnce = 2, Knows = 5, UnknownLast = true, FirstMisses = true });    // on the one who is struck at
Threat threat = pressure.Adds();                                    // one for each who is after them

// In each step of the world:
pressure.Step(seconds);
if (!Pressure.Unseen(met.At, looks, striker.At) && !WallBetween(striker, met)) threat.Noticed();     // so is whoever is heard, or strikes

// Before a blow begins:
if (!pressure.HasTurn(threat, hitsIn: 1, late, patience: 2, coming)) return;                          // coming: what else is under way at them

// When somebody who shoots commits himself:
ShotSettled shot = pressure.Settles(threat, hitsIn: .6f, away, aimedLonger, coming);
if (shot.AimsOn) return;                                            // too near to miss on purpose
Vector3 way = Vector3.Normalize(met.At - striker.At), aim = met.At + Vector3.UnitY * 1.2f;
if (shot.Why != Spared.No) aim = WideShot.PastTheEar(met.At, way, WideShot.Side(way, met.Going) is 0 ? 1 : WideShot.Side(way, met.Going), met.Body.Radius, ear: 1.5f);
```

- **It knows nobody's place and nobody's blow.** Whoever has those hands in what would hit that person as things stand (`Coming`): the shots in the air first, and then what each of them is at.
- **Whoever is refused wants the turn from then on,** and those who aren't known about let them go first. `Threat.LetsGo` ends that.
- **`Hurt` begins the pause,** with the share of their health that a blow or a shot took. What hurts without one, such as a fall or a poison, isn't for it.
- **`Settles` is asked as the shooter commits himself.** From too near he goes on aiming and it is asked again. A first shot may hit once he has aimed for twice as long as he needs.
- **`WideShot` says where a shot goes that isn't meant to hit:** into the ground ahead of them where they see it, or past their ear. Then it flies like any other.
- **A save keeps** `Pressure.Left` and the `State` of each threat: since when they are known about, whether their first shot is used up, and whether they wait for their turn and for how long already. So loading changes nothing about who strikes next.
- **Time is what the game gives `Step`,** so in a world that waits standing still uses up no pause.
- **Not built:** a volley of which more than one ball may hit, a longer pause for whoever shoots from far away or badly, and shots from the far hill.

**With a roster** `Strikes` does all of that. The game says who has a pressure, and names whom its enemies go for. For everybody else nothing changes.

```csharp
public PressureValues? PressureOn(ActorId who, Actor actor) => who == player ? adventurous : null;   // asked often, so it is one that is kept

strikes.IsAfter(archer, player);                                    // sooner than their first blow, if the game wants it
strikes.Begin(archer, "shoot", at: player);                         // asks for the turn at whoever is named
strikes.FightIsOver(player);                                        // nobody is after them any more: only the game knows when
PressureState? kept = strikes.KeepsPressure(player);                // for a save, and Restores puts it back
```

- **`Begin` refuses a blow that has no turn,** and tells the mind so (`WhyMissed.NotTheirTurn`). A mind may simply ask again. The [log of blows](developer-tools.md) says it once. Whoever wants to know beforehand asks `HasTurn`.
- **A shot is always let begin.** `Attack.Settles` says how long before it leaves he commits himself: 0.4 seconds, if the game says nothing. Then it is settled whether it may hit, and nothing follows them any more.
- **A blow at nobody is never asked for a turn.** `at` is what names somebody.
- **Whoever is refused waits as long as he goes on asking,** at least once a second. That is over when he falls, sleeps, leaves or goes for somebody else. Those who aren't known about let others go first for `PressureValues.Patience` at most, 2 seconds if the game says nothing.
- **Nobody holds a turn.** What is under way is read from what everybody is doing at that moment. So a blow that ends in whatever way has given its turn back. Any attack at them is broken off when they leave, sleep or fall, as a lunge is (`NewsKind.BrokeOff`).
- **The pause begins with what another's blow or shot really took,** after the guard and the armour. Fire, poison, a fall and one's own harm don't begin it.
- **Whether they know about him** is asked at each step: is he in the picture, with nothing in between? They face where the roster has them face, so a game turns its player there. In a world that waits, `LooksAbout` asks it when they turn while it stands still.
- **If they can't see him,** his arm stays back longer and he is known about from then on. `Doing.Longer` says by how much, for the game to take off his wait.
- **A shot that isn't meant to hit goes where nobody else stands either,** friend or stranger. If neither side of them is free, it goes into the ground ahead of them, or before whoever is in the way. Whoever walks into it later is hit.
- **It belongs to a pair.** Of two who have a pressure, one may know about an enemy whom the other doesn't, and his first shot at each of them misses.
- **An enemy who is dead or removed is dropped.** Otherwise a fight is over only when the game says so.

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

### How a shot goes through cover

By itself a shot ends at the first thing it meets. A game that wants it to go on through a timber wall or a door says so in `IStrikeRules.Through`: how much further along its way the shot comes out, and how much of its force is left.

```csharp
GoesOn? IStrikeRules.Through(in ShotEnd met)
{
    float thick = ThicknessOf(met), left = met.Shot.Attack.Force - thick * Loses(met);       // stone takes all of it
    return left > 0 ? new(thick, left) : null;                                               // null, and it ends here
}

Blow? IStrikeRules.BlowOf(ActorId who, Attack attack, ActorId met, out string? why) => /* ... */ new Blow(HarmOf(attack) * attack.Force, attack.Name, who);
```

- **`met` is what `Ended` would be told** if the shot ended there. It is a wall, a door or something that can be struck, and never a person. Something that can be struck has been struck already (`Struck`), so the answer can go by whether that broke it.
- **It stays one shot.** What it goes through uses up its reach and its time, so it comes to the same however long a step is. It has one `Ended`, at its real end, and the log of blows says what it went through.
- **How thick something is, the game knows.** Until the shot is out it meets nobody, so an answer that is too long goes past whoever stands close behind. If it comes out in something solid, the game is asked again. After 32 things the next one stops it.
- **Only the flight asks,** so a game can cut the hole there. Whoever asks what a shot would meet never does.
- **A shot that isn't meant to hit goes through nothing.** Where it goes, only the way to the first solid thing has been looked at.

### How something is cast

A cast is an attack with a `Cast`. It goes through the same `Strikes.Begin`, and what it is for the player stands on [the page about casting](casting.md#2-a-cast). The fights in `tests/RustyWorlds.Tests/Actors/CastFightTests.cs` are a whole example without pictures.

```csharp
Attack heals = new("heals", Reach: 0, WindUp: .8f, Recovery: .4f) { Cast = new(CastTo.Oneself) { Holds = float.PositiveInfinity, HandsFree = true } };
Attack shock = new("shock", 2.5f, .4f, .3f) { Cast = new(CastTo.Somebody) { Harms = true, Slows = false } };      // BlowOf says what it does
Attack ball = new("fireball", 30, 1.2f, .5f) { Speed = 15, Cast = new(CastTo.Line) { Harms = true, Bursts = fire } }; // Bursts needs Blasts

strikes.Begin(who, "heals", holds: true);                     // warning, and then it stays in the hand
strikes.LetsGo(who);                                          // it leaves a moment later (Cast.Release), or as soon as it is ready
strikes.PutsAway(who);                                        // or not, and nothing is paid

bool IStrikeRules.LetsGo(ActorId who, Actor actor, Attack attack) => Pays(who, attack);            // now, and not before
string? IStrikeRules.Breaks(ActorId who, Actor actor, Attack attack) => IsSilenced(who) ? "silenced" : null;
void IStrikeRules.Casts(in CastAt cast) { if (cast.With.Name == "heals") harm.Heal(cast.By, 10, "a spell"); }
```

- **Refuse whoever can't pay in `AttackOf`,** with the reason. Whoever can't pay any more when it leaves the hand goes through the motion, and nothing comes of it.
- **`Casts` is "now",** for healing, opening, or laying a [zone](#a-place-that-does-something-to-whoever-is-in-it) at `cast.At`. What `Harms` somebody within reach goes the road of a blow after that, and what has `Bursts` goes off. One along a line is a shot, and `Ended` tells of it.
- **One that can go nowhere isn't paid for:** nobody within reach, a wall in between, or no ground there. The caster is told why (`NewsKind.Missed`).
- **It follows whoever it is meant for** until a little before it leaves the hand (`Attack.Settles`). Then it goes to where they were, so one can step aside. `Doing.Spot` is that spot, to draw a warning there, and `Strikes.SpotOf` is for showing a player where theirs would go.
- **What breaks it** is a stagger, a fall, death, sleep, and whatever `Breaks` says, which is asked at every step, also while it is held ready. A flinch does if `FlinchBreaks` says so. A mage whom a hammer doesn't stop is one who doesn't stagger, and that is for the step about force.
- **Held ready it lies beside everything else.** Whoever holds a spell is free to walk, run and use things. With `HandsFree` they can strike too, and with a drawn bow they can't. One is held at a time, and another takes its place.
- **`Doing.MayRun` is false** until it has left the hand, unless `Slows` is off. Whoever moves the body asks. Whether one can begin in the middle of a jump is for `AttackOf`.
- **Whose turn it is** counts those with `Harms`, as blows. One that is made ready to be held needs no turn until it is let go. Then it waits in the hand until there is one.
- **A game that waits or lets hours pass** gives `PlayTime` a line for a cast under way, as for a blow. What is only held ready takes no time, and the game decides whether it is still there afterwards.
- **A save has it:** `Strikes.Save` keeps casts under way, held ready and kept up, with their `Attack.Deed` numbers and what has been paid so far. Unknown names or absent/dead casters are dropped and reported by `Strikes.Restore`, while shots in the air are kept even if `By` is absent or forgotten by the ledger. After loading, if the player is no longer holding a key, call `LetsGo`, `PutsAway` or `Drops`.
- **What it costs,** measured on den-agents in a debug build: a step with a hundred people who all hold something ready 20 millionths of a second, with a hundred who are all casting 24, and with a hundred who all strike 20. None takes new memory.

### How something goes off

`Blasts` stands beside `Strikes` and is made with them. The game says what goes off, where and whose it is. Worlds finds whom it meets and how much reaches each, and from there it goes the same road as a blow, with the same steps. What a blast is for the player stands on [the page about casting](casting.md#1-a-blast).

```csharp
Charge powder = new(new Attack("barrel", 4.5f, 0, 0) { Push = 3, Heavy = true });       // how far it goes, and how hard it pushes
Blasts blasts = new(strikes, rules);                                                   // Strikes has it go on in its own step

blasts.GoesOff(new Burst(powder, place, at, by));                                      // a barrel, a trap. By is null when it is nobody's

void IStrikeRules.Ended(in ShotEnd end)                                                // a fireball bursts where it ends
{
    if (end.Shot.Attack.Name == "fireball") blasts.GoesOff(Burst.Where(end, fire));
}

Blow? IBlastRules.BlowOf(in Burst blast, ActorId met, float share, out string? why) => /* ... */ new Blow(70 * share, blast.Of.Name, blast.By);
void IBlastRules.WentOff(in Burst blast, ReadOnlySpan<BurstMet> met) => Crater(blast); // people have had their share, by the walls as they stood
```

- **Something thrown** is an attack with `Throws`. It leaves the hand at the end of its wind-up, and only then does `IStrikeRules.LetsGo` take it from the pack. Whoever is staggered before that still has it. `Blasts.Lights` lights it in the hand first.
- **It bounces off whatever stops a blow.** `IBlastRules.Bumps` is for what else it bounces off, such as a crate that moves.
- **Where it burns, which way it is turned, and its number** are in `Blasts.Lit`, for the game to draw it. The number stays the same until it goes off.
- **One blast sets off another** when `IBlastRules.Reached` answers with a charge. The game takes away whatever has gone off, in `WentOff`. If it doesn't, the next blast sets it off again.
- **A push is a push like that of a blow.** The game moves people by it as it does then.
- **Harm that is nobody's** has `ActorId.Nobody` as its owner in the steps of a hit. A step that looks up who struck finds nobody there.
- **Minds are told once** when something burns that would reach them (`NewsKind.AboutToGoOff`, with `News.Where`). Whether they run is the game's.
- **A save** has what burns (`Blasts.Save`, including each `Lit.Deed`), and `Strikes.Save` has blows, casts and shots in the air. `Blasts.Restore` accepts a nullable charge lookup and returns the names of any unknown charges it dropped.
- **When the game moves the beginning of its world,** nothing has to be done for what burns: it is kept in the coordinates of its place.

### A place that does something to whoever is in it

`Zones` stands beside [`Bodies`](effects.md) and gives and ends their effects: burning oil, ice, a cloud, a blessed circle. What a zone is for the player stands on [the page about casting](casting.md#3-a-zone), and `crossroads/Market` is a whole example.

```csharp
EffectKind burns = new("burns") { Every = .5, AtOnce = true, Takes = (_, _) => 1.5 };  // Every is the beat of the zone
ZoneKind oil = new("burning oil", burns, ZoneShape.Round(1.9f, 1.4f)) { Lingers = 1 };
Zones zones = new(ledger, roster, bodies, rules);

zones.Lay(oil, place, at, lasts: 45, by: thrower);                                     // LayWith has it go with somebody
new Due("zones", () => zones.Next, zones.Happen)                                       // a line of the clock, so that hours at once end it
zones.Step();                                                                          // each step, once everybody has moved
zones.FateChanged(change);                                                             // for one that ends with its owner (WithOwner)
```

- **The game answers six things** (`IZoneRules`), and each has an answer of its own to begin with: whom a zone spares, who keeps out of it, who takes no notice of it, whom it doesn't let in at all, whether it is at a certain spot, for a game whose own fire says where it burns, and what to do when it is over.
- **Who keeps out is asked again and again,** so the answer can change. Somebody who hasn't seen it doesn't. Somebody who has waited long enough (`HeldSince`) no longer does, and goes through.
- **A fire of the game's own** that burns at a few spots of a zone's shape is gone round just there: the grid asks `IsAt` for each cell. Say `zones.Changed(fire)` when a patch has spread or gone out, and say it of each zone that it is true of: the grid keeps what it has of the others. Heat that creeps on without a word is noticed as well, but later: each zone is asked about again within eight layings of the zones (`ZoneCells.KeepsFor`). Whoever says it of every change sets that to null, and nothing is asked twice.
- **How long somebody has been in one** is `Since`, for an effect that hurts more the longer they stay.
- **Whose it is** goes with the harm (`Blow.By`). Where two of a kind lie on one spot, that is whoever laid the first of those that still burn.
- **A campfire is `OfPlace`.** The game lays it each time it makes the place, and a save doesn't have it.
- **A save** has the others, from `Zones.Save`, with who is in which since when. Restore them after the ledger and before the first step.
- **Whether somebody may lie down to sleep there** is the game's to ask: `Shunned` says whether they keep out of a spot.

**To go round one, a walker needs three things:**

```csharp
WalkGrid grid = new(spatial, session, config, doors, new ZoneCells(zones, roster));    // one grid for everybody
Wayfinder ways = new(ground, new WalkRules
{
    Crowd = crowd,
    MayStep = zones.MayStep,                                                            // nobody who keeps out is walked or pressed into it
    LeavesOut = zones.LeavesOut,                                                        // whoever hasn't noticed it walks as if it weren't there
});
Vector3 goal = zones.WayOut(who, grid, search) ?? whereTheyWereGoing;                   // each step: whoever stands in one that they know of gets out
```

- **The grid makes it dear and doesn't close it,** or nobody could go through. `ZoneKind.Costs` makes one kind dearer than the others.
- **Each person leaves out zones by themselves.** Whom a zone spares, and whoever takes no notice of it (`IZoneRules.Ignores`), walks as if it weren't there. By itself that is everybody who doesn't keep out of it. It can change while they walk, and they look for their way anew then. Whoever knows of one fire doesn't go round another that they never saw.
- **Daring isn't the same as not noticing.** Somebody who has waited long enough no longer keeps out. If `Ignores` stays "no" for them, they still go round where they can, and otherwise take the shortest way through.
- **Learning of it on the way** needs nothing more: from then on they go round, and if they stand in it, `WayOut` leads them out. The same goes for one that is laid under somebody.
- **Give each walker a `WalkRoute`.** When fire lies across the only way there is, a search looks through the whole neighbourhood before it accepts that. Twelve people who asked at every step made fifty seconds of the market take 11 seconds to work out, and with a route each it took one.
- **One that goes with somebody isn't in the grid,** which would have to be published at every step. Walkers stop before it, and whoever it comes upon gets out of it.

**A danger is not the same as a ward that keeps out.** Fire and gas hurt, and somebody may go through if they must. A ward lets nobody in who isn't its mage's. The game says so in `IZoneRules.KeepsOut`, which nothing does by itself:

| | A danger they know of | What keeps them out |
| --- | --- | --- |
| They walk, or are pressed by a crowd | not in, until the game says that they dare | never in |
| They stand in it as it is laid | they get out (`WayOut`) | they may stay or leave, and not come back |
| They flee from another danger | in only when `WayOut` finds no other way | never in |

Where walls and wards leave no way out of a danger, `WayOut` gives the spot farthest from its middle, and they stay there. A game that finds its own way out, and never asks `WayOut`, has it as before: whoever is in one danger may go into any other. Give a ward `Costs = 10_000` or so. With the grid's ordinary price somebody would take the ward for a shorter way than a long one round it, and stand before it for good.

**Blows and lunges take no notice of zones.** A blow is not a step: whoever stands before a ward can strike over its edge and be struck. If a game wants a ward to stop blows, it refuses them where it says what a blow does (`BlowOf`). A lunge or a leap carries a body without asking `MayStep`, so the game asks it in its `Comes`, after its walls:

```csharp
Vector3 to = StopsAtWalls(who, way);                            // he stops before a ward or a fire, and still strikes
roster.Walk(who, zones.MayStep(roster.WalkerOf(who), to) ? to : roster.StandingOf(who).Feet, step.Yaw);
```

**What changes for a game that had two grids,** one with the zones and one without:

- `ZoneCells` on both grids as they were plays the same to the last bit. A game that changes nothing gets that.
- On one grid, people queue with each other at narrow places whom two grids kept apart. So they walk differently from the first moment on, and a game's recordings of a crowd have to be made anew once. In Crossroads' market they get about as well as before: as many trips, and as long in the fire and standing about.
- The second grid is saved: in a town of 26 m radius about .15 s each time the grid is derived, and in one of 60 m about .9 s.

**What it costs,** measured in a debug build unless it says otherwise: a step with a hundred people and five zones .1 ms, and no new memory. A zone that comes, goes or changes has its cells published anew: for burning oil that takes about .1 ms, and for a box of 20 by 20 m on cells of a quarter of a metre 3.5 ms, or 8 when the game's own fire burns nowhere in it. A search for a way that leaves zones out takes .11 to .17 ms where one that leaves out nothing takes .07, and the crowd's step for a hundred people who each leave out others .42 ms instead of .38. A way out is found with the first search or two in the open. For somebody who is shut in it takes about 3 ms in a release build, once each time a zone changes, and only one such person is served in a step.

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

Dagger's paths start at `src/WorldRpg.Rulesets.Daggerfall/Combat/` and Wandering's at `src/CraftSurvive.Game/Modules/`, both on their `worlds` branches, where nothing else is said. Those of Worlds start at `src/RustyWorlds/`.

| | Dagger | Wandering | Worlds and Crossroads |
| --- | --- | --- | --- |
| Times of a blow | `DaggerfallPlayerAttackClock.cs`, `DaggerfallAttackTuning.cs`; `src/WorldRpg.Kit/Combat/AttackExecution.cs` | `Combat/CombatModule.cs`, `Creatures/HunterRules.cs` | `Actors/Strikes.cs`, `Actors/Doing.cs` |
| Casting | `src/WorldRpg.Rulesets.Daggerfall/Magic/DaggerfallCasting.cs` | `Chemistry/ChemistryCasting.cs` | `Actors/Cast.cs`, `Actors/Strikes.Casts.cs`, `Actors/Doing.cs` |
| What it meets | `src/WorldRpg.Kit/Combat/ActorContact.cs` | `Combat/StrikeRules.cs`, `Combat/PlayerStrike.cs` | `Actors/Lunge.cs`: an enemy's blow at you. `Actors/Strikes.cs`: an arc across the floor, which becomes a path |
| Hit to wound | `DaggerfallContactDelivery.cs` | `Rpg/CombatRules.cs` | `Actors/HitSteps.cs`, `Actors/Harm.cs` |
| Guard | `DaggerfallContactGuard.cs` | None | `Actors/Guard.cs`; what is around it in `crossroads/Ring/` |
| Force | `DaggerfallStrikes.cs`; `src/WorldRpg.Kit/Actors/ActorReactions.cs` | `Creatures/CreatureModule.Combat.cs` | `Actors/HitSteps.cs`, `Actors/Doing.cs`. Moving the body is the game's |
| Feel | `DaggerfallStrikeFeel.cs` | `Combat/FirstPersonHeldView.cs` | None. Engine: `Rusty.Engine.FirstPerson` |
| The dead | `src/WorldRpg.Rulesets.Daggerfall/Items/DaggerfallCorpseLootModule.cs` | `Creatures/` | None |
| Turns | `src/WorldRpg.Kit/Ai/PursuitCoordinator.cs` | None | `Walking/MeleeCircle.cs`: who may come close. `Actors/Pressure.cs`: who may hurt you next, and which shots may |
| Places that hurt or help | Campfires; see [effects](effects.md) | Spores in the ruins | `Living/Zones.cs`, `Living/Zone.cs`; the way round them: `Living/ZoneCells.cs`, and out: `Living/ZoneExits.cs`; `crossroads/Market/` |
| Far fights | None | None | `crossroads/Causeway/SmallFight.cs` |
