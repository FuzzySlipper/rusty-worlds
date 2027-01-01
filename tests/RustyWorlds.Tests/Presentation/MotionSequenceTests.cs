using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Presentation;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Presentation;

public sealed class MotionSequenceTests
{
    private static readonly ClipStep[] MusketDrill =
    [
        new("Musket_Load", DurationSeconds: 1.0f, Rate: 1f, CrossfadeSeconds: 0.15f),
        new("Musket_Aim", DurationSeconds: 0.5f, Rate: 1f, CrossfadeSeconds: 0.10f),
        new("Musket_Fire", DurationSeconds: 0.4f, Rate: 1f, CrossfadeSeconds: 0.05f),
    ];

    private static readonly ClipStep[] FlinchReaction =
    [
        new("Combat_Flinch", DurationSeconds: 0.25f, Rate: 1f, CrossfadeSeconds: 0.04f),
    ];

    private static readonly ClipStep[] LethalFallReaction =
    [
        new("Combat_Stagger", DurationSeconds: 0.30f, Rate: 1f, CrossfadeSeconds: 0.05f),
        new("Combat_Fall", DurationSeconds: 0.60f, Rate: 1f, CrossfadeSeconds: 0.08f, HoldEnd: true),
    ];

    [Fact]
    public void LoopsMusketDrillChainWithAccurateCrossfadeFlags()
    {
        MotionSequence seq = new();
        Assert.False(seq.HasSequence);
        Assert.Equal(MotionFrame.None, seq.Step(0.1f));

        seq.Start(MusketDrill, loopChain: true);
        Assert.True(seq.HasSequence);
        Assert.False(seq.IsInterrupted);
        Assert.Equal(0, seq.StepIndex);

        // Initial frame reports Changed = true with Load crossfade.
        MotionFrame f0 = seq.Step(0f);
        Assert.Equal("Musket_Load", f0.Clip);
        Assert.Equal(0f, f0.NormalizedTime, 1e-4f);
        Assert.Equal(0.15f, f0.CrossfadeSeconds, 1e-4f);
        Assert.True(f0.Changed);

        // Steady-state advance inside Load reports Changed = false.
        MotionFrame f1 = seq.Step(0.5f);
        Assert.Equal("Musket_Load", f1.Clip);
        Assert.Equal(0.5f, f1.NormalizedTime, 1e-4f);
        Assert.False(f1.Changed);

        // Advance past Load (0.5s remaining) + 0.1s into Aim -> transitions with Changed = true.
        MotionFrame f2 = seq.Step(0.6f);
        Assert.Equal("Musket_Aim", f2.Clip);
        Assert.Equal(0.2f, f2.NormalizedTime, 1e-4f);
        Assert.Equal(0.10f, f2.CrossfadeSeconds, 1e-4f);
        Assert.True(f2.Changed);
        Assert.Equal(1, seq.StepIndex);

        // Steady frame in Aim.
        MotionFrame f3 = seq.Step(0.2f);
        Assert.Equal("Musket_Aim", f3.Clip);
        Assert.Equal(0.6f, f3.NormalizedTime, 1e-4f);
        Assert.False(f3.Changed);

        // Advance past Aim (0.2s left) + 0.2s into Fire.
        MotionFrame f4 = seq.Step(0.4f);
        Assert.Equal("Musket_Fire", f4.Clip);
        Assert.Equal(0.5f, f4.NormalizedTime, 1e-4f);
        Assert.Equal(0.05f, f4.CrossfadeSeconds, 1e-4f);
        Assert.True(f4.Changed);
        Assert.Equal(2, seq.StepIndex);

        // Advance past Fire (0.2s left) + 0.1s -> wraps back to Musket_Load with Changed = true.
        MotionFrame f5 = seq.Step(0.3f);
        Assert.Equal("Musket_Load", f5.Clip);
        Assert.Equal(0.1f, f5.NormalizedTime, 1e-4f);
        Assert.True(f5.Changed);
        Assert.Equal(0, seq.StepIndex);
        Assert.False(seq.IsCompleted);
    }

