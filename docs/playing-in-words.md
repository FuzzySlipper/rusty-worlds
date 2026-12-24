# Playing in words

A proposal from the Worlds lead, 2026-12-24, for Patch and both game leads to read. What both leads found is worked in. Nothing here is built, and neither game changes until Patch agrees. Questions for him are at [the end](#for-patch-to-decide).

**The idea:** anything you can do in Crossroads can also be done by typing, and anything you need to know can be read. No window is open and no graphics card is used. A script can then test the game, and a small model can play it and say what's wrong. Rusty Tales works this way already.

It is a pair of hands and eyes, not a second game. Everything goes by the same rules, on the same Engine.

## Why

- **It finds what tests don't.** A small model played a rough version of the village blind for three minutes. It found that a villager shot from ten metres away just stands there. The tests, the review and the Worlds lead watching it had all missed that.
- **It is quick.** On a busy machine, eight games at once each ran more than twenty times faster than real time.
- **A fault comes with its proof.** The same commands gave the same story again, so the list of commands is the bug report.
- **It needs nothing scarce.** Sessions have to take turns on the graphics card.

## Doing

**There is one list of actions.** Each has a name and what it is done to. A key, a controller button, a typed word, a test and a button on a screen all ask for the same action. This is the first use of the named actions in [the order of work](../planning/order.md). It has to be one list, and not two that agree: Wandering's typed attack says it does what the key does, but skips the weapon in your hand and its timing.

| You type | What happens |
| --- | --- |
| `look` | Says where you are, who and what you can see, and what you can do |
| `go keeper`, `go north 10` | Walks your real body there, finding the way round walls |
| `strike`, `shoot wolf-1` | Turns to them and attacks. Whether it lands is up to the rules |
| `deal`, `take apple 3`, `rest 6` | The scene's own actions, by the same names the screen shows |
| `wait 5` | Lets time pass |
| `hold forward 0.5`, `turn 30` | The plain controls, for testing the controls themselves |

- **`go` only steers.** It asks Worlds for a route and holds the stick that way. If the route says yes and the body gets stuck, that is worth reporting. Where Worlds knows no way, such as over a cliff or under water, it says so and you steer by hand.
- **Some things are aimed at a spot without a name,** such as digging, placing a wall or finding a hold to climb. Words are clumsy for those. Crossroads has none yet, so this page doesn't settle it.
- **You can go only to what you have seen.** Asking for someone you don't know about is refused.
- **What is on offer is listed.** If the keeper asks you to choose, `look` shows the choices, and you type one of those.
- **A refusal says why, and costs nothing.** "The keeper is 4 m away, too far to talk to" takes no time and changes nothing. Before you try, whether something will work is only a good guess.
- **Some actions are left out on purpose,** such as the volume. They are on a written list, so nothing is missing by accident.

## Being told

- **Only what the player could see or hear.** Nobody is listed through a wall. One piece of code answers that, and it is built first, because knowing when to stop depends on it too. Worlds checks the line of sight, and each game adds what else hides things: darkness, fog, leaves.
- **What happened, once each, in order and numbered,** with the time, who did it and why. "Your arrow hit the counter" matters as much as a hit. In Dagger, testers have taken old news for new.
- **What really happened, and not what was meant to.** Wandering says a storm cost you three health even while you can't be hurt.
- **What is so, and not what it suggests.** That you can hit someone doesn't mean they are an enemy, and a door in front of you may be locked. Testers have been misled by both.
- **"Not known yet" is an answer of its own.** A floor that hasn't loaded isn't a missing floor.
- **What changed about you:** health, what you carry, who is with you, how long until you can get up.
- **Short by default.** You ask for more about one thing by name. The same facts can be had as data, for scripts.

Developer commands stay out of a blind game, above all the ones that put you somewhere. They can make trouble that play never could.

The game keeps facts, and the words are made from them. A scene adds what is its own, and anything built from actors, containers, time or places can already be described.

## Time

**The game stands still between commands.** Each command runs until it is done, or until something wants you: you are hurt, someone hostile comes into view, you go down, or you can't get further. The answer says how long it took and why it stopped. This is the same stopping partway as in [time](time.md).

So a slow player isn't punished. It also means that a fight in words says nothing about whether the fight is too fast for a person.

**No time passes while something loads.** The answer comes when the world is ready, and never after some number of steps.

## Again, exactly

**Every game writes itself down:** the scene, the seed, the versions and each command. That file is a script, and playing it gives the same game again.

- **A script can say what should be true:** `expect folk-3 hurt`, `expect hour 15`. That turns a bug report into a test.
- **It can be saved and gone on with** in the middle, also in the middle of a fight, and the rest must come out the same as without saving.
- **So dice go by something that is saved,** such as this wolf's fourteenth bite, and never by how many steps have run. Otherwise one more step of waiting changes every roll after it.
- **It is promised on one version and one kind of machine.** After a change a script may go differently, and its `expect` lines say whether that matters.

**So nothing may depend on how fast the machine is, or on whether anyone is watching.** Slow work is rationed by how much of it there is, never by milliseconds. Work done on the side comes in at a fixed moment, and waits if it isn't ready. This would be a rule for everything in Worlds. Its code keeps to it today.

## Two ways to run it

| | Quick | Watched |
| --- | --- | --- |
| What runs | The scene and the Engine, in one small program | The real game, in its window |
| For | Scripts, tests and small models | You, looking on or typing |
| Speed | As fast as it goes | As fast as you like to watch |
| Graphics card | No | Yes |

They take the same commands. A script from a quick game can be played in the window, going fast to the moment that matters and then slowly, with pictures.

A quick game stays open between commands and closes itself when left alone.

## What words can't tell you

- How it looks: light, movement, a hand through a wall, someone sliding instead of walking.
- How it sounds, and how it feels to aim, dodge and be hit.
- Whether the screens work. Trading can be done in words, but not whether the button is in the right place.

The Engine's playtest tools stay for all of that. By the feature list, about two thirds of the 210 features could be played in words. That is a guess from their names.

## Who owns what

- **The Engine:** pressing keys, holding time still, pictures, and running without a window. All of this exists.
- **Worlds:** the list of actions, `go`, describing actors and containers and places, what just happened, and scripts.
- **Each game:** its own actions, its words, and what its player is allowed to know.

## What each game would change

Nothing now. Later, and only with Patch's yes:

- **Dagger** has most of the list already, in two halves: one for its screens and one for keys and the controller. It runs whole sessions without a window in its tests, but none yet with real sight and real dice together. Nothing in it tells what only the player can see. Its fights probably roll differently after loading, because their dice go by steps.
- **Wandering** is much further away, and would start with the watched way. Its world stands still when nobody watches. Some of what happens depends on how busy the machine is, or on whether a body has been drawn. Its actions are in four places. The quick way would be a large job, and may not be worth it for the whole game.

## What Crossroads has to show

- **Nothing is missing.** A test goes through every key and every typed action, and fails if one has no partner and isn't on the list of those left out.
- **Same result either way.** The same moves by key and by word end the same.
- **Every scene can be played,** all seven, and each has one script in the default check.
- **The same script twice** ends the same, also when saved and loaded in the middle of a fight.
- **No peeking.** Someone behind a wall isn't mentioned until they come out.
- **Stopping.** `go` stops when a wolf bites, and says so.
- **Quick and watched agree.** A script from one ends the same in the other, and also on a machine made slow on purpose.
- **Blind play.** A small model plays each scene without help. What confused it is fixed in the words, not in its instructions.

## What it should cost

- The first answer comes within a second, and the raid runs at least twenty times faster than real time with eight games running. The rough version did both.
- Nothing in an ordinary game when nobody is reading.

## Left out

- Understanding free sentences. Commands are a short fixed list.
- Judging how hard a fight is, or making a model aim badly on purpose.
- Tales' larger tools for running many models, notebooks and scores. They can come later if the simple version earns it.

## For Patch to decide

1. **When should small models play?** Suggested: when a scene is finished, before a release, and when someone asks. Not after every change, because each run costs tokens and someone has to read the report. Scripts run every time.
2. **Should you be able to type in the window too?** Suggested: yes, a line you open with a key, as in Tales. It is the same list, so it costs little, and you can try what a tester reports.
