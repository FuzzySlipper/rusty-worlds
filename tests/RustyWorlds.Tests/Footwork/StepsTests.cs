using System.Numerics;
using RustyWorlds.Footwork;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Footwork;

public sealed class StepsTests
{
    private const float Second = 1 / 60f;

    /// <summary>Walks somebody by a rule, and says how far a foot moved while it was down, how far one that is down was ever from the body as it is seen, and how many steps were taken.</summary>
    private static (float Drift, float Farthest, int Taken, Steps Steps) Walk(int steps, Func<float, (Vector3 At, float Yaw, float? ToGo)> where, float second = Second)
    {
        Steps feet = new(Stride.Usual, new());
        (Vector3 at, float yaw, _) = where(0);
        feet.Appear(at, yaw);
        (float drift, float farthest, int taken) = (0, 0, 0);
        for (int i = 1; i <= steps; i++)
        {
            (Foot left, Foot right) = (feet.Of(0), feet.Of(1));
            (at, yaw, float? toGo) = where(i * second);
            feet.Step(at, yaw, second, toGo);
            for (int side = 0; side < 2; side++)
            {
                (Foot before, Foot now) = (side == 0 ? left : right, feet.Of(side));
                if (before.Down && now.Down) drift = MathF.Max(drift, Vector3.Distance(before.Sole.At, now.Sole.At));
                if (before.Down && !now.Down) taken++;
                if (now.Down) farthest = MathF.Max(farthest, Vector3.Distance(now.Sole.At, feet.Feet));
            }
            Assert.True(feet.Of(0).Down || feet.Of(1).Down, "Both feet are in the air.");
        }
        return (drift, farthest, taken, feet);
    }

    private static Vector3 North(float far) => new(0, 0, -far);

    [Theory]
    [InlineData(.4f, .3f), InlineData(.9f, .5f), InlineData(1.4f, .65f), InlineData(2.4f, .85f)]
    public void AFootThatIsDownStaysWhereItIsAndIsNotLeftBehind(float speed, float most)
    {
        (float drift, float farthest, int taken, _) = Walk(600, t => (North(speed * t), 0, null));
        Assert.Equal(0, drift);
        Assert.InRange(farthest, .1f, most);
        Assert.InRange(taken, 12, 32);
    }

    [Theory, InlineData(2.4f), InlineData(3), InlineData(4)]
    public void WhoeverIsFastTakesMoreStepsAndNotEverLongerOnes(float speed)
    {
        (_, float farthest, int taken, _) = Walk(600, t => (North(speed * t), 0, null));
        Assert.InRange(farthest, .1f, .8f);
        Assert.InRange(taken, 5 * speed, 14 * speed);
    }

    [Fact]
    public void WhoeverStopsBringsTheirFeetTogetherAndThenStands()
    {
        // They stop from one step to the next, as people do who walk to a place by themselves.
        (float drift, _, _, Steps feet) = Walk(420, t => (North(MathF.Min(3, 1.4f * t)), 0, MathF.Max(0, 3 - 1.4f * t)));
        Assert.Equal(0, drift);
        Assert.True(feet.Planted);
        Assert.Equal(0, feet.Walks, .01f);
        for (int side = 0; side < 2; side++) Assert.InRange(Vector3.Distance(Stride.Usual.Stands[side].Under(North(3), 0).At, feet.Of(side).Sole.At), 0, .0121f);
    }

    [Fact]
    public void WhoeverKnowsWhereTheyStopTakesNoStepBack()
    {
        float Beyond(bool knows)
        {
            Steps feet = new(Stride.Usual, new());
            feet.Appear(default, 0);
            float most = 0;
            for (int i = 1; i <= 420; i++)
            {
                float far = MathF.Min(3, 1.4f * i * Second);
                feet.Step(North(far), 0, Second, knows ? 3 - far : null);
                for (int side = 0; side < 2; side++) if (feet.Of(side).Down) most = MathF.Max(most, -feet.Of(side).Sole.At.Z - 3);
            }
            return most;
        }
        Assert.InRange(Beyond(knows: true), -.1f, .06f);
        Assert.True(Beyond(knows: false) > Beyond(knows: true));
    }

