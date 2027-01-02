using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Yard;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace Crossroads.Tests.Yard;

/// <summary>
/// Real-Engine tests for Minds 5 (#13207):
/// the farmyard without you — four raiders against four of the village watch watched from the north hill overlook,
/// counted far away on the clock, seamless near/far continuity, settled aftermath an hour later, save/load, and
/// 100-fight near-vs-far statistical parity.
/// </summary>
public sealed class YardWatchTests(ITestOutputHelper output)
{
    private const float Step = 1f / 60f;
    private const float ParityNearStep = 1f / 30f;

    [Fact]
    public void Hill_watch_vs_raiders_fights_without_pressure_turns_with_home_bonus_and_real_arrows()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = BeginWatch(host);
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                YardFight fight = scene.Fight;
                Assert.Equal(YardScenario.Watch, fight.Scenario);
                Assert.False(fight.IsFar);
                Assert.True(stage.Player.Feet.Y >= 3.4f && stage.Player.Feet.Z < -14f,
                    $"Player should start on the north hill overlook; feet={stage.Player.Feet}.");

                YardFighter watchLeader = fight.Find("watch-leader")!;
                YardFighter raiderLeader = fight.Find("leader")!;
                YardFighter archer = fight.Find("archer")!;
                Assert.Equal(12, archer.ArrowsLeft);
                Assert.True(watchLeader.Spec.GuardsHome);

                // Verify the village watch gets the +30 home defense bonus in EvaluateHeart (docs/minds.md).
                Worth watchHeart = fight.EvaluateHeart(watchLeader, isFar: false);
                Assert.True(watchHeart.Number >= 80f, $"Watch leader guarding home with friends should start high-hearted; heart={watchHeart.Number}.");

                // Step the fight in near mode: observe simultaneous melee swings (no Pressure turn throttling!),
                // real arrows spent by archer, watch able to run for help when pressed, and a real decisive conclusion.
                int maxSimultaneousMeleeSwings = 0;
                bool watchFetchedHelp = false;
                int totalSteps = 0;
                while (fight.Winner is null && totalSteps < 60 * 60)
                {
                    stage.Step(default, Step);
                    totalSteps++;
                    int meleeSwinging = fight.Fighters.Count(f => f.Alive && !f.EffectiveRanged && f.ActionState is DoingIs.Warning or DoingIs.Strike);
                    if (meleeSwinging > maxSimultaneousMeleeSwings) maxSimultaneousMeleeSwings = meleeSwinging;
                    if (fight.Fighters.Any(f => f.Side == "watch" && (f.Bout == YardBout.FetchesHelp || f.FetchedHelp || fight.PartOf(f) == GroupPart.FetchesHelp)))
                        watchFetchedHelp = true;
                }

                Assert.NotNull(fight.Winner);
                Assert.True(maxSimultaneousMeleeSwings >= 2,
                    $"NPC-vs-NPC fights have places but no Pressure turn throttling; max simultaneous melee swings={maxSimultaneousMeleeSwings}.");
                Assert.True(archer.ArrowsLeft < archer.Spec.StartingArrows,
                    $"Archer should spend real arrows from his quiver; left={archer.ArrowsLeft}/{archer.Spec.StartingArrows}.");
                Assert.Equal(archer.Spec.StartingArrows - archer.ArrowsLeft, fight.ShotsFired);
                Assert.True(watchFetchedHelp, "At least one watchman should run for help when pressed in seed 1.");

                // Also verify switching directly via 'scenario watch' inside the yard scene.
                Assert.Null(stage.Ask(new("scenario", "raiders")));
                Assert.Equal(YardScenario.Raiders, scene.Fight.Scenario);
                Assert.Null(stage.Ask(new("scenario", "watch")));
                Assert.Equal(YardScenario.Watch, scene.Fight.Scenario);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Mid_fight_leave_far_advancement_and_return_keeps_exact_state_arrows_and_dice_without_rerolling()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = BeginWatch(host);
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                YardFight fight = scene.Fight;
                YardFighter archer = fight.Find("archer")!;

                // Watch the first 4 seconds from the hill so both sides clash and arrows fly.
                Advance(stage, 240);
                Assert.False(fight.IsFar);