    [Fact]
    public void OneShotChainAndHoldEndStopCleanlyAtNormalizedOne()
    {
        ClipStep[] oneShot =
        [
            new("Draw_Sword", DurationSeconds: 0.4f, Rate: 2f, CrossfadeSeconds: 0.08f),
            new("Salute", DurationSeconds: 0.5f, Rate: 1f, CrossfadeSeconds: 0.10f, HoldEnd: true),
        ];

        MotionSequence seq = new();
        seq.Start(oneShot, loopChain: false);

        // Rate = 2f means 0.4s clip completes in 0.2s real time.
        MotionFrame first = seq.Step(0.1f);
        Assert.Equal("Draw_Sword", first.Clip);
        Assert.Equal(0.5f, first.NormalizedTime, 1e-4f);
        Assert.True(first.Changed);

        // 0.1s finishes Draw_Sword, 0.25s goes into Salute.
        MotionFrame second = seq.Step(0.35f);
        Assert.Equal("Salute", second.Clip);
        Assert.Equal(0.5f, second.NormalizedTime, 1e-4f);
        Assert.True(second.Changed);
        Assert.True(second.HoldEnd);

        // Finish Salute -> holds at 1.0 with IsCompleted = true.
        MotionFrame end = seq.Step(0.5f);
        Assert.Equal("Salute", end.Clip);
        Assert.Equal(1f, end.NormalizedTime, 1e-4f);
        Assert.True(end.HoldEnd);
        Assert.True(seq.IsCompleted);
        Assert.False(end.Changed);

        // Subsequent steps stay held at 1.0 with Changed = false.
        MotionFrame held = seq.Step(1.0f);
        Assert.Equal("Salute", held.Clip);
        Assert.Equal(1f, held.NormalizedTime, 1e-4f);
        Assert.False(held.Changed);
    }

    [Fact]
    public void InterruptFlinchResumesBaseChainAndLethalFallHoldsEndPose()
    {
        MotionSequence seq = new();
        seq.Start(MusketDrill, loopChain: true);

        // Advance midway into Musket_Load (0.4s).
        seq.Step(0.4f);
        Assert.Equal("Musket_Load", seq.Current.Clip);

        // Interrupt with Flinch (resumeBase = true).
        seq.Interrupt(FlinchReaction, resumeBase: true);
        Assert.True(seq.IsInterrupted);

        MotionFrame flinchStart = seq.Step(0.1f);
        Assert.Equal("Combat_Flinch", flinchStart.Clip);
        Assert.Equal(0.4f, flinchStart.NormalizedTime, 1e-4f);
        Assert.Equal(0.04f, flinchStart.CrossfadeSeconds, 1e-4f);
        Assert.True(flinchStart.Changed);

        MotionFrame flinchMid = seq.Step(0.1f);
        Assert.Equal("Combat_Flinch", flinchMid.Clip);
        Assert.Equal(0.8f, flinchMid.NormalizedTime, 1e-4f);
        Assert.False(flinchMid.Changed);

        // Remaining 0.05s completes Flinch and 0.05s resumes Musket_Load from 0.4s -> 0.45s!
        MotionFrame resumed = seq.Step(0.1f);
        Assert.False(seq.IsInterrupted);
        Assert.Equal("Musket_Load", resumed.Clip);
        Assert.Equal(0.45f, resumed.NormalizedTime, 1e-4f);
        Assert.True(resumed.Changed);

        // Lethal hit interrupts with Stagger -> Fall (HoldEnd = true) and never resumes base.
        seq.Interrupt(LethalFallReaction, resumeBase: false);
        Assert.True(seq.IsInterrupted);

        MotionFrame stagger = seq.Step(0.15f);
        Assert.Equal("Combat_Stagger", stagger.Clip);
        Assert.Equal(0.5f, stagger.NormalizedTime, 1e-4f);
        Assert.True(stagger.Changed);

        // Step past Stagger into Fall.
        MotionFrame fall = seq.Step(0.45f);
        Assert.Equal("Combat_Fall", fall.Clip);
        Assert.Equal(0.5f, fall.NormalizedTime, 1e-4f);
        Assert.True(fall.Changed);
        Assert.True(fall.HoldEnd);

        // Step well past Fall -> holds final corpse pose at 1.0 indefinitely.
        MotionFrame fallen = seq.Step(2.0f);
        Assert.True(seq.IsInterrupted);
        Assert.True(seq.IsCompleted);
        Assert.Equal("Combat_Fall", fallen.Clip);
        Assert.Equal(1f, fallen.NormalizedTime, 1e-4f);
        Assert.True(fallen.HoldEnd);

        // Explicit ClearInterrupt resumes base cleanly.
        seq.ClearInterrupt();
        Assert.False(seq.IsInterrupted);
        MotionFrame afterClear = seq.Step(0f);
        Assert.Equal("Musket_Load", afterClear.Clip);
        Assert.True(afterClear.Changed);
    }

