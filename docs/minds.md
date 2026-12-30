# How enemies think and fight together

Patch agreed to this on 2026-12-29 (#13201). [What he decided](#what-patch-has-decided) stands further down. The list and the choice are built (#13203), and the enemies in Crossroads' ring use them to do exactly what they did before. With a switch in the ring they [answer to what you do](fighting.md#enemies-who-answer-in-the-ring) (#13204), for Patch to try. With another they can [lose heart](fighting.md#enemies-who-can-lose-heart-in-the-ring) (#13205), also for him to try. Company isn't built yet, and no game changes until he agrees to that too. How it is to be built, and the [fixes that must not be lost](minds-in-code.md#fixes-that-must-not-be-lost), are on [a second page](minds-in-code.md).

**The idea:** everybody has a short list of what they could do now. They take what is worth most to them, stay with it, and look again when something has happened. Courage and company don't decide anything themselves. They only change what each choice is worth. So there is one system, and not one for fighting, one for packs and one for running away.

It stands on [the fight](fighting.md), which says how a blow goes and whose turn it is, and on [noticing](noticing.md), which says what somebody knows.

## What you would notice first

- **They do things for a reason you can see.** He strikes from above because you hold your guard.
- **Those who wait have something to do.** One comes up at your side, one keeps you off the archer, one runs for help. You can stop him.
- **They lose heart.** Their leader falls, two are down, and the others hang back, run or throw down their swords.
- **Wolves come from several sides, and rats just come.** They differ in what they do, and not only in how hard they bite.
- **Your companion takes some of them off you.**

## Why

**The choice has been made four times, each time differently:**

| | How it is chosen today | What is missing |
| --- | --- | --- |
| **The ring in Crossroads** | A wait, a turn, then a blow by dice | He doesn't look at what you are doing, apart from sometimes raising his guard |
| **Dagger** | Most follow the original's pattern. The battlemage, the ranger and the bear weigh everything they could do, and can run | They weigh it anew at every step and are held to nothing but running. The rest never run |
| **Wandering** | One attack for each creature, whenever its time has come. Packs call each other and spread out | Nothing is weighed. No hunter runs, however badly hurt |
| **Chaos** | The soldier with the sabre and the mage: a wait, then dice | The same as in the ring, written again |

- **Nobody yields,** in any of the games.
- **Two pieces decide where people stand and don't know of each other.** One hands out the places round you, the other says who may strike next. So somebody can have a good place and no turn, and somebody else a turn and no place.
- **Circling is hardly seen.** In Dagger's walking trial it and backing off took about a tenth of the time. What you see of an enemy's thinking is when he comes, from where, and with what.

## Three pieces, in this order

| | What it is | What it is worth if we stop there |
| --- | --- | --- |
| **1. One choice** | What somebody does next, and why | A single enemy who answers to what you do |
| **2. Courage** | Hanging back, running, yielding, coming back | Fights that end before the last one is dead |
| **3. Together** | Who presses, who waits, who goes round, who covers | Several who fight as a group |

## 1. One choice

**The game gives each kind a list:** strike from the right, strike from above, raise the guard, step aside, keep away, shoot, cast, wait, fetch help, run, yield. For each it says what it is worth and what makes it worth more or less. **Worlds does the rest,** the same for everybody:

- **It strikes out what can't be done now, and says why:** too far, no clear line, no turn yet, no arrows, that hand is busy.
- **It takes the best, with a little chance.** Among those that are nearly as good, dice decide. So you can't read him after two fights, and he does nothing silly either.
- **He stays with it.** A blow that has begun goes through its strike and its rest, as today. A place he is walking to stays his place. He changes his mind for something clearly better, and not for something a little better.
- **It can always say why.** A developer sees over his head what he chose, what came second, and what he couldn't do.

This is a man with a sword and a bolt in his left hand, two and a half metres from you. You hold your guard. The numbers are made up:

| What he could do | Worth | Because |
| --- | --- | --- |
| **Strike from above** | **60** | He has the turn. You hold your guard, and this costs you more |
| Strike from the right | 40 | He has the turn. Your guard would stop it |
| Step back | 15 | He isn't hurt |
| Raise his guard | 10 | You aren't striking |
| The bolt | – | Too close |
| Run | – | He is steady |

### When he looks again

- **His deed is over,** or was broken off.
- **Something happened to him:** he was hit, he got the turn or lost it, a blow or a fuse threatens him.
- **Something happened that he noticed:** a friend fell, called or ran. He lost sight of you, or sees you again.
- **Otherwise about three times a second.** Then only something clearly better changes his mind.

**What he answers to, he needs time to see.** Between your arm going back and his answer lie a few tenths of a second, set for each kind. He goes by what your body shows and never by your keys. Behind his back he sees nothing.

### He knows only what he has noticed

That is a rule without exceptions. If he lost you behind the barn, he goes where he last saw you. If only his friend sees you, he learns of it when the friend calls and he hears it, or when he sees him run at something. A group has no knowledge of its own either: a leader who falls behind a wall is still alive for whoever didn't notice.

### Whom he goes for

A choice too: whoever hurt him last, else whoever is nearest. He stays with that one unless another is clearly nearer, and gives up for a while on somebody he can't get at. Wandering has these rules already.

### Whose time it is

Patch wants a world that can wait for the player. So all of this counts in the time of the fight, as [blows do](fighting.md#in-a-world-that-runs-and-in-one-that-waits):

- **While the world waits, nobody thinks.** Standing still gives you time to think, and gives them none.
- **When it runs slowly, they think slowly,** and take as long to see your blow as the blow takes to come.
- **The next look is a moment, and not a number of steps.** Half a second in one go or in thirty pieces brings the same looks at the same moments with the same dice.
- **Before hours pass at once,** blows under way come to their end. After that it is a fight [without you](#two-sides-without-you), and somebody who was running has got as far as he would have.

## 2. Courage

**One number with its reasons.** It is added up when he looks, so it can't drift, and a healed wound gives its share back. The numbers are first guesses, for a raider who starts at 55:

| Takes away | | Gives | |
| --- | --- | --- | --- |
| His own wounds | up to 40 | Each friend near him | 5, up to 20 |
| Each of his who fell or ran | 10 | His leader near him | 10 |
| His leader fell | 25 | You are badly hurt | 10 |
| He feared you [before this](people.md) | up to 20 | He guards his home or his young | 30 |

- **Steady,** above 40: he fights as his list says.
- **Wavering,** 20 to 40: he keeps further off and lets others go first. Then you can see that one more push would do it.
- **Broken,** below 20: he runs or yields.

**Nobody breaks without having wavered for a while,** 0.8 seconds in the ring, however much he loses at once. Else you couldn't see it coming.

What people [feel about each other](people.md) for days is one share of it, and what happened in the fight goes back there afterwards. So there aren't two kinds of fear.

**A flight takes heart from those who see it.** Each has a start of his own and needs a moment, so they don't all turn at once, and somebody may stay.

### Running

He runs where he has somewhere to go: home, to his friends, or just away, trying other directions if the first is shut. Then one of three things happens:

- **He is cornered.** Then he yields, if his kind does, or turns and fights without wavering again.
- **He gets away and finds his heart again.** He has to be clearly above the line and to have rested some seconds. Then he may come back, [once](#what-patch-has-decided).
- **He is gone.** He leaves you alone for as long as the game says, unless you strike him.

### Yielding

Only people do it, and seldom, and it [can be trusted](#what-patch-has-decided). He drops what he holds, kneels, and everybody can see it. From then on:

- **Nobody picks him as a foe,** your companion included. Your own blow goes past him unless you aim at him, as it does with townspeople.
- **He is out of this fight** and strikes nobody. Only if he is struck again does he run, or fight if he can't.
- **A blast or a stray shot can still hurt him.** Whether he dies of it is settled where it is for everybody, on the way [from the hit to the wound](fighting.md#from-the-hit-to-the-wound). Yielding makes nobody immortal.
- **Whoever is protected stays protected,** whether they yield or not. In Wandering a townsperson goes down and dies only by a deliberate act.
- **What you may do with him is the game's:** let him go, disarm, bind, rob, question or kill him, and what people think of you for it. Worlds says who yielded, to whom and when.
- **If nobody does anything, he gets up after a while and leaves.**

## 3. Together

**Those on one side who are after the same foe, and know of each other, are a group.** It gives each of them something to do, when somebody comes, goes or falls and else once a second. That only makes a choice worth more: a coward whose turn it is to press may still hang back.

| | What they do |
| --- | --- |
| **Presses** | Has the turn and a place close to you |
| **Is next** | Stands just out of reach with the blade up, and comes in when the other steps back |
| **Goes round** | Comes in from your side, not in a line behind the first |
| **Shoots or casts** | Looks for a clear line. The others keep out of it where they can |
| **Covers** | Stands between you and the one who shoots |
| **Fetches help** | One of them only, and only if they aren't winning. He brings people who exist and have to walk here |

**One agreement about places and turns.** The few places close to you, the ring outside them, how many may strike at once and the pause after a hit all stay. New is only that they are asked together. Whoever gets a turn has a place to use it from, and whoever goes round gets a free place at your side and not the nearest one. Dagger and the ring stand on both pieces, so it is said below [what must stay the same](#a-trial-in-steps).

**The leader** is somebody the game names, or nobody. When he falls, those who know it lose heart. For a second or two nobody gets anything new to do. Then a deputy takes over, or they go on without anybody covering or fetching help.

**They call their plans aloud,** and [what they call is true](#what-patch-has-decided). That is how the others learn of it, and it warns you too.

**They don't hit their own.** Blades go past their own side, as decided. Whoever shoots waits while a friend is in the line, and after about a second looks for another. A mage doesn't burst a fireball where his friends stand.

**Between two who aren't players** there are places but no turns. They hit each other as well as they can.

### Fair, and not polite

Enemies hold back so that you have a chance. If you notice that they do, the fight is spoilt. So:

- **Whoever waits does something that serves them.** He shuts off the gate, goes for your side, reloads, drags the bench out of the way. Nobody stands and watches.
- **A turn never looks like a queue.** It doesn't go round in order. It passes to whoever is best placed, often while the other's blow is still coming to rest, so there is no empty moment between them. Only a blow that has hit you gives you your pause.
- **Whoever has no turn still threatens.** He comes to the edge of his reach, and if you walk into it, the next turn is likely his.
- **Nobody strikes or shoots from outside your view unannounced.** From behind the warning is longer and you hear it, and the first shot of each misses, [as today](fighting.md#whom-you-know-about). Somebody who goes round can be seen or heard going.
- **A better enemy picks a better moment. He doesn't just guard more.** After his duel with the mage Patch said that he doesn't defend that well, and that it would probably get frustrating if he did. How well they defend stays each game's setting.

## Kinds

What differs is the list and five settings: how fast they answer, how much is chance, how much heart they have, what they do when it is gone, and how well they work together.

| | What is on the list | Alone, and as many | When the heart is gone |
| --- | --- | --- | --- |
| **Rat** | Bite, dart back | Each for itself. Braver as many | Runs. Comes back when others do |
| **Wolves** | Lunge, circle, bite and be gone, howl | One in front, the others from the sides, and nobody covers. Alone one only follows you | They run together, and may follow you for a while. No animal yields |
| **Soldier with two hands** | Four blows, guard, bolt | Alone he takes his time. As many they cover and call | Yields, or falls back in order |
| **Mage** | Short spell, long spell, ward, keep away | Stays behind the others. Alone he looks for distance | Runs early |
| **Big beast** | Sweep, stamp, charge | Picks by where you stand: in front, at its side, or far off. Small ones stay out of its way | Hardly ever. It walks off |

- **With two hands** each hand has a list and is asked when it is free, so both can act at the same moment. The game says which two go together. Each blow asks for a turn, as today.
- **Something can have no heart to lose,** such as a thing made of stone. It chooses like all the others and never breaks.
- **Whoever flies** chooses the same way but takes no place on the ground. One that is perched takes off before it strikes.

## Two sides without you

**Near you it is all the same,** only that nobody has to be fair. A watchman and a raider choose, lose heart and yield as they would with you.

**Far away** nobody has a body, and a fight is a few [moments on the clock](far-fights.md#a-fight-half-near-and-half-far). At each such moment three things from here count: courage with the same reasons, whether the leader stands, and who goes for whom. Sides, places and cover are left out, and their worth goes into the odds.

**What must agree** is the outcome in kind: who wins how often, how many fall, how many run. That can be counted over some hundred fights, near and far.

**Coming near never rolls the dice again.** If you arrive in the middle of a retreat, you find the same people, running the same way, with the arrows they have left. A battle with many on each side hasn't been tried, and this page doesn't promise it.

## Your companion

**He fights by the same list as everybody.** Four things come on top:

- He goes for whoever is at you, or whom you are at.
- He keeps near you, out of your line and out of the doorway.
- If you fall, his leader has fallen.
- He leaves alone whoever has yielded.

**Each of you has places and turns of your own.** So somebody who goes for him isn't at you. That is what makes him worth having.

## How it plays out

**Four raiders in a farmyard.** One leads, one has a bow. The gate is behind you.

| Second | What you see | Why |
| --- | --- | --- |
| 0 | The leader shouts "Round the side!" One runs off along the barn | He saw you. The others learn it from the shout |
| 2 | An arrow goes past your ear into the gate | His first shot misses, as always |
| 3 | The leader strikes. You step out of it. He is still coming to rest when the second is there from the left | The turn has passed on. The second stood just out of reach and had the place |
| 5 | The third comes out beside the barn, blade up. You hear him, and turn | He had to come into view first. He has no turn yet, and shuts off your way to the cart |
| 12 | You strike the leader down. For a moment nobody comes | They saw it. Each has lost heart |
| 14 | The archer runs. The second backs away with his blade up | The archer had less heart from the start and stands alone, so he breaks. The second wavers |
| 18 | You wound the second. He throws down his sword | The gate is shut, so he can't run |
| 20 | The third is still there. He was behind the barn when the leader fell, and hasn't lost that heart | He only knows what he saw |

**Three wolves on the road at night,** with a companion.

- **A howl, and two answers.** One has seen you, and the others have heard it. It stands on the road and comes no nearer, while something moves in the grass on both sides. It holds you until the others are there.
- **The left one lunges and is gone again.** Your companion turns to the right one, because it is nearest to you, and strikes it down.
- **The other two run,** for a wolf's heart depends on how many they are. They stop at the edge of the wood. If you lie down to sleep here, they come back.

**The raiders again, against four of the village watch.**

- **You watch from the hill.** It is quicker and rougher than when they fought you, because nobody has to be fair. The watch guards its home and holds the gate, and one of them runs for help.
- **You go away in the middle.** It goes on, a blow at a time on the clock, with the same wounds, the same courage and the same dice. The raiders' leader falls, and one yields, for the same reasons as near you.
- **You come back an hour later.** One raider sits bound at the well, and one lies in the yard. Two got away. They are still those two, and you may meet them on the road.

## How hard

Each game sets this, beside [what the fighting page has](fighting.md#each-game-chooses-how-hard). First guesses:

| | Adventurous | Tactical |
| --- | --- | --- |
| A person needs this long to see what you do | 0.35 s | 0.2 s |
| How much is chance | More | Less |
| They work together | They go round | They go round, cover and fetch help |
| They lose heart | Soon | Late |

**What no setting changes:** they know only what they have noticed, they need time to see it, and they pay for what they do. Harder never means that they cheat.

## What Patch has decided

On 2026-12-29, all as it was suggested here:

1. **People may yield, and you can trust it.** It happens seldom, only people do it, and nobody who has yielded stabs you in the back. If that happened once, you would never spare anybody again. It also changes whom a blow touches: yours goes past somebody who has yielded unless you aim at them, as it does with townspeople today, and your companion lets them be.
2. **They call their plans aloud, and what they call is always true.** "Round the side!" tells his friends and warns you, so it is fair without looking kind. The words are each game's, and animals only have a howl.
3. **A companion really takes some of them off you.** Whoever goes for him isn't at you, and doesn't use up your enemies' turns. With a companion a fight then gets easier, and a game that doesn't want that sends more.
4. **Most raiders break when their leader and one more are down,** soldiers later, and a few never. Then many fights end with somebody running.
5. **Those who ran come back once at most,** with others if they find some, and never out of nowhere. You hear or see them come.
6. **They don't learn your habits within a fight,** at least for now. They already answer to what you do at the moment, and more would soon feel unfair.

## What it should cost

Less than today, because nobody is asked at every step any more. **The aim:** for a hundred in a fight, choosing and the group together take under 0.1 milliseconds a step, less than a hundredth of a picture's time. Far away it costs nothing until the next moment. That is [reckoned](minds-in-code.md#what-it-should-cost), and the first step of the trial measures it.

## A trial in steps

All in Crossroads. Each is a short branch and can be played by itself.

1. **The ring, unchanged.** The enemy there gets a list in which all blows are worth the same. The ring's 168 seeded fights have to come out as before, blow for blow. That shows that the ring's feel hasn't changed.
2. **The ring, with reasons.** A switch lets him go by what you do. The reasons stand over his head. Beside the soldier there are a rat, the mage and a big beast. Patch says whether it is better or only busier.
3. **Heart, in the ring.** He wavers, runs, or yields. A slider for each number. It is built (#13205). For Patch to judge: can you see that somebody wavers before he breaks?
4. **The yard,** with the four raiders, a cart, a well and a gate. V shows from above who has which part, place and turn. Then the wolves and the companion on the road.
5. **The yard without you,** watched from the hill, then far away, and some hundred of each counted against each other.

**What stays the same to the last digit** until a game switches: how many places there are and where, who gets one, who may strike when, the pause, the first shot that misses. That is [compared](minds-in-code.md#checks) before and after each step, on fights that are already recorded.

## Who owns what

| | |
| --- | --- |
| **The Engine** | Finding ways, moving many without bumping, what is in the line, dice that can be saved |
| **Worlds** | Striking out what can't be done, choosing, staying with it, when to look again, adding up courage, running and yielding, who does what in a group, the reasons, what a save needs |
| **Each game** | Its lists and what everything is worth, courage and what weighs on it, who leads, what they shout, who can yield and what follows, how hard it is |

**A save keeps** what somebody is doing, when he looks next, his dice, what he saw in this fight, his part in the group, and who ran or yielded. So loading changes nobody's mind.

**What each game would change** is still open. Each needs Patch's own yes, and can take the choice without courage, and both without the group.

- **Dagger:** the three who weigh things get the shared list and keep their numbers. After them its lead would take a human fighter with a sword, such as the city watch. Everybody else keeps the original's pattern, and rats may do so for good.
- **Wandering:** packs choose together and lose heart. Its lead would begin with the drift-runner of the snow, then the hounds and rats of the caves. What was built in the ruins never loses heart. If some of it withdraws, that is what it does, and not fear.
- **Chaos:** the soldier with the sabre and the mage get lists in place of their dice. For its groups the planner suggests that a rival's side gives the purpose, such as "hold the bridge until the wagon is across", and that the group decides how, and whether it breaks. Whoever yielded is a prisoner only once somebody has him in custody.

## What is left out

- **How an army decides.** An order says where and what for. The fight decides the rest.
- **Finding cover.** To begin with a game names the places that give it. Finding them on any ground can come later.
- **Lines and squares** of soldiers, fighting on horseback, and places round somebody in the air or under water.
- **Talking with somebody who has yielded,** ransom, trials and prisons.
- **What animals do when nobody fights.**
- **Hiring companions,** paying them, and whether they want to come.
- **Enemies who learn how you fight,** within a fight or over days.
