using System.Numerics;
using Crossroads.Causeway;
using Crossroads.Tests.Wagon;
using Crossroads.Wagon;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Roads;

namespace Crossroads.Tests.Causeway;

/// <summary>The accounts of docs/far-fights.md, each by its number there.</summary>
public sealed class SmallFightTests
{
    private static readonly Vector3 ByTheGun = new(-6, .75f, -34.9f), InTheYard = new(50, 0, -26), ByTheStore = new(57, 0, -26.5f), ByTheGate = new(33, 0, -25);

    private static double At(int hour, int minute, double second = 0) => CausewayMap.At(hour, minute, second);

    /// <summary>
    /// The gun is put out of action while its first shot is in the air, and its gunner knocks the player down. It is saved, and three
    /// days pass. The second shot must not be fired.
    /// </summary>
    [Fact]
    public void Case_3_the_gun_is_put_out_of_action_and_three_days_pass() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 14, 40));
        play.Go(ByTheGun);
        play.PlayTo(At(9, 14, 59));
        Assert.True(play.Game.Things.TryGet(CausewayMap.Gun, out Usable _));
        play.Uses(CausewayMap.Gun, "disable", At(9, 15, 2), SmallFight.Disabling);
        Assert.Equal((true, 1, 1ul), (play.Game.Fight!.Now.Broken, play.Game.Fight.Now.InTheAir.Count, play.Game.Fight.InTheGun));
        play.PlayTo(At(9, 15, 4.01));
        Assert.Equal(Fate.Down, play.Game.Ledger.FateOf(play.Game.Player));
        play.SaveAndLoad();
        Assert.Equal((true, Fate.Down, 0), (play.Game.Fight!.Now.InTheAir.Count == 1, play.Game.Ledger.FateOf(play.Game.Player), play.Game.Fight.Now.Hit.Count));
        play.Game.Rest(1);
        Assert.Equal((Fate.Alive, CausewayMap.Depot.Feet), (play.Game.Ledger.FateOf(play.Game.Player), play.Feet));
        Assert.Equal(At(9, 15, 4) + SmallFight.Lies, play.Now, .02);

        // They walk back through the gate and find what came of it.
        play.Step();
        play.Go(new(28, 0, -20));
        play.Go(InTheYard);
        play.PlayTo(play.Now + 1);
        play.SaveAndLoad();
        Assert.Equal((0ul, 0ul, 14ul, 0ul, 1), play.Account);
        FightSave fight = play.Game.Fight!.Now;
        Assert.Equal((1, CausewayMap.Gatehouse, 1ul, 14ul), (fight.Hit.Count, fight.Hit[0], play.Game.Fight.InTheGun, fight.OnTheBoard));
        Assert.Equal((At(9, 15, 8), At(9, 20)), (play.When("struck"), play.When("arrived")));
        Assert.Equal((At(9, 25), At(9, 26)), (play.When("counts"), Math.Round(play.When("on the board"), 3)));
        Assert.Equal((false, 1), (play.Has("burns"), play.Game.Roster.Here.Count(who => who == play.Driver)));
    });

    /// <summary>
    /// The second shot leaves before the player's eyes, with nothing of the store near, and comes down where nobody is. They come to
    /// the store while it burns, and that neither starts the fire again nor makes it faster.
    /// </summary>
    [Fact]
    public void Case_12_a_shot_leaves_beside_the_player_and_lands_far_away() => WagonPlay.OnTheCauseway(play =>
    {
        play.Goes = WagonPlay.Watching("nobody");
        play.PlayTo(At(9, 22, 40));
        play.Go(ByTheGun);
        play.Uses(CausewayMap.Gun, "disable", At(9, 22, 51), SmallFight.Disabling);
        Assert.False(play.Game.Things.TryGet(WagonMap.Store, out Usable _));
        Assert.Equal((At(9, 22, 50), true), (play.Game.Happenings.Last(one => one.What == "fires").At, play.Game.Fight!.Now.Broken));
        play.Go(WagonPlay.Far);
        play.SaveAndLoad();
        Shell inTheAir = Assert.Single(play.Game.Fight!.Now.InTheAir);
        Assert.Equal((WagonMap.Store, At(9, 23)), (inTheAir.Target, inTheAir.Lands));
        play.PlayTo(At(9, 23, 30));
        play.Go(InTheYard);
        Assert.True(play.Game.Contents.TryGet(WagonMap.Store, out HoldsThings? _));
        Assert.Equal((0ul, 0ul, 12ul, 2ul, 2), play.Account);
        play.SaveAndLoad();
        play.PlayTo(At(9, 24, .01));
        Assert.Equal((0ul, 0ul, 9ul, 5ul, 2), play.Account);
        play.PlayTo(At(9, 26, 30));
        Assert.Equal((0ul, 0ul, 9ul, 5ul, 2), play.Account);
        Assert.Equal((9ul, 0ul), (play.Game.Fight!.Now.OnTheBoard, play.Game.Fight.InTheGun));
        Assert.Equal((At(9, 24), At(9, 25)), (play.When("burnt out"), play.When("counts")));
        Assert.Equal([CausewayMap.Gatehouse, WagonMap.Store], play.Game.Fight.Now.Hit);
        Assert.Equal([12d, 24, 36, 48, 60], play.Game.Happenings.Where(one => one.What == "burns").Select(one => one.At - At(9, 23)));
        // To the gun and to the store, if the ground took its time.
        Assert.Equal(play.GroundIsSlow, play.Waited >= 2);
    });

    /// <summary>It is the same fight, to the last line, wherever they stand and look on.</summary>
    [Fact]
    public void Case_1_nobody_interferes_wherever_the_player_is()
    {
        string[]? fight = null;
        foreach (Func<double, Vector3> watches in (Func<double, Vector3>[])
        [
            _ => WagonPlay.Far, _ => CausewayMap.Ridge, _ => ByTheGun, _ => ByTheGate, _ => InTheYard,
            // Beside the gun as each shot leaves, where it comes down as it lands, and away in between: the hill comes near twice.
            now => now < At(9, 14, 50) ? WagonPlay.Far : now < At(9, 15) ? ByTheGun : now < At(9, 15, 10) ? ByTheGate : now < At(9, 22, 45) ? WagonPlay.Far : now < At(9, 22, 55) ? ByTheGun : InTheYard,
        ])
            fight = WagonPlay.OnTheCauseway(play =>
            {
                play.Goes = one => watches(one.Now);
                play.PlayTo(At(9, 24, .01));
                Assert.Equal((0ul, 0ul, 9ul, 5ul, 2), play.Account);
                play.PlayTo(At(9, 26, .01));
                Assert.Equal((0ul, 0ul, 9ul, 5ul, 2), play.Account);
                Assert.Equal((9ul, 2), (play.Game.Fight!.Now.OnTheBoard, play.Game.Fight.Now.Hit.Count));
            }, @as: fight);
        Assert.Equal(
        [
            "09:14:58 fires gun", "09:15:08 struck gatehouse", "09:19:30 lets through checkpoint", "09:20:00 arrived wagon", "09:22:50 fires gun", "09:23:00 struck store",
            "09:23:12 burns store", "09:23:24 burns store", "09:23:36 burns store", "09:23:48 burns store", "09:24:00 burns store", "09:24:00 burnt out store",
            "09:25:00 counts store", "09:26:00 on the board board",
        ], fight!.Select(line => line[..line.IndexOf(" by")]));
    }

    [Fact]
    public void Case_2_six_are_taken_at_the_checkpoint() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 16, 58));
        play.Go(new(31, 0, -13));
        play.PlayTo(At(9, 17));
        play.Take(6);
        play.Go(WagonPlay.Far);
        play.PlayTo(At(9, 24, 30));
        play.Go(InTheYard);
        Assert.Equal((0ul, 6ul, 3ul, 5ul, 2), play.Account);
    });

    /// <summary>The fire finds nothing. The grain that comes after the count is in the store, and the note doesn't know of it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Case_4_the_gate_is_shut_and_opened_after_the_count(bool near) => WagonPlay.OnTheCauseway(play =>
    {
        play.Goes = _ => near ? ByTheGate : WagonPlay.Far;
        play.PlayTo(At(9, 19));
        play.Game.SetGate(shut: true, byHand: true);
        play.PlayTo(At(9, 28));
        Assert.Equal((14ul, 0ul, 0ul, 0ul, 2), play.Account);
        Assert.Equal((0ul, null), (play.Game.Fight!.Now.Counted, play.Game.Fight.Now.OnTheBoard));
        // Both wait for the gate, one on either side of it.
        Assert.Equal((56, 24.4), (play.Metres, play.Game.Journeys.All.Single(one => one.Name == CausewayMap.Clerk).At(play.Now)));
        play.Game.SetGate(shut: false, byHand: true);
        play.PlayTo(At(9, 29));
        Assert.Equal((0ul, 0ul, 14ul, 0ul, 2), play.Account);
        Assert.Equal((At(9, 28, 20), 0ul), (Math.Round(play.When("arrived"), 3), play.Game.Fight!.Now.OnTheBoard));
        Assert.Equal((1, 1), (play.Game.Happenings.Count(one => one.What == "counts"), play.Game.Happenings.Count(one => one.What == "on the board")));
    });

    [Fact]
    public void Case_5_there_is_no_gun() => WagonPlay.OnTheCauseway(play =>
    {
        play.Goes = WagonPlay.Watching("nobody");
        play.PlayTo(At(9, 26, .01));
        Assert.Equal((0ul, 0ul, 14ul, 0ul, 0), play.Account);
        Assert.Equal((14ul, 0), (play.Game.Fight!.Now.OnTheBoard, play.Game.Fight.Now.Hit.Count));
        play.Go(ByTheGun);
        Assert.Equal((false, 1), (play.Game.Things.TryGet(CausewayMap.Gun, out Usable _), play.Game.Roster.Here.Count));
    }, gun: false);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Case_6_the_wagon_arrives_in_the_middle_of_the_fire(bool near) => WagonPlay.OnTheCauseway(play =>
    {
        play.Goes = _ => near ? InTheYard : WagonPlay.Far;
        play.PlayTo(At(9, 19));
        play.Game.SetGate(shut: true, byHand: true);
        play.PlayTo(At(9, 23, 10));
        play.Game.SetGate(shut: false, byHand: true);
        play.PlayTo(At(9, 24, .01));
        Assert.Equal(At(9, 23, 30), play.When("arrived"), 3);
        Assert.Equal((0ul, 0ul, 11ul, 3ul, 2), play.Account);
    });

    [Fact]
    public void Case_7_twelve_are_carried_out_of_the_fire() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 23, 20));
        play.Go(ByTheStore);
        play.PlayTo(At(9, 23, 30));
        Take(play, WagonMap.Store, WagonGoods.Grain, 12);
        play.Step();
        play.Go(WagonPlay.Far);
        play.PlayTo(At(9, 24, .01));
        Assert.Equal((0ul, 12ul, 0ul, 2ul, 2), play.Account);
        // The fire was there all the same, and has gone out when it always does.
        Assert.Equal(At(9, 24), play.When("burnt out"));
    });

    [Fact]
    public void Case_8_the_second_shot_is_taken_out_of_the_gun() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 16));
        play.Go(ByTheGun);
        Take(play, CausewayMap.Gun, WagonGoods.Shot, 1);
        play.PlayTo(At(9, 16, 1));
        play.Go(WagonPlay.Far);
        play.PlayTo(At(9, 24, .01));
        Assert.Equal((0ul, 0ul, 14ul, 0ul, 1), play.Account);
        Assert.Equal((1ul, 0ul, Fate.Alive), (play.Has(WagonGoods.Shot), play.Game.Fight!.InTheGun, play.Game.Ledger.FateOf(play.Game.Player)));
    });

    /// <summary>Nobody has looked at him since, and he is dead all the same when the order comes.</summary>
    [Fact]
    public void Case_9_the_gunner_dies_unseen_of_an_arrow() => WagonPlay.OnTheCauseway(play =>
    {
        ActorId gunner = play.Game.Of(SmallFight.Gunner);
        play.PlayTo(At(9, 22, 10));
        play.Go(ByTheGun);
        play.PlayTo(At(9, 22, 20));
        play.Game.Wounds(gunner, play.Now + WagonGame.Bleeds);
        play.Go(WagonPlay.Far);
        play.PlayTo(At(9, 24, .01));
        Assert.Equal((0ul, 0ul, 14ul, 0ul, 1), play.Account);
        Assert.Equal((At(9, 22, 40), 1ul), (Math.Round(play.When("death"), 3), play.Game.Fight!.InTheGun));
        play.Go(ByTheGun);
        Assert.Equal(CausewayMap.GunnerAt.Feet, play.Game.Roster.StandingOf(gunner).Feet);
    });

    [Theory]
    [InlineData(49, 1, 14, 0)]
    [InlineData(51, 2, 9, 5)]
    public void Cases_10_and_11_the_gun_is_put_out_of_action_a_second_before_the_order_or_after_it(int second, int shots, ulong store, ulong burned) => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 22, 40));
        play.Go(ByTheGun);
        play.Uses(CausewayMap.Gun, "disable", At(9, 22, second), SmallFight.Disabling);
        play.Go(WagonPlay.Far);
        play.PlayTo(At(9, 24, .01));
        Assert.Equal((0ul, 0ul, store, burned, shots), play.Account);
        Assert.Equal(Fate.Alive, play.Game.Ledger.FateOf(play.Game.Player));
    });

    /// <summary>The order is due in the very step in which they finish. The clock comes before their hands, so the gun has fired.</summary>
    [Fact]
    public void An_order_that_is_due_in_the_step_in_which_the_gun_is_put_out_of_action_is_carried_out() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 22, 40));
        play.Go(ByTheGun);
        play.PlayTo(At(9, 22, 48));
        Assert.Null(play.Game.Uses.Begin(play.Game.Player, CausewayMap.Gun, "disable"));
        play.PlayTo(At(9, 22, 49.99));
        Assert.Equal((false, 1), (play.Game.Fight!.Now.Broken, play.Game.Fight.Now.Fired));
        play.Step(.02);
        Assert.Equal((true, 2), (play.Game.Fight.Now.Broken, play.Game.Fight.Now.Fired));
    });

    /// <summary>They lie down by themselves while his rammer is in the air. The blow is on the clock's list like the rest, and doesn't wait for a step of play.</summary>
    [Fact]
    public void The_blow_of_the_gunner_falls_also_while_time_passes_at_once() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 15));
        play.Go(ByTheGun);
        play.Uses(CausewayMap.Gun, "disable", At(9, 15, 3), SmallFight.Disabling);
        play.SaveAndLoad();
        play.Game.Rest(30);
        Assert.Equal(Fate.Down, play.Game.Ledger.FateOf(play.Game.Player));
        Assert.Equal(At(9, 15, 5), play.When("down"), .02);
    });

    /// <summary>The clerk dies on the way, and nobody at the depot ever hears what was in the store.</summary>
    [Fact]
    public void A_note_stays_with_the_clerk_who_dies_on_the_way() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 25, 10));
        play.Game.Wounds(play.Game.Of(SmallFight.Clerk), At(9, 25, 30));
        play.PlayTo(At(9, 27));
        Assert.Equal((9ul, null), (play.Game.Fight!.Now.Counted, play.Game.Fight.Now.OnTheBoard));
        Assert.Equal(At(9, 25, 30), Math.Round(play.When("death"), 3));
    });

    /// <summary>The gate is shut when the clerk has been let through and isn't past it yet. It stays open for them, and falls shut behind them.</summary>
    [Fact]
    public void The_gate_waits_for_a_clerk_who_was_let_through() => WagonPlay.OnTheCauseway(play =>
    {
        play.StaysUp = true;
        play.PlayTo(At(9, 25, 10));
        play.Go(ByTheGate);
        play.PlayTo(At(9, 25, 17.1));
        Assert.Equal((1, true), (play.Game.Clerk!.Passed, play.Game.Clerk.InPlay));
        play.Game.SetGate(shut: true, byHand: true);
        play.PlayTo(At(9, 25, 18.5));
        Assert.True(play.Game.GateFar > 0);
        play.PlayTo(At(9, 25, 22));
        Assert.Equal(0, play.Game.GateFar);
        play.PlayTo(At(9, 26, 1));
        Assert.Equal((14ul, At(9, 26)), (play.Game.Fight!.Now.OnTheBoard, Math.Round(play.When("on the board"), 3)));
    }, gun: false);

    /// <summary>The same with nobody near, and the player comes while the clerk is being let through. They see the clerk once the clerk is through, and not in the leaf.</summary>
    [Fact]
    public void Whoever_comes_to_the_shut_gate_sees_the_clerk_behind_it() => WagonPlay.OnTheCauseway(play =>
    {
        play.StaysUp = true;
        ActorId clerk = play.Game.Of(SmallFight.Clerk);
        play.PlayTo(At(9, 25, 17.1));
        play.Game.SetGate(shut: true);
        play.PlayTo(At(9, 25, 17.3));
        play.Go(ByTheGate);
        Assert.Equal(Presence.Away, play.Game.Roster.PresenceOf(clerk));
        play.PlayTo(At(9, 25, 19.5));
        Assert.Equal((0, Presence.Awake), (play.Game.GateFar, play.Game.Roster.PresenceOf(clerk)));
        play.PlayTo(At(9, 26, 1));
        Assert.Equal((14ul, At(9, 26)), (play.Game.Fight!.Now.OnTheBoard, Math.Round(play.When("on the board"), 3)));
    }, gun: false);

    /// <summary>The clerk walks from the store to the depot before the player's eyes, waits a moment for whoever stands in the way, goes round them, and is late by just that moment.</summary>
    [Fact]
    public void Whoever_stands_in_the_clerks_way_makes_the_note_a_moment_late() => WagonPlay.OnTheCauseway(play =>
    {
        play.StaysUp = true;
        ActorId clerk = play.Game.Of(SmallFight.Clerk);
        play.PlayTo(At(9, 25, 1));
        play.Goes = _ => new(29.7f, 0, -14);
        while (play.Game.Journeys.All.Single().Held is null) play.Step();
        Assert.Equal(new Held(Halt.InTheWay, "player"), play.Game.Journeys.All.Single().Held);
        Assert.Equal(Presence.Awake, play.Game.Roster.PresenceOf(clerk));
        double stopped = play.Game.Clock.Now;
        while (play.Game.Journeys.All.Single().Held is not null) play.Step();
        Assert.InRange(play.Game.Clock.Now - stopped, GoingRound.Patience - .1, GoingRound.Patience + .1);
        play.PlayTo(At(9, 26, 15));
        Assert.InRange(play.When("on the board") - At(9, 26), GoingRound.Patience - .1, GoingRound.Patience + .1);
    }, compares: false);

    [Fact]
    public void A_player_arrow_in_the_air_survives_a_save_and_flies_on() => WagonPlay.OnTheCauseway(play =>
    {
        play.Step();
        Assert.True(play.Game.Strikes.Begin(play.Game.Player, "shoot", Vector3.UnitX, null));
        for (int i = 0; i < 40 && !play.Game.ArrowFlies; i++) play.Step();
        Assert.True(play.Game.ArrowFlies);
        Shot before = Assert.Single(play.Game.Strikes.Shots.ToArray());
        play.SaveAndLoad();
        Assert.True(play.Game.ArrowFlies);
        Shot after = Assert.Single(play.Game.Strikes.Shots.ToArray());
        Assert.Equal((before.By, before.Attack.Deed, before.At), (after.By, after.Attack.Deed, after.At));
        for (int i = 0; i < 180 && play.Game.ArrowFlies; i++) play.Step();
        Assert.False(play.Game.ArrowFlies);
    }, gun: false);

    private static void Take(WagonPlay play, string thing, Rusty.Engine.Mechanics.ItemDefinition item, ulong many)
    {
        Assert.True(play.Game.Contents.TryGet(thing, out HoldsThings? its));
        Assert.Null(play.Game.Uses.Begin(play.Game.Player, thing, "take", new Portion(its.Lots.First(lot => lot.Item == item.Id), many)));
    }
}