    [Fact]
    public void SetBaseUpdatesUnderlyingChainWithoutCancellingActiveInterrupt()
    {
        ClipStep[] readyLoop = [new("Combat_Ready", DurationSeconds: 1.2f, Loop: true)];
        MotionSequence seq = new();
        seq.Start(MusketDrill, loopChain: true);
        seq.Interrupt(FlinchReaction, resumeBase: true);
        seq.SetBase(readyLoop, loopChain: false);

        // Still playing Flinch.
        MotionFrame flinch = seq.Step(0.1f);
        Assert.Equal("Combat_Flinch", flinch.Clip);
        Assert.True(seq.IsInterrupted);

        // Once Flinch finishes, it resumes the newly configured Combat_Ready loop.
        MotionFrame resumed = seq.Step(0.25f);
        Assert.False(seq.IsInterrupted);
        Assert.Equal("Combat_Ready", resumed.Clip);
        Assert.True(resumed.Loop);
        Assert.True(resumed.Changed);
    }

    [Fact]
    public void CombatTimingMapsThreeEqualThirdsAndAlternatesCombos()
    {
        // Wind-up: 0.3s, active strike: 0.2s, recovery: 0.5s.
        StrikeSample start = CombatTiming.Sample(0f, 0.3f, 0.2f, 0.5f);
        Assert.Equal(StrikePhase.WindUp, start.Phase);
        Assert.Equal(0f, start.ClipNormalizedTime, 1e-5f);
        Assert.Equal(0f, start.PhaseProgress, 1e-5f);

        StrikeSample midWindUp = CombatTiming.Sample(0.15f, 0.3f, 0.2f, 0.5f);
        Assert.Equal(StrikePhase.WindUp, midWindUp.Phase);
        Assert.Equal(1f / 6f, midWindUp.ClipNormalizedTime, 1e-5f);
        Assert.Equal(0.5f, midWindUp.PhaseProgress, 1e-5f);

        StrikeSample strikeStart = CombatTiming.Sample(0.3f, 0.3f, 0.2f, 0.5f);
        Assert.Equal(StrikePhase.Active, strikeStart.Phase);
        Assert.Equal(1f / 3f, strikeStart.ClipNormalizedTime, 1e-5f);
        Assert.Equal(0f, strikeStart.PhaseProgress, 1e-5f);

        StrikeSample strikeMid = CombatTiming.Sample(0.4f, 0.3f, 0.2f, 0.5f);
        Assert.Equal(StrikePhase.Active, strikeMid.Phase);
        Assert.Equal(0.5f, strikeMid.ClipNormalizedTime, 1e-5f);
        Assert.Equal(0.5f, strikeMid.PhaseProgress, 1e-5f);

        StrikeSample recoveryMid = CombatTiming.Sample(0.75f, 0.3f, 0.2f, 0.5f);
        Assert.Equal(StrikePhase.Recovery, recoveryMid.Phase);
        Assert.Equal(5f / 6f, recoveryMid.ClipNormalizedTime, 1e-5f);
        Assert.Equal(0.5f, recoveryMid.PhaseProgress, 1e-5f);

        StrikeSample done = CombatTiming.Sample(1.1f, 0.3f, 0.2f, 0.5f);
        Assert.Equal(StrikePhase.Ready, done.Phase);
        Assert.Equal(1f, done.ClipNormalizedTime, 1e-5f);

        // Interop with BlowTimes & Attack.
        BlowTimes blow = new(Back: 0.25f, Strike: 0.15f, Recovery: 0.40f) { Holds = 0.10f };
        StrikeSample blowActive = CombatTiming.Sample(0.35f + 0.075f, blow);
        Assert.Equal(StrikePhase.Active, blowActive.Phase);
        Assert.Equal(0.5f, blowActive.ClipNormalizedTime, 1e-5f);

        Attack slash = new("Sword_Slash", Reach: 2.0f, WindUp: 0.3f, Recovery: 0.4f) { Lasts = 0.2f };
        StrikeSample slashRecovery = CombatTiming.Sample(0.7f, slash);
        Assert.Equal(StrikePhase.Recovery, slashRecovery.Phase);
        Assert.Equal(5f / 6f, slashRecovery.ClipNormalizedTime, 1e-5f);

        // Interop with live Doing / HandState.
        Doing doing = new();
        doing.Begin(blow);
        doing.Step(0.175f); // Halfway through Back + Holds (0.35s)
        StrikeSample doingWind = CombatTiming.Sample(doing.Of(Hands.Right));
        Assert.Equal(StrikePhase.WindUp, doingWind.Phase);
        Assert.InRange(doingWind.ClipNormalizedTime, 0.01f, 1f / 3f);

        // Combo alternation.
        ReadOnlySpan<string> combo = ["Slash_Forehand", "Slash_Backhand", "Slash_Overhead"];
        Assert.Equal("Slash_Forehand", CombatTiming.SelectCombo(combo, 0));
        Assert.Equal("Slash_Backhand", CombatTiming.SelectCombo(combo, 1));
        Assert.Equal("Slash_Overhead", CombatTiming.SelectCombo(combo, 2));
        Assert.Equal("Slash_Forehand", CombatTiming.SelectCombo(combo, 3));
    }

