# Fighting

This is a proposal, and parts of it are built. The [four border cases](#what-crossroads-has-to-show) have been tried and hold, and [the ring](#the-ring) can be played. A game can take from Worlds [the guard](fighting-in-code.md#how-a-game-takes-the-guard), [what somebody is doing](#what-somebody-is-doing), and [the nine steps from a hit to a wound](#from-the-hit-to-the-wound) with the push, the flinch and the stagger, and [an enemy's blow at you](#an-enemys-blow-at-you) with its curve, how he turns and when he commits himself, and [whose turn it is](#who-may-hurt-you-next). Patch chose on 2026-12-27 that the ring's enemy becomes shared code. Nothing else is built until Patch agrees. He has answered every question so far ([what he decided](#decided-so-far)), and none is open. The numbers are first guesses, and the ring is there to find better ones.

New since then:

- [What somebody is doing](#what-somebody-is-doing) is one state, and the animation follows it.
- [Whose turn it is](#whose-turn-it-is) now covers arrows and shots as well, and whether you know about the one who strikes.
- [A fight half near and half far](#a-fight-half-near-and-half-far) has the rules that came of trying it.

Everything in code, and what becomes of Dagger's, is on [a page for whoever builds it](fighting-in-code.md).

**The idea:** every blow has a warning, a strike and a recovery, whoever deals it. It has one clear moment at which it lands, and it can be escaped until then. From there to the wound the steps are always the same, and each game puts its own numbers and formulas into them.

It is Dagger's way of fighting, opened up for everybody. Today much of it belongs to the player alone there, and Wandering's cone and dice were only test code. A new game needs it for soldiers who fight each other, near you and far away.

What you would notice first:

- In Wandering a blow lands when the blade meets the wolf. No dice are thrown for it, you can block, and bigger beasts give way less.
- In Dagger a step aside or back gets you out of an enemy's blow. Others can block and push as you do.
- In both, a fight is still going on when you load a save made in the middle of it. An arrow that was in the air still lands.

## Decided so far

Patch, on 2026-12-25:

1. **A guard is certain** from the front, and not a chance. As suggested.
2. **Blows can push you,** and very heavy ones stagger you. As suggested, and tried in Crossroads first.
3. **Anyone can block who can show a guard,** person or creature. It is a switch on each character.
4. **Wandering's accuracy, evasion and agility** change as suggested, and stay easy for the game to change later.

5. **How an enemy turns in a fight is a set of values** and not a rule. A game that wants hard fights has them turn fast, one that wants a calm walk has them turn smoothly ([how he turns](#how-he-turns)). This takes the place of what he decided on 2026-12-24, that nobody turns during a blow.

6. **What somebody is doing is one state** that changes at once, with times from the game's files. The animation follows it and may be a few frames late. That an enemy in Dagger flinches and hits you all the same was never meant ([what somebody is doing](#what-somebody-is-doing)).

7. **A guard costs nothing at first** and then more and more. Raised in time it can go on for ever, held all the time it can't ([what a guard costs](#what-a-guard-costs)). He decided this after playing the ring with a flat cost.

He also said yes to building [the ring](#the-ring), and to trying the [four border cases](#what-crossroads-has-to-show) with the blows that Worlds has today.

He wants the circle round a fighter moved over from Dagger, and enemies you can't see to strike less often and miss more. It mustn't get cartoonish, and it mustn't pay to look away. [Whose turn it is](#whose-turn-it-is) is the proposal for that. It can be tried in [the ring](#several-at-once-in-the-ring), and he hasn't yet.

For an enemy's blow at you he had the idea of the [smear](#the-smear). For [your blow at them](#your-blow-at-them) the crosshair decides who is hit, and the blade which way they go.

He wants all of a fight's rules in one place, with what is special for a first-person player in there too. Fighting gets a longer design phase than the other pieces.

## Why

- **The same thing is written several times.** In Dagger your blows and an enemy's have separate clocks and find their target in separate ways. In Wandering your blow is a cone with a roll, and a bite only asks whether you are still close.
- **A save forgets a blow.** Neither game keeps a swing or an arrow. Whoever saves and loads with an axe above their head has escaped it.
- **Weight counts for half.** In Dagger only your blows push. In Wandering a maul throws a rat and an axe-beak equally far.
- **Nobody had tried a battle that is half near you and half far away,** and Chaos needs it before anything else here. By now it has been tried with two or three people, and with [ten against ten](far-fights.md#ten-against-ten).

## A blow

| Part | What happens | What can still change it |
| --- | --- | --- |
| **Warning** | The arm goes back. You see and hear that it is coming. In it the striker commits himself, and then the direction is fixed | The striker is staggered, knocked down, held or killed: no blow. An enemy may still give up. You can't take yours back |
| **Strike** | The blade goes along its path and meets who is there | Step aside, get something solid between, or have your guard up |
| **Recovery** | The arm comes back | Your guard may cut it short. A blow asked for early follows it, as part of a chain if the weapon has one |

- **One clock for each blow.** What you see, the sounds and the harm all follow it ([what somebody is doing](#what-somebody-is-doing)).
- **Nobody turns once he has committed himself.** When that is, each game says ([how he turns](#how-he-turns)). Your own goes where you look at its hit point.
- **An enemy is seen to mean it.** He stands, gets ready, holds, strikes fast, recovers, and stands again. Patch, on Dagger's orc: "the orc's attacks still need adjusting so they have more intention and pause before executing… needs more of a idle, shift to preparing to strike, then fast strike, then recovery and then idle." For it he chose a blow that lands 1.0 seconds after the first movement: 0.40 up, 0.48 held and 0.12 for the strike. Then 0.60 of recovery, and 1.2 to 2.0 seconds of standing.
- **It costs what it costs when it begins,** whether it meets anyone or not.
- **Tap and hold can be two different blows,** as [actions](actions.md) has it. A heavy one is drawn back for as long as you hold it, and that takes time. What holding does belongs to the thing in your hand: Wandering's pickaxe digs on, and a gun is aimed.
- **The game's list says what a blow is:** its times, path, reach, cost, how many it can hit, and what may follow it. A kick, a bite and a spear are lines on that list. So are a drawn bow and a spell being cast, which have no path. That way none of them can start in the middle of another.

## What somebody is doing

**Everyone is in exactly one state at a time,** you too:

| State | Ends when |
| --- | --- |
| **Free** | They begin something |
| **Warning, committed, strike, recovery** | Its time is up, and the next one follows |
| **Guard** | They let go, or are out of breath |
| **Flinch, stagger** | Its time is up. Then they are free |
| **Down** | They get up, if they can |

- **It changes at once, and everything in the fight asks only the state.** Nothing asks the animation, not even whether it has ended.
- **The hit point belongs to the state.** When the state goes, the blow goes with it. Dagger keeps the hit point on a list beside it, and that is how an enemy who flinches still hits you.
- **The next blow begins only when the hands it needs are free.** Every attack names the hands it takes — `Right`, `Left`, `Both`, or `None` — and what says nothing takes `Both`, so a game that wants one thing at a time sees no change. Each hand has its own clock (warning, strike or release, recovery), while health, flinch, stagger, fall, death, parry openings, pushes, lunges and whose turn it is stay one for the whole person. On 2026-12-29 Patch chose fully independent hands: both hands can act at the very same moment (such as swinging a sword in the right while casting a bolt or keeping a shield up in the left), a two-handed rifle or tool can lend its support hand between shots (refusing the next two-hand shot while the left hand is still casting or recovering), a stagger or fall ends both hands without recalling shots already in the air, a flinch breaks each lane by its own rule while keeping both hands from starting anything new, and a parry opening holds both hands from new starts until it is over. The wait between two blows counts from the end of the last. There is no second clock beside it.

**What you see is what is true.** No blow counts while its striker is shown doing something else. So a light hit does one of two things, and each enemy has a switch for it:

- **It is strong enough.** He flinches, and his blow is gone. Another such hit within a second doesn't make him flinch again, or quick cuts would hold him for ever.
- **It isn't.** He stays in his blow, and you go on seeing it, with a small jolt over it at most.

**The animation follows.** It is given the state and how far along it is, and may take a few frames to blend from one motion into the next. How long is a value, at first 0.08 seconds. That is short against a warning of half a second, so the warning is always seen. It never delays the state or makes it longer.

### Where the times come from

**From the motions, but not while you play.** A tool reads each motion beforehand and writes down how long it is, when the arm is all the way back, when the strike begins, the hit point, and which way the weapon goes there. The game loads those values like any others.

- **Who marks the hit point:** the tool finds it, from how the hand or the jaw moves. Whoever makes the motion looks at the frame it found, and corrects it if it is wrong. Dagger has the beginning of such a tool. It finds when the arm is back and when the blow meets, for its enemies' melee blows.
- **A motion without marks can't be used for a blow.** The check says which one it is. The game doesn't guess.
- **A game may set times of its own.** Then the motion is played faster or slower, piece by piece, so that it fits. The strike of a slow axe can be made quicker without a new motion.
- **A small test compares the two.** If a motion was changed and its values weren't, it fails and names the motion. Where a game's own times stretch a motion to more than twice its length or less than half, it says so too.
- **Shots, flinches and spells get their times in the same way.** In Dagger those still come from the old flat pictures, or from one number for all. And an enemy's spell gets a warning, like everything else that hurts.

## What it meets

**Everyone's blow has a path through the air:** a cut from one side to the other, a thrust, an overhead blow, a bite in front of the jaws. Whoever stands in it is met, unless a wall or a shut door comes first. Nothing is rolled for that. Between two whom you watch from outside, the drawn blade really crosses a body. So they have to come nearer to each other than one has to come to you, or a short blade ends in the air between two others ([how near](fighting-in-code.md#how-an-enemy-comes-at-you)). When you are struck at, or strike, that doesn't feel right, and the next parts say what counts instead.

- **A body is what the game says it is:** one box for a wolf, or one for each limb. It has the size you see, but the drawing itself is never asked. So a fight goes the same way with the graphics turned down, or with nothing drawn at all.
- **Whom it goes past:** the striker's own side, always. Townspeople, unless the striker aimed at them. Nobody else. That only says whom it touches. Whether they can die of it is asked [later](#from-the-hit-to-the-wound).
- **How many it can hit** belongs to the attack. Most hit one. One of Wandering's weapons can hit up to three.
- **Pointing help turns you, and never the blow** ([actions](actions.md)).
- **A long creature strikes from its front, and sees from there.** Where a wall stands between its middle and its front, as when it has its nose through one, both go from the middle, or it would bite people on the other side. Dagger does it so. Worlds has no long bodies yet.

**An arrow is a thing on its way.** It has a speed, may drop, and meets the first body or wall. It stays its shooter's, whatever becomes of them. A gun is the same with a very fast shot, a wider spread and a kick. Whether it uses ammunition is the game's choice.

## An enemy's blow at you

**In first person the drawn blade can't decide alone.** A man's arm and sword together reach about 1.4 m. For the blade to cross you, he would have to stand closer than that, and you would be looking up his nose. With Dagger's camera, looking straight ahead, this is what you see of him:

| He is | What you see |
| --- | --- |
| 1.2 m away | From the belt up, and nothing that is raised above 2.4 m |
| 1.8 m | From the knees up, and the whole of a raised axe |
| 2.4 m | Nearly all of him |

So two things help, and it takes both:

1. **He comes in with the blow.** While he threatens you he stands 2.4 m away. The blow brings him to 1.8 m, and then he goes out again.
2. **The blow reaches further at its climax,** like the smear in a cartoon. That is Patch's idea.

If he only came in, he would have to come up to 1.2 m. If the blow only reached further, it would hit you from 2.4 m with the blade a whole metre short.

### Each blow has its own shape

**That is what gives a blow its character.** Patch, after playing the first ring: "when this collision is handled too nebulously as a cone in fp melee then enemy blows have no character". So there are no cones.

| | Where it counts | What gets you out | What it is like |
| --- | --- | --- | --- |
| **From above** | A narrow lane ahead of him | A small step to either side, or back | The easiest to step out of. So it can hit hardest |
| **Thrust** | A lane that is longer and narrower still | Aside | Reaches farthest |
| **Swing from the side** | Where the blade is, and a little ahead of it. It goes round with it | Back, or far enough the way it swings. Never toward where it comes from | Catches whoever steps the wrong way |

**Worlds gives the shape. What goes with it is each game's own:** how much it hurts, whether it staggers, what it costs. Each kind of blow has room for all of that. That one from above hurts more than a swing is an example and not a rule.

### The smear

The check follows the blade, and how far it reaches changes during the strike. This is a blow from above that takes 0.12 seconds to come down:

| | How far it counts, from the middle of him |
| --- | --- |
| **First third of the strike** | 1.4 m, exactly as far as the blade is drawn |
| **After that** | It shoots forward, from 1.4 to 2.2 m |
| **Hit point** | 2.2 m, once. Then it is over, and the rest of the swing is only drawn |

![The strike from above at three moments, and where four players stand at the hit point](fighting-smear.svg)

- **A blow that goes straight at you grows forward and never sideways.** It goes the way he committed himself to, in a lane as wide as the blow: 35 cm to either side of its middle. Beside the lane only the drawn blade counts.
- **A swing from the side carries the blade on along its own line** and goes round with it. Its front runs 16 degrees ahead of the blade, as in a drawn smear. It is all the way out after 0.6 of the strike, before the blade comes to where you stand. Otherwise whoever steps into the swing would slip past the end of it.
- **The hit point is easy to know.** The weapon is in the middle of your view, its tip about 40 cm in front of your eyes. The sound, the jolt and the harm come then. It never goes through the camera.
- **It meets you once.** Whoever has been met is on the blow's own list, whether the blade or the smear got them. Whoever walks into the blade is met by it a moment sooner.
- **In a lane it asks for the middle of you,** never a shoulder that you can't see. The blade alone may touch any part, and so may the smear of a swing, because it comes across your whole view.
- **A wall, a post or a shut door** between him and the middle of you stops it.
- **It counts from his feet up to as high as the weapon is,** and higher by a leap. Half a metre up a slope or a step saves nobody. On a wall 2.5 m above him, or as far below, you aren't met. Each blow may have its own upper and lower end.
- **The length of a step doesn't matter.** The step in which the hit point falls asks at exactly that moment.

What you see, if he is where he means to be and strikes from above:

| You | What happens |
| --- | --- |
| **Stand still** | You are hit, always, unless something turns it aside |
| **Step aside early,** just after he committed himself | The weapon comes down beside you. Missed |
| **Step aside late,** in the last tenth of a second | You are still in the lane. Hit |
| **Step back early** | The tip passes well in front of you. Missed, once you are 40 cm further away |
| **Step back late** | The smear still gets you. Hit |
| **Go in past his shoulder** | You are beside the lane. Only the blade itself can get you |

And when he swings from the side:

| You | What happens |
| --- | --- |
| **Stand still** | Hit |
| **Step toward where it comes from,** early or late | You stepped into the swing. Hit, and sooner than if you had stood still |
| **Step the way it swings, early** | It ends before it gets to you. Missed, once you are 70 cm away |
| **Step the way it swings, late** | Hit |
| **Step back early** | It passes in front of you. Missed, once you are half a metre further away |
| **Step back late** | Hit |

**Each blow has values of its own,** and his arm shows you which is coming:

| | Drawn | At the climax | How wide | All the way out | Meets you if you stand still |
| --- | --- | --- | --- | --- | --- |
| **From above** | 1.4 m | 2.2 m | 35 cm to either side | At the hit point | 0.04 s before the hit point |
| **Thrust** | 1.5 m | 2.4 m | 25 cm to either side | At the hit point | 0.05 s |
| **Swing from the side** | 1.4 m | 2.0 m | 16 degrees ahead of the blade | At 0.6 of the strike | 0.02 s |

Together with the moment when it begins to grow, at 0.35 of the strike, those are all the numbers of the curve. The [ring](#the-ring) shows them from above, moment by moment.

### When he commits himself

From that moment the direction is fixed and nothing follows you. That is a rule, and no value changes it. When it comes is one of the values for [how he turns](#how-he-turns).

**It has to leave you enough time.** The step that saves you takes 0.1 seconds at Dagger's walking pace, and most people need about a quarter of a second to react. So there have to be about 0.37 seconds between his commitment and the first moment at which the smear can meet you, which is a little before the hit point. If he commits himself when his arm is all the way back, today's times in Dagger leave you 0.31 with a person and 0.24 with a beast. Both would have to hold a little longer.

### How he turns

**Fast turning is hard to fight, and looks a bit goofy. Smooth turning looks right, and lets you walk round him.** So each game chooses, and so can each enemy in it. Four values say it all:

| | Calm | Sharp |
| --- | --- | --- |
| **How fast he turns in the warning** | 60 degrees a second | 300 |
| **Until when** | 60% of the way through the warning | Until his arm is all the way back |
| **How fast between two blows** | 150 degrees a second | 540 |
| **How long until he turns at full speed,** and until he stops again | 0.25 s | 0.05 s |

- **Calm** is for a game in which you mostly explore. If you walk round him at 1.8 m with Dagger's pace, you go by 110 degrees a second. He can't keep up, and strikes past you.
- **Sharp** is for a game in which fights are meant to be hard. He keeps up with you until he commits himself, and walking round him is no free lunch.
- **"Until when"** can be anything from the start of the warning to a little after his arm is back. If that leaves you less than the time below, he holds the blow for longer. The value never takes that time from you.
- **He strikes the way he faces at that moment,** also when he hasn't finished turning. So the drawn body and the blow never disagree.

Both sets are first guesses for [the ring](#the-ring).

### What this costs

- **Ground.** Everyone needs room to come in and to go out again. Where he can't go back, he stays and guards.
- **Corridors and close up.** If you walk right up to him, he uses a short blow without a smear: a shove, the pommel, an elbow. If he has none, he steps back first.
- **Whoever never stops walking.** In 0.37 seconds you walk 1.3 m, so whoever circles all the time is out of every lane. An enemy may therefore aim ahead: at the place where you would be if you just went on. Then it takes a change to get away, such as stopping or turning round. How far ahead is a value of each enemy, and at first it is nothing.
- **Several at once,** and one behind you. Only a few have their turn, and two hit points on you are never closer than 0.3 seconds, or no guard and no step could answer both. More in [whose turn it is](#whose-turn-it-is).
- **Rats.** Looking straight ahead, you only see a rat from 2.1 m on. It threatens from 2.4 m and leaps 1.4 m, up into your view. So its jaws need only a short smear, from 0.4 to 1.4 m.
- **Giants.** A head 4 m up only comes into the picture at 3.7 m. He stays there and doesn't come in, because his club is drawn 3.3 m long. His smear goes to 4.1 m, and from above 60 cm to either side. You get away far back, or in past his legs.

### Two who aren't players

**The same curve, only flat.** From the side you would see a gap, so it doesn't grow: they come in until the blades really meet, about 1.3 m apart, and the drawn blade decides, on any part of the body.

**The values belong to whoever is struck at.** Nothing asks whether that is the player. "Seen from inside" is a set of numbers, and whoever is fought in first person has it. In a game with the camera behind the player, the player would have the other set.

| First guesses, for the [ring](#the-ring) | Seen from inside | Seen from outside |
| --- | --- | --- |
| A man with a sword threatens from | 2.4 m | 2.4 m |
| His blow brings him to | 1.8 m | 1.3 m |
| The smear | As the blow has it | None |
| What has to be in its way | The middle | Any part of the body |
| At least between commitment and the first moment it can count | 0.37 s | As the motion has it |
| At least between two hit points | 0.3 s | Nothing |
| A warning from behind | Half as long again, and a sound | As usual |

## Your blow at them

**The crosshair decides whom you hit.** This is Patch's rule. The weapon in your hand is there for the look and the feel, and has no say. At the hit point one line goes straight out from your eyes, as far as the weapon reaches. Whoever is under the crosshair and in reach is struck, and nobody else can catch the blow before them. The place on the body is where the line meets it.

- **If nobody is under the crosshair,** the line is tried once more, 10 cm thick. So a blow that just grazes somebody still counts. That is a value of the weapon. It never turns your view or the blow.
- **It doesn't add up with [pointing help](actions.md).** That help turns your view before the blow, by as much as you have set for your mouse or controller. If it has brought somebody under the crosshair, the thicker line is never asked for.
- **If a beast holds you,** the crosshair still comes first: aim at another one, and that one is struck. Only when neither line meets anybody does your blow go to whatever holds you, wherever you look. So you can always strike at what hangs on you, without turning to it. It is the same press and the same swing.
- **Some weapons can hit several.** That is off unless the attack has a width. Then the one under the crosshair is struck first, and after that whoever stands beside them within the width and in reach, from the middle outwards.
- **A long blade (2.3 m) just reaches somebody who threatens you.** With a short one (1.9) or your fists (1.6) you step in, or strike when he comes in.
- **You can see whether someone is in reach:** the crosshair changes when a blow now would strike them. That can be turned off.
- **A miss is plain:** the blade goes through, with the sound of air and nothing else.

**The blade decides which way they go.** Swing from right to left, and they are thrown to the left. [Everyone's blows](#which-way-they-go) do that, and it is what tells you most that you have hit.

## What we take from other games

**Dark Messiah** is the one we know best. The rusty-bridge project measured how it really decides its blows. It is old and has its quirks, so this is a strong example and not a rule book.

| What it does | Do we take it? |
| --- | --- |
| Your swing isn't the drawn blade. It is a fan of lines from just above your eyes, 3 m long all the time, and the first contact counts. When the drawn blade was tried instead, it struck legs where the game strikes heads | **Changed.** From the eyes, yes, but not as a fan. Somebody at the edge would catch the blow you meant for the one in the middle |
| One more line goes straight ahead at the hit point | **Taken.** In ours it is the only one |
| An enemy's blow is asked once, at one moment | **Taken** as the hit point. Before it, our drawn blade counts too |
| That blow is aimed at you as you stand at that moment, if you are anywhere within 72 degrees of where he faces. So a step aside hardly ever helps, and only distance does | **Left.** It is what feels terrible. Ours is fixed at the commitment |
| An orc's blow counts to about 2.2 m, from the middle of him to the middle of you | **Taken.** We had come to the same number |
| Orcs hang back, mostly around 3 m, and their two lunges carry them 2 to 2.4 m. Their other blows hardly move them, and for some they stand under a metre away | **Changed.** Every blow of ours comes in a little, and nobody starts from right in front of you |
| An orc picks a blow that lands from where it stands | **Taken,** for minds |
| It waits 1 to 4 seconds between attacks, and 0 to 2 when enraged. In fact about 3 pass from one to the next | **Taken** as the ring's first numbers |
| It parries four in ten quick cuts. Heavy ones can't be parried, and it dodges about one in seven, at most every 15 seconds | **Changed.** Whether it raises its guard may be a chance. Once you see the guard up, it holds. What a heavy blow does to a guard is already decided: it costs more |
| While it dodges, nothing can touch it | **Left.** Whoever dodges is safe because they are somewhere else |
| A light hit makes it flinch and doesn't stop its attack. A heavy one does. It doesn't flinch twice within a second | **Taken.** It is our force against weight |
| Its stamina never comes back, and at nothing it is as weak as when wounded | **Left.** Ours comes back |

**From others,** as their makers tell it on the wiki, under "First-person melee":

- **Avowed** pulls you softly into line with an enemy. We don't do that in the blow. [Pointing help](actions.md) does it before, as strongly as you have set it. Avowed also shakes the display and not the view, because a shaking view disorients. Our view leans a little, and that can be turned off.
- **Vermintide's** enemies react differently to each weapon and from each side. We take that. It tells you the most, and costs no fairness.
- **Chivalry 2** is a warning: a reporter saw swings that seemed to miss and still hit.

**On being shot at,** two sources. [Whose turn it is](#whose-turn-it-is) says what we do differently.

- **Sergio Ocio Barriales** in Game AI Pro 3 ([chapter 33](http://www.gameaipro.com/GameAIPro3/GameAIPro3_Chapter33_Using_Your_Combat_AI_Accuracy_to_Balance_Difficulty.pdf)): everybody may shoot, and only one shot may hit once a pause is over. All others miss on purpose, at something you can see. **Taken.** His pause changes when you crouch, take cover or look away. **Changed:** in ours a wall really stops a shot, so cover needs no number, and looking away doesn't make the pause longer.
- **BioShock's** enemies were meant to miss with their first shot, says [Ken Levine](https://www.gamedeveloper.com/design/tricks-of-the-trade-devs-reveal-how-their-games-fool-players). [PC Gamer](https://www.pcgamer.com/enemies-in-spec-ops-the-line-never-actually-throw-grenades-and-other-game-design-secrets) adds that it was a bit more complicated. **Taken,** for whoever you don't know about.

## From the hit to the wound

Always in this order, for everyone. A game puts a formula into each step, or leaves it empty.

| | Step | Dagger | Wandering |
| --- | --- | --- | --- |
| 1 | May it hurt them at all? | Not allies, nor whoever is immune to that metal | Not you in your moment of safety |
| 2 | They know who struck. Had they noticed? | Your blow on somebody unaware counts for more | They may turn on you |
| 3 | Is it turned aside? | Guard for certain from the front, dodging by chance. Blades wholly, blunt weapons by half. Each part of a beast's attack can fail against your reflexes | Guard |
| 4 | How hard is it? | Weapon, strength, skill, heavy or winded | Weapon and might |
| 5 | Is it critical? | Heavy blows and the last of a chain | Its own rule |
| 6 | Armour | On one part of the body, which is rolled | A share by kind of harm |
| 7 | The harm | Through the one way to be hurt ([actors](actors.md)) | The same |
| 8 | What stays behind | Poison, illness, wear | A grab, numbness |
| 9 | The push | Force against weight. Only your blows have it today | A fixed distance today |

**A game hears of every meeting,** also of one that hurt nobody. In Dagger a blow that was turned aside trains your skill, and a kick still pushes.

**Protected from dying isn't protected from harm.** A townsman whom a blow does meet goes through every step like anyone else. In step 7, harm that would have killed him leaves him down, and more of it while he is down doesn't change that ([actors](actors.md#hurt-but-not-killed)). It is the same near you and far away, whoever strikes. Only a deliberate act can kill him, and no blow is one.

**What stays behind is an effect** as [that page](effects.md) has it. Poison wears off with the hours. A grab lasts as long as the beast holds on.

**Force against weight** has three results: they flinch, they stagger and lose the blow they were drawing back for, or they fall. A push moves a body along the floor and never through a wall. Whoever is pushed off a ledge falls, and the fall hurts. Swimmers are only held up, and whatever is rooted stays where it is.

**A guard** takes a moment to rise, and a tap shows a whole short one. What comes from the front it stops for certain, a blunt weapon by half. At first it costs nothing, and then [more and more](#what-a-guard-costs). When you are out of breath it falls.

**Anyone can guard who can show it.** It is a switch on each character, for people and creatures alike. A man with a shield has it. So does a magical creature with an effect that shows its block. A giant snake doesn't, and neither does a man who has no pose for it.

**You can be pushed too.** A push moves you as it moves others. Only a heavy blow from something much heavier than you staggers you. That is tried in Crossroads before either game turns it on.

### What a guard costs

Patch, on 2026-12-25, after playing it with a flat cost: "It should have a grace period where it takes time to start costing anything rewarding responsive blocking compared to holding it all the time. As it starts costing it should ease it with accelerating cost towards its normal cost so it feels smooth." And: "unlimited blocking should essentially be possible but that's only with timing and not a perpetual turtle mode."

So one number says how tired the guard is, from 0 to 1:

- **For a while after it goes up it is fresh,** and the number is 0. Then it grows, slowly at first and faster towards the end, up to the whole cost.
- **Both costs go by it:** what holding the guard costs each second, and what each blow costs that it stops, a heavy one most. A fresh guard stops a blow for nothing, and can't break.
- **While it is fresh, your breath goes on coming back.** From the moment it costs something, it doesn't.
- **It gets fresh again only while it is down,** about as fast as it tired. If it were fresh again at once, quick tapping would be a guard for ever that costs nothing.
- **It is the same for everybody who can guard,** each with their own numbers.

**The numbers belong to each game.** They decide how a fight plays:

| | A long fresh time | A short one |
|---|---|---|
| **What you do** | You raise your guard when somebody draws back | You wait for the strike itself |
| **Several enemies** | One guard can catch two blows that come close together | The second one costs you |
| **Holding it** | Is cheap for a while, and suits a slow and calm game | Costs almost at once, and suits a hard one |
| **Too far** | You hold it through every exchange and needn't watch him any more | Under about 0.3 seconds nobody gets it by seeing the blow, only by knowing it |

A quick growth after it feels like an edge, and a slow one forgives.

**Whoever stops a blow is told about it:** how tired the guard was, how long it had been up, what kind of blow it was and what it cost. The guard also says how long it has counted by then, and how long it had been down before. A game can make a parry of that, a stagger or an answer, with a time window of its own. Worlds gives the numbers and brings no parry.

**And a game can change what a guard does, by who guards and who strikes.** Bare hands may hold off fists for as long as you like, and turn a sword aside only in the first quarter of a second. Such a rule is a few lines in the game ([in code](fighting-in-code.md#what-a-guard-does-is-the-games-to-say)). Without one, a guard is as described here.

### Which way they go

A push, a flinch, a stagger, a fall and the blood all go the way the weapon was moving at the hit point. They don't go along the line from the striker to the struck.

| Blow | They go |
| --- | --- |
| A cut from the right | To the left, as the striker sees it |
| A thrust or a kick | Away from the striker |
| From above | Down, so they buckle |
| An arrow or a ball | On along its flight |
| Something that bursts | Away from its middle |

- **It is the same for a blow at you.** What pushes you and leans your view follows the enemy's weapon.
- **It is a value of the attack,** turned the way the striker faces. So it works with nothing drawn, and a save needs nothing more for it. A test holds it against the motion that is drawn, so that the two can't drift apart.
- **It can be a mixture.** Nobody is pushed along the floor by a blow that goes only down. If a heavy blow from above is to throw somebody back, as in Dagger today, its value has to lean forward too.
- **A guard goes by something else:** by where the striker stands. A blow from in front is stopped, whichever way the blade swings.

### Fire, and the dead

**Fire** hurts whoever stands in it, more the longer they stay, and goes on for a little after they step out. It can hurt anyone. In Dagger an enemy who walks into one by himself comes to no harm, and that is on purpose, or half a dungeon would lie dead before you come (#10608). So that stays until those who walk go round fires by themselves. How fire spreads is the Engine's.

**The dead** fall the way the blow threw them and lie where they come to rest. Their things are in the body, once, in the same containers as everything else. When too many lie about, the oldest is drawn more simply, and it only goes once it is empty. That holds when you leave, come back or load.

## In a world that runs and in one that waits

**A blow is the same in both.** It takes the same time, and the same things break it off. The only difference is when that time passes. The list on [time](time.md#does-the-world-move) decides that and nothing here does. Behind a screen that holds the world, blows are held too.

An orc with an axe needs 0.9 seconds from raising it until it lands. Your sword needs 0.3 until it strikes and 0.85 until you can act again. Your blow isn't heavy enough to stagger him.

| Time in the fight | What happens | World that runs | World that waits |
| --- | --- | --- | --- |
| 0.0 | The orc raises his axe | You have to decide while it goes up | You are in the middle of a step, so time passes. It ends at 0.2, and the axe stands still in the air for as long as you think |
| 0.2 | You strike | He keeps on | Time passes again, because you strike |
| 0.5 | Your blade crosses him | He is wounded | The same |
| 0.7 | You ask for your guard | It cuts your recovery short | The same. You had to ask while your swing was going |
| 0.9 | The axe falls on your guard | It is turned aside, if the guard holds | The same |
| after | You hold the guard | After a while you tire | Time goes on while you hold it, and after a while you tire. Let go, and it stands still |

So in a waiting world you can think as long as you like before you strike. But your own swing lets time pass, and his axe comes down in it if you were too slow. Only what you do keeps that world going. The swing of an enemy doesn't. Bandaging lets time pass as well, so a blow that was already coming can land meanwhile.

## A fight half near and half far

Near you a soldier has a body, and his blow has to meet someone. Far away he is a line in the ledger, and a rule counts. Each game says how near is near.

**Only one question is answered differently: whom does the blow meet?** Near, the blade answers it. Far, the game's rule does, by a chance from skill, weapons and numbers. It says who was met and from which side, because a guard has to know. After that come the same nine steps, the same formulas and the same one way to be hurt. So armour, poison and a killed captain mean the same on both sides.

**Who decides:**

1. **Each person is on one side at a time,** and the roster says which. A save says it too, for it doesn't follow from where they stand. Whoever is here is awake and fights with his blade. Whoever is away is counted for. In a fight nobody is here and asleep, or a blade could meet somebody whom the rule is counting too.
2. **Two who strike at each other are on the same side.** When one of them comes near you, so does the other. Only missing room keeps both far, never missing ground. While they wait for a blade to come to rest their places are kept, or somebody farther off would take one of them and they would never come. The border runs between pairs, never through one. Whoever was only helping against one of them looks for somebody else, or no pair could ever be parted from the whole battle. If his blow is already under way, he can't aim it at anyone else. Then he comes too, or the pair waits until it has fallen, which is a second at most. He begins no new blow at a pair that waits. That last rule hasn't been tried.
3. **Whoever is far chooses only from those who are far.** If nobody is left there, he walks to where the fight is, and that brings him near.
4. **Shots do cross.** A volley from the far hill leaves at its moment and comes down at its moment, as the gun's does in the small fight. Whatever ground it crosses on its way decides what it meets there: bodies near you, the rule elsewhere. So you can walk into a ball that was meant for somebody else. It is one shot all the time, also when whoever fired it is dead by then. So a shot binds nobody: two who shoot at each other across the border don't have to be on the same side.
5. **You are always near.** Whoever has a blow under way at you stays near until it is over, however far you ride. It falls at its moment and misses, because you aren't there. If you are back while the blade is still on its way, it can hit you. No rule is ever asked about you.
6. **If a game has room for sixty bodies,** the pairs nearest to you get them. Whoever is near and can't leave yet keeps their place, also when somebody else is nearer by now. The rest of the battle is counted, although you can see it.

**What goes over** when someone comes or leaves: health, stamina, effects, ammunition, whom they are fighting, where they stand, and how long until they can strike again. All of that is theirs on both sides already.

**A blow has one moment at which it falls, and keeps it.** If you ride away while a sergeant draws back against a soldier, his blow falls when it would have, and the rule says whether it meets. If you come while one is due in half a second, you see his arm already raised. The same goes for an arrow in the air. So nothing falls twice or never because you came or left, and a duel ends only when one of the two is dead, gone or called away.

**While the blade itself is on its way, nobody changes sides.** That is a tenth of a second or two. Whoever began to decide it finishes it, so that a miss stays a miss, and nobody who was met is met again. Before and after that they cross freely. The ground beneath him stays for as long, and is there again after loading. If the blow is at you, it stays from when you leave until the blow is over, which was 0.8 seconds at most in the trial. The game has to see to that, because the roster doesn't notice if the ground goes.

**Slow ground decides nothing.** As soon as somebody should come near and their ground isn't ready, the world is held until it is, as on [arriving somewhere](places.md). Whether you can still block mustn't depend on how fast the machine loads. At first the world was only held once you could step in yourself. Between those two distances the loading decided who was asked, and the same blow hit on fast ground and missed on slow. So a game asks for ground well before people come near on it, or play stops often.

**The far fight has moments, and nothing is worked out ahead.** Each pair has one moment when the next blow falls. What it does is decided then, from how things stand then. If you kill the captain at noon, nothing after noon still counts on him. Before a blow falls, whoever strikes it has to be alive still, also if an arrow killed him a minute ago and nobody has looked. Two blows at the same moment both fall, so two can kill each other. That goes for near you as well: blows fall in the order of their moments, also within one step. Today the one who happens to be asked first survives, even if his blow was due later. All fights in the world share one line on the clock, which knows the earliest moment of any of them. Each fight has its own dice, or one would change how another ends.

**It takes as long far away as near.** The times come from the same list of blows, and are converted by the pace of the world, as those of [journeys](journeys.md) are.

**Four small cases of this have been tried** (#12806), with two or three people and no chance in them, and they hold with the rules above. A battle hasn't been tried, nor whether near and far are equally fair.

**What you see from a hilltop** is men who strike and fall because the rule says so. The drawing decides nothing.

**How we would know that it is fair:** ten against ten is fought a hundred times near and a hundred times far, without you taking part. A hundred more go to and fro over the border. The same side should win about as often, after about as long, with about as many left standing. Blow for blow they can't agree, because a blade and a chance aren't the same thing. How far apart the two may be is each game's choice. The same trial finds the chance that the far rule needs.

## What a save holds, and hours that pass at once

**Saving a fight is built in Worlds and wired in Crossroads:** `Strikes.Save`, `Doing.State`, `Lunging.Save`, `Guard.State`, `Strikes.KeepsPressure` and `Blasts.Save` keep blows, casts, held-ready spells, kept-up casts, lunges, shots in the air, lit charges, staggers, flinches, pushes, guards and pressure. Hours that pass at once aren't built for blows or far fights yet: only the small fight waits for your arrow before days pass, and elsewhere in Crossroads you are refused a rest on the road while you strike or your arrow flies, and in the village while an enemy is near.

- **A blow under way is saved:** which one, since when, whether he has committed himself, and to which way and place, whom it has met already, which side is deciding it, and whether that is over. A blow that has missed and one that hasn't reached anyone yet have both met nobody, and only the second may still hit. After loading, it goes on from there. If you were drawing back a heavy blow and aren't holding the key any more, it is dropped, as it is when the window loses the keys.
- **So are its dice.** What a blow rolls depends on who strikes and which of their blows it is, and not on how long the game has been running. So a loaded fight goes on as it would have.
- **An arrow in the air is saved:** where it is, how fast, whose, and what it does.
- **So are a stagger, a push and a fall,** or a save would set a stunned orc back on his feet.
- **So is a guard** that has begun: how far it has risen, how long it has been up and has to stay up at least, and how tired it is. Whoever is open because their weapon was turned aside still is after loading. If you tapped it before you saved, it still catches the axe after loading. Whether you hold the key is asked again.
- **Before hours pass at once, everything under way comes to its end** in ordinary steps, and nobody starts anything new. That takes a second or two, and is done once, however many pieces the hours are cut into. Otherwise every piece would give everybody a new truce. Then the fight belongs to the rule, for as long as those hours last. You can't lie down while somebody is after you ([time](time.md)), so this is for those who fight each other, and for you when you have been beaten.
- **Who has been beaten lies there while the last blows fall,** and wakes when the hours are over. What the others did meanwhile was counted.

The small fight made the gunner's blow a coarse moment, which you can step away from and not block, because a save or a night's sleep would have lost a swing. With the start, the direction and the moment of a swing kept, his blow can be a real one again.

## Weapons in your hands, and the feel of a blow

The Engine already moves held weapons and arms, and both games use it. Worlds adds the tie to the blow: the motion always takes as long as the blow does, and the blade seems to stop at what it met.

A blow that lands tells three things: from where, how heavy, and what came of it. It was turned aside, stopped by armour, wounded, staggered or killed. Each game makes its own sound, blood and jolt from that. The view may lean and shake, and the aim never does. Whoever turns camera movement down loses none of the rest.

The slowed instant of a heavy blow is a line on [time](time.md)'s list.

## Whose turn it is

**How much comes at you at once, from where, and how you notice it.** Its numbers are guesses. Most of it can be tried in [the ring](#several-at-once-in-the-ring), and a game can take [who may hurt you next](fighting-in-code.md#whose-turn-it-is) from Worlds, with a roster or without one. The rest is a proposal: a place in front of you, volleys, a longer pause for shots from far away, and what comes from the far hill.

What you would notice:

- A few fight you, and the others wait in a circle around them, mostly where you can see them.
- An archer's first shot at you misses, whether you have seen him or not. It goes past your head and sticks in the ground in front of you.
- Under fire a lot goes past you, and little hits. How little, each game chooses.
- Looking away never makes a fight easier.

### Who may come close

**The circle is already in Worlds, and Dagger runs on it.** Only a few stand close enough to strike, four in Dagger, and the rest wait outside or look for another way. Whoever can't get to a place keeps nobody else from it. In a battle it goes for soldiers too, so ten don't fall on one. Wandering can leave it off.

One thing is new for you: whoever picks a place takes one in front of you, if there is one. He doesn't run round you to keep it when you turn.

### Who may hurt you next

**One place decides it, for blows, shots and spells together.** It belongs to the values for whoever is [seen from inside](#two-who-arent-players), and nothing asks whether that is the player. Two others who fight each other hit as well as they can.

- **After each hit you get a pause.** It is longer the more the hit took from you: at first 2 seconds for each tenth of your health. So an arrow that takes a tenth gives you 2 seconds, and a musket ball that takes three tenths gives you 6. Rats may bite often and giants seldom, and nobody has to write that down. A blow you escaped or stopped gives no pause.
- **In the pause, shots miss on purpose.** Everybody goes on shooting.
- **A blow never misses on purpose.** You would see the blade go politely past you. Whoever has no turn doesn't begin one: he threatens, and moves round you. Nobody with a blade waits for the end of the pause, whether you know about him or not, for you can step away from a blow. They only keep the 0.3 seconds between two hit points.
- **The first shot of each of them misses,** once in a fight, whether you know about him or not. In a [tactical game](#each-game-chooses-how-hard) it needn't. Where a miss would look silly, under about 5 metres, he aims twice as long instead, and then he may hit. That uses it up as well.

### Whom you know about

**You know about somebody** if within the last 5 seconds you have had him in the picture, heard his warning, or been struck or shot at by him. It fades, and doesn't stop at once. So you can turn quickly among many without losing them.

- **In the picture** means within 45 degrees to either side of where you face across the floor, with nothing in between. Looking down or up changes nothing, and neither does a wider view in the settings.
- **What it changes is only who goes first:** those you know about. Whoever you don't waits while one of them wants the turn, but no longer than twice as long as usual. If nobody else wants it, he has it at once, just as if you saw him.
- **When he does strike,** his arm stays back longer and you hear him. A mark at the edge of the picture shows where he is, and can be turned off. The strike itself is as fast as ever, so what you see stays true. What he held longer comes off his wait before the next blow, so in the end no fewer fall.

**Why it doesn't pay to look away:**

1. **Where you look decides who comes next, and not how much comes.** The pause, the first shot that misses and how many may strike at once are the same for all of them, seen or not.
2. **If you turn your back on all of them,** they are all equal again and the turns go on as before.
3. **Whoever looks away can't guard and can't strike back.** Your guard covers what is in front of you, and your blow goes where you look. They can still hear a warning and step aside, but against a shot that helps little, because he goes on aiming at them.

That is a test and not a hope. The made-up player fights the same enemies facing them, looking away, looking at the floor and spinning round, and facing them has to come out best. [It does](#several-at-once-in-the-ring).

**Two cases are tried in pairs,** with the same steps and only the eyes different. An archer joins while there is no pause: his first shot misses in both, and his second may hit in both. A swordsman joins during a pause of six seconds: he may begin at the same moment in both, and unseen his blow falls later only by what he holds longer. If anything else differs, the rule is wrong.

### Being shot at

**Whether a shot may hit is settled when he commits himself,** about 0.4 seconds before it leaves. He aims, and from then on nothing follows you, just as with a blow. This matters most with a gun: nobody can step out of the way of a ball, but you can move while he is about to fire. In Dagger an archer aims ahead of you to the last moment.

- **A shot that may hit** is aimed at where you will be if you go on as you do. Stop or turn, and it goes past.
- **A shot that may not** is aimed beside you, in the picture: at the edge of your cover, the ground in front of you, something that breaks, or else past your face. From behind it goes past your ear and strikes ahead of you, so an archer you can't see shows himself by missing.
- **Then it flies as it flies.** A wall stops both kinds. If you walk into one that was meant to miss, it hits you, and the pause begins. So it is aimed at the side you are moving away from. The same goes for an ally of his. He doesn't shoot while one stands in the line, but if one runs into it later, he is hit.
- **Nobody misses from up close.** Under about 5 metres a miss would look silly. There he keeps aiming at you and waits for his turn, or draws a blade.
- **Being far away makes it harder.** From a distance that each weapon has, the pause gets longer for him. So does a poor archer's, and a good one's shorter.

**Guns of Wandering's kind are the main case.** They take long to load, so most of the time nobody shoots at all. Then comes a volley, which is mostly noise, smoke and dirt. It counts as one attack, and as many balls in it may hit as the game says, at first one. After that you have the pause, and they have to load again. With bows, shots come one at a time and all the time. With several archers most of them fall in a pause. A single one needs longer for each shot than his pause lasts, so after his first any may hit.

### Each game chooses how hard

It is a set of values with a name, beside [the one for turning](#how-he-turns). A difficulty setting can move between them.

| | Adventurous | Tactical |
| --- | --- | --- |
| **Pause for each tenth of your health** | 2 s | 0.5 s |
| **Blows under way at you at once** | 2 | 4 |
| **You know about somebody for** | 5 s | 2 s |
| **Whoever you don't know about** | Goes last | Goes like anyone else, but is heard |
| **The first shot of each of them** | Misses | May hit |
| **How it makes people play** | They run in, look around and take on several | They watch corners, use cover and pick them off one by one |

What no value changes: after the commitment nothing follows you, and there is time left to get away. Beyond that, "Tactical" may be as hard as a game likes. Patch has said what he doesn't want for his: enemies who down you as soon as they see you.

### The rest of the world

- **In a world that waits,** the pause and what you know about count in the world's time. Standing and thinking doesn't use them up. Looking round costs no time there, so whoever you have looked at, you know about.
- **In a save** are the pause that is left, whom you know about and since when, and for each shot in the air only where it flies. So is, for each of them and whomever he shoots at, whether his first shot is used up. It stays used up while he loads, and after you have forgotten him, until nobody in that fight is after you any more. Loading neither brings mercy nor takes it away.
- **From far away** it is the same. A volley from the far hill that is aimed at you asks here whether it may hit. One that is aimed at others asks the far rule.

## Who owns what

| | |
| --- | --- |
| **Engine** | Whether a moving shape meets a body or a wall, falling bodies, held weapons and arms, fire, and whatever stores health, stamina and goods |
| **Worlds** | The times of a blow, its path, the order from hit to wound, guard, force, arrows, the far fight, what is saved, what a fallen body holds |
| **Each game** | Weapons, creatures, every number and formula, what each side can do, looks and sounds, what being beaten means |

Choosing which attack to use, and noticing someone, belong to [minds](minds.md) and [noticing](noticing.md). The line runs between who knows whom: **what you know about them is on this page, and what they know about you is on that one.** Here it is settled who of those already after you may strike or hit next. There it is settled whether they are after you at all, whom they pick, with what, and from where. How a thing wears out belongs to Things. Spells stay with Dagger, and a spell that flies can use the arrow.

## What each game would change

**Dagger**

- **An enemy's blow follows [the rule above](#an-enemys-blow-at-you).** Today it is a box in front of him, 1.2 m wide and high and 2.25 m deep, that starts at the height of a man's eyes, for a rat too. He begins at three quarters of that depth, 1.7 m. He would threaten from further off and come in with the blow. More blows will miss somebody who moves, and none somebody who stands still. One path for each kind of body will do to begin with: person, beast, large.
- **What you see becomes true again.** An enemy who flinches loses his blow, or doesn't flinch. His next one begins only when the last has ended. Its lead has been asked to mend both now in a small way, before everything else.
- **Its archers get turns too.** Today they aim at your eyes, all the way to where you will be, and every shot may hit. The circle it has stays, and [who may hit](#whose-turn-it-is) is new.
- **All of its fighting goes into the [one place](fighting-in-code.md#one-place-and-where-a-game-hooks-in),** and the old handling is gone when it is done. [Every place in its code](fighting-in-code.md#what-dagger-has-today) is listed with what becomes of it.
- **Your blow goes by the crosshair.** Today a swing casts lines along its whole cut, from 37 degrees on the right to 61 on the left for the first quick one, each as long as the weapon reaches. The first body any of them meets gets the blow (`SwingSweep`). Those lines go. The cuts stay as they are drawn, and give the way a struck enemy goes.
- **Everybody is thrown the way of the blade.** Today a push goes straight away from you, a flinch away from where the striker stood, and the dead away from whoever killed them. So all three go along the line between the two, and none follows the swing.
- **It hits one, or several if he is large.** The box hits everyone in it who isn't on his side.
- **Where limbs are comes from the rules.** Today those with the new bodies are met at their limbs as they were last drawn. The Engine can say where a limb is without drawing it. What that costs for a hundred isn't measured. If it is too much, they get boxes.
- **Blows and arrows are saved.**
- **The guard becomes certain** from the front. Whoever can show a guard may block, and blows push you too.

**Wandering**

- The cone, the roll to hit and the fixed push go. Accuracy makes critical blows likelier and narrows the spread of guns. Evasion goes. Agility makes you recover sooner from your own blows.
- **None of that is fixed.** Patch means to build many things on gunpowder. Each of these is a step or a number of the game's, which it can add, replace or leave out [without touching Worlds](fighting-in-code.md#one-place-and-where-a-game-hooks-in).
- Guard, heavy blows and a kick come in. The second button is a guard only with something in hand that can guard. With a gun it still aims, and with the hammer it still takes a piece away.
- **Fighting costs stamina.** Its lead proposes, for the 35 a new character has: 4 to 8 for a swing, 10 to 16 for a heavy one, 5 or 6 for a kick, 3 or 4 a second for a guard. None comes back during a blow or for half a second after it, or light swings would be free. That is for its own trial to settle.
- Its guns become very fast shots.
- What its creatures do in caves stays, with the grabs, the numbness and the blows that break them off. One thing changes: today whatever holds you is struck first, even when you aim at another. From then on [the crosshair comes first](#your-blow-at-them).
- Its dead can be searched, if there is anything to find.

**The new game** gets both sides of a battle. Its muskets are the first thing for it to try.

## Left out

- **A guard that throws the enemy off if it is raised at the last instant.** Neither game has it. A game that wants it learns with [each stopped blow](#what-a-guard-costs) how long the guard had been up.
- **Blows that catch on each other, and blades that get stuck.**
- **Where on the body you are hit.** Nothing depends on it at first. Dagger goes on rolling which armour counts, because you have no limbs that could be hit.
- **Fighting on horseback.** It is planned in Dagger and stays there (#10624).
- **How an army decides.** That is the new game's.

## The ring

Patch said yes to it on 2026-12-25. It is a small room in Crossroads, the scene `ring`, where he can find these numbers by trying. All of the list below is in it.

It began as a place to try things. What has held there moves to Worlds piece by piece, and the ring then runs on that. So far those are the guard, what somebody is doing, and the way from a hit to a wound.

**It can be played.** Choose the scene `ring` in Crossroads, in the [developer menu](developer-tools.md#the-menu), or `scene.start ring` from a tool. It has to run with `rusty dev --live-debug`, or the sliders don't answer.

| Key | What it does |
|---|---|
| Left mouse | Your blow, from one side and then the other. Held, it comes from above, takes longer, and he staggers |
| Right mouse | Your [guard](#the-guard-in-the-ring), for as long as you hold it. A tap is a whole short one |
| V | Holds the world and shows from above what counted in his last blow, with a slider for the time. V again goes on |
| X | "That was wrong": writes down the blow, moment by moment, and all the values |
| M | Moves the mouse to the sliders and back. Above them you choose the enemy, a second and a third one, how much comes at you, what is in your hands, ten blows of an exercise, what counts, how he turns, whose guard you have, the camera and saved values. "Try them" sends the made-up player in |
| Arrow keys | Up and down choose a value, left and right change it, while you play |
| T | A world that waits for you, as in every scene |

`ring.values` prints all the values as JSON, for a game to take over, and `ring.wrong` the blows that were wrong. `ring.exercises` prints every blow of the exercises, and `ring.made-up` what the made-up player found.

**What the made-up player has shown,** with the first guesses:

- **Every blow of every enemy can be escaped,** at both games' pace and with both ways of turning. That takes 0.37 seconds before the smear can count, and not just before the hit point. With 0.37 before the hit point, a man's blow from above couldn't be escaped when he turned sharply.
- **A swing's front may run 17 degrees ahead of the blade and no more.** Beyond that, a step the way it swings no longer gets you out in time at Dagger's pace.
- **At Wandering's pace, twice as fast,** you can run right through a swing from the side and past its reach, if you go early. Late steps also get you out of blows there that hold you at Dagger's pace.
- **Aimed at you, as in Dark Messiah,** a step aside never helps and a step back does, just as was measured there.

**What Patch changed by playing it,** on 2026-12-25: he liked how tight the blow from above is, and it stays so. But he stepped into a swing from the side, and it missed him. Every blow counted in a lane then, and the lane of a swing didn't go round with the blade. Now it does. The blow he marked is a test. He also wanted the smear to come earlier, so it begins at 0.35 of the strike and not at half. From above it meets you a little sooner. A swing meets you sooner if you step into it, and when it did before if you stand still.

**State and motion side by side.** Among the sliders for the ring is a switch that writes over his head what he is doing: free, warning, committed, strike, recovery, guard, flinch, stagger or down, with a bar for how much of it is over. Another slider says how long the picture may take to follow when his state changes all at once. And each enemy has the switch for [light hits](#what-somebody-is-doing): he flinches and loses his blow, or goes on with it and you see all of it, with a small jolt. At first he goes on.

**Two hands at once in the ring.** A switch on the panel (`Two hands at once`) lets you try independent hands against the old one-thing-at-a-time rule. When it is on, your sword and sword guard take your right hand, your bolt and magic shield take your left, and the fireball and beam take both — so you can swing during a bolt or while keeping a shield up, while a fireball, a beam or a parry opening still holds both hands. The `spellsword` enemy fights by the same rules: sword in the right hand, bolt and shield in the left.

### Enemies who answer, in the ring

The second step of [how enemies think](minds.md) (#13204). It is there for Patch to judge: is it better, or only busier? To begin with it is off, and then every fight is as it was, blow for blow.

**Above the sliders,** in this order: `They answer to what you do`, `Reasons over his head`, the enemy, and whether `He fights` in the adventurous or the tactical way. A line under them says what to look for.

**What he goes by is your body, and never your keys:** your guard, your arm, whether the blow you hold is a hard one, whether your arm is still coming back, where you walk, whether you are turned away or at a spell, how far away you are, and whether you are at his side. He sees each only once it has been so for a while. What is over sooner he never saw, and behind his back he sees nothing, not even a spell that comes at him. Only whether his blow can begin at all goes by where you really are.

| | Sees it after | What he does about it |
|---|---|---|
| **Soldier** | 0.30 s | Goes round your guard, or strikes from above. Guards or steps back from a hard blow. Thrusts when you step in. Strikes while your arm comes back. Keeps his guard up when you strike again and again, unless blows have just got through it |
| **Rat** | 0.20 s | Darts back from your arm, twice at most, and then comes anyway. Bites while your arm comes back. Never guards |
| **Mage** | 0.35 s | Goes back when you come, and casts all the same if that doesn't help. The beam against your guard, if you could walk out of it. The bolt when you come nearer, the fireball when you stand still far away |
| **Giant** | 0.50 s | Stamps in front of it, sweeps at its side, and runs at you from afar. Your arm means nothing to it. It stands in for a big animal, which the ring doesn't have |

- **A light blow is too quick for a man to see coming** in the adventurous way. Against one who only strikes light blows he has the guard he holds already, and his own blow while your arm comes back.
- **Tactical** multiplies the time to see by 0.7 and leaves less to chance. He also waits up to 1.2 seconds for you to leave yourself open, and guards less often without a reason.
- **Nothing is certain.** What is best is only likelier, so that he can't be read like a table.
- **What doesn't change:** how a blow goes and how long it takes, whose turn it is, and the longer warning from behind you. If he uses an opening before his wait is over, the next wait is longer by as much.
- **Sliders for each kind:** how long he needs to see, how much is left to chance, and how much what you do counts.
- **Archer and gunner** still go by the dice.

### Enemies who can lose heart, in the ring

The third step of [how enemies think](minds.md#2-courage) (#13205). It is there for Patch to judge: can you see that somebody wavers before he breaks? To begin with it is off, and then every fight is as it was, blow for blow.

**Above the sliders** are `They can lose heart` and `The gate behind them`, open or shut. With `Reasons over his head` you read how his heart stands, and why. While it is on, a fight has an end: whoever is down stays down, and four seconds after nobody is left a new one begins.

**What you see, in this order:**

1. **He wavers.** His weight goes onto the foot behind him, his blade shakes, and he holds his free hand out. He keeps 0.9 metres further off until his turn comes, waits longer between two blows, and rather guards or steps back when you come. You hear a gasp. It lasts 0.8 seconds at least, and mostly several.
2. **He breaks.** If the gate is open and you aren't in the way, he runs for it. Else he runs from you. He turns his back on you for that and can be struck, and he looks back over his shoulder.
3. **He is cornered,** when you are near and no way from you is left, or when he has run about for eight seconds. Then he lets go of his weapon, turns to you and kneels, or he turns and fights on and never wavers again.

**What becomes of him:**

- **Whoever got away** binds his wounds outside. If he finds his heart again, he comes back through the gate, once. You hear him shout behind it 1.6 seconds before. If not, he is gone.
- **Whoever yielded** kneels until you go away, or for 15 seconds, and then walks out by the gate. It opens for him, shut or not, and you can't keep him by standing in it. He never strikes, and a spell that he was at is gone.
- **Your blow goes past him** unless he is under your crosshair, and you can strike over his head. If you do strike him, he gets up and runs, or fights if he can't. He doesn't yield a second time.
- **The next fight** is without anybody who yielded in the one before, for all in it are new. But people talk. Each who got away or was let go takes 5 of the heart of those who come after him, up to 10, and that fades over ten minutes. If nobody gets home, nobody tells. Two sliders set it.

| | Begins with | When its heart is gone |
|---|---|---|
| **Sword, axe** | 55 | Runs, or yields |
| **Fists** | 50 | Runs, or yields |
| **Spellsword** | 60 | Runs, or yields, but less readily |
| **Archer, gunner, mage** | 50 | Runs early, or yields |
| **Rat** | 45 | Runs. In a corner it bites. It never yields |
| **Giant** | 200 | Never. It fears nothing |

**What weighs on him** are his own wounds, those whom he saw fall, run or yield, and the fall of his leader. A slider says which of them leads, the first to begin with, or nobody. Friends near him and his leader near him give him heart. He sees a loss a few tenths of a second after it happened, each at a moment of his own. If the post was in between he goes on counting on his friend, until he sees him lie there.

- **You being badly hurt** would give them heart. The ring doesn't know how hurt you are, so that reason is missing here.
- **No blow does more from behind.** He turns his back, and that is all.
- **No slider makes an animal yield,** or has anybody come back twice.
- **Every number has a slider:** the two lines, how long he wavers at least, what each loss takes and each friend gives, the rest, how often he returns and how fast a man runs. Each kind has what it begins with, what its wounds take, and how ready it is to yield.

### The guard in the ring

It is the guard of Worlds, for you and for him. The ring brings the numbers, the breath, the poses, what is in your hands and your own swing. The switches for Dagger's faults are the ring's too.

Patch asked for it on 2026-12-25: "Dagger's guard actually feels sometimes unresponsive and I'd never gotten around to figuring out if that was an animation quirk or logic under it". It is both. [Five things](fighting-in-code.md#five-faults-of-daggers-guard) in Dagger do it, and here each can be switched on by itself.

**Your guard, with the first guesses:**

- **It comes up in 0.13 seconds and stops blows from 0.1 on,** when your arms are 0.8 of the way up. What you see and what counts are the same at every moment. If it is up by the hit point, it stops the blow, also when the smear has met you a little earlier.
- **It is certain, and it covers what is in front of you:** 60 degrees to either side of where you look. What counts is where he stands, not which way his weapon comes.
- **You can ask for it during your own swing.** Up to 0.55 of the swing it breaks the swing off. After that it comes up as soon as the blow has fallen. A heavy blow that you are still drawing back for is called off. Each of these is a switch. You can also strike out of your guard, and it comes up again after the blow if you still hold the key.
- **For 0.6 seconds it [costs nothing](#what-a-guard-costs).** Then it tires for 1.4 seconds, up to the whole cost: 5 a second of your 60 breath, and for each blow it stops 6 for a thrust, 8 for one from the side and 15 for one from above. An axe costs half as much again. For each second that it is down, one second of that is forgotten. 8 breath a second come back, once nothing has been spent for a second.
- **You see it at a glance.** The line of your breath pales as your guard tires.
- **Without breath it breaks.** The blow that takes the last of it is still stopped. Your guard comes back only when you have 25 again, so it can't flicker.
- **Your own blows can cost breath too,** a light one and a heavy one, as sliders. They begin at nothing, so that you can try how both go together. A blow costs as it falls, and one that you break off costs nothing.
- **Three things can happen, and they look and sound different.** Stopped is a bright spot and a clang, and it rings longer if your guard was fresh. Broken is wide and orange, and the clang gives way. Hit although your guard was up is red and dull, without any clang.

**V and X know about it.** From above you see which way it covered you and whether it counted yet, and when you asked for it. A sentence says why it failed: "Your guard was 0.31 s late: your own swing was still going." X keeps every moment of the key with the blow. For a blow that was stopped you read how long your guard had been up, how tired it was and what it cost.

**The made-up player** guards for three minutes in four ways, against each kind of enemy. This is against men with swords:

| | One | Two |
|---|---|---|
| Raised 0.45 seconds before each blow | Costs nothing, never breaks | The same |
| Raised as he draws back | Costs nothing, never breaks | Breaks 3 times |
| Held all the time | Breaks 18 times, first after 8 seconds | 21 times, first after 6 |
| Tapped, 0.35 seconds up and 0.15 down | Breaks 14 times, first after 17 seconds | 16 times, first after 15 |

With the flat cost from before, the guard that was raised in time broke 16 times against two.

**His guard.** The men raise theirs now and then, or against a blow of yours. Sliders say how often. It holds for as long as you see it up, and only in front of him. It tires by the same rule as yours. A hard blow costs him more than twice as much as a light one, and out of breath he staggers. He keeps it up for three seconds, so that you see it tire. If you strike as often as you can, it breaks about 5 times in three minutes under light blows, and 11 times under heavy ones.

**Your hands: sword or empty.** It is an example of a rule that a game writes itself, after an idea of Patch's:

| | You are struck with fists or teeth | You are struck with a weapon |
|---|---|---|
| **You hold a sword** | Your guard as above | The same |
| **Your hands are empty** | The same, held or timed | In the first 0.25 seconds of a fresh guard you turn the weapon aside, for nothing, and he is open for 1.2 seconds. Later the blow goes through |

- **You see which of the two it is.** Your hands go up open, and close to fists when it is too late for a weapon.
- **A sentence says why:** "You had your hands up too long to turn a sword."
- **There is a man with bare hands,** and he does the same to your sword. The second enemy can be another kind than the first, so that fists and a sword come at you together.
- **The made-up player** turned every sword and axe aside for three minutes when it raised its hands just before the blow. When it held them up, or tapped, nearly every blow hit it.

**"As before"** gives both of you the flat cost again, to compare. **"As Dagger today"** switches all five on at once, with a slider for the chance: 36 percent is a guard with a Dodging of 20 and no shield.

What is in it:

- **One enemy at first,** and a choice of who: a man with a sword, one with an axe, one with bare hands, a rat, a giant, an archer, a man with a gun. Then a second and a third one, in front or behind, of the same kind or another. The camera and your pace are Dagger's, or Wandering's.
- **Sliders for the curve:** how far the blade is drawn, how far the smear goes, when it begins to grow, how wide the lane is, and for a swing how far its front runs ahead and when it is all the way out. **And for the rest:** where he threatens from, how far he comes in, how long the warning, the hold and the strike take, how far he aims ahead, how long he waits between blows. And the [four values for turning](#how-he-turns), with both sets to switch between.
- **After each blow you can hold the world and look at what counted:** where it counted, from above and moment by moment, with you in it, and beside it what you saw. For a hit it opens at the moment it met you. A sentence says it too: "Hit by the smear. You stepped into the swing, by 44 cm."
- **Six exercises of ten blows each:** stand still, step aside early, step aside late, step back, raise your guard as he commits himself, raise it late. Then ten where you do as you like.
- **One key means "that was wrong".** You press it after a hit that you had got away from, or a miss that should have hit. The numbers are right when it is pressed least. The ring can change the values without telling you, so that you judge the blow and not the slider.
- **Without a smear, for comparison:** he only comes in, or the blow only reaches further. And Dark Messiah's way, aimed at you as you stand at the hit point.
- **Your blow at him** in the same room, with a switch: the crosshair alone, or the crosshair and a width. Sliders for how thick the second line is and how wide the blow, and a switch for whether the crosshair shows reach. He is thrown the way of your blade, and you see it in the room.
- **It writes down the values you settle on,** as the set a game takes over.

A made-up player who reacts after a quarter of a second does the same exercises a hundred times over. That shows whether a blow can be escaped at all, and catches it later when somebody changes a time. How it feels only Patch can say.

The ring needs a blow with a commitment, a curve and a hit point, for one enemy. Saving, the far fight and the nine steps aren't needed for it.

### Several at once in the ring

This is for trying [whose turn it is](#whose-turn-it-is). There is an archer, a man with a gun, and a third enemy, each in front of you or at your back.

- **Two sets to choose from,** [adventurous and tactical](#each-game-chooses-how-hard), and a slider for each of their values.
- **A mark at the edge of the picture** shows where somebody draws back whom you don't see, and you hear him. The mark has a switch.
- **V shows from above** who has a blow under way, with a bright rim, and whom you don't know about, with a dashed one. A shot is a red line if it was meant to hit you, and a pale dashed one if it was meant to miss. You also read how long no shot may hit you yet.
- **A sentence says why a shot missed:** "It was meant to miss, because you had just been hit."
- **Your guard stops no shot.** A game can say that a shield stops an arrow and not a ball, and a test does.

**How the made-up player fares** against a sword, an axe and an archer at its back, for three minutes with the adventurous set. The numbers say how much of its health it loses a minute, in percent:

| | Facing them | Looking away | At the floor | Spinning |
|---|---|---|---|---|
| Only stands there | 350 | 353 | 350 | 345 |
| Steps out of each blow | 37 | 113 | 137 | 68 |
| Guards and strikes back | 162 | 343 | 180 | 242 |

- **Where you look doesn't change how much comes.** Whoever only stands there loses the same.
- **Whoever defends themselves does best facing them.** At the floor a guard still works, because it goes by where you face, but nobody hits anything from there.
- **Against blades alone, ears are enough for a step.** Against one or two men with swords the made-up player steps out of nearly every blow without looking. It gains nothing by it, and can't strike.
- **Whoever turns and runs sometimes loses less** than if they run backwards. Whoever is behind you warns longer, and that is time to run. Much of it is chance, too: an archer behind the others often has one of them in his way. It isn't a fight, so it is left as it is.

Not in it: the circle around you, shots at things that break or at the edge of your cover, archers who are better or worse, and a volley of which more than one ball may hit.

## What Crossroads has to show

1. **The orc and the axe,** as in the table above, in both kinds of world, with the same result.
2. **A save at every step of that fight,** loaded, and played on to the same end.
3. **Weight:** one maul on a rat, a wolf and an ox.
4. **The border, in four small cases without any chance in them.** In each, every blow falls exactly once, nobody strikes before he may, and every shot is accounted for. Each is tried with a save and with slow ground at every step, and with the people asked in the opposite order.
   - One pair, while you step over the border and back at every step of a swing, and while hours pass there.
   - Two who fight, and a third whose thrust at one of them is already under way as they come near, with room for only two.
   - A blow that has missed far away, and you come while it would still be sweeping. You save right then, and loading doesn't give the blade another chance. A maul that has met one of two, and a save before the second.
   - A shot from far away whose shooter is killed. Somebody near you steps into its path.
5. **A skirmish on a road,** ten against ten, with the border through the middle. You walk up to it and away, again and again, save in it, and are beaten in it.
6. **The same skirmish near and far,** a hundred times each, as above. That can wait until a game has numbers for it.
7. **A day of battle in one go, in pieces and with saves,** always with the same list of what happened when.

**The fourth came first,** on the blows that Worlds has today, and holds. It changed one rule, for [slow ground](#a-fight-half-near-and-half-far).
