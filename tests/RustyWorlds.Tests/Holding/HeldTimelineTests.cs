using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Holding;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;

namespace RustyWorlds.Tests.Holding;

/// <summary>Tests for <see cref="HeldTimeline"/> lining up Engine <see cref="PhaseTiming"/>, <see cref="ArmClip"/> and sprite frames with real <see cref="Doing"/> contact.</summary>
public sealed class HeldTimelineTests
{
    private sealed class MiniRules(params Attack[] attacks) : IStrikeRules
    {
        public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
        {
            refusal = null;
            foreach (Attack attack in attacks)
                if (attack.Name == deed) return attack;
            return null;
        }
        public bool Spares(ActorId by, ActorId met) => by == met;
        public Blow? BlowOf(ActorId who, Attack a, ActorId met, out string? why) { why = null; return new(10, a.Name, who); }
    }

    [Fact]
    public void Manual_blow_aligns_strike_mark_and_sprite_contact_with_doing_step_hits()
    {
        Doing doing = new();
        ArmClip clip = new("slash", new ClipMarks(Start: 0f, Strike: 0.30f, Recover: 0.50f, End: 1.0f));
        // Manual BlowTimes: Back 0.20 + Strike travel 0.10 -> DoingStep.Hits fires at 0.30, then Recovery 0.40.
        doing.Begin(new BlowTimes(Back: 0.20f, Strike: 0.10f, Recovery: 0.40f), Hands.Right);

        // At start (t = 0): Windup 0, sprite frame 0.
        Assert.True(HeldTimeline.TryPhaseTiming(doing, Hands.Right, out PhaseTiming timing, out float elapsed, out MotionPhase phase));
        Assert.Equal(new PhaseTiming(0.30f, 0f, 0.40f), timing);
        Assert.Equal(0f, elapsed, 4);
        Assert.Equal(MotionPhase.Windup, phase);
        Assert.Equal(0, HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2));

