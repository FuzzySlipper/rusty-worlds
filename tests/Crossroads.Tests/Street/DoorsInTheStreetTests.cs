using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Walking;
using Hands = Crossroads.Scenes.Hands;

namespace Crossroads.Tests.Street;

/// <summary>What docs/things.md wants to see of doors: in the street's houses, its shop and its wall.</summary>
public sealed partial class StreetTests
{
    /// <summary>A step that is long enough for a whole day in the street to pass quickly.</summary>
    private const float Long = 1f / 20;

    /// <summary>Where one stands on the other side of a door.</summary>
    private static readonly Dictionary<string, Vector3> FromBehind = new()
    {
        ["house-door"] = StreetMap.Rooms[1].In, ["shop-door"] = StreetMap.Rooms[0].In, ["inn-door"] = StreetMap.Rooms[2].In, ["postern"] = new(3.5f, 0, -7), ["shutter"] = StreetMap.Counter,
    };

    /// <summary>No hand, look, witness, blow, spell or path goes through any of them, and all of them do once it is open.</summary>
    [Theory]
    [InlineData("house-door")]
    [InlineData("shop-door")]
    [InlineData("inn-door")]
    [InlineData("postern")]
    [InlineData("shutter")]
    public void Nothing_goes_through_a_shut_door(string door) => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        ActorId neighbour = street.Of("neighbour");
        Vector3 before = Beside[door], behind = FromBehind[door], high = Vector3.UnitY * 1.4f;
        street.Roster.Walk(street.Of("keeper"), new(9, 0, 5), 0);
        Assert.True(street.Things.Add("loaf", new Spot(StreetMap.Street, behind + (before - behind) * .3f + Vector3.UnitY * 1.2f), Cube(.2f), thing => thing.Give(new OneUse(new(new("nibble", "Eats a little of it."), "Nibble"), _ => null))));
        Vector3 loaf = Middle(street, "loaf");
        foreach (bool open in door == "postern" ? (bool[])[false, true] : [false, true, false])
        {
            if (open) street.Opening(door).Open();
            else street.Opening(door).Close();
            stage.Player.Place(before with { Y = .02f }, 0);
            street.Roster.Walk(neighbour, before with { Z = before.Z + .1f }, 0);
            Wait(stage, 1.7f);
            Assert.Equal((open, !open), (open, street.Opening(door).Shut));
            foreach (Reaching what in Enum.GetValues<Reaching>()) Assert.Equal((what, !open), (what, street.Ground.Barriers.Stops(what, before + high, behind + high)));
            // Over the counter goes a hand, and nobody walks.
            if (door != "shutter") Assert.Equal((open, open), (open, street.Grid.Joined(before, behind, 8192)));
            string? hand = street.Uses.WouldRefuse(neighbour, "loaf")?.Why;
            Assert.True(open ? hand is null || hand.StartsWith("It is ") : hand is not null, hand);
            // They would be what the player points at.
            street.Roster.Walk(neighbour, new(9, 0, 8), 0);
            stage.Player.LookAt(loaf);
            Assert.Equal((open, open), (open, Point(stage).Pointing.At?.Id == "loaf"));
            stage.Sight.Look(stage.Player.Gaze, stage.Played);
            Assert.Equal((open, open), (open, stage.Sight.Known.Any(one => one.Thing.Id == "loaf" && one.InView)));
            // Somebody inside is as good as alone.
            street.Roster.Walk(neighbour, behind, 0);
            Assert.Equal((open, open), (open, !street.Ground.Barriers.Stops(Reaching.Look, stage.Player.Eyes, street.Roster.StandingOf(neighbour).Middle + Vector3.UnitY * .5f)));
        }
        Assert.Empty(street.Warned);
    });

    /// <summary>"You come to a shop at night": what it says, what there is to do about it, and that a try in vain is remembered.</summary>
    [Fact]
    public void A_locked_shop_says_when_it_opens_and_there_are_several_ways_past_its_lock() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        KeyLock shop = Part<KeyLock>(street, "shop-door"), house = Part<KeyLock>(street, "house-door");
        // The keeper is still indoors, locks up and lets the shutter down.
        ActorId keeper = street.Of("keeper");
        street.Roster.Walk(keeper, StreetMap.Rooms[0].In, 0);
        Assert.Null(street.Uses.Begin(keeper, "shop-door", "lock"));
        street.Opening("shutter").Close();
        Wait(stage, 1.7f);

        Stand(stage, "shop-door");
        Hands hands = Point(stage);
        Assert.Equal("Open: Locked. They open at eight.", hands.Shown);
        Assert.Equal("Locked. They open at eight.", Tap(hands)?.Why);
        Assert.Null(stage.Ask(new("deal", "shop-door")));
        Assert.Equal(["Open", "Knock", "Pick the lock (the shop's)", "Break it down (the shop's)"], hands.Key.Shown.Select(use => use.Words));
        Assert.Equal([false, false, true, true], hands.Key.Shown.Select(use => use.Minded));
        hands.Key.Close();
        Assert.Null(stage.Ask(new("knock", "shop-door")));
        Assert.Equal("The keeper calls: \"Come in!\"", street.Outcome);

        Assert.Null(stage.Ask(new("pick", "shop-door")));
        Wait(stage, 2.1f);
        Assert.Equal("Nothing comes of it: This lock is beyond you. An easier one might teach you how.", street.Outcome);
        Assert.Equal("You have tried, and have learned nothing since.", stage.Ask(new("pick", "shop-door"))?.Why);
        // The shutter has the same lock, and what was tried at the door counts there.
        Stand(stage, "shutter");
        Assert.Equal("Open: Locked. They open at eight.", Point(stage).Shown);
        Assert.Equal("You have tried, and have learned nothing since.", stage.Ask(new("pick", "shutter"))?.Why);

        // The house's lock is an easier one, and after a reload they still know what it taught them.
        house.Turn(locked: true);
        Stand(stage, "house-door");
        Assert.Null(stage.Ask(new("pick", "house-door")));
        Wait(stage, 2.1f);
        Assert.False(house.Locked);
        stage.Reload();
        street = Still(stage);
        Assert.False(Part<KeyLock>(street, "house-door").Locked);
        Assert.True(Part<KeyLock>(street, "shop-door").Locked);
        Stand(stage, "shutter");
        Assert.Null(stage.Ask(new("pick", "shutter")));
        Wait(stage, 2.1f);
        Assert.False(Part<KeyLock>(street, "shop-door").Locked);
        Stand(stage, "shop-door");
        Assert.Equal("E: Open (hold for more)", Point(stage).Shown);
        Assert.Empty(street.Warned);
    });

    /// <summary>"Breaking it is loud, and the street hears." What is left hangs open for good, and the lock of the house is as it was.</summary>
    [Fact]
    public void A_door_is_broken_in_blow_by_blow_and_the_street_hears() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Part<KeyLock>(street, "house-door").Turn(locked: true);
        Part<Bar>(street, "house-door").Restore("up");
        for (int blow = 1; blow <= 3; blow++)
        {
            Assert.False(street.Opening("house-door").State == Opened.ForGood);
            Stand(stage, "house-door");
            Assert.Null(stage.Ask(new("break", "house-door")));
            Wait(stage, 1.1f);
        }
        Wait(stage, 1);
        Assert.Equal(Opened.ForGood, street.Opening("house-door").State);
        List<RustyWorlds.Playing.Happening> all = [];
        street.HappenedSince(0, all);
        Assert.Equal(3, all.Count(one => one is { With: "break", What: "began", Sound: "somebody breaking down a door", Carries: 30 }));
        Assert.True(Part<KeyLock>(street, "house-door").Locked);
        stage.Reload();
        street = Still(stage);
        Assert.Equal((Opened.ForGood, 1), (street.Opening("house-door").State, street.Opening("house-door").Far));
    });

    /// <summary>It is locked between the words and the key, and between two visits.</summary>
    [Fact]
    public void What_was_true_of_a_door_a_moment_ago_does_not_count() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Stand(stage, "house-door");
        Hands hands = Point(stage);
        Assert.Equal("E: Open (hold for more)", hands.Shown);
        Assert.Null(hands.Key.Update(true, Step));
        Part<KeyLock>(street, "house-door").Turn(locked: true);
        Assert.Equal("Locked. They are up at seven.", hands.Key.Update(false, Step)?.Why);
        Assert.True(street.Opening("house-door").Shut);
        // With the spare key from the well it is another matter.
        Stand(stage, "key", new(3.3f, 0, 2.2f));
        Assert.Null(stage.Ask(new("take", "key")));
        Stand(stage, "house-door");
        Assert.Equal("E: Open (hold for more)", Point(stage).Shown);
        Assert.Null(stage.Ask(new("unlock", "house-door")));
        Assert.Null(stage.Ask(new("lock", "house-door")));
        Assert.Null(Tap(hands));
        Assert.Equal(Opened.Opening, street.Opening("house-door").State);
    });

    /// <summary>Wandering #11260, #11289: out of the town by it, never in, and then it is open to everybody.</summary>
    [Fact]
    public void The_small_door_in_the_wall_opens_from_inside_only_and_then_for_good() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        ActorId neighbour = street.Of("neighbour");
        Stand(stage, "postern", FromBehind["postern"]);
        Assert.Equal("Open: It doesn't open from out here.", Point(stage).Shown);
        Assert.Equal("It doesn't open from out here.", stage.Ask(new("open", "postern"))?.Why);
        street.Roster.Walk(neighbour, FromBehind["postern"], 0);
        Assert.Equal("It doesn't open from out here.", street.Uses.Begin(neighbour, "postern", "open")?.Why);
        Assert.Null(Do(street, "postern", "open"));
        Wait(stage, 1);
        Stand(stage, "postern", FromBehind["postern"] with { X = 4.6f });
        Assert.Equal("It stands open, and nothing shuts it any more.", stage.Ask(new("use", "postern"))?.Why);
        Assert.True(street.Grid.Joined(Beside["postern"], FromBehind["postern"], 8192));
        stage.Reload();
        street = Still(stage);
        Assert.Equal(Opened.ForGood, street.Opening("postern").State);
    });

    /// <summary>
    /// "You shut a door on them": what has no hands stays out, and whoever has them comes in unless it is barred. The fox is
    /// after the bread that the player has taken into the house.
    /// </summary>
    [Fact]
    public void A_shut_door_keeps_out_the_fox_and_a_bar_keeps_out_the_neighbour() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        ActorId fox = street.Of("fox"), neighbour = street.Of("neighbour"), keeper = street.Of("keeper");
        foreach (ActorId who in (ActorId[])[neighbour, keeper]) if (street.Roster.TryGet(who, out Actor? actor)) actor.Remove<IMind>();
        street.Roster.Walk(keeper, new(9, 0, 8), 0);
        street.Roster.Walk(neighbour, new(9, 0, 5), 0);
        Stand(stage, "bag");
        Assert.Null(stage.Ask(new("take", "bag")));
        stage.Player.Place(new(9, .02f, 0), 0);
        street.Raise(true);
        Wait(stage, 12);
        Room house = StreetMap.Rooms[1];
        Vector3 where = street.Roster.StandingOf(fox).Feet;
        Assert.True(where.Z > StreetMap.WallZ && !house.Has(where), $"The fox is at {where}.");
        street.Roster.Walk(fox, house.Out + Vector3.UnitZ * .3f, 0);
        Assert.Equal("That takes hands.", street.Uses.Begin(fox, "house-door", "open")?.Why);

        Part<Bar>(street, "house-door").Restore("up");
        street.Roster.Walk(neighbour, house.Out, 0);
        Assert.Equal("It is barred.", street.Uses.Begin(neighbour, "house-door", "open")?.Why);
        Stand(stage, "house-door", house.In);
        Assert.Equal("E: Take the bar off (hold for more)", Point(stage).Shown);
        stage.Player.Place(new(9, .02f, 0), 0);
        // So they have to break it down, and then it keeps nobody out.
        for (int blow = 1; blow <= 3; blow++)
        {
            Assert.True(street.Opening("house-door").Shut);
            Assert.Null(street.Uses.Begin(neighbour, "house-door", "break"));
            Wait(stage, 1.1f);
        }
        street.Roster.Walk(neighbour, new(9, 0, 5), 0);
        Wait(stage, 5);
        Assert.True(house.Has(street.Roster.StandingOf(fox).Feet));
    });

    /// <summary>
    /// A dozen people go in and out at the inn while somebody keeps shutting its door, with a bag on the threshold. It shuts on
    /// nobody, nobody stands in it when it has, nobody is put aside, and the bag is.
    /// </summary>
    [Fact]
    public void A_door_shuts_on_nobody_in_a_crowd() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        street.Roster.Walk(street.Of("keeper"), new(9, 0, 5), 0);
        Openable door = street.Opening("inn-door");
        Room inn = StreetMap.Rooms[2];
        List<ActorId> crowd = [];
        for (int i = 0; i < 12; i++)
        {
            ActorId who = street.Roster.Make(ActorOrigin.Made("passer-by", StreetMap.Street, (ulong)i), new Spot(StreetMap.Street, (i % 2 == 0 ? new Vector3(-2.4f, 0, 5.6f) : new(-9.5f, 0, 6.4f)) + new Vector3(i / 4 * .8f, 0, i % 4 / 2 * 1.4f)));
            crowd.Add(who);
        }
        stage.Step(default, Step);
        for (int i = 0; i < crowd.Count; i++) if (street.Roster.TryGet(crowd[i], out Actor? actor)) actor.Add<IMind>(new ToAndFro(new(-3, 0, 6.65f), new(-8, 0, 6.65f), rest: 6 + i * .25f));
        Dictionary<ActorId, Vector3> stood = crowd.ToDictionary(who => who, who => street.Roster.StandingOf(who).Feet);
        (Vector3 min, Vector3 max) = (StreetMap.InnDoor.Box.Centre - StreetMap.InnDoor.Box.Size / 2, StreetMap.InnDoor.Box.Centre + StreetMap.InnDoor.Box.Size / 2);
        Assert.True(street.Things.Move("bag", new Spot(StreetMap.Street, new(-5.65f, .175f, 6.4f))));
        (int shut, int waited) = (0, 0);
        bool was = true;
        for (int step = 0; step < 3600; step++)
        {
            if (step % 60 == 0) door.Close();
            if (door.Shut && step % 90 == 0) door.Open();
            stage.Step(default, Step);
            if (door.Waits) waited++;
            if (door.Shut && !was) shut++;
            was = door.Shut;
            foreach (ActorId who in crowd)
            {
                Vector3 now = street.Roster.StandingOf(who).Feet;
                Assert.True(Vector3.Distance(now, stood[who]) < .12f, $"{who} was put from {stood[who]} to {now} at step {step}.");
                stood[who] = now;
                if (door.Shut) Assert.True(Vector3.Distance(now, Vector3.Clamp(now, min, max)) > .29f, $"{who} stands in the shut door at {now} at step {step}.");
            }
        }
        Assert.True(shut > 3 && waited > 60, $"It shut {shut} times and waited {waited} steps.");
        // The bag was on the threshold, and doesn't lie in the door.
        Assert.True(street.Things.TryGet("bag", out Usable bag));
        Assert.True(MathF.Abs(bag.Placed.At.X + 5.65f) > .24f, $"The bag is at {bag.Placed.At}.");
        Assert.Contains(crowd, who => inn.Has(stood[who]));
        Assert.Empty(street.Warned);
    });

    /// <summary>Goes from one place to another and back, whatever is between, and rests a while at either end.</summary>
    private sealed class ToAndFro(Vector3 one, Vector3 other, float rest) : IMind
    {
        private bool back;
        private float left;

        public Wish Choose(Knowing knowing)
        {
            if ((left -= knowing.Seconds) > 0) return new Wish();
            Vector3 to = back ? one : other;
            if (Vector2.Distance(new(to.X, to.Z), new(knowing.Here.Feet.X, knowing.Here.Feet.Z)) < 1.2f) (back, left) = (!back, rest);
            return new Wish(Way.To, to);
        }
    }

    /// <summary>
    /// From nine in the morning to ten the next: the shop shuts and opens again, everybody goes home and locks up, and nobody is
    /// ever locked out or stuck.
    /// </summary>
    [Fact]
    public void A_day_in_the_street() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        (Room shop, Room house, Room inn) = (StreetMap.Rooms[0], StreetMap.Rooms[1], StreetMap.Rooms[2]);
        Vector3 player = new(8, 0, 9);
        List<string> hours = [];
        int last = 9;
        while (hours.Count < 25)
        {
            street.Step(Long, player, 0);
            if ((int)street.Hours.Hour == last) continue;
            last = (int)street.Hours.Hour;
            Vector3 keeper = street.Roster.StandingOf(street.Of("keeper")).Feet, neighbour = street.Roster.StandingOf(street.Of("neighbour")).Feet;
            hours.Add($"{last}: shutter {street.Opening("shutter").State}, shop {(Part<KeyLock>(street, "shop-door").Locked ? "locked" : "unlocked")}, house {(Part<KeyLock>(street, "house-door").Locked ? "locked" : "unlocked")}{(Part<Bar>(street, "house-door").Up ? " and barred" : "")}, "
                + $"keeper {(inn.Has(keeper) ? "at the inn" : shop.Has(keeper) ? "in the shop" : "out")}, neighbour {(house.Has(neighbour) ? "at home" : "out")}");
        }
        string all = string.Join('\n', hours);
        foreach (int hour in Enumerable.Range(0, 24))
        {
            string at = hours.First(one => one.StartsWith($"{hour}: "));
            if (hour is >= 10 and < 20) Assert.True(at.Contains("shutter Open, shop unlocked, house unlocked,"), all);
            if (hour is >= 22 or < 7) Assert.True(at.EndsWith("shutter Shut, shop locked, house locked and barred, keeper at the inn, neighbour at home"), all);
        }
        Assert.True(hours[^1].StartsWith("10: shutter Open, shop unlocked, house unlocked,"), all);
        List<RustyWorlds.Playing.Happening> happened = [];
        street.HappenedSince(0, happened);
        Assert.DoesNotContain(happened, one => one.What is "failed" or "broken off");
        // The next day goes on as the first did.
        long count = street.Happened;
        for (int i = 0; i < 60 / Long; i++) street.Step(Long, player, 0);
        Assert.True(street.Happened > count + 5);
        Assert.Empty(street.Warned);
    });

    /// <summary>What the page and a typed line say while a door waits for somebody, and that it goes on by itself.</summary>
    [Fact]
    public void A_door_that_waits_for_you_says_so() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Stand(stage, "inn-door");
        Assert.Null(stage.Ask(new("open", "inn-door")));
        Wait(stage, 1);
        Assert.Null(stage.Ask(new("shut", "inn-door")));
        stage.Player.Place(new(-5.65f, .02f, 6.65f), 0);
        Wait(stage, 2);
        Assert.Equal((Opened.Shutting, true), (street.Opening("inn-door").State, street.Opening("inn-door").Waits));
        Assert.Contains("The inn-door waits: somebody is in the way.", stage.Notice);
        List<RustyWorlds.Playing.Fact> facts = [];
        stage.Scene.Describe("inn-door", facts);
        Assert.Contains(facts, fact => fact.Words == "shutting, with somebody in the way");
        Vector3 stood = stage.Player.Feet;
        Assert.True(Vector3.Distance(stood, new(-5.65f, 0, 6.65f)) < .1f, $"The door put them to {stood}.");
        Stand(stage, "inn-door");
        Wait(stage, 1);
        Assert.True(street.Opening("inn-door").Shut);
        Assert.DoesNotContain("waits", stage.Notice);
    });

    /// <summary>People look after their own doors: whoever left them open in the evening, at night they are shut, locked and barred.</summary>
    [Fact]
    public void Whoever_left_a_door_open_it_is_shut_for_the_night() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        while (street.Hours.Hour < 19.9) street.Step(Long, new(8, 0, 9), 0);
        foreach (string door in (string[])["shop-door", "house-door"]) street.Opening(door).Open();
        while (street.Hours.Hour < 22) street.Step(Long, new(8, 0, 9), 0);
        Assert.Equal((Opened.Shut, true), (street.Opening("shop-door").State, Part<KeyLock>(street, "shop-door").Locked));
        Assert.Equal((Opened.Shut, true), (street.Opening("house-door").State, Part<Bar>(street, "house-door").Up));
        Assert.True(StreetMap.Rooms[1].Has(street.Roster.StandingOf(street.Of("neighbour")).Feet));
    });

    /// <summary>Every door as it stood, its lock and what was tried on it, the bar and the hour.</summary>
    [Fact]
    public void A_save_has_the_doors_as_they_stood() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Assert.Empty(street.Save().Things.Changed);
        Part<KeyLock>(street, "house-door").Turn(locked: true);
        Part<KeyLock>(street, "house-door").Failed(street.Player, new("pick", ""), 0);
        Part<Bar>(street, "house-door").Restore("up");
        street.Opening("inn-door").Open();
        street.Opening("shutter").Close();
        Wait(stage, .4f);
        Assert.Equal((Opened.Opening, Opened.Shutting), (street.Opening("inn-door").State, street.Opening("shutter").State));
        string kept = Of(street);
        stage.Reload();
        Crossroads.Street.Street again = Still(stage);
        Assert.Equal(kept, Of(again));
        Wait(stage, 1.7f);
        Assert.Equal((Opened.Open, Opened.Shut), (again.Opening("inn-door").State, again.Opening("shutter").State));

        static string Of(Crossroads.Street.Street street) => $"{street.Hours.Hour:0.000} {string.Join('\n', street.Things.Read().Changed.Select(one => $"{one.Id} {string.Join(',', one.Parts.OrderBy(part => part.Key))}"))}";
    });
}
