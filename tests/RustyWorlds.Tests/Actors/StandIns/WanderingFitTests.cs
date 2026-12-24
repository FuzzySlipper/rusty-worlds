using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors.StandIns;

/// <summary>Whether Rusty Wandering's hunter, grazing animal, townsperson and trail traveller fit, fact by fact, through a save as text.</summary>
public sealed class WanderingFitTests
{
    private const string Pack = "gaunt@cave 3", Deer = "deer@4,-2";
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    private static readonly Spot Lair = new(WanderingStandIn.Cave, new(10, -40, 10)), Meadow = new(WanderingStandIn.Overworld, new(40, 0, 40));

    [Fact]
    public void A_hunting_creature_hangs_on_its_wall_with_its_wounds_after_a_save()
    {
        WanderingStandIn game = new() { Space = WanderingStandIn.Cave };
        ActorId[] pack = game.Wake(game.Ledger.KnowHerd(Pack, 3), Lair);
        // On a wall that faces +X.
        Spot wall = Lair with { Feet = new(4, -38, 10), Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2) };
        game.Roster.Send(pack[1], Whereabouts.At(wall));
        game.Roster.Step(game.Roster.Now);
        game.Harm.Hurt(pack[1], new Blow(7, "spear"));

        game = Loaded(game, WanderingStandIn.Cave);
        game.Wake(game.Ledger.KnowHerd(Pack, 3), Lair);
        Spot hangs = game.Roster.Where(pack[1])!.Value;
        Assert.True(Vector3.Distance(wall.Feet, hangs.Feet) < 1e-4f, hangs.ToString());
        Assert.Equal((1, 23), (Math.Round(MathF.Abs(Quaternion.Dot(wall.Turn, hangs.Turn)), 5), HealthOf(game, pack[1])));
        Assert.Equal(3, game.Roster.Here.Count);
    }

    [Fact]
    public void A_hunting_creature_that_dies_in_a_cave_you_have_left_is_lost_to_its_pack()
    {
        WanderingStandIn game = new() { Space = WanderingStandIn.Cave };
        ActorId[] pack = game.Wake(game.Ledger.KnowHerd(Pack, 3), Lair);
        game.Roster.LeaveAll(WanderingStandIn.Cave);
        game.Roster.Step(game.Roster.Now + 60);
        game.Space = WanderingStandIn.Overworld;
        game.Harm.Hurt(pack[2], Blow.Everything("a rockfall"));
        game = Loaded(game, WanderingStandIn.Cave);
        Herd left = game.Ledger.KnowHerd(Pack, 3);
        Assert.Equal((2, 1), (left.Count, left.Lost));
        game.Wake(left, Lair);
        Assert.Equal(2, game.Roster.Here.Count(who => game.Ledger.FateOf(who) == Fate.Alive));
    }

    /// <summary>The game's animals are numbered as they wake. Here a number is the animal's own, so its coat goes with it.</summary>
    [Fact]
    public void A_grazing_animal_has_the_same_coat_when_others_of_its_herd_are_gone()
    {
        WanderingStandIn game = new() { Player = Meadow.Feet };
        ActorId[] herd = game.Wake(game.Ledger.KnowHerd(Deer, 6), Meadow);
        Dictionary<ActorId, Coat> coats = herd.ToDictionary(who => who, who => Part<Coat>(game, who));
        Assert.Contains(coats.Values, coat => coat.Young);
        Assert.Empty(game.Ledger.Read().Entries);

        // Its leader is shot. Someone else leads, everyone has another place beside them, and nobody's coat has changed.
        game.Harm.Hurt(herd[0], Blow.Everything("bow"));
        game.Roster.ClearBody(herd[0]);
        game.Roster.LeaveAll(WanderingStandIn.Overworld);
        game.Roster.Step(game.Roster.Now + 60);
        game = Loaded(game, WanderingStandIn.Overworld);
        ActorId[] now = game.Wake(game.Ledger.KnowHerd(Deer, 6), Meadow);
        Assert.Equal(herd[1..], now);
        Assert.All(now, who => Assert.Equal(coats[who], Part<Coat>(game, who)));
        Assert.Equal(Vector2.Zero, Part<Slot>(game, now[0]).Beside);

        // One born later is someone new with a coat of its own.
        ActorOrigin born = game.Ledger.KnowHerd(Deer, 6).Bear(game.Roster.Now);
        Assert.DoesNotContain(game.Ledger.Know(born), herd);
        Assert.Equal(6ul, born.Seed);
    }

    [Fact]
    public void Prey_a_hunter_brings_down_gets_up_a_day_later_and_prey_the_player_shoots_does_not()
    {
        WanderingStandIn game = new() { Player = Meadow.Feet };
        ActorId[] herd = game.Wake(game.Ledger.KnowHerd(Deer, 4), Meadow);
        ActorId hound = game.Wake(game.Ledger.KnowHerd("hound@4,-2", 1), Meadow)[0], player = game.Ledger.Know(ActorOrigin.Named("player"));
        Assert.True(game.Harm.Hurt(herd[0], Blow.Everything("teeth", hound)).WentDown);
        Assert.True(game.Harm.Hurt(herd[1], Blow.Everything("bow", player)).Died);
        Assert.Equal(1, game.Ledger.KnowHerd(Deer, 4).Lost);
        game.Roster.LeaveAll(WanderingStandIn.Overworld);
        game.Roster.Step(game.Roster.Now + 60);
        game = Loaded(game, WanderingStandIn.Overworld);
        game.Roster.Step(game.Roster.Now + WanderingStandIn.Day + 60);
        game.Wake(game.Ledger.KnowHerd(Deer, 4), Meadow);
        Assert.Equal((Fate.Alive, 3), (game.Ledger.FateOf(herd[0]), HealthOf(game, herd[0])));
        Assert.Equal(Fate.Dead, game.Ledger.FateOf(herd[1]));
    }

    /// <summary>It isn't protected: only who struck keeps it alive, so the player can kill it at any time, here or away.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hunter_never_kills_prey_however_often_it_strikes_and_the_player_always_can(bool away)
    {
        WanderingStandIn game = new() { Player = Meadow.Feet };
        ActorId[] herd = game.Wake(game.Ledger.KnowHerd(Deer, 4), Meadow);
        ActorId hound = game.Wake(game.Ledger.KnowHerd("hound@4,-2", 1), Meadow)[0], player = game.Ledger.Know(ActorOrigin.Named("player"));
        if (away)
        {
            game.Roster.LeaveAll(WanderingStandIn.Overworld);
            game.Roster.Step(game.Roster.Now + 60);
            Assert.Empty(game.Roster.Here);
        }
        Assert.False(game.Harm.Protects(herd[0]));
        for (int i = 0; i < 5; i++) game.Harm.Hurt(herd[0], new Blow(5, "teeth", hound));
        Assert.Equal((Fate.Down, 1), (game.Ledger.FateOf(herd[0]), game.Changes.Count));
        Assert.Equal(0, game.Ledger.KnowHerd(Deer, 4).Lost);

        Assert.True(game.Harm.Hurt(herd[0], new Blow(1, "bow", player)).Died);
        Assert.True(game.Harm.Hurt(herd[1], Blow.Everything("bow", player)).Died);
        Assert.Equal(2, game.Ledger.KnowHerd(Deer, 4).Lost);
    }

    /// <summary>Nobody struck, so the game would answer that they die. It isn't asked, because nothing more was done to them.</summary>
    [Fact]
    public void Nothing_kills_someone_down_but_harm()
    {
        WanderingStandIn game = new() { Player = Meadow.Feet };
        ActorId deer = game.Wake(game.Ledger.KnowHerd(Deer, 4), Meadow)[0], hound = game.Wake(game.Ledger.KnowHerd("hound@4,-2", 1), Meadow)[0];
        game.Harm.Hurt(deer, Blow.Everything("teeth", hound));
        game.Harm.Heal(deer, 0, "time");
        Assert.Equal(Fate.Down, game.Ledger.FateOf(deer));
        game.Harm.Check(deer, "a spell ran out");
        Assert.Equal(Fate.Down, game.Ledger.FateOf(deer));
        game.Harm.Renew(deer, WanderingStandIn.Numbers(12), Renewal.Kept, "grown");
        Assert.Equal(Fate.Down, game.Ledger.FateOf(deer));
        Assert.True(game.Harm.Hurt(deer, new Blow(1, "cold")).Died);
    }

    /// <summary>In the game today a townsperson has no health, only a mark that says injured, dead or removed.</summary>
    [Fact]
    public void A_townsperson_can_be_hurt_and_downed_keeps_to_their_day_and_is_never_killed_by_chance()
    {
        WanderingStandIn game = new() { Player = new(20, 0, 5) };
        ActorId miller = Town(game);
        Assert.Equal(WanderingStandIn.MillerAt(game.Roster.Now).Feet, game.Roster.Where(miller)!.Value.Feet);
        Assert.Empty(game.Ledger.Read().Entries);
        for (int i = 0; i < 3; i++) game.Harm.Hurt(miller, Blow.Everything("a raid"));
        Assert.Equal((Fate.Down, 1), (game.Ledger.FateOf(miller), game.Changes.Count));

        // In the evening of the next day she is up, at home and indoors. A point has come back every 4.8 hours by the clock,
        // eight of them since eight in the morning.
        game.Roster.LeaveAll(WanderingStandIn.Town);
        game.Roster.Step(game.Roster.Now + 60);
        game = Loaded(game, WanderingStandIn.Overworld);
        game.Roster.Step(WanderingStandIn.Day + 21 * 3600);
        Town(game);
        Assert.Equal((Fate.Alive, 8), (game.Ledger.FateOf(miller), HealthOf(game, miller)));
        Assert.Equal(WanderingStandIn.MillerAt(game.Roster.Now).Feet, game.Roster.Where(miller)!.Value.Feet);
        Assert.Equal("indoors", Part<OutOfSight>(game, miller).Why);
        Nearby near = new();
        game.Roster.Near(WanderingStandIn.Town, game.Roster.StandingOf(miller).Feet, 5, near);
        Assert.Empty(near);

        // The other marks the game has today.
        game.Harm.KillOnPurpose(miller, "a story");
        Assert.Equal(Fate.Dead, Loaded(game, WanderingStandIn.Overworld).Ledger.FateOf(miller));
    }

    [Fact]
    public void A_trail_traveller_is_wherever_the_day_has_him_and_keeps_what_happened_to_him()
    {
        WanderingStandIn game = new(now: 8 * 3600);
        ActorId tinker = game.Ledger.Know(WanderingStandIn.Tinker);
        game.Roster.Send(tinker, Whereabouts.DirectedBy("the trail"));
        Assert.Equal(new Vector3(800, 0, 500), game.Roster.Where(tinker)!.Value.Feet);

        // The player comes within sight of him, and he steps out of the map onto the trail.
        game.Player = new(850, 0, 520);
        Meet(game, tinker);
        Assert.Equal((Presence.Awake, 800f), (game.Roster.PresenceOf(tinker), game.Roster.StandingOf(tinker).Feet.X));
        game.Harm.Hurt(tinker, new Blow(9, "a fall"));

        // They part, and the trail has him again: further on by noon, in town at night, and hurt wherever he is, though a
        // point has come back at 9:36.
        game.Roster.Send(tinker, Whereabouts.DirectedBy("the trail"));
        game.Roster.Step(8.1 * 3600);
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(tinker));
        game = Loaded(game, WanderingStandIn.Overworld);
        game.Roster.Step(12 * 3600);
        Assert.Equal((2400f, 12), (game.Roster.Where(tinker)!.Value.Feet.X, HealthOf(game, tinker)));
        game.Roster.Step(20 * 3600);
        Assert.Equal(WanderingStandIn.Town, game.Roster.Where(tinker)!.Value.Place);
        Meet(game, tinker);
        Assert.Equal((Presence.Awake, WanderingStandIn.Town), (game.Roster.PresenceOf(tinker), game.Roster.Where(tinker)!.Value.Place));
    }

    /// <summary>Has whoever is directed come where that has them, if the ground there is ready.</summary>
    private static void Meet(WanderingStandIn game, ActorId who)
    {
        game.Roster.Send(who, Whereabouts.At(game.Roster.Where(who)!.Value));
        game.Roster.Step(game.Roster.Now);
    }

    private static ActorId Town(WanderingStandIn game)
    {
        game.Roster.Belong(WanderingStandIn.Town, [new(WanderingStandIn.Miller, WanderingStandIn.MillerAt(game.Roster.Now))]);
        game.Roster.Step(game.Roster.Now);
        return game.Ledger.Know(WanderingStandIn.Miller);
    }

    private static WanderingStandIn Loaded(WanderingStandIn game, string space)
    {
        string text = JsonSerializer.Serialize(game.Ledger.Read(), Plain);
        return new(JsonSerializer.Deserialize<LedgerState<WanderingChanges, string>>(text, Plain), game.Roster.Now) { Space = space, Player = game.Player };
    }

    private static T Part<T>(WanderingStandIn game, ActorId who) where T : class => game.Roster.TryGet(who, out Actor? actor) ? actor.Get<T>() : throw new InvalidOperationException($"{who} isn't here.");

    private static int HealthOf(WanderingStandIn game, ActorId who)
    {
        using Visit visit = game.Roster.Visit(who);
        double health = visit.Actor.Get<StatsComponent>().GetTrack(WanderingStandIn.HealthTrack).Current;
        Assert.Equal(Math.Round(health), health);
        return (int)health;
    }
}
