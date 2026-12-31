using System.Numerics;
using Crossroads.Village;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Village;

/// <summary>
/// A hunt on the moor with a rock in the way. A wolf and a deer once stood still for ever on either side of it, at these
/// very places.
/// </summary>
public sealed class ChaseTests
{
    private static readonly Vector3 SouthEastOfTheRock = new(-8.444f, 0, -10.251f), NorthOfTheRock = new(-10.71f, 0, -13.374f);

    [Fact]
    public void A_wolf_goes_round_the_rock_after_the_deer_behind_it() => VillagePlay.Run(homely: true, play =>
    {
        // Too far off for the wolf to choose the player instead.
        play.Go(new Vector3(0, 0, 4));
        (ActorId wolf, ActorId deer) = Alone(play);
        play.Village.Roster.Send(wolf, Whereabouts.At(VillageMap.SpotAt(SouthEastOfTheRock)));
        play.Village.Roster.Send(deer, Whereabouts.At(VillageMap.SpotAt(NorthOfTheRock)));
        play.Until(() => play.Missing(deer) > 0, 1200, "a wolf that gets to the deer");
        Assert.Contains(play.Village.Happenings, one => one is { What: "hit", By: "wolf-1" });
    });

    [Fact]
    public void A_wolf_goes_round_the_rock_to_a_player_who_stands_still_behind_it() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(NorthOfTheRock);
        (ActorId wolf, ActorId deer) = Alone(play);
        play.Village.TakeAway(deer, "not in this one");
        play.Village.Roster.Send(wolf, Whereabouts.At(VillageMap.SpotAt(SouthEastOfTheRock)));
        play.Until(() => play.Missing(play.Village.Player) > 0, 300, "a wolf that gets to the player");
    });

    /// <summary>
    /// A wolf that is shot goes for the shooter, although it has a deer in sight. If the shooter is behind something in the
    /// next moment it goes for the deer, and looks where the shooter was once there is no deer.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_wolf_keeps_the_shooter_in_mind_with_a_deer_in_sight(bool hides) => VillagePlay.Run(homely: true, play =>
    {
        (ActorId wolf, ActorId deer) = Alone(play);
        Vector3 from = new(1, 0, -6);
        play.Go(from);
        play.Village.Roster.Send(wolf, Whereabouts.At(VillageMap.SpotAt(new(3, 0, -28))));
        play.Village.Roster.Send(deer, Whereabouts.At(VillageMap.SpotAt(new(-6, 0, -28))));
        play.Step(2);
        Assert.InRange(Away(from), 18, 25);
        Assert.InRange(Away(play.Village.Roster.StandingOf(deer).Feet), 6, 13);
        play.Village.Harm.Hurt(wolf, new Blow(5, "bow", play.Village.Player));
        play.Step();
        if (hides)
        {
            play.Go(new(12, 0, 11));
            play.Step(20);
            Assert.True(Away(from) > 15, "It didn't go for the deer.");
            play.Village.TakeAway(deer, "not in this one");
        }
        play.Until(() => Away(from) < 2, 6 * 60, "it is where the arrow came from");

        float Away(Vector3 spot) => Vector3.Distance(play.Village.Roster.StandingOf(wolf).Feet, spot);
    });

    [Fact]
    public void A_deer_that_takes_fright_beside_the_rock_gets_well_away() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(SouthEastOfTheRock);
        (ActorId wolf, ActorId deer) = Alone(play);
        play.Village.TakeAway(wolf, "not in this one");
        play.Village.Roster.Send(deer, Whereabouts.At(VillageMap.SpotAt(NorthOfTheRock)));
        play.Step();
        Assert.Equal(NorthOfTheRock.X, Feet(play, deer).X, .3);

        // It is hurt by someone who then stands still, so what it runs from doesn't move.
        play.Village.Harm.Hurt(deer, new Blow(1, "bow", play.Village.Player));
        play.Step(180);
        Assert.True(Vector3.Distance(Feet(play, deer), SouthEastOfTheRock) > 10, $"It got no further than {Feet(play, deer)}.");
    });

    /// <summary>One wolf and one deer on the moor, with the rest of them out of the story.</summary>
    private static (ActorId Wolf, ActorId Deer) Alone(VillagePlay play)
    {
        play.Step(2);
        ActorId[] herd = [.. play.Village.Ledger.KnowHerd(Crossroads.Village.Village.Deer, 6).Members.Select(play.Village.Ledger.Know)];
        foreach (ActorId other in (ActorId[])[play.Village.Of("wolf-2"), .. herd[1..]]) play.Village.TakeAway(other, "not in this one");
        play.Step();
        return (play.Village.Of("wolf-1"), herd[0]);
    }

    private static Vector3 Feet(VillagePlay play, ActorId who) => play.Village.Roster.StandingOf(who).Feet;
}
