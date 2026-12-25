using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places;

/// <summary>The one way from place to place: what is asked and told, in what order, and what a trip leaves behind that fails.</summary>
public sealed class CrossingsTests
{
    private static readonly Spot Street = new(Parish.Village, new(30, 0, 3)), Moor = TripGame.Moor;

    /// <summary>
    /// Everyone goes at once: by the time anybody is told, all of them stand there. Then the old ground goes, and only then does
    /// whoever asked hear that they have arrived.
    /// </summary>
    [Fact]
    public void Everyone_is_moved_before_anyone_is_told_and_whoever_asked_hears_last()
    {
        List<Vector3> stood = [];
        TripGame? now = null;
        ActorId guard = default;
        using TripGame game = now = new TripGame(also: [new AsTheyLeave("where they are by then", _ => stood.AddRange(now!.InLand(now.Player), now.InLand(guard)))]);
        game.Begin(Street);
        guard = game.Hire("guard", new(2, 0, 0));
        ActorId stays = game.Game.Put("child", Street with { Feet = new(20, 0, 20) });
        Assert.Null(game.Crossings.Ask(game.To(Moor)));
        game.Update(5);
        Assert.Empty(game.Told);
        game.Makings[0].Now = Readiness.Ready;
        game.Update();
        string there = game.Atlas.At(Moor).Name;
        Assert.Equal([
            "the origin moves",
            $"{game.Player} leaves village", $"{game.Player} enters {there}", $"{guard} leaves village", $"{guard} enters {there}",
            "the old ground goes", "a spell: Arrived"], game.Told);
        Assert.All(stood.Chunk(2), pair => Assert.Equal([Moor.Feet, Moor.Feet + Vector3.UnitX], pair));
        Assert.Equal((Moor.Feet, Moor.Feet + Vector3.UnitX), (game.InLand(game.Player), game.InLand(guard)));
        Assert.Null(game.Crossings.UnderWay);
        Assert.False(game.Crossings.HoldsWorld);
        // Whoever was left there is away, and is known to be where they stood.
        Assert.Equal((Presence.Away, new Vector3(20, 0, 20)), (game.Roster.PresenceOf(stays), game.InLand(stays)));
        Assert.Equal((Ground.Elsewhere, Ground.Ready), (game.Grounds.GroundAt(Street), game.Grounds.GroundAt(Moor)));
        // The guard goes with them still, and walks after them.
        Assert.Equal((Presence.Awake, game.Player), (game.Roster.PresenceOf(guard), game.Game.Game.Ledger.Read().Entries.Single(entry => entry.Id == guard).Where!.With));
    }