    [Fact]
    public void SaveAndRestorePreservePausedBaseCursorAcrossActiveInterruptAndResumption()
    {
        // Interrupt Musket_Load at 0.2s vs 0.8s with the exact same Flinch reaction;
        // saved snapshots must capture distinct paused base cursors and reproduce every subsequent frame identically.
        MotionSequence earlyOriginal = new();
        earlyOriginal.Start(MusketDrill, loopChain: true);
        earlyOriginal.Step(0.2f);
        earlyOriginal.Interrupt(FlinchReaction, resumeBase: true);
        earlyOriginal.Step(0.1f);

        MotionSequence lateOriginal = new();
        lateOriginal.Start(MusketDrill, loopChain: true);
        lateOriginal.Step(0.8f);
        lateOriginal.Interrupt(FlinchReaction, resumeBase: true);
        lateOriginal.Step(0.1f);

        MotionSequenceState earlyState = earlyOriginal.Save();
        MotionSequenceState lateState = lateOriginal.Save();
        Assert.NotEqual(earlyState, lateState);
        Assert.Equal(0.2f, earlyState.BaseElapsed, 1e-5f);
        Assert.Equal(0.8f, lateState.BaseElapsed, 1e-5f);
        Assert.True(earlyState.InterruptActive);
        Assert.True(lateState.InterruptActive);

        MotionSequence earlyRestored = new();
        earlyRestored.Restore(earlyState, MusketDrill, FlinchReaction);
        MotionSequence lateRestored = new();
        lateRestored.Restore(lateState, MusketDrill, FlinchReaction);

        Assert.Equal(earlyOriginal.Current, earlyRestored.Current);
        Assert.Equal(lateOriginal.Current, lateRestored.Current);

        // Step both pairs across the end of Flinch and through Musket_Load -> Musket_Aim resumption.
        float[] steps = [0.08f, 0.12f, 0.15f, 0.25f, 0.30f];
        foreach (float dt in steps)
        {
            MotionFrame origEarly = earlyOriginal.Step(dt);
            MotionFrame restEarly = earlyRestored.Step(dt);
            Assert.Equal(origEarly, restEarly);

            MotionFrame origLate = lateOriginal.Step(dt);
            MotionFrame restLate = lateRestored.Step(dt);
            Assert.Equal(origLate, restLate);
        }

        // The two resumed sequences must have diverged onto different poses/steps.
        Assert.NotEqual(earlyRestored.Current, lateRestored.Current);
    }

