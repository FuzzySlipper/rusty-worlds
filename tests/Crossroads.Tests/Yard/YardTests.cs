using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Yard;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Yard;

/// <summary>
/// Real-Engine tests for Minds 4 (#13206):
/// four raiders coordinating in a farmyard, three wolves with a companion on a dark road at night,
/// #13006 PreferInFront slot preference, V overhead debug view, and save/restore round-trips.
/// </summary>
public sealed class YardTests
{
    private const float Step = 1f / 60f;

    [Fact]
    public void Farmyard_raiders_coordinate_truthfully_first_arrow_misses_and_hands_off_presses_to_next()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "yard");
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                YardFight fight = scene.Fight;

                YardFighter leader = fight.Find("leader")!;
                YardFighter raider2 = fight.Find("raider-2")!;
                YardFighter raider3 = fight.Find("raider-3")!;
                YardFighter archer = fight.Find("archer")!;

                // Zero omniscience before stepping: nobody knows of the player yet.
                Assert.False(leader.KnowsPlayer);
                Assert.False(raider3.KnowsPlayer);

                // Step a few ticks: leader spots player, emits truthful Spotted callout, allies hear and join CombatGroup.
                Advance(stage, 30);

                Assert.True(leader.KnowsPlayer);
                Assert.True(raider2.KnowsPlayer);
                Assert.True(raider3.KnowsPlayer);
                Assert.True(archer.KnowsPlayer);

                Assert.Contains(fight.Callouts, c => c.Kind == CalloutKind.Spotted && c.SpeakerId == leader.NumericId);
                Assert.Contains(fight.Callouts, c => c.Kind == CalloutKind.Flanks && c.SpeakerId == raider3.NumericId && c.Line.Contains("Round the side!", StringComparison.Ordinal));

                // Distinct coordinated parts across the four raiders: Presses, Next, Flanks, Shoots.
                Assert.Equal(GroupPart.Presses, fight.PartOf(leader));
                Assert.Equal(GroupPart.Next, fight.PartOf(raider2));
                Assert.Equal(GroupPart.Flanks, fight.PartOf(raider3));
                Assert.Equal(GroupPart.Shoots, fight.PartOf(archer));

                // Step 2s first to confirm flanker routes wide round the west side of the barn, then 6s more for archer & handoff.
                Vector3 raider3Start = raider3.Feet;
                Advance(stage, 120);
                Assert.True(raider3.Feet.X < -4.5f, $"Flanker should route wide round the west side of the barn; X={raider3.Feet.X:0.00}.");

                Advance(stage, 360);

                Assert.True(fight.ShotsFired >= 1, "Archer should loose at least one arrow with a clear line.");
                Assert.True(fight.FirstArrowsMissed >= 1, "Archer's first shot at the player must miss (Spared.First).");
                Assert.True(fight.TurnHandoffs >= 1, $"Expected smooth Presses -> Next handoff without queueing; handoffs={fight.TurnHandoffs}.");
                // Flanker arrives on the player's left side rather than queueing behind the leader.
                Assert.True(Vector3.Distance(raider3Start, raider3.Feet) > 4.0f, "Flanker should actively come round the barn.");
                Assert.True(raider3.Feet.X < -1.0f, $"Flanker should come in from the player's left side; X={raider3.Feet.X:0.00}.");
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Farmyard_tactical_mode_enables_covering_the_archer_with_truthful_callout()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "yard");
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                YardFight fight = scene.Fight;

                Assert.Null(stage.Ask(new("tactical", "on")));
                Assert.True(fight.Tactical);

                Advance(stage, 30);

                YardFighter archer = fight.Find("archer")!;
                Assert.Equal(GroupPart.Shoots, fight.PartOf(archer));
                Assert.Contains(fight.Fighters, f => fight.PartOf(f) == GroupPart.Covers);
                Assert.Contains(fight.Callouts, c => c.Kind == CalloutKind.Covers);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Leader_fall_pauses_group_breaks_archer_yields_cornered_raider_and_spares_unseen_flanker_behind_barn()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "yard");
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                YardFight fight = scene.Fight;

                YardFighter leader = fight.Find("leader")!;
                YardFighter raider2 = fight.Find("raider-2")!;
                YardFighter raider3 = fight.Find("raider-3")!;
                YardFighter archer = fight.Find("archer")!;

                // Let the group spot & engage for half a second.
                Advance(stage, 30);

                // Place raider-3 squarely behind the west barn wall (completely occluded from the yard center where leader stands).
                raider3.Feet = new Vector3(-9.8f, 0f, -1.8f);
                // Place leader & raider-2 & archer in open sight of each other in the central yard.
                leader.Feet = new Vector3(0.4f, 0f, 1.5f);
                raider2.Feet = new Vector3(2.0f, 0f, 0.8f);
                archer.Feet = new Vector3(3.4f, 0f, -4.0f);
                Assert.False(fight.GateOpen); // Gate is shut behind the player.

                // Strike the leader down!
                Assert.True(fight.DamageFighter("leader", 100f));
                Assert.False(leader.Alive);

                // Step 0.1s: witnesses in sight immediately trigger LeaderFallPause + LeaderFell callout.
                Advance(stage, 6);
                Assert.True(fight.EnemyGroup.IsLeaderFallPaused, "Leader fall must trigger LeaderFallPause window.");
                Assert.Contains(fight.Callouts, c => c.Kind == CalloutKind.LeaderFell);
                Assert.True(archer.KnowsLeaderFell);
                Assert.True(raider2.KnowsLeaderFell);
                // Raider-3 behind the barn did NOT see the leader fall and retains full steady heart!
                Assert.False(raider3.KnowsLeaderFell, "Raider behind the barn must not know the leader fell without seeing it.");

                // Advance ~1.6s (past WaversFor 0.8s + witness delay): archer breaks and runs; raider-2 wavers; unseen raider-3 stays steady!
                // Keep raider-3 behind the barn for this check so we isolate the LoS rule cleanly.
                for (int i = 0; i < 100; i++)
                {
                    raider3.Feet = new Vector3(-9.8f, 0f, -1.8f);
                    stage.Step(default, Step);
                }

                Assert.Equal(Heart.Broken, archer.Heart.Is);
                Assert.True(archer.Bout is YardBout.Runs or YardBout.Yields, $"Expected archer to break after leader fell; bout={archer.Bout}.");
                Assert.Equal(Heart.Wavering, raider2.Heart.Is);
                Assert.Equal(Heart.Steady, raider3.Heart.Is);
                Assert.False(raider3.KnowsLeaderFell);

                // Wound raider-2 while the gate is shut -> raider-2 breaks and YIELDS (drops sword & kneels!).
                raider2.Feet = new Vector3(1.2f, 0f, 4.8f);
                Assert.True(fight.DamageFighter("raider-2", 26f));
                Advance(stage, 70);

                Assert.Equal(Heart.Broken, raider2.Heart.Is);
                Assert.Equal(YardBout.Yields, raider2.Bout);
                Assert.True(fight.Yields.Has(raider2.ActorId), "Cornered wounded raider with gate shut must register in Yields.");
                Assert.True(raider2.HasWeaponDropped);

                // Verify unfocused player swing passes over a yielded raider (only deliberate direct aim hits them).
                float yieldedHpBefore = raider2.Health;
                stage.Player.Place(raider2.Feet + new Vector3(0f, 0f, 1.4f), yawDegrees: 30f); // Aimed 30° off raider-2
                fight.YouStrike(stage.Player.Forward);
                Advance(stage, 30);
                Assert.Equal(yieldedHpBefore, raider2.Health);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Wolves_on_night_road_howl_flank_use_independent_companion_circle_and_break_without_yielding()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = BeginYard(host, "wolves");
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                YardFight fight = scene.Fight;
                Assert.Equal(YardScenario.Wolves, fight.Scenario);

                YardFighter comp = fight.Companion!;
                YardFighter wolf1 = fight.Find("wolf-1")!;
                YardFighter wolf2 = fight.Find("wolf-2")!;
                YardFighter wolf3 = fight.Find("wolf-3")!;

                // Initially wolves 2 & 3 are screened by roadside tree trunks and do not know of the player.
                Assert.False(wolf1.KnowsPlayer);
                Assert.False(wolf2.KnowsPlayer);
                Assert.False(wolf3.KnowsPlayer);

                // Step briefly: wolf-1 spots player and howls (truthful Spotted callout), alerting wolf-2 and wolf-3!
                Advance(stage, 20);
                Assert.Contains(fight.Callouts, c => c.Kind == CalloutKind.Spotted && c.SpeakerId == wolf1.NumericId && c.Line.Contains("howls", StringComparison.Ordinal));
                Assert.True(wolf2.KnowsPlayer, "wolf-2 must learn of player from wolf-1's howl.");
                Assert.True(wolf3.KnowsPlayer, "wolf-3 must learn of player from wolf-1's howl.");

                // Pack assigns 1 Presses + 2 Flanks, never Covers or FetchesHelp!
                Assert.Equal(GroupPart.Presses, fight.PartOf(wolf1));
                Assert.Equal(GroupPart.Flanks, fight.PartOf(wolf2));
                Assert.Equal(GroupPart.Flanks, fight.PartOf(wolf3));
                Assert.DoesNotContain(fight.Fighters, f => fight.PartOf(f) is GroupPart.Covers or GroupPart.FetchesHelp);

                // Advance until companion engages a wolf on its OWN independent MeleeCircle & Pressure.
                bool companionTookIndependentTarget = false;
                bool wolfKilledByCompanion = false;
                for (int i = 0; i < 600; i++)
                {
                    stage.Step(default, Step);
                    if (fight.Fighters.Any(f => !f.IsCompanion && f.Alive && f.FocusTargetId == comp.NumericId && f.LastPlaceTargetId == comp.NumericId))
                        companionTookIndependentTarget = true;
                    if (fight.Fighters.Any(f => !f.IsCompanion && !f.Alive))
                    {
                        wolfKilledByCompanion = true;
                        break;
                    }
                }

                Assert.True(companionTookIndependentTarget, "Wolf engaged by companion must claim melee slots on companion's independent target ID, never player's.");
                Assert.True(wolfKilledByCompanion, "Companion should strike one wolf down during the road fight.");
                Assert.True(fight.CompanionHitsDealt >= 1);

                // Ensure remaining wolves have clear line to see the fallen packmate, then step past WaversFor (0.8s):
                // pack courage depends on pack size -> remaining 2 wolves break and run to the edge of the wood and NEVER yield!
                Advance(stage, 180);

                YardFighter[] survivors = [.. fight.Fighters.Where(f => !f.IsCompanion && f.Alive)];
                Assert.NotEmpty(survivors);
                Assert.All(survivors, w =>
                {
                    Assert.Equal(Heart.Broken, w.Heart.Is);
                    Assert.True(w.Bout is YardBout.Runs or YardBout.Escaped, $"{w.Name} should flee to woodline; bout={w.Bout}.");
                    Assert.False(fight.Yields.Has(w.ActorId), "Animals must never yield.");
                });
                Assert.Empty(fight.Yields.All);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void PreferInFront_toggle_places_new_melee_slots_in_front_of_player_in_yard_scene()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "yard");
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                YardFight fight = scene.Fight;
                YardFighter leader = fight.Find("leader")!;

                // Step once so leader joins group as Presses.
                Advance(stage, 10);

                // Put player facing -Z (north) and leader slightly behind/beside player (south-east of player at Z > player.Z).
                Vector3 playerFeet = new(0f, 0f, 2.0f);
                stage.Player.Place(playerFeet, yawDegrees: 0f); // Forward = (0, 0, -1)
                leader.Feet = new Vector3(1.5f, 0f, 3.6f);      // Behind player (+Z side)

                // With PreferInFront = true, recreating circle & claiming a fresh slot must pick a front-hemisphere slot (dot > 0, i.e. Z < playerFeet.Z)!
                fight.SetPreferInFront(false);
                fight.SetPreferInFront(true);
                Assert.True(fight.PreferInFront);
                stage.Step(default, Step);

                Assert.Equal(MeleeTurnKind.Slot, leader.LastPlace.Kind);
                Vector3 toSlotFront = (leader.LastPlace.Point - playerFeet) with { Y = 0f };
                Assert.True(Vector3.Dot(toSlotFront, fight.PlayerForward) > 0f,
                    $"PreferInFront=true must pick a slot in front of player (dot > 0); slot={leader.LastPlace.Point}, player={playerFeet}, forward={fight.PlayerForward}.");

                // Now toggle PreferInFront = false via word command and re-claim from the exact same behind position -> picks nearest slot behind player (dot < 0)!
                leader.Feet = new Vector3(1.5f, 0f, 3.6f);
                Assert.Null(stage.Ask(new("prefer-front", "off")));
                Assert.False(fight.PreferInFront);
                stage.Step(default, Step);

                Assert.Equal(MeleeTurnKind.Slot, leader.LastPlace.Kind);
                Vector3 toSlotOff = (leader.LastPlace.Point - playerFeet) with { Y = 0f };
                Assert.True(Vector3.Dot(toSlotOff, fight.PlayerForward) < 0f,
                    $"PreferInFront=false should pick the nearest slot behind player (dot < 0); slot={leader.LastPlace.Point}, player={playerFeet}.");
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Overhead_V_view_and_save_reload_round_trip_work_for_both_scenarios()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "yard");
        try
        {
            host.Call(_ =>
            {
                Assert.True(SceneList.IsSaved("yard"));

                YardScene scene = Assert.IsType<YardScene>(stage.Scene);
                Advance(stage, 45);

                // Toggle V overhead view via action.
                Assert.False(scene.Overhead);
                Assert.Null(scene.OverheadCamera);
                Assert.Null(stage.Ask(new("yard-view")));
                Assert.True(scene.Overhead);
                Assert.NotNull(scene.OverheadCamera);
                Assert.Contains("[V OVERHEAD]", stage.Notice);
                scene.Publish();

                // Save and reload mid-fight while Overhead is active -> Everything() must match bit-for-bit!
                string beforeReload = scene.Everything();
                int calloutsBefore = scene.Fight.Callouts.Count;
                stage.Reload();

                YardScene reloaded = Assert.IsType<YardScene>(stage.Scene);
                Assert.True(reloaded.Overhead);
                Assert.Equal(beforeReload, reloaded.Everything());
                Assert.Equal(calloutsBefore, reloaded.Fight.Callouts.Count);

                // Escape / Back cleanly exits overhead view.
                Assert.True(reloaded.Back());
                Assert.False(reloaded.Overhead);
                Assert.Null(reloaded.OverheadCamera);

                // Switch to wolves scenario in place, step, toggle V, and reload cleanly.
                Assert.Null(stage.Ask(new("scenario", "wolves")));
                Assert.Equal(YardScenario.Wolves, reloaded.Fight.Scenario);
                Advance(stage, 45);
                Assert.Null(stage.Ask(new("yard-view")));
                reloaded.Publish();

                string wolvesBefore = reloaded.Everything();
                stage.Reload();
                YardScene reloadedWolves = Assert.IsType<YardScene>(stage.Scene);
                Assert.Equal(YardScenario.Wolves, reloadedWolves.Fight.Scenario);
                Assert.Equal(wolvesBefore, reloadedWolves.Everything());
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Theory]
    [InlineData("yard")]
    public void Yard_and_road_pass_playing_contracts_keys_scripts_pause_and_back(string scene)
    {
        Crossroads.Tests.Playing.KeysAndWordsTests keys = new();
        keys.Every_key_has_its_action_and_every_action_its_key(scene);
        keys.In_a_pause_all_but_the_pack_is_refused_and_says_so(scene);
        keys.The_list_says_truly_what_an_action_takes_time_for(scene);

        new Crossroads.Tests.Playing.TidierScreensTests()
            .Escape_and_controller_Back_step_back_one_layer_at_a_time_in_every_scene(scene);

        new Crossroads.Tests.Playing.ScriptTests()
            .Every_scene_goes_as_its_script_expects_and_the_same_again_from_the_script_of_a_game_left_in_the_middle(scene);

        new Crossroads.Tests.Playing.EveryKeyInTurnTests()
            .The_same_by_key_and_in_words_ends_the_same(scene, changed: false);

        new Crossroads.Tests.Scenes.WaitingTests()
            .However_long_you_stand_and_look_nothing_changes(scene);
    }

    [Fact]
    public void Road_switch_to_watch_and_walk_to_cart_and_gate_never_gets_stuck()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = BeginYard(host, "wolves");
        try
        {
            host.Call(_ =>
            {
                stage.Play.Waits = true;
                using QaRunner runner = new(
                    stage,
                    oracles: [QaOracles.NoStuckOrOutOfPlaceActors(flagPlayerStuck: true)]);

                // Replay road-qwen4 sequence: walk in road (creating Going on road's WalkGrid), switch to raiders/watch,
                // exit through south gate, walk west & north to (-13.8, -12.5), rest so watch fight settles, then go cart & go gate.
                string[] replay =
                [
                    "go companion",
                    "scenario raiders",
                    "scenario watch",
                    "go gate",
                    "go south",
                    "go south-east",
                    "go west",
                    "go north",
                    "rest",
                    "go cart",
                    "go gate",
                ];
                foreach (string cmd in replay)
                {
                    QaStepResult res = runner.Run(cmd, () => stage.Step(Step));
                    Assert.Empty(res.Violations);
                    Assert.NotEqual(GoingState.Stuck, ((ITypedGame)stage).Going?.State);
                }
                Assert.Equal(GoingState.There, ((ITypedGame)stage).Going?.State);
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }

        // Also verify switching scenarios refreshes Stage.Going's WalkGrid when the gate is shut (no stale road grid cache).
        Stage shutStage = BeginYard(host, "wolves");
        try
        {
            host.Call(_ =>
            {
                shutStage.Play.Waits = true;
                using QaRunner runner = new(
                    shutStage,
                    oracles: [QaOracles.NoStuckOrOutOfPlaceActors(flagPlayerStuck: true)]);

                string[] shutReplay =
                [
                    "go companion",
                    "scenario watch",
                    "go gate",
                    "go south",
                    "go west",
                    "go north",
                    "yard-gate shut",
                    "go cart",
                ];
                foreach (string cmd in shutReplay)
                {
                    QaStepResult res = runner.Run(cmd, () => shutStage.Step(Step));
                    Assert.Empty(res.Violations);
                    Assert.NotEqual(GoingState.Stuck, ((ITypedGame)shutStage).Going?.State);
                }
                Assert.Equal(GoingState.NoWay, ((ITypedGame)shutStage).Going?.State);
            });
        }
        finally
        {
            host.Call(_ => shutStage.Dispose());
        }
    }

    [Fact]
    public void Yard_toggles_repeated_idempotently_report_clear_outcomes_with_zero_silent_refusals()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "yard");
        try
        {
            host.Call(_ =>
            {
                stage.Play.Waits = true;
                using QaRunner runner = new(
                    stage,
                    oracles: QaOracles.Standard());

                string[] commands =
                [
                    "yard-gate open",
                    "yard-gate open",
                    "yard-gate shut",
                    "yard-gate shut",
                    "prefer-front on",
                    "prefer-front on",
                    "prefer-front off",
                    "prefer-front off",
                    "tactical on",
                    "tactical on",
                    "tactical off",
                    "tactical off",
                    "yard-view",
                    "yard-view",
                    "away far",
                    "away far",
                    "away near",
                    "away near",
                    "scenario raiders",
                    "scenario raiders",
                    "scenario watch",
                    "scenario watch",
                    "away far",
                    "away far",
                    "away near",
                    "away near",
                    "yard-gate open",
                    "yard-gate open",
                    "scenario wolves",
                    "scenario wolves",
                    "yard-gate open",
                    "yard-gate open",
                ];

                foreach (string cmd in commands)
                {
                    QaStepResult res = runner.Run(cmd, () => stage.Step(Step));
                    Assert.Equal(RequestOutcome.Completed, res.Action.Request.Outcome);
                    Assert.False(string.IsNullOrWhiteSpace(res.Action.Request.Came), $"Expected clear outcome for '{cmd}'.");
                    Assert.NotEqual("Done.", res.Action.Request.Came);
                    Assert.DoesNotContain(res.Violations, v => v.Oracle == "no-silent-refusals");
                }
                Assert.DoesNotContain(runner.Violations, v => v.Oracle == "no-silent-refusals");
            });
        }
        finally
        {
            host.Call(_ => stage.Dispose());
        }
    }

    [Fact]
    public void Companion_and_watch_winners_clear_stale_fights_bout_after_all_hostiles_flee_or_fall()
    {
        using EngineTestHost host = Loaded.Host();
        Stage road = BeginYard(host, "wolves");
        try
        {
            host.Call(_ =>
            {
                road.Play.Waits = true;
                YardScene scene = Assert.IsType<YardScene>(road.Scene);
                YardFight fight = scene.Fight;
                YardFighter comp = fight.Companion!;

                using AgentSession agent = new(road);
                // Hold guard while wolves attack and companion fights until all wolves fall or break and flee.
                agent.Act("guard up", () => road.Step(Step));
                agent.Act("guard down", () => road.Step(Step));

                // Ensure any remaining active wolves have finished fleeing/falling.
                for (int i = 0; i < 600 && fight.Fighters.Any(f => !f.IsCompanion && f.ActiveInCombat); i++)
                    road.Step(Step);
                // Let any in-progress companion swing finish cleanly.
                for (int i = 0; i < 120 && comp.ActionState != DoingIs.Free; i++)
                    road.Step(Step);
                road.Step(Step);

                Assert.DoesNotContain(fight.Fighters, f => !f.IsCompanion && f.ActiveInCombat);
                Assert.Equal(YardBout.Free, comp.Bout);
                Assert.NotEqual(YardBout.Fights, comp.Bout);

                Observation obs = agent.Observe();
                Shown? seenCompanion = obs.Sees.Concat(obs.Knows).FirstOrDefault(s => s.Name == "companion");
                Assert.NotNull(seenCompanion);
                Fact boutFact = Assert.Single(seenCompanion!.Facts, f => f.Name == "bout");
                Assert.Equal("Free", boutFact.Value?.ToString());
                Assert.DoesNotContain("Fights", boutFact.Words, StringComparison.Ordinal);
            });
        }
        finally
        {
            host.Call(_ => road.Dispose());
        }

        // Also verify in hill (Watch vs Raiders) that surviving winners clear Bout.Fights once Winner is settled.
        Stage hill = BeginYard(host, "watch");
        try
        {
            host.Call(_ =>
            {
                YardScene scene = Assert.IsType<YardScene>(hill.Scene);
                YardFight fight = scene.Fight;
                Assert.Null(hill.Ask(new("rest", Much: 60)));
                Assert.NotNull(fight.Winner);
                Assert.DoesNotContain(fight.Fighters, f => f.Alive && f.Bout == YardBout.Fights);
                Assert.Contains(fight.Fighters, f => f.Alive && f.Bout == YardBout.Free);
            });
        }
        finally
        {
            host.Call(_ => hill.Dispose());
        }
    }

    private static void Advance(Stage stage, int steps)
    {
        for (int i = 0; i < steps; i++)
            stage.Step(default, Step);
    }

    private static Stage BeginYard(EngineTestHost host, string scenario)
    {
        Stage stage = Loaded.Begin(host, "yard");
        host.Call(_ => Assert.Null(stage.Ask(new("scenario", scenario))));
        return stage;
    }
}
