using RustyWorlds.Settling;

namespace RustyWorlds.Tests.Settling;

/// <summary>When somebody blinks, moves their mouth and has their eyes shut.</summary>
public sealed class FaceTests
{
    private const float Second = 1 / 60f;

    [Fact]
    public void Everybody_blinks_every_few_seconds_and_never_all_at_once()
    {
        int most = 0;
        int[] blinks = new int[20];
        double[] last = new double[20];
        (double shortest, double longest) = (99, 0);
        Face[] faces = new Face[20];
        bool[] had = new bool[20];
        for (int step = 0; step < 60 * 300; step++)
        {
            int shut = 0;
            for (int i = 0; i < faces.Length; i++)
            {
                double now = 1e6 + step * (double)Second;
                faces[i].Step((ulong)i, now, false, false, Second);
                Assert.Equal((0, 0), (faces[i].Open, faces[i].Round));
                bool isShut = faces[i].Shut > .9f;
                if (isShut) shut++;
                if (isShut && !had[i])
                {
                    if (blinks[i]++ > 0) (shortest, longest) = (Math.Min(shortest, now - last[i]), Math.Max(longest, now - last[i]));
                    last[i] = now;
                }
                had[i] = isShut;
            }
            most = Math.Max(most, shut);
        }
        Assert.All(blinks, many => Assert.InRange(many, 60, 130));
        Assert.InRange(shortest, .3, .5);
        Assert.InRange(longest, 4, 8);
        Assert.InRange(most, 1, 7);
    }

    [Fact]
    public void A_blink_is_short_and_shuts_the_eyes_quite()
    {
        Face face = default;
        (int shuts, int steps, float most) = (0, 0, 0);
        for (int step = 0; step < 60 * 600; step++)
        {
            face.Step(7, step * (double)Second, false, false, Second);
            most = MathF.Max(most, face.Shut);
            if (face.Shut > .02f) steps++;
            else if (steps > 0)
            {
                Assert.InRange(steps * Second, .15f, .35f);
                (shuts, steps) = (shuts + 1, 0);
            }
        }
        Assert.True(shuts > 100);
        Assert.InRange(most, .99f, 1);
    }

    [Fact]
    public void Whoever_speaks_moves_their_mouth_with_rests_and_without_a_jump()
    {
        Face face = default;
        (float jump, int opens, int rests, int still, float most, float round) = (0, 0, 0, 0, 0, 0);
        bool open = false;
        (float Open, float Round) before = default;
        for (int step = 0; step < 60 * 60; step++)
        {
            face.Step(3, step * (double)Second, false, true, Second);
            jump = MathF.Max(jump, MathF.Max(MathF.Abs(face.Open - before.Open), MathF.Abs(face.Round - before.Round)));
            before = (face.Open, face.Round);
            float wide = MathF.Max(face.Open, face.Round);
            (most, round) = (MathF.Max(most, face.Open), MathF.Max(round, face.Round));
            Assert.True(MathF.Min(face.Open, face.Round) < .5f);
            if (wide > .3f && !open) opens++;
            open = wide > .3f || open && wide > .2f;
            still = wide < .02f ? still + 1 : 0;
            if (still == 9) rests++;
        }
        Assert.InRange(opens, 150, 290);
        Assert.InRange(rests, 15, 40);
        Assert.True(most > .8f && round > .7f, $"It opens by {most} and is round by {round}.");
        Assert.True(jump < .25f, $"It jumps by {jump}.");
        // They end what they say.
        for (int step = 0; step < 10; step++) face.Step(3, 60 + step * (double)Second, false, false, Second);
        Assert.Equal((0, 0), (face.Open, face.Round));
    }

    [Fact]
    public void Whoever_sleeps_has_their_eyes_shut_and_says_nothing()
    {
        Face face = default;
        double now = 0;
        void Go(float seconds, bool asleep, Action<Face>? sees = null)
        {
            for (float t = 0; t < seconds; t += Second)
            {
                face.Step(5, now += Second, asleep, true, Second);
                sees?.Invoke(face);
            }
        }

        // They fall shut and don't snap shut.
        Go(.3f, true);
        Assert.InRange(face.Shut, .01f, .99f);
        Go(1.5f, true);
        Go(60, true, its => Assert.Equal((1, 0, 0), (its.Shut, its.Open, its.Round)));
        Go(2, false);
        float least = 1;
        Go(5, false, its => least = MathF.Min(least, its.Shut));
        Assert.Equal(0, least);

        // Whoever wasn't seen for an hour is asleep at once.
        face = default;
        face.Step(5, now, true, false, 3600);
        Assert.Equal(1, face.Shut);
    }

    [Fact]
    public void Nothing_is_made_anew_for_a_face()
    {
        Face[] faces = new Face[200];
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 100; step++)
            for (int i = 0; i < faces.Length; i++) faces[i].Step((ulong)i, step * .05, i % 3 == 0, i % 2 == 0, .05f);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
