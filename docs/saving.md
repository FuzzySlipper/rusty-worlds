# Saving by itself

Patch asked for this on 2026-12-25 (#12805): autosave that a game can switch on, with slots of its own and reasons to choose from. Crossroads tries it. Neither game has to take it.

**The idea:** Worlds says when a save is due and which slot it goes to. The game makes it, exactly as it makes any other save. Worlds has no file, no format and no list of saves.

## What a player notices

- **You come out of the ruin, and a small sign says that the game is being saved.** Nothing stops, and no time passes.
- **You fall into the cellar and the wolf comes after you.** Nothing is saved then. Once you have shaken it off, one save is made, for everything that was due meanwhile.
- **You forget to save for an hour.** The game has done it every few minutes.
- **You close the window.** The next time you go on from there.
- **You look at your saves.** Each one made by itself says what it was for and when: "arrived at the ruin, 14:20".
- **Your own saves are never touched.** Neither are your quicksaves.
- **The disk is full.** You are told once that saving didn't work, and what you had before is still there.

## Why a save is made

The game switches on the reasons it wants:

| Reason | When it asks |
| --- | --- |
| Arriving | You are at another place: a town, the end of a journey |
| Going in or out | You came through a door into another place, or back out |
| Before a rest or a journey | Just before the hours pass |
| Every so many minutes | Of play. Neither a menu, nor a world that waits for you, nor hours you sleep count |
| On quitting | Before the game closes |
| Any other | The game gives it a name: a quest done, a house bought |

- **The game says that you have arrived.** Worlds knows when you go from one place to another. Only the game knows that the next square of heath is nothing to save for.
- **Each reason can be switched off by the player,** and so can all of it, if the game has a setting for that. Worlds asks each time, so it holds at once.
- **Several reasons make one save.** It carries all their names.
- **There is a shortest time between two,** also in play time. So walking to and fro through a door makes one save and not ten. What came too early waits.
- **When you save by hand, nothing is due any more,** and the minutes count from there.

## When it waits

**A save that is due waits for the next good moment.** The game says what makes a moment a bad one, each with a name:

- a blow under way, whoever strikes and whomever it is meant for
- an arrow in the air, or a drawn bow, though you can do other things meanwhile
- a fall or a jump
- a conversation, or a question you have to answer
- anything else that the game's own save would lose or break off
- ground that is still loading, and being on the way to another place
- hours that are passing
- being beaten or dead
- a fight, if the game wants that

A pause, an open menu or a world that waits is no bad moment. Many people quit from there.

Worlds looks once an update, between two steps, so a save never shows half a step. It looks while the world stands still too, and it never makes a waiting world go on.

**Fights:** each game chooses. The suggestion is to wait while somebody is after the player, because a save with a wolf at your throat isn't one you want to go back to. In a fight with many it hardly matters: somebody is always in the middle of a blow, so the save waits until the end anyway. A game with long battles should know that it gets no save by itself during one.

**Dead or beaten players get none.** A bad position is another matter: you may be saved poisoned and alone in the wilds. That is why more than one is kept.

## Which slot

- **The game says how many it keeps.** I suggest three.
- **A free one is taken first, and then the oldest.** The game says which of its slots are in use, the oldest first. Worlds remembers nothing about that, so loading an old save can't confuse it.
- **An old save goes only once the new one is written whole.** The game's own way of saving has to do that, as Dagger's already does.
- **If writing fails,** the same reasons are due again after the shortest time, and go to the same slot. The player is told the first time, and then not again until one has worked.

A game can also use the reasons and the good moments without any slots. Wandering keeps its one world in many small files as you play. It could write those that belong together, such as pack and sled, at a good moment.

## Before you rest, and on quitting

These two can't wait for a good moment, because something is about to happen. So the game asks for one now.

- **Before a rest or a journey:** if the last save is fresh or the moment is bad, there is none, and the rest begins all the same. The rest begins once the state has been taken. Writing goes on meanwhile. The game asks once it is sure that you may rest at all, and before it gives up a rest that was broken off.
- **On quitting:** the shortest time doesn't count. If the moment is bad or it can't be written, there is none, and the player has to hear of it: before they leave, or the next time they begin.
- **On a full disk nobody can write that the last save failed.** So Crossroads writes at the beginning that a game is open, and takes that back once it was saved on quitting. If it still says so the next time, the player is told, and which save is the newest. That holds after a crash too.
- **One that is still being written is finished first.** Only then does the game ask for the last one, and it closes once that is written.
- **A game that has broken down never saves on its way out.** Neither does one that is still loading or on its title page. It would write over a good save with a broken one.

## Leaving it alone

One switch turns all of it off, whatever is due: for a developer who changes the time or jumps about, for a test, and for a script. Wandering learned that the hard way, when such a session wrote over the player's game (#11666).

## What stays the game's

- What is in a save, how it is written, and whether that is whole.
- The list of saves and how it looks. Worlds gives the reasons, and the game puts them and the time in it.
- The sign on the screen, and all words.
- Whether the player still counts as having unsaved changes. A save the game made by itself isn't one they made.
- All numbers: how many, how often, how long between two.

## What it costs

The step pays for taking the state and turning it into bytes. The Engine can write them beside the game and say later whether it worked. So the game says some updates later that a save is written, and not at once.

**Taking the state can be felt.** Dagger's lead timed it once, roughly, on a busy machine: 22 to 43 ms for a save of 460 to 770 KB, and at worst 72 ms. That is one to three frames, and only 3 to 8 ms of it is making the bytes. The first save after the start took 627 ms. Worlds can't make that shorter. A game with such saves has two ways:

- **Save where a hitch doesn't show:** on arriving, at a dungeon's door and before a rest, when the picture changes anyway. A save every ten minutes comes while you walk, and there it shows most.
- **Take the state faster,** or over several steps, as long as nothing changes in between.

**The first save is slow, and a game can have it out of the way.** Crossroads was timed on den-m5, five runs, with saves of 3 to 30 KB. An ordinary one costs the step 0.02 to 0.15 ms, and the slowest was just under 6 ms, in the raid. But the first one after the start took 205 ms, and the first in each other scene 3 to 33 ms. So Crossroads now makes one when a scene begins, before anybody walks, and throws it away. After that the first real one takes 0.1 to 2.7 ms. Dagger's 627 ms may well be the same thing, which nobody has checked.

## In Crossroads

The scenes that can be saved are the villages, the street, the parish, the island with its villages, the wagon, the flour road, the causeway and the ring. In the parish it saves when you arrive somewhere, when you go in or out, before a rest and before a journey. In all of them it saves every two minutes of play and on quitting. It keeps three.

In words, or in the line that the key beside the 1 opens:

| Line | What it does |
| --- | --- |
| `saves` | Lists every save, the newest first, with what it was for |
| `save` | Makes one by hand, which no autosave ever touches |
| `load auto-2` | Goes on from that one |
| `autosave off`, `autosave on` | The player's switch |
| `autosave fails`, `autosave works` | For trying it: from now on writing fails, or works again |

## What Patch may want to decide

Nothing has to wait for this. Crossroads does what is suggested.

1. **Saves in a fight?** Each game chooses. Suggested, and so in Crossroads: none while somebody is after you.
2. **How many, and how often?** Suggested: three, every ten minutes of play and at least one minute apart. Crossroads is faster, so that you see it.
3. **On quitting: save, or ask?** Suggested: save, and ask only when none can be made.
