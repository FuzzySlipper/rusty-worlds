using System.Numerics;
using Crossroads.Village;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Village;

/// <summary>What the actors' design asks Crossroads to show before a game switches, over the real Engine.</summary>
public sealed class VillageTests
{
    [Fact]
    public void A_guard_killed_out_of_sight_dies_once_and_only_the_rest_of_his_things_are_left() => VillagePlay.Run(homely: false, play =>
    {
        ActorId guard = play.Village.Guard;
        play.Go(VillagePlay.FarMoor);
        Assert.Equal(Presence.Away, play.Village.Roster.PresenceOf(guard));
        play.Village.Harm.Hurt(guard, Blow.Everything("a wolf"));
        play.Step();

        play.Go(VillagePlay.Street);
        Assert.Equal(Fate.Dead, play.Village.Ledger.FateOf(guard));
        Assert.Equal(new Held([new("coin", 3)], []), play.Village.PackOf(guard));
        Assert.True(play.Village.Take(guard, "coin", 1));

        play.Go(VillagePlay.FarMoor);
        play.SaveAndLoad();
        Assert.Equal(Presence.Away, play.Village.Roster.PresenceOf(guard));
        play.Go(VillagePlay.Street);
        play.Step(30);
        Assert.Equal(1, play.Deaths(guard));
        Assert.Single(play.Village.Roster.Here, who => play.Village.NameOf(who) == "guard");
        Assert.Equal(Fate.Dead, play.Village.Roster.StandingOf(guard).Fate);
        Assert.Equal(new Held([new("coin", 2)], []), play.Village.PackOf(guard));
        Assert.Equal(new Held([new("coin", 1)], []), play.Village.PackOf(play.Village.Player));
    });

