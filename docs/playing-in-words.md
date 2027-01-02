# Playing in words

Design guide for playing Worlds/Crossroads by typing — both fast headless scripts and the in-window console. This is the basis for scripted checks and agent-native QA playtesting; each game can adopt what fits it.

**The idea:** anything you can do in Crossroads can also be done by typing, and anything you need to know can be read. No window is open and no graphics card is used. A script can then test the game, and a small model can play it and say what's wrong. Rusty Tales works this way already.

It is a pair of hands and eyes, not a second game. Everything goes by the same rules, on the same Engine.

## Playing

```
scripts/play.sh open village       opens a game in the background and says its number
scripts/play.sh 1 go keeper        types a line in game 1
scripts/play.sh 1 help             lists everything you can type there
scripts/play.sh close 1            closes it and says where its script is
scripts/play.sh run FILE           plays a script and says what isn't as it expects
scripts/play.sh open --from FILE   goes on from where a script ends
scripts/play.sh qa [scene]         runs the two-channel NDJSON QA bridge (see docs/agent-qa.md)
```

In a window that somebody has open, so that they can look on:

```
scripts/play.sh watch FILE --at ADDRESS      plays a script there and saves a picture for each mark
scripts/play.sh open village --at ADDRESS    types in that window, and says its number like any other game
```

The address is the one `rusty dev --live-debug` prints. Without `--live-debug` a window takes nothing from outside.

Games opened from any checkout are numbered together, and a game takes lines only from the checkout that opened it. `scripts/play.sh` alone lists the rest. Each scene has a script of its own in `words/scripts`, some have more, and the check plays them all.

## Why

- **It finds what tests don't.** A small model played a rough version of the village blind for three minutes. It found that a villager shot from ten metres away just stands there. The tests, the review and the Worlds lead watching it had all missed that.
- **It is quick.** On a busy machine, eight games at once each ran more than twenty times faster than real time.
- **A fault comes with its proof.** The same commands gave the same story again, so the list of commands is the bug report.
- **It needs nothing scarce.** Sessions have to take turns on the graphics card.

## Doing

**There is one list of actions.** Each has a name, what it is done to, and how long it takes. A key, a controller button, a typed word, a test and a button on a screen all ask for the same action. This is the first use of the named actions in [the order of work](../planning/order.md). It has to be one list, and not two that agree: Wandering's typed attack says it does what the key does, but skips the weapon in your hand and its timing.

Every command has the same plain form: what to do, to whom or what, and how much.

| You type | What happens |
| --- | --- |
| `look`, `look keeper`, `map` | Tells you all you can see, more about one thing, or draws the ground you have seen from above |
| `go keeper`, `go inn-door`, `go north 10` | Walks your real body there, finding the way round walls |
| `strike`, `strike hard`, `shoot wolf-1` | Turns to them and attacks. A blow is meant for whoever you name, and with the key for whoever you look at. An arrow meets whoever comes first in its way. Whether it lands is up to the rules |
| `open chest`, `invite keeper`, `draw well` | What can be done with a thing or a person. Each word is known from the moment you have seen something that has it |
| `use chest`, `deal with chest` | What the use key does: the first thing there is to do, as a tap does, or the list of everything, as holding it does. What somebody would mind isn't done by `use`: it shows the list, and you say the word itself |
| `search chest`, `take apple 3`, `put all`, `drop coin 2`, `pack` | Shows what is in something, moves some or all of it, puts it down, or shows what you carry. Without a number it means all there is of it. Behind what isn't yours it says whose it is |
| `eat bread`, `eat apple 3`, `apply bandage` | Uses something out of your pack: one of it, or as many as you say. It is done at once and then keeps you for as long as it takes, three times as long for three, also in a pause or behind an open pack |
| `move bread 7`, `split bread 2`, `sort` | Tidies up a pack that has places: puts the bread into the seventh, puts two of the pile into the next free one, or sorts all of it. It takes no time, and `pack` says what lies where |
| `use place 3` | Uses one of whatever lies in the third place of your pack, where a pack has places. It is what a place on the hotbar asks for when it belongs to the pack |
| `hotbar`, `hotbar 3 eat bread`, `hotbar 3 swap 5`, `hotbar 3 empty` | Tells what lies on the hotbar, puts something there, has two places change, or takes something off. It takes no time and does nothing of what lies there. `commands` is the same for the ring of your own |
| `compass`, `map parish` | In a game with maps: tells which way everything lies that the compass points to, or what is on one of the maps. `go pump` walks to what is on the map where you are |
| `map mark Left is water`, `map mark 20 north Way on`, `map change 2 Dry now`, `map remove 2 yes` | Puts a mark of yours on the map where you stand or so many metres off, writes something else on it, or takes it off for good. Without the yes it asks first. It takes no time |
| `rest 6`, `door` | The scene's own actions |
| `wait 0.5`, `wait ready`, `wait news` | Lets time pass: so long, until you can act again, or until you notice something happen |
| `hold forward 0.5`, `turn 30` | The plain controls, for testing the controls themselves |
| `note the wolf slid sideways`, `mark` | Writes something down for later, and takes no time |
| `reload` | Saves the game and goes on from the save, as if you had left and come back |
| `save` | Saves the game by hand, over the last one saved by hand |
| `saves` | Lists the saved games, the newest first, and what each was made for |
| `load auto-2` | Goes on from that saved game, whichever scene it is of. Without a window, saved games last only as long as the program |
| `autosave off`, `autosave on` | Whether the game saves itself. [Saving by itself](saving.md) says when it does |

