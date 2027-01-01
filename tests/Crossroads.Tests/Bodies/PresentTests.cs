using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Presentation;
using RustyWorlds.Settling;
using RustyWorlds.Walking;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Bodily;

/// <summary>Whether what one gives another goes from hand to hand without a jump, and stays in a hand that has it, over the real Engine and with the files that are shipped.</summary>
public sealed class PresentTests(ITestOutputHelper says)
{
    private const float Second = 1 / 60f;
    private static readonly Present what = Present.Loaf;

    private const ulong AsLoaf = 1000;

    /// <summary>Where the middle of the loaf is that hangs on somebody's right hand in the last picture, and which way it points. It has to be this one's hand, and no other.</summary>
    private static (Vector3 Middle, Vector3 Along, Vector3 Wrist) Loaf(IEngineContext engine, BoxWorld world, Bodies bodies, ulong id, int hand, in MotionBankHandFrame rightHand)
    {
        (ulong by, string joint, Transform hangs) = Assert.NotNull(world.HangsOn(AsLoaf));
        Assert.Equal((id, "hand_r"), (by, joint));
        // What the hand closes about is in the loaf, and not beside it.
        Vector3 grip = Vector3.Abs(Vector3.Transform(Fist.Holds(rightHand, default).At - hangs.Translation, Quaternion.Inverse(hangs.Rotation)));
        Assert.True(grip.X <= hangs.Scale.X / 2 && grip.Y <= hangs.Scale.Y / 2 && grip.Z <= hangs.Scale.Z / 2, $"The hand is at {grip:0.000} in it.");
        Assert.Equal(what.Part.Size, hangs.Scale);
        Transform right = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(id)!, bodies.PlaceOf(id), true)).Span[hand].World;
        return (right.Translation + Vector3.Transform(hangs.Translation, right.Rotation), Vector3.Transform(Vector3.UnitX, right.Rotation * hangs.Rotation), right.Translation);
    }

    [Fact]
    public void ItGoesFromHandToHandWhereItIsWhoeverTheTwoAre()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            string[] people = [.. table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First())];
            int[] hands = new int[people.Length], left = new int[people.Length], right = new int[people.Length];
            for (int i = 0; i < people.Length; i++)
            {
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(people[i])!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                (hands[i], left[i], right[i]) = ((int)AnimationJoints.IndexOf(all, "hand_r"), (int)AnimationJoints.IndexOf(all, "foot_l"), (int)AnimationJoints.IndexOf(all, "foot_r"));
            }
            bool failed = false;
            // Everybody gives it to everybody else once, over all of them.
            for (int a = 0; a < people.Length; a++)
            {
                int b = (a + 1) % people.Length;
                ulong one = (ulong)a * 10 + 1, other = one + 1;
                (Spot giver, Spot taker) = what.Gift.Stand("here", default, 1.2f);
                Giving two = default;
                bool isTakers = false;
                (float leap, float turned, float fastest, float slides) = (0, 0, 0, 0);
                (Vector3 Middle, Vector3 Along, Vector3 Wrist)? was = null;
                Vector3[]? stood = null;
                for (int step = 0; step < 60 * 6; step++)
                {
                    isTakers |= two.Step(what.Gift, !isTakers && step > 60, true, true, false, Second);
                    float into = (two.Stage == Gives.Reaches ? two.Into : 1 + two.Into) / 2;
                    Shows(one, people[a], giver, Move.Gives, !isTakers);
                    Shows(other, people[b], taker, Move.Takes, isTakers);
                    world.Publish();
                    int holderIdx = isTakers ? b : a;
                    var now = Loaf(engine, world, bodies, isTakers ? other : one, hands[holderIdx], bodies.HandFrameOf(people[holderIdx], true));
                    if (was is var (middle, along, _))
                    {
                        float far = Vector3.Distance(now.Middle, middle);
                        // It is drawn by the other from this picture on. The two hold it by its two ends, so it points the other way.
                        if (two is { Stage: Gives.DrawsBack, Into: 0 }) (leap, turned) = (far, MathF.Acos(MathF.Min(1, MathF.Abs(Vector3.Dot(now.Along, along)))));
                        else fastest = MathF.Max(fastest, far / Second);
                    }
                    was = now;
                    Vector3[] feet = [Foot(one, left[a]), Foot(one, right[a]), Foot(other, left[b]), Foot(other, right[b])];
                    if (two.IsBusy && stood is not null) for (int i = 0; i < 4; i++) slides = MathF.Max(slides, Vector3.Distance(feet[i], stood[i]));
                    stood = feet;

                    void Shows(ulong id, string who, in Spot at, Move does, bool has)
                    {
                        bodies.Show(id, who, two.IsBusy ? does : Move.Idle, at.Feet, at.Yaw, step * (double)Second, null, 0, two.IsBusy ? into : null);
                        if (two.IsBusy || has) bodies.Handles(AsLoaf, id, what, new(two.IsBusy ? does : null, two.IsBusy ? into : 0, has));
                    }
                }
                says.WriteLine($"{people[a],-10} to {people[b],-10} jumps {leap * 1000:0} mm and turns {turned * 57.3f:0} degrees when it goes over, is {fastest:0.0} m/s fast at most, feet slide {slides * 1000:0.0} mm a picture");
                failed |= !isTakers || leap > .005f || turned > .2f || fastest > 3 || slides > .002f;

                Vector3 Foot(ulong id, int joint) => engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(id)!, bodies.PlaceOf(id), true)).Span[joint].World.Translation;
            }
            Assert.False(failed, "It jumps, or somebody slides.");
        });
    }

    [Fact]
    public void AHandStaysWhereItCarriesItWhetherOneWalksTurnsOrStands()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            bool failed = false;
            ulong id = 0;
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                id++;
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(who)!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                (int hand, int hips) = ((int)AnimationJoints.IndexOf(all, "hand_r"), (int)AnimationJoints.IndexOf(all, "pelvis"));
                MotionBankHandFrame rightHand = bodies.HandFrameOf(who, true);
                (Vector3 least, Vector3 most) = (new(9), new(-9));
                Vector3 feet = default;
                float yaw = 0;
                for (int step = 0; step < 60 * 9; step++)
                {
                    // They stand, walk, turn round on their way, and stand again.
                    float time = step * Second;
                    if (time is > 3 and < 4) yaw += MathF.PI / 2 * Second;
                    if (time is > 1.5f and < 7) feet += Facing.Forward(yaw) * (1.4f * Second);
                    bodies.SeenFrom = feet;
                    bodies.Show(id, who, Move.Idle, feet, yaw, step * (double)Second);
                    bodies.Handles(AsLoaf, id, what, new(null, 0, true));
                    world.Publish();
                    if (step < 30) continue;
                    // They ease in and out of a walk, so it is measured from the middle of their body and not from where the game has them.
                    Vector3 body = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(id)!, bodies.PlaceOf(id), true)).Span[hips].World.Translation with { Y = 0 };
                    Vector3 at = Vector3.Transform(Loaf(engine, world, bodies, id, hand, rightHand).Middle - body, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
                    (least, most) = (Vector3.Min(least, at), Vector3.Max(most, at));
                }
                Vector3 about = most - least;
                says.WriteLine($"{who,-10} has it between {least:0.00} and {most:0.00}, {about * 100:0.0} cm");
                failed |= about.X > .2f || about.Y > .12f || about.Z > .2f || -most.Z < .12f;
            }
            Assert.False(failed, "It doesn't stay before them.");
        });
    }
}