    /// <summary>
    /// A crossing that fails is tried at every step at which it can. Everyone is where they were to the last digit, awake and with
    /// all their parts, what was bound to them is bound still, nobody was told anything, and whoever asked is told why.
    /// </summary>
    [Theory]
    [InlineData("the door says no", null)]
    [InlineData("it never gets ready", "NeverReady, the bridge is down")]
    [InlineData("beaten meanwhile", "CalledOff, you were beaten")]
    [InlineData("another trip instead", "Replaced")]
    [InlineData("no floor", "NoRoom, the player")]
    [InlineData("no room for one who must fit", "NoRoom, the guard")]
    [InlineData("found room where nothing is loaded", "NoRoom, the player")]
    [InlineData("the law comes first", "Refused, a guard has you by the arm")]
    [InlineData("the origin can't be prepared", "OriginRefused, *")]
    [InlineData("the origin can't be moved", "OriginRefused, *")]
    public void A_trip_that_fails_at_any_step_leaves_everything_as_it_was(string fails, string? ends)
    {
        using TripGame game = new();
        game.Begin(Street);
        ActorId guard = game.Hire("guard", new(2, 0, .1f)), other = game.Game.Put("child", Street with { Feet = new(20.3f, 0, 20.7f) });
        Hold hold = new();
        game.Roster.Ties.Bind(game.Player, hold);
        game.Roster.Ties.Bind(guard, hold);
        string was = Everything();
        game.Refusing = _ => fails == "the door says no" ? "The door is shut." : null;
        Assert.Equal(fails == "the door says no" ? "The door is shut." : null, game.Crossings.Ask(game.To(Moor)));
        if (ends is null)
        {
            Assert.Empty(game.Makings);
            game.Crossings.Step();
            Assert.Empty(game.Told);
            Assert.Equal(was, Everything());
            return;
        }
        game.Crossings.Step();
        Assert.Equal(was, Everything());
        Making place = game.Makings[0];
        switch (fails)
        {
            case "it never gets ready":
                place.Now = Readiness.Never("the bridge is down");
                break;
            case "beaten meanwhile":
                Assert.True(game.Crossings.CallOff("you were beaten"));
                Assert.False(game.Crossings.CallOff("again"));
                break;
            case "another trip instead":
                Assert.Null(game.Crossings.Ask(new Trip("a door", Street)));
                break;
            case "no floor":
                (place.Now, game.Finds) = (Readiness.Ready, (_, _, _) => null);
                break;
            case "no room for one who must fit":
                game.Along = (_, along) => along[0] = along[0] with { MustFit = true };
                (place.Now, game.Finds) = (Readiness.Ready, (who, near, _) => who.Who == game.Player ? near : null);
                break;
            case "found room where nothing is loaded":
                (place.Now, game.Finds) = (Readiness.Ready, (_, near, _) => near with { Feet = near.Feet + new Vector3(500, 0, 0) });
                break;
            case "the law comes first":
                (place.Now, game.Refusing) = (Readiness.Ready, _ => "a guard has you by the arm");
                break;
            case "the origin can't be prepared":
                (place.Now, game.Origins.RefusesToPrepare) = (Readiness.Ready, true);
                break;
            case "the origin can't be moved":
                (place.Now, game.Origins.RefusesToCommit) = (Readiness.Ready, true);
                break;
        }
        if (fails != "another trip instead") game.Crossings.Step();
        ends = ends.Replace("the player", $"{game.Player}").Replace("the guard", $"{guard}");
        Assert.Equal(["the new ground goes", $"a spell: {ends}"], game.Told.Select(line => ends.EndsWith('*') && line.StartsWith($"a spell: {ends[..^1]}") ? $"a spell: {ends}" : line));
        Assert.Equal(was, Everything());
        Assert.Equal(Ground.Elsewhere, game.Grounds.GroundAt(Moor));
        Assert.Equal((0, 0), (game.Origins.Ready, hold.Told));
        if (fails == "another trip instead") return;
        Assert.Null(game.Crossings.UnderWay);
        // And they can go once whatever was wrong is right.
        (game.Refusing, game.Origins.RefusesToPrepare, game.Origins.RefusesToCommit) = (_ => null, false, false);
        (game.Along, game.Finds, game.AtOnce) = ((_, _) => { }, (_, near, taken) => near with { Feet = near.Feet + new Vector3(taken.Count, 0, 0) }, Readiness.Ready);
        Assert.Null(game.Crossings.Ask(game.To(Moor)));
        game.Crossings.Step();
        Assert.Equal((Moor.Feet, "a spell: Arrived"), (game.InLand(game.Player), game.Told[^1]));

        string Everything() => string.Join("\n", new[] { game.Player, guard, other }.Select(who =>
        {
            Assert.True(game.Roster.TryGet(who, out Actor? actor));
            return $"{who} {game.Roster.PresenceOf(who)} {game.Roster.Where(who)} {game.Roster.StandingOf(who)} {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(actor)} {game.Roster.Ties.Of(who).Count}";
        })) + $"\n{game.Grounds.SceneOffset(Parish.Land)} {game.Roster.Now} {game.Crossings.HoldsWorld} {game.Grounds.GroundAt(Street)}";
    }