- **Doors, stairs, exits and openings you have seen are places to go,** like people and things. In Tales, models that could only say "north 10" kept catching on corners and lost track of where they had been.
- **You can go only to what you have seen.** Asking for someone you don't know about is refused. If you don't see them now, you go to where you last saw them, and are told if they have gone. A game can put places on a map (`Thing.OnMap`), such as the nearest river on Crossroads' island. Those you know without having seen them.
- **`go` only steers.** It holds the stick straight toward where you want to go, or along a route from Worlds when something is in between. If you get less than 20 cm further in a second, it stops and says you are stuck, and that is worth reporting. Where Worlds knows no way, such as over a cliff or under water, it says so and you steer by hand. On land wider than one grid the game says which way a long walk goes (`Going.Far`), and Worlds finds the way there. `go north 40` goes 40 m, looking again on the way, so it doesn't matter that you see less far from where you start. It ends sooner only where something stands before you or the floor ends, and says so. `go north` alone goes up to 100 m.
- **Names are given on first sight, and stay.** The first wolf you see is `wolf-1` all game, also after a save, whoever else comes into view. So a number never tells you how many there are that you haven't seen. The keeper and the inn's door have names of their own. Only a thing that goes before your eyes, such as a bag you pick up, is forgotten, and the next bag may get its number. When a word fits several in view, the one that is meant is the only one near enough for what you ask. If there isn't just one, you are asked which. A house with a number of its own is called by it: `go shop 7`.
- **A refusal costs nothing, and says why and of which kind.** The kinds are: no such command, nothing here by that name, which one do you mean, too far away, against the rules, not ready yet, and a question is waiting. The first three are faults of the words, and the rest belong to the game.
- **Some actions are left out on purpose,** such as the volume. They are on a written list, so nothing is missing by accident.
- **Some things are aimed at a spot without a name,** such as digging, placing a wall or finding a hold to climb. Words are clumsy for those. Crossroads has none yet, so this page doesn't settle it.

## Being told

