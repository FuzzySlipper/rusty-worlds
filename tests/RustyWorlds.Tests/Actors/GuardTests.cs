using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>One guard from coming in to dying: the smallest story that uses the ledger, the roster, harm and a mind together.</summary>
public sealed class GuardTests
{
    private static readonly ActorOrigin Guard = ActorOrigin.Seeded(Hamlet.Gate, "guard");
    private static readonly Placing AtTheGate = new(Guard, new Spot(Hamlet.Gate, new Vector3(2, 0, 3), 1));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_guard_is_hurt_leaves_is_hurt_while_away_comes_back_and_dies_once(bool savedWhileAway)
    {
        Hamlet game = new();
        ActorId guard = game.Ledger.Know(Guard), wolf = game.Ledger.Know(ActorOrigin.Named("wolf"));

        // Asked twice, he comes once, and only between steps.
        game.Roster.Belong(Hamlet.Gate, [AtTheGate]);
        game.Roster.Belong(Hamlet.Gate, [AtTheGate]);
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(guard));
        game.Roster.Step(0);
        Assert.Equal([guard], game.Roster.Awake.ToArray());
        Assert.Equal(AtTheGate.At.Feet, game.Roster.Where(guard)!.Value.Feet);
        Assert.Empty(game.Ledger.Read().Entries);

        Assert.Equal(new HarmDone(4, Fate.Alive, Fate.Alive), game.Harm.Hurt(guard, new Blow(4, "bite", wolf)));

        game.Roster.Leave(guard);
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(guard));
        game.Roster.Step(0);
        Assert.Equal(Presence.Away, game.Roster.PresenceOf(guard));
        Assert.Empty(game.Store.Query<Trade>());

        // Two minutes on he has recovered two points, and is bitten again with nobody there to see it.
        game.Grounds[Hamlet.Gate] = Ground.Elsewhere;
        game.Roster.Step(120);
        Assert.Equal(new HarmDone(3, Fate.Alive, Fate.Alive), game.Harm.Hurt(guard, new Blow(3, "bite", wolf)));
        Assert.Empty(game.Store.Query<Trade>());
        LedgerEntry<Kept, string> entry = Assert.Single(game.Ledger.Read().Entries);
        Assert.Equal((guard, new Kept(5), 120d), (entry.Id, entry.Kept, entry.WorkedOut));
        if (savedWhileAway) game = new Hamlet(game.Ledger.Read(), now: 120);

        game.Grounds[Hamlet.Gate] = Ground.Ready;
        game.Roster.Belong(Hamlet.Gate, [AtTheGate]);
        game.Roster.Step(180);
        Assert.Equal([guard], game.Roster.Here);
        Assert.Equal(6, game.LifeOf(guard));

        game.Told.Clear();
        Assert.True(game.Harm.Hurt(guard, new Blow(9, "bite", wolf)).Died);
        Assert.Equal(new HarmDone(0, Fate.Dead, Fate.Dead), game.Harm.Hurt(guard, new Blow(9, "bite", wolf)));
        Assert.Equal([$"{guard} Dead by {wolf}: bite"], game.Told);

        // He lies where he fell, takes no more steps, and can't be healed.
        game.Roster.Step(200);
        Assert.Equal((Presence.Asleep, 0), (game.Roster.PresenceOf(guard), game.Roster.Awake.Length));
        Assert.Equal(Fate.Dead, game.Harm.Heal(guard, 5, "salve").Is);

        // Cleared away, he stays dead, and the gate doesn't make another of him.
        game.Roster.ClearBody(guard);
        game.Roster.Step(200);
        game.Roster.Belong(Hamlet.Gate, [AtTheGate]);
        game.Roster.Step(200);
        Assert.Empty(game.Roster.Here);
        Assert.Equal(Fate.Dead, Assert.Single(game.Ledger.Read().Entries).Fate);
    }

    [Fact]
    public void A_protected_guard_goes_down_however_he_is_hurt_and_dies_only_on_purpose()
    {
        Hamlet game = new() { Protected = { Hamlet.Gate } };
        ActorId guard = game.Ledger.Know(Guard);
        game.Roster.Belong(Hamlet.Gate, [AtTheGate]);
        game.Roster.Step(0);
        Assert.True(game.Harm.Hurt(guard, new Blow(50, "bite")).WentDown);
        Assert.Equal(Fate.Down, game.Harm.Hurt(guard, Blow.Everything("spell")).Is);
        Assert.Equal(Fate.Down, game.Harm.Renew(guard, game.Numbers("captain"), Renewal.Kept with { Wounds = Carried.Scaled }, "changed").Is);
        game.Roster.Leave(guard);
        game.Roster.Step(0);
        Assert.Equal(Fate.Down, game.Harm.Hurt(guard, Blow.Everything("raid")).Is);
        Assert.Single(game.Told, line => line.Contains("Down"));
        Assert.True(game.Harm.KillOnPurpose(guard, "the story's last chapter").Died);
        Assert.Equal(Fate.Dead, Assert.Single(game.Ledger.Read().Entries).Fate);
    }

    [Fact]
    public void A_mind_and_a_body_replaced_while_awake_are_the_only_ones_used_from_the_next_step()
    {
        OneWish old = new("salute"), next = new("run");
        Hamlet game = new() { MindOf = _ => old };
        ActorId guard = game.Ledger.Know(Guard);
        game.Roster.Belong(Hamlet.Gate, [AtTheGate]);
        game.Roster.Step(0);
        game.Minds.Step(1);
        Assert.Equal("salute", game.Wishes[guard].Do);

        Assert.True(game.Roster.TryGet(guard, out Actor? actor));
        actor!.Replace<IMind>(next);
        game.Roster.Reshape(guard, new Body(new BodySize(.5f, 3)));
        game.Minds.Step(1);
        game.Harm.Hurt(guard, new Blow(1, "stone"));
        Assert.Equal("run", game.Wishes[guard].Do);
        Assert.Equal((0, 1), (old.Heard.Count, next.Heard.Count));
        // A taller body stands on the same feet.
        Assert.Equal((AtTheGate.At.Feet, new BodySize(.5f, 3)), (game.Roster.WalkerOf(guard).Feet, game.Roster.WalkerOf(guard).Body));
    }
}