                // Record exact state just before leaving to far mode.
                Dictionary<ulong, (uint Dice, float Hp, int Arrows, YardBout Bout)> beforeLeave =
                    fight.Fighters.ToDictionary(f => f.NumericId, f => (f.CombatDice.State, f.Health, f.ArrowsLeft, f.Bout));

                // Leave the overlook (forces far mode). Transition must drain active swings/arrows cleanly and NEVER re-roll dice for idle fighters.
                Assert.Null(stage.Ask(new("away", "far")));
                Assert.True(fight.IsFar);

                // Arrow conservation holds right across the near -> far border.
                Assert.Equal(archer.Spec.StartingArrows - archer.ArrowsLeft, fight.ShotsFired);

                // Advance 4 seconds in far mode on the clock (discrete moments, no bodies).
                int momentsBefore = fight.FarMomentsCount;
                Advance(stage, 240);
                Assert.True(fight.FarMomentsCount > momentsBefore, "Far mode should advance on discrete clock moments.");
                Assert.Equal(archer.Spec.StartingArrows - archer.ArrowsLeft, fight.ShotsFired);

                // Snapshot exact state right before returning to the hill.
                Dictionary<ulong, (uint Dice, float Hp, int Arrows, YardBout Bout, Vector3 Feet, Vector3 FledDir, float FledDist)> beforeReturn =
                    fight.Fighters.ToDictionary(f => f.NumericId, f => (f.CombatDice.State, f.Health, f.ArrowsLeft, f.Bout, f.Feet, f.FledDir, f.FledDistance));

                // Return to the hill: NEVER re-rolls any dice, preserves exact HP, arrows, bout, and fleeing direction!
                Assert.Null(stage.Ask(new("away", "near")));
                Assert.False(fight.IsFar);

                foreach (YardFighter f in fight.Fighters)
                {
                    var expected = beforeReturn[f.NumericId];
                    Assert.Equal(expected.Dice, f.CombatDice.State);
                    Assert.Equal(expected.Hp, f.Health);
                    Assert.Equal(expected.Arrows, f.ArrowsLeft);
                    Assert.Equal(expected.Bout, f.Bout);
                    Assert.Equal(expected.FledDir, f.FledDir);
                    Assert.Equal(expected.FledDist, f.FledDistance);
                }

                // Continuing near after returning finishes the same continuous fight cleanly.
                int guardSteps = 0;
                while (fight.Winner is null && guardSteps++ < 60 * 60)
                    stage.Step(default, Step);
                Assert.NotNull(fight.Winner);
                Assert.Equal(archer.Spec.StartingArrows - archer.ArrowsLeft, fight.ShotsFired);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Returning_mid_retreat_finds_same_fleeing_person_running_same_way_and_hour_later_shows_settled_aftermath()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = BeginWatch(host);
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                YardFight fight = scene.Fight;

                // Put the fight in a deterministic mid-crisis state (leader struck down, raider-2 wounded & cornered,
                // archer broken and starting to run for the open south gate), then leave to far mode!
                YardFighter leader = fight.Find("leader")!;
                YardFighter raider2 = fight.Find("raider-2")!;
                YardFighter archer = fight.Find("archer")!;
                YardFighter watchLeader = fight.Find("watch-leader")!;
                YardFighter watch2 = fight.Find("watch-2")!;
                YardFighter watch3 = fight.Find("watch-3")!;
                YardFighter watch4 = fight.Find("watch-4")!;

                // Position watch blocking the gate south of raider-2 (close enough to corner raider-2 once he breaks,
                // far enough that both sides don't finish him off during the 0.8s waver window);
                // archer unwounded at the back breaks when leader falls and runs!
                watchLeader.Feet = new Vector3(0.4f, 0f, 6.4f);
                watch2.Feet = new Vector3(2.4f, 0f, 6.8f);
                watch3.Feet = new Vector3(-1.8f, 0f, 7.6f);
                watch4.Feet = new Vector3(0.0f, 0f, 8.6f);
                leader.Feet = new Vector3(0.2f, 0f, -1.5f);
                raider2.Feet = new Vector3(1.2f, 0f, -2.2f);
                archer.Feet = new Vector3(4.2f, 0f, -5.5f);