    [Fact]
    public void WhoeverIsTurnedAtOnceComesRoundOnTheirFeet()
    {
        (float drift, float farthest, int taken, Steps feet) = Walk(240, t => (default, t < .1f ? 0 : MathF.PI * .9f, null));
        Assert.Equal(0, drift);
        Assert.InRange(farthest, .1f, .3f);
        Assert.InRange(taken, 3, 9);
        Assert.True(feet.Planted);
        Assert.Equal(MathF.PI * .9f, feet.Yaw, .001f);
    }

    [Fact]
    public void WhoeverGoesRoundOthersKeepsTheirFeetDown()
    {
        (float drift, float farthest, _, _) = Walk(900, t =>
        {
            Vector3 at = new(.5f * MathF.Sin(t * 1.3f), 0, -1.2f * t), on = new(.65f * MathF.Cos(t * 1.3f), 0, -1.2f);
            return (at, Facing.Yaw(on), null);
        });
        Assert.Equal(0, drift);
        Assert.InRange(farthest, .1f, .65f);
    }

    [Fact]
    public void WhoeverIsPutSomewhereElseStandsThere()
    {
        Steps feet = new(Stride.Usual, new());
        feet.Appear(default, 0);
        feet.Step(new(20, 3, 0), 1, Second);
        Assert.True(feet.Planted);
        Assert.Equal(1, feet.Yaw);
        Assert.InRange(Vector3.Distance(feet.Of(0).Sole.At, new(20, 3, 0)), 0, .2f);
    }

    [Fact]
    public void WhenTheOriginMovesTheyWalkOnAsIfNothingHadHappened()
    {
        Vector3 by = new(64, 0, -64);
        Steps stays = new(Stride.Usual, new()), goes = new(Stride.Usual, new());
        for (int i = 0; i < 240; i++)
        {
            Vector3 at = North(1.4f * i * Second);
            if (i == 131) goes.MoveOrigin(by);
            stays.Step(at, 0, Second);
            goes.Step(i < 131 ? at : at + by, 0, Second);
            Vector3 off = i < 131 ? default : by;
            Assert.Equal(0, Vector3.Distance(stays.Feet + off, goes.Feet), .001f);
            Assert.Equal(stays.Phase, goes.Phase, .001f);
            for (int side = 0; side < 2; side++)
            {
                Assert.Equal(stays.Of(side).Down, goes.Of(side).Down);
                Assert.Equal(0, Vector3.Distance(stays.Of(side).Sole.At + off, goes.Of(side).Sole.At), .001f);
            }
        }
    }

    [Fact]
    public void UphillEachFootIsPutAtTheHeightTheBodyWillHave()
    {
        const float Slope = .25f;
        Steps feet = new(Stride.Usual, new());
        feet.Appear(default, 0);
        for (int i = 1; i <= 600; i++)
        {
            float far = 1.3f * i * Second;
            feet.Step(new(0, far * Slope, -far), 0, Second);
            if (i < 120) continue;
            for (int side = 0; side < 2; side++)
                if (feet.Of(side) is { Down: true, Sole.At: var at }) Assert.InRange(at.Y - -at.Z * Slope, -.025f, .025f);
        }
    }

    [Fact]
    public void TheyComeOutTheSameInPicturesOfAnyLength()
    {
        Steps Walked(float second) => Walk((int)MathF.Round(5 / second), t => (North(MathF.Min(4, 1.4f * t)), 0, MathF.Max(0, 4 - 1.4f * t)), second).Steps;
        (Steps often, Steps seldom) = (Walked(1 / 60f), Walked(1 / 10f));
        Assert.True(often.Planted && seldom.Planted);
        for (int side = 0; side < 2; side++) Assert.InRange(Vector3.Distance(often.Of(side).Sole.At, seldom.Of(side).Sole.At), 0, .03f);
    }

