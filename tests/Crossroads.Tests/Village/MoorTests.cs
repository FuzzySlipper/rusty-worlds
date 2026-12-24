using System.Numerics;
using Crossroads.Village;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Village;

/// <summary>The herd and the wolves: animals are actors like anyone else.</summary>
public sealed class MoorTests
{
    private static readonly Vector3 NearTheHerd = VillageMap.Herd + new Vector3(-2, 0, 11);

    [Fact]
    public void A_shot_deer_runs_with_its_whole_herd_and_one_killed_is_lost_to_it_also_after_a_save() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(NearTheHerd);
        play.Step(5);
        ActorId player = play.Village.Player, target = Deer(play).OrderBy(deer => Vector3.Distance(play.Feet, play.Village.Roster.StandingOf(deer).Feet)).First();
        Assert.Equal(6, Deer(play).Length);
        Dictionary<ActorId, (Vector3 Stood, float Far)> were = Deer(play).ToDictionary(deer => deer, deer => (play.Village.Roster.StandingOf(deer).Feet, Far(play, deer)));

        play.Village.Controls.Hold(Vector3.Zero, play.Village.Roster.StandingOf(target).Middle - play.Village.Roster.StandingOf(player).Middle);
        play.Village.Controls.Press("shoot");
        play.Until(() => play.Missing(target) > 0, 120, "an arrow that hits");
        play.Step(60);
        Assert.All(were, deer => Assert.True(Vector3.Distance(deer.Value.Stood, play.Village.Roster.StandingOf(deer.Key).Feet) > 2 && Far(play, deer.Key) > deer.Value.Far,
            $"{play.Village.NameOf(deer.Key)} was {deer.Value.Far} away and is {Far(play, deer.Key)}."));

        // Its meat is in its pack, like anyone's things.
        play.Village.Harm.Hurt(target, Blow.Everything("bow", player));
        play.Step();
        Assert.Equal(new Held([new("venison", 2)], []), play.Village.Search(target));
        play.Go(VillagePlay.Street);
        play.SaveAndLoad();
        Assert.Equal((5, 1), (Herd(play).Count, Herd(play).Lost));
        play.Go(NearTheHerd);
        play.Step(5);
        Assert.Equal(5, Deer(play).Count(deer => play.Village.Ledger.FateOf(deer) == Fate.Alive));

        // Days later there is another in its place, and it is nobody who was there before.
        play.Go(VillagePlay.Street);
        play.Village.Rest(5 * 24);
        play.Go(NearTheHerd);
        play.Step(5);
        Assert.Equal(6, Herd(play).Count);
        Assert.Single(Herd(play).Members, member => !were.ContainsKey(play.Village.Ledger.Know(member)));
        Assert.DoesNotContain(target, Herd(play).Members.Select(play.Village.Ledger.Know));
    });

    [Fact]
    public void Wolves_hunt_the_herd_with_the_player_only_looking_on() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(new Vector3(-14, 0, 10));
        play.Until(() => play.Changes.Any(change => change.Is == Fate.Dead && play.Village.NameOf(change.Who).StartsWith("deer")), 7200, "a deer killed by a wolf");
        FateChange kill = play.Changes.First(change => change.Is == Fate.Dead);
        Assert.StartsWith("wolf", play.Village.NameOf(kill.By!.Value));
        Assert.Equal(1, Herd(play).Lost);
    });

    [Fact]
    public void A_wolf_that_follows_you_to_the_gate_meets_the_guard() => VillagePlay.Run(homely: true, play =>
    {
        ActorId wolf = play.Village.Of("wolf-1"), guard = play.Village.Guard;
        play.Go(new Vector3(0, 0, 4));
        play.Step(2);
        Assert.True(play.Village.Roster.TryGet(wolf, out Actor? actor));
        play.Village.Roster.Send(wolf, Whereabouts.At(VillageMap.SpotAt(new Vector3(1, 0, -7))));
        play.Until(() => play.Changes.Any(change => change.Who == wolf && change.Is == Fate.Dead), 3600, "the end of the wolf");
        Assert.Equal(guard, play.Changes.Single(change => change.Who == wolf).By);
    });

    private static ActorId[] Deer(VillagePlay play) => [.. play.Village.Roster.Here.Where(who => play.Village.Ledger.OriginOf(who).Kind == OriginKind.Born)];
    private static Herd Herd(VillagePlay play) => play.Village.Ledger.KnowHerd(Crossroads.Village.Village.Deer, 6);
    private static float Far(VillagePlay play, ActorId who) => Vector3.Distance(play.Feet, play.Village.Roster.StandingOf(who).Feet);
}