                // Strike leader down and wound raider-2 cleanly (heart = 68 - 25 - 35 + 10 = 18 < 20 -> breaks before watch closes!),
                // then leave immediately before they finish breaking.
                fight.ApplyWatchDamage(leader, 100f, watchLeader.NumericId);
                fight.ApplyWatchDamage(raider2, 25f, watch2.NumericId);
                int arrowsAtLeave = archer.ArrowsLeft;

                Assert.Null(stage.Ask(new("away", "far")));
                // Advance 2.5 seconds far: morale breaks, archer starts running down the road, raider-2 yields!
                Advance(stage, 150);

                // Return mid-retreat!
                Assert.Null(stage.Ask(new("away", "near")));
                Assert.False(leader.Alive);
                Assert.True(raider2.Alive && raider2.Bout == YardBout.Yields,
                    $"Expected cornered wounded raider-2 to yield; alive={raider2.Alive}, hp={raider2.Health}, heart={raider2.Heart.Is}({raider2.Heart.Sum.Number:0}), bout={raider2.Bout}.");
                Assert.True(fight.Yields.Has(raider2.ActorId));
                Assert.True(archer.Bout is YardBout.Runs or YardBout.Escaped, $"Archer should be running or escaped; bout={archer.Bout}.");
                Assert.True(archer.FledDistance > 0f);
                int arrowsMidRetreat = archer.ArrowsLeft;
                Assert.True(arrowsMidRetreat <= arrowsAtLeave);

                // Now leave for a full hour ('rest 60' = 3600 s) and return to the settled aftermath!
                int momentsBeforeHour = fight.FarMomentsCount;
                Assert.Null(stage.Ask(new("rest", Much: 60)));
                Assert.False(fight.IsFar);
                Assert.True(fight.Clock >= 3600.0, $"Expected an hour passed; clock={fight.Clock:0.0} s.");
                // Far away costs zero combat ticks once settled (not 7200 moments!).
                Assert.True(fight.FarMomentsCount - momentsBeforeHour < 250,
                    $"Settled hour should advance analytically, not tick 7200 times; moments={fight.FarMomentsCount - momentsBeforeHour}.");

