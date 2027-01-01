# Things you can use

Design guide for usable objects, doors, searching, and ownership in Worlds and Crossroads (#12476). [Starting direction](#design-direction) is at the end.

**The idea:** a door, a chest, a lever, a boat, a body on the floor and a shopkeeper are all things you can use. Each says what can be done with it now, and why not. One key does the first of those. A typed word, a townsperson and a creature go the same way. A thing can also belong to someone, and people act on that.

As with [actors](actors.md) and [places](places.md), nothing depends on what kind of thing it is, only on what it is made of.

## Why

- **Wandering has a rule for everything.** You face a shopkeeper within 3.5 metres and press R. You board a boat with E from 4 metres, and no words tell you so. A dungeon lets you in from 10 metres, whichever way you look, through the ring of commands. Doors and chests can be placed, but not opened.
- **Dagger has one key and one list, but every kind is built in.** Adding notice boards meant changes in 25 files. Levers are found in another way, so no words show for them.
- **A lesson learned in one place stays there.** Enemies in Dagger no longer see through a shut door. Its use key, the witnesses to a theft and spells that need a target were never told. Going by the code, you can sometimes open a chest behind a shut door, and be seen stealing through one. Nobody has tried it in play yet.
- **Stealing is written twice in Dagger, and differs.** If you are caught at the counter you get nothing. If you are caught at the shelf you keep it.
- **Nothing belongs to anyone.** Dagger knows whether a house is yours, and marks what you took elsewhere as stolen, but not whose it was. Wandering knows who lives in which house and who works in which shop, and nothing about their things.

## What a thing is made of

| Part | What it means | Examples |
| --- | --- | --- |
| **Can be pointed at** | Where it stands, where it is seen and reached, and from which side | Everything here |
| **Closes a way** | While it does, nothing gets past: no body, no look, no path | Door, gate, a seal grown across a doorway |
| **Opens** | Shut, opening, open, shutting; or open once and for good | Door, gate, chest, a shop's shutter |
| **Held shut** | By a lock, a bar on one side, magic or a mechanism; more than one can hold it | Strongbox, house door at night |
| **Holds things** | A container, as Worlds has it | Chest, shelf, body, sled, a ship's hold |
| **Can be taken** | It goes into your pack | Bag on the floor, hammer on a bench |
| **Can be broken** | How it gives way, little by little or by chance at each blow, and what is left: nothing, or a door hanging open | Door, barrel |
| **Leads somewhere** | It knows its other side, as places has it | House door, dungeon entrance, ship's ladder |
| **Sets something off** | It starts something elsewhere, when it is used, stepped on, walked into, hit or opened | Lever, bell, loose floor stone |
| **Hidden** | It looks like part of the wall until someone finds it | Secret door, hidden lever |
| **Belongs to someone** | See [below](#whose-it-is) | Nearly everything in a town |
| **The game's own** | Whatever else a game wants | Notice board, altar, bed |

- **A missing part is something it doesn't do.** A barrel holds things and can be broken. A chest also opens, and may be locked. Code asks for the part, never whether it is a chest.
- **An actor can be used too.** You talk to a shopkeeper, help up someone who is down, and search a body. Its use follows from how it is now, so nobody is talked to and searched at once.
- **What is hidden gives nothing away.** Until you have found it there are no words for it, no use, and no name when you play by typing. What it takes to find it is a matter for noticing.

## What can be done with it

Each use says five things: its words, such as "Open" or "Pick the lock"; why it can't be done now, if it can't; how long it takes; whether somebody would mind; and what happens.

- **It is the same list of actions as in [playing in words](playing-in-words.md).** The key, a controller button, the prompt, a screen, a typed line and a test all ask for one of them. That part is built in Crossroads.
- **Who asks counts too.** A key in your pack, a lockpick or a spell held ready adds a use, or changes the first one.
- **A tap of the key does the first use.** With only one use it happens as you press, so that a drifting boat doesn't slip away. With several it happens as you let go, because you might be about to hold. The thing puts its uses in order, and the game can change that order.
- **Holding it shows them all:** knock, pick the lock, break it open, look inside. Dagger's crouching stays as the short way to the quiet one.
- **You never do something that somebody would mind by a slip of the finger.** If the first use is one of those, such as taking a loaf from a shop's table, a tap shows the list as well, and you choose it there.
- **What somebody minds is the game's to say, for each use.** In Dagger anyone may look into the smith's chest, and taking from it is theft.
- **Something may come first.** A warning written on a door is read before it opens, and a quest can take over the use of a thing or a person. Then the ordinary use waits for another press.
- **Some uses need no aiming.** You get off a boat without looking at it, and your sled opens from the pack while it stands near.
- **A use that fails halfway leaves everything as it was.** If there is no safe spot on the deck, you are still on the bank and nobody is aboard.
- **A use can take time.** Picking a lock takes as long as it takes, the world goes on meanwhile, and being hit ends it. In a waiting world, time passes for just that long.

## Eight rules

1. **The words and the deed ask the same question.** A door that won't let you in doesn't say "Enter".
2. **You use what the words named.** If it has gone or changed since, nothing happens and you are told. You never get the next best thing instead.
3. **What you aim at wins.** Someone standing near doesn't come before the chest you look at. The game's own order decides only when two are about equally in your sight. A small tremble or half a step back doesn't lose it.
4. **A wall, a floor, a shut door and whatever else closes a way stop a hand, a blow, a spell, a look and a path, and they deaden sound.** Steps aren't heard through a door, but a knock is, and so is someone breaking it down. All of them ask in one place, so a fix for one is a fix for all.
5. **A refusal says why, costs nothing and changes nothing.** "Locked. They open at eight."
6. **Anyone can use a thing,** if the game says they are able. A bandit opens the door and a wolf can't. The thing knows who it was, so a door opened by a guard doesn't count as opened by you.
7. **What happened is told once:** who did what to which thing, how loud it was, and whether somebody would mind. Quests, creatures that listen, witnesses and whoever plays by typing all hear of it there.
8. **One broken thing never stops the game.** It is left out, with a warning.

## Doors

- **A door never shuts on anyone.** It stops, and goes on when they have moved. Bags and other loose things are pushed aside. A body too heavy for that keeps the door open, and the words say that something is in the way. Neither game checks this today. In Dagger a door goes through whoever stands there, and then puts them up to a metre aside.
- **A house can have one lock for all its doors.** Then what you tried at the front counts at the back, and so does who may come in.
- **Who may come in is asked each time,** from the hour, your standing and whose house it is. What was true on your last visit doesn't count.
- **A door can open from one side only,** and some open once and for good. Wandering's tower gates do both. Today such a gate is a shell of stone that you dig away from inside, and from outside it doesn't yield. With the use key you open it from inside. After that it never closes, and anyone can go through.
- **There are many ways past a lock:** a key, picking, force, a spell, waiting until morning, or knocking. Worlds knows which of them were tried, and whether trying again makes sense. The odds are each game's own.
- **People look after their own doors.** A shopkeeper opens in the morning and locks up at night, and someone who comes home shuts the door behind them. Their own lock doesn't stop them, but someone else's does.
- **A house that can't be entered yet still has a door.** Going in and coming out are uses, also when the people of the town simply step out of sight there, as they do in Wandering.
- **A shop can have a counter instead of a door.** Its hours belong to the shop, so its shutter and a door ask the same question.
- **A door into a house that is loaded separately looks and works like any other.** Only what happens behind it differs, and that belongs to [places](places.md).

## Searching and taking

- **Opening shows what is there and moves nothing.** Taking uses the containers Worlds already has. Whether the world waits meanwhile is one line in the game's list of what holds time.
- **What is inside is decided once,** the first time someone opens it, and is the same after a load. The game says whether it fills up again, and when.
- **What doesn't fit stays where it is.** In Wandering, if any part of a find doesn't fit, all of it is lost for good today, and dropping something destroys it. Both become things lying there.
- **An empty bag is gone, and an empty chest stays.** What rested on a thing you took falls down.
- **A thing can be found and moved wherever it is,** also in a place that isn't loaded, and in a bag or on a body there. A quest needs that to put something down for you or to take it back. It can also say where the thing may leave your pack, and it lets go of the thing when it is done.
- **A find can still come to you by itself.** Then the game uses it for you when you get near, by the same rules.

## Whose it is

A thing can belong to a person, a household, a shop, a town, you, or nobody. In the wilds, nobody is the usual answer.

- **What isn't said is taken from what is around it.** A cup is whoever's the table is, and the table is whoever's the house is. So a house needs one line and not a hundred, and only exceptions are kept in a save.
- **A shop's goods belong to the shop, not to its keeper.** When the keeper is arrested, the cousin at the counter can sell them.
- **That holds for what was there from the start.** What you put down stays yours, in a shop too, and what someone carried stays theirs or their family's, wherever they fall.
- **A thing stays its owner's when it is taken.** For anything of someone else's that you have, two things are kept: whose it is, and how you came by it. Lent, held for a quest or found is not stolen. Taken without leave is. So a woman called Mara can know her ring when she sees it, and a guard can take it back to her.
- **When nobody is left to give it back to,** the claim passes to the household, and from there to the town. A passer-by you robbed and never see again leaves you with something that is still not yours.
- **Coins have no owner once they are in your purse,** because nobody can tell one from another. Other things of one kind are kept apart by whose they are. The pack shows them on one line, says how many aren't yours, and uses your own first.
- **It changes hands** by a gift, a sale, a loan, an inheritance, or a court. A fence who buys it ends the first owner's claim. Time alone never does.
- **You ask the owner, not the thing.** May I come in, sit here, sleep here, take this? The game gives the answer: a well is free to all, a bed is yours once you have paid, and a cupboard is never yours.
- **You are told before you touch it.** The words say "Open" on your own chest and "Open (Mara's)" on hers, and inside it "Take (Mara's)". Where something is free to all, the words leave the owner out. Dagger tells you only once it is open.
- **Worlds only says what was done:** who took what, whose it was, and who noticed. Whether anyone noticed is asked of the one system for noticing. The law, the price and the grudge stay in the game.
- **People ask the same questions for themselves.** Which bed is mine? Where are my tools? May I sit here? That is what a town that lives its own life needs, whether or not the player can steal.

## How it plays out

- **You come to a shop at night.** It says "Locked. They open at eight." Holding the key offers to knock, to pick the lock or to break it. Breaking it is loud, and the street hears.
- **You run into a house with a bandit and a wolf behind you, and shut the door.** The wolf can't open it. The bandit can, unless you bar it. Then he has to break it down.
- **A guard stands beside the smith's chest.** You look at the chest, so the words are about the chest: "Open (the smith's)". You can do it. Whether the guard notices is his affair.
- **You find a cache in Wandering and your pack is nearly full.** You take what fits. The rest is still there next week.
- **You help yourself to bread at the inn where you are staying.** Nobody minds, because the innkeeper said yes when you took the room.
- **A shopkeeper dies in Dagger.** The shop's goods are still the shop's. His ring goes to his household, and they know that you have it.

## What each game would change

- **Dagger's use key is the starting point,** with its picking, its words and its doors. Each kind it has built in becomes a thing made of parts, a few at a time. Levers join the same list. A guard beside the chest no longer comes before the chest you look at. Stealing is written once, and the mark for stolen goods becomes an owner. The shops, the court and the guild that buys magic things all ask the same question, where that guild asks nothing today. A picked pocket's few coins become plain coins, which the court no longer takes.
- **Wandering gets the use key it has planned** (#11308): E uses and F climbs, so digging moves off F. Shopkeepers, boats, dungeon entrances, tower gates, doors and caches all answer to it. The sled and the stores it plans are things that hold things. Who lives and works where already says whose most things are.
- **Wandering's doors need a leaf.** The block marked as a door is solid stone and vanishes when it is opened. A real door hangs in the doorway piece it already has, and closes the way as the seals grown by its menders do.
- **Things lying about in Wandering need care,** because its land is 551 kilometres across. They are remembered by squares of land, with a limit on how many. They keep their place when the scene's origin moves, and fall only once there is ground under them. One kind of bundle can stand for all of them at first.
- **The games keep** which things there are, every word, the reach, the odds, the noise, opening hours, who has hands, what is free to all, and what follows when somebody minds. A town in Wandering can stay a place where nearly everything is free.

## Fixes that must not be lost

Good regression cases to keep covered with tests as games switch over.

| What was fixed | Where |
| --- | --- |
| A door or board set in a wall is seen from its open side, and not hidden by its own wall | Dagger #9694 |
| A thing on the floor is looked for just above the floor, a body at its middle, a person above their feet | Dagger #10105, #9909, #10282 |
| A body is searched where it lies, not where it was struck | Dagger #11350 |
| Nobody is talked to through someone nearer, but you can aim between a bat's wings | Dagger #11203, #11349 |
| Someone dead is searched and not talked to | Dagger #10119 |
| A thing with a bad position warns once and doesn't end the game | Dagger #11612 |
| The words for a shut guild don't say "Enter" | Dagger #10119 |
| Hours and standing are asked at each use | Dagger #9797 |
| The thing decides what use does, with no modes to switch, and plain use never tries a lock | Dagger #11413 |
| A door doesn't stand in the way of reaching itself | Dagger #10408 |
| A turned door blocks its own doorway, and not the wall beside it | Dagger #9917 |
| A shut door stops sight, footsteps and paths, however far open it stood when the ground was measured | Dagger #11460 |
| Someone caught by something that turns solid is stood clear, and the game goes on | Dagger f6b0b2f7c |
| A body you are searching stays open when you turn a little; taking asks only whether you are near | Dagger #11350 |
| A lock with a very large number for a name can be picked | Dagger #11413 |
| Things are put down only once their floor is there | Dagger #10105 |
| Opening something for the first time works for everything that can be inside | Dagger #10845 |
| A chest opens again after a load, even when another has the same name | Dagger #10119 |
| However the last thing leaves a bag, the empty bag goes | Dagger 134abbdb3 |
| What rested on a thing you took falls | Dagger #10944 |
| Something a quest needs can't leave your pack in any way | Dagger #10830 |
| Who saw you is settled before a door takes you away from them | Dagger #11048 |
| Every way to an action goes through the same check | Wandering #9811, #11289 |
| Whether you are near enough is asked at each use, not remembered | Wandering #9473 |
| Nothing reaches through rock | Wandering #10985 |
| What you chose on one visit can't act on the next one, or at another counter | Wandering #11405 |
| A house doesn't hide its own shopkeeper, and other houses do | Wandering #11405 |
| A seal across a doorway stops bodies, looks and paths, and none is left half grown when its maker dies | Wandering #10961, #11097 |
| Someone standing in a doorway stays there when the hour changes what they are doing | Wandering #11640 |
| Boarding a boat that has no safe spot leaves you on the bank | Wandering #9879 |
| A tower gate opens from inside only, by whatever means someone tries | Wandering #11260, #11289 |
| A refusal shows where you are looking, and leaves the amount you chose as it was | Wandering #11784 |
| While the game is paused, an action that can't happen says so | Wandering #11784 |
| What comes to you by itself is told too, also when it doesn't fit | Wandering #11783 |
| Every prompt can be answered with keys, mouse and controller | Wandering #11785 |

### Left for the switch to fix

These looked wrong in Dagger and were left for the shared implementation; worth checking and covering with tests as Dagger switches over.

- **A shut door stops everyone.** You can't open a chest, search a body, or aim a blow or a spell at someone behind it, and nobody sees you steal through it. Patch left this to Worlds on 2026-12-24.
- **A door that only a lever moves** doesn't say "Open".

## What Crossroads has to show

A street with a shop, a house, an inn and a gate that opens from inside only. In them are a chest, a barrel, a lever, a bed, a well and a bag on the floor.

- **One key, every thing.** Each of them is used by key, by controller, by a typed word and by a townsperson, and the same happens.
- **Words and deed agree,** for every thing in every state: open, shut, locked, barred, empty, too far, someone else's. A door that only a lever can move says so. In Dagger it still says "Open" and then refuses.
- **A hidden door stays hidden** from the key, the words and a typed line until it is found.
- **It changes under your hand.** Between the words and the key the door is locked, the chest is emptied, or the body is cleared away. Nothing wrong happens, and you are told.
- **Nothing goes through a shut door:** no hand, no look, no witness, no path. Open it and they all do.
- **A crowd at a door.** It shuts on nobody, and nobody ends up inside it. A bag is pushed aside, and a heavy body holds it open.
- **What became of it.** The well tells what has happened to the ring and to the key, if you ask it. What was sold or left lying is put into a box at the inn in the morning, and is taken away the morning after. You can sleep in the inn's bed until then.
- **A day in the street.** The shop opens and shuts, people go home and lock up, and somebody new stands at the counter with the same goods.
- **Taken and given back.** You take a ring, the owner knows it, it is sold, it is found again, and the game is saved and loaded at each step. Something lent, something you put down and something of a stranger who is gone are tried as well.
- **A game adds a thing of its own** in one place, without a change to Worlds.

## What it should cost

What you are pointing at is worked out at every step, so only things nearby are asked, and it uses no new memory. Dagger once looked at every door of a city at each step. Ending that, together with two smaller savings, took about 9 ms off.

Measured in a town of 500 doors and 500 chests with 100 people, on a Ryzen AI Max+ 395 with nothing else running, on the real Engine. The figures are for a whole step of the things: pointing, doors, uses and what is in them, without the people's own thinking and walking.

| In every step | Middle | One in a hundred takes more than | New memory |
|---|---|---|---|
| Nobody does anything | 0.003 ms | 0.003 ms | none |
| Everybody asks what they could do from where they stand | 0.12 ms | 0.13 ms | none |
| Everybody opens or shuts their door once a second | 0.06 ms | 0.3 ms | 226 KB |

With 20 things and one person, the first line is 0.001 to 0.002 ms, so a town fifty times as big hardly costs more. Only a door that begins to open or is shut again costs by the size of the town: the list of all shut doors is then made anew, about 135 KB with 500 of them. For a town in which now and then somebody uses a door that is nothing. `TownCostTests` measures it again.

## Carrying and throwing loose things

`Carrying`, `Carryable` and `CarryActions` in `RustyWorlds.Handling` let a player or actor lift an ordinary loose object (or any carryable subject with a stable `string` identity) without putting it in the pack, carry it through a doorway, set it down on another surface, release it or throw it.

- **One phase and one owner at a time.** Each tracked subject is in exactly one `CarryPhase`: `Settled`, `Held`, `Airborne` or `Settling`. Engine `IDynamicsService` owns cuboid motion, contacts and CCD; `ISpatialService.SweepContacts` / `OverlapContacts` against walls and `Barriers.Doors` keep held, placed and thrown objects out of walls and shut doors. While `Carrying` owns a `Carryable` thing, `Things`' kinematic `Falling` defers to it.
- **Independent hands and strength.** `CarrySpec` gives each subject its half-extents, mass, uprightness and required `Hands` (`Right`, `Left`, `Both` for big things, or `None` for any single free hand). `ICarryRules.WhyCannotLift`, `HandsAvailable`, `WhyCannotAct`, `ThrowImpulse`, `MaxThrowSpeed` and `ThrowLift` keep mass limits, hand conflicts and allowed actions in the game.
- **Lifting isn't taking.** `Carryable` offers `"lift"` through `Uses`, `UseKey` and the radial. Whether lifting is minded stays with `IOwnerRules.May`; `LiftedFrom` and `ICarryRules.OnCarried` let a game decide where moving something aside turns into carrying it off. Contents, ownership and followed `Histories` stay with the single identity across lifts, bad landings, unloading and `CarryAcross`.
- **Harm and impacts.** Significant contacts fire `ICarryRules.OnImpact` once per distinct contact (deduplicated across steps and saves). Impacts on actors pass through `ICarryRules.BlowOf` into `Harm.Hurt`, so protected actors remain protected and `Blow.By` names the thrower.
- **Recoverable edge cases and unloaded floors.** Blocked hands cannot reach through walls or shut doors; a full or blocked landing refuses `PutDown` without losing the object; lost reach, blocked sight or an interrupted carrier releases once into `Settling`; an unloaded floor (`Ground != Ready`) freezes the object where it is rather than dropping it into open air. `RebaseOrigin` and plain-value `CarryState` (`Read`/`Restore`) preserve pose, velocity, carrier, hands and impact deduplication.

### Try it in Crossroads

Start `street`:

```bash
cd crossroads && WorldsSource="$(git rev-parse --show-toplevel)" rusty dev --live-debug
```

Step up to the stacked crates outside the inn doorway: `E` lifts a crate (hold `E` to see `Lift` and `Look inside` on the radial), `E` while holding sets it down where you look, Right-Click (`K` / `Button6`) throws it, `Q` offers `Let go`, and the iron-bound crate beside them is too heavy to lift.

Named checks:
- `dotnet test tests/RustyWorlds.Tests --filter "FullyQualifiedName~CarryingTests"`
- `WorldsSource="$PWD" dotnet test tests/Crossroads.Tests --filter "FullyQualifiedName~CarryingInTheStreetTests"`

## Stealing and witnesses

`TakingWitnesses`, `DiscoveryPolicy`, `TakingTuning`, `IOwnerRules.Say(Verb, string, string, bool)` (`Ownership.StealWords`) and `IUseRules.StopMinded` in `RustyWorlds.Handling` complete the shared taking-and-witnessing contract on top of `Ownership`, `Uses`, `Contents`, `Barriers`, `Knowledge` and `Uniforms`.

- **One path for every source.** Container stacks, unattended loose goods, a living person's pocket (`Ownership.About` resolves living-person owners while leaving dead corpses unchanged), and carrying an owned object past its owner's boundary (`TakingWitnesses.CheckCarriedOff`) all go through the same ownership, mark and witness rules. Partial stack transfers move what fits and leave the rest untouched; a full pack refuses upfront with zero witness or theft records.
- **Explicit forbidden naming and unified radial.** Games that want forbidden taking named as stealing opt in via `IOwnerRules.Say(Verb, string, string, bool)` (with `Ownership.StealWords`) or `IUseRules.Arrange`. `Search.TakeOptions` and `Radial.OfUses` then title the radial branch `"Steal"` (`"Steal <item>"`, `"Steal all"`) while preserving hold-to-confirm on every minded slice and leaving ordinary `"Take"` unchanged where games do not opt in.
- **One witness store (`Knowledge` via `Uniforms.WitnessedDeed`).** `TakingWitnesses.FindWitnesses` checks sight range, forward facing cone (`FieldOfViewCos = 0.25`, ~75° half-angle), walls and shut doors (`Barriers.Stops`), and audible `Use.Carries` (`Barriers.Heard`). Games whose actors carry solid walking boxes pass `colliderOf` (`EndpointCollider`) to `TakingWitnesses` and `Uses.ColliderOf` so only the relevant endpoint collider is excluded during `Reaching.Look` / `Reaching.Hand` while real walls behind them remain solid. Observers of a beginning (`UsedHow.Began` -> `"reached for"`), an interrupted attempt (`UsedHow.BrokeOff` -> `"fumbled at"`), a prevented attempt (`UsedHow.Failed` -> `"tried to steal"`), a completed theft (`UsedHow.Done` -> `"stole"`), a carry-off (`"carried off"`) and a genuine return (`"returned"`, only when put back into or handed back to the rightful owner) stay distinct. An `onWitnessed` callback lets witnesses react immediately on `UsedHow.Began` (such as calling `"Hands off!"`) while the player still has time to let go. Missing items alone never name a thief; an absent owner learns only when told through `TakingWitnesses.TellOn` (`Knowledge.Hears`).
- **Live screen-to-world bridge (`UseBridge` & `LotRef`).** Games that project inventory or container rows into a screen bind each row to a stable `LotRef` (`Search.ChosenRef` / `Search.RefOf` or `LotRef.Of`) and submit ordinary actions through `UseBridge.Submit`, getting `UseStatus.Refused`, `Finished`, or `Pending` and tracking the single final `Used` + `Handover` under the game's normal `PlayTime` policy (including closing the screen mid-action, cancellation, stock capping, and `UseBridgeState` save/reload).
- **Two discovery policies and opt-out.** `IUseRules.StopMinded` with `TakingWitnesses.StopIfNoticed` supports both `DiscoveryPolicy.Witnessed` (transfer completes with owner marks and witnesses record `"stole"`) and `DiscoveryPolicy.Prevented` (spotted attempt is stopped before transfer and witnesses record `"tried to steal"`). A game that wants ownership without theft refuses minded `take` in `IUseRules.Unable`.

### Try stealing and witnesses in Crossroads

Start `street` (`cd crossroads && WorldsSource="$(git rev-parse --show-toplevel)" rusty dev --live-debug`) and look to the south-east cobbles:

- **Market stall and unattended bread basket:** hold `E` on the basket (`E: Steal the bread basket (the shop's)`) or on the stall (`Steal` -> `Bread` -> `1` / `Half (7)` / `All (14)` / `Number…`). Reaching into the stall takes half a second; the watchman standing beside it calls `"Hands off!"` at once, letting you back off before anything moves, or finish the reach.
- **Developer menu (`Stealing` page):** toggle between `Witnessed` and `Prevented`, inspect stall/pack counts and every witness's `Knowledge`, or click `Watchman tells the keeper` to pass what the watchman saw on to the absent shopkeeper.
- **Carrying off and giving back:** lift an inn crate (`E`) — moving it near the inn doorway is nobody's loss, while carrying it across the street in sight of the watchman draws `"Put that back!"`. Putting stolen bread back into the stall or giving it back to the keeper (`E` on keeper -> `Give back what is theirs`) clears the stolen mark and records `"returned"`.

Named checks:
- `dotnet test tests/RustyWorlds.Tests --filter "FullyQualifiedName~TakingTests"`
- `WorldsSource="$PWD" dotnet test tests/Crossroads.Tests --filter "FullyQualifiedName~StealingInTheStreetTests"`

## Left out

- **How well somebody notices.** That gets a page of its own.
- **What a lever sets off,** one step after another. It stands on this, but the chain is a design of its own.
- **Prices, buying and selling.** Trade uses whose it is and changes it.
- **Building, and fixing something to the ground,** such as a guideline. A thing you build can be made of these parts.
- **Riding, and boats under way.** Getting on is a use. What comes after isn't.
- **A whole place changed by a quest,** such as a burnt village in place of a whole one, with what lay there. That belongs to places and quests.

## Design direction

Starting defaults (each game can tune or override them):

1. **Pressing the key does the plain thing, and holding it shows the rest,** in both games. Dagger's crouching stays as a short way to the quiet one.
2. **The words say whose a thing is before you touch it,** in both games. That makes stealing by mistake nearly impossible, and it tells you more than your character might know.
3. **If you are caught taking something in Dagger, you have it and they saw you,** at the counter as at the shelf. Today the counter gives you nothing.
4. **A stolen thing stays its owner's until it is given back or a fence buys it.** It isn't forgotten with time.
5. **People use doors and shops from the start.** Beds and tools come with their daily routines.
