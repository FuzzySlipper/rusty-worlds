# How enemies think, in code

For whoever builds it. What it is for the player, and [what Patch has decided](minds.md#what-patch-has-decided), stands on [the page about minds](minds.md). He agreed to that page on 2026-12-29 (#13201). Nothing here is built yet, unless it says that it exists today. The names are suggestions and may change in the building.

## What is there already, and what becomes of it

| | Today | With this |
| --- | --- | --- |
| `Minds`, `IMind`, `Wish` | Asks everybody awake at each step. A mind chooses and never acts | Stay. A new `Chooser` is one more `IMind`. Asked at a step in which nothing is due, it gives its last wish again |
| `Minds.Follow`, `IExplains` | Keeps thirty decisions with a reason | Stay, and get the whole list with what each was worth |
| `Pursuit`, `Fleeing` | Carry out hold, chase, retreat, strafe, flee and search | Stay. The game still turns a choice into a `PursuitOrder` in `IMindRules.Carry` |
| `Strikes`, `Doing`, `Lunge` | Time and carry out a blow, a cast or a shot | Stay. They are asked what is possible now, and go on refusing what isn't |
| `Pressure` | Who may strike next at somebody seen from inside | Stays, with all its values. The group may only name who asks first |
| `MeleeCircle`, `IMeleeTurns` | Who may come close, and where the rest stand | Stay. An `IMeleeTurns` of the group stands in front of the circle and names the side and who comes next |
| `Sides`, `Knowledge`, `Noticing` | Who is a foe, and what somebody knows | Stay, and are the only source of what a choice sees |
| `Responses` | What somebody does about a matter they have learned of, once, after a fright | Stays apart. It has no body and no reach, and may last for days. The form is the same on purpose: a list of the game's, what each is worth, how many it takes, and an answer to why |
| `Feelings` | Liking and fear between people, each a sum of reasons | Stays. Courage reads the fear and tells it afterwards what happened |
| `Herd` | Counts members and losses | Stays. A pack that hunts is a group of the fight, made from who is there |

## The parts

**A choice** is a line on the game's list.

```csharp
public sealed record Choice<T>(string Name, Func<T, Worth> Weighs)
{
    /// <summary>Which hands it takes. A list is asked for each hand that is free.</summary>
    public Hands Hands { get; init; }

    /// <summary>Which attack it begins, if any. Worlds asks Strikes and Pressure whether it could begin now.</summary>
    public string? Attack { get; init; }

    /// <summary>How long it is kept up at least, unless something happens to them.</summary>
    public float AtLeast { get; init; }

    /// <summary>How many of a group it takes, such as one who fetches help.</summary>
    public int? Takes { get; init; }
}
```

- **`Worth` is a number and up to a few reasons,** each a name and its share. It is a plain value with room for a fixed number, so a look makes no new memory.
- **`T` is the game's own view of the moment,** filled once for a look and used again for the next person. Worlds fills in what it knows: the foe as this one knows them, distance, clear line, what the foe's body shows and since when, turn, place, part in the group, courage.
- **The chooser** takes the choices that are possible, keeps those within a margin of the best, and draws once among them by their worth. With one and the same worth for all, that is the ring's flat draw. The number and order of draws have to match the ring's for the first step of the trial.
- **Dice belong to the person and to the decision.** They are a saved stream. Dagger's are keyed by the step today, so how many steps there are changes what is chosen. Chaos' aren't saved.
- **What happened** arrives through `IMind.Told`. News that somebody has to see for themselves is held back for as long as their kind needs, as a moment. A look is due at the earliest of those moments, at the end of a deed, and otherwise at the beat.
- **If one step is longer than the time to the next look,** the looks in it are taken one after another at their moments. Where people stand between two steps is known only as exactly as walking knows it.

**Courage** is a function of the game's list of reasons, asked at a look. What can't be read from the world is kept: whom they saw fall or run in this fight, whether they know that the leader fell, how often they have broken, since when they have been safe.

**Who has yielded** is a fact beside the ledger's, with whom they yielded to and since when. It is no `Fate`: whoever has yielded is alive, and `Harm` alone decides who goes down or dies. `Strikes` asks it where it asks today whom a blow goes past.

**A group** is made for each side and foe out of those who know of both. It gives everybody at most one part, when its members or turns change and at most once a second. It owns no knowledge, moves nobody and strikes nobody.

## What a save needs

For each person: the choice, since when, the next look, news not yet seen, the dice, courage's kept facts, and whether they ran or yielded and from whom. For each group: its members and their parts. The places in the circle settle by themselves within a second, as today. After a load the one in reach has the turn (#12954).

## Far away

A pair has one line on the clock with its next moment, as [the trial of the border](far-fights.md#the-rules-that-came-of-it) has it. At that moment courage is asked with the same reasons, from facts that need no body. A person who breaks leaves the pair, with a moment at which they are home. Coming near reads what is there and draws nothing.

## What it should cost

- **A hundred who look three times a second** make about five looks a step. Today everybody awake is asked at every step.
- **A look** is some ten short sums from what is known already, and at most one question whether the line is clear. Noticing already has a budget for those.
- **The aim** is under 0.1 milliseconds a step for a hundred, the group included, and no new memory. Walking stays the greater part.
- **A volley doesn't make everybody think in one step,** because each needs their own moment to see it.

All of that is reckoned and not measured.

## Checks

- **The ring:** its 168 seeded fights of a minute each, with the list in place of the dice, before and after. They have to be equal at every step. They are from before the mage, so he needs some of his own.
- **Blows:** the 800 seeded fights through `Strikes` in the test game, before and after. They show that nothing underneath has changed, and say nothing about who chose what.
- **Walking:** the 64 recorded fights of #13087, which are 32 seeds in an open room and 32 at a door, before and after the group stands in front of the circle. They have to be equal for whoever doesn't take the group.
- **Time:** the same fight in steps of a sixtieth, a thirtieth and unequal ones, with a world that stops now and then, and with a save after every step.
- **Knowledge:** somebody behind a wall behaves the same whether you stand still or walk away.
- **To and fro:** nobody changes a choice more than a few times a second, and nobody walks to and fro between two places.
- **Cost:** a hundred who fight each other, with the memory counted, against [the aim](#what-it-should-cost).
- **Near and far:** some hundred fights of each, compared by who won, who fell and who ran.

## Fixes that must not be lost

Each becomes a test before a game switches. [Blows](fighting-in-code.md#fixes-that-must-not-be-lost) and [noticing](noticing.md) have lists of their own.

| What was fixed | Where |
| --- | --- |
| Whoever loses you looks where they last saw you | Dagger #9701, Wandering #12746 |
| Whoever has a bow or a ready spell keeps the distance for it and doesn't run in | Dagger #9706, #9856 |
| A shot is held while a friend or a wall is in the line | Dagger #10085 |
| Whoever has no place close to you doesn't push through to you, and doesn't block it for others | Dagger #11470 |
| A chosen shot never turns into a blow with the blade because the arrows are gone. It isn't chosen | Dagger #10934 |
| Whoever ran and got away leaves you alone until you strike them. A second flight is worth less than the first. Cornered, they fight | Dagger #10934 |
| A spell goes at whoever is being fought, and not always at the player | Dagger #10928 |
| Every decision can be asked for its reasons | Dagger #10927, #10934 |
| Companions follow through doorways without blocking them, and remember who hit them | Dagger #11101, #11105, #11109 |
| A flyer that is perched takes off first | Dagger #11353 |
| A pack is called only by one that could see you itself | Wandering #10626 |
| A pack comes round you and doesn't pile up on one spot | Wandering #10878 |
| Of two foes it goes for the nearer and keeps to it. It gives up on one it can't reach, and warns you before it turns on you | Wandering #12610 |
| Whoever only hears you needs a clear line to bite | Wandering #10985 |
| Whoever circles breaks off to strike when you come within reach | Wandering #10986 |
| A call for help can be cut short by a blow, and comes again only after a while | Wandering #10962 |
| A blow that a stagger broke off doesn't land after all | Wandering #13109 |
