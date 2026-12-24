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
