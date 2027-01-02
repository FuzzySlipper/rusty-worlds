using RustyWorlds.Moving;

namespace RustyWorlds.Tests.Moving;

public sealed class SprintStaminaTests
{
    [Fact]
    public void Drain_and_recovery_delay_behave_accurately()
    {
        SprintStamina stamina = new(new SprintStaminaTuning
        {
            Maximum = 100f,
            DrainPerSecond = 25f,
            RecoveryPerSecond = 20f,
            RecoveryDelaySeconds = 0.5f,
            ResumeShare = 0.25f,
        });

        Assert.True(stamina.Full);
        Assert.True(stamina.CanSprint);
        Assert.False(stamina.Exhausted);
        Assert.False(stamina.IsDraining);
        Assert.Equal(1f, stamina.Share, 4);

        // Drain for 2 seconds -> 50 remaining, recovery delay armed.
        stamina.Tick(sprinting: true, seconds: 2f);
        Assert.Equal(50f, stamina.Current, 3);
        Assert.Equal(0.5f, stamina.Share, 3);
        Assert.True(stamina.IsDraining);
        Assert.Equal(0.5f, stamina.RecoveryDelayRemaining, 4);

        // Stop sprinting: first 0.3s stays within recovery delay (no regen yet).
        stamina.Tick(sprinting: false, seconds: 0.3f);
        Assert.False(stamina.IsDraining);
        Assert.Equal(50f, stamina.Current, 3);
        Assert.Equal(0.2f, stamina.RecoveryDelayRemaining, 4);

        // Next 0.7s consumes remaining 0.2s delay and recovers for 0.5s -> +10 stamina (60).
        stamina.Tick(sprinting: false, seconds: 0.7f);
        Assert.Equal(0f, stamina.RecoveryDelayRemaining, 4);
        Assert.Equal(60f, stamina.Current, 3);

        // Scale drain and recovery multipliers.
        stamina.Tick(sprinting: true, seconds: 1f, drainScale: 0.5f);
        Assert.Equal(47.5f, stamina.Current, 3);

        stamina.Tick(sprinting: false, seconds: 1.5f, recoveryScale: 2f);
        // 0.5s delay + 1.0s recovery at 20 * 2 = +40 -> 87.5.
        Assert.Equal(87.5f, stamina.Current, 3);

        // Recovery clamps at Maximum.
        stamina.Tick(sprinting: false, seconds: 5f);
        Assert.Equal(100f, stamina.Current, 3);
        Assert.True(stamina.Full);
    }

    [Fact]
    public void Exhaustion_hysteresis_prevents_one_frame_sprint_stutter()
    {
        SprintStamina stamina = new(new SprintStaminaTuning
        {
            Maximum = 100f,
            DrainPerSecond = 50f,
            RecoveryPerSecond = 20f,
            RecoveryDelaySeconds = 0.5f,
            ResumeShare = 0.2f,
        });

        // Drain completely to zero.
        stamina.Tick(sprinting: true, seconds: 2.5f);
        Assert.Equal(0f, stamina.Current, 4);
        Assert.True(stamina.Exhausted);
        Assert.False(stamina.CanSprint);

        // Even while player keeps holding sprint, stamina must not stutter-drain; delay ticks down and recovers.
        stamina.Tick(sprinting: true, seconds: 0.5f);
        Assert.Equal(0f, stamina.Current, 4);
        Assert.False(stamina.IsDraining);
        Assert.True(stamina.Exhausted);
        Assert.False(stamina.CanSprint);

        // Recover to 18 (below 0.20 * 100 = 20): still exhausted even if holding sprint!
        stamina.Tick(sprinting: true, seconds: 0.9f);
        Assert.Equal(18f, stamina.Current, 3);
        Assert.True(stamina.Exhausted);
        Assert.False(stamina.CanSprint);
        Assert.False(stamina.IsDraining);

        // Recover 0.1s more -> reaches 20 (Share == 0.20): exhaustion clears and sprinting can resume.
        stamina.Tick(sprinting: true, seconds: 0.1f);
        Assert.Equal(20f, stamina.Current, 3);
        Assert.False(stamina.Exhausted);
        Assert.True(stamina.CanSprint);

        // Next tick holding sprint actually drains again.
        stamina.Tick(sprinting: true, seconds: 0.1f);
        Assert.Equal(15f, stamina.Current, 3);
        Assert.True(stamina.IsDraining);
    }