    /// <summary>Another trip takes the place of one that isn't ready, and one that is refused does not.</summary>
    [Fact]
    public void A_second_trip_replaces_the_first_only_if_it_may_begin()
    {
        using TripGame game = new();
        game.Begin(Street);
        Trip first = game.To(Moor), second = game.To(new Spot(Parish.Land, new(-5000, 0, 0)), "a journey");
        Assert.Null(game.Crossings.Ask(first));
        game.Refusing = trip => trip.Why == "a journey" ? "It is night." : null;
        Assert.Equal("It is night.", game.Crossings.Ask(second));
        Assert.Same(first, game.Crossings.UnderWay);
        Assert.Empty(game.Told);
        game.Refusing = _ => null;
        Assert.Null(game.Crossings.Ask(second));
        Assert.Same(second, game.Crossings.UnderWay);
        Assert.Equal(["the new ground goes", "a spell: Replaced"], game.Told);
        // The first being ready after all changes nothing.
        game.Makings[0].Now = Readiness.Ready;
        game.Update(3);
        Assert.Equal(Street.Feet, game.InLand(game.Player));
        game.Makings[1].Now = Readiness.Ready;
        game.Update();
        Assert.Equal((new Vector3(-5000, 0, 0), "a journey: Arrived"), (game.InLand(game.Player), game.Told[^1]));
    }

    /// <summary>The second is made ready first, so what both need of the ground isn't let go and loaded again.</summary>
    [Fact]
    public void Ground_that_two_trips_need_is_kept_when_one_replaces_the_other()
    {
        using TripGame game = new();
        game.Begin(Street);
        game.Crossings.Ask(game.To(Moor));
        game.Makings[0].Stretch.Ready = true;
        int squares = game.Atlas.SquareCount;
        List<Ground> between = [];
        game.Crossings.Ask(new Trip("a spell again", Moor) { Then = _ => { } });
        Assert.Equal(squares, game.Atlas.SquareCount);
        Assert.Equal(Ground.Loading, game.Grounds.GroundAt(Moor));
    }

    /// <summary>
    /// Whoever comes after stays in the player's company without being seen, is asked in about once a second, and comes when there is
    /// room. A mount that must fit goes with its rider, and somebody who is nobody's company stays behind.
    /// </summary>
    [Fact]
    public void Company_without_room_comes_later_and_nobody_is_lost()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Begin(Street);
        ActorId hireling = game.Hire("guard", new(1, 0, 0)), page = game.Game.Put("child", Street with { Feet = Street.Feet + new Vector3(0, 0, 1) }), prisoner = game.Game.Put("guard", Street with { Feet = Street.Feet + new Vector3(0, 0, 2) });
        // The page goes with the hireling, and so with the player.
        game.Roster.Send(page, Whereabouts.InCompanyOf(hireling));
        game.Game.Step();
        ActorId horse = game.Game.Put("child", Street with { Feet = Street.Feet + new Vector3(2, 0, 0) });
        game.Along = (_, along) =>
        {
            Assert.Equal([hireling, page], along.Select(one => one.Who));
            Assert.Equal([Hamlet.Person, new(.2f, 1.1f)], along.Select(one => one.Body));
            along.Add(new(horse, new(.5f, 1.6f), MustFit: true));
            along.Add(new(prisoner, Hamlet.Person));
        };
        bool room = false;
        game.Finds = (who, near, taken) => who.Who == game.Player || who.Who == horse ? near with { Feet = near.Feet + new Vector3(0, 0, taken.Count) } : null;
        game.Game.Game.FindsRoom = (who, near, _) => room ? near with { Feet = near.Feet + new Vector3(2, 0, 0) } : null;
        Assert.Null(game.Crossings.Ask(game.To(Moor)));
        game.Crossings.Step();
        Assert.Equal((Moor.Feet, Moor.Feet + Vector3.UnitZ), (game.InLand(game.Player), game.InLand(horse)));
        Assert.All(new[] { hireling, page, prisoner }, who => Assert.Equal(Presence.Away, game.Roster.PresenceOf(who)));
        // One of them is with you, though nobody sees them, and the other is where they were.
        Assert.Equal((Moor.Feet, Moor.Feet, Street.Feet + new Vector3(0, 0, 2)), (game.InLand(hireling), game.InLand(page), game.InLand(prisoner)));