    [Fact]
    public void LoopingChainCatchUpStepMatchesSplitUpdatesAcrossMultipleCycles()
    {
        ClipStep[] twoShort =
        [
            new("Step_A", DurationSeconds: 0.125f, Rate: 1f, CrossfadeSeconds: 0.05f),
            new("Step_B", DurationSeconds: 0.125f, Rate: 1f, CrossfadeSeconds: 0.05f),
        ];

        MotionSequence catchUp = new();
        catchUp.Start(twoShort, loopChain: true);
        MotionFrame single = catchUp.Step(0.4375f);

        MotionSequence split = new();
        split.Start(twoShort, loopChain: true);
        MotionFrame incremental = MotionFrame.None;
        for (int i = 0; i < 7; i++)
            incremental = split.Step(0.0625f);

        Assert.Equal("Step_B", single.Clip);
        Assert.Equal(0.5f, single.NormalizedTime, 1e-4f);
        Assert.Equal(incremental.Clip, single.Clip);
        Assert.Equal(incremental.NormalizedTime, single.NormalizedTime, 1e-4f);
        Assert.Equal(split.StepIndex, catchUp.StepIndex);

        // Zero-duration looping chain must still terminate cleanly without hanging.
        ClipStep[] zeroLoop = [new("Zero_A", DurationSeconds: 0f), new("Zero_B", DurationSeconds: 0f)];
        MotionSequence guard = new();
        guard.Start(zeroLoop, loopChain: true);
        MotionFrame z = guard.Step(0.5f);
        Assert.True(z.HasClip);
    }

    [Fact]
    public void CombatTimingLiveDoingSamplingIsMonotonicAcrossCommitmentAndStrikeEntry()
    {
        // Same Cut timing from DoingTests: Back=0.4, Holds=0.2, Commits=0.45, Strike=0.1, Recovery=0.5.
        BlowTimes cut = new(Back: 0.4f, Strike: 0.1f, Recovery: 0.5f) { Holds = 0.2f, Commits = 0.45f };
        Doing doing = new();
        doing.Begin(cut);

        float prevHandClip = -1f;
        float prevDoingClip = -1f;
        float prevTimesClip = -1f;
        bool sawWarning = false, sawCommitted = false, sawStrike = false, sawRecovery = false;

        // Step in fine 0.01s increments from t = 0 through the entire 1.2s blow (0.44 -> 0.45 commit -> 0.60 strike -> 0.70 recovery).
        for (int step = 0; step < 119; step++)
        {
            float left = 0.01f;
            while (left > 1e-6f)
            {
                DoingStep res = doing.Step(left);
                left = res.Left;
                if (res.Ends) doing.Next();
            }

            HandState hand = doing.Of(Hands.Right);
            StrikeSample sHand = CombatTiming.Sample(in hand);
            StrikeSample sDoing = CombatTiming.Sample(doing, Hands.Right);
            StrikeSample sTimes = CombatTiming.Sample(in hand, in cut);

            Assert.True(sHand.ClipNormalizedTime >= prevHandClip - 1e-5f,
                $"Sample(HandState) rewound at t={(step + 1) * 0.01f:F2}s ({hand.Is}): {prevHandClip:F4} -> {sHand.ClipNormalizedTime:F4}");
            Assert.True(sDoing.ClipNormalizedTime >= prevDoingClip - 1e-5f,
                $"Sample(Doing) rewound at t={(step + 1) * 0.01f:F2}s ({hand.Is}): {prevDoingClip:F4} -> {sDoing.ClipNormalizedTime:F4}");
            Assert.True(sTimes.ClipNormalizedTime >= prevTimesClip - 1e-5f,
                $"Sample(HandState, BlowTimes) rewound at t={(step + 1) * 0.01f:F2}s ({hand.Is}): {prevTimesClip:F4} -> {sTimes.ClipNormalizedTime:F4}");

            // Sample(Doing) and Sample(HandState, BlowTimes) must agree identically across the whole blow.
            Assert.Equal(sTimes, sDoing);

            // At t = 0.45s (right after commitment), none of the samplers may rewind to 0.
            if (step == 44) // t = 0.45s
            {
                Assert.Equal(DoingIs.Committed, hand.Is);
                Assert.Equal(StrikePhase.WindUp, sHand.Phase);
                Assert.True(sHand.ClipNormalizedTime >= 0.30f, $"Expected committed HandState clip >= 0.30, got {sHand.ClipNormalizedTime:F4}");
                Assert.Equal(0.25f, sDoing.ClipNormalizedTime, 0.01f); // 0.45 / 0.60 * (1/3) = 0.25
            }

            if (hand.Is == DoingIs.Warning) sawWarning = true;
            if (hand.Is == DoingIs.Committed) sawCommitted = true;
            if (hand.Is == DoingIs.Strike) sawStrike = true;
            if (hand.Is == DoingIs.Recovery) sawRecovery = true;

            prevHandClip = sHand.ClipNormalizedTime;
            prevDoingClip = sDoing.ClipNormalizedTime;
            prevTimesClip = sTimes.ClipNormalizedTime;
        }

        Assert.True(sawWarning && sawCommitted && sawStrike && sawRecovery);
    }

