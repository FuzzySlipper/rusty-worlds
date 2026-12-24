using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// New numbers for the same person. A guard with ten life wears a belt that gives four and is under a spell that gives six,
/// has lost five of his twenty, and is made a captain with twenty of his own.
/// </summary>
public sealed class RenewalTests
{
    [Theory]
    [InlineData(Carried.Kept, Carried.Kept, Carried.Kept, 25, 30)]
    [InlineData(Carried.Scaled, Carried.Kept, Carried.Kept, 22.5, 30)]
    [InlineData(Carried.Fresh, Carried.Kept, Carried.Kept, 30, 30)]
    [InlineData(Carried.Kept, Carried.Fresh, Carried.Kept, 19, 24)]
    [InlineData(Carried.Scaled, Carried.Fresh, Carried.Kept, 18, 24)]
    [InlineData(Carried.Kept, Carried.Kept, Carried.Fresh, 21, 26)]
    [InlineData(Carried.Kept, Carried.Fresh, Carried.Fresh, 15, 20)]
    [InlineData(Carried.Kept, Carried.Scaled, Carried.Kept, 31, 36)]
    public void The_game_says_what_becomes_of_wounds_effects_and_gear(Carried wounds, Carried effects, Carried gear, double left, double most)
    {
        Hamlet game = new();
        ActorId guard = Guard(game);
        game.Harm.Hurt(guard, new Blow(5, "bite"));
        game.Harm.Renew(guard, game.Numbers("captain"), new Renewal(wounds, effects, gear), "promoted");
        Track life = LifeOf(game, guard);
        Assert.Equal((left, most), (life.Current, life.MaximumValue));
    }

    [Fact]
    public void Someone_whom_only_a_spell_kept_on_his_feet_falls_when_it_is_taken_off()
    {
        Hamlet game = new();
        ActorId guard = Guard(game);
        game.Harm.Hurt(guard, new Blow(15, "bite"));
        Assert.True(game.Harm.Renew(guard, game.Numbers("guard"), new Renewal(Carried.Kept, Carried.Fresh, Carried.Kept), "dispelled").Died);
        // New numbers don't bring him back, and he reads as what he is.
        Assert.Equal(new HarmDone(0, Fate.Dead, Fate.Dead), game.Harm.Renew(guard, game.Numbers("captain"), Renewal.Fresh, "promoted"));
        Assert.Equal(0, LifeOf(game, guard).Current);
    }

    private static ActorId Guard(Hamlet game)
    {
        ActorId guard = game.PutGuard();
        LifeOf(game, guard).Maximum.AddModifier(10);
        LifeOf(game, guard).SetCurrent(20);
        game.OnRenewed = (most, how) =>
        {
            if (how.Gear != Carried.Fresh) most.AddModifier(4);
            // Twice the life makes for twice the spell.
            if (how.Effects != Carried.Fresh) most.AddModifier(how.Effects == Carried.Scaled ? 12 : 6);
        };
        return guard;
    }

    private static Track LifeOf(Hamlet game, ActorId who) => game.Roster.TryGet(who, out Actor? actor) ? actor.Get<StatsComponent>().GetTrack(Hamlet.Life) : throw new InvalidOperationException();
}