        game.Game.Game.Told.Clear();
        for (int i = 0; i < 180; i++) game.Update();
        Assert.InRange(game.Game.Game.Told.Count(line => line == $"{hireling} had no room"), 2, 3);
        room = true;
        for (int i = 0; i < 150; i++) game.Update();
        Assert.Equal((Presence.Awake, Presence.Awake), (game.Roster.PresenceOf(hireling), game.Roster.PresenceOf(page)));
        Assert.Equal(Moor.Feet + new Vector3(2, 0, 0), game.InLand(hireling));
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(prisoner));
    }

    /// <summary>
    /// Company that nobody sees is only measured for a trip. While it can still be refused they aren't caught up, so nobody's wounds
    /// heal by asking, and nothing about them is kept. Once they come they are caught up on all of it.
    /// </summary>
    [Fact]
    public void Company_out_of_sight_is_as_it_was_after_a_trip_that_fails()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Begin(Street);
        ActorId hireling = game.Hire("guard", new(1, 0, 0));
        game.Game.Game.Harm.Hurt(hireling, new Blow(4, "a fall"));
        List<BodySize> looked = [];
        game.Finds = (who, near, _) =>
        {
            if (who.Who != hireling) return near;
            looked.Add(who.Body);
            return null;
        };
        game.Crossings.Ask(game.To(Moor));
        game.Crossings.Step();
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(hireling));
        // Less than the second after which they are asked in again.
        game.Update(30);
        string was = Everything();
        game.Game.Game.Told.Clear();
        int asked = 0;
        game.Refusing = _ => asked++ == 0 ? null : "a guard has you by the arm";
        Assert.Null(game.Crossings.Ask(game.To(Street)));
        game.Crossings.Step();
        Assert.Equal("a spell: Refused, a guard has you by the arm", game.Told[^1]);
        Assert.Equal([Hamlet.Person, Hamlet.Person], looked);
        Assert.Empty(game.Game.Game.Told);
        Assert.Equal(was, Everything());

        game.Finds = (_, near, taken) => near with { Feet = near.Feet + new Vector3(taken.Count, 0, 0) };
        game.Refusing = _ => null;
        game.Crossings.Ask(game.To(Street));
        game.Crossings.Step();
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(hireling));
        Assert.Single(game.Game.Game.Told, line => line.StartsWith($"{hireling} caught up", StringComparison.Ordinal));

        string Everything() => JsonSerializer.Serialize(game.Game.Game.Ledger.Read(), new JsonSerializerOptions { IncludeFields = true });
    }

    /// <summary>
    /// Dagger #10885 and #10333: while the ground of a trip that holds the world is loaded nothing happens to anyone, and if it can't be, play
    /// goes on where you stand. Without ground under the player the world is held whatever became of the trip.
    /// </summary>
    [Fact]
    public void Nothing_attacks_you_while_the_ground_is_loading()
    {
        using TripGame game = new(minds: trade => trade == "guard" ? new OneWish("cut") : null);
        game.Begin(Street);
        ActorId wolf = game.Game.Put("guard", Street with { Feet = Street.Feet + new Vector3(0, 0, 1) });
        PlayTime play = new();
        play.Holds("the way there", () => game.Crossings.HoldsWorld);
        game.Crossings.Ask(game.To(Moor, holds: true));
        double whole = game.Game.Game.LifeOf(game.Player), then = game.Roster.Now;
        Go(600);
        Assert.Equal((whole, then, "the way there"), (game.Game.Game.LifeOf(game.Player), game.Roster.Now, play.HeldBy));
        game.Makings[0].Now = Readiness.Never("no such ground");
        Go(1);
        Assert.True(play.Goes);
        Go(120);
        double left = game.Game.Game.LifeOf(game.Player);
        Assert.InRange(left, 1, whole - 1);

        // The same with a trip that is played on through: the wolf bites until they are gone, and not a moment after.
        game.Crossings.Ask(game.To(Moor));
        Go(60);
        double bitten = game.Game.Game.LifeOf(game.Player);
        Assert.InRange(bitten, 0, left - 1);
        game.Makings[1].Now = Readiness.Ready;
        Go(120);
        Assert.Equal((bitten, Moor.Feet, Presence.Away), (game.Game.Game.LifeOf(game.Player), game.InLand(game.Player), game.Roster.PresenceOf(wolf)));

        game.Here!.Ready = false;
        Assert.Equal("the way there", play.HeldBy);
        game.Here.Ready = true;
        Assert.Null(play.HeldBy);

        void Go(int updates)
        {
            for (int i = 0; i < updates; i++)
            {
                if (play.Goes) game.Game.Step();
                game.Crossings.Step();
            }
        }
    }

    /// <summary>Wandering #11514: nobody knows yet where the street of a town will be, and the trip ends in it all the same.</summary>
    [Fact]
    public void A_town_that_isnt_built_yet_says_where_its_street_is_once_it_is()
    {
        using TripGame game = new();
        game.Begin(Street);
        Place town = game.Atlas.Joined("Ashford", game.Atlas[Parish.Land], new Bounds(new(0, -5, 0), new(80, 20, 80)), new(6000, 0, 0));
        Assert.Null(game.Crossings.Ask(new Trip("a journey", "Ashford") { Then = end => game.Told.Add($"a journey: {end.How}") }));
        game.Update();
        Assert.Throws<InvalidOperationException>(() =>
        {
            game.Makings[0].Now = Readiness.Ready;
            game.Update();
        });
        game.Makings[0].Now = Readiness.ReadyAt(new Spot("Ashford", new(41, 0, 12)));
        game.Update();
        Assert.Equal(new Spot("Ashford", new(41, 0, 12)), game.Roster.Where(game.Player)!.Value);
        Assert.Equal("a journey: Arrived", game.Told[^1]);
        Assert.Same(town, game.Atlas.At(game.Roster.Where(game.Player)!.Value));
    }

    /// <summary>Wandering #11390: the player walks on for as long as a far place takes, and is taken from wherever they are by then.</summary>
    [Fact]
    public void Play_goes_on_while_a_far_place_is_made_ready()
    {
        using TripGame game = new();
        game.Begin(Street);
        ActorId guard = game.Hire("guard", new(1, 0, 0));
        game.Crossings.Ask(game.To(Moor));
        double then = game.Roster.Now;
        for (int i = 0; i < 300; i++)
        {
            Assert.False(game.Crossings.HoldsWorld);
            game.Game.Go(game.Player, new(.05f, 0, 0));
            game.Update();
            Assert.Equal(Presence.Awake, game.Roster.PresenceOf(game.Player));
        }
        Assert.InRange(game.Roster.Now - then, 4.9, 5.1);
        Assert.InRange(game.InLand(game.Player).X, 44.9f, 45.1f);
        game.Makings[0].Now = Readiness.Ready;
        game.Update();
        Assert.Equal((Moor.Feet, Moor.Feet + Vector3.UnitX), (game.InLand(game.Player), game.InLand(guard)));
    }

    /// <summary>
    /// Dagger #12600: whatever the game is asked before anyone moves may throw, and nobody has been put away for the trip by then. The
    /// guard still stands beside the player, and both get there once the game has mended it.
    /// </summary>
    [Theory]
    [InlineData("whether they may go")]
    [InlineData("how far the place is")]
    [InlineData("who goes along")]
    [InlineData("where there is room")]
    [InlineData("whether they still may")]
    public void An_answer_that_throws_parts_nobody_from_their_company(string asked)
    {
        using TripGame game = new();
        game.Begin(Street);
        ActorId guard = game.Hire("guard", new(1, 0, 0));
        (Spot, Spot) stood = (game.Roster.Where(game.Player)!.Value, game.Roster.Where(guard)!.Value);
        if (asked == "whether they may go") game.Refusing = _ => throw Broken();
        else Assert.Null(game.Crossings.Ask(game.To(Moor)));
        switch (asked)
        {
            case "how far the place is": game.Makings[0].Looking = () => throw Broken(); break;
            case "who goes along": game.Along = (_, _) => throw Broken(); break;
            case "where there is room": game.Finds = (who, near, _) => who.Who == guard ? throw Broken() : near; break;
            case "whether they still may": game.Refusing = _ => throw Broken(); break;
        }
        if (game.Makings.Count > 0) game.Makings[0].Now = Readiness.Ready;
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal("broken", Assert.Throws<InvalidOperationException>(() =>
            {
                if (asked == "whether they may go") game.Crossings.Ask(game.To(Moor));
                else game.Crossings.Step();
            }).Message);
            game.Game.Step();
            Assert.Equal(stood, (game.Roster.Where(game.Player)!.Value, game.Roster.Where(guard)!.Value));
            Assert.Equal((Presence.Awake, Presence.Awake), (game.Roster.PresenceOf(game.Player), game.Roster.PresenceOf(guard)));
            Assert.Empty(game.Told);
        }

        (game.Refusing, game.Along) = (_ => null, (_, _) => { });
        game.Finds = (_, near, taken) => near with { Feet = near.Feet + new Vector3(taken.Count, 0, 0) };
        if (asked == "whether they may go") Assert.Null(game.Crossings.Ask(game.To(Moor)));
        (game.Makings[0].Looking, game.Makings[0].Now) = (null, Readiness.Ready);
        game.Crossings.Step();
        Assert.Equal((Moor.Feet, Moor.Feet + Vector3.UnitX, "a spell: Arrived"), (game.InLand(game.Player), game.InLand(guard), game.Told[^1]));

        static InvalidOperationException Broken() => new("broken");
    }

    /// <summary>
    /// A line of the list that throws is met by whoever has the game step on, as in the list of what time changes. Everyone has arrived
    /// all the same, and whoever asked is told so and doesn't wait for ever.
    /// </summary>
    [Fact]
    public void A_line_that_throws_keeps_nobody_from_arriving()
    {
        using TripGame game = new(also: [new AsTheyEnter("the music", _ => throw new InvalidOperationException("no such tune"))]) { AtOnce = Readiness.Ready };
        game.Begin(Street);
        game.Crossings.Ask(game.To(Moor));
        Assert.Equal("no such tune", Assert.Throws<InvalidOperationException>(game.Crossings.Step).Message);
        Assert.Equal((Moor.Feet, "a spell: Arrived"), (game.InLand(game.Player), game.Told[^1]));
        Assert.Null(game.Crossings.UnderWay);
        game.Update();
    }

    /// <summary>
    /// Wandering d1d65a39: getting unstuck is a trip to where you are, which the roster always knows, so it never ends in the middle of the world.
    /// Company that stands by isn't moved for it, and nobody has left.
    /// </summary>
    [Fact]
    public void Getting_unstuck_puts_you_near_where_you_were()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Begin(Moor);
        ActorId guard = game.Hire("guard", new(1, 0, 0));
        Spot beside = game.Roster.Where(guard)!.Value;
        Hold hold = new();
        game.Roster.Ties.Bind(game.Player, hold);
        game.Finds = (_, near, _) => near with { Feet = near.Feet + new Vector3(0, 0, -.8f) };
        game.Crossings.Ask(game.To(game.Roster.Where(game.Player)!.Value, "stuck"));
        game.Crossings.Step();
        Assert.Equal(Moor.Feet + new Vector3(0, 0, -.8f), game.InLand(game.Player));
        Assert.Equal((beside, 0), (game.Roster.Where(guard)!.Value, hold.Told));
        Assert.Equal(["the origin moves", "the old ground goes", "stuck: Arrived"], game.Told);
        Assert.Throws<ArgumentNullException>(() => new Trip("stuck", default(Spot)));
    }

    /// <summary>What is bound to someone hears that they are carried off while everyone still stands where they stood.</summary>
    [Fact]
    public void What_holds_someone_hears_of_it_before_anyone_is_moved()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Begin(Street);
        ActorId guard = game.Hire("guard", new(1, 0, 0));
        List<(Vector3, Vector3)> stood = [];
        Hold hold = new() { On = () => stood.Add((game.InLand(game.Player), game.InLand(guard))) };
        game.Roster.Ties.Bind(game.Player, hold);
        game.Roster.Ties.Bind(guard, hold);
        game.Crossings.Ask(game.To(Moor));
        game.Crossings.Step();
        (Vector3, Vector3) both = (Street.Feet, Street.Feet + Vector3.UnitX);
        Assert.Equal([both, both], stood);
        Assert.Empty(game.Roster.Ties.Of(guard));
    }

    /// <summary>
    /// Loading a game goes the same way. The player isn't here before their ground is, the world is held until they stand, and they come
    /// into every place around them, from the outside in, with those who keep them company.
    /// </summary>
    [Fact]
    public void A_loaded_game_brings_the_player_in_as_any_trip_does()
    {
        LedgerState<Kept, string> saved;
        Spot hall = new(Parish.Cellar, new(1.3f, 0, 1.7f));
        double now;
        ActorId guard;
        using (TripGame before = new())
        {
            before.Begin(Street);
            guard = before.Hire("guard", new(1, 0, 0));
            before.Game.Game.Harm.Hurt(before.Player, new Blow(3, "a fall"));
            before.AtOnce = Readiness.Ready;
            before.Finds = (_, near, taken) => near with { Feet = near.Feet + new Vector3(0, 0, taken.Count) };
            before.Crossings.Ask(before.To(hall));
            before.Crossings.Step();
            (saved, now) = (before.Game.Game.Ledger.Read(), before.Roster.Now);
        }
        using TripGame game = new(saved: saved, now: now);
        Assert.True(game.Crossings.HoldsWorld);
        Spot kept = game.Roster.Where(game.Player)!.Value;
        Assert.Equal(hall, kept);
        Assert.Null(game.Crossings.Ask(game.To(kept, "a saved game", holds: true)));
        game.Update(10);
        Assert.Equal((Presence.Away, true), (game.Roster.PresenceOf(game.Player), game.Crossings.HoldsWorld));
        game.Makings[0].Now = Readiness.Ready;
        game.Update();
        Assert.Equal((hall, 17d, false), (game.Roster.Where(game.Player)!.Value, game.Game.Game.LifeOf(game.Player), game.Crossings.HoldsWorld));
        Assert.Equal((Presence.Awake, Presence.Awake), (game.Roster.PresenceOf(game.Player), game.Roster.PresenceOf(guard)));
        Assert.Equal([.. new[] { "land", "village", "house", "cellar" }.Select(place => $"{game.Player} enters {place}"), .. new[] { "land", "village", "house", "cellar" }.Select(place => $"{guard} enters {place}"), "the old ground goes", "a saved game: Arrived"], game.Told);
    }

    /// <summary>A trip that begins another when it ends, as a lift does that goes on to the next floor.</summary>
    [Fact]
    public void Whoever_is_told_how_it_ended_may_ask_again()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        game.Begin(Street);
        List<TripOutcome> ends = [];
        Trip second = new("on again", new Spot(Parish.Village, new(5, 0, 5))) { Then = end => ends.Add(end.How) };
        game.Crossings.Ask(new Trip("a lift", Moor) { Then = end => { ends.Add(end.How); Assert.Null(game.Crossings.Ask(second)); } });
        game.Crossings.Step();
        Assert.Equal((Moor.Feet, second), (game.InLand(game.Player), game.Crossings.UnderWay));
        game.Crossings.Step();
        Assert.Equal((new Vector3(5, 0, 5), (Trip?)null), (game.InLand(game.Player), game.Crossings.UnderWay));
        Assert.Equal([TripOutcome.Arrived, TripOutcome.Arrived], ends);
    }

    private sealed class Hold : ITie
    {
        internal int Told { get; private set; }
        internal Action? On { get; init; }

        public bool Ends(ActorId who, Actor actor, Loosening why)
        {
            Told++;
            On?.Invoke();
            return why == Loosening.Moved;
        }
    }
}
