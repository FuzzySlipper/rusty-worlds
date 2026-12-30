using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Moving;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Moving;

public sealed class InWaterTests
{
    private const float Step = 1f / 60f;
    private const float StandingHeight = 1.8f, CrouchedHeight = 1.1f, Radius = .3f;
    private static readonly BodySize Standing = new(Radius, StandingHeight);
    private static readonly BodySize Crouched = new(Radius, CrouchedHeight);

    [Fact]
    public void Bank_wade_float_dive_surface_reenter_and_climb_out_on_real_engine() => InBasin(
        [
            // Dry shore at z = 4..8 (y = 0.5), sloped bank at z = 0..4 (y = 0.5 down to -3.2), deep bed at z = -10..0 (y = -3.2).
            // Submerged arch at z = -3..-2 spanning y = -0.8..+1.0: floating head hits it, diving passes cleanly underneath (2.4 m gap for 1.8 m body).
            Box(new(-5f, -4f, 4f), new(5f, .5f, 8f)),
            Box(new(-5f, -4f, -10f), new(5f, -3.2f, 4f)),
            Box(new(-5f, -.8f, -3f), new(5f, 1f, -2f)),
        ],
        [
            // Walkable sloped ramp from (z=4, y=0.5) down to (z=0, y=-3.2).
            (new(-5f, .5f, 4f), new(5f, .5f, 4f), new(5f, -3.2f, 0f), new(-5f, -3.2f, 0f)),
        ],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot onFoot = new(new MoveTuning { WalkSpeed = 4.5f, StrideLength = .9f });
            InWater water = new(new SwimTuning
            {
                WadeDepth = 1.2f,
                Speed = 3.2f,
                Acceleration = 10f,
                Drag = 2.5f,
                GravityScale = 1f,
                Buoyancy = 1.25f,
                DiveBuoyancy = .35f,
                AirwayBelowTop = .22f,
                AirwaySlack = .06f,
            });
            WaterRig rig = WaterRig.At(baseline, new(0f, .5f, 6f));

            WaterFact SampleWater(Vector3 feet)
            {
                if (feet.Z > 3.6f) return WaterFact.Dry;
                float bed = feet.Z <= 0f ? -3.2f : -3.2f + feet.Z / 4f * 3.7f;
                return WaterFact.Still(surface: 0f, bed: bed);
            }

            // 1. Walk from dry bank down into shallow water (Wading), then deep water (Swimming/floating).
            bool sawDry = false, sawWading = false, sawSwimming = false;
            for (int i = 0; i < 240; i++)
            {
                rig.Step(engine, session, onFoot, water, baseline, SampleWater(rig.Feet), new(0f, 1f), verticalIntent: 0f, Step);
                if (rig.LastSwim.State == WaterState.Dry) sawDry = true;
                if (rig.LastSwim.State == WaterState.Wading) sawWading = true;
                if (rig.LastSwim.State == WaterState.Swimming)
                {
                    sawSwimming = true;
                    Assert.True(rig.LastMove.SteppedAside);
                    Assert.Equal(0, rig.LastMove.StepsEarned);
                }
                if (rig.Feet.Z < -.8f && sawSwimming) break;
            }
            Assert.True(sawDry && sawWading && sawSwimming, $"Expected Dry, Wading, Swimming; got dry={sawDry}, wade={sawWading}, swim={sawSwimming}");
            Assert.False(rig.LastSwim.AirwaysSubmerged);

            // 2. Dive under the submerged arch (z = -3..-2, bottom at y = -0.8) and emerge on the far side (z < -4).
            bool sawSubmerged = false;
            for (int i = 0; i < 240; i++)
            {
                rig.Step(engine, session, onFoot, water, baseline, SampleWater(rig.Feet), new(0f, 1f), verticalIntent: -1f, Step);
                if (rig.LastSwim.AirwaysSubmerged) sawSubmerged = true;
                if (rig.Feet.Z < -4.2f) break;
            }
            Assert.True(sawSubmerged, "Expected submerged airways while diving under the arch.");
            Assert.True(rig.Feet.Z < -4f, $"Expected to dive under arch to z < -4, got {rig.Feet}");
            Assert.Equal(WaterState.Submerged, rig.LastSwim.State);

            // 3. Release dive / rise to surface on the far side of the arch.
            for (int i = 0; i < 180; i++)
            {
                rig.Step(engine, session, onFoot, water, baseline, SampleWater(rig.Feet), Vector2.Zero, verticalIntent: 1f, Step);
                if (!rig.LastSwim.AirwaysSubmerged) break;
            }
            Assert.False(rig.LastSwim.AirwaysSubmerged, $"Expected to surface past arch, airwayY={rig.LastSwim.AirwayY:F2}");
            Assert.Equal(WaterState.Swimming, rig.LastSwim.State);

            // 4. Dive back under the arch (re-enter submerged) and swim back to the bank to climb out onto dry land.
            bool reEntered = false;
            for (int i = 0; i < 360; i++)
            {
                float vIntent = rig.Feet.Z < -1.2f ? -1f : 1f;
                rig.Step(engine, session, onFoot, water, baseline, SampleWater(rig.Feet), new(0f, -1f), verticalIntent: vIntent, Step);
                if (rig.LastSwim.AirwaysSubmerged) reEntered = true;
                if (rig.Feet.Z > 4.6f && rig.LastSwim.State == WaterState.Dry) break;
            }
            Assert.True(reEntered, "Expected to re-enter submerged airways returning under the arch.");
            Assert.Equal(WaterState.Dry, rig.LastSwim.State);
            Assert.False(rig.LastSwim.Swimming);
            Assert.False(rig.LastMove.SteppedAside);
            Assert.True(rig.Feet.Y > .35f, $"Expected to climb back out onto dry shore (y ~ 0.5), got {rig.Feet}");
        });

    [Fact]
    public void Two_boundaries_calm_surface_for_swimming_and_hysteresis_airway_prevent_flicker() => InBasin(
        [Box(new(-10f, -3f, -10f), new(10f, 0f, 10f))],
        [],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            OnFoot onFoot = new();
            SwimTuning tuning = new()
            {
                WadeDepth = 1.2f,
                AirwayBelowTop = .22f,
                AirwaySlack = .06f,
            };
            InWater water = new(tuning);

            // 1. Calm depth 0.9 m <= WadeDepth (1.2 m), even with a wave crest rising to 1.6 m: never takes body off feet.
            WaterRig wader = WaterRig.At(baseline, Vector3.Zero);
            WaterFact shallowWave = new() { Present = true, Surface = .9f, Bed = 0f, WaveSurface = 1.6f };
            wader.Step(engine, session, onFoot, water, baseline, shallowWave, Vector2.Zero, 0f, Step);
            Assert.False(wader.LastSwim.Swimming);
            Assert.True(wader.LastSwim.Wading);
            Assert.False(wader.LastSwim.AirwaysSubmerged);

            // 2. Crouching in 1.05 m shallow water: still wading (not swimming), yet mouth (1.1 - 0.22 = 0.88) < 1.05 - 0.06 -> Submerged!
            WaterRig croucher = WaterRig.At(baseline, Vector3.Zero, CharacterStance.Crouched);
            OnFoot crouchFoot = new();
            crouchFoot.Place(CharacterStance.Crouched);
            InWater crouchWater = new(tuning);
            WaterFact shallowDeepEnoughToSubmergeCrouched = WaterFact.Still(surface: 1.05f, bed: 0f);
            croucher.Step(engine, session, crouchFoot, crouchWater, baseline, shallowDeepEnoughToSubmergeCrouched, Vector2.Zero, 0f, Step);
            Assert.False(croucher.LastSwim.Swimming);
            Assert.True(croucher.LastSwim.AirwaysSubmerged);
            Assert.Equal(WaterState.Submerged, croucher.LastSwim.State);

            // Round-tripping the crouched submerged wader preserves Swimming == false with no spurious swim exit on reload.
            WaterSaveState savedCrouch = crouchWater.Read();
            Assert.False(savedCrouch.Swimming);
            Assert.True(savedCrouch.AirwaysSubmerged);
            Assert.Equal(WaterState.Submerged, savedCrouch.State);
            InWater restoredCrouch = new(tuning);
            restoredCrouch.Restore(savedCrouch);
            Assert.False(restoredCrouch.Swimming);
            Assert.True(restoredCrouch.AirwaysSubmerged);
            Assert.Equal(WaterState.Submerged, restoredCrouch.State);
            SwimPlan afterReload = restoredCrouch.Prepare(shallowDeepEnoughToSubmergeCrouched, croucher.Feet, Crouched, 0f, Step, croucher.Motion);
            Assert.False(afterReload.Swimming);
            Assert.False(afterReload.ExitedSwimming);

            // 3. Airway hysteresis: hovering within [surface - slack, surface + slack] never flickers submerged state.
            InWater bobber = new(tuning);
            WaterRig bobRig = WaterRig.At(baseline, Vector3.Zero);
            // Standing airway is at feet.Y + 1.8 - 0.22 = 1.58 m (plus contact skin ~ 1.60).
            // Start breathing with wave surface right at airway + 0.03 (inside slack 0.06): stays NOT submerged.
            float airway = bobRig.Feet.Y + StandingHeight - tuning.AirwayBelowTop;
            bobRig.Step(engine, session, onFoot, bobber, baseline,
                new WaterFact { Present = true, Surface = .9f, Bed = 0f, WaveSurface = airway + .03f }, Vector2.Zero, 0f, Step);
            Assert.False(bobRig.LastSwim.AirwaysSubmerged);

            // Wave rises past airway + 0.09 (airway < surface - 0.06): becomes submerged.
            bobRig.Step(engine, session, onFoot, bobber, baseline,
                new WaterFact { Present = true, Surface = .9f, Bed = 0f, WaveSurface = airway + .09f }, Vector2.Zero, 0f, Step);
            Assert.True(bobRig.LastSwim.AirwaysSubmerged);

            // Wave drops to airway - 0.03 (still inside slack: airway <= surface + 0.06): stays submerged, no flicker!
            bobRig.Step(engine, session, onFoot, bobber, baseline,
                new WaterFact { Present = true, Surface = .9f, Bed = 0f, WaveSurface = airway - .03f }, Vector2.Zero, 0f, Step);
            Assert.True(bobRig.LastSwim.AirwaysSubmerged);

            // Wave drops to airway - 0.10 (airway > surface + 0.06): clears!
            bobRig.Step(engine, session, onFoot, bobber, baseline,
                new WaterFact { Present = true, Surface = .9f, Bed = 0f, WaveSurface = airway - .10f }, Vector2.Zero, 0f, Step);
            Assert.False(bobRig.LastSwim.AirwaysSubmerged);

            // 4. Ice and under-bed caves stay Dry.
            bobRig.Step(engine, session, onFoot, bobber, baseline,
                WaterFact.Still(surface: 2f, bed: 0f) with { OnIce = true }, Vector2.Zero, 0f, Step);
            Assert.Equal(WaterState.Dry, bobRig.LastSwim.State);
            bobRig.Step(engine, session, onFoot, bobber, baseline,
                WaterFact.Still(surface: 2f, bed: 0f) with { UnderBed = true }, Vector2.Zero, 0f, Step);
            Assert.Equal(WaterState.Dry, bobRig.LastSwim.State);
        });

    [Fact]
    public void Current_ramp_single_application_stroke_cap_and_deliberate_bank_exit() => InBasin(
        [Box(new(-30f, -4f, -30f), new(30f, -3f, 30f))],
        [],
        (engine, session) =>
        {
            CharacterControllerConfig baseline = Config(engine);
            SwimTuning tuning = new()
            {
                Speed = 3.5f,
                StrokeInCurrent = 1.5f,
                CurrentGraceSeconds = 1f,
                CurrentGraceShare = .2f,
                CurrentRampSeconds = 2.5f,
                CurrentRecoverRate = 2f,
                StillWaterSpeed = .05f,
            };

            OnFoot stillFoot = new(), flowFoot = new();
            InWater stillWater = new(tuning), flowWater = new(tuning);
            WaterRig stillRig = WaterRig.At(baseline, new(0f, -1.4f, 0f));
            WaterRig flowRig = WaterRig.At(baseline, new(0f, -1.4f, 0f));

            WaterFact still = WaterFact.Still(surface: 0f, bed: -3f);
            WaterFact flowing = WaterFact.Flowing(surface: 0f, bed: -3f, current: new(3.0f, 0f, 0f));

            // 1. Grace period (first 0.5 s): current pulls only at GraceShare (0.2 -> 0.6 m/s).
            for (int i = 0; i < 30; i++)
            {
                stillRig.Step(engine, session, stillFoot, stillWater, baseline, still, Vector2.Zero, 0f, Step);
                flowRig.Step(engine, session, flowFoot, flowWater, baseline, flowing, Vector2.Zero, 0f, Step);
            }
            Assert.Equal(.2f, flowWater.CurrentShare, .001f);
            Assert.Equal(.6f, flowRig.LastSwim.CurrentApplied.X, .01f);
            Assert.Equal(0f, stillRig.Feet.X, .02f);
            Assert.InRange(flowRig.Feet.X, .2f, .4f);

            // 2. Save and restore mid-ramp: exposure survives without resetting grace.
            for (int i = 0; i < 90; i++)
                flowRig.Step(engine, session, flowFoot, flowWater, baseline, flowing, Vector2.Zero, 0f, Step);
            float exposureBeforeSave = flowWater.CurrentExposure;
            WaterSaveState saved = flowWater.Read();
            InWater restored = new(tuning);
            restored.Restore(saved);
            Assert.Equal(exposureBeforeSave, restored.CurrentExposure, .0001f);

            // 3. After full ramp (> 3.5 s), trying to swim upstream (-X) at StrokeInCurrent (1.5) against +3.0 current still drifts +X.
            for (int i = 0; i < 150; i++)
                flowRig.Step(engine, session, flowFoot, restored, baseline, flowing, new(-1f, 0f), 0f, Step);
            Assert.Equal(1f, restored.CurrentShare, .001f);
            float xBefore = flowRig.Feet.X;
            for (int i = 0; i < 60; i++)
                flowRig.Step(engine, session, flowFoot, restored, baseline, flowing, new(-1f, 0f), 0f, Step);
            Assert.True(flowRig.Feet.X > xBefore + .8f, $"Expected +3 m/s current to overpower 1.5 m/s stroke: {xBefore:F2} -> {flowRig.Feet.X:F2}");

            // 4. Transition out of moving water onto dry ground: carry moves once into ControlledVelocity and ExternalVelocity clears.
            Vector3 carryBeforeExit = flowRig.Motion.ExternalVelocity;
            Assert.True(carryBeforeExit.X > 2f);
            SwimPlan exitPlan = restored.Prepare(WaterFact.Dry, flowRig.Feet, Standing, 0f, Step, flowRig.Motion);
            Assert.True(exitPlan.ExitedSwimming);
            Assert.Equal(Vector3.Zero, exitPlan.Motion.ExternalVelocity);
            Assert.Equal(Vector3.Zero, exitPlan.Carries);
            Assert.Equal(flowRig.Motion.ControlledVelocity + carryBeforeExit, exitPlan.Motion.ControlledVelocity);

            // Exposure drains at RecoverRate (2x) outside moving water.
            float afterExit = restored.CurrentExposure;
            restored.Prepare(WaterFact.Dry, flowRig.Feet, Standing, 0f, 1f, exitPlan.Motion);
            Assert.Equal(MathF.Max(0f, afterExit - 2f), restored.CurrentExposure, .01f);
        });

    [Fact]
    public void Airway_save_before_depletion_one_long_advance_matches_short_steps_and_never_touches_exertion_breath()
    {
        // Use "air" for oxygen and a separate "breath" track for exertion (like Chaos) to prove Worlds never conflates them.
        GaugeMark choking = new("choking", 0, .01);
        GaugeKind air = new("air", TrackId.Parse("air")) { Marks = [choking] };
        GaugeKind exertionBreath = new("breath", TrackId.Parse("breath"));
        List<double> pulseTimes = [];
        EffectKind drowning = new("drowning")
        {
            Every = 1,
            Takes = static (_, _) => 10,
            AtOnce = true,
            Acts = acting => pulseTimes.Add(acting.At),
        };

        AirRig origin = new(air, choking, AirConsequence.Gradual(drowning), extraGauge: exertionBreath);
        origin.Admit("player", airMax: 15, healthMax: 45);
        // Spend half of exertion "breath" and prove drowning leaves it alone.
        origin.Bodies.Change(origin.Player, exertionBreath, -50);
        Assert.Equal(50d, origin.Track(exertionBreath), 1e-6);

        // Submerge for 13 s -> 2 s of air remaining.
        origin.Airway.SetSubmerged(origin.Player, true, origin.Bodies, origin.Roster, origin.Harm);
        origin.Advance(13d, Step);
        Assert.Equal(2d, origin.Track(air), .02);
        Assert.Equal(45d, origin.Health, 1e-6);
        Assert.Equal(50d, origin.Track(exertionBreath), 1e-6);

        // Pausing / pending colliders does NOT refill air or clear submerged state.
        Assert.True(origin.Airway.IsSubmerged(origin.Player));
        AirRead read = origin.Airway.Read(origin.Player, origin.Actor)!.Value;
        Assert.True(read.Showing);
        Assert.True(read.Submerged);
        Assert.False(read.Depleted);

        // Save right before depletion (at 2 s remaining) and restore into two identical worlds.
        (LedgerState<AirChart, string> savedLedger, ClockState savedClock, AirwayState airwaySaved) = origin.Save();

        pulseTimes.Clear();
        AirRig longRun = new(air, choking, AirConsequence.Gradual(drowning), extraGauge: exertionBreath, savedLedger: savedLedger, savedClock: savedClock);
        longRun.Restore("player", airMax: 15, healthMax: 45, savedLedger, savedClock, airwaySaved);
        longRun.Advance(6d, step: 6d); // one single 6 s advance
        double[] longPulses = [.. pulseTimes];

        pulseTimes.Clear();
        AirRig shortRun = new(air, choking, AirConsequence.Gradual(drowning), extraGauge: exertionBreath, savedLedger: savedLedger, savedClock: savedClock);
        shortRun.Restore("player", airMax: 15, healthMax: 45, savedLedger, savedClock, airwaySaved);
        shortRun.Advance(6d, step: Step); // 360 steps of 1/60 s
        double[] shortPulses = [.. pulseTimes];

        Assert.Equal(0d, longRun.Track(air), 1e-6);
        Assert.Equal(longRun.Track(air), shortRun.Track(air), 1e-6);
        Assert.Equal(longRun.Health, shortRun.Health, 1e-6);
        Assert.Equal(0d, longRun.Health, 1e-6);
        Assert.Equal(Fate.Dead, longRun.Fate);
        Assert.Equal(longRun.Fate, shortRun.Fate);
        Assert.Equal(longRun.FateAt, shortRun.FateAt);
        Assert.Equal(19d, longRun.FateAt!.Value, 1e-6);
        Assert.Equal(longPulses.Length, shortPulses.Length);
        for (int i = 0; i < longPulses.Length; i++)
            Assert.Equal(longPulses[i], shortPulses[i], 1e-6);
        Assert.Equal(50d, longRun.Track(exertionBreath), 1e-6);

        // Save AGAIN while actively drowning (at t = 15.5, 1 pulse already applied) and reload: must NOT fire a duplicate pulse at 15.5!
        pulseTimes.Clear();
        AirRig mid = new(air, choking, AirConsequence.Gradual(drowning), savedLedger: savedLedger, savedClock: savedClock);
        mid.Restore("player", airMax: 15, healthMax: 45, savedLedger, savedClock, airwaySaved);
        mid.Advance(2.5d, step: Step); // t = 15.5: 1 pulse at t = 15 -> health = 35
        Assert.Equal(35d, mid.Health, 1e-6);
        Assert.Single(mid.HurtTimes);
        (LedgerState<AirChart, string> midLedger, ClockState midClock, AirwayState midAir) = mid.Save();
        Assert.Equal([new DrowningOf(mid.Player, drowning.Same)], midAir.ActiveDrowning!);
        midAir = JsonSerializer.Deserialize<AirwayState>(JsonSerializer.Serialize(midAir))!;

        AirRig reloadedMid = new(air, choking, AirConsequence.Gradual(drowning), savedLedger: midLedger, savedClock: midClock);
        reloadedMid.Restore("player", airMax: 15, healthMax: 45, midLedger, midClock, midAir);
        reloadedMid.Advance(.2d, step: Step); // t = 15.7: still NO second pulse!
        Assert.Equal(35d, reloadedMid.Health, 1e-6);
        Assert.Empty(reloadedMid.HurtTimes);
        reloadedMid.Advance(.5d, step: Step); // t = 16.2: next pulse fires cleanly at t = 16.0!
        Assert.Equal(25d, reloadedMid.Health, 1e-6);
        Assert.Single(reloadedMid.HurtTimes);
        Assert.Equal(16d, reloadedMid.HurtTimes[0], 1e-6);
    }

    /// <summary>
    /// A build for the browser is trimmed, and there JSON can't read a key-value pair: a scene whose save has one doesn't even start.
    /// No other build shows it, so what every state in Worlds is made of is looked through here.
    /// </summary>
    [Fact]
    public void No_state_that_is_saved_has_a_key_value_pair_in_it()
    {
        static bool HasPair(Type type) => type.IsArray ? HasPair(type.GetElementType()!)
            : type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>) || type.GetGenericArguments().Any(HasPair));

        Type[] states = [.. typeof(AirwayState).Assembly.GetExportedTypes().Where(static type => type.Name.Split('`')[0].EndsWith("State", StringComparison.Ordinal) && !type.IsEnum)];
        Assert.True(HasPair(typeof(IReadOnlyList<KeyValuePair<ActorId, string>>)));
        Assert.Contains(typeof(AirwayState), states);
        Assert.Empty(states.SelectMany(static type => type.GetProperties()).Where(static property => HasPair(property.PropertyType)).Select(static property => $"{property.DeclaringType!.Name}.{property.Name}"));
    }

    [Fact]
    public void Airway_surfacing_ends_gradual_drowning_immediately_and_reentry_during_recovery_resumes()
    {
        GaugeMark choking = new("choking", 0, .01);
        GaugeKind air = new("air", TrackId.Parse("air")) { Marks = [choking] };
        List<double> pulseTimes = [];
        EffectKind drowning = new("drowning")
        {
            Every = 1,
            Takes = static (_, _) => 10,
            AtOnce = true,
            Acts = acting => pulseTimes.Add(acting.At),
        };

        // 1. Swimmer with 20 HP: pulse 1 at 15 s leaves 10 HP; pulse 2 at 16 s would be lethal.
        // Surfacing at 15.98 s (inside the 37.5 ms recovery window before Depleted clears) must end drowning at once.
        AirRig rig = new(air, choking, AirConsequence.Gradual(drowning));
        rig.Admit("player", airMax: 15, healthMax: 20);
        rig.Airway.SetSubmerged(rig.Player, true, rig.Bodies, rig.Roster, rig.Harm);
        rig.Advance(15.98d, step: .01d);
        Assert.Equal(10d, rig.Health, 1e-6);
        Assert.Equal(Fate.Alive, rig.Fate);
        Assert.Single(pulseTimes);

        rig.Airway.SetSubmerged(rig.Player, false, rig.Bodies, rig.Roster, rig.Harm);
        // Advance 20 ms across the 16.00 s mark (air recovers to 0.08 < 0.15 so Depleted is still active!).
        rig.Advance(.02d, step: .01d);
        Assert.Equal(10d, rig.Health, 1e-6);
        Assert.Equal(Fate.Alive, rig.Fate);
        Assert.Single(pulseTimes);
        Assert.True(rig.Actor.Get<Condition>().Is(choking));

        // Re-entering water while Depleted is still set must resume gradual drowning immediately.
        rig.Airway.SetSubmerged(rig.Player, true, rig.Bodies, rig.Roster, rig.Harm);
        rig.Advance(.01d, step: .01d);
        Assert.Equal(0d, rig.Health, 1e-6);
        Assert.Equal(Fate.Dead, rig.Fate);
        Assert.Equal(2, rig.HurtTimes.Count);

        // 2. Staying surfaced past recovery (air > 0.15) clears Depleted; re-entering drains remaining air first.
        pulseTimes.Clear();
        AirRig recoverRig = new(air, choking, AirConsequence.Gradual(drowning));
        recoverRig.Admit("player", airMax: 15, healthMax: 30);
        recoverRig.Airway.SetSubmerged(recoverRig.Player, true, recoverRig.Bodies, recoverRig.Roster, recoverRig.Harm);
        recoverRig.Advance(15.98d, step: .01d);
        Assert.Equal(20d, recoverRig.Health, 1e-6);
        Assert.Single(pulseTimes);

        recoverRig.Airway.SetSubmerged(recoverRig.Player, false, recoverRig.Bodies, recoverRig.Roster, recoverRig.Harm);
        recoverRig.Advance(.10d, step: .01d); // recovers 0.40 air > 0.15 -> Depleted cleared!
        Assert.Equal(20d, recoverRig.Health, 1e-6);
        Assert.False(recoverRig.Actor.Get<Condition>().Is(choking));
        Assert.Single(pulseTimes);

        recoverRig.Airway.SetSubmerged(recoverRig.Player, true, recoverRig.Bodies, recoverRig.Roster, recoverRig.Harm);
        recoverRig.Advance(.20d, step: .01d); // air still ~0.20 > 0 -> no drowning pulse yet!
        Assert.Equal(20d, recoverRig.Health, 1e-6);
        Assert.Single(pulseTimes);
        recoverRig.Advance(.30d, step: .01d); // air hits 0 -> 2nd drowning pulse fires!
        Assert.Equal(10d, recoverRig.Health, 1e-6);
        Assert.Equal(2, pulseTimes.Count);
    }

    [Fact]
    public void Protected_person_out_of_air_goes_down_and_does_not_die_and_policies_switch_without_changing_mover()
    {
        GaugeMark choking = new("choking", 0, .01);
        GaugeKind air = new("air", TrackId.Parse("air")) { Marks = [choking] };
        EffectKind drowning = new("drowning") { Every = 1, Takes = static (_, _) => 35, AtOnce = true };

        // 1. Immediate consequence: mortal dies, protected actor goes Down and lives (both via Harm).
        AirRig immediate = new(air, choking, AirConsequence.Immediate("drowning"));
        ActorId mortal = immediate.Admit("mortal", airMax: 5, healthMax: 100, protect: false);
        ActorId protectedOne = immediate.Admit("hero", airMax: 5, healthMax: 100, protect: true);
        immediate.Airway.SetSubmerged(mortal, true, immediate.Bodies, immediate.Roster, immediate.Harm);
        immediate.Airway.SetSubmerged(protectedOne, true, immediate.Bodies, immediate.Roster, immediate.Harm);
        immediate.Advance(5.5d, step: .5d);

        Assert.Equal(Fate.Dead, immediate.Ledger.FateOf(mortal));
        Assert.Equal(Fate.Down, immediate.Ledger.FateOf(protectedOne));
        Assert.NotEqual(Fate.Dead, immediate.Ledger.FateOf(protectedOne));

        // 2. Gradual consequence: protected actor also goes Down and does not die.
        AirRig gradual = new(air, choking, AirConsequence.Gradual(drowning));
        ActorId guarded = gradual.Admit("guarded", airMax: 2, healthMax: 60, protect: true);
        gradual.Airway.SetSubmerged(guarded, true, gradual.Bodies, gradual.Roster, gradual.Harm);
        gradual.Advance(5d, step: .5d);
        Assert.Equal(Fate.Down, gradual.Ledger.FateOf(guarded));

        // 3. Unlimited air (water breathing / ghost / gentle None policy) + water breathing ending underwater starts from full air.
        bool waterBreathing = true;
        AirConsequence activePolicy = AirConsequence.None;
        AirRig dynamic = new(air, choking, AirConsequence.None,
            needsAir: (_, _) => !waterBreathing,
            consequenceOf: (_, _) => activePolicy);
        ActorId diver = dynamic.Admit("diver", airMax: 5, healthMax: 100, protect: false);
        dynamic.Airway.SetSubmerged(diver, true, dynamic.Bodies, dynamic.Roster, dynamic.Harm);
        dynamic.Advance(10d, step: .5d);
        Assert.Equal(5d, dynamic.Track(air, diver), 1e-6);
        Assert.Equal(100d, dynamic.HealthOf(diver), 1e-6);

        // Water breathing ends underwater -> starts with full 5 s of air!
        waterBreathing = false;
        dynamic.Advance(2d, step: .5d);
        Assert.Equal(3d, dynamic.Track(air, diver), 1e-6);

        // Switch policy dynamically to Immediate without touching any mover: runs out 3 s later -> dies!
        activePolicy = AirConsequence.Immediate("drowning");
        dynamic.Advance(3.5d, step: .5d);
        Assert.Equal(Fate.Dead, dynamic.Ledger.FateOf(diver));
    }

    [Fact]
    public void Unseen_time_advance_is_refused_under_water_by_default_and_honors_game_rule()
    {
        GaugeMark choking = new("choking", 0, .01);
        GaugeKind air = new("air", TrackId.Parse("air")) { Marks = [choking] };
        EffectKind drowning = new("drowning") { Every = 1, Takes = static (_, _) => 10, AtOnce = true };

        AirRig defaultRig = new(air, choking, AirConsequence.None);
        ActorId player = defaultRig.Admit("player", airMax: 15, healthMax: 100);
        Assert.Null(defaultRig.Airway.RefusesUnseen(player));
        defaultRig.Airway.SetSubmerged(player, true, defaultRig.Bodies, defaultRig.Roster, defaultRig.Harm);
        Assert.Equal(AirRules.DefaultUnseenRefusal, defaultRig.Airway.RefusesUnseen(player));
        defaultRig.Airway.SetSubmerged(player, false, defaultRig.Bodies, defaultRig.Roster, defaultRig.Harm);
        Assert.Null(defaultRig.Airway.RefusesUnseen(player));

        // Game rule allowing unseen advance under water.
        Airway allowed = new(new AirRules
        {
            Air = air,
            Depleted = choking,
            MayAdvanceUnseen = static (_, _) => null,
        });
        allowed.SetSubmerged(player, true, defaultRig.Bodies, defaultRig.Roster, defaultRig.Harm);
        Assert.Null(allowed.RefusesUnseen(player));

        // Required services cannot be omitted.
        Assert.Throws<ArgumentNullException>(() => defaultRig.Airway.SetSubmerged(player, false, null!, defaultRig.Roster, defaultRig.Harm));
        Assert.Throws<ArgumentNullException>(() => defaultRig.Airway.SetSubmerged(player, false, defaultRig.Bodies, null!, defaultRig.Harm));
        Assert.Throws<ArgumentNullException>(() => defaultRig.Airway.SetSubmerged(player, false, defaultRig.Bodies, defaultRig.Roster, null!));

        // Instant refill (Dagger style) refills immediately on surfacing.
        AirRig instant = new(air, choking, AirConsequence.Gradual(drowning), instantRefill: true);
        instant.Admit("player", airMax: 8, healthMax: 100);
        instant.Airway.SetSubmerged(instant.Player, true, instant.Bodies, instant.Roster, instant.Harm);
        instant.Advance(5d, step: .5d);
        Assert.Equal(3d, instant.Track(air), 1e-6);
        instant.Airway.SetSubmerged(instant.Player, false, instant.Bodies, instant.Roster, instant.Harm);
        Assert.Equal(8d, instant.Track(air), 1e-6);
        Assert.False(instant.Airway.Read(instant.Player, instant.Actor)!.Value.Showing);
    }

    private static CharacterControllerConfig Config(IEngineContext engine)
    {
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        return standard with
        {
            Shape = standard.Shape with { StandingHeight = StandingHeight, CrouchedHeight = CrouchedHeight, Radius = Radius },
            Ground = standard.Ground with { ForwardSpeed = 4.5f, BackwardSpeed = 4.5f, StrafeSpeed = 4.5f },
            Air = standard.Air with { MaximumSpeed = 4.5f, WishSpeedCap = 4.5f },
            Vertical = standard.Vertical with { Gravity = 20f, JumpSpeed = 6.5f },
        };
    }

    private static (Vector3 Min, Vector3 Max) Box(Vector3 min, Vector3 max) => (min, max);

    private static void InBasin(
        (Vector3 Min, Vector3 Max)[] boxes,
        (Vector3 A, Vector3 B, Vector3 C, Vector3 D)[] quads,
        Action<IEngineContext, SpatialSession> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
            List<Vector3> vertices = [];
            List<Triangle> triangles = [];
            foreach ((Vector3 min, Vector3 max) in boxes) AddBox(vertices, triangles, min, max);
            foreach ((Vector3 a, Vector3 b, Vector3 c, Vector3 d) in quads)
            {
                uint i = (uint)vertices.Count;
                vertices.AddRange([a, b, c, d]);
                triangles.AddRange([new(i, i + 1, i + 2), new(i, i + 2, i + 3), new(i, i + 2, i + 1), new(i, i + 3, i + 2)]);
            }
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
                new[] { new StaticMeshAsset(1, 0, (uint)vertices.Count, 0, (uint)triangles.Count) },
                vertices.ToArray(), triangles.ToArray(),
                new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));
            test(engine, session);
        });
    }

    private static void AddBox(List<Vector3> vertices, List<Triangle> triangles, Vector3 min, Vector3 max)
    {
        uint b = (uint)vertices.Count;
        vertices.AddRange([
            new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
            new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z),
        ]);
        triangles.AddRange([
            new(b + 0, b + 2, b + 1), new(b + 0, b + 3, b + 2),
            new(b + 4, b + 5, b + 6), new(b + 4, b + 6, b + 7),
            new(b + 0, b + 1, b + 5), new(b + 0, b + 5, b + 4),
            new(b + 3, b + 7, b + 6), new(b + 3, b + 6, b + 2),
            new(b + 0, b + 4, b + 7), new(b + 0, b + 7, b + 3),
            new(b + 1, b + 2, b + 6), new(b + 1, b + 6, b + 5),
        ]);
    }

    private struct WaterRig
    {
        public Vector3 Position;
        public CharacterMotion Motion;
        public ulong Sequence;
        public MoveStep LastMove;
        public SwimStep LastSwim;

        public Vector3 Feet => Position - Vector3.UnitY * ((Motion.Stance == CharacterStance.Crouched ? CrouchedHeight : StandingHeight) / 2f);
        public BodySize Body => Motion.Stance == CharacterStance.Crouched ? Crouched : Standing;

        public static WaterRig At(CharacterControllerConfig config, Vector3 feet, CharacterStance stance = CharacterStance.Standing)
        {
            float h = stance == CharacterStance.Crouched ? config.Shape.CrouchedHeight : config.Shape.StandingHeight;
            Vector3 pos = feet + Vector3.UnitY * (h / 2f + config.Shape.ContactSkin);
            return new WaterRig
            {
                Position = pos,
                Motion = new CharacterMotion(Vector3.Zero, Vector3.Zero, true, stance, 0f, 0f, 0f, false, 0,
                    Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, pos.Y, pos.Y, 0, 0),
            };
        }

        public void Step(IEngineContext engine, SpatialSession session, OnFoot onFoot, InWater inWater,
            CharacterControllerConfig baseline, in WaterFact water, Vector2 way, float verticalIntent, float seconds)
        {
            SwimPlan swim = inWater.Prepare(water, Feet, Body, verticalIntent, seconds, Motion);
            CharacterMotion before = swim.Motion;
            MovePlan plan = onFoot.Prepare(baseline, before, way, SurfaceGrip.Normal, seconds, aside: swim.Swimming);
            Vector3 externalVelocity = swim.Swimming ? swim.Carries : plan.ExternalVelocity;
            CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                session, Position, before, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, plan.Config,
                new CharacterControllerCommand(swim.Movement, plan.Wish, 0f, false, false, plan.CrouchRequested,
                    externalVelocity, plan.ExternalImpulse, seconds, ++Sequence)));
            LastMove = onFoot.Settle(plan, before, receipt, seconds);
            Position = receipt.Transform.Translation;
            Motion = LastMove.Motion;
            LastSwim = inWater.Settle(swim, receipt, LastMove.Body);
        }
    }

    private sealed record AirChart(double Health, double AirMax, double HealthMax, ConditionState? On = null);

    private sealed class AirRig : IActorMaker<AirChart, string>, IRosterRules, IHarmRules, IBodyRules, ITimeRules
    {
        private static readonly TrackId HealthTrack = TrackId.Parse("health");
        private readonly GaugeKind air;
        private readonly GaugeKind? extraGauge;
        private readonly EffectKind? drowningEffect;
        private readonly Dictionary<string, (double AirMax, double HealthMax)> specs = [];

        public AirRig(
            GaugeKind air,
            GaugeMark depleted,
            AirConsequence consequence,
            GaugeKind? extraGauge = null,
            Func<ActorId, Actor, bool>? needsAir = null,
            Func<ActorId, Actor, AirConsequence>? consequenceOf = null,
            bool instantRefill = false,
            LedgerState<AirChart, string>? savedLedger = null,
            ClockState? savedClock = null)
        {
            this.air = air;
            this.extraGauge = extraGauge;
            drowningEffect = consequence.DrowningEffect;
            Store.Register(EngineComponentTypes.Transform);
            Airway = new Airway(new AirRules
            {
                Air = air,
                Depleted = depleted,
                DrainRate = 1d,
                RecoverRate = 4d,
                InstantRefill = instantRefill,
                NeedsAir = needsAir,
                Consequence = consequence,
                ConsequenceOf = consequenceOf,
            });
            Ledger = new Ledger<AirChart, string>(this);
            if (savedLedger is not null) Ledger.Restore(savedLedger);
            double start = savedClock?.Now ?? 0d;
            Roster = new Roster(Store, Ledger, this, start);
            Harm = new Harm(Ledger, Roster, this);
            Bodies = new Bodies(Ledger, Roster, Harm, this);
            Clock = new Clock(this,
            [
                new Steady("bodies", stretch =>
                {
                    foreach (ActorId who in Roster.Awake)
                        if (Roster.TryGet(who, out Actor? actor)) Bodies.Live(who, actor, stretch.To);
                    Roster.Lived(stretch.To);
                }),
                new Due("bodies", () => Bodies.Next, Bodies.Happen),
            ], savedClock ?? new ClockState(start));
        }

        public EntityStore Store { get; } = new();
        public Ledger<AirChart, string> Ledger { get; }
        public Clock Clock { get; }
        public Roster Roster { get; }
        public Harm Harm { get; }
        public Bodies Bodies { get; }
        public Airway Airway { get; }
        public ActorId Player { get; private set; }
        public Actor Actor => Roster.TryGet(Player, out Actor? a) ? a : throw new InvalidOperationException();
        public double Health => HealthOf(Player);
        public Fate Fate => Ledger.FateOf(Player);
        public double? FateAt { get; private set; }
        public List<double> HurtTimes { get; } = [];

        public ActorId Admit(string name, double airMax, double healthMax, bool protect = false)
        {
            specs[name] = (airMax, healthMax);
            ActorOrigin origin = ActorOrigin.Seeded("basin", name);
            Roster.Belong("basin", [new Placing(origin, new Spot("basin", Vector3.Zero))]);
            Roster.Step(Clock.Now);
            ActorId id = Ledger.Know(origin);
            if (protect) Ledger.Protect(id, true);
            if (Player.Value == 0) Player = id;
            return id;
        }

        public (LedgerState<AirChart, string> Ledger, ClockState Clock, AirwayState Airway) Save() =>
            (Ledger.Read(), Clock.Read(), Airway.Capture());

        public void Restore(string name, double airMax, double healthMax, LedgerState<AirChart, string> savedLedger, ClockState savedClock, AirwayState airwayState)
        {
            specs[name] = (airMax, healthMax);
            ActorOrigin origin = ActorOrigin.Seeded("basin", name);
            Roster.Belong("basin", [new Placing(origin, new Spot("basin", Vector3.Zero))]);
            Roster.Step(Clock.Now);
            Player = Ledger.Know(origin);
            Airway.Restore(airwayState);
        }

        public void Advance(double total, double step)
        {
            double until = Clock.Now + total;
            while (Clock.Now < until - 1e-9)
            {
                Clock.Step(Math.Min(step, until - Clock.Now));
                Roster.Step(Clock.Now);
            }
        }

        public double Track(GaugeKind kind, ActorId? who = null)
        {
            ActorId id = who ?? Player;
            using Visit visit = Roster.Visit(id);
            return visit.Actor.Get<StatsComponent>().GetTrack(kind.Track).Current;
        }

        public double HealthOf(ActorId who)
        {
            using Visit visit = Roster.Visit(who);
            return visit.Actor.Get<StatsComponent>().GetTrack(HealthTrack).Current;
        }

        public void Make(ActorId who, Actor actor, ActorOrigin origin, AirChart? kept, string? notes)
        {
            (double airMax, double healthMax) = kept is not null ? (kept.AirMax, kept.HealthMax) : specs[origin.Name];
            actor.Add(new Body(Standing));
            StatsComponent stats = new();
            stats.AddTrack(HealthTrack, new Track(healthMax));
            stats.AddTrack(air.Track, new Track(airMax));
            if (extraGauge is not null) stats.AddTrack(extraGauge.Track, new Track(100));
            actor.Add(stats);
            GaugeKind[] gauges = extraGauge is not null ? [air, extraGauge] : [air];
            Condition.Give(actor, kept?.On, name => drowningEffect is not null && name == drowningEffect.Name ? drowningEffect : throw new KeyNotFoundException(name), gauges);
            if (kept is not null) stats.GetTrack(HealthTrack).SetCurrent(kept.Health);
        }

        public AirChart? Read(ActorId who, Actor actor, ActorOrigin origin)
        {
            StatsComponent stats = actor.Get<StatsComponent>();
            Track health = stats.GetTrack(HealthTrack);
            Track airTrack = stats.GetTrack(air.Track);
            return new AirChart(health.Current, airTrack.MaximumValue, health.MaximumValue, Condition.Read(actor));
        }

        public Ground GroundAt(in Spot spot) => Ground.Ready;
        public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
        public void CatchUp(ActorId who, Actor actor, in Lapse lapse) => Bodies.CatchUp(who, actor, lapse);
        public double Pace => 1d;
        TrackId IHarmRules.Health => HealthTrack;
        public bool Protects(ActorId who, ActorOrigin origin) => false;
        public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;
        public void Hurt(ActorId who, Actor actor, in Blow blow, double lost) => HurtTimes.Add(Clock.Now);
        public void FateChanged(in FateChange change, Actor actor)
        {
            if (change.Who == Player) FateAt = Clock.Now;
            Bodies.FateChanged(change, actor);
        }
        public double Mends(ActorId who, Actor actor) => 0d;
        public double Rate(ActorId who, Actor actor, GaugeKind gauge, double at) => Airway.Rate(who, actor, gauge);
        public void Reached(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark) => Airway.Reached(who, actor, gauge, mark, Bodies, Harm);
        public void Recovered(ActorId who, Actor actor, GaugeKind gauge, GaugeMark mark) => Airway.Recovered(who, actor, gauge, mark, Bodies);
    }
}