    [Fact]
    public void CombatTimingAttackBackedLungeHoldsPeakDrawAcrossSeenFromInsideHoldExtension()
    {
        // Regression for R13431-7: Lunge with Back=0.4, Holds=0, Until=1, GrowsFrom=0 has Attack.WindUp=0.40s
        // (SeenFromOutside), while Strikes adds a 0.37s hold against a SeenFromInside target (commits at 0.40s,
        // enters Strike at 0.77s). Sampling must stay strictly monotonic with zero rewind at commitment.
        Lunge lunge = new(
            new BlowTimes(Back: 0.4f, Strike: 0.12f, Recovery: 0.6f),
            new(new(0.2f, 1.95f, -0.05f), new(0.05f, 1.4f, 0.55f), 0f, 140f),
            new(1.4f, 2.2f) { ToSide = 0.35f, GrowsFrom = 0f },
            new TurnValues(60f, Until: 1f, 150f, 0.25f))
        {
            ComesTo = 1.8f,
            ComesAtMost = 1.5f,
        };
        Attack lungeAttack = new("sword-lunge", lunge);
        Assert.Equal(0.4f, lungeAttack.WindUp, 1e-4f);
        Assert.Equal(0.37f, lunge.TimesFor(StruckAt.SeenFromInside).Holds, 1e-4f);

        Hamlet game = new() { Between = static (_, _) => Attitude.Hostile };
        game.Attacks["lunge"] = lungeAttack;
        ActorId striker = game.Roster.Make(ActorOrigin.Made("guard"), new Spot(Hamlet.Gate, Vector3.Zero));
        ActorId target = game.Roster.Make(ActorOrigin.Made("captain"), new Spot(Hamlet.Gate, new(0f, 0f, -2.4f)));
        game.Roster.Step(game.Roster.Now);
        game.Names[striker] = "guard";
        game.Names[target] = "captain";
        game.StrikesAt = who => who == target ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;

        Assert.True(game.Strikes.Begin(striker, "lunge", at: target));
        Doing doing = game.Roster.TryGet(striker, out Actor? actor) && actor.TryGet(out Doing? found)
            ? found
            : throw new InvalidOperationException("Striker missing Doing component.");

        float prevHandClip = -1f;
        float prevDoingClip = -1f;
        bool sawWarningAt39 = false;
        bool sawCommittedHold = false;
        bool sawStrike = false;
        bool sawRecovery = false;

        for (int step = 1; step <= 140; step++)
        {
            game.Strikes.Step(0.01f);
            float t = step * 0.01f;
            HandState hand = doing.Of(Hands.Right);
            if (hand.Is == DoingIs.Free) break;

            StrikeSample sHand = CombatTiming.Sample(in hand);
            StrikeSample sDoing = CombatTiming.Sample(doing, Hands.Right);
            Assert.Equal(sHand, sDoing);

            Assert.True(sHand.ClipNormalizedTime >= prevHandClip - 1e-5f,
                $"Attack-backed lunge rewound at t={t:F2}s ({hand.Is}, IsHeld={hand.IsHeld}, Into={hand.Into:F3}, Until={hand.Until:F3}): {prevHandClip:F4} -> {sHand.ClipNormalizedTime:F4}");
            Assert.True(sDoing.ClipNormalizedTime >= prevDoingClip - 1e-5f,
                $"Sample(Doing) rewound at t={t:F2}s: {prevDoingClip:F4} -> {sDoing.ClipNormalizedTime:F4}");

            if (step == 39)
            {
                Assert.Equal(DoingIs.Warning, hand.Is);
                Assert.NotNull(hand.Attack);
                Assert.Equal(0.39f / 0.40f / 3f, sHand.ClipNormalizedTime, 0.005f);
                sawWarningAt39 = true;
            }

            if (hand.Is == DoingIs.Committed && hand.IsHeld)
            {
                // Peak draw held at 1/3 throughout the target-added 0.37s hold extension (never drops to ~0.173).
                Assert.Equal(StrikePhase.WindUp, sHand.Phase);
                Assert.Equal(1f / 3f, sHand.ClipNormalizedTime, 1e-4f);
                sawCommittedHold = true;
            }

            if (hand.Is == DoingIs.Strike) sawStrike = true;
            if (hand.Is == DoingIs.Recovery) sawRecovery = true;

            prevHandClip = sHand.ClipNormalizedTime;
            prevDoingClip = sDoing.ClipNormalizedTime;
        }

        Assert.True(sawWarningAt39, "Expected Warning phase at t=0.39s.");
        Assert.True(sawCommittedHold, "Expected target-added Committed Hold phase from SeenFromInside.");
        Assert.True(sawStrike, "Expected transition into Strike phase.");
        Assert.True(sawRecovery, "Expected transition into Recovery phase.");
    }