    [Fact]
    public void An_arrow_goes_where_the_mark_is_over_the_counter_of_the_stall() => VillagePlay.Run(homely: true, play =>
    {
        play.Step(5);
        ActorId keeper = play.Village.Of("keeper");
        // The counter hides her to the waist: a mark there is on the counter, and one at her chest is on her.
        play.ShootAt(keeper, high: .4f);
        play.Step(120);
        Assert.Equal(0, play.Missing(keeper));
        play.ShootAt(keeper, high: .8f);
        play.Until(() => play.Missing(keeper) > 0, 120, "an arrow that hits");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Someone_shot_from_afar_runs_for_the_inn_and_comes_out_when_it_has_been_quiet(bool homely) => VillagePlay.Run(homely, play =>
    {
        play.Step(5);
        ActorId folk = play.Village.Of("folk-3");
        Vector3 stood = play.Village.Roster.StandingOf(folk).Feet;
        Assert.InRange(Vector3.Distance(play.Feet, stood), 9, 16);
        HitFromAfar(play, folk);
        play.Until(() => play.Village.Roster.TryGet(folk, out Actor? actor) && actor.Has<OutOfSight>(), 900, "them reaching the inn");
        Assert.True(Vector3.Distance(VillageMap.Inn, play.Village.Roster.StandingOf(folk).Feet) < 1.3f);
        play.Step(300);
        Assert.True(play.Village.Roster.TryGet(folk, out Actor? hidden) && hidden.Has<OutOfSight>());
        play.Until(() => play.Village.Roster.TryGet(folk, out Actor? actor) && !actor.Has<OutOfSight>(), 1200, "them coming out again");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_guard_goes_for_whoever_shot_him_from_further_off_than_he_looks_for_trouble(bool homely) => VillagePlay.Run(homely, play =>
    {
        play.Go(VillageMap.GatePost + new Vector3(0, 0, 14));
        play.Step(5);
        HitFromAfar(play, play.Village.Guard);
        play.Until(() => play.Missing(play.Village.Player) > 0, 1800, "a blow of his");
    });

    /// <summary>One arrow that hurts. Under the mortal rules the first may go wide.</summary>
    private static void HitFromAfar(VillagePlay play, ActorId target)
    {
        for (int i = 0; i < 10 && play.Missing(target) == 0; i++)
        {
            play.ShootAt(target, high: .7f);
            play.Step(90);
        }
        Assert.True(play.Missing(target) > 0 && play.Village.Ledger.FateOf(target) == Fate.Alive);
    }

    [Fact]
    public void The_guard_is_driven_with_his_own_bow_and_handed_back_with_a_shot_in_the_air() => VillagePlay.Run(homely: true, play =>
    {
        Crossroads.Village.Village village = play.Village;
        ActorId guard = village.Guard;
        play.Step(5);
        village.Drive(guard);
        village.Controls.Hold(Vector3.Zero, Vector3.UnitZ);
        village.Controls.Press("shoot");
        play.Until(() => village.Strikes.Shots.Length == 1, 60, "a shot in the air");
        Assert.Equal(guard, village.Strikes.Shots[0].By);
        Roster roster = village.Roster;
        Assert.True(roster.TryGet(guard, out Actor? actor));
        Assert.Equal("bow", actor.Get<Doing>().Attack?.Name);
        uint begun = actor.Get<Doing>().Count;

        // Handed back while keys are down.
        village.Controls.Hold(Vector3.UnitZ, Vector3.UnitZ);
        village.Controls.Press("shoot");
        village.Drive(village.Player);
        Assert.Equal(guard, village.Strikes.Shots[0].By);
        Vector3 stood = roster.StandingOf(guard).Feet;
        play.Step(120);
        Assert.Equal(begun, actor.Get<Doing>().Count);
        Assert.True(roster.TryGet(village.Player, out Actor? player));
        Assert.Equal(0u, player.Get<Doing>().Count);
        // Nobody holds the key for him: he is still at his post.
        Assert.True(Vector3.Distance(stood, roster.StandingOf(guard).Feet) < .6f);
        Assert.Same(village.Controls, player.Get<IMind>());
        Assert.IsType<Townsperson>(actor.Get<IMind>());
    });

    [Fact]
    public void Ten_minutes_to_recover_are_ten_minutes_whether_here_away_or_saved() => VillagePlay.Run(homely: true, play =>
    {
        ActorId wolf = play.Village.Of("wolf-1");
        const double wholeAgain = 2 * VillageMap.Day, minute = 60;
        play.Go(VillagePlay.FarMoor);
        play.Go(VillagePlay.Street);
        Assert.Equal(Presence.Away, play.Village.Roster.PresenceOf(wolf));
        // Sixty of vigour come back in two days, so this much takes ten minutes.
        play.Village.Harm.Hurt(wolf, new Blow(60 * 10 * minute / wholeAgain, "a fall"));
        Assert.Equal(10, play.Missing(wolf) * wholeAgain / minute, 6);

        play.Village.Roster.Jump(play.Village.Roster.Now + 4 * minute);
        play.Village.Ledger.Hold(wolf, play.Village.Guard, Attitude.Hostile);
        Assert.Equal(Held.Nothing, play.Village.PackOf(wolf));
        play.SaveAndLoad();
        play.Village.Roster.Jump(play.Village.Roster.Now + 3 * minute);
        double back = play.Village.Roster.Now;
        play.Go(VillagePlay.FarMoor);
        Assert.NotEqual(Presence.Away, play.Village.Roster.PresenceOf(wolf));
        Assert.Equal(3 - (play.Village.Roster.Now - back) / minute, play.Missing(wolf) * wholeAgain / minute, 4);
    });

    [Fact]
    public void A_guard_given_a_new_mind_and_a_new_body_uses_only_those_from_the_next_step() => VillagePlay.Run(homely: true, play =>
    {
        Roster roster = play.Village.Roster;
        ActorId guard = play.Village.Guard;
        Assert.True(roster.TryGet(guard, out Actor? actor));
        Marcher before = new(-Vector3.UnitX), after = new(Vector3.UnitZ);
        actor.Replace<IMind>(before);
        play.Step(10);
        Assert.Equal(10, before.Asked);
        Vector3 stood = roster.StandingOf(guard).Feet;

        actor.Replace<IMind>(after);
        roster.Reshape(guard, new Body(new BodySize(.35f, .9f)));
        play.Step(10);
        Assert.Equal((10, 10), (before.Asked, after.Asked));
        Assert.Equal(.9f, roster.WalkerOf(guard).Body.Height);
        Vector3 went = roster.StandingOf(guard).Feet - stood;
        Assert.True(went.Z > .2f && MathF.Abs(went.X) < .05f, went.ToString());
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_stall_changes_hands_when_its_keeper_is_taken_away_and_changes_back(bool homely) => VillagePlay.Run(homely, play =>
    {
        ActorId keeper = play.Village.Keeper, cousin = play.Village.Of("cousin");
        play.Step(5);
        Assert.Equal(keeper, play.Village.Posts.Holder("stall"));
        Assert.Equal(Presence.Away, play.Village.Roster.PresenceOf(cousin));

        play.Village.TakeAway(keeper, "arrested");
        play.Step(5);
        Assert.Equal(cousin, play.Village.Posts.Holder("stall"));
        Assert.Equal((Presence.Away, Presence.Awake), (play.Village.Roster.PresenceOf(keeper), play.Village.Roster.PresenceOf(cousin)));
        play.SaveAndLoad();
        play.Step(5);
        Assert.Equal(cousin, play.Village.Posts.Holder("stall"));
        Assert.Equal((Presence.Away, Presence.Awake), (play.Village.Roster.PresenceOf(keeper), play.Village.Roster.PresenceOf(cousin)));

        play.Village.LetGo(keeper);
        play.Step(5);
        Assert.Equal(keeper, play.Village.Posts.Holder("stall"));
        Assert.Equal((Presence.Awake, Presence.Away), (play.Village.Roster.PresenceOf(keeper), play.Village.Roster.PresenceOf(cousin)));
        Assert.Contains(play.Village.PackOf(keeper).Tools, tool => tool == new HeldTool("hammer", 1));
    });

    [Fact]
    public void An_untouched_village_saves_nobody() => VillagePlay.Run(homely: true, play =>
    {
        play.Step(30);
        play.Go(VillagePlay.FarMoor + Vector3.UnitX);
        play.Go(VillagePlay.Street);
        Assert.Equal(["player"], play.Village.Save().Ledger.Entries.Select(entry => entry.Origin.Name));
    });

    /// <summary>Walks one way, and counts how often it was asked.</summary>
    private sealed class Marcher(Vector3 way) : IMind
    {
        internal int Asked { get; private set; }

        public Wish Choose(Knowing knowing)
        {
            Asked++;
            return new Wish(Way.Along, way);
        }
    }
}
