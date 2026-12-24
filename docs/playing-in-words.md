# Playing in words

A proposal from the Worlds lead, 2026-12-24, for Patch and both game leads to read. Nothing here is built, and neither game changes until Patch agrees. Questions for him are at [the end](#for-patch-to-decide).

**The idea:** anything you can do in Crossroads can also be done by typing, and anything you need to know can be read. No window is open and no graphics card is used. A script can then test the game, and a small model can play it and say what's wrong. Rusty Tales works this way already.

It is a pair of hands and a pair of eyes, not a second game. The body walks, blows land and people react by the same rules, on the same Engine.

## Why

- **It finds what tests don't.** A small model played a rough version of the village blind for three minutes. It found that a villager shot from ten metres away just stands there. The tests, the review and the Worlds lead watching it had all missed that.
- **It is quick.** On a busy machine, eight games at once each ran more than twenty times faster than real time.
- **A fault comes with its proof.** The same commands gave the same story again, so the list of commands is the bug report.
- **It needs nothing scarce.** Sessions take turns on the graphics card, and this doesn't use it.

## Doing

**There is one list of actions.** Each has a name, what it is done to, and whether you can do it now. A key, a controller button, a typed word, a test and a button on a screen all ask for the same action. This is the first use of the named actions in [the order of work](../planning/order.md).

| You type | What happens |
| --- | --- |
| `look` | Says where you are, who and what you can see, and what you can do |
| `go keeper`, `go north 10` | Walks your real body there, finding the way round walls |
| `strike`, `shoot wolf-1` | Turns to them and attacks. Whether it lands is up to the rules |
| `deal`, `take apple 3`, `rest 6` | The scene's own actions, by the same names the screen shows |
| `wait 5` | Lets time pass |
| `hold forward 0.5`, `turn 30` | The plain controls, for testing the controls themselves |

- **`go` only steers.** It asks Worlds for a route and holds the stick that way. If the route says yes and the body gets stuck, that is worth reporting.
- **You can go only to what you have seen.** Asking for someone you don't know about is refused.
- **A refusal says why, and costs nothing.** "The keeper is 4 m away, too far to talk to" takes no time and changes nothing.

## Being told

- **Only what the player could see or hear.** Nobody is listed through a wall. Developer commands stay out of a blind game.
- **What happened, once each and in order,** with the time, who did it and why. "Your arrow hit the counter" matters as much as a hit.
- **What changed about you:** health, what you carry, who is with you, how long until you can get up.
- **Short by default.** You ask for more about one thing by name. The same facts can be had as data, for scripts.

The game keeps facts, and the words are made from them. A scene adds what is its own, and anything built from actors, containers, time or places can already be described.

## Time

**The game stands still between commands.** Each command runs until it is done, or until something wants you: you are hurt, someone hostile comes into view, you go down, or you can't get further. The answer says how long it took and why it stopped. This is the same stopping partway as in [time](time.md).

So a slow player isn't punished. It also means that a fight in words says nothing about whether the fight is too fast for a person.

## Again, exactly

**Every game writes itself down:** the scene, the seed, the versions and each command. That file is a script, and playing it gives the same game again.

- **A script can say what should be true:** `expect folk-3 hurt`, `expect hour 15`. That turns a bug report into a test.
- **It can be saved and gone on with** in the middle, and the rest must come out the same as without saving.
- **It is promised on one version and one kind of machine.** After a change a script may go differently, and its `expect` lines say whether that matters.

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

The Engine's playtest tools stay for all of that. By the feature list, about three quarters of the 210 features could be played in words. That is a guess from their names.

## Who owns what

- **The Engine:** pressing keys, holding time still, pictures, and running without a window. All of this exists.
- **Worlds:** the list of actions, `go`, describing actors and containers and places, what just happened, and scripts.
- **Each game:** its own actions, its words, and what its player is allowed to know.

## What each game would change

Nothing now. Later, and only with Patch's yes:

- **Dagger** already runs whole sessions without a window in some tests, and has about 130 developer commands. Its actions would need names, and its screens would ask for those.
- **Wandering** has more than 330 developer commands, and tests parts of itself without a window. Whether the whole game can run that way isn't known.

## What Crossroads has to show

- **Nothing is missing.** A test goes through every key and every typed action, and fails if one has no partner.
- **Same result either way.** The same moves by key and by word end the same.
- **Every scene can be played,** all seven, and each has one script in the default check.
- **The same script twice** ends the same, also when saved and loaded in the middle.
- **No peeking.** Someone behind a wall isn't mentioned until they come out.
- **Stopping.** `go` stops when a wolf bites, and says so.
- **Quick and watched agree.** A script from one ends the same in the other.
- **Blind play.** A small model plays each scene without help. What confused it is fixed in the words, not in its instructions.

## What it should cost

- The first answer within a second, and the raid at least twenty times faster than real time with eight games running. The rough version did both.
- Nothing in an ordinary game when nobody is reading: no memory used in a step, as now.

## Left out

- Understanding free sentences. Commands are a short fixed list.
- Judging how hard a fight is, or making a model aim badly on purpose.
- Tales' larger tools for running many models, notebooks and scores. They can come later if the simple version earns it.

## For Patch to decide

1. **When should small models play?** Suggested: when a scene is finished, before a release, and when someone asks. Not after every change, because each run costs tokens and someone has to read the report. Scripts run every time.
2. **Should you be able to type in the window too?** Suggested: yes, a line you open with a key, as in Tales. It is the same list, so it costs little, and you can try what a tester reports.