    [Fact]
    public void SteadyStateStepInterruptAndCombatTimingAllocateZeroBytes()
    {
        MotionSequence seq = new();
        seq.Start(MusketDrill, loopChain: true);
        ReadOnlyMemory<ClipStep> drill = MusketDrill;
        ReadOnlyMemory<ClipStep> flinch = FlinchReaction;
        BlowTimes times = new(0.3f, 0.2f, 0.5f) { Holds = 0.1f, Commits = 0.35f };
        Doing doing = new();
        doing.Begin(times);
        doing.Step(0.36f); // In Committed phase.
        string[] combo = ["Slash_A", "Slash_B"];

        // Warm up JIT and cache paths.
        for (int i = 0; i < 64; i++)
        {
            MotionFrame frame = seq.Step(1f / 60f);
            _ = frame.ToClipLayer(0u);
            _ = seq.Save();
            _ = CombatTiming.Sample(i * 0.01f, times);
            _ = CombatTiming.Sample(doing, Hands.Right);
            _ = CombatTiming.SelectCombo(combo, (uint)i);
        }

        Memory.None(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                if (i == 30) seq.Interrupt(flinch, resumeBase: true);
                if (i == 90) seq.Start(drill, loopChain: true);
                MotionFrame frame = seq.Step(1f / 60f);
                MotionSequenceState saved = seq.Save();
                if (i == 45) seq.Restore(saved, drill, flinch);
                AnimationClipLayer layer = frame.ToClipLayer(0u);
                StrikeSample strike = CombatTiming.Sample(frame.NormalizedTime, times);
                StrikeSample live = CombatTiming.Sample(doing, Hands.Right);
                string clip = CombatTiming.SelectCombo(combo, (uint)i);
                if (layer.Weight < 0f || strike.ClipNormalizedTime < 0f || live.ClipNormalizedTime < 0f || clip.Length == 0)
                    throw new InvalidOperationException();
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }
}
