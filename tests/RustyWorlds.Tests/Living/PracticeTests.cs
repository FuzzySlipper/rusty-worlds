using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Saving;

namespace RustyWorlds.Tests.Living;

public sealed class PracticeTests
{
    private static readonly ActorId Hero = new(7), Companion = new(8);

    [Fact]
    public void Distinguishes_attempts_and_successes_and_tracks_actors_independently()
    {
        Practice practice = new(new PracticeRule(AttemptWeight: 0.25, SuccessWeight: 1.0));

        PracticeResult a1 = practice.Record(Hero, "lockpicking", PracticeOutcome.Attempt, 10.0);
        PracticeResult s1 = practice.Record(Hero, "lockpicking", PracticeOutcome.Success, 12.0);
        PracticeResult other = practice.Record(Companion, "lockpicking", PracticeOutcome.Success, 12.0);

        Assert.True(a1.Counted);
        Assert.Equal(0.25, a1.Credit, 6);
        Assert.True(s1.Counted);
        Assert.Equal(1.0, s1.Credit, 6);
        Assert.Equal(1.25, s1.EffectiveUses, 6);
        Assert.Equal(2, s1.QualifyingUses);
        Assert.Equal(1.0, other.EffectiveUses, 6);

        PracticeView heroView = practice.Of(Hero, "lockpicking");
        Assert.Equal(1, heroView.Attempts);
        Assert.Equal(1, heroView.Successes);
        Assert.Equal(2, heroView.QualifyingUses);
        Assert.Equal(1.25, heroView.EffectiveUses, 6);

        // Rule that rejects attempts entirely.
        Practice successOnly = new(new PracticeRule(AttemptWeight: 0.0, SuccessWeight: 1.0));
        PracticeResult refused = successOnly.Record(Hero, "alchemy", PracticeOutcome.Attempt, 1.0);
        Assert.False(refused.Counted);
        Assert.Equal(PracticeRefusal.NotQualifying, refused.Refusal);
        Assert.Equal(0, successOnly.Of(Hero, "alchemy").QualifyingUses);
    }

    [Fact]
    public void Enforces_cooldown_and_per_minute_cadence_and_recovers_after_time_jump()
    {
        Practice practice = new(new PracticeRule(MinInterval: 5.0, MaxPerWindow: 3, WindowSeconds: 60.0));

        Assert.True(practice.Record(Hero, "blade", PracticeOutcome.Success, 100.0).Counted);

        // Within MinInterval -> Cooldown.
        PracticeResult cool = practice.Record(Hero, "blade", PracticeOutcome.Success, 103.0);
        Assert.False(cool.Counted);
        Assert.Equal(PracticeRefusal.Cooldown, cool.Refusal);
        Assert.Equal(105.0, cool.NextAllowedAt, 6);

        // 2nd and 3rd uses within 60s window succeed.
        Assert.True(practice.Record(Hero, "blade", PracticeOutcome.Success, 105.0).Counted);
        Assert.True(practice.Record(Hero, "blade", PracticeOutcome.Success, 115.0).Counted);

        // Retrying at 116 hits BOTH cooldown (120) and full rolling window (160) -> NextAllowedAt must report the later deadline (160)!
        PracticeResult overlap = practice.Record(Hero, "blade", PracticeOutcome.Success, 116.0);
        Assert.False(overlap.Counted);
        Assert.Equal(PracticeRefusal.RateLimited, overlap.Refusal);
        Assert.Equal(160.0, overlap.NextAllowedAt, 6);

        // 4th use after cooldown elapsed (130) is still RateLimited until oldest (100) + 60 = 160.
        PracticeResult limited = practice.Record(Hero, "blade", PracticeOutcome.Success, 130.0);
        Assert.False(limited.Counted);
        Assert.Equal(PracticeRefusal.RateLimited, limited.Refusal);
        Assert.Equal(160.0, limited.NextAllowedAt, 6);

        // After oldest expires at t=160 -> accepted again.
        PracticeResult afterExpiry = practice.Record(Hero, "blade", PracticeOutcome.Success, 160.0);
        Assert.True(afterExpiry.Counted);
        Assert.Equal(4, afterExpiry.QualifyingUses);

        // Huge time jump (8 hours sleep) clears the window completely.
        PracticeView afterSleep = practice.Of(Hero, "blade", at: 160.0 + 28800.0);
        Assert.Equal(0, afterSleep.UsesInWindow);
    }

