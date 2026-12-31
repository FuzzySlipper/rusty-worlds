# Tools for whoever makes the game

Patch asked for this on 2026-12-26: the most useful developer tools of both games, in Worlds, so that every game has them. Crossroads tries them first, and neither game changes yet.

There are several and a menu for them, and a game can take each by itself.

| | What it is for |
| --- | --- |
| [The menu](#the-menu) | Pages of buttons, boxes and lists for all of these, and for whatever a scene has to try out |
| [Overlays](#overlays) | Drawing what is normally hidden over the game |
| [Why a blow missed](#why-a-blow-missed) | What kept each blow and shot from landing, and by how much, drawn where it happened |
| [Jumping about](#jumping-about) | Going to a person or a place, and putting somebody somewhere |
| [Inspecting anyone](#inspecting-anyone) | One answer to who this is, what they are doing and why |
| [Following somebody](#following-somebody) | The view stays behind somebody, and tells each time they decide otherwise |
| [Time speeds](#time-speeds) | The world at up to sixty times its pace, and one step at a time |
| [Slow moments](#slow-moments) | What made the game slow, and which part of it |
| [What became of it](#what-became-of-it) | Everything that has happened to a thing that is followed |
| [Who got stuck](#who-got-stuck) | Where the crowd got somebody no further, so that they went on alone |

All of them are developer commands. You click them in the menu, type them there or in [the line in the window](playing-in-words.md#the-line-in-the-window), or a tool sends them. A script in which one was used says so, and whoever plays blind doesn't get them.

**A tool gets the same answers as data,** through the Engine's `rusty-live-debug`:

| A tool sends | What it gets |
| --- | --- |
| `overlays.data` | Every overlay here, what it shows, and whether it is on |
| `people.data guard` | One of them, or everybody with `all`: name, number, place, where they stand, and each line of `people.inspect` with what it answers |
| `blows.data` | The last forty blows and shots, and for each: whose, whom it was meant for, whether it landed, why not, by how much, and where everything was |
| `follow.data` | Whom the view follows, how it is with them, for how long they have stood still, and each thing that was told with what it was before and how many times |
| `jump.data` | Where the player is, and everything here with a name, the nearest first |
| `jump.fits 4 0 -12 true` | Whether a body fits there, why not, and how high the floor is |
| `time.data` | The speed asked for and the one reached, whether the world goes, and what holds it |
| `slow.data` | The slowest moments of the last ten minutes, and what each part of an update takes |
| `slow.moment 7` | One of those moments with every part of it |
| `stuck.data` | How often somebody in the crowd got stuck, and for the last sixteen times who, where, where to, on which grid, how big and how fast |

Every command that does something also says whether it was done.

## The menu

**The key left of the 1 opens it,** at the right of the game, and closes it. Escape closes it too. With the mouse alone, click "Developer" at the top right, which is there while the mouse is free. After a click on Close it stays free until you click into the game. In Crossroads you can give it another key in the options. The game has to run with `rusty dev --live-debug`, and otherwise the key tells you so.

| Tab | What is in it |
| --- | --- |
| Menu | The pages, listed at the side |
| Console | A line for any command. It offers what fits as you type, Tab puts in the first, and up and down bring back earlier ones |
| Commands | Every command there is, with what it does, and a search. Those that need nothing more can be run there |
| View, Objects, Drawing | The Engine's own: a second look at something, everything that is drawn, and what drawing costs |

| Page | What you can do there |
| --- | --- |
| Scenes | Start any scene, restart the current one, and read the live "How to play now" help panel for the current scene, input device and camera mode |
| Time | Choose a speed, stop, go one step, and have the world wait for you or run |
| Overlays | Tick what is to be drawn |
| People | Inspect somebody, follow them, go to them or bring them |
| Blows | Have it said why blows miss, and read the last ones, in scenes where somebody strikes |
| Follow | Have the view stay behind anybody here, and read what they decide |
| Jump | Go to a person, a thing, a spot or an hour, or have the view fly without you |
| Weather | Choose which weather it is, in scenes that have any |
| Slow moments | Have every update timed, see the slowest moments, and open one |

Some scenes have a page of their own, for what there is to try out in them:

| Scene | What is on its page |
| --- | --- |
| The downpour | Just before the rain, any later hour, time 16 times as fast for everybody but you, and somebody who pushes the storm away |
| The street | Whether it is drawn as boxes or as [small cubes](small-cubes.md), in three ways, and whether the sun throws shadows |
| The night | The rain, the marks, what each has taken in, why somebody noticed you, and who knows what by now |
| The parish | Fainting, and every place to visit |
| The island | Another island, any island by its number, the island without its trail, and without plants |
| The village | Go to the island's village, burn the nearest house, shut the gates, open the wall, have another village there, and see it from above with its people |
| The walking hall | The flood in the corridor |
| The barrels | Have one of the four go off, how far a blast goes, whether it is as strong at its edge, whether half of it gets through a thin wall, and whether people run |
| Market day | A ring of fire that goes with you, handcarts that shut the way round the burning oil, whether people wait until it has burnt out, whether fire does anything to you, and a minute at once |

So these things have no keys any more, and neither have the scenes. The ring keeps its sliders beside the fight, because you look at what counted while you turn them.

**You can play on beside it.** Click into the game and the keys are yours again, while the menu stays open. The key left of the 1 brings you back to it. While the menu has the keys, the game gets none of them.

It opens on the page you had, and shows what is on. The world goes on or stands still as you have it. While the menu is closed, it asks the game nothing.

**Everything on a page is a command that exists.** So a tool or a test can do the same, and a script says that a developer's command was given. Whoever plays blind has no window, and so no menu.

### Adding a page

A page is written in C#, by whoever owns what is on it. It needs nothing on the page in the browser:

```csharp
new DeveloperPage("wells", "The wells", page =>
{
    page.Says($"{wells.Count} wells, {wells.Count(well => well.IsDry)} of them dry.");
    page.Button("Fill them all", "wells.fill");
    page.Switch("They dry up", wells.DryUp, "wells.dry-up true", "wells.dry-up false");
    page.Slider("Buckets", $"wells.buckets {PageLines.Value}", wells.Buckets, 0, 40, 1);
    page.Choice("Water", wells.Water, [("clear", "wells.water clear"), ("foul", "wells.water foul")]);
})
```

A scene gives its pages by `IScene.Pages` in Crossroads. They are listed after the scenes, and go with it.

A page is written anew about once a second while somebody looks at it, and after every click. So it always shows how things are. There is also a panel with a heading and lines (`Panel`, which Crossroads uses for the live help panel on `Scenes` via `EveryGamesPages.Starts(..., first: ...)`), a line to type in (`Ask`), and a row with a name and several buttons (`Row`), for lists of people or places. `Picture` shows a drawing that is written as SVG, such as [a town from above](towns.md#what-a-town-says-in-code). It can't load or run anything.

### What a game does for it

It registers `MenuDebugModule` with its pages. Those above are in `EveryGamesPages`, and each takes the part that it is for. On its page in the browser it calls `mountDeveloperMenu`, and gives it the Engine's shell and console. In Crossroads that is about forty lines, with the key. A game with the line to type in too asks `takesBack` when that closes, before it takes the keys back. A game that is also built as a page (`rusty build --web`) gives both the link to its commands as `linkHere(createLiveDebugHttpTransport())`. Of the Engine's own tabs only Objects works there.

### What each game would delete

**Dagger:** in `src/ui/developer.ts`, the opening and closing of the shell, the Commands panel, and of the Dagger panel the time, the collision and the overlay boxes: about 250 lines of 820. Its overlay boxes go once it has these overlays. It keeps its free camera until it has the flying view of Worlds, its input readout, and its panels Social, Board, Moves and Workbench, which it hands to `mountDeveloperMenu` as they are. Its console would be the one here, with the same completion, pasting and earlier commands, and more to choose from.

**Wandering:** the opening and closing in its `src/ui/developer.ts`, about 100 lines of 153, and of `observe.ts` the time and the overlays. It keeps Craft and Casting as panels of its own. Its Craft panel opens also in a game that takes no commands, and the menu here doesn't.

## Overlays

| You type | What it does |
| --- | --- |
| `overlays.list` | Says which there are here, what each shows, and which are on |
| `overlays.on doors` | Has one drawn, as well as those that are on already. `all` has all of them drawn |
| `overlays.off doors` | Stops that. `all` leaves none on |

What is on stays on when another scene begins, if that scene has it too. While the view flies, they are drawn about the ground below it. They also show a world that is held, so you can stop it and look.

| Overlay | What it draws |
| --- | --- |
| `people` | Everyone here, over their heads: who they are, what they are doing and to whom, and which way they face. Grey is asleep, down or out of sight |
| `bodies` | The room everybody takes. A blow is orange while it is coming, red while it lands and grey afterwards, as far and as wide as it reaches. A shot shows how far it has flown, a cast how far it reaches and the spot it goes to. Whoever holds something ready has it written over them |
| `blows` | The last blows and shots that missed, and [why](#why-a-blow-missed) |
| `blasts` | The last [blast](fighting-in-code.md#how-something-goes-off): how far it goes, the three looks to each person, how much reached them and what that did. A look is green where nothing was in the way, orange where it came through something, red where it was stopped. Whatever burns has its seconds beside it, and round it how far it will go |
| `zones` | Places that [do something to whoever is in them](fighting-in-code.md#a-place-that-does-something-to-whoever-is-in-it), with the time they have left. Orange is one that people keep out of, green one that they don't. Whoever is in one is red, with how long they have been, and whoever waits before one is orange |
| `things` | Everything you could use near by. Green is within your reach, with what you could do with it. Red is near enough, but something is in the way. Grey is too far off |
| `doors` | Every door, open or shut, and whether walkers have a way through it. Red words are a door where the two don't agree: shut with a way through, or open without one |
| `grid` | Where walkers can stand about you. A red cross is closed to them, for example by water. A red line is where the grid would lead somebody through a wall |
| `ways` | The way everyone is on, where to, their next corner in orange, and how the search for it went |
| `noticing` | Which way everybody looks, how much they have taken in of what, and where they think it is. Orange is uneasy, red knows, grey has their eyes shut. Only where a scene uses [noticing](noticing.md), so far `night`, whose page in the menu has it too |

You don't see yourself in `people` and `bodies` unless the view flies, because it would only be in your way. The village has one of its own, `days`: where everybody would be at this hour, by their day.

An overlay costs nothing while it is off: it isn't asked for, and nothing is kept for it. With all of them on, the world goes on exactly as it would without.

### Adding one

Any system and any game can. An overlay has a name, a sentence that says what it shows, and a way to draw itself:

```csharp
new Overlay("wells", "Every well, and how much is in it.", on =>
{
    foreach (Well well in wells)
        if (on.IsNear(well.Feet, 40)) on.Words(well.Feet, $"{well.Buckets} buckets", Ink.Asked);
})
```

What a game does once, to have any at all:

- It makes one `Overlays`, and registers `OverlaysDebugModule` with its other commands.
- When a scene begins it says which overlays there are, with `Are`. Those of Worlds are made from what the game has anyway: `PeopleOverlay` from its roster, `DoorsOverlay` from its doors.
- It calls `Draw` once in every update, also while the world is held.

Its page has no part in this: `Overlays` tells the Engine itself which are to be seen. A game that had overlays before that takes two things out. In its page it
removes the import and the call of `followOverlays`, which no longer exists. In the facts it sends to the page it removes the list of overlays that are on.

In Crossroads all of that is about twenty lines.

### What each game would delete

**Wandering:**

- `DebugOverlayHost.cs` and `DebugOverlayDebugModule.cs`, about 280 lines. Worlds has the same with fewer parts.
- In `PeopleDebugOverlays.cs`, the drawing of people and their routes. In `CreatureModule.Debugging.cs`, the labels over creatures.
- It keeps its own, as overlays of its own: how many are indoors behind each door, workposts and markets, roads over land, and the outlines of its testing rooms.
- Its panel keeps its tick boxes. They would read `overlays.list`.

**Dagger:**

- The list of sets and the switching in `DaggerfallDebugOverlays.cs`, and the commands for it in `DeveloperInspection.cs`.
- The drawing of `interaction`, `people`, `doors`, `swing` and most of `actors`. Of `DaggerfallNavigationOverlay.cs`, the cells and the ways.
- It keeps its own: people's services, portals, the site's markers, what creatures sense (until they notice things by Worlds' noticing), and the last probe. It also keeps `bodies`, because its characters have a hit shape for each limb and Worlds has one for a whole body.
- Its panel keeps its tick boxes too.

A game can only have the overlay of a part that it uses. Until Dagger's doors are Worlds' doors, for example, it draws its own.

## Why a blow missed

| You type | What it does |
| --- | --- |
| `overlays.on blows` | From now on keeps every blow and shot, and draws those that missed. `overlays.off blows` stops both |
| `blows.list` | Names the last forty, the last one first, with those that landed |

The Blows page of the menu does both, with a tick and a list. The village, the parish, the wagon and the ring have it.

**What missed is drawn where it happened,** for twelve seconds of the world or until four others have missed since. The last one is red and those before it are grey. You see how far the blow reached and how wide, where they stood whom it was meant for, and a cross where something stopped it. A line shows how far they went while it was coming. Two lines of words say who struck at whom, and why it missed. It all stays while the world is held. If it was meant for you, the words stand over whoever struck.

This is from a raid:

```
10  0.5 s ago  player, bow: nearest was guard, 41 cm too far to the right
9  1.0 s ago  raider-4, sword at folk-4: hit folk-4, 22 health
```

And this from the ring:

```
7  3.9 s ago  fighter, from above at you: stepped away, 1.1 m too far to the right, 0.9 m from where they stood when it began
1  16.0 s ago  fighter, shot at you: let off, because it was his first at you
```

| It says | When |
| --- | --- |
| too far | It ended before them. It says how far they were out of its reach |
| beside | It went past them. For a swing it says by how many degrees and at what angle they stood, and for a shot by how much and on which side, or over or under them |
| stepped away | It would have met them where they stood when it began, and they have moved since. In the ring it is from where they stood when he committed himself |
| between | A wall, a door or somebody else was in the way, and which |
| spared | The game lets this one not hurt that one, such as a friend |
| out of sight, gone | They were hidden, or away or dead, by the time it fell |
| broken off | It never fell, because whoever struck went down, fell asleep or left |
| no ground | A shot came to where the ground isn't loaded. Nobody knows what it would have met, so it doesn't count as a miss |
| nobody near | It was meant for nobody, and nobody was near |
| by the rules, or a reason of the game | It met them, and the game's own rules said no. In the village that is `by chance`, and with the blunt arrows of the parish `blunt` |

The ring says `guarded` for a blow that a guard stopped, and `let off` for a shot that was meant to miss you, with the reason. A shot he gave up because another stood in the way is `lowered`, with who that was.

**Every reason comes from the place that decided it.** `Strikes` notes it while it looks for whom a blow meets, and nothing is worked out a second time. A blow that lasts keeps the moment in which it came nearest to landing. A blow of yours is meant for nobody in particular, so it names whoever was nearest.

A blow that was refused before it began isn't here, since nobody struck. The border decides its blows in moments of its own and isn't here yet.

While it is off, nothing is kept and no memory is made. On or off, a fight comes out the same to the last figure.

### What a game does for it

A game whose blows go through `Strikes` gives it a log, and has the overlay, the commands and the page from that:

```csharp
Strikes = new Strikes(ledger, roster, harm, barriers, this) { Log = new(NameOf) };
new BlowsOverlay(Strikes.Log, roster);
new BlowsDebugModule(() => strikes.Log);
EveryGamesPages.Blows(() => strikes.Log);
```

**It names reasons of its own** where it says what a blow does. When `IStrikeRules.BlowOf` answers null, `why` is what is shown, for example "dodged". With `NameOfSolid` it can say "the smithy" instead of "a wall".

A game that decides blows itself, as the ring does, calls `StrikeLog.Step` as its time goes on, and `StrikeLog.Add` when a blow is over, with whatever it went by. It asks `IsOn` first, so that nothing is worked out while it is off. `RingLog.cs` is that for the ring.

### What each game would delete

**Dagger:** its overlay `swing`, which draws your last swing. This draws everybody's, with the reason. The attack gates in `actor.trace` stay, because they say why somebody didn't begin to strike, which is another question. It has the log once its blows go through `Strikes`, or adds them itself where it decides them.

**Wandering:** nothing, for none of its commands or overlays say why a blow missed. It would call `StrikeLog.Add` where it decides that.

## Jumping about

| You type | What it does |
| --- | --- |
| `jump.where` | Says where you are, which way you face, and the five nearest things with a name |
| `jump.find door` | Names everybody and everything with "door" in the name, the nearest first, whether or not you have seen them |
| `jump.to keeper` | Stands you beside a person, a door or a thing, facing it, on a side from which you can reach it |
| `jump.fits 4 0 -12 false` | Says whether you would fit there and where the floor is, and moves nothing. `true` gives it as data |
| `jump.at 4 0 -12` | Stands you at a spot, on the floor there |
| `jump.on 10` | Stands you ten metres further on, through whatever is in between |
| `jump.bring guard` | Puts somebody before you, from however far away |
| `jump.put guard 4 0 -12` | Puts somebody at a spot |
| `jump.hour 22` | Has the time pass until it is ten in the evening |
| `jump.weather cloudburst` | Has that weather be where you are, at once. A name that there isn't is answered with those there are |

**Nobody is put where they don't fit.** It is refused with the reason: something solid is in the way, it is too steep, the water is too deep, or there is no ground, perhaps because it isn't loaded. Then nothing has changed.

**Whoever is put somewhere goes on from there as they would.** Somebody with work to do walks back to it, and a raider goes after whoever is nearest.

**The hour comes by the game's own rules.** In Crossroads it is as if you had rested until then, so you get hungry, and a wolf may come in the night. If something keeps you from getting there, such as falling down on the way, you are told what, and what time it is now. In a scene without hours that can pass at once, such as the street, it is refused.

**A game you have jumped in no longer saves itself.** So a test can't damage a world you care about. You are told once, the first time. Saving by hand still works, for then you mean it. A game that wants to be stricter can refuse that as well, as Wandering does today. It saves itself again once you start or load a game. Only asking, as with `jump.where`, doesn't count.

**The weather is there at once,** out of a clear sky, which nothing in play can do. It stays for as long as the game says, in Crossroads for a day, and as far as you can see. Whatever would have come over you by itself in that time is gone, also for later. What was before stays as it was: the ground is as wet as it was, and no tracks are washed away by rain that nobody saw. Everybody goes by it from then on, so people go in when you have it pour. The clouds and the wet ground are drawn within a second or so, and the light on the ground just after, also while the time stands. Only weather that comes by itself or that somebody calls in play passes over gently, in steps of a few seconds. `jump.data` says which weather it is and which there are. In Crossroads the three downpour scenes have fine weather, rain and a cloudburst. The other scenes have none that can be set this way, and say so.

### What a game does for it

It says where the player is and how to move them, what there is with a name, how big somebody is who is away, and how its hours pass. A game that has its weather from Worlds also names the kinds and calls `PushedFronts.Have`. If it only looks at its sky as the clock moves on, it has to look again when `PushedFronts.Revision` is another, or nothing is seen while the time stands. That is `IJumpRules`, and in Crossroads it is about twenty-five lines. It registers `JumpDebugModule`, and gives the same `Meddling` to its autosave:

```csharp
Autosave autosave = new(60, () => settings.Autosave && !meddling.Happened);
```

### What each game would delete

**Dagger:** `world.teleport`, `world.move`, `world.forward`, `world.goto`, `world.where` and `world.hour`, with their part of `DaggerfallDeveloperPlacement.cs`. `world.weather` goes once its weather comes from Worlds. `world.ground-weather`, which makes the ground wet or white by itself, stays. `spatial.clearance` is the Engine's, and `jump.fits` asks by the game's own rules. It keeps what belongs to its world: travelling to a place on the map, entering a building, finding a service, the seasons and open ground of a kind. It also keeps `world.spawn`, which makes somebody new, and `world.teleport-force`, which puts you where you don't fit.

**Wandering:** `craft.player.teleport` and most of `craft.player.where`, and once its weather comes from Worlds, `debug.weather.override`. `craft.weather.summon` can call `PushedFronts.Call`, which has a front come from as far off as you say. It keeps `craft.player.goto` with its grid squares, and its towns, caves and wildlife. Its ground loads for a jump, so its own rules have to wait for that, as the island in Crossroads does.

## Inspecting anyone

| You type | What it does |
| --- | --- |
| `people.list` | Names everybody, with where they are and what they are doing. Those here come first, the nearest at the top, and then those away |
| `people.inspect guard` | Tells everything about one of them. Besides a name it takes a number, `nearest`, or `ahead` for whoever you look at |
| `people.follow guard` | Keeps the last thirty things they decide from now on, with the reasons, and `people.inspect` tells them too. `off` ends it |

This is a raider in the middle of a raid, followed from the start:

```
who    raider-1, made here, number 1
where  here in village at 0.2 0.0 12.2, facing 225°, 7.9 m from the player
does   standing
why    folk-4 is within 16 m
       day 1, 09:00  go after guard, because guard is within 16 m
       day 1, 09:01  go after guard and strike, because guard is within 16 m
       day 1, 09:01  go after folk-1, because folk-1 is within 16 m
after  folk-4
is     alive
       on the side of the raiders, an enemy of the player
       health 90 of 90
```

Three more kinds of line come where there is something to say. `senses` is what somebody has taken in and what gave it away, and how it is right now: whether they see you, or in how many seconds they would know of you. Two lines from the watchman of the scene `night`:

```
senses player: knows, last at 0.0 0.0 2.0. It was seen from 3 m, distance × 27.57, still × 0.5, lamplight × 0.65
       dog: uneasy, 94 % since 23:06, last at -4.7 0.0 5.1. It was heard from 6 m
```

`knows` is everything they know, from whom and how sure they are. `next` is what comes: when they go to bed, when a poison ends, when their wagon reaches the gate.

**It is the same for somebody far away.** They are told by what is written of them, and the answer says that they are away. What time has done to them since isn't worked out for the question. So asking changes nothing, however often you do it.

It can't say why somebody finds no way to where they want to go. The overlay `ways` shows that.

### What quests wait for

| You type | What it does |
| --- | --- |
| `quests.list` | Names every quest there has been, with what it waits for or how it ended |
| `quests.why venison` | Where one stands: what it waits for and since when, what it would take, its limits with their reason, and what has come about. A part of its name will do |
| `quests.make venison "it is brought"` | Has something come about that it waits for, or one of its limits be past now. What the game needs for it is brought along, or it says why it can't. From then on [the game doesn't save itself](#jumping-about) |

It says what is so, and not what the player knows. A game registers `QuestsDebugModule`, and [the page about quests](quests-in-code.md) has the rest.

### Adding lines

Anything that knows more about people can add its own, by `IExplains`. In Worlds that is done by what somebody decides, their posts, whatever is at work in their body, their journey, what they have taken in (`WhatTheySense`), and what they know (`WhatTheyKnow`). A mind of the game that is an `IExplains` is asked too, for its reasons. The rest a game gives like this:

```csharp
new Explains(of => of.Add(About.Is, $"carrying {Carries(of.Who)}"))
```

A game makes one `Inspector` for its people and registers `InspectDebugModule`. That is all it takes for the lines of Worlds. The reasons are worth the most, and they are a few lines in each mind.

### What each game would delete

**Dagger:** `actor.inspect` and `actor.trace`, with the parts of `DaggerfallActorInspection.cs` that write who somebody is, their numbers, effects and target. Its lines about attacks, spells, guard duty and social standing stay, as lines of its own. Its answer is JSON today and this one is text, so whatever reads that has to change. The commands that change somebody, such as `actor.passive`, `actor.kill` and `ai.freeze`, stay as they are.

**Wandering:** the lines of `craft.people.inspect` and `craft.people.live` that say where somebody is and what they do. `craft.creatures.why` stays: it says why a creature finds no way, which is another question.

## Following somebody

The view stays behind somebody you choose until you let go, and each time they decide otherwise you are told. You yourself stay where you are, as with the flying view.

**In the menu,** open the page Follow and click on whoever it is, or click Follow beside their name on the page People. Close the menu or click into the game, and the mouse turns the view round them while the wheel takes it nearer or further off. The page has buttons and a slider for the same. "Let go" brings the view back to you, and so does the key that brings back the flying view.

| You type | What it does |
| --- | --- |
| `follow.behind guard` | Stays behind them. Besides a name it takes a number, `nearest`, or `ahead` for whoever you look at with your own eyes |
| `follow.let-go` | Brings the view back to you |
| `follow.far 8` | Looks from eight metres off. It takes 1.5 to 40, and is kept for the next one you follow |
| `follow.turn 90` | Turns the view round them by so many degrees. `180` looks at them from the other side |
| `follow.read` | Says who it is, how it is with them, and the last twelve things that were told |

This is what stood on the screen while the shopkeeper of the scene `street` went home, with what they do now, why, and what it was before:

```
You follow keeper.
9:21  go to -2.1 -4.7, because on their way to read board at -2.1 -4.7
9:33  read board, because they are at it: read board at -2.1 -4.7 (before: go to -2.1 -4.7)
9:33  stay, because they rest for 1.0 s more after what they did last (before: read board)
9:36  go to -4.9 0.7, because on their way to stand at -7 -1.5 (before: stay)
```

**Somebody who swings between two things has one line,** with how many times they have changed over: `to and fro 14 times: now go after guard, …, and before get away, …`. A place that moves along with whoever is there also stays one line, with how many times it has moved.

**It says when they stand still though they want to get somewhere,** from two seconds on, and for how long. Once they go on, a line keeps how long it was. Whoever strikes, uses something or has arrived doesn't count.

**It says what becomes of them.** They can go indoors, to another place or to one that isn't loaded, be knocked down or die. The view then stays where it last had them, and goes on with them when they come back.

While you follow somebody, the overlay `ways` is on, so you see the way they are on. An orange cross is their next corner. If you had it on already, it stays on afterwards. The one you follow is always in the middle of the picture.

A wall behind the view has it come nearer, so that you still see them indoors. Something low, such as a wall of half their height, can still hide their legs.

In the wagon scenes and the parish the view follows anybody too, but what they decide can't be told there: nobody there is asked for it in a way that Worlds could listen to. The screen says so.

`people.follow` is still there. It keeps what somebody decides without moving the view. Only one at a time can be listened to, whichever of the two it is, and the screen says so when that is somebody else.

### What a game does for it

It needs the flying view (`FlyingView`), and says for that how far one sees from one point to another (`IFlownOver.Clear`), or the view goes through walls. It makes one `Following`, calls `Look` in every update before it places its camera, and registers `FollowDebugModule`. A game with a `Roster` gives it `FollowedPeople`, and one whose people are something else writes an `IFollowed` of its own. In Crossroads that is about ten lines, and eighty more for the fighters in the ring, who are in no roster. It calls `LetGo` when another scene begins.

### What each game would delete

**Wandering:** `debug.observe.follow` with its part of `ObserverCamera.cs`, once it has the flying view of Worlds. That one looks down on somebody in a town and tells nothing of what they decide. It keeps its view over a whole town and its simple drawing. `craft.creature.watch` stays as long as its creatures have minds of their own: it writes down more than decisions, such as each change of their movement.

**Dagger:** nothing yet. It has no view that follows anybody. `actor.trace` says of each decision which conditions it passed and which it didn't, and that is more than this tells. Its reasons could be told here as well, by an `IFollowed` of its own.

## Time speeds

| You type | What it does |
| --- | --- |
| `time.speed 10` | Has the world go ten times as fast. It takes anything from 0 to 60, so `0.25` is a quarter as fast, and `1` is its own pace |
| `time.speed 0` | Stops it |
| `time.step 1` | Stops it, but for one step. A second has sixty |
| `time.now` | Says how fast it goes, and what holds it if something does |

**Faster is more steps, and never longer ones.** So the same things happen as at the world's own pace, down to the last digit: a raid that takes a minute is over in a second and ends the same way. A [fire near you](playing-in-words.md#again-exactly) doesn't yet. You go faster too, so let go of the keys.

**A full scene may not reach sixty.** At most sixty steps are taken for one picture, so that there is time left to draw. `time.now` then says how fast it really goes.

**What holds the world still holds it.** A menu does, and so does the line in the window in a game that waits for you. Close it, and the world goes at the speed you asked for. A script that is played has its own speed.

**A game that went faster no longer saves itself,** as after a jump, because hours of it have passed that nobody played. Slower, stopping and single steps don't count. The next game you start or load goes at its own pace again.

### What a game does for it

It makes one `Pace`, gives it each `PlayTime` it makes, and registers `PaceDebugModule`. In its update it takes as many steps as `Pace.Steps` says, instead of as many as there was time for. That is five lines in Crossroads.

### What each game would delete

**Wandering:** `SimulationTimeControl.cs` and `TimeDebugModule.cs`, about 350 lines without the weather, which is under [jumping about](#jumping-about). Its faster time isn't the same as this. It takes steps of up to a quarter of a second, so that what happens can differ from ordinary play. With ordinary steps its towns may not reach sixty times on a slow machine, and that has to be measured there first.

**Dagger:** nothing, for it has no such command.

## Slow moments

| You type | What it does |
| --- | --- |
| `slow.on` | Times the parts of every update from now on. It begins anew |
| `slow.list` | The slowest moments of the last ten minutes, the longest first, and which part took the time in each |
| `slow.show 413` | Everything about one of them |
| `slow.parts` | What each part takes as a rule, and the longest it ever took |
| `slow.forget` | Begins anew, to look at what comes next by itself |
| `slow.off` | Times nothing any more. What was found stays to be read |

On the page in the menu it is a box to tick, and "Open" beside each moment. To try it in Crossroads, click "Keep the world for 300 ms" there. This is what it finds:

```
413: 301 ms, 0 s ago, raid, after 0:45 of play, simulation step 2722
  took  calls  as a rule  new memory
301 ms      1    0.49 ms       14 KB  update
300 ms      1    0.07 ms      1.1 KB    the scene
300 ms      1   ran once        none      something slow on purpose
and 14 more that took next to nothing
```

**Each call to the Engine is a part too,** inside the one that made it. So you see whether the part itself was slow or the Engine under it. This is the street of Crossroads beginning anew:

```
16: 152 ms, 0 s ago, street, after 0:01 of play, simulation step 63
  took  calls  as a rule  new memory
152 ms      1    0.85 ms     23.8 MB  update
151 ms      1    0.72 ms     23.7 MB    loading
 83 ms     59   ran once        none      Engine: Graphics.CreateCubeMesh
 18 ms     37   ran once        none      Engine: VoxelBodies.OpenModel
 13 ms     37   ran once        none      Engine: VoxelBodies.SetModelSlots
 11 ms     59   ran once        none      Engine: VoxelBodies.ReadCells
and 21 more that took next to nothing
Calls to the Engine took 127 ms of it.
Clearing up memory took 3.1 ms of it, while loading ran.
```

The time is the Engine's own. Lists and text are copied on their way to it and back, and that stays with the part around the call, as do new memory and clearing up.

**Parts are inside parts.** The name you are given is the innermost part that alone took at least half the update. If several share the time, it names the part they are all in, and you open the moment to see them.

**"As a rule" tells two kinds of slow apart.** A part that takes 12 ms in every update is slow each time. One that takes 0.1 ms and once 300 holds the world up once in a while, and `slow.parts` says so. The figure is right to about an eighth.

**Six moments of each minute are kept, for ten minutes.** So the bad first minute after arriving somewhere doesn't take the place of what comes later.

**It also tells what isn't the game's code:**

- *Outside the update.* Nothing of the game ran, and the next update came late all the same. Then the Engine was at work, or the machine at something else. A pause doesn't count.
- *Clearing up memory.* .NET stops everything for it now and then. The part it fell into needn't be the one that made the memory, so look at the new memory of all of them.
- *Drawing* goes on beside the update and doesn't stop the world. What it costs is in the tab Drawing.

**On a busy machine a few milliseconds mean nothing.** They come to whichever part is running when the machine turns to something else. Look for a part that comes again.

**For a tool:** the `simulationStep` of a moment is the one the Engine gives its own figures. `slowestUpdates` under `updateAttribution` in its [diagnostics](https://github.com/FuzzySlipper/rusty-engine/blob/main/docs/runtime-profiling.md) has the 20 slowest updates, each with what the Engine did after it, which is part of no call. In the data here `engine` marks the parts that are calls to it, and `engineMs` is what they took together. `window.shown` in `engine.renderer` has the last frames, each with the step it showed.

### Naming a part

A part has a name, and is timed while it is in use. Whatever runs meanwhile is inside it. Nothing has to be handed about or registered:

```csharp
private static readonly Part errands = new("errands");

using (errands.Time()) PlanErrands();
```

Inside `PlanErrands` other parts can have names in the same way. That is worth it wherever something is done for many people at once, or only now and then. What is done a thousand times in a step gets one name around all of it.

These parts of Worlds have names: the clock and time passing at once, coming and going, catching up, deciding (with sensing, choosing and acting), fighting, noticing, effects, journeys, weather, things, using things, gathering, containers, doors, places, pointing, maps, what the player sees, overlays, loading, and walking.

Walking has the most of them, because a stop is often there: going after somebody, keeping apart, a place to strike from, looking for a way, what stands between, light on a place, and the map for walking. Keeping up that map, making it, what is blocked on it and reading a column of it each have a name of their own.

**Nothing in the game can go by it.** What `Time()` returns can only be ended. A game comes out the same with it on or off.

**What it costs.** Off, a part costs about 4 ns more than the bare call, a twentieth of taking the time twice by hand. On, it costs about one and a half times as much as that. Neither makes new memory, except when a moment is kept. All of it was compared in one run, on a busy machine. In a raid in the village the difference was smaller than that between one run and the next.

A call to the Engine costs some 60 ns more while it is on, compared in one run. The raid makes about 230 of them in an update, which comes to a hundredth of what the update takes. While it is off the Engine tells nobody, and they cost nothing.

### What a game does for it

It makes one `Timings`, and registers `SlowDebugModule`. `EveryGamesPages.Slow` is its page. At the start of its update it says:

```csharp
using Timings.Update timed = timings.Begin(update.Facts);
```

In Crossroads that is five lines, and one for each part of its own.

**A game with a listener of its own** (`EngineCalls.Listener`) keeps it. The Engine tells only one, so in each timed update the timing takes its place, hands on every call to it, and gives the place back at the end. Between updates, and while the timing is off, nothing is changed. If the game sets another during an update, that one stays, and both are told from the next update on.

**Two games in one program**, each on a thread of its own, can be timed at once, and each counts its own calls only. The place of the listener is one for both, so the first to begin takes it and the last to end gives it back. A listener of a game's own is told of the calls of both, as it is without the timing.

**In tests** others can run beside one that switches the timing on, as they do beside `SlowTests`. Only a test that looks at `EngineCalls.Listener` itself has to be alone, because another may be timed just then.

### What each game would delete

**Wandering:** `MapUpdateProfile.cs`, `UpdateTimes.cs` and `UpdateTimesDebugModule.cs`, about 270 lines. Its marks become parts, about forty of them. A mark ends a piece of time, and a part goes round it, so each has to be looked at. `craft.updates` also tells how many updates went over a frame, the frames in a second, and the memory of the whole program, which this doesn't. A game that wants those keeps them. `EngineClock.cs` and its sixty calls can go too, since the calls name themselves.

**Dagger:** nothing yet, for it only times a few things by themselves. Those that a developer looks at can become parts, such as what hangs and what lies about loose.

## What became of it

For a game that [follows things](quests-in-code.md#following-a-thing). It says what is true, and not what the player knows.

| Command | What it does |
| --- | --- |
| `history.list` | Everything that is followed, each with its last line |
| `history.of ring` | The whole history of one: when, what, who has it, where and by whom. A name with spaces goes in quotes |
| `history.last ring` | Only the last line. An end begins with END |

A game takes them with `new HistoryDebugModule(() => histories, when)`, where `when` says an hour of its clock in words. In Crossroads they work in the street by day, for the ring and the key.

## Who got stuck

Somebody who walks in a crowd (`WalkCrowd`) and gets no nearer to where they are going for a second and a half or so, with nobody to wait for, goes on alone, as they would without a crowd, until they are past the spot. So nobody is left standing for good. **Each time is a fault all the same,** of the crowd or of its grid, and is counted.

| Command | What it does |
| --- | --- |
| `stuck.list` | How often it happened, and the last sixteen times: who, where, and where they were going |
| `stuck.data` | The same as data, with the grid, the size of the body and its speed |

Whoever waits in a queue, before a full doorway, at a shut door or for a place that somebody has isn't stuck, and doesn't count. The crowd can't always tell: while others who are on their way too are within three metres, it takes it for a queue.

A game takes the commands and the page with the crowd it has:

```csharp
new StuckDebugModule(() => crowd);
EveryGamesPages.Stuck(() => crowd);
```

`WalkCrowdTuning.StuckAfter` says how long it takes. With `null` nobody goes on alone: that is for finding out what the crowd does by itself. A test can ask `WalkCrowd.TimesStuck`, which should be 0.

Crossroads has nobody who walks in a crowd yet, and so not this page either.