    [Fact]
    public void ItMakesNoGarbage()
    {
        Steps[] all = [.. Enumerable.Range(0, 100).Select(_ => new Steps(Stride.Usual, new()))];
        long least = long.MaxValue;
        for (int step = 0; step < 90; step++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < all.Length; i++) all[i].Step(new(i, 0, -step * .02f), step * .01f, Second);
            if (step > 10) least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }

    [Fact]
    public void WhoeverSetsOffAtOnceIsSeenToGatherSpeedAndIsSoonWhereTheyAre()
    {
        Steps feet = new(Stride.Usual, new());
        feet.Appear(default, 0);
        (float most, float before, float fastest) = (0, 0, 0);
        for (int i = 1; i <= 60 * 6; i++)
        {
            float far = MathF.Min(1.4f * i * Second, 6);
            feet.Step(North(far), 0, Second, 6 - far);
            float behind = far + feet.Feet.Z, gets = -feet.Feet.Z - before;
            Assert.InRange(behind, -.0005f, .4001f);
            most = MathF.Max(most, behind);
            fastest = MathF.Max(fastest, gets / Second);
            if (i is 60 * 3) Assert.InRange(behind, 0, .06f);
            before = -feet.Feet.Z;
        }
        Assert.InRange(most, .1f, .4f);
        Assert.InRange(fastest, 1.4f, 2);
        Assert.Equal(-6, feet.Feet.Z, .001f);
        Assert.True(feet.Planted);
    }

    [Fact]
    public void ABodyThatMustntTrailIsAlwaysWhereTheGameHasIt()
    {
        Steps feet = new(Stride.Usual, new(Gathers: null));
        feet.Appear(default, 0);
        for (int i = 1; i <= 120; i++)
        {
            feet.Step(North(1.4f * i * Second), 0, Second);
            Assert.InRange(Vector3.Distance(North(1.4f * i * Second), feet.Feet), 0, .0001f);
        }
    }

    [Theory, InlineData(.2f), InlineData(-.2f)]
    public void OverASillTheBodyRisesSoftlyAndEachFootIsPutOnTheFloor(float high)
    {
        Steps feet = new(Stride.Usual, new());
        feet.Appear(default, 0);
        float before = 0;
        for (int i = 1; i <= 240; i++)
        {
            float far = 1.4f * i * Second, floor = far > 2 ? high : 0;
            feet.Step(new(0, floor, -far), 0, Second);
            Assert.InRange(MathF.Abs(feet.Feet.Y - before), 0, .04f);
            before = feet.Feet.Y;
            for (int side = 0; side < 2; side++)
                if (feet.Of(side) is { Down: true, Sole.At.Y: var at }) Assert.True(MathF.Abs(at) < .005f || MathF.Abs(at - high) < .005f, $"A foot stands at {at:0.000} m.");
        }
        Assert.Equal(high, before, .001f);
    }

    /// <summary>A run of 2.4 metres in .72 seconds, whose clip begins somewhere else than the walk's.</summary>
    private static readonly Stride usualRun = new(2.4f, .72f, new(.4f, .9f), new(.05f, .55f), Stride.Usual.Stands, Stride.Usual.Walks);

    private static Steps Runner(float speed, float seconds = 3)
    {
        Steps feet = new(Stride.Usual, new(), usualRun);
        feet.Appear(default, 0);
        Goes(feet, _ => speed, seconds);
        return feet;
    }

    /// <summary>Goes on at a speed that changes.</summary>
    private static void Goes(Steps feet, Func<float, float> speed, float seconds, Action? each = null)
    {
        Vector3 at = feet.Feet;
        for (int i = 1; i <= seconds / Second; i++)
        {
            at += North(speed(i * Second) * Second);
            feet.Step(at, 0, Second);
            each?.Invoke();
        }
    }

    [Theory, InlineData(1.4f, 0), InlineData(2, 0), InlineData(2.6f, 1), InlineData(3.5f, 1), InlineData(5, 1)]
    public void WhoeverIsFastEnoughRuns(float speed, float runs) => Assert.Equal(runs, Runner(speed).Runs);

