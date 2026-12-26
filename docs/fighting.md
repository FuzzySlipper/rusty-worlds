# Fighting

This is a proposal. Nothing on it is built until Patch agrees, and so far that is only the [four border cases](#what-crossroads-has-to-show). He has read a first version and [decided four things](#decided-so-far). [One question](#the-open-question) is open.

New since then: [an enemy's blow at you](#an-enemys-blow-at-you), which counts further at its climax, [the ring](#the-ring) for finding its numbers, and [one place for all of it](#one-place-and-where-a-game-hooks-in).

**The idea:** every blow has a warning, a strike and a recovery, whoever deals it. It has one clear moment at which it lands, and it can be escaped until then. From there to the wound the steps are always the same, and each game puts its own numbers and formulas into them.

It is Dagger's way of fighting, opened up for everybody. Today much of it belongs to the player alone there, and Wandering's cone and dice were only test code. A new game needs it for soldiers who fight each other, near you and far away.

What you would notice first:

- In Wandering a blow lands when the blade meets the wolf. No dice are thrown for it, you can block, and bigger beasts give way less.
- In Dagger a step aside or back gets you out of an enemy's blow. Others can block and push as you do.
- In both, a fight is still going on when you load a save made in the middle of it. An arrow that was in the air still lands.

## Why

- **The same thing is written several times.** In Dagger your blows and an enemy's have separate clocks and find their target in separate ways. In Wandering your blow is a cone with a roll, and a bite only asks whether you are still close.
- **A save forgets a blow.** Neither game keeps a swing or an arrow. Whoever saves and loads with an axe above their head has escaped it.
- **Weight counts for half.** In Dagger only your blows push. In Wandering a maul throws a rat and an axe-beak equally far.
- **Nobody has tried a fight that is half near you and half far away.** The [small fight](far-fights.md#what-it-doesnt-show) left that open, and Chaos needs it before anything else here.

## A blow

| Part | What happens | What can still change it |
| --- | --- | --- |
| **Warning** | The arm goes back. You see and hear that it is coming. In it the striker commits himself, and then the direction is fixed | The striker is staggered, knocked down, held or killed: no blow. An enemy may still give up. You can't take yours back |
| **Strike** | The blade goes along its path and meets who is there | Step aside, get something solid between, or have your guard up |
| **Recovery** | The arm comes back | Your guard may cut it short. A blow asked for early follows it, as part of a chain if the weapon has one |

- **One clock for each blow.** What you see, the sounds and the harm all follow it. How an animation is drawn never decides when a blow lands.
- **Nobody turns once he has committed himself.** In Dagger that is as the warning begins, as Patch decided on 2026-12-24. Whether it should be later is the [open question](#the-open-question). Whether an enemy turns between two blows is before Patch already (rusty-dagger #12778). Your own goes where you look at its hit point.
- **It costs what it costs when it begins,** whether it meets anyone or not.
- **Tap and hold can be two different blows,** as [actions](actions.md) has it. A heavy one is drawn back for as long as you hold it, and that takes time. What holding does belongs to the thing in your hand: Wandering's pickaxe digs on, and a gun is aimed.
- **The game's list says what a blow is:** its times, path, reach, cost, how many it can hit, and what may follow it. A kick, a bite and a spear are lines on that list. So are a drawn bow and a spell being cast, which have no path. That way none of them can start in the middle of another.

## What it meets

**Everyone's blow has a path through the air:** a cut from one side to the other, a thrust, an overhead blow, a bite in front of the jaws. Whoever stands in it is met, unless a wall or a shut door comes first. Nothing is rolled for that. Between two whom you watch from outside, the drawn blade really crosses a body. When you are struck at, or strike, that doesn't feel right, and the next parts say what counts instead.

- **A body is what the game says it is:** one box for a wolf, or one for each limb. It has the size you see, but the drawing itself is never asked. So a fight goes the same way with the graphics turned down, or with nothing drawn at all.
- **Whom it goes past:** the striker's own side, always. Townspeople, unless the striker aimed at them. Nobody else. That only says whom it touches. Whether they can die of it is asked [later](#from-the-hit-to-the-wound).
- **How many it can hit** belongs to the attack. Most hit one. One of Wandering's weapons can hit up to three.
- **Pointing help turns you, and never the blow** ([actions](actions.md)).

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

### The smear

The check follows the blade, and how far it reaches changes during the strike. This is a blow from above that takes 0.12 seconds to come down:

| | How far it counts, from the middle of him |
| --- | --- |
| **First half of the strike** | 1.4 m, exactly as far as the blade is drawn |
| **Second half** | It shoots forward, from 1.4 to 2.2 m |
| **Hit point** | 2.2 m, once. Then it is over, and the rest of the swing is only drawn |

![The strike from above at three moments, and where four players stand at the hit point](fighting-smear.svg)

- **It grows forward and never sideways.** It goes the way he committed himself to, in a strip as wide as the blow: 35 cm to either side of its middle. Beside the strip only the drawn blade counts.
- **The hit point is easy to know.** The weapon is in the middle of your view, its tip about 40 cm in front of your eyes. The sound, the jolt and the harm come then. It never goes through the camera.
- **It meets you once.** Whoever has been met is on the blow's own list, whether the blade or the smear got them. Whoever walks into the blade is met by it a moment sooner.
- **What it asks for is the middle of you,** never a shoulder that you can't see. The blade alone may touch any part.
- **A wall, a post or a shut door** between him and the middle of you stops it.
- **The length of a step doesn't matter.** The step in which the hit point falls asks at exactly that moment.

What you see, if he is where he means to be:

| You | What happens |
| --- | --- |
| **Stand still** | You are hit, always, unless something turns it aside |
| **Step aside early,** just after he committed himself | The weapon comes down beside you. Missed |
| **Step aside late,** in the last tenth of a second | You are still in the strip. Hit |
| **Step back early** | The tip passes well in front of you. Missed, once you are 40 cm further away |
| **Step back late** | The smear still gets you. Hit |
| **Go in past his shoulder** | You are beside the strip. Only the blade itself can get you |

**Each blow has values of its own,** and his arm shows you which is coming:

| | Drawn | At the climax | To either side | What gets you out |
| --- | --- | --- | --- | --- |
| **From above** | 1.4 m | 2.2 m | 35 cm | Aside or back |
| **Thrust** | 1.5 m | 2.4 m | 25 cm | Aside |
| **Cut from the side** | 1.4 m | 2.0 m | 80 cm | Back |

Together with the moment when it begins to grow, those are all the numbers of the curve. A test draws the strip from them for each step of a strike, and the [ring](#the-ring) shows the same picture.

### When he commits himself

From that moment the direction is fixed and nothing follows you. When it should be is the [open question](#the-open-question).

**It has to leave you enough time.** The step that saves you takes 0.1 seconds at Dagger's walking pace, and most people need about a quarter of a second to react. So there have to be about 0.37 seconds between his commitment and the hit point. If he commits himself when his arm is all the way back, today's times in Dagger leave you 0.31 with a person and 0.24 with a beast. Both would have to hold a little longer.

### What this costs

- **Ground.** Everyone needs room to come in and to go out again. Where he can't go back, he stays and guards.
- **Corridors and close up.** If you walk right up to him, he uses a short blow without a smear: a shove, the pommel, an elbow. If he has none, he steps back first.
- **Whoever never stops walking.** In 0.37 seconds you walk 1.3 m, so whoever circles all the time is out of every strip. An enemy may therefore aim ahead, as Dagger's archers do: at the place where you would be if you just went on. Then it takes a change to get away, such as stopping or turning round. How far ahead is a value of each enemy, and at first it is nothing.
- **Several at once.** Only a few have their turn, and two hit points on you are never closer than 0.3 seconds, or no guard and no step could answer both.
- **One behind you.** You don't see his warning. So he waits while someone in front of you strikes, his warning takes longer and can be heard, and a mark at the edge of the picture shows where he is.
- **Rats.** Looking straight ahead, you only see a rat from 2.1 m on. It threatens from 2.4 m and leaps 1.4 m, up into your view. So its jaws need only a short smear, from 0.4 to 1.4 m.
- **Giants.** A head 4 m up only comes into the picture at 3.7 m. He stays there and doesn't come in, because his club is drawn 3.3 m long. His smear goes to 4.1 m, 60 cm to either side. You get away far back, or in past his legs.

### Two who aren't players

**The same curve, only flat.** From the side you would see a gap, so it doesn't grow: they come in until the blades really meet, about 1.3 m apart, and the drawn blade decides, on any part of the body.

**The values belong to whoever is struck at.** Nothing asks whether that is the player. "Seen from inside" is a set of numbers, and whoever is fought in first person has it. In a game with the camera behind the player, the player would have the other set.

| First guesses, for the [ring](#the-ring) | Seen from inside | Seen from outside |
| --- | --- | --- |
| A man with a sword threatens from | 2.4 m | 2.4 m |
| His blow brings him to | 1.8 m | 1.3 m |
| The smear | As the blow has it | None |
| What has to be in its way | The middle | Any part of the body |
| At least between commitment and hit point | 0.37 s | As the motion has it |
| At least between two hit points | 0.3 s | Nothing |
| A warning from behind | Half as long again, and a sound | As usual |

## Your blow at them

**The crosshair decides whom you hit.** This is Patch's rule. The weapon in your hand is there for the look and the feel, and has no say. At the hit point one line goes straight out from your eyes, as far as the weapon reaches. Whoever is under the crosshair and in reach is struck, and nobody else can catch the blow before them. The place on the body is where the line meets it.

- **If nobody is under the crosshair,** the line is tried once more, 10 cm thick. So a blow that just grazes somebody still counts. That is a value of the weapon. It never turns your view or the blow.
- **It doesn't add up with [pointing help](actions.md).** That help turns your view before the blow, by as much as you have set for your mouse or controller. If it has brought somebody under the crosshair, the thicker line is never asked for.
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

**A guard** costs stamina for as long as it is up. It takes a moment to rise, and a tap shows a whole short one. What comes from the front it stops for certain, a blunt weapon by half. Every blow it stops costs more stamina, a heavy one most, and when you are out of breath it falls.

**Anyone can guard who can show it.** It is a switch on each character, for people and creatures alike. A man with a shield has it. So does a magical creature with an effect that shows its block. A giant snake doesn't, and neither does a man who has no pose for it.

**You can be pushed too.** A push moves you as it moves others. Only a heavy blow from something much heavier than you staggers you. That is tried in Crossroads before either game turns it on.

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
| after | You hold the guard | You tire | Time goes on while you hold it, and you tire. Let go, and it stands still |

So in a waiting world you can think as long as you like before you strike. But your own swing lets time pass, and his axe comes down in it if you were too slow. Only what you do keeps that world going. The swing of an enemy doesn't. Bandaging lets time pass as well, so a blow that was already coming can land meanwhile.

## A fight half near and half far

Near you a soldier has a body, and his blow has to meet someone. Far away he is a line in the ledger, and a rule counts. Each game says how near is near.

**Only one question is answered differently: whom does the blow meet?** Near, the blade answers it. Far, the game's rule does, by a chance from skill, weapons and numbers. It says who was met and from which side, because a guard has to know. After that come the same nine steps, the same formulas and the same one way to be hurt. So armour, poison and a killed captain mean the same on both sides.

**Who decides:**

1. **Each person is on one side at a time,** and the roster says which. Whoever is here is awake and fights with his blade. Whoever is away is counted for. In a fight nobody is here and asleep, or a blade could meet somebody whom the rule is counting too.
2. **Two who strike at each other are on the same side.** When one of them comes near you, so does the other. If there isn't ground and room for both yet, both stay far. The border runs between pairs, never through one. Whoever was only helping against one of them looks for somebody else, or no pair could ever be parted from the whole battle. If his blow is already under way, he can't aim it at anyone else. Then he comes too, or the pair waits until it has fallen, which is a second at most.
3. **Whoever is far chooses only from those who are far.** If nobody is left there, he walks to where the fight is, and that brings him near.
4. **Shots do cross.** A volley from the far hill leaves at its moment and comes down at its moment, as the gun's does in the small fight. Whatever ground it crosses on its way decides what it meets there: bodies near you, the rule elsewhere. So you can walk into a ball that was meant for somebody else. It is one shot all the time, also when whoever fired it is dead by then.
5. **If a game has room for sixty bodies,** the pairs nearest to you get them. The rest of the battle is counted, although you can see it.

**What goes over** when someone comes or leaves: health, stamina, effects, ammunition, whom they are fighting, where they stand, and how long until they can strike again. All of that is theirs on both sides already.

**A blow has one moment at which it falls, and keeps it.** If you ride away while a sergeant draws back, his blow falls when it would have, and the rule says whether it meets. If you come while one is due in half a second, you see his arm already raised. The same goes for an arrow in the air. So nothing falls twice or never because you came or left, and a duel ends only when one of the two is dead, gone or called away.

**While the blade itself is on its way, nobody changes sides.** That is a tenth of a second or two. Whoever began to decide it finishes it, so that a miss stays a miss, and nobody who was met is met again. Before and after that they cross freely.

**Slow ground decides nothing.** If you could already step in and the ground isn't ready, the world is held until it is, as on [arriving somewhere](places.md). Whether you can still block mustn't depend on how fast the machine loads.

**The far fight has moments, and nothing is worked out ahead.** Each pair has one moment when the next blow falls. What it does is decided then, from how things stand then. If you kill the captain at noon, nothing after noon still counts on him. Before a blow falls, whoever strikes it has to be alive still, also if an arrow killed him a minute ago and nobody has looked. Two blows at the same moment both fall, so two can kill each other. That goes for near you as well, where today the one who happens to be asked first survives. All fights in the world share one line on the clock, which knows the earliest moment of any of them. Each fight has its own dice, or one would change how another ends.

**It takes as long far away as near.** The times come from the same list of blows, and are converted by the pace of the world, as those of [journeys](journeys.md) are.

**What you see from a hilltop** is men who strike and fall because the rule says so. The drawing decides nothing.

**How we would know that it is fair:** ten against ten is fought a hundred times near and a hundred times far, without you taking part. A hundred more go to and fro over the border. The same side should win about as often, after about as long, with about as many left standing. Blow for blow they can't agree, because a blade and a chance aren't the same thing. How far apart the two may be is each game's choice. The same trial finds the chance that the far rule needs.

## What a save holds, and hours that pass at once

**All of this is new.** Today a save in Worlds forgets a blow and an arrow too, and says so when you load. Only the small fight waits for your arrow before days pass. Elsewhere in Crossroads you are refused a rest, on the road while you strike or your arrow flies, and in the village while an enemy is near.

- **A blow under way is saved:** which one, since when, whether he has committed himself, and to which way and place, whom it has met already, which side is deciding it, and whether that is over. A blow that has missed and one that hasn't reached anyone yet have both met nobody, and only the second may still hit. After loading, it goes on from there. If you were drawing back a heavy blow and aren't holding the key any more, it is dropped, as it is when the window loses the keys.
- **An arrow in the air is saved:** where it is, how fast, whose, and what it does.
- **So are a stagger, a push and a fall,** or a save would set a stunned orc back on his feet.
- **So is a guard** that has begun: how far it has risen, how long it has to stay up at least, and what it costs. If you tapped it before you saved, it still catches the axe after loading. Whether you hold the key is asked again.
- **Before hours pass at once, everything under way comes to its end** in ordinary steps, and nobody starts anything new. That takes a second or two, and is done once, however many pieces the hours are cut into. Otherwise every piece would give everybody a new truce. Then the fight belongs to the rule, for as long as those hours last. You can't lie down while somebody is after you ([time](time.md)), so this is for those who fight each other, and for you when you have been beaten.
- **Who has been beaten lies there while the last blows fall,** and wakes when the hours are over. What the others did meanwhile was counted.

The small fight made the gunner's blow a coarse moment, which you can step away from and not block, because a save or a night's sleep would have lost a swing. With the start, the direction and the moment of a swing kept, his blow can be a real one again.

## Weapons in your hands, and the feel of a blow

The Engine already moves held weapons and arms, and both games use it. Worlds adds the tie to the blow: the motion always takes as long as the blow does, and the blade seems to stop at what it met.

A blow that lands tells three things: from where, how heavy, and what came of it. It was turned aside, stopped by armour, wounded, staggered or killed. Each game makes its own sound, blood and jolt from that. The view may lean and shake, and the aim never does. Whoever turns camera movement down loses none of the rest.

The slowed instant of a heavy blow is a line on [time](time.md)'s list.

## Whose turn it is

Only a few at once strike at one person, and the others wait around them or look for another way. Worlds has that already, and Dagger uses it. Whoever can't get to a place keeps nobody else from it. A game sets the number, and Wandering can leave it off. In a battle it goes for soldiers too, so ten don't fall on one.

## Who owns what

| | |
| --- | --- |
| **Engine** | Whether a moving shape meets a body or a wall, falling bodies, held weapons and arms, fire, and whatever stores health, stamina and goods |
| **Worlds** | The times of a blow, its path, the order from hit to wound, guard, force, arrows, the far fight, what is saved, what a fallen body holds |
| **Each game** | Weapons, creatures, every number and formula, what each side can do, looks and sounds, what being beaten means |

Choosing which attack to use, and noticing someone, belong to Noticing and minds. How a thing wears out belongs to Things. Spells stay with Dagger, and a spell that flies can use the arrow.

## What each game would change

**Dagger**

- **An enemy's blow follows [the rule above](#an-enemys-blow-at-you).** Today it is a box in front of him, 1.2 m wide and high and 2.25 m deep, that starts at the height of a man's eyes, for a rat too. He begins at three quarters of that depth, 1.7 m. He would threaten from further off and come in with the blow. More blows will miss somebody who moves, and none somebody who stands still. One path for each kind of body will do to begin with: person, beast, large.
- **All of its fighting goes into the [one place](#one-place-and-where-a-game-hooks-in),** and the old handling is gone when it is done.
- **Your blow goes by the crosshair.** Today a swing casts lines along its whole cut, from 37 degrees on the right to 61 on the left for the first quick one, each as long as the weapon reaches. The first body any of them meets gets the blow (`SwingSweep`). Those lines go. The cuts stay as they are drawn, and give the way a struck enemy goes.
- **Everybody is thrown the way of the blade.** Today a push goes straight away from you, a flinch away from where the striker stood, and the dead away from whoever killed them. So all three go along the line between the two, and none follows the swing.
- **It hits one, or several if he is large.** The box hits everyone in it who isn't on his side.
- **Where limbs are comes from the rules.** Today those with the new bodies are met at their limbs as they were last drawn. The Engine can say where a limb is without drawing it. What that costs for a hundred isn't measured. If it is too much, they get boxes.
- **Blows and arrows are saved.**
- **The guard becomes certain** from the front. Whoever can show a guard may block, and blows push you too.

**Wandering**

- The cone, the roll to hit and the fixed push go. Accuracy makes critical blows likelier and narrows the spread of guns. Evasion goes. Agility makes you recover sooner from your own blows.
- **None of that is fixed.** Patch means to build many things on gunpowder. Each of these is a step or a number of the game's, which it can add, replace or leave out [without touching Worlds](#one-place-and-where-a-game-hooks-in).
- Guard, heavy blows and a kick come in. The second button is a guard only with something in hand that can guard. With a gun it still aims, and with the hammer it still takes a piece away.
- **Fighting costs stamina.** Its lead proposes, for the 35 a new character has: 4 to 8 for a swing, 10 to 16 for a heavy one, 5 or 6 for a kick, 3 or 4 a second for a guard. None comes back during a blow or for half a second after it, or light swings would be free. That is for its own trial to settle.
- Its guns become very fast shots.
- What its creatures do in caves stays, with the grabs, the numbness and the blows that break them off.
- Its dead can be searched, if there is anything to find.

**The new game** gets both sides of a battle. Its muskets are the first thing for it to try.

## Left out

- **A guard that throws the enemy off if it is raised at the last instant.** Neither game has it. The times are there if somebody wants it.
- **Blows that catch on each other, and blades that get stuck.**
- **Where on the body you are hit.** Nothing depends on it at first. Dagger goes on rolling which armour counts, because you have no limbs that could be hit.
- **Fighting on horseback.** It is planned in Dagger and stays there (#10624).
- **How an army decides.** That is the new game's.

## Decided so far

Patch, on 2026-12-25:

1. **A guard is certain** from the front, and not a chance. As suggested.
2. **Blows can push you,** and very heavy ones stagger you. As suggested, and tried in Crossroads first.
3. **Anyone can block who can show a guard,** person or creature. It is a switch on each character.
4. **Wandering's accuracy, evasion and agility** change as suggested, and stay easy for the game to change later.

He also said yes to trying the [four border cases](#what-crossroads-has-to-show) with the blows that Worlds has today. They are being built, and the page changes if one of them fails.

For an enemy's blow at you he had the idea of the [smear](#the-smear). For [your blow at them](#your-blow-at-them) the crosshair decides who is hit, and the blade which way they go.

He wants all of a fight's rules in one place, with what is special for a first-person player in there too. Fighting gets a longer design phase than the other pieces.

## The open question

**An orc raises his axe while you walk around him. Should he turn with you until the axe is all the way up, or strike where you were when he began?**

- **He strikes where you were** (as now). His whole swing takes 0.9 seconds, and you walk 3 m in that time. So you are safe if you just keep walking, and don't have to watch him.
- **He turns with you while the axe goes up,** no faster than a man can turn, and stops when it is all the way back. From then on he can't follow you. You have to watch for that moment and then step away.

Suggested: the second. It makes the warning worth watching. It also changes what you decided on 2026-12-24, that nobody turns during a blow, and that is why it is asked. The [ring](#the-ring) would have a switch for it, so you can also answer after trying both.

## The ring

A plan, and not built yet: a small room in Crossroads where Patch can find these numbers by trying.

- **One enemy at first,** and a choice of who: a man with a sword, one with an axe, a rat, a giant. Then a second one, in front or behind. The camera and your pace are Dagger's, or Wandering's.
- **Sliders for the curve:** how far the blade is drawn, how far the smear goes, when it begins to grow, how wide the strip is. **And for the rest:** where he threatens from, how far he comes in, how long the warning, the hold and the strike take, how far he aims ahead, how long he waits between blows. One switch says when he commits himself.
- **After each blow you can hold the world and look at what counted:** the strip from above as in the picture, step by step, with you in it, and beside it what you saw at that moment. A sentence says it too: "Hit by the smear. You were 12 cm inside the strip."
- **Four exercises of ten blows each:** stand still, step aside early, step aside late, step back. Then ten where you do as you like.
- **One key means "that was wrong".** You press it after a hit that you had got away from, or a miss that should have hit. The numbers are right when it is pressed least. The ring can change the values without telling you, so that you judge the blow and not the slider.
- **Without a smear, for comparison:** he only comes in, or the blow only reaches further. And Dark Messiah's way, aimed at you as you stand at the hit point.
- **Your blow at him** in the same room, with a switch: the crosshair alone, or the crosshair and a width. Sliders for how thick the second line is and how wide the blow, and a switch for whether the crosshair shows reach. The picture shows which way he was thrown.
- **It writes down the values you settle on,** as the set a game takes over.

A made-up player who reacts after a quarter of a second does the same exercises a hundred times over. That shows whether a blow can be escaped at all, and catches it later when somebody changes a time. How it feels only Patch can say.

The ring needs a blow with a commitment, a curve and a hit point, for one enemy. Saving, the far fight and the nine steps aren't needed for it.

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
| **The [nine steps](#from-the-hit-to-the-wound)** | Its own formula, Worlds' own, or nothing. More steps between them | The step isn't there |
| **What is told** | Nothing any more. It hears began, committed, met, missed and what came of it, and makes sounds, blood and practice of that | |

**Whatever hurts without a blow gets on further along.** A spell that is cast or a drawn bow starts at the top. Fire, a trap and an exploding spell get on at "whom may it meet?". A fall, drowning, poison and hunger get on at step 7, because nobody aimed them. A death that a story wants has a way of its own, which [exists already](actors.md#hurt-but-not-killed) and has to be given a reason.

**A step is a small piece of the game's own code.** It is given the blow, who struck, who was struck and from which side, what has come of it so far, and that struck person's set of values. It may change the harm or the push, or turn the blow aside. Numbers such as accuracy or powder are the game's, and Worlds doesn't know their names. So a game can add a step, replace one or leave one out, and bring in a number, and Worlds stays as it is.

How that could look, for one thing in each game. The names aren't settled.

```csharp
// Dagger: a guard is certain from the front, a dodge is a chance, and strikes with blunt weapons are only halved.
steps.Aside = (ref Hit hit) =>
{
    float share = hit.With.Is(Blunt) ? .5f : 1f;
    if (hit.OnGuard || dice.Under(DodgeChance(hit.Struck))) hit.TurnAside(share);
};
steps.Armour = (ref Hit hit) => hit.Harm -= ArmourOn(hit.Struck, dice.BodyPart());
```

```csharp
// Wandering: no dodge. Accuracy makes critical blows likelier, and gunpowder brings a step of its own.
steps.Aside    = Steps.Guard;                       // Worlds' own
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
// All three: how you are struck at is a value on whoever plays, and no step asks who that is.
person.Add(StruckAt.SeenFromInside with { ComesTo = 1.8f, LeastHold = .37f });
```

**What a game doesn't do beside it:**

- take health away itself
- keep a clock of its own for a blow, or look for whom it meets
- ask in a step whether somebody is the player. What is special about first person is in those two values, and what is special about steering is over before the blow begins
- change something when it is told what happened. If a hit has consequences for the fight, it is a step. If they start another blow, that one goes down the road after this one

**How that is kept.** Worlds brings a test that each game runs with its usual check. It reads the built game and fails, with file and line, when anything outside the road lowers health, looks for bodies in order to strike them, or compares somebody with the player inside a step. Exceptions are on a list in the game, each with a reason. Dagger begins with all of today's places on it. The list may only get shorter, and Dagger's change is done when nothing old is left on it.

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

**The fourth comes first,** on the blows that Worlds has today, and has Patch's yes. If the border doesn't hold, the page changes before anything else is built.

## What it should cost

- **Today:** in Dagger a whole step with a hundred attackers in the open took 32 to 39 thousandths of a second, where a game has 16.7. That was measured for #12548. Most of it isn't blows. Only about three of the hundred were striking at any moment, and the rest waited or walked. Since then #12744 has made what they ask of doors about ten times cheaper. Dagger measures the whole again in #12722.
- **In a battle everybody has an opponent,** so far more strike at once. If each does so for a tenth of the time, that is ten paths a step.
- **The aim:** a hundred who all fight each other cost less than one thousandth of a second a step for the blows alone, and use no new memory. Walking and choosing come on top, and are the greater part.
- **Far away** a pair costs nothing until its moment. A thousand pairs with a blow every three seconds are about six a step.

The last three are reckoned and not measured.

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
| Whatever holds you is struck before anyone else | Wandering #12607 |
| A blow breaks off what a creature was about, and can cut its seal across a doorway | Wandering #10961 |
| Townspeople who happen to stand by aren't struck | Wandering #12612 |
| Early strikes are kept, but not while your hands are busy with a bandage | Wandering #12724, #12730 |
| Held, a pickaxe digs swing by swing, and a swing that struck a creature doesn't dig | Wandering #12727 |
| When the world is held, a held swing ends too | Wandering #12728 |

## Where it is in the code

When this is agreed, [playing in words](playing-in-words.md) has to change too: it says that a swing isn't saved.

Dagger's paths start at `src/WorldRpg.Rulesets.Daggerfall/Combat/` and Wandering's at `src/CraftSurvive.Game/Modules/`, both on their `worlds` branches, where nothing else is said. Those of Worlds start at `src/RustyWorlds/`.

| | Dagger | Wandering | Worlds and Crossroads |
| --- | --- | --- | --- |
| Times of a blow | `DaggerfallPlayerAttackClock.cs`, `DaggerfallAttackTuning.cs`; `src/WorldRpg.Kit/Combat/AttackExecution.cs` | `Combat/CombatModule.cs`, `Creatures/HunterRules.cs` | `Actors/Strikes.cs`, `Actors/Doing.cs` |
| What it meets | `src/WorldRpg.Kit/Combat/ActorContact.cs` | `Combat/StrikeRules.cs`, `Combat/PlayerStrike.cs` | `Actors/Strikes.cs`: an arc across the floor, which becomes a path |
| Hit to wound | `DaggerfallContactDelivery.cs` | `Rpg/CombatRules.cs` | `Actors/Harm.cs`: the harm only |
| Guard | `DaggerfallContactGuard.cs` | None | None |
| Force | `DaggerfallStrikes.cs`; `src/WorldRpg.Kit/Actors/ActorReactions.cs` | `Creatures/CreatureModule.Combat.cs` | None |
| Feel | `DaggerfallStrikeFeel.cs` | `Combat/FirstPersonHeldView.cs` | None. Engine: `Rusty.Engine.FirstPerson` |
| The dead | `src/WorldRpg.Rulesets.Daggerfall/Items/DaggerfallCorpseLootModule.cs` | `Creatures/` | None |
| Turns | `src/WorldRpg.Kit/Ai/PursuitCoordinator.cs` | None | `Walking/MeleeCircle.cs` |
| Far fights | None | None | `crossroads/Causeway/SmallFight.cs` |
