using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;
using RustyWorlds.Holding;

namespace RustyWorlds.Tests.Holding;

/// <summary>Tests for <see cref="HeldTimeline"/> lining up Engine <see cref="PhaseTiming"/>, <see cref="ArmClip"/> and sprite frames with real <see cref="Doing"/> contact.</summary>
public sealed class HeldTimelineTests
{
    [Fact]
    public void Clip_and_sprite_land_on_contact_with_real_doing_phases()
    {
        Doing doing = new();
        ArmClip clip = new("slash", new ClipMarks(Start: 0f, Strike: 0.30f, Recover: 0.50f, End: 1.0f));
        doing.Begin(new BlowTimes(Back: 0.20f, Strike: 0.10f, Recovery: 0.40f), Hands.Right);

        // At start (t = 0): Windup 0, sprite frame 0.
        Assert.True(HeldTimeline.TryPhaseTiming(doing, Hands.Right, out PhaseTiming timing, out float elapsed, out MotionPhase phase));
        Assert.Equal(new PhaseTiming(0.20f, 0.10f, 0.40f), timing);
        Assert.Equal(0f, elapsed, 4);
        Assert.Equal(MotionPhase.Windup, phase);
        Assert.Equal(0, HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2));

        // At contact start (t = 0.20s): Commit 0, clip at Marks.Strike (0.30), sprite on contactFrame (2).
        for (float left = 0.20f; left > 0;) left = doing.Step(left).Left;
        doing.Next();
        Assert.Equal(DoingIs.Strike, doing.Of(Hands.Right).Is);
        ArmClipFrame? atContact = HeldTimeline.ClipAt(doing, Hands.Right, clip);
        Assert.NotNull(atContact);
        Assert.Equal(MotionPhase.Commit, atContact.Value.Phase);
        Assert.Equal(0.30f, atContact.Value.Time, 3);
        Assert.Equal(2, HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2));

        // At recovery start (t = 0.30s): Recovery 0, clip at Marks.Recover (0.50).
        for (float left = 0.10f; left > 0;) left = doing.Step(left).Left;
        doing.Next();
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        ArmClipFrame? atRecover = HeldTimeline.ClipAt(doing, Hands.Right, clip);
        Assert.NotNull(atRecover);
        Assert.Equal(MotionPhase.Recovery, atRecover.Value.Phase);
        Assert.Equal(0.50f, atRecover.Value.Time, 3);

        // Mid-recovery (t = 0.50s): sprite advances past contactFrame.
        for (float left = 0.20f; left > 0;) left = doing.Step(left).Left;
        int recoveryFrame = HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2);
        Assert.InRange(recoveryFrame, 3, 4);

        // Free again (t = 0.70s): TryPhaseTiming returns false, ClipAt returns null, SpriteFrame returns 0.
        for (float left = 0.21f; left > 0;) left = doing.Step(left).Left;
        doing.Next();
        Assert.False(HeldTimeline.TryPhaseTiming(doing, Hands.Right, out _, out _, out _));
        Assert.Null(HeldTimeline.ClipAt(doing, Hands.Right, clip));
        Assert.Equal(0, HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2));
    }

    [Fact]
    public void Retro_cadence_steps_clip_and_hits_strike_mark_at_contact()
    {
        Doing doing = new();
        ArmClip clip = new("slash", new ClipMarks(Start: 0f, Strike: 0.40f, Recover: 0.60f, End: 1.0f));
        doing.Begin(new BlowTimes(Back: 0.20f, Strike: 0.10f, Recovery: 0.30f), Hands.Right);

        // Cadence = 0.10s (two classic frames in windup). At t = 0.20s (contact), quantized time = 0.20s -> Marks.Strike!
        for (float left = 0.20f; left > 0;) left = doing.Step(left).Left;
        doing.Next();
        ArmClipFrame? frame = HeldTimeline.ClipAt(doing, Hands.Right, clip, cadenceSeconds: 0.10f);
        Assert.NotNull(frame);
        Assert.Equal(0.40f, frame.Value.Time, 3);
    }

    [Fact]
    public void Timeline_sampling_is_side_effect_free_and_allocates_nothing()
    {
        Doing doing = new();
        ArmClip clip = new("slash", new ClipMarks(0f, 0.3f, 0.5f, 1f));
        doing.Begin(new BlowTimes(0.20f, 0.10f, 0.30f), Hands.Right);
        doing.Step(0.10f);

        void Sample()
        {
            _ = HeldTimeline.TryPhaseTiming(doing, Hands.Right, out _, out _, out _);
            _ = HeldTimeline.ClipAt(doing, Hands.Right, clip);
            _ = HeldTimeline.SpriteFrame(doing, Hands.Right, 5, 2);
        }

        Sample();
        float intoBefore = doing.Of(Hands.Right).Into;
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) Sample();
        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(intoBefore, doing.Of(Hands.Right).Into, 6);
        Assert.Equal(0L, bytesAfter - bytesBefore);
    }
}
