using Crossroads.Holding;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Input;
using RustyWorlds.Holding;
using Hands = RustyWorlds.Actors.Hands;

namespace Crossroads.Tests.Holding;

/// <summary>
/// Crossroads proof for #13170 in scene <c>hands</c> over the real Engine: switching during wind-up, at contact and
/// mid-return; changing selection again mid-draw; pausing a two-stage prime after its one spend, swapping and resuming;
/// saving partway; replaying with view hidden, zero-step redraws and a single step spanning two phases; rifle with left
/// bolt before/during/after; switches during guard and held-ready ward; and waiting world <see cref="HeldHands.IsChanging"/>.
/// </summary>
public sealed class HoldingSceneTests
{
    private const float Tick = 1f / 60f;

    [Theory]
    [InlineData(0.05f)] // wind-up
    [InlineData(0.26f)] // at contact
    [InlineData(0.40f)] // mid-return
    public void Switch_during_windup_contact_and_return_keeps_contact_and_swaps_while_lowered(float switchAt) =>
        Loaded.Play("hands", stage =>
        {
            HoldingGame game = ((HoldingScene)stage.Scene).Game;
            Assert.Null(game.BeginStrike());

            bool switched = false;
            int swapsBefore = game.Swaps;
            for (int i = 0; i < 90; i++)
            {
                if (!switched && game.Now >= switchAt - 1e-4)
                {
                    Assert.Null(game.SelectRight(HoldingGame.Rifle));
                    switched = true;
                }
                game.Step(Tick, stage.Player.Feet);
                stage.Scene.Publish();
                if (game.Now < 0.295)
                {
                    HeldSample s = game.Hands.Sample(Hands.Right, game.PlayerDoing);
                    Assert.Equal(HoldingGame.Blade, s.Shown);
                    Assert.Equal(0f, s.Lowered, 4);
                }
            }

            Assert.Equal(swapsBefore + 1, game.Swaps);
            Assert.Equal(1, game.TotalHits);
            Assert.InRange(game.LastContactAt, 0.24f, 0.28f);
            Assert.Equal(HoldingGame.Rifle, game.Hands.ReadyOf(Hands.Right));
        });

    [Fact]
    public void Change_selection_again_during_draw_and_empty_hand() =>
        Loaded.Play("hands", stage =>
        {
            HoldingGame game = ((HoldingScene)stage.Scene).Game;

            // Mid-lower blade -> rifle, change mind to staff -> swaps blade directly to staff.
            Assert.Null(game.SelectRight(HoldingGame.Rifle));
            for (int i = 0; i < 4; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HeldPhase.Lowering, game.Hands.Sample(Hands.Right, game.PlayerDoing).Phase);

            Assert.Null(game.SelectRight(HoldingGame.Staff));
            for (int i = 0; i < 10; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HoldingGame.Staff, game.Hands.ShownOf(Hands.Right));
            Assert.Equal(HeldPhase.Raising, game.Hands.Sample(Hands.Right, game.PlayerDoing).Phase);

            // Mid-raise staff -> select empty hand -> reverses to Lowering and arrives at empty hand.
            Assert.Null(game.SelectRight(null));
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Null(game.Hands.ReadyOf(Hands.Right));
            Assert.True(game.Hands.Sample(Hands.Right, game.PlayerDoing).IsEmpty);
            Assert.Equal(HeldPhase.Ready, game.Hands.Sample(Hands.Right, game.PlayerDoing).Phase);
            Assert.Null(game.BeginStrike()); // bare-hand punch works on empty hand!
            for (int i = 0; i < 30; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(1, game.TotalHits);
        });

    [Fact]
    public void Pause_two_stage_prime_after_one_spend_swap_save_and_resume_spends_once() =>
        Loaded.Play("hands", stage =>
        {
            HoldingGame game = ((HoldingScene)stage.Scene).Game;

            // Equip rifle, fire one shot to empty it.
            Assert.Null(game.SelectRight(HoldingGame.Rifle));
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HoldingGame.Rifle, game.Hands.ReadyOf(Hands.Right));
            Assert.Null(game.BeginStrike());
            Assert.False(game.RifleLoaded);
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(1, game.TotalHits);

            // Start two-stage prime and advance past stage-1 spend (0.40s) to 0.50s.
            int reserveBefore = game.ReserveRounds;
            Assert.Null(game.TogglePrime());
            for (int i = 0; i < 30; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(1, game.TotalSpends);
            Assert.Equal(reserveBefore - 1, game.ReserveRounds);
            Assert.True(game.ReloadSpent);
            Assert.False(game.RifleLoaded);

            // Swap away to blade -> interrupts/pauses prime while preserving stage-1 spend.
            Assert.Null(game.SelectRight(HoldingGame.Blade));
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HoldingGame.Blade, game.Hands.ReadyOf(Hands.Right));
            Assert.True(game.ReloadPaused);

            // Swap back to rifle and resume prime, then save partway through regrip/resume!
            Assert.Null(game.SelectRight(HoldingGame.Rifle));
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Null(game.TogglePrime());
            for (int i = 0; i < 5; i++) game.Step(Tick, stage.Player.Feet); // mid-regrip!
            Assert.Equal(HeldPhase.Regripping, game.Hands.Sample(Hands.Right, game.PlayerDoing).Phase);

            // Save and reload via Stage's real save pipeline (SceneList.From("hands", ...)).
            Assert.True(SceneList.IsSaved("hands"));
            Assert.Null(stage.Ask(new("save")));
            Assert.Null(stage.Ask(new("reload")));
            HoldingGame loaded = ((HoldingScene)stage.Scene).Game;
            Assert.Equal(HeldPhase.Regripping, loaded.Hands.Sample(Hands.Right, loaded.PlayerDoing).Phase);

            for (int i = 0; i < 60; i++) loaded.Step(Tick, stage.Player.Feet);
            Assert.True(loaded.RifleLoaded);
            Assert.Equal(1, loaded.TotalSpends);
            Assert.Equal(reserveBefore - 1, loaded.ReserveRounds);
        });