                Assert.Equal("watch", fight.Winner);
                Assert.False(leader.Alive);
                Assert.True(raider2.BoundAtWell, "Yielded raider must sit bound at the well when watch wins and an hour passes.");
                Assert.True(Vector3.Distance(raider2.Feet, YardMap.WellCenter) < 2.2f,
                    $"Bound captive should be right beside the stone well; dist={Vector3.Distance(raider2.Feet, YardMap.WellCenter):0.00}.");
                Assert.Equal(YardBout.Escaped, archer.Bout);
                Assert.True(archer.FledDistance > 5000f,
                    $"Fled archer should be kilometres down the road after an hour; dist={archer.FledDistance:0} m.");
                Assert.Equal(arrowsMidRetreat, archer.ArrowsLeft);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Walking_off_the_hill_and_returning_crosses_near_far_border_and_saves_cleanly_in_every_phase()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = BeginWatch(host);
        try
        {
            host.Call(_ =>
            {
                Assert.True(SceneList.IsSaved("yard"));
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                Assert.False(scene.Fight.IsFar);

                // Phase 1: mid-near save & reload.
                Advance(stage, 90);
                string nearBefore = scene.Everything();
                stage.Reload();
                YardScene reloadedNear = Assert.IsType<YardScene>(stage.Scene);
                Assert.False(reloadedNear.Fight.IsFar);
                Assert.Equal(nearBefore, reloadedNear.Everything());

                // Walk north off the hill past NearFarLeaveDistance (26 m) -> seamless Near -> Far transition!
                stage.Player.Place(new Vector3(0f, .05f, -30f), yawDegrees: 0f);
                Advance(stage, 60);
                Assert.True(reloadedNear.Fight.IsFar, "Walking past NearFarLeaveDistance must switch fight to far mode.");
                Assert.True(reloadedNear.Fight.FarMomentsCount >= 1);

                // Phase 2: mid-far save & reload.
                string farBefore = reloadedNear.Everything();
                stage.Reload();
                YardScene reloadedFar = Assert.IsType<YardScene>(stage.Scene);
                Assert.True(reloadedFar.Fight.IsFar);
                Assert.Equal(farBefore, reloadedFar.Everything());

                // Walk back onto the overlook hill -> seamless Far -> Near transition!
                stage.Player.Place(YardMap.HillPlayerStart, yawDegrees: YardMap.HillPlayerYawDegrees);
                Advance(stage, 30);
                Assert.False(reloadedFar.Fight.IsFar, "Returning to the hill overlook must switch back to near mode.");

                // Phase 3: aftermath save & reload after an hour.
                Assert.Null(stage.Ask(new("rest", Much: 60)));
                string aftermathBefore = reloadedFar.Everything();
                stage.Reload();
                YardScene reloadedAfter = Assert.IsType<YardScene>(stage.Scene);
                Assert.Equal(aftermathBefore, reloadedAfter.Everything());
                Assert.NotNull(reloadedAfter.Fight.Winner);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Hundred_near_and_hundred_far_watch_fights_agree_in_kind()
    {
        const int Count = 100;
        Stopwatch sw = Stopwatch.StartNew();

        using EngineTestHost host = Loaded.Host();
        YardWatchOutcome[] near = new YardWatchOutcome[Count];
        YardWatchOutcome[] far = new YardWatchOutcome[Count];

        host.Call(engine =>
        {
            // Derive the real farmyard WalkGround + WalkGrid ONCE and reuse across all 100 seeded fights for crisp speed.
            using BoxWorld world = new(engine, YardMap.FarmyardBoxes, dark: false);
            WalkGround ground = new(new Barriers(engine.Spatial, world.Session));
            YardGateCells gateCells = new() { Shut = false };
            WalkGrid grid = world.WaysOf(1, .5f, gateCells);
            grid.Derive(new(-13f, -1f, -12f), new(13f, 3f, 18f));
            grid.Update();

            for (int i = 0; i < Count; i++)
            {
                ulong seed = (ulong)(i + 1);
                near[i] = RunNearFight(ground, grid, gateCells, seed);
                far[i] = RunFarFight(ground, grid, gateCells, seed);
            }
        });

        sw.Stop();

        ParityStats n = ParityStats.Of(near);
        ParityStats f = ParityStats.Of(far);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"100 Watch vs Raiders fights in {sw.Elapsed.TotalSeconds:0.00} s"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"NEAR: watch wins {n.WatchWins}/100 ({n.WatchWinPct:0.0}%), raider wins {n.RaiderWins}/100, draws {n.Draws} | " +
            $"watch fallen {n.WatchFallen:0.00}, fled {n.WatchFled:0.00}, yielded {n.WatchYielded:0.00} | " +
            $"raider fallen {n.RaiderFallen:0.00}, fled {n.RaiderFled:0.00}, yielded {n.RaiderYielded:0.00} | " +
            $"dur {n.Duration:0.0} s, arrows {n.Arrows:0.00}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"FAR:  watch wins {f.WatchWins}/100 ({f.WatchWinPct:0.0}%), raider wins {f.RaiderWins}/100, draws {f.Draws} | " +
            $"watch fallen {f.WatchFallen:0.00}, fled {f.WatchFled:0.00}, yielded {f.WatchYielded:0.00} | " +
            $"raider fallen {f.RaiderFallen:0.00}, fled {f.RaiderFled:0.00}, yielded {f.RaiderYielded:0.00} | " +
            $"dur {f.Duration:0.0} s, arrows {f.Arrows:0.00}"));

        // 1. Both sides should win real fights (genuinely contested, non-degenerate).
        Assert.InRange(n.WatchWins, 20, 90);
        Assert.InRange(f.WatchWins, 20, 90);

        // 2. Win-rate parity within 10 percentage points across 100 seeds.
        Assert.True(Math.Abs(n.WatchWinPct - f.WatchWinPct) <= 10.0,
            $"Watch win rate diverged: near {n.WatchWinPct:0.0}% vs far {f.WatchWinPct:0.0}%.");

        // 3. Average fallen per side closely matches.
        Assert.True(Math.Abs(n.WatchFallen - f.WatchFallen) <= 0.45,
            $"Watch fallen diverged: near {n.WatchFallen:0.00} vs far {f.WatchFallen:0.00}.");
        Assert.True(Math.Abs(n.RaiderFallen - f.RaiderFallen) <= 0.45,
            $"Raider fallen diverged: near {n.RaiderFallen:0.00} vs far {f.RaiderFallen:0.00}.");

        // 4. Average fleeing + yielding per side closely matches.
        Assert.True(Math.Abs((n.WatchFled + n.WatchYielded) - (f.WatchFled + f.WatchYielded)) <= 0.50,
            $"Watch fled+yielded diverged: near {n.WatchFled + n.WatchYielded:0.00} vs far {f.WatchFled + f.WatchYielded:0.00}.");
        Assert.True(Math.Abs((n.RaiderFled + n.RaiderYielded) - (f.RaiderFled + f.RaiderYielded)) <= 0.50,
            $"Raider fled+yielded diverged: near {n.RaiderFled + n.RaiderYielded:0.00} vs far {f.RaiderFled + f.RaiderYielded:0.00}.");
    }

    [Fact]
    public void Hill_passes_playing_contracts_keys_scripts_pause_and_back()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = BeginWatch(host);
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                Assert.Equal(YardScenario.Watch, scene.Fight.Scenario);
                Assert.Null(stage.Ask(new("yard-view")));
                Assert.True(scene.Overhead);
                Assert.True(stage.Back());
                Assert.False(scene.Overhead);
                Assert.Null(stage.Ask(new("pause")));
                Assert.True(stage.Paused);
                Assert.Null(stage.Ask(new("pause")));
                Assert.False(stage.Paused);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    private static Stage BeginWatch(EngineTestHost host)
    {
        Stage stage = Loaded.Begin(host, "yard");
        host.Call(_ => Assert.Null(stage.Ask(new("scenario", "watch"))));
        return stage;
    }

    private static YardWatchOutcome RunNearFight(WalkGround ground, WalkGrid grid, YardGateCells gateCells, ulong seed)
    {
        YardFight fight = new(ground, grid, gateCells, YardScenario.Watch, gateOpen: true, seed: seed, startFar: false);
        int maxSteps = (int)(90f / ParityNearStep);
        for (int s = 0; s < maxSteps && fight.Winner is null; s++)
            fight.Step(ParityNearStep, YardMap.HillPlayerStart, Vector3.UnitZ);
        return fight.GetWatchOutcome();
    }

    private static YardWatchOutcome RunFarFight(WalkGround ground, WalkGrid grid, YardGateCells gateCells, ulong seed)
    {
        YardFight fight = new(ground, grid, gateCells, YardScenario.Watch, gateOpen: true, seed: seed, startFar: true);
        fight.Rest(90.0);
        return fight.GetWatchOutcome();
    }

    private static void Advance(Stage stage, int steps)
    {
        for (int i = 0; i < steps; i++)
            stage.Step(default, Step);
    }

    private readonly record struct ParityStats(
        int WatchWins,
        int RaiderWins,
        int Draws,
        double WatchWinPct,
        double WatchFallen,
        double WatchFled,
        double WatchYielded,
        double RaiderFallen,
        double RaiderFled,
        double RaiderYielded,
        double Duration,
        double Arrows)
    {
        internal static ParityStats Of(YardWatchOutcome[] all) => new(
            WatchWins: all.Count(o => o.Winner == "watch"),
            RaiderWins: all.Count(o => o.Winner == "raiders"),
            Draws: all.Count(o => o.Winner is not ("watch" or "raiders")),
            WatchWinPct: 100.0 * all.Count(o => o.Winner == "watch") / all.Length,
            WatchFallen: all.Average(o => o.WatchFallen),
            WatchFled: all.Average(o => o.WatchFled),
            WatchYielded: all.Average(o => o.WatchYielded),
            RaiderFallen: all.Average(o => o.RaiderFallen),
            RaiderFled: all.Average(o => o.RaiderFled),
            RaiderYielded: all.Average(o => o.RaiderYielded),
            Duration: all.Average(o => o.Duration),
            Arrows: all.Average(o => o.ArrowsSpent));
    }
}
