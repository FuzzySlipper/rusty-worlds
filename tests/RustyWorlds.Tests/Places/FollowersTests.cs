using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Places;

/// <summary>Those who are close behind when the player goes through a door, and what is in the air just then.</summary>
public sealed class FollowersTests
{
    private static readonly Spot House = new(Parish.House, new(4, 0, 0), MathF.PI), Cellar = new(Parish.Cellar, new(1, 0, 2), MathF.PI / 2);

    private static Trip Through(TripGame game) => new("go-down", Cellar) { Through = House, HoldsWorld = true, Then = end => game.Told.Add($"through the door: {end.How}") };

    /// <summary>The player by the trapdoor, and a game in which those within six metres of it come after them, at three metres a second.</summary>
    private static TripGame Play()
    {
        TripGame game = new() { AtOnce = Readiness.Ready, Behind = (_, far) => far < 6 ? far / 3 : null };
        game.Begin(House with { Feet = new(4, 0, 1) });
        return game;
    }

    private static ActorId Put(TripGame game, string trade, float aside) => game.Game.Put(trade, House with { Feet = new(4 + aside, 0, 0) });

    private static void Go(TripGame game)
    {
        Assert.Null(game.Crossings.Ask(Through(game)));
        game.Update();
        Assert.Equal(Parish.Cellar, game.Game.PlaceOf(game.Player));
    }

    private static void Pass(TripGame game, float seconds) => game.Update((int)MathF.Round(seconds / ParishGame.Seconds));

    /// <summary>
    /// Each comes as far behind as they were, and is told of like anyone who changes places, though the ground they came from has
    /// gone. Whoever is far off isn't here any more.
    /// </summary>
    [Fact]
    public void Whoever_is_close_behind_comes_a_moment_later_and_whoever_is_far_off_does_not()
    {
        using TripGame game = Play();
        ActorId wolf = Put(game, "guard", 1.5f), slow = Put(game, "captain", -3), far = game.Game.Put("guard", new Spot(Parish.Village, new(30, 0, 30)));
        Dictionary<ActorId, float> asked = [];
        game.Behind = (who, away) => (asked[who] = away) < 6 ? away / 3 : null;
        Go(game);
        Assert.Equal([wolf, slow, far], asked.Keys.Order());
        Assert.Equal((1.5f, 3f), (asked[wolf], asked[slow]), (one, other) => MathF.Abs(one.Item1 - other.Item1) + MathF.Abs(one.Item2 - other.Item2) < .001f);
        Assert.All(asked.Keys, who => Assert.Equal(Presence.Away, game.Roster.PresenceOf(who)));
        game.Told.Clear();
        Pass(game, .4f);
        Assert.Equal((Presence.Away, 0), (game.Roster.PresenceOf(wolf), game.Told.Count));
        Pass(game, .2f);
        Assert.Equal((Presence.Awake, Parish.Cellar, Presence.Away), (game.Roster.PresenceOf(wolf), game.Game.PlaceOf(wolf), game.Roster.PresenceOf(slow)));
        Pass(game, .5f);
        Assert.Equal((Presence.Awake, Cellar.Yaw), (game.Roster.PresenceOf(slow), game.Roster.Where(slow)!.Value.Yaw), (one, other) => one.Item1 == other.Item1 && MathF.Abs(one.Item2 - other.Item2) < .001f);
        Pass(game, 20);
        Assert.Equal((Presence.Away, Parish.Village), (game.Roster.PresenceOf(far), game.Game.PlaceOf(far)));
        Assert.Equal([$"{wolf} enters cellar", $"{slow} enters cellar"], game.Told);
    }

    /// <summary>
    /// Whoever has no room tries again once a second until they have, or until the game says that they have waited long enough. Then
    /// they are where they were, and stay there. While they wait nothing new is made.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whoever_cannot_fit_comes_later_or_not_at_all(bool room)
    {
        using TripGame game = Play();
        ActorId guard = Put(game, "guard", 1.5f);
        Spot was = game.Roster.Where(guard)!.Value;
        List<double> waited = [];
        game.Tires = (_, seconds) =>
        {
            waited.Add(seconds);
            return seconds > 4.5;
        };
        bool full = true;
        game.Finds = (who, near, _) => who.Who == guard && full ? null : near with { Feet = near.Feet + new Vector3(who.Who == guard ? 1 : 0, 0, 0) };
        Go(game);
        Pass(game, 2.8f);
        Assert.Equal([0, 1, 2], waited.Select(seconds => (int)Math.Round(seconds)));
        Assert.Equal((Presence.Away, was), (game.Roster.PresenceOf(guard), game.Roster.Where(guard)!.Value));
        Assert.Equal(0, Memory.Least(5, game.Crossings.Step));
        full = !room;
        Pass(game, 10);
        Assert.Equal(room ? 4 : 6, waited.Count);
        Assert.Equal(room ? (Presence.Awake, Cellar with { Feet = new(2, 0, 2) }) : (Presence.Away, was), (game.Roster.PresenceOf(guard), game.Roster.Where(guard)!.Value));
    }

