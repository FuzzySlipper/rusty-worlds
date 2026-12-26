# Tools for whoever makes the game

Patch asked for this on 2026-12-26: the most useful developer tools of both games, in Worlds, so that every game has them. Crossroads tries them first, and neither game changes yet.

There are four, and a game can take each by itself. The first is built, and the other three aren't yet.

| | What it is for |
| --- | --- |
| [Overlays](#overlays) | Drawing what is normally hidden over the game |
| Jumping about | Going to a person or a place, and putting somebody somewhere |
| Inspecting anyone | One answer to who this is, what they are doing and why |
| Time speeds | The world at up to sixty times its pace, and one step at a time |

All of them are developer commands. You type them in [the line in the window](playing-in-words.md#the-line-in-the-window), or a tool sends them. A script in which one was used says so, and whoever plays blind doesn't get them.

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
| `bodies` | The room everybody takes. A blow is orange while it is coming, red while it lands and grey afterwards, as far and as wide as it reaches. A shot shows how far it has flown |
| `things` | Everything you could use near by. Green is within your reach, with what you could do with it. Red is near enough, but something is in the way. Grey is too far off |
| `doors` | Every door, open or shut, and whether walkers have a way through it. Red words are a door where the two don't agree: shut with a way through, or open without one |
| `grid` | Where walkers can stand about you. A red cross is closed to them, for example by water. A red line is where the grid would lead somebody through a wall |
| `ways` | The way everyone is on, where to, and how the search for it went |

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
- Its page calls `followOverlays`. Only the Engine's inspection can have anything drawn, and it has to be told. This goes away with rusty-engine #12852.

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
- It keeps its own: people's services, portals, the site's markers, what creatures sense, and the last probe. It also keeps `bodies`, because its characters have a hit shape for each limb and Worlds has one for a whole body.
- Its panel keeps its tick boxes too.

A game can only have the overlay of a part that it uses. Until Dagger's doors are Worlds' doors, for example, it draws its own.