    [Fact]
    public void WhoeverHasNoRunNeverRuns()
    {
        Steps feet = new(Stride.Usual, new());
        feet.Appear(default, 0);
        Goes(feet, _ => 4, 3);
        Assert.Equal(0, feet.Runs);
    }

    [Theory, InlineData(1.8f), InlineData(3)]
    public void NobodyChangesBackAndForthBetweenWalkingAndRunning(float before)
    {
        // As fast as where the one becomes the other, now a little more and now a little less.
        Steps feet = Runner(before);
        float was = feet.Runs;
        Goes(feet, t => 2.03f + .1f * MathF.Sin(t * 9), 10, () => Assert.Equal(was, feet.Runs));
    }

    [Theory]
    [InlineData(1, 3, 4)]
    [InlineData(1, 1.95f, 1.95f)]
    [InlineData(1.2f, 2, 2)]
    [InlineData(1.2f, 1.95f, 1.95f)]
    [InlineData(.8f, 2, 5)]
    public void ARunGoesOnJustAsFarAsTheBodyDoes(float large, float slow, float fast)
    {
        // The clip has the feet then, so one that goes on faster than the body slides them backwards. Whoever slows down to between the two speeds still runs.
        Stride run = usualRun.Scaled(large);
        Steps feet = new(Stride.Usual.Scaled(large), new(), run);
        feet.Appear(default, 0);
        Goes(feet, _ => 3, 2);
        Goes(feet, t => 3 + (slow - 3) * MathF.Min(1, t), 2);
        Assert.Equal(1, feet.Runs);
        (float phase, float from, float turns) = (feet.RunPhase, feet.Feet.Z, 0);
        Goes(feet, t => slow + (fast - slow) * t / 2, 2, () => (turns, phase) = (turns + (feet.RunPhase - phase + 1) % 1, feet.RunPhase));
        Assert.Equal(1, feet.Runs);
        Assert.Equal((from - feet.Feet.Z) / run.Far, turns, .01f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.2f)]
    public void WhoeverFallsBackIntoAWalkTakesNoFasterStepsForIt(float large)
    {
        Steps feet = new(Stride.Usual.Scaled(large), new(), usualRun.Scaled(large));
        feet.Appear(default, 0);
        Goes(feet, _ => 3, 2);
        (float phase, float most) = (feet.Phase, 0);
        Goes(feet, t => MathF.Max(1.6f, 3 - 2 * t), 3, () => (most, phase) = (MathF.Max(most, ((feet.Phase - phase + 1) % 1) / Second), feet.Phase));
        Assert.Equal(0, feet.Runs);
        Assert.InRange(most, 0, 1.45f / Stride.Usual.Seconds);
    }