- **Only what the player could see or hear.** Nobody is listed through a wall. One piece of code answers that, and it is built first, because knowing when to stop depends on it too. Worlds checks the line of sight, and each game says what else hides things, such as darkness or leaves, how far one can see, and what one sees through although it stops one's feet, such as a fence.
- **You see all round you,** because turning round takes no time, and the words say what is behind you. A game can hide what is behind you if it wants to. Whether you saw something is settled in the moment it happens, so nobody can look back later at what went on behind them.
- **What you only hear has no name.** "You hear a blow, 12 m to the north", and not whose it was. When you see one side of a fight, the other is "someone". The game says only what happened, to whom and by whom. The sentence is made last, from what you know of that, so it can't say more.
- **Where things are, in a way you can walk by:** "wolf-1, ahead to the left, 8 m, north-east". The map from above shows only ground you have seen, a metre to each mark, and a wall is on it however thin it is. In Tales nothing helped models explore as much as that map.
- **What you can do with what is near:** "keeper: 0.8 m, ahead, north-east [strike, shoot, search, invite]". Nothing is offered that would be refused. `use` and `deal` go with everything, so they aren't repeated each time. `deal with keeper` also lists what can't be done now, and why.
- **What is under way.** For yourself, how long until you can act again. For others only what shows: a wolf has been drawing back to leap for a third of a second, but not when it will.
- **What happened, once each, in order and numbered,** with the time, who did it and why. "Your arrow hit the counter" matters as much as a hit. In Dagger, testers have taken old news for new.
- **What really happened, and not what was meant to.** Wandering says a storm cost you three health even while you can't be hurt.
- **What is so, and not what it suggests.** That you can hit someone doesn't mean they are an enemy, and a door in front of you may be locked. Testers have been misled by both.
- **"Not known yet" is an answer of its own.** A floor that hasn't loaded isn't a missing floor.

**Every answer has two parts, in words or as data:** what came of this command, and how things are now. A model can then forget old answers and still know where it stands. With many things in view, the words tell of the ten nearest and of every enemy, and name the rest; `look` tells of all. Both forms are there from the first day, and the words are made from the data.

## Time