    [Fact]
    public void Spend_and_Restore_update_delay_and_exhaustion()
    {
        SprintStamina stamina = new(new SprintStaminaTuning
        {
            Maximum = 100f,
            RecoveryDelaySeconds = 0.65f,
            ResumeShare = 0.2f,
        });

        Assert.True(stamina.Spend(40f));
        Assert.Equal(60f, stamina.Current, 3);
        Assert.Equal(0.65f, stamina.RecoveryDelayRemaining, 4);
        Assert.False(stamina.Exhausted);

        // Refuses overdraw by default without mutating stamina.
        Assert.False(stamina.Spend(70f));
        Assert.Equal(60f, stamina.Current, 3);

        // Exact spend hits 0 and sets Exhausted.
        Assert.True(stamina.Spend(60f));
        Assert.Equal(0f, stamina.Current, 4);
        Assert.True(stamina.Exhausted);
        Assert.False(stamina.CanSprint);

        // Restore below ResumeShare keeps Exhausted true.
        stamina.Restore(15f);
        Assert.Equal(15f, stamina.Current, 3);
        Assert.True(stamina.Exhausted);

        // Restore past ResumeShare clears Exhausted.
        stamina.Restore(10f);
        Assert.Equal(25f, stamina.Current, 3);
        Assert.False(stamina.Exhausted);
        Assert.True(stamina.CanSprint);

        // Partial burst spend drains remainder and triggers exhaustion.
        Assert.True(stamina.Spend(50f, allowPartial: true));
        Assert.Equal(0f, stamina.Current, 4);
        Assert.True(stamina.Exhausted);
        Assert.False(stamina.Spend(10f, allowPartial: true));
    }

    [Fact]
    public void Blocked_stops_sprinting_spending_and_passive_recovery()
    {
        SprintStamina stamina = new();
        Assert.True(stamina.Spend(50f));
        stamina.Blocked = true;

        Assert.False(stamina.CanSprint);
        Assert.False(stamina.Spend(10f));

        // Even after recovery delay passes, Blocked prevents passive regeneration.
        stamina.Tick(sprinting: true, seconds: 2f);
        Assert.Equal(50f, stamina.Current, 3);
        Assert.Equal(0f, stamina.RecoveryDelayRemaining, 4);
        Assert.False(stamina.IsDraining);

        // Unblocking allows recovery immediately since delay already elapsed.
        stamina.Blocked = false;
        Assert.True(stamina.CanSprint);
        stamina.Tick(sprinting: false, seconds: 1f);
        Assert.Equal(68f, stamina.Current, 3);
    }

    [Fact]
    public void SetMaximum_preserves_or_clamps_current_stamina()
    {
        SprintStamina stamina = new();
        stamina.Spend(50f); // 50 / 100 = 0.5

        stamina.SetMaximum(200f, preserveShare: true);
        Assert.Equal(200f, stamina.Maximum, 3);
        Assert.Equal(100f, stamina.Current, 3);
        Assert.Equal(0.5f, stamina.Share, 4);

        stamina.SetMaximum(80f, preserveShare: false);
        Assert.Equal(80f, stamina.Maximum, 3);
        Assert.Equal(80f, stamina.Current, 3);

        stamina.SetMaximum(120f, preserveShare: false);
        Assert.Equal(120f, stamina.Maximum, 3);
        Assert.Equal(80f, stamina.Current, 3);
    }

    [Fact]
    public void Save_and_Load_round_trip_preserves_all_state()
    {
        SprintStamina original = new();
        original.Spend(100f); // Current = 0, Exhausted = true, RecoveryDelayRemaining = 0.65
        original.Restore(12f); // Current = 12, still Exhausted (< 20%)
        original.Tick(sprinting: false, seconds: 0.25f); // RecoveryDelayRemaining = 0.40
        original.Blocked = true;

        SprintStaminaState saved = original.Save();
        Assert.Equal(12f, saved.Current, 3);
        Assert.Equal(100f, saved.Maximum, 3);
        Assert.True(saved.Exhausted);
        Assert.Equal(0.40f, saved.RecoveryDelayRemaining, 3);
        Assert.True(saved.Blocked);

        SprintStamina restored = new();
        restored.Load(in saved);
        Assert.Equal(saved.Current, restored.Current, 3);
        Assert.Equal(saved.Maximum, restored.Maximum, 3);
        Assert.Equal(saved.Exhausted, restored.Exhausted);
        Assert.Equal(saved.RecoveryDelayRemaining, restored.RecoveryDelayRemaining, 3);
        Assert.Equal(saved.Blocked, restored.Blocked);
        Assert.False(restored.IsDraining);
        Assert.False(restored.CanSprint);
    }

    [Fact]
    public void Tuning_and_argument_validation_rejects_invalid_values()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SprintStamina(new SprintStaminaTuning { Maximum = 0f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SprintStamina(new SprintStaminaTuning { Maximum = float.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SprintStamina(new SprintStaminaTuning { DrainPerSecond = -1f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SprintStamina(new SprintStaminaTuning { RecoveryPerSecond = -1f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SprintStamina(new SprintStaminaTuning { RecoveryDelaySeconds = -0.1f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SprintStamina(new SprintStaminaTuning { ResumeShare = -0.01f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SprintStamina(new SprintStaminaTuning { ResumeShare = 1.01f }));

        SprintStamina stamina = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => stamina.Tick(true, -0.1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => stamina.Tick(true, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => stamina.Spend(-5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => stamina.Restore(-5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => stamina.SetMaximum(0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => stamina.Load(new SprintStaminaState(10f, 0f)));
        Assert.Throws<ArgumentOutOfRangeException>(() => stamina.Load(new SprintStaminaState(-1f, 100f)));
        Assert.Throws<ArgumentOutOfRangeException>(() => stamina.Load(new SprintStaminaState(10f, 100f, false, -0.2f)));
    }
}