    [Fact]
    public void WhoeverStopsDeadInARunPutsTheirFeetDown()
    {
        Steps steps = Runner(3.5f);
        Vector3 at = steps.Feet;
        for (int step = 0; step < 120; step++)
        {
            steps.Step(at, 0, 1 / 60f);
            for (int side = 0; side < 2; side++) Assert.True(float.IsFinite(steps.Of(side).Sole.At.Length() + steps.Of(side).Lift + steps.Of(side).Roll), $"A foot is nowhere after {step} pictures.");
        }
        Assert.Equal(0, steps.Runs);
        for (int side = 0; side < 2; side++)
        {
            Assert.True(steps.Of(side).Down);
            Assert.InRange(Vector3.Distance(steps.Of(side).Sole.At, steps.Feet), 0, .3f);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void WhoeverStopsDeadInARunSoonHasBothFeetUnderThem(float fast)
    {
        // A foot on its way in a run is meant to land far ahead. Whoever stops then doesn't stand with that leg stretched out.
        for (int later = 0; later < 45; later++)
        {
            Steps steps = Runner(fast);
            Vector3 at = steps.Feet;
            for (int step = 0; step < later; step++) steps.Step(at += Facing.Forward(0) * fast / 60, 0, 1 / 60f);
            for (int step = 0; step < 90; step++)
            {
                steps.Step(at, 0, 1 / 60f);
                if (step > 30) for (int side = 0; side < 2; side++) Assert.True(Vector3.Distance(steps.Of(side).Sole.At, steps.Feet) < .4f, $"Stopped {later} pictures later, and after {step} more foot {side} is {Vector3.Distance(steps.Of(side).Sole.At, steps.Feet):0.00} m off.");
            }
        }
    }

    [Fact]
    public void WhoeverStopsDeadInARunWithWideStanceBringsTrailingFootBackPromptly()
    {
        // Wide-stance rigs whose walk mid-stance sits slightly behind rest hips (e.g. ue5-core-82 tall-man)
        // must still hurry a trailing foot home if it lifts right as the run blend reaches zero.
        Stride walk = new(
            1.393f,
            1.1f,
            new(.818f, .333f),
            new(.242f, .727f),
            new(new(new(-.186f, 0, -.011f), 0), new(new(.187f, 0, -.011f), 0)),
            new(new(new(-.074f, 0, .108f), 0), new(new(.073f, 0, .115f), 0)));
        Stride run = new(
            2.103f,
            .467f,
            new(.729f, .250f),
            new(.396f, .896f),
            walk.Stands,
            walk.Walks);
        for (int later = 0; later < 45; later++)
        {
            Steps steps = new(walk, new(), run);
            steps.Appear(default, 0);
            Goes(steps, _ => 4f, 2);
            Vector3 at = steps.Feet;
            for (int step = 0; step < later; step++) steps.Step(at += Facing.Forward(0) * 4f / 60, 0, 1 / 60f);
            for (int step = 0; step < 90; step++)
            {
                steps.Step(at, 0, 1 / 60f);
                if (step > 30)
                    for (int side = 0; side < 2; side++)
                        Assert.True(Vector3.Distance(steps.Of(side).Sole.At, steps.Feet) < .35f,
                            $"Stopped {later} pictures later, and after {step} more foot {side} is {Vector3.Distance(steps.Of(side).Sole.At, steps.Feet):0.00} m off.");
            }
        }
    }

    [Fact]
    public void ALargerBodyTakesLongerStepsAndNotMore()
    {
        Stride large = Stride.Usual.Scaled(1.2f);
        Assert.Equal(Stride.Usual.Far * 1.2f, large.Far, 4);
        Assert.Equal(Stride.Usual.Seconds, large.Seconds);
        Assert.Equal(Stride.Usual.Walks.Left.At.X * 1.2f, large.Walks.Left.At.X, 4);
        Assert.Equal(Stride.Usual.Walks.Left.Yaw, large.Walks.Left.Yaw);
    }

    [Fact]
    public void TheSameFootIsOnItsWayInTheWalkAndInTheRun()
    {
        Steps feet = Runner(3);
        int seen = 0;
        Goes(feet, _ => 3, 3, () =>
        {
            // The middle of the left foot's way: .87 to .33 in the walk, .4 to .05 in the run.
            if (MathF.Abs(MathF.IEEERemainder(feet.Phase - .1f, 1)) > .02f) return;
            seen++;
            Assert.Equal(0, MathF.IEEERemainder(feet.RunPhase - .725f, 1), .04f);
            Assert.False(feet.Of(0).Down);
            Assert.True(feet.Of(1).Down);
        });
        Assert.InRange(seen, 3, 30);
    }

    [Fact]
    public void WhoeverWalksAgainAfterARunHasTheirFeetUnderThem()
    {
        Steps feet = Runner(3.5f);
        Goes(feet, t => MathF.Max(1.4f, 3.5f - 2.5f * t), 4, () =>
        {
            if (feet.Runs > .5f) return;
            for (int side = 0; side < 2; side++) Assert.InRange(Vector3.Distance(feet.Of(side).Sole.At, feet.Feet), 0, .9f);
        });
        Assert.Equal(0, feet.Runs);
        Goes(feet, _ => 0, 2);
        Assert.True(feet.Planted);
    }
}
