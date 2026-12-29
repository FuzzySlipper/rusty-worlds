# Feature list

Every feature of Rusty Dagger and Rusty Wandering, listed once, with where each
game stands and whether it is meant to move to Rusty Worlds. Asset Studio shows
it on the project's **Features** page; these files are what that page reads.

One file per feature: `planning/features/<id>.json`, where `<id>` is the file
name. `node planning/check.mjs` checks them all.

## What counts as one feature

One thing a player or a designer would name, small enough that "should this move
to Worlds?" has a single answer. "RPG system" is too big. "Skills that improve
through use" is right. "The skill gain formula's rounding" is too small.

A feature that both games have, in whatever form and under whatever name, is one
file. How they differ goes inside it.

## Fields

| Field | Holds |
| --- | --- |
| `id`, `title` | The file name, and a short plain name |
| `area` | One of the areas in `planning/areas.json` |
| `summary` | One sentence for the overview |
| `about` | What the feature is and what it does for the player, in a paragraph or two |
| `games.dagger`, `games.wandering` | Original pair on the overview |
| `games.chaos` | Optional third game on the feature page. Omit if it has not been checked |
| `compare` | How the two differ where it matters for sharing. Leave out if only one has it |
| `worlds.plan` | `planned`, `candidate`, `stays`, `engine` |
| `worlds.marked` | The date Patch ticked it to move on the page. Take it out once `reason` has been rewritten to match |
| `worlds.piece` | The piece it was sorted into, from `planning/pieces.json` |
| `worlds.core` | What Worlds would have of it, in a sentence or two: the common part both games branch out from |
| `worlds.question` | What Patch has to decide first. Take it out once it is answered and `reason` says so |
| `worlds.said` | What Patch wrote about it on the page, in his own words. Only the page changes it |
| `worlds.design` | The page in `docs` that says how Worlds does it, when it has a design of its own |
| `worlds.reason` | Why |
| `worlds.startFrom` | `dagger`, `wandering` or `both`: whose version is the better start. `neither`: Worlds makes it new, which the page shows under "Made new". Leave out for `stays` and `engine` |
| `worlds.needs` | Ids of other features that would have to move first |
| `worlds.tasks` | Den task numbers for the move |
| `worlds.release` | The first Worlds release that has it |
| `worlds.notes` | Anything worth knowing about the move that Den's tasks don't say |

For each game, including Chaos when present, `state` describes what works in the
game. Set `usesWorlds` only when the game's actual caller uses the shared part
and the old implementation is gone. Describe a partial switch in `how` and
`gaps`. An Engine service, a link to the package or a Crossroads trial alone
doesn't establish adoption. Record the first release of the common part and
distinguish later additions and missing work in `worlds.notes`.

| Field | Holds |
| --- | --- |
| `state` | `yes`: works today. `partly`: some of it does. `planned`: not there, but a task or the game's design has it. `no`: not there and nothing plans it. `unwanted`: left out on purpose |
| `how` | How it works there, or why it is absent |
| `gaps` | What is missing or known to be wrong |
| `code` | The main files, from the repository root |
| `tasks` | Den task numbers that matter to it |
| `usesWorlds` | `true` once the game runs the Worlds version and its own copy is gone |
| `checked` | The commit it was read at |

## What the plans mean

- **planned:** Patch wants it in Worlds. That is not yet a go-ahead to build it:
  that comes with its Den task.
- **candidate:** worth moving in someone's judgement. Nobody has decided.
- **stays:** belongs to the game.
- **engine:** belongs in Rusty Engine.

Only Patch turns a candidate into a plan. [order.md](order.md) proposes what to move first and
what happens when the games disagree.

## Progress is not kept here

How far a move has got comes from its Den tasks, which the page reads each time
it opens. Don't write "in progress" or "nearly done" in these files: it would be
wrong within a day.
