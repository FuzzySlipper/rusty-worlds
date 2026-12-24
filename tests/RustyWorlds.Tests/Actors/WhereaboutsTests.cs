using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>Where someone turns up again, for the people and animals of both games that made the shape hard.</summary>
public sealed class WhereaboutsTests
{
    private const string Wilds = "wilds";
    private static readonly ActorOrigin Carter = ActorOrigin.Named("carter");
    private static readonly Spot Bridge = new(Wilds, new Vector3(100, 0, 0)), Ford = new(Wilds, new Vector3(900, 0, 0));

    [Theory]
    [InlineData(4)]
    [InlineData(50)]
    public void A_traveller_hurt_on_the_road_has_gone_on_by_the_time_you_meet_him_again(double blow)
    {
        // He is protected, so the heavier blow leaves him lying at the bridge. A day later the bridge is far from the player.
        ActorId carter = default;
        Hamlet game = new() { Kinds = { ["carter"] = (10, new Body(Hamlet.Person)) }, Safe = who => who == carter };
        carter = game.Ledger.Know(Carter);
        game.Roster.Belong(Wilds, [new(Carter, Bridge)]);
        game.Roster.Step(0);
        game.Harm.Hurt(carter, new Blow(blow, "fall"));
        game.Roster.Leave(carter);
        game.Roster.Step(0);

        game.Near = spot => spot.Feet.X > 500;
        game.Roster.Step(120);
        game.Roster.Belong(Wilds, [new(Carter, Ford)]);
        game.Roster.Step(120);
        Assert.Equal((Ford.Feet, Fate.Alive), (game.Roster.Where(carter)!.Value.Feet, game.Ledger.FateOf(carter)));
        Assert.Equal(Math.Max(0, 10 - blow) + 2, game.LifeOf(carter));
    }

    [Fact]
    public void Someone_saved_in_the_middle_of_things_stands_where_they_stood()
    {
        Hamlet game = new() { Kinds = { ["carter"] = (10, new Body(Hamlet.Person)) } };
        ActorId carter = game.Ledger.Know(Carter);
        game.Roster.Belong(Wilds, [new(Carter, Bridge)]);
        game.Roster.Step(0);
        game.Harm.Hurt(carter, new Blow(1, "stone"));
        Spot beside = Bridge with { Feet = Bridge.Feet + new Vector3(3, 0, 1) };
        game.Roster.Send(carter, Whereabouts.At(beside));
        game.Roster.Step(30);

        Hamlet loaded = new(game.Ledger.Read(), now: 30) { Kinds = { ["carter"] = (10, new Body(Hamlet.Person)) } };
        loaded.Roster.Belong(Wilds, [new(Carter, Bridge)]);
        loaded.Roster.Step(30);
        Assert.Equal(beside.Feet, loaded.Roster.Where(carter)!.Value.Feet);
    }

    [Fact]
    public void A_crawler_on_a_wall_is_on_the_same_wall_after_a_save_and_a_move_of_the_origin()
    {
        // Its feet are on a wall that faces +X, so the middle of its body stands out from the wall and not above its feet.
        Hamlet game = new() { Kinds = { ["crawler"] = (10, new Body(new BodySize(.5f, 1), Moves.Crawls)) } };
        Spot wall = new(Wilds, new Vector3(4, 3, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2));
        ActorId crawler = game.Roster.Make(ActorOrigin.Made("crawler", Wilds), wall);
        game.Roster.Step(0);
        Near(new Vector3(4.5f, 3, 0), Middle(game, crawler));

        Hamlet loaded = new(game.Ledger.Read()) { Kinds = game.Kinds, Offset = new Vector3(-1000, 0, 0) };
        loaded.Roster.Belong(Wilds, []);
        loaded.Roster.Step(0);
        Near(new Vector3(-995.5f, 3, 0), Middle(loaded, crawler));
        Near(wall.Feet, loaded.Roster.Where(crawler)!.Value.Feet);
        Near(new Vector3(-996, 3, 0), loaded.Roster.WalkerOf(crawler).Feet);

        static Vector3 Middle(Hamlet game, ActorId who) =>
            game.Roster.TryGet(who, out Actor? actor) ? game.Store.Get(actor.Entity, EngineComponentTypes.Transform).Translation : default;
        static void Near(Vector3 expected, Vector3 actual) => Assert.True(Vector3.Distance(expected, actual) < .001f, $"{actual} isn't {expected}.");
    }
}