        // At t = 0.20s (entering Strike travel toward impact): STILL approaching contact, NOT on contactFrame yet!
        for (float left = 0.20f; left > 0;) left = doing.Step(left).Left;
        doing.Next();
        Assert.Equal(DoingIs.Strike, doing.Of(Hands.Right).Is);
        Assert.True(HeldTimeline.TryPhaseTiming(doing, Hands.Right, out _, out float travelElapsed, out MotionPhase travelPhase));
        Assert.Equal(MotionPhase.Windup, travelPhase);
        Assert.Equal(0.20f, travelElapsed, 4);
        Assert.True(HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2) < 2);

        // At t = 0.30s: DoingStep.Hits == true -> Marks.Strike (0.30) and contactFrame (2) land on real impact!
        DoingStep hitStep = doing.Step(0.10f);
        Assert.True(hitStep.Hits);
        ArmClipFrame? atHit = HeldTimeline.ClipAt(doing, Hands.Right, clip);
        Assert.NotNull(atHit);
        Assert.Equal(MotionPhase.Commit, atHit.Value.Phase);
        Assert.Equal(0.30f, atHit.Value.Time, 3);
        Assert.Equal(2, HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2));

        // After Next() enters Recovery: Marks.Recover (0.50), sprite advances past contactFrame.
        doing.Next();
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        ArmClipFrame? atRecover = HeldTimeline.ClipAt(doing, Hands.Right, clip);
        Assert.NotNull(atRecover);
        Assert.Equal(MotionPhase.Recovery, atRecover.Value.Phase);
        Assert.Equal(0.50f, atRecover.Value.Time, 3);

        for (float left = 0.20f; left > 0;) left = doing.Step(left).Left;
        int recoveryFrame = HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2);
        Assert.InRange(recoveryFrame, 3, 4);

        // Free again: TryPhaseTiming false, ClipAt null, SpriteFrame 0.
        for (float left = 0.21f; left > 0;) left = doing.Step(left).Left;
        doing.Next();
        Assert.False(HeldTimeline.TryPhaseTiming(doing, Hands.Right, out _, out _, out _));
        Assert.Null(HeldTimeline.ClipAt(doing, Hands.Right, clip));
        Assert.Equal(0, HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2));
    }

    [Fact]
    public void Strikes_attack_with_non_aligned_cadence_lands_strike_mark_on_real_contact() => Bed.Run([], bed =>
    {
        // WindUp = 0.25s with non-aligned stepped cadence = 0.10s: at t = 0.24s must stay in Windup,
        // and at real contact t = 0.25s (Phase.Strike) must land squarely on Marks.Strike (0.40), NOT fall back to 0.20s!
        Attack slash = new("slash", 2.4f, WindUp: 0.25f, Recovery: 0.30f) { Hands = Hands.Right, Lasts = 0.05f };
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        Hamlet game = new(barriers: barriers)
        {
            Kinds = new() { ["hero"] = (100, new Body(Hamlet.Person)) },
        };
        Strikes strikes = new(game.Ledger, game.Roster, game.Harm, game.Barriers, new MiniRules(slash));
        ActorId hero = game.Roster.Make(ActorOrigin.Made("hero"), new Spot(Hamlet.Gate, Vector3.Zero, 0));
        game.Roster.Step(0);
        game.Roster.TryGet(hero, out Actor? actor);
        actor!.Add(new Side("hero"));
        Doing doing = new();
        actor.Add(doing);

        ArmClip clip = new("slash", new ClipMarks(Start: 0f, Strike: 0.40f, Recover: 0.60f, End: 1.0f));
        Assert.True(strikes.Begin(hero, "slash", aim: -Vector3.UnitZ));

        // At t = 0.24s (just before contact): stays in Windup, strictly before Marks.Strike.
        strikes.Step(0.24f);
        ArmClipFrame? before = HeldTimeline.ClipAt(doing, Hands.Right, clip, cadenceSeconds: 0.10f);
        Assert.NotNull(before);
        Assert.Equal(MotionPhase.Windup, before.Value.Phase);
        Assert.True(before.Value.Time < 0.40f);
        Assert.True(HeldTimeline.SpriteFrame(doing, Hands.Right, 5, 2) < 2);

        // At t = 0.25s (exact contact!): lands squarely on Marks.Strike (0.40) and contactFrame (2) despite 0.10s cadence!
        strikes.Step(0.01f);
        Assert.Equal(DoingIs.Strike, doing.Of(Hands.Right).Is);
        ArmClipFrame? atContact = HeldTimeline.ClipAt(doing, Hands.Right, clip, cadenceSeconds: 0.10f);
        Assert.NotNull(atContact);
        Assert.Equal(MotionPhase.Commit, atContact.Value.Phase);
        Assert.Equal(0.40f, atContact.Value.Time, 3);
        Assert.Equal(2, HeldTimeline.SpriteFrame(doing, Hands.Right, 5, 2));

        // At t = 0.30s (recovery start): lands on Marks.Recover (0.60).
        strikes.Step(0.05f);
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        ArmClipFrame? atRecover = HeldTimeline.ClipAt(doing, Hands.Right, clip, cadenceSeconds: 0.10f);
        Assert.NotNull(atRecover);
        Assert.Equal(MotionPhase.Recovery, atRecover.Value.Phase);
        Assert.Equal(0.60f, atRecover.Value.Time, 3);
    });

    [Fact]
    public void Strikes_zero_lasts_shot_and_bolt_preserve_contact_frame_and_strike_mark_at_release() => Bed.Run([], bed =>
    {
        // Rifle shot and left bolt both default to Attack.Lasts = 0, so Doing.Go transitions Back -> Strike -> Recovery
        // in the same step when Strikes releases the shot. At that exact release boundary, SpriteFrame(Doing, ...) must
        // match SpriteFrame(PhaseTiming, ...) on contactFrame and ClipAt must hit Marks.Strike.
        Attack rifle = new("rifle-shot", 30f, WindUp: 0.10f, Recovery: 0.40f) { Hands = Hands.Both, Speed = 80f, Starts = 0.65f };
        Attack bolt = new("bolt", 30f, WindUp: 0.25f, Recovery: 0.20f)
        {
            Hands = Hands.Left, Speed = 25f, Starts = 0.65f, As = Reaching.Spell,
            Cast = new(CastTo.Line) { Harms = true, FlinchBreaks = false, Slows = false },
        };
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        Hamlet game = new(barriers: barriers)
        {
            Kinds = new() { ["hero"] = (100, new Body(Hamlet.Person)) },
        };
        Strikes strikes = new(game.Ledger, game.Roster, game.Harm, game.Barriers, new MiniRules(rifle, bolt));
        ActorId hero = game.Roster.Make(ActorOrigin.Made("hero"), new Spot(Hamlet.Gate, Vector3.Zero, 0));
        game.Roster.Step(0);
        game.Roster.TryGet(hero, out Actor? actor);
        actor!.Add(new Side("hero"));
        Doing doing = new();
        actor.Add(doing);

        ArmClip clip = new("shot", new ClipMarks(Start: 0f, Strike: 0.35f, Recover: 0.55f, End: 1.0f));

        // 1. Rifle shot (Hands.Both, Lasts = 0): exact single 0.10s step to release boundary.
        Assert.True(strikes.Begin(hero, "rifle-shot", aim: -Vector3.UnitZ));
        strikes.Step(0.10f);
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        Assert.True(HeldTimeline.TryPhaseTiming(doing, Hands.Right, out PhaseTiming rifleTiming, out float rifleElapsed, out MotionPhase riflePhase));
        Assert.Equal(MotionPhase.Commit, riflePhase);
        Assert.Equal(0.10f, rifleElapsed, 4);
        Assert.Equal(2, HeldTimeline.SpriteFrame(in rifleTiming, rifleElapsed, frameCount: 5, contactFrame: 2));
        Assert.Equal(2, HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2));

        ArmClipFrame? rifleRelease = HeldTimeline.ClipAt(doing, Hands.Right, clip);
        Assert.NotNull(rifleRelease);
        Assert.Equal(MotionPhase.Commit, rifleRelease.Value.Phase);
        Assert.Equal(0.35f, rifleRelease.Value.Time, 3);
        ArmClipFrame? rifleStepped = HeldTimeline.ClipAt(doing, Hands.Right, clip, cadenceSeconds: 0.07f);
        Assert.NotNull(rifleStepped);
        Assert.Equal(MotionPhase.Commit, rifleStepped.Value.Phase);
        Assert.Equal(0.35f, rifleStepped.Value.Time, 3);

        // Immediately after release (+0.01s into recovery): advances past contactFrame into recovery.
        strikes.Step(0.01f);
        Assert.True(HeldTimeline.TryPhaseTiming(doing, Hands.Right, out rifleTiming, out rifleElapsed, out riflePhase));
        Assert.Equal(MotionPhase.Recovery, riflePhase);
        Assert.Equal(3, HeldTimeline.SpriteFrame(in rifleTiming, rifleElapsed, frameCount: 5, contactFrame: 2));
        Assert.Equal(3, HeldTimeline.SpriteFrame(doing, Hands.Right, frameCount: 5, contactFrame: 2));
        ArmClipFrame? rifleAfter = HeldTimeline.ClipAt(doing, Hands.Right, clip);
        Assert.NotNull(rifleAfter);
        Assert.Equal(MotionPhase.Recovery, rifleAfter.Value.Phase);
        Assert.True(rifleAfter.Value.Time >= 0.55f);

        // Finish rifle recovery before testing left bolt.
        strikes.Step(0.40f);
        Assert.Equal(DoingIs.Free, doing.Of(Hands.Right).Is);

        // 2. Left bolt (Hands.Left, Lasts = 0): split steps up to 0.24s (before release) then +0.01s to 0.25s release.
        Assert.True(strikes.Begin(hero, "bolt", aim: -Vector3.UnitZ));
        strikes.Step(0.24f);
        Assert.True(HeldTimeline.SpriteFrame(doing, Hands.Left, frameCount: 5, contactFrame: 2) < 2);
        ArmClipFrame? boltBefore = HeldTimeline.ClipAt(doing, Hands.Left, clip, cadenceSeconds: 0.07f);
        Assert.NotNull(boltBefore);
        Assert.Equal(MotionPhase.Windup, boltBefore.Value.Phase);
        Assert.True(boltBefore.Value.Time < 0.35f);

        strikes.Step(0.01f);
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Left).Is);
        Assert.True(HeldTimeline.TryPhaseTiming(doing, Hands.Left, out PhaseTiming boltTiming, out float boltElapsed, out MotionPhase boltPhase));
        Assert.Equal(MotionPhase.Commit, boltPhase);
        Assert.Equal(0.25f, boltElapsed, 4);
        Assert.Equal(2, HeldTimeline.SpriteFrame(in boltTiming, boltElapsed, frameCount: 5, contactFrame: 2));
        Assert.Equal(2, HeldTimeline.SpriteFrame(doing, Hands.Left, frameCount: 5, contactFrame: 2));
        ArmClipFrame? boltRelease = HeldTimeline.ClipAt(doing, Hands.Left, clip, cadenceSeconds: 0.07f);
        Assert.NotNull(boltRelease);
        Assert.Equal(MotionPhase.Commit, boltRelease.Value.Phase);
        Assert.Equal(0.35f, boltRelease.Value.Time, 3);

        strikes.Step(0.01f);
        Assert.Equal(3, HeldTimeline.SpriteFrame(doing, Hands.Left, frameCount: 5, contactFrame: 2));
        ArmClipFrame? boltRecover = HeldTimeline.ClipAt(doing, Hands.Left, clip);
        Assert.NotNull(boltRecover);
        Assert.Equal(MotionPhase.Recovery, boltRecover.Value.Phase);
    });

    [Fact]
    public void Timeline_sampling_is_side_effect_free_and_allocates_nothing() => Memory.None(() =>
    {
        Doing doing = new();
        ArmClip clip = new("slash", new ClipMarks(0f, 0.3f, 0.5f, 1f));
        doing.Begin(new BlowTimes(0.20f, 0.10f, 0.30f), Hands.Right);
        doing.Step(0.10f);

        void Sample()
        {
            _ = HeldTimeline.TryPhaseTiming(doing, Hands.Right, out _, out _, out _);
            _ = HeldTimeline.ClipAt(doing, Hands.Right, clip, cadenceSeconds: 0.10f);
            _ = HeldTimeline.SpriteFrame(doing, Hands.Right, 5, 2);
        }

        Sample();
        float intoBefore = doing.Of(Hands.Right).Into;
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) Sample();
        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(intoBefore, doing.Of(Hands.Right).Into, 6);
        return bytesAfter - bytesBefore;
    });
}
