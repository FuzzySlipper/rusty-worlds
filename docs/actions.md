# Actions

This is a proposal. Nothing on this page is built until Patch agrees to it, except where it says that Crossroads has it already. What he has to decide is at [the end](#questions-for-patch).

**The idea:** everything the player can do has a name, and there is one list of those names. A key, a mouse button, a controller button, a place on the hotbar, a line of the command ring, a button on a screen and a typed word all ask for something on that list. Whoever asks, the same is checked and the same happens.

Then every key can be changed, and whatever can be done with a key can be done with a controller and in words as well.

The list itself exists. It was built for [playing in words](playing-in-words.md), and Crossroads' keys already ask by it. The one key for [things you can use](things.md) stands on it too. This page is about what lies between a finger and that list, and about two things that stand on it: the hotbar, and using what is in your pack.

## Why

- **Each game has the half that the other lacks.** In Dagger you can change your keys, and a press is never lost. In Wandering a slanted push of the stick feels right, a key pressed a moment too early still counts, and there is a hotbar.
- **Neither game can be played with a controller alone.** In Dagger no button runs, jumps or crouches, so you can't pick a lock or swim up. In Wandering no button strikes or draws a weapon, so you can't fight. Going by the code, you can't answer anyone in a conversation there either.
- **In Wandering keys get in each other's way.** They are read in several places. X is meant to open the command ring and also to put the weapon away, and going by the code only the first ever happens. The page that lists the keys is written by hand, wrong in one line, and lacks several.
- **In Dagger you can choose keys that then don't work.** The page takes a mouse button for everything. Going by the code, one that you walk with never stops walking, and run, crouch and jump do nothing on one.
- **In Dagger one new action costs players their settings.** Saved keys that don't fit the list any more are thrown away, all of them, together with the levels for sound and picture that are kept beside them. That happened when the one use key came (#11413).
- **What you put on Wandering's hotbar is forgotten,** unless it is a thing. Techniques, formulas and actions are gone after a load.

## What an action says about itself

| It says | Examples |
| --- | --- |
| **Its name,** and its words for the player | strike: "Strike" |
| **To whom or what** it is done, and how much of it | invite the keeper, drop 2 coins, rest 6 hours |
| **Why it can't be done now,** if it can't | "You aren't hurt." |
| **How long it takes,** or that it takes no time | A swing, a step, opening the pack |
| **How it is asked for** | See below |

There are three ways to ask:

| Way | What it means | Examples |
| --- | --- | --- |
| **Once** | One press, one deed, however long you hold the key | Strike, jump, open, eat |
| **While you hold it** | It goes on until you let go. You can also have one press begin it and the next end it | Run, crouch, guard, aim |
| **Which way and how far** | A direction, and for a stick also how far you push it | Walking, looking |

- **The player chooses between holding and switching,** for each action of the second kind. Today crouching is a switch in Dagger, as Patch chose, and is held in Wandering. Each game says what it begins with. For some hands holding a key for long is hard, or impossible.
- **Whatever only one device can do gets a name too.** A stick pushed halfway walks slowly, and Dagger's enemies notice that less. No key does the same today. So walking slowly becomes an action like running.
- **The use key keeps its two ways:** a tap for the plain thing and holding it for the list, as [things](things.md#what-can-be-done-with-it) says. No other key needs that but the one for the command ring.

## From a press to a deed

The Engine hears the key. The player's own choice of keys says which action that is. The press is kept until the world can take it. Then the list checks it, and does it or says why not.

**No press is lost, and none counts twice.** A press can be shorter than a step of the world, and on a slow machine several steps can follow one press. It waits for the next step, and only that one gets it.

**Two presses at the same moment are asked for one after the other,** in the order in which they came. If the second has to wait for the first, it is a press that came too early.

**A press that comes a moment too early still counts.** You press strike just before the last swing is over, or climb just before you reach the wall. The press is kept for a short while and done as soon as it can be. Only the last one is kept, and only when the reason is that you can't act yet. If it still can't be done when its time is up, you are told why. Wandering keeps a climb for half a second already. Dagger keeps a blow of yours while an enemy's is landing.

**Whoever has the keys has all of them.** When a screen opens, when you type a line, when a script plays, when the window loses the keyboard or when you change your keys, then everything you held is let go and every press that was kept is forgotten. A key that you still hold when the game gets the keys back does nothing until you press it again. So nobody runs on behind a menu, and the key that closed a screen doesn't strike as well.

**A click on a screen is not a blow.** Each press belongs to the screen or to the world, and never to both.

**When nothing happens, there is a reason,** and it is the same one that a typed line gets. The game decides which of them it shows and where. The last one can always be looked up. Dagger notes every such reason today, but only a developer sees them.

## In a world that waits

[Time](time.md#does-the-world-move) decides in one place whether the world moves. A key never does.

- **An action that takes time lets that time pass,** and the world waits again when it is over. That is the same for a key, a button, the hotbar and a word.
- **What you hold takes time while you hold it,** if the action says so. Walking does. So does Dagger's guard, which tires you while it is up.
- **Looking, choosing on the hotbar and opening a screen take no time.** They work while the world stands still. Whether a screen holds the world is that screen's line in time's list, and nothing that a key knows about.
- **The keys for time are actions like any other:** run or wait, pause, one step, half a second, until you can act again, until something happens. So they can be changed, put on a controller and typed. Crossroads has them.
- **A press that came too early is kept for so much play time,** not for so much of yours. While the world stands still it doesn't run out.
- **What you do on a screen that holds the world is done at once, and its time is owed.** You drink a potion with the pack open. The potion is gone and you feel better, and when you close the pack, the time it takes to drink passes before you can do anything else. Three take three times as long. In Dagger that costs a single step today, whatever you did, and in Wandering nothing. This is a [question](#questions-for-patch).

## Changing keys and buttons

- **Every action can have keys or mouse buttons, and controller buttons.** The game says which it begins with. The player can change all of them but one: Escape and the controller's menu button always open the menu, so nobody can lock themselves out.
- **When a key is taken, you are told by what,** and can swap the two. Nothing changes hands in silence.
- **The same key can mean different things where you are doing different things:** on foot, in a boat, while building. Each has a set of its own, and only one of them holds at a time. What is in every set, such as jump or the menu, clashes in all of them. Without that a controller has too few buttons.
- **A new version keeps your choices.** An action that is new gets the key it begins with if that is still free. If it isn't, the action has none, and the page for the keys says so. If one line of your choices can't be read, only that line goes back to its beginning.
- **Your choices for keys, sound and picture are kept apart,** so that damage to one of them costs you only that one.
- **Words on the screen always name your key,** for the device you touched last. That goes for prompts, for the help and for the list of keys. None of them is written by hand.
- **The same page sets how fast the mouse and the stick turn the view,** each for itself, and which way is up for each.

## Playing with a controller

- **The centre in which a stick does nothing is round,** as in Wandering. Dagger judges each direction alone, so a slanted push feels uneven.
- **A small push turns the view slowly, and more than in proportion.** Both games follow the stick in a straight line today, which makes small corrections hard. The Engine has such a curve.
- **The game can help you aim a little.** The view slows down as it crosses somebody hostile, and follows them gently. The Engine has that too, and neither game uses it. This is a [question](#questions-for-patch).
- **Sixteen buttons aren't enough for everything,** and needn't be. What has no button is reached through the command ring, through the list that the use key shows, or on a screen.
- **A test goes through the whole list,** in each game. Each action has a key, a button and a word. In place of a button it can have a line in the ring or on a screen that a controller can reach. What lacks one of the three stands on a short written list with the reason, such as the volume, which nobody needs to type. In Crossroads that test exists for keys and words. This adds the controller.

## The hotbar

**A place on it holds one request, just as you would type it:** "eat ration", "place torch", "cast light", "rest 6". So whatever the list has can lie there, a save keeps all of it, and choosing a place asks for exactly what the key or the word would.

- **It can also hold a place in your pack.** Then the request is "use what lies in place 3". That is Wandering's hotbar as it is: nine places that belong to the pack. In a pack without places, such as Dagger's, the request names the thing. So Dagger can show a hotbar later without changing its pack.
- **It uses one,** unless you say how many. A typed "eat bread" means all of it.
- **A place that can't be used now is dim and says why,** as in the command ring. If you have run out of something, the place stays and says so, and it works again when you find more.
- **You choose with a number, the wheel, or two buttons of a controller.** A touchpad's many small scrolls count as a mouse wheel's few large ones. Whether the number does it at once is a [question](#questions-for-patch).
- **The command ring is another view of the same requests.** How you fill the hotbar and how the ring works belong to [screens](screens.md).

## Using what is in your pack

A thing in your pack is a [thing you can use](things.md), like a door. It says what can be done with it, "Eat", "Read", "Light", "Put down", and why not now. In Crossroads that is on trial: you take, put down and eat by key and in words.

- **It is used up only if it did something.** At full health the bandage stays, and you read "You aren't hurt." In Wandering that holds for bandages, but not yet for food.
- **You use the one you chose.** If the pack has changed in the meantime and it isn't there any more, nothing happens and you are told.
- **What it does stays in the game,** and so does whether it can be a waste. In Dagger a drug is gone once you take it, whatever comes of it.
- **Whoever needs to know is told after it is done,** such as a quest that waits for you to use a thing, also when that used up the last one.

## How it plays out

- **You fight with a controller in Wandering.** The right trigger strikes. You tap a button for a bandage. The swing isn't over yet, so the bandage goes on a moment later. A second tap changes nothing: "You aren't hurt."
- **You hold W and open the pack.** You stop. You close the pack with W still down and stand there until you press it again.
- **You play with the world waiting.** You press strike, the swing takes its time, and the wolf comes on for just as long. You choose another place on the hotbar and nothing moves.
- **A new version brings kicking.** Your own keys are as you left them, and kicking has the key it begins with. Somebody who had put jumping on that key reads that kicking has none yet.
- **A small model plays the same fight by typing,** and gets the same reasons for what it can't do.

## Who owns what

- **The Engine:** hearing keys, buttons and sticks, the round centre and the curve of a stick, the help with aiming, and changing which key means what while the game runs. All of this exists.
- **Worlds:** the list, the player's choices and their rules, keeping a press for the right moment, the hotbar, and using things from the pack.
- **Each game:** which actions there are, their words, which keys and buttons they begin with, how long a press is kept, how long each action takes, which reasons are shown, and how all of it looks.

## What each game would change

- **Dagger's list of 29 actions is the starting point,** with its rules for changing keys. Running, jumping and crouching get buttons; seven of the sixteen are free. Its enemies' blows and yours keep their order. The reasons it notes for developers can be shown to the player as well. An action asked for on a screen takes the time that it takes.
- **Wandering's keys come together in one list,** where they are read in several places today. That is best done together with its use key (#11308), which moves three keys anyway. You can change them all, the speed of the mouse too. Its controller gets buttons for striking, drawing and aiming, and X no longer means two things. Its stick and its hotbar are the starting point for both games.
- **Dagger doesn't get a hotbar now.** It keeps its command ring, whose lines become requests from the list, and can show a hotbar whenever Patch wants one.

## Fixes that must not be lost

Each becomes a test in Worlds before any game switches. Those about using, reaching and refusing are in [things](things.md#fixes-that-must-not-be-lost) already and aren't repeated.

| What was fixed | Where |
| --- | --- |
| A press between two steps waits for the next one and counts once, however many steps follow | Dagger #10039 |
| When the game loses the keys, what was held and what was waiting are both forgotten, the press to crouch too | Dagger #10870 |
| Whatever opens over the game, also a loading screen or your death, nobody walks on afterwards | Dagger #10224 |
| A blow you are drawing back for when the game loses the keys is dropped, and not let go | Dagger #10592 |
| Changing a key while you hold it doesn't leave you walking | Dagger cc9377577 |
| The press that starts the game, or closes a screen, does nothing in the game | Dagger c265dec70 |
| One press strikes once, and doesn't go on striking | Wandering c2b64618 |
| A very fast turn of the mouse turns you as far as one step may, and doesn't stop the game | Dagger #8765 |
| You look round with the mouse and the stick while the world stands still | Dagger #10039 |
| What you did on a screen wakes a waiting world when you come back | Dagger #10039 |
| A guard you hold keeps a waiting world going, so that it can be raised, tire you and come down | Dagger #10081 |
| Your blow waits for one that is already landing on you and comes after it, in order. If you fall, it doesn't come at all | Dagger #9614 |
| A guard asked for during your own swing comes up after it, also when it was only a tap | Dagger #11411 |
| Opening something in the same moment drops the blow, whichever came first, and says so | Dagger #10931 |
| Whatever a press doesn't do has its reason, also while a screen has the keys | Dagger #10931 |
| Crouching is a switch. Whoever has no room to stand up stays down until the next press | Dagger #10870 |
| A key that is taken is named, and changes hands only when you say so | Dagger #10115 |
| The menu keeps its key and its button, and the same button ends the choosing of a new one | Dagger #10115 |
| A new set of keys is checked as a whole, and if it can't be used the old one stays | Dagger cc9377577 |
| Putting the keys back leaves sound and picture as they are | Dagger #10115 |
| Loading by key asks first, just as the button does | Dagger #10115 |
| Each controller button means one thing in play. Talking to somebody doesn't make you crouch | Dagger #10282 |
| A trigger pulled slowly counts once | Dagger d3f5b7592 |
| The words on the screen change with the device, also when only the mouse or a stick has moved | Dagger #10117 |
| The press that opens or closes the ring isn't half heard by the game, which would cost you the next press | Dagger #10714 |
| Sticks have a round centre, and move slowly just outside it. A stick turns you equally fast at any frame rate | Wandering cb277f8f, Dagger d3f5b7592 |
| Letting go of a key doesn't end what a controller still holds, nor the other way round | Wandering cb277f8f |
| Climb pressed just before you reach the wall takes hold | Wandering #9143 |
| Many small scrolls make one step on the hotbar | Wandering #8605 |
| Taking over another camera leaves no press behind | Wandering #11667 |
| A key that could do several things does only the first that fits: a button beside you, a boat, the wall | Wandering #9879 |
| While you aim, the buttons shoot, and neither dig nor place | Wandering c2557369 |
| Pausing the game and pausing a journey are two actions with two names | Wandering #9916 |
| What you ask for while the ground is still loading is done once you stand there, or dropped if you have moved on | Wandering #11390 |
| A request that makes no sense is refused once, and doesn't stop the game | Wandering #8904 |
| Settings can be changed in the title, in the pause and on the map | Wandering #9916 |
| Building keys and menus build only while you are building | Wandering #9811 |
| A thing never hides behind an action on the hotbar. It goes to a free place, or replaces the action | Wandering #11784, #11804 |
| After starting again the hotbar shows at once what is on it now | Wandering #11785 |
| What you use comes from the place you chose. Whatever else is spent leaves the hotbar last | Wandering #8605, #12503 |
| A bandage at full health, and a torch that finds no place to stand, are kept | Wandering #8603 |
| Whether a light can be placed follows the torches you carry, whichever way they came or went | Wandering #11785 |
| Undo takes back what you built last, and isn't offered when there is nothing | Wandering #11783 |
| Taking a drug from the pack works, and doesn't stop the game | Dagger #10809 |

### Left for the switch to fix

These are wrong today. They were read in the code, and nobody has tried them. A game's switch isn't finished until each has a test there that passes.

- **Dagger, settings:** all of them are thrown away when the list of actions changes. A mouse button doesn't work for walking, running, crouching and jumping. Putting the keys back also turns off the waiting world, without saying so. Swapping a button can leave the other action with none, and that isn't said either.
- **Dagger, play:** a stick's two directions are judged apart. Drawing and putting away within one step count as one press. On the travel map the letters are fixed, whatever keys you chose.
- **Wandering, keys:** X has two meanings. A jump pressed and let go within one step is lost. Two presses for building within one step cancel each other. Of the two Shift and Ctrl keys, letting go of one lets go of both. The first right click with the gun put away places something as well as aiming.
- **Wandering, controller:** its list says the right trigger attacks, and it digs. The stick turns the view only while the world moves. The words on the screen follow the device you last used in a menu, and not the one you play with.
- **Wandering, hotbar:** its actions are forgotten on a load. Something you pick up can land behind one of them, out of sight. Food is eaten although you are full.

## What Crossroads has to show

- **Nothing is missing.** The test that goes through every key and every word goes through every controller button too.
- **The same by key, by button, by hotbar and in words** ends the same, in a world that runs and in one that waits.
- **No press is lost or doubled,** at ten frames a second, at three hundred, and at an uneven pace.
- **Nothing sticks.** The window loses the keyboard, a screen opens, a key is changed and a script begins, each while keys and sticks are held. Afterwards nobody walks and nothing is asked for.
- **Too early, and much too early.** A press just before the end of a swing is done, and one long before it isn't.
- **Changing keys:** a free one, a taken one with a swap, the one for the menu, and one that means different things on foot and in a boat.
- **Old choices** load in a version with one more action and one fewer.
- **A hotbar with a thing, a place in the pack, an action and an empty place** is the same after a load, and says why when the thing runs out.
- **A fight with nothing but a controller,** from the first scene's start to the end of the raid.

## What it should cost

A step in which nothing is pressed does no work beyond asking what is held, and uses no new memory. The reasons for a hotbar or a ring are worked out only while somebody can see them. Nothing here has been measured.

## Left out

- **Moving round a screen,** and every control on it. That belongs to [screens](screens.md).
- **How fast somebody walks, and how wide the view is.** Those come with the player's body.
- **What a blow, a spell or a building piece does.**
- **What is done to a spot without a name,** such as digging or placing a wall. By key and button it is an action like any other, done to where you look. The words for it are still open, and Wandering's switch has to settle them.
- **What townspeople and animals do.** They press no keys. What they do goes through the same checks, as [things](things.md#eight-rules) and [actors](actors.md) say.

## Questions for Patch

1. **Should a press that comes a moment too early still count?** It makes a fight feel less stubborn. It also means that a key pressed too often can bring one more swing than you wanted. Suggested: yes in both games, for half a second to begin with, and only the last press.
2. **Does a number on the hotbar act at once, or only choose?** In Wandering it chooses, and another key uses it. Suggested: at once for what is used up or done, such as a bandage or resting. A thing you hold, such as a torch or a pickaxe, goes into your hand. With the wheel or a controller you still choose first.
3. **Should what you use from the pack in the middle of a fight take time?** Suggested: yes, the time passes when you close the pack. Otherwise the pack is the best place to be in a fight. Each game sets how long, and it can be nothing.
4. **Should the game help with aiming on a controller?** Suggested: yes, gently, in both games, with a setting that turns it off. It only slows and guides the view. It never bends a blow or an arrow, and it never helps the mouse.

## Where it is in the code

Dagger's paths start at `src/WorldRpg.Rulesets.Daggerfall/` and Wandering's at `src/CraftSurvive.Game/Modules/`, both on their `worlds` branches, where nothing else is said.

| | Dagger | Wandering | Worlds, Crossroads and the Engine |
| --- | --- | --- | --- |
| The list of actions | `UiProjection/DaggerfallUiDispatch.cs`, `Character/DaggerfallPlayerActs.cs` | `Actions/PlayerActionModule.cs` | `src/RustyWorlds/Playing/Actions.cs`, `PlayerAction.cs` |
| From a key to an action | `src/WorldRpg.Kit/Controls/PlayerInputSystem.cs`, `Character/DaggerfallInput.cs` | `Player/PlayerInputState.cs` | `crossroads/Scenes/Keys.cs` |
| Changing keys | `Character/DaggerfallControlSettings.cs`, `src/ui/controls.ts` | None. The list is in `src/ui/options.ts` | Engine: `ReplacePhysicalMappings` |
| Sticks and help with aiming | `src/WorldRpg.Kit/Controls/PlayerInputSystem.cs` | `Player/PlayerInputState.cs` | Engine: `RadialDeadzone`, `AimAssist`, `docs/controller-interaction.md` |
| Reasons | `Character/DaggerfallInputRefusals.cs` | `Actions/PlayerActionModule.cs` | `src/RustyWorlds/Playing/` |
| The world that waits | `Time/DaggerfallPlayerTime.cs` | None | `src/RustyWorlds/Time/PlayTime.cs` |
| Hotbar | None | `Inventory/InventorySlots.cs`, `Actions/PlayerActionModule.cs`, `src/ui/hotbar.ts` | None |
| Lines of the ring | `UiProjection/DaggerfallRadialCommands.cs` | `src/ui/command-radial.ts` | None |
| Using things from the pack | `Items/DaggerfallInventoryUseService.cs` | `Inventory/InventoryModule.cs` | `src/RustyWorlds/Handling/` |
