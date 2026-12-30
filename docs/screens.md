# Screens

Patch agreed on 2026-12-25 to build this in Worlds and to try it in Crossroads (#12788). Both game leads looked for holes in it first, and what they found is worked in. Neither game changes until Patch agrees to that too. What he has decided is at [the end](#what-patch-has-decided). Everything from [fixes that must not be lost](#fixes-that-must-not-be-lost) up to there is for whoever builds it. It follows the page about [actions](actions.md).

**The idea:** a screen is a view of what the game says, and whatever you can press on it asks for something on the list of [actions](actions.md). How a screen looks is each game's own. How you move round it, pick something up, divide a pile, turn a page and close it again is the same everywhere, and is written once.

Then every screen can be worked with the mouse alone, with the keys alone, with a controller alone, and in words.

## Why

- **Both games have nearly the same thing, written twice.** Wandering made its moving round, dragging, two-sided view, compass, ring and interface size after Dagger's, by hand. Since then each has learned things that the other hasn't. In Dagger a controller can type a name letter by letter. In Wandering you can drag half a pile, and the ring opens further rings.
- **What stops the world is decided in different ways.** In Dagger every screen does, and one place knows sixteen of them by name. In Wandering the pause, a conversation and the map each do it by a check of their own. The pack, crafting and journal let the world run on, unless you open them from the pause.
- **Wandering can't be played with a controller alone yet.** Fighting, climbing and using things can, and a test says so. By its code, a controller can't choose an answer in a conversation or press a button on the world map. The pack should work, but nobody has played it that way.
- **Little of the hotbar and nothing of the ring is yours to arrange.** In Wandering "Assign" puts a thing on the first free place, and an action can't be moved to another. In both games what is on the ring is fixed.
- **Some reasons only show to a mouse.** In both games the keys and the controller step over whatever can't be pressed. So where the reason is a note on the button itself, as for Wandering's sled, they never get to read it.
- **Dragging works in the pack only.** In Dagger, chests, shops and storage have buttons instead.
- **Little helps those who see or move less well.** The whole interface can be made larger, but not the text alone. Both games can calm the camera, and neither has anything for contrast.
- **Hardly any screen can be read in words.** Crossroads can do it for containers, talking and trading.

## The options menu

The Engine has one options menu for every game (rusty-engine #12620), with tabs for the game, the picture, the sound and the controls. Changing your keys is in it, by the rules on the page about [actions](actions.md#changing-keys-and-buttons). A game adds its own options, hides what it doesn't want and gives it its look. So Worlds builds no such menu, and a game's own pages for settings go once it uses it. Crossroads and Wandering have it. In Crossroads Escape and a controller's Back (`B`) close whatever is open on top first, one step at a time (holding Escape never closes a second thing), and only open the options menu when nothing is open (`worlds-escape.ts`, mounted before `addOptionsMenu`). While the options menu is open the world stands still.

What it has to do as a screen:

- **It is a screen like any other.** Everything under [what every screen does](#what-every-screen-does) holds for it too, and it doesn't stop the world itself. The game says that, as for the others.
- **You reach it from the title, from the pause and from a map,** and Back returns you to where you were.
- **What helps you see and read is chosen there.** The size of the interface and the camera's movement are in it from the start. Larger text and stronger contrast aren't, and neither game has them. Larger text comes [first](#what-patch-has-decided), and contrast later. Every other screen goes by what is chosen there, also those from Worlds.
- **Every line of it can be read and changed in words,** with the same limits and the same reasons.

## What every screen does

1. **The one on top has all the keys.** Nothing beneath it hears one, and neither does the world. The [line you type in](playing-in-words.md#the-line-in-the-window) counts as a screen here. When the last one closes, the game has the keys at once, without a click. What you held meanwhile is let go, as [actions](actions.md#from-a-press-to-a-deed) says.
2. **A direction goes to the nearest thing that way,** with the arrow keys, a stick or the cross. One button presses it, one goes back, two step through the tabs, and two turn pages or zoom.
3. **Back takes one step at a time:** first it lets go of what you hold, then it leaves the part you are in, then the screen. What has to be answered, such as the court's question, can't be closed with it.
4. **You are never left on nothing.** A screen opens where you were last time. When it is redrawn you stay where you are, when the thing under you disappears you are on the one beside it, and when the page scrolls away you are on something you can see.
5. **What can't be pressed can still be reached,** and says why.
6. **The line at the bottom names the keys** for the device you touched last.
7. **Nothing needs hovering or dragging.** Whatever a mouse gets that way has a way by keys and controller too.
8. **A controller can type,** letter by letter, wherever a name or a note is asked for.
9. **What you press is what you saw.** A press names the thing, and not only its place on the screen. If it has changed in the meantime, nothing happens and you are told, as with [things](things.md#eight-rules).
10. **What can't be taken back asks first,** and the answer you stand on is no. Closing the screen that asked is a no as well.
11. **A screen shows only what has happened.** You put the bread into the chest, and it lies there once the game has moved it.

## Which keys work a screen

There are two kinds of screen. What tells them apart is who knows which line you are on.

| | Screens about things in the world | Pages |
| --- | --- | --- |
| Which | The pack and what lies beside it, conversations (`TalkView` / `TalkPage`), the hotbar, the command ring (for both `Q` and holding `E`), maps | The options menu, the title, the pause, questions, typing a name, and the screens that stay with a game: character, spells, crafting, journal |
| Who knows the line you are on | The game | The page |
| Keys | Yours. You change them in the options menu, like all others | Fixed: the arrows, Enter and Escape, or the cross, the left stick, A and B |
| Who does the moving round | Worlds | The Engine, with a part that its options menu uses too |

- **Why the first kind has your keys:** what you do there is part of playing. Because the game knows the line, words can say it, a script can play it with nothing drawn, and a click asks for the same as the key. In Crossroads the pack and the list for the use key work like this already.
- **Why the second kind has fixed ones:** somebody who has given every key away by mistake can still get to the options and put that right.
- **While you type a number or a name, the field has all the keys,** also inside the pack. A digit or a letter does nothing else until you confirm or go back.
- **A tab can be a page although the pack is beside it.** Dagger's bank is one, with its amounts, its list of regions and its questions.
- **Dagger's travel map is a map,** so it belongs to the first kind, and so do the party and the buttons on it.
- **The rules above hold for both,** and the arrows, the cross and the stick begin the same in both. So you notice no difference until you change a key.
- **For a pack with places the game also says how many stand in a row,** so that down leads to the one beneath.
- **One of the two has the keys at any time, and never both.** Where they share a window, as Wandering's pack does with its other tabs, the tab you are on decides. The keys that go to the next tab are the same everywhere. The one that opens the pack or the journal from play is yours to change, whichever kind of screen it opens.
- **A stick does what the cross does:** one line for each push, and on and on while you hold it. It counts as pushed at six tenths of the way and has come back at about a third, as in the Engine's part. Worlds counts that, so that no game writes it.

## A screen and the world

**A screen never stops the world. It has one line in [time's list](time.md#does-the-world-move) at most.** The game writes there, once for each screen, what the world does while it is open. Nothing on the screen knows about that or asks for it, and no other part of the game asks whether a screen is open. So a game can change its mind by changing that one line.

| The line says | What happens behind the screen | For example |
| --- | --- | --- |
| Nothing | The world goes on as it would without the screen | A pack that a wolf can catch you with |
| It waits | It stands still while you look, sort and read. What takes time lets that time pass, with the screen still open, and then the world waits again | A pack in which you can think in peace |
| It is held | No time passes at all. What would take time is refused, and says why | The options menu, loading, the title, a question you have to answer |

- **Looking is free, and doing takes its time.** Going through your pack is like looking about you. Eating, drinking or bandaging takes as long as it does anywhere else, and everybody else gets that time too.
- **A deed is the same wherever you ask for it:** by key, by hotbar, in words, with the pack open or shut, and also in a pause. It begins the same, takes the same time, and the same things break it off. So nobody drinks ten potions in one moment, and a blow that was already coming can land while you bandage.
- **What is under way goes on behind a screen that only waits.** An arrow in the air still lands, and then the world waits again. Behind one that holds the world it hangs there until the last such screen has closed.
- **The world can go on behind a screen, and you see it.** What the screen shows follows, without your losing your place.
- **The hours can go on while nothing moves.** On Dagger's travel map the clock runs as the party marches, and nobody in the world takes a step. So its line says two things: play is held, and the journey moves the [clock](time.md). Another screen or a message on top stops the journey too.

## In words

A screen gives out the same things in words that it draws: its title, its tabs, each line with what can be done and why not, and how many. `look` reads the one that is open. What you type then is the ordinary list of actions.

**You don't have to open a screen to do what is on it.** "Drop 2 bread" works in the street. The screen is only one more way to ask.

| | In words |
| --- | --- |
| Pack, chest, sled, shop | What lies there, how many, whose it is and what it costs. Take, put, split, sort. Crossroads has most of it |
| Hotbar and ring | Doing what lies there needs no words of its own, since each line is something you could type. What lies where can be read, set, swapped and emptied, and none of that does it. The same words are for [the ring of your own](#the-command-ring) |
| Compass | "compass" reads it: everything on it, with how far and which way. The other answers say it too: "the mill, ahead to the left, 120 m, north-east" |
| Map | "map parish" tells what is on that map, with how far and which way, and your marks by their number. "map mark 20 north Danger" puts one there, "map change 3" writes something else, and "map remove 3" asks whether to take it off, which "map remove 3 yes" does. "map" alone draws the ground about you with letters. What is on the map where you are can be walked to: "go pump" |
| Books, letters, notes | "journal" tells what is in it. "journal tides" reads one thing on the page where you stopped, and "next", "back" or a number after it turns the page. "journal write Ask the clerk" writes a note, and "journal change 2" and "journal up 2" do the rest. "journal remove 2" asks first, and "journal remove 2 yes" does it |
| Questions | The question and its answers. Until one is given, you can only look |
| Loading | That it is loading, and what. No time passes, and what you typed goes on afterwards |
| Options | Every line of the options menu, what it is set to and what else it can be. The size of the text too, although words have none |

A screen that only a game has, such as Dagger's spell maker, follows the same rule. If it can't be done in words yet, it stands on the written list of what is left out, with the reason.

Words can't tell whether a screen looks right or whether a button is in the right place. The Engine's playtest tools stay for that.

## Picking up and putting down

- **With the mouse you drag.** A press becomes a drag only once the pointer has moved, so a click stays a click. Its picture follows the pointer, or its name if it has none.
- **With keys or a controller you pick it up, move and put it down.** Every place lights up or is marked as one that won't take it, and says why. What you carry stands beside its number, with its picture.
- **You can take half,** or say how many.
- **Going back, leaving the window or losing the thing ends it,** and everything lies where it was.
- **It works between any two sides:** pack, what you wear, [hotbar](#the-hotbar), chest, sled, shop. The game says what each place takes, and dropping something at a shop asks the price first.

## The pack, and what lies beside it

- **A game says what limits a pack:** places, weight, or both. In Wandering the places are real, and when they are full nothing more fits. In Dagger only the weight counts, and places are for keeping order. What fits is settled by the containers that Worlds has already.
- **The pack is one, whatever lies in it.** A pile and a single thing, such as a key, go to any place and from any place, and change with whatever lies there. No part of it has rules of its own.
- **A thing stays where you put it,** also in a save. What you find goes onto a pile of the same, or into the next free place. Two things can change places, and a pile can be divided or joined.
- **One press sorts it,** in the game's order. If the first places are the hotbar's, they have its numbers, and sorting can leave them alone. The button then says where it begins.
- **Nothing is ever hidden.** If there is more than the screen has places for, there is another row. That is new in Dagger. Its pack has 80 places, and what is beyond them lies in a list below without an order of its own. The save then has to keep those places too.
- **A chest, a body, a sled, a shop and a companion all use the same view with two sides, and both have places.** You drag from either to the other, onto a pile or into a free place, all of it or half. What lies there keeps its place too, also in a save. A game can have a list instead, for example for a shop with a hundred goods.
- **One press still takes everything.** Whoever takes one thing after the other goes on to the next by themselves.
- **Each side says how full it is.** With a pile you choose how many, and a price is the game's for that many. What can't go across stays where it is and says why, at the place itself or beside what you drag. Who minds is said beforehand, as in [things](things.md#whose-it-is).
- **The figure in its clothes, the tabs and what a click does first** stay each game's.
- **You can try it in Crossroads,** in the street, which you choose in the [developer menu](developer-tools.md#the-menu). Point at the barrel and press E, and it opens beside your pack. With the mouse you drag. With the keys the arrows move, Space picks up and puts down, H picks up half, X goes to the other side, Z sorts, and Backspace lets go and then closes. On a controller those are the cross, A, the left shoulder button, the right one, pushing in the left stick, and B.

### Places for what is worn

A game in which people [wear things](goods.md#what-is-worn-and-what-burns-in-code) can show them in places of their own, to the right of the pack. A game that doesn't say so sees nothing of it.

- **You drag a thing onto its place and it goes on. You drag it back and it comes off,** and lies where you put it. While you drag, the places that take it light up, and every other says why it doesn't.
- **If something is there already, the two change places.** What comes off lies where the other lay. You can also drag what you wear onto something in the pack that goes on instead of it.
- **It is the same as putting it on in any other way.** It takes the time that the game says and is refused in the same words, and then nothing has moved.
- **What is worn is in one place and not in two.** It isn't among the places of the pack, and once it comes off it needs a free one there.
- **With the keys** the right arrow goes over from the end of a row, and the arrows go from place to place there. X goes over too when nothing else is open. With nothing else open, the key for things puts on what can be worn, and on its place it takes it off. A second click does the same.
- **From a chest you take a thing first,** and then put it on. What you wear can be put into a chest straight away.

**What a game writes:** the places and the uses, and gives them to its `Search`. Its pack has to have `WearsApart`.

```csharp
sealed class Clothes : IGearRules
{
    // What it is called, and in which column and row it stands.
    public IReadOnlyList<GearPlace> Places { get; } = [new(body, "Body", 0, 0), new(rightHand, "Right hand", 0, 1), new(leftHand, "Left hand", 1, 1)];
    public Verb? PutsOn(in Lot lot) => IsLight(lot) ? light : IsWorn(lot) ? wear : null;   // The game's own uses, from its IPackUseRules.
    public Verb TakesOff => takeOff;
}

new Search(uses, contents, player, ask) { Gear = new Gear(wearing, new Clothes()) };
```

In its `IPackUseRules` the game passes on which place was meant: `wearing.PutOn(lot, asking.What?.Worn)`, and the same for `WhyNot`, `Light` and `WhyNotLight`. An answer that it keeps has to be kept for each place. `IPackWords.Wears` gives the lines beside the places, such as "Armour 12".

**What its styles do:** the places are in `gear`, each with a `name`, and the lines are in `beside`. A game that wants them about a figure sets the rows and columns there.

**In Crossroads** the coat, the sword and the torch or lantern have such places on the island and in its villages, with `crossroads/Trade/VillageGear.cs`.

### One kind of things, and how full it is

- **A game can name kinds of things to look for,** such as food or lights, and says which a thing is. They stand above the pack, with "Everything" before them. One at a time is on. What isn't of that kind fades where it lies, on every side. Nothing moves, and everything can be done with it as before.
- **One key goes to the next kind,** and after the last one everything is shown again. On a controller it is one button.
- **It is off whenever the pack is opened.** A game can keep it on (`KeepsFilter`), or choose one itself (`Filter`).
- **A bar beside the words that say how full a side is** comes with two numbers, for either side. With more than fits it is full, and looks as the game's styles say.

```csharp
new Search(uses, contents, player, ask) { Filters = [new("Food", static lot => IsFood(lot)), new("Lights", static lot => IsLight(lot))] };
search.NextFilter();   // For the game's own key.

(double Has, double Most)? Load(Search search, bool own) => own ? (weighs, most) : null;   // In its IPackWords.
```

**What its styles do:** `filters` has a `filter` for each kind and the one that is `on`, a thing of another kind is `faded`, and `load` holds `full`, which is as wide as the side is full, and has `over` with too much in it. `labels.all` is the word for "Everything".

### Inside a game's own menu

A game with a menu of its own can have the pack on one of its pages, and not as a window. Then it has no background, no button to close it and no hold on the pointer or the keys. These belong to the menu, with Escape and the shoulder buttons.

```ts
const pack = mountPack(page, { ask, inside: true });   // page is the element of that tab.
pack.open();    // As its tab comes.
pack.close();   // As it goes, or as the menu closes.
```

- **The game's `Search` still says whether the pack is open.** `open` and `close` ask it, and the page shows it when the answer comes. When the game closes it, because somebody was hurt or a chest was opened, `pack` in the facts is null, and the menu decides what it shows then.
- **What is dragged is drawn over everything,** also outside of the menu's edge and over a `<dialog>`. Its element stays within `page`, so the menu's styles reach it.
- **The game's keys work as before** where the game gets them while its menu is open. Where the menu keeps them for itself, the pointer does everything.
- **What its styles do:** it has the class `inside` beside `worlds-pack`, for whatever has to look different there.

**In Crossroads** the developer menu's page "The goods" on the island has a switch for it. The key for the pack then opens a small menu with two tabs (`crossroads/ui/menu.ts`). The kinds and the bar are on the island always.

### Pictures of things

Worlds knows no things and brings no pictures. A game says which file each thing has, and a thing without one stands there with its name, as before.

- **Where they go:** in a folder of the game's content, which its project opens to the page with `<RustyEngineProductUiContent Include="pictures" />`. The page can read nothing else of the content.
- **Which kind:** SVG, or PNG or WebP with a transparent ground. Square, the thing filling most of it, and 128 × 128. If a place on the screen is larger than half of that, twice as large. The same file serves the pack, the hotbar and the pointer. Names have only letters, digits and `. - _ @ + ~`.
- **What to write:** `Picture(in SearchLine line) => $"pictures/{line.Lot.Item.Value}.png"` beside `Call` in the game's `IPackWords`, and `Picture = (asked, lot) => …` beside `Call` where it makes its `Arranging`. Null is no picture. It gets the whole pile, so a worn or lit one can have another. A picture from a bundle is named by the `Url()` of a `UiImage` that the game keeps open. An address from outside is an error.
- **What a game's styles do:** the picture has the class `picture`, and whatever shows one has `pictured` from the start and `drawn` once it is there. Give `picture` a fixed size, and nothing moves when it comes. The name and the number stay on the page, and the number can lie on top of the picture. A game may hide the names of all places but the chosen one from the eye. It mustn't do that with `display: none`, or a screen reader loses them too.
- **What Worlds does:** it fetches each file once. One that is missing or broken leaves the name, and the browser's console says which it was.
- **On a page that a game makes itself,** such as its row of the hotbar during play, `Pictures.AddressOf` and `makePicture` do the same. `KeptPart`, with `keepPart` on the page, sends the names and pictures there only when they change, so that a turn of the wheel sends only the chosen place. `crossroads/HotbarRow.cs` shows how.

In Crossroads `crossroads/Scenes/Pictures.cs` names them, and `item-pictures.py` beside it draws them from a few boxes each.

## The hotbar

What a place on it can hold is on the page about [actions](actions.md#the-hotbar). This is how you fill it.

- **You put something there from wherever you see it:** a thing in your pack, a formula, a technique, a line of the ring. With the mouse you drag it. With keys or a controller you press "Put on the hotbar", go to a place and press again.
- **You choose the place.** What lies there now is named before you let go. If that is only a request, such as a formula or "eat bread", it leaves the hotbar and nothing else happens.
- **In Wandering the places are also the first of the pack,** so the bread itself may lie there. Then it goes to a free place in the pack first. If there is none, both stay as they were and you read why. Worlds' hotbar does that now, and in Wandering it still is the game's own.
- **Two places can change with each other, and any can be emptied.** That is the same for a thing and for an action.
- **In words** "hotbar" reads the whole row, and "hotbar 3 eat bread" puts something there. "hotbar 3 swap 5" and "hotbar 3 empty" do the rest, and none of them eats the bread. For the ring of your own the same words begin with "commands".
- **You can try it in Crossroads,** in the scenes that have a hotbar: the village, the parish, the road and the street. In the street the first four places are the first row of your pack. In the pack or on the ring you press B, or push in the right stick, and what you are on is in your hand.

## The command ring

One 8-place radial (`CommandRing`, `Radial`, `CommandsPage`, `worlds-commands.ts`) covers both what you can do here (`Q`) and what you can do with the thing or person you point at (holding `E`).

- **You point in a direction,** with the mouse or a stick, and needn't hit anything small. Number keys `1`–`8`, arrows, and the controller cross also choose on the same ring, and while it is open the mouse points without turning the view.
- **One movement for `Q` and `E`:** hold, point, and let go to act. Tapping `Q` leaves it open; holding `E` and letting go without pointing also leaves it open. The press that opened it doesn't close it, and a mouse lying still doesn't overrule the stick.
- **What somebody would mind is never done by letting go.** Minded actions carry a `! Hold` note and require holding the slice (or pressing and holding the confirm key/button) for 350 ms, with rule-9 verification that the label still matches what you saw.
- **Declared places never shift.** Slot order, `"More"` (at the eighth place whenever more than eight are declared), and promoting a single-entry heading to the root depend only on declaration, never on what happens to be usable right now. An inapplicable line leaves its direction empty; a usable line that is currently refused stays dim and the middle says why.
- **Holding `E` uses a verb-to-place table** supplied by the game (`Radial.OfUses`), so familiar verbs stay in the same directions on every thing or person and unlisted verbs fill free slots in declared order. Open containers also gain a `Take ›` sub-ring in the `take` slot without extra scene code.
- **Choices and amounts build themselves** from `PlayerAction.Choices` and `Amount` (`Radial.OfAmounts`): four fixed cardinal places (`1`, `Half`, `All`, `Number…`), omitting any duplicate (such as `Half` when half is `1`). `"Number…"` opens an inline picker starting at half, and `Escape` / controller `B` steps back one layer at a time.
- **An open question jumps straight to its heading.** When a scene sets `RadialPrompt(Heading, Text)`, the crosshair prompt names the radial key and opening the ring lands on that heading's choices (as on the road in Crossroads when a wagon meets you).
- **Lines of your own go on a second ring** that opens from the first. It has up to eight, and you fill it like the hotbar.
- **In Crossroads** `Q` opens it (or pushing in the left stick, or the side button of the mouse), and holding `E` (or controller `X`) opens it on the thing or person in front of you. `Escape`, `Backspace`, or controller `B` steps back one layer at a time and then closes. In `wagon`, `Q` jumps straight to `Meeting` when a wagon meets you, and holding `E` on a halted wagon or a chest lets you look inside or take a chosen amount directly from the radial.

## Compass and maps

**There is one list of what to point to:** places you know, home, your sled, a quest's goal and your own marks. Compass, map and somebody telling you the way all use it, so they can't disagree. The game says what goes on it, from how far each shows, and how much help that is meant to be.

- **The compass** shows the half of the world in front of you, with marks for what lies there and the names of the nearest few. The same list is there as text, for whoever can't see the band. Under the ground, marks from above are gone, because they would point the wrong way.
- **On every map you move about and zoom the same way,** by mouse, keys and controller. It opens where you are.
- **You can put marks and notes on any map,** also on a town and on the whole land. A mark says a few words. On a keyboard you type them. With a controller you choose from words that the game has ready, until a controller [can type](#what-every-screen-does) everywhere.
- **A map of a cave or a house draws itself** from what you have really looked at. It is kept for each place, and saved. Dagger has that, and it doesn't care how the cave was made. How finely it remembers, and how much, is set by the game, because Wandering's caves are far larger.
- **What is drawn is each game's own:** Dagger's atlas with its crowns, Wandering's land in three dimensions.
- **You can try it in Crossroads,** in the parish, which you choose in the [developer menu](developer-tools.md#the-menu). M opens your map, or the right trigger, or "Your map" on the command ring. Space puts a mark where the cross is, X turns to another map, and + and - zoom. The cellar beneath the cottage, the cave and the ruin each have a map that draws itself, and you have it once you have been there.

## Loading

- **A click is answered at once.** The screen changes first, and the work begins after that.
- **It says what is happening,** with a bar where that can be measured and one that just moves where it can't.
- **It goes when you see the first picture,** and not before. The game says when everything for it is drawn, and the page waits until that picture is really on the screen.
- **It locks nobody out.** If the Engine stops getting on before the picture is ready, the screen stays. After 30 seconds it says for how long the picture has been standing still, that it can come back after some minutes, and that starting the game again helps if it doesn't. You can go on all the same, with a click, the key for things or by typing "go on", but then you may see the place you came from. As soon as the picture is ready the screen goes as usual. A game can set another time and other words. The log and the console say when it begins and when it ends, because it is a fault.
- **If something fails, you are where you were,** and you are told why.
- **It works with both ways of loading:** in steps between two pictures, as in Dagger, and in the background, as in Wandering.
- **Nothing beneath it stays on the page.** What was open comes back if the loading fails, and what a page still lacks it asks for again.
- **The old scene stays whole until the new one stands.** That is why a failure costs nothing, and why both are in memory for a moment.
- **You can try it in Crossroads:** choose the island in the [developer menu](developer-tools.md#the-menu), or open the command ring and choose "More", "Another scene", "island", with a mouse or a controller. It takes a few seconds, and longer the first time. In the line you type in, "loading slow" makes every step last a second longer, and "loading fast" ends that. "loading fails-making", "loading fails-ground" and "loading fails-arriving" have the next one fail at that step, and then you go anywhere.

It holds the world by a line in time's list, like any other screen.

## Books, notes and the journal

Patch asked for one plain way to handle longer text, since Wandering will have books too.

- **A book, a letter, a notice on a board and a note of your own are all the same thing:** a text with a title, perhaps a writer, and pages.
- **You read it page by page,** and it opens again where you stopped, also after a load. If the text is made larger the pages change, so what is kept is the spot in the text and not the number of a page.
- **The journal is where you find it again.** The game says what goes in and under which headings: quests, people, places, books.
- **Every letter, notice and book you have read goes in by itself,** so a clue isn't lost because you put the letter down. Who has the book itself doesn't change.
- **You can write notes,** change them, put them in order and take them out. Taking one out asks first. A note on a map is one of them, with a place.
- **The books, how a page looks and what a quest writes** stay in the game.
- **You can try it in Crossroads,** in the street, which you choose in the [developer menu](developer-tools.md#the-menu). A book lies on the table in the inn, and two notices hang on the board beside the gate. E, X on a controller, or a click reads what you point at. J opens your journal, there and in the parish, or "Your journal" on the command ring. N writes a note and E changes one. With a controller you choose one letter after another, and so you can with the mouse.

## Talking and the text panel

- **Holding the use key opens [the command ring](#the-command-ring),** while talking stays a numbered topic list so questions and answers remain easy to scan together.
- **Talking keeps questions together and never overwrites earlier answers** (`TalkView` + `TalkPage` + `worlds-talk.ts`). Questions stay in a fixed order across answers so nothing jumps under your hand; asked lines carry a `✓` mark, and disabled follow-ups stay reachable and say why. You can pick a question by clicking, pressing `1`–`9`, arrows + Enter/E/Space, or controller D-pad/stick + A/X. Behind it, the world does whatever one line in `PlayTime` (`BehindTalking`) says.
- **Speech and earlier answers flow into the one lower-left text panel** (`TextLog` + `WordsPage` + `words-console.ts`), alongside what happened, deeds, refusals, notices and typed commands — without needing `--live-debug`. While talking, `PageUp`/`PageDown`, mouse wheel, or controller `LT`/`RT` scroll back through earlier replies to compare them. See [the line in the window](playing-in-words.md#the-line-in-the-window).
- **Help stays off the picture.** Crossroads shows no footer of key hints over the scene; only the short crosshair prompt stays. The first page of the [developer menu](developer-tools.md#the-menu) carries a live "How to play now" panel showing only what holds for the current scene, device and camera mode, and the lower-left text panel opens with one short line naming the key for it.
- **You can try it in Crossroads,** in the island's village (tap `E` on a villager to open their topics, hold `E` for the radial, or hold `E` on the shelter chest to take a chosen amount) and in `note` (ask the factor, read the board, and ask the storekeeper to see every answer kept in order in the lower-left panel).

## Easier to see and to read

These are lines in [the options menu](#the-options-menu), and every screen follows them.

- **The whole interface** fits the window by itself, or is set from half to three times the size, as in both games now.
- **Text alone** can be made larger. Then lines break and lists scroll, and nothing is cut off.
- **Less movement** is one setting for everything that sways, slides or flashes, from the camera to the bars.
- **Stronger contrast** is another. It comes after the rest, because each game's look has to be made for it.
- **Colour is never the only sign.** What is red also has a mark or a word.
- **Every control has a name that a screen reader can say.** Dagger has most of that.

## How it plays out

- **You search a chest with a controller.** You go to the arrows, press on them, choose 20 of 60, and they are in your pack. The lamp is dim, and as you step onto it you read that it is nailed to the wall.
- **You sort your pack in Wandering, and a wolf comes.** You see it move behind the screen, and go back once. The game has the keys at once.
- **You read a book on a ship.** The bell rings, you close it, and at night it opens on the same page.
- **You make the text larger,** and the letter that had one page has two.
- **You get lost in a cave.** The map shows the passages you have seen and the note you left at the fork: "Left is water."

## Who owns what

- **The Engine:** drawing a page over the game, passing pictures of the game's state to it and choices back, who has the pointer, and the size of a page. It also has [the options menu](#the-options-menu) and moving round a page, by the first six rules under [what every screen does](#what-every-screen-does). All of this exists. Larger text and stronger contrast would be new lines in its menu.
- **Worlds:** what stands on that: [moving round](#which-keys-work-a-screen) the screens about things in the world, by the same six rules, the view with two sides, picking up and putting down, the pack, filling the hotbar, the ring, compass and maps, loading, books and notes, and every screen in words. It comes as small parts, and a game can use one without the others. Each part says what is what, and the game gives it its look.
- **Each game:** its screens and what is on them, every word, every picture, what the world does behind each of them, and how it passes its state to them.

Character, spells, talking, shops, crafting, the journal's contents, the title, pause, death and help stay with the games. They use the same parts.

## What each game would change

- **Dagger is the starting point** for dragging, the pack, loading, maps, and books and notes. Its place that names sixteen screens becomes one line beside each screen. One of the sixteen, the game menu, stands for about ten pages, among them the pack, character, journal, travel, rest, wagon and saving. It is taken apart first. Chests, shops and storage can be dragged to and from. The compass gets quest goals and places, if Patch wants them there.
- **In Dagger the Engine's options menu takes the place of its own,** which has pages for game, input and video. What only Dagger has, such as its covered figures, stays as a line that it adds. Its other pages then use the Engine's part for moving round. Wandering has done both.
- **In Dagger, Escape goes back one step,** as B does already.
- **Wandering is the starting point** for the compass, half a pile, and the ring, where a controller can also hold, point and let go. It gains sorting, typing by controller, moving about a map by controller, books, and a map of its caves that draws itself. The three checks for pause, talking and the map go away. Its store at an outpost and its caches can use the two-sided view from the first day.

When Wandering's keys moved to the shared list, some things were left for its switch to these screens:

| Left for this switch | What comes |
| --- | --- |
| The pack by controller | It uses Worlds' pack, with keys that you can change |
| The world map by controller | You move about it, zoom, set marks and press its buttons with the same keys as on any [map](#compass-and-maps) |
| Character, fieldcraft, journal and conversations by controller | They stay Wandering's own, on the Engine's part that they use already. Each is played through once with a controller alone, and what doesn't work is mended, beginning with [conversations](#left-for-the-switch-to-fix) |
| Dragging things to the hotbar and choosing the place | [The hotbar](#the-hotbar) |
| Changing what is on the command ring | [A second ring](#the-command-ring) with lines of your own |
| Larger text and stronger contrast | [Larger text first](#easier-to-see-and-to-read), and contrast later |
| Whether opening the pack stops the world | [One line](#a-screen-and-the-world) that the game can change at any time |

## In what order it is built

It came in four pieces, each of which Patch can play in Crossroads by itself. All four are there since 0.1.44-dev. Neither game changes until he agrees to that too.

1. **The pack with two sides:** moving round it, picking up and putting down, dividing a pile, and a chest and a shop beside it.
2. **The hotbar and the command ring:** filling, swapping and emptying the one, and pointing with the other.
3. **The compass and the maps:** one list of what to point to, a map of the parish, and one of its cellar that draws itself.
4. **Books, notes and loading:** the book in the inn, the notice on a board, notes of your own, and the screen between two scenes.

Every piece can be worked with the mouse alone, the keys alone, a controller alone and in words from its first day.

## Fixes that must not be lost

Each becomes a test before any game switches. The last column says who has it. What the Engine tests for pages, Worlds tests again for the [screens about things in the world](#which-keys-work-a-screen). Where it says both, there is a part in each to test. Those in [things](things.md#fixes-that-must-not-be-lost) and [actions](actions.md#fixes-that-must-not-be-lost) aren't repeated.

| What was fixed | Where | Tested by |
| --- | --- | --- |
| Escape closes only what is on top, and only one thing however long you hold it | Wandering #10532 | Engine |
| One press of Escape in play opens the menu, and opening a map or a conversation isn't taken for one | Dagger #10206, Wandering #10532 | Both |
| Closing the last screen gives the game the pointer at once, whichever key closed it | Dagger #10119, #10930 | Worlds |
| A redraw leaves you where you were, and a line that goes hands you to another | Dagger #10108, #11079, Wandering #11782 | Engine |
| A button isn't replaced while you press it, so the click counts | Dagger #9798 | Worlds |
| What you are typing stays as it is while the screen is redrawn | Dagger #10108 | Worlds |
| Whatever is open holds the world from the moment it opens, and lets it go when it closes, also when you walk away from the bank or the page breaks | Dagger #8933, #9834, #12543 | Worlds |
| A question that comes up in a conversation can be answered at once, on top of it, and the conversation goes on afterwards | Dagger #10899 | Worlds |
| A screen asked for with a controller opens once. If nothing takes up the request it lapses, and doesn't open the screen later | Dagger 323cb098c | Worlds |
| The keys for the pack and its neighbours do nothing on the title and the world map, also not afterwards. Opening the world map closes those screens | Wandering #11784 | Worlds |
| The developer's tools set aside whatever is open, the ring too, and never open behind a question, a list or a loading screen | Wandering #11782 | Worlds |
| Behind a screen that holds the world nobody recovers from a blow or draws back for one | Dagger #10738, #10885 | Worlds |
| When you die, what is open closes, and the fade goes on although the world is held | Dagger #11462 | Worlds |
| Going down from a wide row you come to the first button beneath it: Buy, and not Steal | Dagger #10119 | Engine |
| What is folded away is stepped over | Dagger #10113 | Engine |
| Moving on doesn't get stuck at something that the window won't let you stand on | Dagger #10386 | Engine |
| While you use keys, only the line you are on is lit, and not also the one under the mouse | Dagger #10113 | Engine |
| A screen doesn't open on its own Back button | Dagger #10108 | Engine |
| After turning a page you never press something that has scrolled out of sight | Wandering #11784 | Engine |
| Every long page scrolls by controller, and turning pages and changing tabs have keys of their own | Wandering #11784 | Engine |
| A click stays a click, and a drag begins only after a little way | Dagger #10109, Wandering #11784 | Worlds |
| Lists, sliders, explanations, questions and dragging are drawn by the game, because the window's own don't work there or look foreign | Dagger #9910, #10128, #10938, Wandering e58c7f12 | Both |
| Screens use only what the game's own window can draw, which is less than a browser can | Wandering #11782 | Worlds |
| A drag ends with the button, wherever you let go, and a redraw doesn't break it | Dagger #10116, Wandering #11784 | Worlds |
| Only places that the game will take light up, and it counts the weight too | Wandering #11784, #11804 | Worlds |
| The number you chose stays after a refusal, and never exceeds what is there | Wandering #11784 | Worlds |
| A refusal, or only a part going across, is said on the screen itself, and an old one isn't said again | Wandering #11784 | Worlds |
| The price shown is the game's, for the number you chose | Dagger #10113 | Worlds |
| A pile shows the weight and the worth of all of it | Dagger #10712 | Worlds |
| Your order in the pack is the same after a load | Dagger #10825 | Worlds |
| Throwing something away asks first | Wandering #11784 | Worlds |
| A question begins on no, and goes away with the screen that asked it | Dagger #10128, Wandering e58c7f12 | Worlds |
| What you agree to pay is what you were asked, or nothing is paid | Dagger #10113 | Worlds |
| Moving over a list of choices doesn't choose | Wandering #11785 | Engine |
| A slider follows your hand, reaches both ends and takes a typed number | Wandering #9759, Dagger #11003 | Both |
| On an amount, a choice or a slider, left and right with a controller change it and don't move on. The Engine's part moves on unless the page says otherwise, so each of them has to | Dagger #10108 | Both |
| Hold, point and let go picks from the ring, and a mouse lying still doesn't interfere | Wandering #11783 | Worlds |
| What the ring offers and why not comes from the game, and is never guessed by the page | Dagger #10714, Wandering #11783 | Worlds |
| From the ring to a screen there is no moment of play in between | Wandering #11783 | Worlds |
| The whole ring can be worked with the mouse alone, and so can talking | Wandering #11784, #11785 | Worlds |
| Under the ground the compass shows no marks from above | Wandering #11783 | Worlds |
| A point on a map takes a click, although dragging moves the map | Dagger #10116 | Worlds |
| Where there is no map, the screen says why | Dagger #10930 | Worlds |
| The interface fits the window exactly, and offers only sizes that work | Dagger #10421, Wandering 699c00af | Engine |
| The explanation beside a button goes away with the button, and shows by keys too | Dagger #10421 | Worlds |
| A click on something slow is answered in the same moment | Dagger #10224 | Worlds |
| A loading screen stays until there is ground to stand on and the scene is drawn, and that takes no time in the world | Dagger #10333, #11001 | Worlds |
| No button reaches the menu beneath a loading screen | Dagger #10224 | Worlds |
| The old world can't be played while the new one is being made | Wandering #11784 | Worlds |
| A picture that was asked for during loading still comes, and until then something stands in its place. In Worlds these are the drawing of a map and the words of a text | Dagger #11218 | Worlds |
| Messages stay long enough to be read, and a new one doesn't cut off the last | Wandering #11783, #11785 | Worlds |
| A map moves by keys and by controller too, and going back ends that first | Dagger #10116 | Worlds |
| Time on the travel map stands still behind the menu, another screen or a message | Dagger #10935 | Worlds |
| A note written with the world held counts as unsaved | Dagger #10938 | Worlds |

### Left for the switch to fix

These are wrong today. They were read in the code, and nobody has tried them. A game's switch isn't finished until each has a test there that passes.

- **Both games:** after a drag that you broke off, the next click may do nothing. A second question takes the place of the first, unanswered. A choice made from a list while the screen beneath it is redrawn is dropped without a word. Keys and controllers can't reach what is dimmed, so they don't get its reason.
- **Dagger:** the keys for its panels still work while a question or a list is open over them. On its two large maps a drag can go on after you let go. A note you have changed can go back to its old text when you move to the button that saves it, and a new note is lost if the game refuses it (rusty-dagger #12780). Two explanations never show.
- **Wandering, controller:** in a conversation and on the world map its presses never reach the page. The game doesn't tell the Engine that a screen is open there, and the Engine stops listening to the controller as soon as a button is lit. On every screen what can't be pressed is stepped over, because its buttons are switched off and not only marked.
- **Wandering, map:** after you press a button on it, the wheel and the map's keys do nothing until you click the map.
- **Wandering, pack:** throwing away and moving name the place and not the thing, while the world goes on behind. So the wrong thing could go, and for good, since nothing thrown away there can be got back (rusty-craftsurvive #12779).

## What Crossroads has to show

Its look stays plain on purpose. It has a pack, a chest, a shop, a hotbar, a ring, a compass, maps of the parish and its cellar, and the Engine's options menu already. So it has a notice on a board, a book in the inn, notes, and a loading screen between scenes.

- **Each screen four times:** with the mouse alone, the keys alone, a controller alone, and in words. The same comes of it.
- **With other keys.** Every key of a screen about things in the world is changed, and each still does the same. The fixed ones still work the options menu when all others are taken away.
- **Nothing gets lost.** While you are on a line, the list is redrawn, the line disappears, another screen opens on top and closes again.
- **The world and the screens.** Each one with each of the three lines, with a fight going on behind it, and only that line is changed between them. The time that passes is what time's list says, to the step. An arrow in the air lands behind the pack that waits, and hangs there behind a screen that holds the world. The same bandage gives the same list of what happened, step for step, in play, behind a pack that waits and in a pause, by key, by hotbar and in words. A blow that was already coming lands while you put it on. Behind a screen that holds the world it is refused, and says why.
- **At half and at three times the size,** chosen in the options menu while another screen is open beneath it, and with large text in the smallest window, nothing is cut off and everything can be reached.
- **A pack with places and a pack with weight** beside a chest, and more things than there are places. For the first, choose the street in the developer menu, and use the shop's shelf or the barrel. A body in the village is searched the same way. For the second, choose the wagon there, and use the wagon or the store at its end. You carry beans there: H and Space divide them, and when the row is full there is another.
- **Something on the hotbar where bread lies.** With a full pack, a formula put on place 3 changes nothing and says why. With one place free it goes there, and after saving and loading the bread is there once and 3 still casts. Beside it stands a hotbar that holds requests only.
- **From one kind of screen to the other.** With another key for choosing in the pack, you hold a direction while a question or a page comes up, and go back. Each press counts for one screen, the held direction does nothing there until you have let go, the line at the bottom names the right keys, and you are back on the same line of the pack. The menu's key still leads from the pack to the options when going back has no key at all.
- **A load that fails** at each of its steps.
- **A game's own look,** which changes every colour and picture without a change in Worlds.

## What it should cost

A screen that is closed does no work. One that is open is drawn again only when something on it has changed. Where the game knows your line, each step goes to the game and back. So a step sends only the new line and not the whole pack, and you see it in the next picture, also while the world is held. The compass moves with every turn of the head, so it uses no new memory while nothing but the direction changes. Looking for what a map should remember is limited by a count of looks, as [playing in words](playing-in-words.md) does it, and never by time. Whoever stands still and looks at the same thing soon looks no more, until they turn, walk or a door moves. What lies in a pack or on the hotbar is sent until the page has said that it has it, and then only when it changes. Nothing here has been measured yet.

## Left out

- **How the screens look,** and the display while you play: health, breath, messages.
- **What counts as a place you know,** and from how far. That belongs to finding places.
- **What a quest writes,** and what people say.
- **Travelling by map.** That belongs to travel.
- **Other languages.** Neither game has them.

## What Patch has decided

On 2026-12-25:

1. **What the world does behind a screen is easy for a game to set,** and is no important distinction for now. A pause doesn't change how a deed works: looking round your pack is like looking about you and takes no time, and eating or bandaging lets its time pass. Before that this page had such a deed done at once and its time owed.
2. **Wandering's caves get a map that draws itself,** showing only what you have seen. The game can still ask for something in return, such as paper to draw on.
3. **Every letter, notice and book you have read goes into the journal by itself,** in both games.
4. **Larger text, less movement and never colour alone come first.** Stronger contrast comes after that.
5. **You can put lines of your own on a second command ring,** up to eight. The first ring stays as the game made it.
6. **Escape goes back one step in Dagger's menu too,** so that it means the same everywhere. Whoever is used to leaving with one press sometimes needs two.

What these say about the games happens once they switch. That still needs his yes for each game.

## Where it is in the code

Dagger's paths start at `src/ui/` and Wandering's too, both on their `worlds` branches, where nothing else is said.

| | Dagger | Wandering | Worlds and Crossroads |
| --- | --- | --- | --- |
| Who has the keys | `interaction.ts`, `input-claims.ts` | `interaction.ts`, `layers.ts` | `src/ui/words-console.ts`, `src/ui/worlds-escape.ts` |
| Text panel and talking | — | — | `src/RustyWorlds/Playing/TextLog.cs`, `src/RustyWorlds.Presentation/WordsPage.cs`, `src/RustyWorlds/Conversing/TalkView.cs`, `src/RustyWorlds.Presentation/TalkPage.cs`, `src/ui/worlds-talk.ts` |
| Moving round a screen | `navigation.ts`, `redraw.ts`, `select-list.ts`, `letter-picker.ts` | `navigation.ts` on `@rusty-engine/screen-navigation`, `redraw.ts`, `select-list.ts` | `src/RustyWorlds/Handling/UseKey.cs`, `Search.cs`; the stick and held keys in `src/RustyWorlds/Pressing/HeldWay.cs`. Engine: `render/packages/screen-navigation` |
| What holds the world | `src/WorldRpg.Rulesets.Daggerfall/Session/DaggerfallOpenInteractions.cs` | `src/CraftSurvive.Game/CraftSurviveProduct.cs`, `src/CraftSurvive.Game/GameMenu.cs` | `src/RustyWorlds/Time/PlayTime.cs` |
| Options | `settings.ts`, `controls.ts`, `video.ts` | The Engine's menu, in `main.ts`; `src/CraftSurvive.Game/Modules/Options/GameOptions.cs` | The Engine's menu, in `crossroads/ui/main.ts`. Engine: `render/packages/options-menu` |
| Dragging | `drag.ts` | `drag.ts` | `src/ui/worlds-pack.ts` |
| The pack's places | `src/WorldRpg.Kit/Inventory/InventoryGridLayout.cs`, `inventory.ts` | `src/CraftSurvive.Game/Modules/Inventory/InventorySlots.cs`, `slots.ts` | `src/RustyWorlds/Handling/PackLayout.cs`, `PackOrder.cs`; `src/RustyWorlds/Containers/` |
| Two sides | `transfer.ts`, `loot.ts` | `transfer.ts` | `src/RustyWorlds/Handling/Search.cs`, `Gear.cs`, `src/RustyWorlds.Presentation/PackPage.cs`, `src/ui/worlds-pack.ts` |
| Hotbar | None | `hotbar.ts`, `slots.ts`; `src/CraftSurvive.Game/Modules/Actions/PlayerActionModule.cs`, `src/CraftSurvive.Game/Modules/Actions/HotbarCodec.cs` | `src/RustyWorlds/Hotbars/`, `src/RustyWorlds.Presentation/HotbarPage.cs`, `src/ui/worlds-hotbar.ts`, `crossroads/Scenes/Quick.cs` |
| Ring | `radial.ts` | `command-radial.ts`, and `radial.ts` for formulas | `src/RustyWorlds/Commands/` (`CommandRing.cs`, `Ring.cs`, `Radial.cs`), `src/RustyWorlds.Presentation/CommandsPage.cs`, `src/ui/worlds-commands.ts`, `crossroads/Scenes/Quick.cs` |
| Compass | `hud.ts` | `compass.ts` | `src/RustyWorlds/Maps/Compass.cs`, `src/RustyWorlds.Presentation/CompassPage.cs`, `src/ui/worlds-compass.ts` |
| Maps | `maps.ts`, `atlas.ts`, `world-map.ts`; `src/WorldRpg.Rulesets.Daggerfall/Interiors/DaggerfallDungeonDiscovery.cs` | `map.ts`, `world.ts` | `src/RustyWorlds/Maps/`, `src/RustyWorlds.Presentation/MapPage.cs`, `src/ui/worlds-map.ts`, `crossroads/Parish/ParishMaps.cs`; for the letters `src/RustyWorlds/Playing/SeenGround.cs` |
| Loading | `loading.ts`; `src/WorldRpg.Kit/Presentation/LoadingScreen.cs` | `loading.ts` | `src/RustyWorlds/Loading/`, `src/RustyWorlds.Presentation/LoadingPage.cs`, `src/ui/worlds-loading.ts` |
| Books and notes | `notebook.ts`, `journal.ts`; `src/WorldRpg.Rulesets.Daggerfall/Text/DaggerfallBookNotebook.cs` | None | `src/RustyWorlds/Reading/`, `src/RustyWorlds.Presentation/JournalPage.cs`, `src/ui/worlds-journal.ts` |
| Size | `scale.ts` | The Engine's menu | None. Engine: `render/packages/options-menu` |