    [Fact]
    public void Hidden_view_zero_step_redraws_and_single_step_spanning_two_phases_produce_same_outcome()
    {
        (string? Ready, int Hits, (string Deed, float At)[] Contacts, int Spends, bool Loaded) Run(bool hideView, int extraZeroRedraws, bool singleStep)
        {
            (string? Ready, int Hits, (string Deed, float At)[] Contacts, int Spends, bool Loaded) result = default;
            Loaded.Play("hands", stage =>
            {
                HoldingGame game = ((HoldingScene)stage.Scene).Game;
                game.HideView = hideView;

                void Redraw()
                {
                    for (int r = 0; r <= extraZeroRedraws; r++)
                    {
                        game.Step(0f, stage.Player.Feet);
                        stage.Scene.Publish();
                        _ = stage.Scene.Observe();
                    }
                }

                // Strike with blade, switch to rifle mid wind-up, then advance across Strike + Recovery + Lower + Swap + Raise.
                Assert.Null(game.BeginStrike());
                game.Step(0.10f, stage.Player.Feet);
                Redraw();
                Assert.Null(game.SelectRight(HoldingGame.Rifle));

                if (singleStep)
                {
                    game.Step(1.15f, stage.Player.Feet);
                    Redraw();
                }
                else
                {
                    for (int i = 0; i < 115; i++)
                    {
                        game.Step(0.01f, stage.Player.Feet);
                        Redraw();
                    }
                }

                // Fire rifle, wait recovery, then run full two-stage prime (single step vs small steps).
                Assert.Null(game.BeginStrike());
                if (singleStep)
                {
                    game.Step(0.60f, stage.Player.Feet);
                    Redraw();
                }
                else
                {
                    for (int i = 0; i < 60; i++)
                    {
                        game.Step(0.01f, stage.Player.Feet);
                        Redraw();
                    }
                }

                Assert.Null(game.TogglePrime());
                if (singleStep)
                {
                    game.Step(1.00f, stage.Player.Feet);
                    Redraw();
                }
                else
                {
                    for (int i = 0; i < 100; i++)
                    {
                        game.Step(0.01f, stage.Player.Feet);
                        Redraw();
                    }
                }

                result = (game.Hands.ReadyOf(Hands.Right), game.TotalHits, [.. game.Contacts], game.TotalSpends, game.RifleLoaded);
            });
            return result;
        }

        var baseline = Run(hideView: false, extraZeroRedraws: 0, singleStep: false);
        var hidden = Run(hideView: true, extraZeroRedraws: 0, singleStep: false);
        var zeroRedraws = Run(hideView: false, extraZeroRedraws: 4, singleStep: false);
        var singleStep = Run(hideView: false, extraZeroRedraws: 0, singleStep: true);

        Assert.Equal(HoldingGame.Rifle, baseline.Ready);
        Assert.Equal(2, baseline.Hits);
        Assert.Equal(1, baseline.Spends);
        Assert.True(baseline.Loaded);
        Assert.Equal(2, baseline.Contacts.Length);
        Assert.Equal(HoldingGame.BladeSwing, baseline.Contacts[0].Deed);
        Assert.Equal(0.25f, baseline.Contacts[0].At, 3);
        Assert.Equal(HoldingGame.RifleShot, baseline.Contacts[1].Deed);
        Assert.Equal(1.35f, baseline.Contacts[1].At, 3);

        void AssertSame((string? Ready, int Hits, (string Deed, float At)[] Contacts, int Spends, bool Loaded) other)
        {
            Assert.Equal(baseline.Ready, other.Ready);
            Assert.Equal(baseline.Hits, other.Hits);
            Assert.Equal(baseline.Spends, other.Spends);
            Assert.Equal(baseline.Loaded, other.Loaded);
            Assert.Equal(baseline.Contacts.Length, other.Contacts.Length);
            for (int i = 0; i < baseline.Contacts.Length; i++)
            {
                Assert.Equal(baseline.Contacts[i].Deed, other.Contacts[i].Deed);
                Assert.Equal(baseline.Contacts[i].At, other.Contacts[i].At, 3);
            }
        }

        AssertSame(hidden);
        AssertSame(zeroRedraws);
        AssertSame(singleStep);
    }