    /// <summary>Whatever comes between leaves them on their side of the door, or takes them off as it would have anyway.</summary>
    [Theory]
    [InlineData("the player comes back")]
    [InlineData("the player is carried off")]
    [InlineData("they die")]
    [InlineData("they are gone for good")]
    [InlineData("the world is held")]
    [InlineData("it was a spell and no door")]
    [InlineData("the game is saved and loaded")]
    public void Nobody_follows_any_more_when_something_else_comes_between(string what)
    {
        TripGame game = Play();
        ActorId wolf = Put(game, "guard", 1.5f);
        Spot was = game.Roster.Where(wolf)!.Value;
        if (what == "it was a spell and no door")
        {
            Assert.Null(game.Crossings.Ask(new Trip("a spell", Cellar) { HoldsWorld = true }));
            game.Update();
        }
        else Go(game);
        Pass(game, .2f);
        switch (what)
        {
            case "the player comes back":
                game.Behind = (_, _) => null;
                // The game says who belongs to a place that it has loaded, and with them comes whoever was left there.
                game.Crossings.Ask(new Trip("go-up", House with { Feet = new(4, 0, .6f) }) { Through = Cellar, Then = _ => game.Roster.Belong(Parish.House, []) });
                break;
            case "the player is carried off":
                game.Crossings.Ask(game.To(TripGame.Moor));
                break;
            case "they die":
                game.Game.Game.Harm.Hurt(wolf, Blow.Everything("a trap"));
                break;
            case "they are gone for good":
                game.Roster.Remove(wolf, "banished");
                break;
            case "the world is held":
                game.AtOnce = default;
                game.Crossings.Ask(game.To(TripGame.Moor, holds: true));
                break;
            case "the game is saved and loaded":
                (LedgerState<Kept, string> saved, double now) = (game.Game.Game.Ledger.Read(), game.Roster.Now);
                game.Dispose();
                game = new TripGame(saved: saved, now: now) { AtOnce = Readiness.Ready };
                game.Crossings.Ask(game.To(game.Roster.Where(game.Player)!.Value, "a saved game", holds: true));
                break;
        }
        using (game)
        {
            Pass(game, 8);
            Assert.DoesNotContain(game.Told, line => line.StartsWith($"{wolf} enters", StringComparison.Ordinal));
            if (what == "they are gone for good") return;
            Assert.Equal((what == "the player comes back" ? Presence.Awake : Presence.Away, was), (game.Roster.PresenceOf(wolf), game.Roster.Where(wolf)!.Value));
        }
    }

    /// <summary>A pack comes with its leader and isn't asked about one by one, and whoever has no room yet comes in later.</summary>
    [Fact]
    public void Whoever_follows_brings_their_own_company()
    {
        using TripGame game = Play();
        ActorId leader = Put(game, "captain", 2), near = Put(game, "guard", 2.5f), last = Put(game, "child", 3);
        game.Roster.Send(near, Whereabouts.InCompanyOf(leader));
        game.Roster.Send(last, Whereabouts.InCompanyOf(near));
        game.Game.Step();
        List<ActorId> asked = [];
        game.Behind = (who, _) =>
        {
            asked.Add(who);
            return .5;
        };
        bool room = false;
        game.Finds = (who, at, taken) => who.Who == last ? null : at with { Feet = at.Feet + new Vector3(who.Who == game.Player ? 0 : 1 + taken.Count, 0, 0) };
        game.Game.Game.FindsRoom = (_, at, _) => room ? at with { Feet = at.Feet + new Vector3(0, 0, 1) } : null;
        Go(game);
        Assert.Equal([leader], asked);
        Pass(game, .6f);
        Assert.Equal((Presence.Awake, Presence.Awake, Presence.Away), (game.Roster.PresenceOf(leader), game.Roster.PresenceOf(near), game.Roster.PresenceOf(last)));
        Assert.Equal((Parish.Cellar, Parish.Cellar), (game.Game.PlaceOf(leader), game.Game.PlaceOf(near)));
        room = true;
        Pass(game, 2);
        Assert.Equal((Presence.Awake, Parish.Cellar), (game.Roster.PresenceOf(last), game.Game.PlaceOf(last)));
        Assert.Equal(near, game.Game.Game.Ledger.Read().Entries.Single(entry => entry.Id == last).Where!.With);
    }

