# Actions

Patch agreed on 2026-12-24 to build this in Worlds and to try it in Crossroads (#12623). Both game leads looked for holes in it first, and what they found is worked in. Neither game changes until Patch agrees to that too. What he has decided is at [the end](#what-patch-has-decided).

**The idea:** everything the player can do has a name, and there is one list of those names. A key, a mouse button, a controller button, a place on the hotbar, a line of the command ring, a button on a screen and a typed word all ask for something on that list. Whoever asks, the same is checked and the same happens.

Then every key can be changed, and whatever can be done with a key can be done with a controller and in words as well.

The list itself exists. It was built for [playing in words](playing-in-words.md), and Crossroads' keys already ask by it. The one key for [things you can use](things.md) stands on it too. This page is about what lies between a finger and that list, and about two things that stand on it: the hotbar, and using what is in your pack.

## Why

- **Each game has the half that the other lacks.** In Dagger you can change your keys, and a press is never lost, also one that comes too early. In Wandering a slanted push of the stick feels right, and there is a hotbar.
- **Neither game can be played with a controller alone.** In Dagger no button runs, jumps or crouches, so you can't pick a lock or swim up. In Wandering no button strikes or draws a weapon, so you can't fight. That was read in the code, and nobody has tried it.
- **In Wandering keys get in each other's way.** They are read in several places. X has two meanings: it opens the command ring, and it puts the weapon away. The page that lists the keys is written by hand, wrong in one line, and lacks several.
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

There are four ways to ask:

| Way | What it means | Examples |
| --- | --- | --- |
| **Once** | One press, one deed, however long you hold the key | Jump, kick, open, eat |
| **While you hold it** | It goes on until you let go. You can also have one press begin it and the next end it | Run, crouch, guard, aim |
| **Hold and let go** | How long you held it decides which deed it is, and letting go does it | Strike or strike hard, draw a bow and shoot |
| **Which way and how far** | A direction, and for a stick also how far you push it | Walking, looking |

- **With hold and let go, the key only chooses between actions that have names of their own.** In Dagger a tap on the attack key strikes fast, and holding it longer strikes hard. With a bow, pressing draws and letting go shoots. So "strike", "strike hard", "draw" and "shoot" are all on the list, and the hotbar, a script and a typed line name the one they mean. How long you hold is counted in play time, and holding takes time. So a waiting world goes on while you draw back.
- **The player chooses between holding and switching,** for each action of the second kind. The Engine's options menu asks and keeps it. For some hands holding a key for long is hard, or impossible. Each game says what it begins with.
- **That choice belongs to what the key does, and not to the key.** In Dagger the crouching key is a switch on foot, as Patch chose. Held, the same key takes you down while you swim or levitate, lets go of a climb and slows your horse. In Wandering you hold it to crouch.
- **Whatever only one device can do gets a name too.** A stick pushed halfway walks slowly, and Dagger's enemies notice that less. No key does the same today. So walking slowly becomes an action like running.
- **The use key and the one for the command ring** also tell a tap from a hold. With the use key a tap does the plain thing and holding it shows the list, as [things](things.md#what-can-be-done-with-it) says.

## From a press to a deed

The Engine hears the key. The player's own choice of keys says which action that is. The press is kept until the world can take it. Then the list checks it, and does it or says why not.

**No press is lost, and none counts twice.** A press can be shorter than a step of the world, and on a slow machine several steps can follow one press. It waits for the next step, and only that one gets it.

**Two presses at the same moment are asked for one after the other,** in the order in which they came. If the second has to wait for the first, it is a press that came too early.

**A press that comes a moment too early still counts.** You press strike just before the last swing is over, or climb just before you reach the wall. The press is kept and done as soon as it can be. Only the last one is kept, and only when the reason is that you can't act yet.

**How long it is kept, the game says for each reason:** for so much time, until you can act again, or not at all. In Dagger a strike pressed during a swing waits until that is over, however slow the weapon, and whatever you do while an enemy's blow lands on you comes after it. Wandering keeps a climb for half a second. If it still can't be done then, you are told why.

**Whoever has the keys has all of them.** When a screen opens, when you type a line, when a script plays, when the window loses the keyboard or when you change your keys, then whatever you held ends, every press that was kept is forgotten, and a blow you were drawing back for isn't struck. A key that you still hold when the game gets the keys back does nothing until you press it again. So nobody runs on behind a menu, and the key that closed a screen doesn't strike as well.

**A click on a screen is not a blow.** Each press belongs to the screen or to the world, and never to both.

**When nothing happens, there is a reason,** and it is the same one that a typed line gets. The game decides which of them it shows and where. The last one can always be looked up. Dagger notes every such reason today, but only a developer sees them.

## In a world that waits

[Time](time.md#does-the-world-move) decides in one place whether the world moves. A key never does.

- **An action that takes time lets that time pass,** and the world waits again when it is over. That is the same for a key, a button, the hotbar and a word.
- **What you hold takes time while you hold it,** if the action says so. Walking does. So does Dagger's guard, which tires you while it is up.
- **Looking, choosing on the hotbar and opening a screen take no time.** They work while the world stands still. What the world does behind a screen is that screen's line in time's list, and nothing that a key knows about.
- **The keys for time are actions like any other:** run or wait, pause, one step, half a second, until you can act again, until something happens. So they can be changed, put on a controller and typed. Crossroads has them.
- **A press that came too early is kept for play time,** and not for yours. While the world stands still it doesn't run out.
- **A pause takes nothing new but what you do with your pack.** Sorting it is free, and eating or putting on a bandage lets its time pass. Everything else is refused and says so, whether by key, button, hotbar or typing. What you pressed too early before the pause still comes after it. A shield you let go of in the pause comes down after it. In a world that only waits for you, a blow sets it going as always.
- **What you do on a screen takes as long as anywhere else.** You drink a potion with the pack open. The time it takes to drink passes behind the open pack, even if the world waits there, and until it is over you can't drink another. Where a game holds the world behind a screen altogether, what takes time is refused and says so. How long each thing takes, the game says. In Dagger it is a single step today, whatever you did, and in Wandering nothing. In both it will [take time](#what-patch-has-decided).

## Changing keys and buttons

The Engine does this, as part of [an options menu](screens.md#the-options-menu) for every game (rusty-engine #12620). Worlds builds none of it, and relies on these rules. Crossroads is the first to use it.

- **Every key can be changed but the menu's.** An action has up to two keys, mouse buttons or turns of the wheel, and one controller button. Escape and the controller's menu button always open the menu, so nobody can lock themselves out. Walking with a controller stays on a stick. In Crossroads the pause had that button until now, and is on the cross instead.
- **A key that is taken is named,** and you swap the two, take it or leave it. If an action is left with no key, you read that as well.
- **The same key can mean different things where you are doing different things:** on foot, swimming, levitating, climbing, riding, in a boat, while building. Each has a set of its own, only one of them holds at a time, and keys clash only within it. A set can also last just as long as you hold a key: while you carry something in Dagger, the attack key throws it. Without that a controller has too few buttons.
- **Crouching on foot and diving are two actions,** each with its own line in the menu. Diving follows the key for crouching until you give it one of its own.
- **A new version keeps your choices.** An action that is new gets the key it begins with if that is still free. If it isn't, it has none, and the menu says so. A line that can't be read costs you only that line, and putting the keys back leaves sound, picture and everything else.
- **Words on the screen always name your key,** for the device you touched last: in prompts, in the help and in the list of keys.
- **How fast the mouse and the stick turn the view** is set there too, each for itself, and which way is up for each.
- **All of it works with nothing drawn.** Whoever plays by typing can [read and change every key by name](playing-in-words.md#keys-in-words). What somebody has chosen on a machine never reaches a test there.
- **A key you are holding while it changes is let go.** You stand still, and a blow you were drawing back for isn't struck.

## Playing with a controller

- **The centre in which a stick does nothing is round,** as in Wandering. Dagger judges each direction alone, so a slanted push feels uneven.
- **A small push turns the view slowly, and more than in proportion.** Both games follow the stick in a straight line today, which makes small corrections hard. The Engine has such a curve.
- **The game can help you point,** at somebody in a fight and at things in the world. The view slows down as it crosses them, and follows them gently. How much, the game sets for each device, the mouse too, and for people and things apart, down to nothing. It only slows and guides the view, and never bends a blow or an arrow. An agent that tests the game can have more of it than a player. The Engine has the beginnings of that, and neither game uses it.
- **Sixteen buttons aren't enough for everything,** and needn't be. What has no button is reached through the command ring, through the list that the use key shows, or on a screen.
- **A test goes through the whole list,** in each game. Each action has a key, a button and a word. In place of a button it can have a line in the ring or on a screen that a controller can reach. What lacks one of the three stands on a short written list with the reason. Choosing a place on the hotbar is one: it needs no word, because you can type what lies there. In Crossroads it goes through keys, buttons and words.

### Stick steering, fine aim and focus (`RustyWorlds.Moving.StickControl`)

Engine `FpsInput` owns device dead zones, stick curves, stick swap, sensitivity, inversion and elapsed-time look integration (`ControllerLookRadians`). `StickControl` sits directly above `FpsInput`, `Presses` and `Handling.ViewHelp` without adding an input buffer:

- **Focus ownership (`ControlFocus`):**
  - `World` (including a held/waiting or paused world): host-time look is allowed (passing zero world time); left-stick walking wakes a waiting world.
  - `Screen` (the unified `Q` / hold-`E` radial, pack, map, journal, conversation, hotbar filling): world look and world movement are suppressed while the left stick drives the screen; held triggers, guards and drawing attacks are dropped through `Presses.Lose`.
  - `ExternalView` (`FlyingView` or relief map): sticks steer the external view, dropping walking keys on return.
  - `Suspended` (console, loading, focus loss): both world and screen stick input are cleared and suppressed.
- **Independent two-way post-deadzone latches:** entering a screen while walking (or moving from one screen directly into another, such as choosing a container or pack from the radial) latches the left stick so it never auto-picks the top slice of a newly opened radial or steps a list until it returns below `RestThreshold` (`0.35`, measured *after* the Engine's dead zone so a worn stick leaning inside the dead zone never locks) or redirects cleanly; leaving a screen latches only whichever stick is still held so the free right stick turns the view immediately while a held left stick never ghost-walks.
- **Once-per-update interval guard:** `BeginUpdate(hostSeconds)` ensures split event slices consume elapsed host time at most once, keeping 20 Hz, 144 Hz, split batches and held worlds turning equally fast.
- **Stick-only fine aim and optional help:** `StickTuning` defaults change nothing (`MoveCurveExponent = 1`, `FineAimTurnScale = 1`, `FineAimMoveScale = 1`, `FineLookScale = 1`, `AssistEnabled = false`). Mouse `PointerDelta` never receives stick curves, stick fine-aim slowdown or stick aiming help; mouse and stick in the same update both count by their own rules. Crossroads explicitly enables stick pointing help (`AssistEnabled = true`, `PointingFor.Stick`) and leaves mouse help off.

**Trying it with a real controller (~2 minutes, for Patch):** start `street` (`scripts/play.sh here street`), walk forward with the left stick while holding `Q` or `X`/`Use` to open the unified radial (the pushed stick should not pick the top slice), steer to a slice and release while still holding the left stick (no ghost walk, and the right stick turns at once); open **Developer -> View & lenses** to toggle **Stick aiming help** and **Stick fine aim (45% turn)** beside the lever and across the shut house door; then start `ring`, hold the attack trigger while moving and open the pack, release inside and close (no ghost turn or swing). Automated checks (`StickControlTests`, `StickFocusTests`, `ControllerTests`, `PointingTests`) replay synthetic controller events rather than a physical gamepad.

## The hotbar

**A place on it holds one request, just as you would type it:** "eat ration", "place torch", "cast light", "rest 6". So whatever the list has can lie there, a save keeps all of it, and choosing a place asks for exactly what the key or the word would.

- **It can also hold a place in your pack.** Then the request is "use what lies in place 3". That is Wandering's hotbar as it is: nine places that belong to the pack. In a pack without places, such as Dagger's, the request names the thing. So Dagger can show a hotbar later without changing its pack.
- **What is used up goes one at a time,** unless you say how many. That holds on the hotbar, by key and typed: "eat bread" eats one. Taking, putting and dropping still mean all there is, as [playing in words](playing-in-words.md#doing) says.
- **A place that can't be used now is dim and says why,** as in the command ring. If you have run out of something, the place stays and says so, and it works again when you find more.
- **You choose with a number, the wheel, or two buttons of a controller.** A touchpad's many small scrolls count as a mouse wheel's few large ones. Whether choosing also does it is a setting of each game, for all places alike or by the kind of thing that lies there. It begins by kind: what is used up or done happens at once, such as a bandage or resting, and what you hold goes into your hand, such as a torch or a pickaxe. With the wheel you choose first.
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

- **The Engine:** hearing keys, buttons and sticks, the round centre and the curve of a stick, and the beginnings of the help with pointing. What lies between a key and the name of an action is the Engine's too: the player's choices with their rules and their page, holding or switching, and the player's own key for words on the screen. All of this exists. A game or Worlds hears by name what was pressed, held and let go, in the order in which it came.
- **Worlds:** the list, with its checks and reasons, telling a tap from a hold, keeping a press for the right moment, the hotbar, and using things from the pack.
- **Each game:** which actions there are, their words, which keys and buttons they begin with, what the player is doing now and so which set holds, how long a press is kept, how long each action takes, which reasons are shown, and how all of it looks.

## What each game would change

- **Dagger's list of 29 actions is the starting point.** Its page for changing keys gives way to the Engine's, whose rules began with Dagger's. Its settings that get lost, and the mouse buttons that don't work, are mended by that. Running, jumping and crouching get buttons; seven of the sixteen are free. Its enemies' blows and yours keep their order, and its presses that come too early wait as they do now. The reasons it notes for developers can be shown to the player as well.
- **In Dagger two presses at the same moment would both count.** Today they are done in a fixed order, and the use key or a shortcut drops a blow or a kick that was pressed with it. Then the first is done first, and the other waits for it. You would notice that a blow no longer vanishes because you reached for a door in the same moment.
- **Wandering's keys come together in one list,** where they are read in several places today. That is best done together with its use key (#11308), which moves three keys anyway. The Engine's menu then changes them all, and the speed of the mouse too, with nothing more to write in the game. Its controller gets buttons for striking, drawing and aiming, and X no longer means two things. Its stick and its hotbar are the starting point for both games.
- **Using something from the pack takes time in both games.** You would notice that most in Dagger, where you can stop a fight today and drink one potion after the other. How long each thing takes is for each game to find out.
- **Dagger doesn't get a hotbar now.** It keeps its command ring, whose lines become requests from the list, and can show a hotbar whenever Patch wants one. Quick saving and loading lie on 9 and 0 there, so a hotbar on the numbers would need other keys for those.

## Fixes that must not be lost

Each becomes a test before any game switches. The last column says who has it. Where it says both, the Engine tests what it tells us about the keys, and Worlds what comes of it in the game. Those about using, reaching and refusing are in [things](things.md#fixes-that-must-not-be-lost) already and aren't repeated.

| What was fixed | Where | Tested by |
| --- | --- | --- |
| A press between two steps waits for the next one and counts once, however many steps follow | Dagger #10039 | Both |
| When the game loses the keys, what was held and what was waiting are both forgotten, the press to crouch too | Dagger #10870 | Both |
| Whatever opens over the game, also a loading screen or your death, nobody walks on afterwards | Dagger #10224 | Both |
| A blow you are drawing back for when the game loses the keys is dropped, and not let go | Dagger #10592 | Both |
| Changing a key while you hold it doesn't leave you walking | Dagger cc9377577 | Engine |
| The press that starts the game, or closes a screen, does nothing in the game | Dagger c265dec70 | Engine |
| One press strikes once, and doesn't go on striking | Wandering c2b64618 | Worlds |
| A very fast turn of the mouse turns you as far as one step may, and doesn't stop the game | Dagger #8765 | Engine |
| You look round with the mouse and the stick while the world stands still | Dagger #10039 | Worlds |
| What you did on a screen wakes a waiting world when you come back | Dagger #10039 | Worlds |
| A guard you hold keeps a waiting world going, so that it can be raised, tire you and come down | Dagger #10081 | Worlds |
| Whatever you do while an enemy's blow lands on you comes after it, in order: a blow, a kick, the weapon, using something. Before that, an enemy who kept striking locked you out. If you fall, it doesn't come at all | Dagger #9614 | Worlds |
| A tap on guard raises it fully and keeps it up for a moment, however short the tap | Dagger #11411 | Worlds |
| A guard asked for during your own swing waits for the blow and comes up straight after it, by key and by button | Dagger #11411 | Worlds |
| No blow goes on behind a screen that opened in the same moment, and one that is dropped says so | Dagger #10931 | Worlds |
| Whatever a press doesn't do has its reason, also while a screen has the keys | Dagger #10931 | Worlds |
| Crouching is a switch. Whoever has no room to stand up stays down until the next press, and whoever crouches still does after a load or a journey | Dagger #10870 | Both |
| Falling slowly keeps a waiting world going until you land | Dagger #10039 | Worlds |
| A key that is taken is named, and changes hands only when you say so | Dagger #10115 | Engine |
| The menu keeps its key and its button, and the same button ends the choosing of a new one | Dagger #10115 | Engine |
| A new set of keys is checked as a whole, and if it can't be used the old one stays | Dagger cc9377577 | Engine |
| Putting the keys back leaves sound and picture as they are | Dagger #10115 | Engine |
| Loading by key asks first, just as the button does | Dagger #10115 | Worlds |
| A new save has a name suggested, so that a controller can save without typing | Dagger #10115 | Worlds |
| Each controller button means one thing in play. Talking to somebody doesn't make you crouch | Dagger #10282 | Engine |
| A trigger pulled slowly counts once | Dagger d3f5b7592 | Engine |
| The words on the screen change with the device, also when only the mouse or a stick has moved | Dagger #10117 | Engine |
| The press that opens the ring never closes it again, also with a controller, and the one that closes it doesn't cost you the next press in the game | Dagger #10714, Wandering #11783 | Worlds |
| Sticks have a round centre, and move slowly just outside it. A stick turns you equally fast at any frame rate | Wandering cb277f8f, Dagger d3f5b7592 | Engine |
| Letting go of a key doesn't end what a controller still holds, nor the other way round | Wandering cb277f8f | Engine |
| Climb pressed just before you reach the wall takes hold | Wandering #9143 | Worlds |
| Many small scrolls make one step on the hotbar | Wandering #8605 | Engine |
| Taking over another camera leaves no press behind | Wandering #11667 | Worlds |
| A key that could do several things does only the first that fits: a button beside you, a boat, the wall | Wandering #9879 | Worlds |
| While you aim, the buttons shoot, and neither dig nor place | Wandering c2557369 | Both |
| Pausing the game and pausing a journey are two actions with two names | Wandering #9916 | Worlds |
| What you ask for while the ground is still loading is done once you stand there, or dropped if you have moved on | Wandering #11390 | Worlds |
| A request that makes no sense is refused once, and doesn't stop the game | Wandering #8904 | Worlds |
| Settings can be changed in the title, in the pause and on the map | Wandering #9916 | Engine |
| While the game is paused you can still sort, drop, wear, make, choose and use what is in your pack. Only what takes time in play lets time pass. Anything else is refused and says so | Wandering #11784 | Worlds |
| Building keys and menus build only while you are building | Wandering #9811 | Both |
| A thing never hides behind an action on the hotbar. It goes to a free place, or replaces the action | Wandering #11784, #11804 | Worlds |
| After starting again the hotbar shows at once what is on it now | Wandering #11785 | Worlds |
| What you use comes from the place you chose. Whatever else is spent leaves the hotbar last | Wandering #8605, #12503 | Worlds |
| A bandage at full health, and a torch that finds no place to stand, are kept | Wandering #8603 | Worlds |
| Whether a light can be placed follows the torches you carry, whichever way they came or went | Wandering #11785 | Worlds |
| Undo takes back what you built last, and isn't offered when there is nothing | Wandering #11783 | Worlds |
| Taking a drug from the pack works, and doesn't stop the game | Dagger #10809 | Worlds |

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
- **Changing keys in the Engine's menu reaches the list.** Every action is given another key, one after the other, and still does the same. The help, the prompts, the hotbar and the typed list name the new one, and it is the same when nothing is drawn. The rules themselves are tested in the Engine.
- **A hotbar with a thing, a place in the pack, an action and an empty place** is the same after a load, and says why when the thing runs out.
- **A fight with nothing but a controller,** from the start of the raid to its end. A script plays it in the real game by pressing the buttons and pushing the sticks, so that the check can repeat it. Whether it feels right, a person has to say.
- **A tap and a hold on the same key,** also when the world waits and when the keys are lost halfway. The same two blows by name, from the hotbar and in words.
- **"Eat bread" eats one.** Today it eats all there is, and [playing in words](playing-in-words.md#doing) says so. Both change together.

## What it should cost

A step in which nothing is pressed does no work beyond asking what is held, and uses no new memory. The reasons for a hotbar or a ring are worked out only while somebody can see them. Nothing here has been measured.

## Left out

- **Moving round a screen,** and every control on it. That belongs to [screens](screens.md).
- **How fast somebody walks, and how wide the view is.** Those come with the player's body.
- **What a blow, a spell or a building piece does.**
- **What is done to a spot without a name,** such as digging or placing a wall. By key and button it is an action like any other, done to where you look. The words for it are still open, and Wandering's switch has to settle them.
- **What townspeople and animals do.** They press no keys. What they do goes through the same checks, as [things](things.md#eight-rules) and [actors](actors.md) say.

## What Patch has decided

On 2026-12-24:

1. **A strike that comes too early counts in Wandering's fights too,** as it does in Dagger. Only the last press is kept, and each game can set this to nothing.
2. **Each game sets whether a place on the hotbar acts at once or only chooses,** for all places alike or by the kind of thing that lies there. It begins by kind: what is used up or done happens at once, and what you hold goes into your hand.
3. **Using something from the pack takes time in both games.** That improves Dagger as well: no fight should be balanced around stopping it to drink a row of health potions.
4. **Each game sets how much it helps you point,** down to nothing. It helps with things in the world as well as in a fight, and agents that test a game need that most.

## Where it is in the code

Dagger's paths start at `src/WorldRpg.Rulesets.Daggerfall/` and Wandering's at `src/CraftSurvive.Game/Modules/`, both on their `worlds` branches, where nothing else is said.

| | Dagger | Wandering | Worlds, Crossroads and the Engine |
| --- | --- | --- | --- |
| A tap, a hold and letting go | `Combat/DaggerfallPlayerAttackClock.cs`, `Combat/DaggerfallContactGuard.cs` | None | `src/RustyWorlds/Pressing/PlayerKey.cs`, `Presses.cs`; for using things `src/RustyWorlds/Handling/UseKey.cs` |
| The list of actions | `UiProjection/DaggerfallUiDispatch.cs`, `Character/DaggerfallPlayerActs.cs` | `Actions/PlayerActionModule.cs` | `src/RustyWorlds/Playing/Actions.cs`, `PlayerAction.cs` |
| From a key to an action | `src/WorldRpg.Kit/Controls/PlayerInputSystem.cs`, `Character/DaggerfallInput.cs` | `Player/PlayerInputState.cs` | `src/RustyWorlds/Pressing/Presses.cs`, `crossroads/Scenes/Keys.cs` |
| Changing keys | `Character/DaggerfallControlSettings.cs`, `src/ui/controls.ts` | None. The list is in `src/ui/options.ts` | Engine: `PlayerControls`, `docs/player-options.md`; `crossroads/Scenes/Keys.cs`; in words `src/RustyWorlds/Playing/KeyWords.cs` |
| Sticks and help with pointing | `src/WorldRpg.Kit/Controls/PlayerInputSystem.cs` | `Player/PlayerInputState.cs` | Engine: `RadialDeadzone`, `AimAssist`, `docs/controller-interaction.md` |
| Reasons | `Character/DaggerfallInputRefusals.cs` | `Actions/PlayerActionModule.cs` | `src/RustyWorlds/Playing/` |
| The world that waits | `Time/DaggerfallPlayerTime.cs` | None | `src/RustyWorlds/Time/PlayTime.cs` |
| Hotbar | None | `Inventory/InventorySlots.cs`, `Actions/PlayerActionModule.cs`, `src/ui/hotbar.ts` | `src/RustyWorlds/Hotbars/Hotbar.cs`, `src/RustyWorlds/Handling/PackPlaces.cs`, `crossroads/Scenes/Quick.cs` |
| Lines of the ring | `UiProjection/DaggerfallRadialCommands.cs` | `src/ui/command-radial.ts` | None |
| Using things from the pack | `Items/DaggerfallInventoryUseService.cs` | `Inventory/InventoryModule.cs` | `src/RustyWorlds/Handling/` |