[Collection(ByThemselves.Name)]
public sealed class InWaterAllocationTests
{
    private const float Step = 1f / 60f;

    [Fact]
    public void Dry_and_swimming_steps_allocate_nothing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using SpatialSession session = engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
            Vector3[] vertices = [new(-40f, -3f, 40f), new(40f, -3f, 40f), new(40f, -3f, -40f), new(-40f, -3f, -40f)];
            Triangle[] triangles = [new(0, 1, 2), new(0, 2, 3)];
            engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
                new[] { new StaticMeshAsset(1, 0, 4, 0, 2) }, vertices, triangles,
                new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

            CharacterControllerConfig baseline = engine.Spatial.DefaultCharacterControllerConfig();
            InWater inWater = new();
            BodySize body = new(baseline.Shape.Radius, baseline.Shape.StandingHeight);
            Vector3 pos = new(0f, -1f, 0f);
            CharacterMotion motion = new(Vector3.Zero, Vector3.Zero, false, CharacterStance.Standing, 0f, 0f, 0f, false, 0,
                Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, pos.Y, pos.Y, 0, 0);
            ulong seq = 0;

            void OneStep(in WaterFact water)
            {
                Vector3 feet = pos - Vector3.UnitY * (body.Height / 2f);
                SwimPlan swim = inWater.Prepare(water, feet, body, 0f, Step, motion);
                CharacterStepReceipt receipt = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(
                    session, pos, swim.Motion, default, default, ReadOnlyMemory<CharacterMeshInstance>.Empty, baseline,
                    new CharacterControllerCommand(swim.Movement, new(0f, 1f), 0f, false, false, false,
                        swim.Carries, Vector3.Zero, Step, ++seq)));
                _ = inWater.Settle(swim, receipt, body);
                pos = receipt.Transform.Translation;
                motion = receipt.Motion;
            }

            WaterFact flowing = WaterFact.Flowing(surface: 0f, bed: -3f, current: new(2f, 0f, 0f));
            for (int i = 0; i < 30; i++) OneStep(WaterFact.Dry);
            int dryZero = 0;
            for (int i = 0; i < 100; i++)
            {
                long b = GC.GetAllocatedBytesForCurrentThread();
                OneStep(WaterFact.Dry);
                if (GC.GetAllocatedBytesForCurrentThread() - b == 0) dryZero++;
            }
            Assert.True(dryZero > 50, $"Dry path only had {dryZero}/100 zero-alloc steps.");

            for (int i = 0; i < 30; i++) OneStep(flowing);
            int swimZero = 0;
            for (int i = 0; i < 100; i++)
            {
                long b = GC.GetAllocatedBytesForCurrentThread();
                OneStep(flowing);
                if (GC.GetAllocatedBytesForCurrentThread() - b == 0) swimZero++;
            }
            Assert.True(swimZero > 50, $"Swim path only had {swimZero}/100 zero-alloc steps.");
        });
    }
}