    [Fact]
    public void Rifle_with_left_bolt_and_switches_during_guard_and_ready_ward() =>
        Loaded.Play("hands", stage =>
        {
            HoldingGame game = ((HoldingScene)stage.Scene).Game;

            // Switch to rifle and verify left bolt fires before, during (after shot recovery), and after.
            Assert.Null(game.SelectRight(HoldingGame.Rifle));
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(SupportState.OnItem, game.Hands.Sample(Hands.Right, game.PlayerDoing).Support);

            Assert.Null(game.BeginBolt());
            Assert.Equal(SupportState.Away, game.Hands.Sample(Hands.Right, game.PlayerDoing).Support);
            Assert.NotNull(game.CanStrike()); // 2H rifle shot waits for left bolt!
            for (int i = 0; i < 20; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(SupportState.Returning, game.Hands.Sample(Hands.Right, game.PlayerDoing).Support);
            for (int i = 0; i < 25; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(SupportState.OnItem, game.Hands.Sample(Hands.Right, game.PlayerDoing).Support);
            Assert.Null(game.BeginStrike());
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Null(game.BeginBolt());
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);

            // Switch back to blade and raise right-hand guard: right switch waits, left lantern switches freely!
            Assert.Null(game.SelectRight(HoldingGame.Blade));
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            game.SetGuard(true);
            for (int i = 0; i < 10; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Null(game.SelectRight(HoldingGame.Rifle));
            game.ToggleLantern();
            for (int i = 0; i < 20; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HoldingGame.Blade, game.Hands.ShownOf(Hands.Right));
            Assert.Equal(HoldingGame.Lantern, game.Hands.ReadyOf(Hands.Left));

            // Drop guard, put lantern away, ready left ward: right blade stays actionable, 2H staff waits!
            game.SetGuard(false);
            game.ToggleLantern();
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Null(game.SelectRight(HoldingGame.Blade));
            for (int i = 0; i < 40; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Null(game.ToggleWard());
            for (int i = 0; i < 20; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HoldingGame.Ward, game.PlayerDoing.Of(Hands.Left).Ready?.Name);
            Assert.Null(game.CanStrike()); // 1H blade stays actionable during left ward!
            Assert.Null(game.SelectRight(HoldingGame.Staff));
            for (int i = 0; i < 20; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HoldingGame.Blade, game.Hands.ShownOf(Hands.Right)); // staff waits for ward!
            Assert.Null(game.ToggleWard()); // put ward away
            for (int i = 0; i < 45; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HoldingGame.Staff, game.Hands.ReadyOf(Hands.Right));

            // Carrying the two-handed staff with an empty left hand blocks independent left bolt and ward until leaving the staff.
            Assert.Null(game.Hands.ShownOf(Hands.Left));
            Assert.NotNull(game.CanBolt());
            Assert.NotNull(game.BeginBolt());
            Assert.NotNull(game.CanWard());
            Assert.NotNull(game.ToggleWard());

            Assert.Null(game.SelectRight(HoldingGame.Rifle));
            for (int i = 0; i < 45; i++) game.Step(Tick, stage.Player.Feet);
            Assert.Equal(HoldingGame.Rifle, game.Hands.ReadyOf(Hands.Right));
            Assert.Null(game.CanBolt());
            Assert.Null(game.BeginBolt());
        });

    [Fact]
    public void Waiting_world_finishes_swap_and_stops() =>
        Loaded.Play("hands", stage =>
        {
            HoldingGame game = ((HoldingScene)stage.Scene).Game;
            stage.Play.Waits = true;
            // Let the player land from spawn height first.
            for (int i = 0; i < 60 && stage.Play.Rate > 0; i++) stage.Step(default, Tick);

            Assert.Equal(0d, stage.Play.Rate);
            Assert.Null(stage.Ask(new("equip", HoldingGame.Rifle)));
            Assert.True(game.Hands.IsChanging);
            Assert.Equal(1d, stage.Play.Rate);

            for (int i = 0; i < 40 && stage.Play.Rate > 0; i++)
                stage.Step(default, Tick);

            Assert.False(game.Hands.IsChanging);
            Assert.Equal(0d, stage.Play.Rate);
            Assert.Equal(HoldingGame.Rifle, game.Hands.ReadyOf(Hands.Right));
        });

    [Fact]
    public void Shot_under_way_is_drawn_and_hit_is_told() =>
        Loaded.Play("hands", stage =>
        {
            HoldingScene scene = (HoldingScene)stage.Scene;
            HoldingGame game = scene.Game;

            // 1. Cast bolt through real CastBolt key press -> bolt flies in Strikes.Shots, is drawn, then hits the 5 m far post and tells it.
            Assert.True(stage.Press(new ActionEvent(Keys.CastBolt, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.CastBolt, ActionEdge.Released)));

            bool sawBoltDrawn = false;
            for (int i = 0; i < 50; i++)
            {
                stage.Step(default, Tick);
                scene.Publish();
                if (game.Strikes.Shots.Length > 0 && scene.DrawnShots > 0) sawBoltDrawn = true;
            }
            Assert.True(sawBoltDrawn, "Expected the flying bolt to be drawn while in flight.");
            Assert.Equal(1, game.TotalHits);
            Assert.Equal("bolt", game.LastHitBy);
            Assert.True(scene.DrawnFlashes > 0, "Expected an impact flash after the bolt hit.");
            Assert.Contains("struck by bolt", stage.Notice);

            // 2. Equip rifle and fire -> bullet flies in Strikes.Shots, is drawn, hits far post, and is told.
            Assert.Null(stage.Ask(new("equip", HoldingGame.Rifle)));
            for (int i = 0; i < 45; i++) stage.Step(default, Tick);
            Assert.True(stage.Press(new ActionEvent(Keys.Strike, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.Strike, ActionEdge.Released)));

            bool sawRifleShotDrawn = false;
            for (int i = 0; i < 45; i++)
            {
                stage.Step(default, Tick);
                scene.Publish();
                if (game.Strikes.Shots.Length > 0 && scene.DrawnShots > 0) sawRifleShotDrawn = true;
            }
            Assert.True(sawRifleShotDrawn, "Expected the rifle shot to be drawn while in flight.");
            Assert.Equal(2, game.TotalHits);
            Assert.Equal("rifle shot", game.LastHitBy);
            Assert.Contains("struck by rifle shot", stage.Notice);

            // 3. Pulling trigger on empty rifle through real player input (stage.Press) clicks, sets DryClickAt, tells "empty, F loads it", and fires no new shot.
            //    Availability queries (WouldRefuse) remain side-effect free.
            int soundedBefore = game.Sounded;
            double clickBefore = game.DryClickAt;
            _ = stage.Actions.WouldRefuse(new("strike"));
            Assert.Equal(soundedBefore, game.Sounded);
            Assert.Equal(clickBefore, game.DryClickAt);

            Assert.True(stage.Press(new ActionEvent(Keys.Strike, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.Strike, ActionEdge.Released)));
            stage.Step(default, Tick);
            Assert.True(game.Sounded > soundedBefore);
            Assert.Contains("click", game.Events);
            Assert.True(game.DryClickAt > clickBefore);
            Assert.Contains("empty, F loads it", stage.Notice);
            Assert.Equal(0, game.Strikes.Shots.Length);
            Assert.Equal(2, game.TotalHits);
        });

    [Fact]
    public void Casting_with_lantern_or_rifle_draws_at_most_one_left_arm() =>
        Loaded.Play("hands", stage =>
        {
            HoldingScene scene = (HoldingScene)stage.Scene;
            HoldingGame game = scene.Game;

            // Equip lantern with blade out, then cast bolt (1) and ready ward (V): never draw two left arms at once.
            Assert.True(stage.Press(new ActionEvent(Keys.OffHand, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.OffHand, ActionEdge.Released)));
            for (int i = 0; i < 20; i++)
            {
                stage.Step(default, Tick);
                scene.Publish();
                Assert.InRange(scene.DrawnLeftArms, 0, 1);
            }
            Assert.Equal(HoldingGame.Lantern, game.Hands.ReadyOf(Hands.Left));

            Assert.True(stage.Press(new ActionEvent(Keys.CastBolt, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.CastBolt, ActionEdge.Released)));
            for (int i = 0; i < 45; i++)
            {
                stage.Step(default, Tick);
                scene.Publish();
                Assert.Equal(1, scene.DrawnLeftArms);
            }

            Assert.True(stage.Press(new ActionEvent(Keys.ReadyWard, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.ReadyWard, ActionEdge.Released)));
            for (int i = 0; i < 20; i++)
            {
                stage.Step(default, Tick);
                scene.Publish();
                Assert.Equal(1, scene.DrawnLeftArms);
            }
            Assert.Equal(HoldingGame.Ward, game.PlayerDoing.Of(Hands.Left).Ready?.Name);

            // Drop ward and lantern, switch to rifle, cast bolt: still at most one left arm across wind-up and support return.
            Assert.True(stage.Press(new ActionEvent(Keys.ReadyWard, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.ReadyWard, ActionEdge.Released)));
            Assert.True(stage.Press(new ActionEvent(Keys.OffHand, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.OffHand, ActionEdge.Released)));
            Assert.Null(stage.Ask(new("equip", HoldingGame.Rifle)));
            for (int i = 0; i < 45; i++)
            {
                stage.Step(default, Tick);
                scene.Publish();
                Assert.InRange(scene.DrawnLeftArms, 0, 1);
            }
            Assert.True(stage.Press(new ActionEvent(Keys.CastBolt, ActionEdge.Pressed)));
            Assert.True(stage.Press(new ActionEvent(Keys.CastBolt, ActionEdge.Released)));
            for (int i = 0; i < 45; i++)
            {
                stage.Step(default, Tick);
                scene.Publish();
                Assert.InRange(scene.DrawnLeftArms, 0, 1);
            }
        });

    [Fact]
    public void Help_stays_out_of_notice_rifle_changes_slower_than_blade_and_dummy_blow_is_caught() =>
        Loaded.Play("hands", stage =>
        {
            HoldingScene scene = (HoldingScene)stage.Scene;
            HoldingGame game = scene.Game;

            // Notice carries status only; key help lives in "How to play now" (SceneHelp).
            Assert.DoesNotContain("switch", stage.Notice, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("switches right-hand item", stage.SceneHelp);

            // Per-item timings: rifle is slower than blade.
            HeldItemSpec bladeSpec = HoldingGame.SpecOf(HoldingGame.Blade);
            HeldItemSpec rifleSpec = HoldingGame.SpecOf(HoldingGame.Rifle);
            Assert.True(rifleSpec.LowerSeconds > bladeSpec.LowerSeconds);
            Assert.True(rifleSpec.RaiseSeconds > bladeSpec.RaiseSeconds);

            // Optional sparring dummy (off by default): turning it on lets guard catch an incoming blow.
            Assert.False(game.DummyActive);
            Assert.Null(stage.Ask(new("dummy")));
            Assert.True(game.DummyActive);
            game.SetGuard(true);
            bool stopped = false;
            for (int i = 0; i < 160 && !stopped; i++)
            {
                game.Step(Tick, stage.Player.Feet);
                if (game.StatusLine?.Contains("guard stopped", StringComparison.OrdinalIgnoreCase) == true)
                    stopped = true;
            }
            Assert.True(stopped, "Expected raised right-hand guard to stop the sparring dummy's blow.");
        });
}