    /// <summary>
    /// The origin moves nine kilometres in the very step in which the player goes through a door, with an arrow half way to its mark.
    /// Where the ground it flies over stays, it lands on the same spot in the same step as if nobody had gone. Where that goes, it goes too.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_arrow_flies_on_when_the_origin_moves_as_you_go_through_a_door(bool stays)
    {
        (int, double, Vector3) quiet = Shoot(goes: false), moved = Shoot(goes: true);
        if (stays) Assert.Equal(quiet, moved);
        else Assert.Equal((-1, 10d), (moved.Item1, moved.Item2));

        (int Lands, double Left, Vector3 Half) Shoot(bool goes)
        {
            using TripGame game = new(minds: trade => trade == "guard" ? new OneWish("nothing") : null) { AtOnce = Readiness.Ready };
            game.Begin(House with { Feet = new(4, 0, 1) });
            using Stretch? other = stays ? game.Load(new Spot(Parish.Village, new(20, 0, 20))) : null;
            if (other is not null) other.Ready = true;
            ActorId archer = game.Game.Put("guard", new Spot(Parish.Village, new(2, 0, 30))), mark = game.Game.Put("child", new Spot(Parish.Village, new(20, 0, 30)));
            Assert.True(game.Game.Game.Strikes.Begin(archer, "shoot", at: mark));
            Assert.True(game.Roster.TryGet(archer, out Actor? his));
            OneWish mind = (OneWish)his.Get<IMind>();
            game.Update(30);
            Vector3 half = Assert.Single(game.Game.Game.Strikes.Shots.ToArray()).At;
            Vector3 before = game.Grounds.SceneOffset(Parish.Land);
            if (goes) game.Crossings.Ask(new Trip("out of the back door", TripGame.Moor) { Through = House, HoldsWorld = true });
            game.Crossings.Step();
            Assert.Equal(goes, game.Told.Contains("the origin moves"));
            if (goes) Assert.InRange(Vector3.Distance(before, game.Grounds.SceneOffset(Parish.Land)), 9000, 13000);
            for (int i = 1; i < 120; i++)
            {
                game.Update();
                if (mind.Heard.Exists(news => news.Kind == NewsKind.Landed)) return (i, game.Game.Game.LifeOf(mark), half);
            }
            Assert.Equal(0, game.Game.Game.Strikes.Shots.Length);
            return (-1, game.Game.Game.LifeOf(mark) + 5, half);
        }
    }

    /// <summary>
    /// The ground on the other side of the door may stay loaded, and then its people go on with what they do. In the scene they may
    /// even stand where the player does. But they are behind a wall, and nobody sees them until the player is back.
    /// </summary>
    [Fact]
    public void Whoever_is_on_the_ground_you_left_is_not_among_what_you_see()
    {
        using TripGame game = Play();
        ActorId slow = Put(game, "guard", 1.5f), child = Put(game, "child", -1);
        game.Behind = (who, _) => who == slow ? .5 : null;
        using Stretch stays = game.Load(House);
        stays.Ready = true;
        RosterThings others = new(game.Game.Game.Ledger, game.Roster, game.Player, new(.6f, .4f), (who, _) => new Thing(who.ToString(), ThingKind.Someone, default, default));
        Assert.Equal([slow, child], Seen());
        Go(game);
        Assert.Equal((Presence.Awake, Presence.Awake), (game.Roster.PresenceOf(slow), game.Roster.PresenceOf(child)));
        Assert.Empty(Seen());
        Pass(game, 1);
        Assert.Equal([slow], Seen());
        game.Crossings.Ask(new Trip("go-up", House) { Through = Cellar, HoldsWorld = true });
        game.Update();
        Assert.Contains(child, Seen());

        List<ActorId> Seen()
        {
            List<Thing> things = [];
            others.About(things);
            return [.. new[] { slow, child }.Where(who => things.Exists(thing => thing.Id == who.ToString()))];
        }
    }
}
