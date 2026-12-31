using Crossroads.Bodily;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Settling;

namespace Crossroads.Tests.Towns;

/// <summary>Who does something at their place of work, and that nobody goes on with it anywhere else.</summary>
public sealed class WorkTests
{
    [Fact]
    public void They_work_at_their_place_and_nowhere_else() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId[] smiths = Workers(10);
        Assert.True(smiths.Length >= 3, "There is too little to do in the village.");
        // Time passes, and they are where they were.
        Assert.Equal(smiths, Workers(11));
        // At night they are in bed.
        game.Life.PassTo(23);
        game.Step(1);
        Assert.All(game.Life.People, who => Assert.False(game.Life.WorkOf(who).IsAt));
        Assert.Empty(game.NotThere());
        // They go on from a save.
        Assert.Equal(smiths, Workers(11.9));
        game.Reload();
        game.Step(1);
        Assert.Equal(smiths, Working());
        // At noon they put down what they have and walk off, each to where they are to be, and at one they come back.
        Walk(until: 12.05);
        Assert.All(smiths, who => Assert.False(game.Life.WorkOf(who).IsAt));
        Walk(until: 12.98);
        Assert.Empty(game.NotThere());
        Walk(until: 14);
        Assert.Equal(smiths, Working());

        ActorId[] Workers(double hour)
        {
            game.Life.PassTo(hour);
            game.Step(1);
            return Working();
        }

        ActorId[] Working() => [.. game.Life.People.Where(who => game.Life.WorkOf(who).Stage == Settles.In)];

        void Walk(double until)
        {
            for (int i = 0; i < 100_000 && game.Life.Hour < until; i++) game.Step();
        }
    });
}