**The world waits,** as [time](time.md#does-the-world-move) describes. While a model thinks, nothing moves. An action takes the time it takes, that time passes by itself, and the world waits again. So a slow player loses nothing, and nobody has to stop and start the game.

A command that goes on for a while, such as `go` or `wait`, stops early when **something new** happens: someone hostile comes into view, an attack on you begins, you are hurt, someone comes within reach, or a question opens. The answer says how long it took and why it stopped. A blow of your own is never cut short: there is nothing else you could do until it is over.

- **What was there already doesn't stop you again.** Tales got this wrong at first. With a wolf in view, every step was cut short, and models spent forty turns on a few metres. An enemy is new again once they have been out of view for more than five seconds. Someone you walk up to, or who is with you, doesn't come within reach.
- **No command runs longer than half a minute of play** without asking again, unless you say so. Otherwise one long walk can be the death of you.
- **No time passes while something loads.** The answer comes when the world is ready, and never after some number of steps.

A fight in words says nothing about whether the fight is too fast for a person.

## Again, exactly

**Every game writes itself down:** the scene, the seed, the versions and each command. That file is a script, and playing it gives the same game again. Each command is in the file before it is played, so when a game breaks, the last line is what broke it.

- **A script can say what should be true:** `expect folk-3 hurt`, `expect hour 15`, `expect not wolf-1`, `expect told guard goes down`, `expect came stuck`. That turns a bug report into a test. Only what the player knows can be expected.
- **It keeps your notes and marks,** and refused commands only as comments.
- **It says how long something went on, if you ended it.** In the window you can type the next thing while you still walk. The script then has `within 0.617 go north 3`, which stops there again. You can type that yourself too.
- **It says what it can't repeat.** Where someone played with the keys there is `! by hand 0.5`, with the seconds it took. If they left the world running or waiting where it did the other before, that is said after it and is done again. Where a developer command was given there is `! developer` and the command. Whoever plays the script is told, and what comes out differently after that isn't held against it, until a scene begins afresh.
- **It can be left and gone on with** anywhere, also in the middle of a fight, and the rest comes out the same as without stopping. The script is the save for that: it plays itself up to there, [much faster than real time](#what-it-should-cost).
- **The game's own save** keeps blows, casts, held-ready spells, kept-up casts, shots in the air, and whose turn it is, so a fight goes on across `reload`. `reload` still reports if anything in a scene isn't kept by its save.
- **So dice go by something that is saved,** such as this wolf's fourteenth bite, and never by how many steps have run. Otherwise one more step of waiting changes every roll after it. Each question has a roll of its own, whether it hits and how much, so a die added later doesn't change the others.
- **It never goes another way in silence.** Every ten commands, and when it is left, a game adds a short fingerprint of the whole world to its script. If the world comes out another one when the script is played again, you are told between which commands. With `--marks` there is a fingerprint after every command, and that finds the very one.
- **It is promised on one version and one kind of machine.** A script of another version says so when it is opened. It may go differently, and its `expect` lines say whether that matters.

**Aim for machine-speed independence.** Keep step lengths fixed, ration slow work by count rather than milliseconds, and bring background work in at predictable moments so replays and scripts stay reproducible across runs. Worlds and Crossroads follow this today.

**That goes for a fire near you too,** as in the scenes `houses` and `letter`. The Engine burns it cube by cube and beside the game, but only for as long as the game's own steps say. While the world waits it waits as well, and in a quick game it burns as fast as the game goes. So a script can light a house, stand beside it and `expect` what comes of it. After `reload` it burns on much as it would have, but not cube for cube: the Engine keeps how far each cube is and draws new chances. A game that has such a fire makes it with `FireStepping.Product` and calls `engine.Fire.Step` once in each of its steps, and always for as long as the step is. The fire goes by tenths of a second, and what a step has left over when a tenth ends goes with the next one. So any length does, and the game doesn't wait for the fire as long as the Engine keeps up with it. Crossroads takes exactly `1.0 / 60`, so that each sixth step ends a tenth.

If you ask for it, a game also keeps a fuller log for later study: each time what was known, what was on offer, what was chosen and what came of it. It has one line of data for each command.

## Two ways to run it

| | Quick | Watched |
| --- | --- | --- |
| What runs | The scene and the Engine, in one small program | The real game, in its window |
| For | Scripts, tests and small models | You, looking on or typing |
| Speed | As fast as it goes | As fast as you like to watch |
| Graphics card | No | Yes |

They take the same commands, and a test types every one of them in both and compares the answers. A script from a quick game can be played in the window, going fast to the moment that matters and then slowly. That moment is the last mark, unless you name another or a line. It goes slowly from the command before the mark on, because you mark something after you have seen it. **At each mark it rests for a picture,** so a model that plays without seeing can still show you where to look. It also rests at anything that isn't as the script says, until you let it go on. `scripts/play.sh watch` takes a picture there too, and lets it go on by itself. The pictures show the world, without the words and buttons on the page.

A script begins with a world that waits, as every quick game does, whatever you had chosen in the window. While it plays, nothing moves between its lines.

Going fast is several ordinary steps where there would be one. So a script ends the same at any pace, and on a slow machine too.

A quick game stays open between commands and closes itself after a quarter of an hour alone.

## The line in the window

In Crossroads there is **one scrolling text and input panel at the lower left** (`TextLog` + `WordsPage` + `words-console.ts`), always present during play and working **without `--live-debug`**. Speech, what happened, deeds, refusals, short notices, and typed commands with their answers all flow through this one panel.

- **Quiet during play, scrollable whenever you want:** while you walk or fight with pointer lock, the panel is compact and lets mouse clicks pass straight through (`pointer-events: none`), fades and shrinks after a quiet spell (respecting reduced motion), dims older lines so the newest stand out, and wakes as soon as something new arrives. When the pointer is free (such as during a conversation) you can scroll it with the mouse; with the keyboard `PageUp`/`PageDown` scroll it, and on a controller you can open it from `"Text log"` under `"More"` on the command ring (and scroll it with D-pad/triggers/stick, or `LT`/`RT` while talking).
- **Out of the way of a screen:** while a pack, chest, journal, map, menu or the command ring is open, or something loads, the resting log is out of sight, since in a small window it would lie on their buttons. It comes back when they shut, showing what came meanwhile. A conversation keeps it, because the answers stand there. The opened typing line is never put away like this: in Crossroads the screens make room for it instead, and come back when it closes. The page says it with `setCovered(true)`; a game that has room beside its screens leaves that out.
- **Clear without colour alone:** every kind of line carries a non-colour cue (speaker prefix or `«` with left border for speech, `•` for deeds, `!` for refusals, `—` for notices, `>` for typed lines, `↳` for answers, `[script]` for scripts, `[dev]` for developer commands). A game can leave out kinds it does not want (`TextLog.Omit`, `leaveOut` on the page).
- **History and saving:** `TextLog` keeps the newest 300 lines by default (`TextLog(int kept = 300)`), is transient by default rather than saved (with `Read()` and `Restore(...)` for games that choose to save it), and omits developer lines by default so ordinary play stays clean.
- **Typing without `--live-debug`:** `/` (or clicking "Type (/)", or `"Text log"` on the command ring) expands the panel with the input line, live completions, command history, and time buttons, driven directly by the Engine's projection and `worlds.words` intent. Escape, controller `B`, or `/` collapses it back to the quiet lower-left feed without opening the options menu. `--live-debug` is only needed for developer commands (which work in the same line and are marked `[dev]` when `--live-debug` is active) and for driving the window from outside (`scripts/play.sh`).

From top to bottom when expanded it shows the scrolling text feed, the buttons for time, completions that fit what you are typing, and the input line itself.

It replaces the separate old consoles in both games:

- **Everything in one panel:** speech, happenings, player actions, and (when `--live-debug` is running) developer commands, clearly marked. A script in which a developer command was used says so, because it is no longer a player's game.
- **It helps you type:** it offers whole lines that fit here, with the names of things you can see, and says why something would be refused.
- **What it offers gives nothing away.** Only what you have noticed is in it. For someone you saw before it can say "You don't see wolf-2 now".
- **What happened runs in the same feed,** in the same words a tester reads, so earlier answers and events stay available to scroll back and compare.
- **Time is at hand:** run or wait, one step, half a second, until ready. Opening the typing line makes the world wait, unless you say otherwise. Closing it gives you back what you had before. Neither moves the world.
- **Between two lines nothing moves at all,** not even an arrow in the air, as in the quick way. Otherwise the script would come out differently each time. So a swing of yours stands still when you open the line, and goes on with the next thing you type or when you close it.
- **While you type, no key reaches the game.** A key you held when you opened it is let go, and one you hold when you close it does nothing until you press it again. You can also click into the game and leave the panel expanded. Then the keys are the game's again, and the key that opened the line brings you back to it.
- **Typing something new ends what goes on,** as soon as you can do anything else, so never in the middle of a blow. `look`, `map` and `help` disturb nothing, and an empty line only stops.
- **Each game picks its look and filters.** Worlds supplies `TextLog`, `WordsPage` and `words-console.ts`; a game says which key opens the line, what its lines about time are, which kinds to omit, and how it gives the keys back.

What happens to it when the game does something else:

| | The line | A script that plays |
| --- | --- | --- |
| Something loads | No time passes, and what you typed goes on afterwards | The same |
| Another scene begins by a key or a tool | It stays open. What you typed ends, and says why | It ends, and says at which line |
| You die | It stays open, and the world stands. You can look, and `start`, `restart` and `reload`. Anything else is refused with the reason | It rests at the first thing that can't be done |
| You type something, or give a developer command | | It ends, and says at which line. `look`, `map` and `help` don't end it |

**Whoever types from outside gets no developer commands,** unless whoever opened the window for them asked for it with `--developer`. In a script that is played they are only told, never given.

Developer commands stay out of a blind game, above all the ones that put you somewhere. They can make trouble that play never could. The ones for every game are on [their own page](developer-tools.md), beginning with overlays.

## Keys in words

`help` says after each action which keys and buttons it has. `keys` lists them all and changes them, by the same rules as the [options menu](screens.md#the-options-menu). It takes no time and leaves the world as it is.

| You type | What it does |
| --- | --- |
| `keys`, `keys strike` | Says which keys and buttons everything has, or this one |
| `keys strike m`, `keys strike mouse-back`, `keys strike button-3` | Gives it that key, mouse button or controller button in place of the one it had |
| `keys strike also m`, `keys strike not m` | Gives it a second key, or takes one away |
| `keys strike t take`, `keys strike t swap` | Takes a key that something else has, or swaps the two. Without that word nothing changes, and you read who has it. A swap works only if there is a key to give in return, and the other can have it |
| `keys crouch hold`, `keys crouch switch` | Whether you hold the key, or press it once and once again |
| `keys strike reset`, `keys reset` | Puts back what the game began with, for this one or for everything |
| `keys strike reset others` | If you have given one of its keys to something else, nothing changes without this word. With it, the other one goes back too |

What you change in the window stays on your machine, as it does from the menu. A quick game and a script begin with the game's own keys.

## What words can't tell you

- How it looks: light, movement, a hand through a wall, someone sliding instead of walking.
- How it sounds, and how it feels to aim, dodge and be hit.
- Whether the screens work. Trading can be done in words, but not whether the button is in the right place.

The Engine's playtest tools stay for all of that. By the feature list, about two thirds of the 210 features could be played in words. That is a guess from their names.

## Who owns what

- **The Engine:** pressing keys, holding time still, pictures, the console, and running without a window. All of this exists.
- **Worlds:** the list of actions, `go`, what you can see, describing actors and containers and places, what just happened, and scripts.
- **Each game:** its own actions, its words, and what its player is allowed to know.

## What each game would change

When a game adopts typed play or agent-native QA:

- **Dagger** has most of the list already, in two halves: one for its screens and one for keys and the controller. It runs whole sessions without a window in its tests, but none yet with real sight and real dice together. Nothing in it tells what only the player can see. Its fights probably roll differently after loading, because their dice go by steps.
- **Wandering** is much further away, and would start with the watched way. Its world stands still when nobody watches. Some of what happens depends on how busy the machine is, or on whether a body has been drawn. Its actions are in four places. The quick way would be a large job, and may not be worth it for the whole game.

## What Crossroads has to show

- **Nothing is missing.** A test goes through every key and every typed action, and fails if one has no partner and isn't on the list of those left out.
- **Same result either way.** The same moves by key and by word end the same.
- **Every scene can be played,** all seven, and each has one script in the default check.
- **The same script twice** ends the same, also when it is left in the middle of a fight and gone on with.
- **No peeking.** Someone behind a wall isn't mentioned until they come out.
- **Stopping.** `go` stops when a wolf first comes into view and when it bites, but not because it is still there.
- **Getting stuck** is noticed and said within a second or so of play.
- **Quick and watched agree.** A script from one ends the same in the other, and also on a machine made slow on purpose. Whatever can be typed in one can be typed in the other.
- **The line stays out of the way.** While you type no key reaches the game, none stays held afterwards, and opening and closing it moves nothing.
- **Blind play.** A small model plays each scene without help. What confused it is fixed in the words, not in its instructions.

## What it should cost

- The first answer comes within a second, and the raid runs at least twenty times faster than real time with eight games running. With some of the machine free, the first answer took 0.6 to 0.7 seconds and a later one 0.1, and eight raids at once ran about 35 times faster than real time in their first half minute and 45 to 50 times over two minutes. With about six programs waiting for each processor, the first answer took one to five seconds, and eight raids ran 8 to 13 times faster.
- To go on from a script costs less than a second for a minute of play in the village, and about one for a minute of the raid, so an hour in the village is well under a minute of waiting. With about six programs waiting for each processor it was two to three seconds for a minute, and up to fourteen for the first half minute of the raid. Nights cost next to nothing.
- A look round costs a tenth of a millisecond with a hundred people and things about. It is limited by a count, two lines of sight for each, and never by time.
- Nothing in an ordinary game when nobody is reading. A game that has the console and keeps it closed does no more work for it.

## Left out

- Understanding free sentences. Commands are a short fixed list.
- Judging how hard a fight is, or making a model aim badly on purpose.
- Tales' larger tools for running many models, notebooks and scores. They can come later if the simple version earns it.

## Agent-native QA loop (two channels)

See [agent-qa.md](agent-qa.md) for the dedicated trainer-ready guide covering exact schemas and JSON examples, command grammar, built-in and custom oracles, repro replay, training guidance, and Crossroads walkthroughs.

When an AI agent or automated harness plays a scene through `RustyWorlds.Playing`, Worlds splits what the player sees from what the test runner checks into two strictly separate channels:

- **Channel 1 — Player-blind observation & action (`AgentSession`, `Observation`, `RequestStatus`):**
  - `AgentSession.Observe()` captures one concise, JSON-serializable `Observation` snapshot (`AnswerWords.Json` / `Observation.ToJson()`): current scene, elapsed time, facing, input focus (`FocusState`: `World`, `Screen`, `Modal`, or `Loading`), player facts, visible and remembered things (`Sees`, `Knows`), secondhand reports or tracks with age and source (`Reported.From(SightingRecord, ...)` / `Reported.From(Learned, ...)`), available and refused actions with stable player-known targets (`AvailableAction`), active holds (`ActiveHolds`), and numbered events noticed since the previous acknowledged observation (`Changes`).
  - Observing spends **zero game time** and **never drops unread events** (`Peek()` and `ObserveSince(cursor)` read non-destructively; `Act(...)` keeps unread events intact until `Observe()` or `Acknowledge(...)`).
  - `AgentSession.Status(requestId)` answers "what became of request X?" (`Unknown`, `Pending`, `InProgress`, `Completed`, `Refused`, `CutShort`) at zero game time, and re-submitting the same `requestId` for the same command returns the cached result without double-executing.
  - Strictly player-blind: never exposes hidden moving parties, unforecast weather, objects behind walls, internal IDs, or NPC/guard beliefs — not even in offered verbs or refusal text.
- **Channel 2 — Test-runner truth, continuous invariant oracles & repros (`QaRunner`, `QaTruth`, `QaOracles`, `QaRepro`):**
  - `QaRunner` wraps a Channel 1 `AgentSession` (`runner.Agent`, safe to hand to an agent) alongside separate runner-only ground truth (`QaTruth`, with helpers `ReadStock`, `ReadCarrying`, `ReadActors`, `ReadWitnesses`) that Channel 1 never sees.
  - Continuous per-step invariant oracles (`QaOracles.Standard(...)` or individual oracles):
    - `QaOracles.ItemConservation`: catches duplicated or vanished items across containers without an explicit `QaStockCause` (and optional `Histories` `Became.Lost` entries).
    - `QaOracles.NoOrphanedCarryingBodies`: catches held objects whose carrier left/disappeared, `Carrying` bodies whose world thing vanished, airborne/settling entries without a live physics body, or non-finite poses.
    - `QaOracles.NoStuckOrOutOfPlaceActors`: catches stuck walking (`GoingState.Stuck`), stuck/out-of-place actors, missing places, and non-finite coordinates.
    - `QaOracles.NoSilentRefusals`: catches blank refusal reasons and non-aside, non-plain commands silently swallowed with zero elapsed time, zero world change, zero events, and no outcome.
  - `QaRunner.CaptureRepro()` records build/version/seed/starting state, command log, world fingerprints, per-step observations, and the first violation or diff into a JSON-serializable `QaRepro` (with `ToScript()` export and `QaRunner.Replay(...)` first-diff comparison) so a short failing QA run promotes directly into a named regression test.
  - Works identically against lightweight synthetic fixtures (`YardGame`) and full Crossroads scenes (`street`, `wagon`).

## Design direction

1. **Agent-native playtesting is welcome in the dev/QA loop.** Keep the fast default push check (`check.sh`) deterministic and script-only, while allowing agent QA testers and models to play scenes on demand or in dedicated QA runs so the dev loop doesn't have to wait on manual playtesting.
2. **You can type in the window too,** in a debug console that shares the same command surface.
3. **The world waits for whoever is playing,** and lets an action's own time pass by itself. See [time](time.md#does-the-world-move).
4. **Crossroads is the proving ground** for both the quick headless runner and the in-window console; games can adopt either piece when useful.