    [Fact]
    public void Supports_diminishing_returns_hook_and_Spend_preserves_cadence()
    {
        PracticeRule diminishing = new(MinInterval: 2.0, MaxPerWindow: 10, WindowSeconds: 60.0)
        {
            DiminishingReturns = (view, _) => view.QualifyingUses >= 3 ? 0.0 : 1.0 / (1.0 + view.QualifyingUses),
        };
        Practice practice = new(ruleFor: skill => skill == "smithing" ? diminishing : PracticeRule.Default);

        PracticeResult r1 = practice.Record(Hero, "smithing", PracticeOutcome.Success, 0.0);
        PracticeResult r2 = practice.Record(Hero, "smithing", PracticeOutcome.Success, 2.0);
        PracticeResult r3 = practice.Record(Hero, "smithing", PracticeOutcome.Success, 4.0);
        PracticeResult r4 = practice.Record(Hero, "smithing", PracticeOutcome.Success, 6.0);

        Assert.Equal(1.0, r1.Credit, 6);
        Assert.Equal(0.5, r2.Credit, 6);
        Assert.Equal(1.0 / 3.0, r3.Credit, 6);
        Assert.False(r4.Counted);
        Assert.Equal(PracticeRefusal.ZeroCredit, r4.Refusal);

        // Spending effective credit does not wipe cooldown/window timestamps.
        double spent = practice.Spend(Hero, "smithing", 1.0);
        Assert.Equal(1.0, spent, 6);
        Assert.Equal(0.5 + 1.0 / 3.0, practice.Of(Hero, "smithing").EffectiveUses, 6);
        PracticeResult stillCooling = practice.Record(Hero, "smithing", PracticeOutcome.Success, 5.0);
        Assert.Equal(PracticeRefusal.Cooldown, stillCooling.Refusal);
    }

    [Fact]
    public void Save_and_restore_preserves_counts_and_rolling_cadence_deterministically()
    {
        PracticeRule rule = new(MinInterval: 4.0, MaxPerWindow: 2, WindowSeconds: 60.0, AttemptWeight: 0.5, SuccessWeight: 1.0);
        Practice original = new(rule);
        original.Record(Hero, "stealth", PracticeOutcome.Attempt, 50.0);
        original.Record(Hero, "stealth", PracticeOutcome.Success, 60.0);

        PracticeState saved = StateSnapshot.RoundTrip(original.Read(), SavedJson.Default.PracticeState);

        Practice restored = new(rule);
        restored.Restore(saved);

        // Still rate-limited at t=70 because 50 and 60 are both inside [10, 70].
        PracticeResult limited = restored.Record(Hero, "stealth", PracticeOutcome.Success, 70.0);
        Assert.False(limited.Counted);
        Assert.Equal(PracticeRefusal.RateLimited, limited.Refusal);
        Assert.Equal(110.0, limited.NextAllowedAt, 6);

        // At t=110, oldest (50) expires and recording succeeds with continuous totals.
        PracticeResult next = restored.Record(Hero, "stealth", PracticeOutcome.Success, 110.0);
        Assert.True(next.Counted);
        Assert.Equal(3, next.QualifyingUses);
        Assert.Equal(2.5, next.EffectiveUses, 6);
    }

    [Fact]
    public void Steady_state_recording_allocates_nothing()
    {
        PracticeRule rule = new(MinInterval: 1.0, MaxPerWindow: 8, WindowSeconds: 60.0, AttemptWeight: 0.5, SuccessWeight: 1.0)
        {
            DiminishingReturns = static (view, _) => view.UsesInWindow < 4 ? 1.0 : 0.5,
        };
        Practice practice = new(rule);
        // Warm up the single entry and ring buffer capacity.
        for (int i = 0; i < 10; i++)
            practice.Record(Hero, "athletics", PracticeOutcome.Success, i * 2.0);

        double time = 100.0;
        Memory.None(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                time += 2.0;
                practice.Record(Hero, "athletics", (i & 1) == 0 ? PracticeOutcome.Success : PracticeOutcome.Attempt, time);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }
}
