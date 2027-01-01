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

/// <summary>Whether whoever carries a crate really has it between their hands, over the real Engine and with the files that are shipped.</summary>
public sealed class HaulageTests(ITestOutputHelper says)
{
    private const float Second = 1 / 60f;

    [Fact]
    public void ACrateIsTakenUpWhereItLiesAndStaysLevelBetweenBothHands()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            Haulage what = Haulage.Of("beans -20")!;
            Spot crate = new("here", new(0, 0, -.5f), 0), there = crate with { Feet = crate.Feet - Vector3.UnitZ * 5 };
            bool failed = false;
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(who)!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                int[] joints = [.. ((string[])["hand_r", "hand_l", "foot_r", "foot_l", "pelvis", "head"]).Select(name => (int)AnimationJoints.IndexOf(all, name))];
                MotionBankHandFrame leftHand = bodies.HandFrameOf(who, false);
                Hauling hauls = default;
                Vector3 feet = Haulage.StandsAt(crate).Feet;
                (float jump, float tilt, float left, float slides, float body, float fastest, float hips) = (0, 0, 0, 0, 9, 0, 9);
                (float jumpAt, float leftAt, float bodyAt, float fastestAt, float slidesAt) = (0, 0, 0, 0, 0);
                Vector3[]? before = null;
                bool had = false, came = false;
                int changes = 0, talks = 0;
                float stood = 0;
                Vector3 middle = default;
                for (int step = 0; step < 60 * 26; step++)
                {
                    Spot to = Haulage.StandsAt(hauls.Stage == Hauls.Carries ? there : crate);
                    float far = Vector3.Distance(feet, to.Feet);
                    // On half the way somebody speaks to them. They stand there with it, listen and answer.
                    bool talk = hauls.Stage == Hauls.Carries && far < 2.5f && talks < 60 * 6;
                    if (talk) talks++;
                    if (hauls.Walks && step > 60 && !talk) feet = Vector3.Lerp(feet, to.Feet, far < 1e-4f ? 1 : MathF.Min(1, Haulage.Walks * Second / far));
                    stood = far < .02f ? stood + Second : 0;
                    hauls.Step(what.Load, !came, stood >= Haulage.Stands, false, Second);
                    came |= hauls.IsBusy;
                    bool lifts = hauls.Stage is Hauls.TakesUp or Hauls.PutsDown;
                    bodies.SeenFrom = feet;
                    bodies.Show(1, who, lifts ? Move.Lifts : talk ? talks < 60 * 3 ? Move.Talk : Move.Listen : Move.Idle, feet, 0, step * (double)Second, toGo: hauls.Walks && !talk ? far : 0, into: lifts ? Haulage.Along(hauls) : null);
                    if (hauls.Stage != Hauls.Nothing) bodies.Hauls(100, 1, what, hauls);
                    world.Publish();
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).Span;
                    Transform right = pose[joints[0]].World;
                    float when = lifts ? Haulage.Along(hauls) + (hauls.Stage == Hauls.PutsDown ? 10 : 0) : -step * Second;
                    Box box = bodies.HeldOf(1);
                    bool has = hauls.Has(what.Load);
                    Vector3 now = right.Translation + Vector3.Transform(box.Centre, right.Rotation);
                    if (has)
                    {
                        middle = now;
                        Quaternion turn = right.Rotation * bodies.HeldTurned(1);
                        tilt = MathF.Max(tilt, MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, turn).Y, -1, 1)));
                        (Vector3 fist, _) = Fist.Held(leftHand, pose[joints[1]].World.Translation, pose[joints[1]].World.Rotation);
                        // The left palm on the other side.
                        Vector3 its = Vector3.Transform(fist - now, Quaternion.Inverse(turn));
                        if (MathF.Abs(MathF.Abs(its.X) - what.Size.X / 2 - .02f) + new Vector2(its.Y - .07f, its.Z + (its.Z > 0 ? -.03f : .03f)).Length() is float off && off > left) (left, leftAt) = (off, when);
                        float near = Vector3.Dot(now - pose[joints[4]].World.Translation, -Vector3.UnitZ) - what.Size.Z / 2;
                        if (hauls.Stage == Hauls.Carries && near < body) (body, bodyAt) = (near, when);
                    }
                    if (has != had)
                    {
                        changes++;
                        Spot lies = hauls.Stage == Hauls.TakesUp ? crate : there;
                        if (Vector3.Distance(has ? now : middle, lies.Feet + Vector3.UnitY * (what.Size.Y / 2)) is float leap && leap > jump) (jump, jumpAt) = (leap, when);
                    }
                    had = has;
                    if (lifts) hips = MathF.Min(hips, pose[joints[4]].World.Translation.Y);
                    Vector3[] at = new Vector3[4];
                    for (int i = 0; i < 4; i++) at[i] = pose[joints[i]].World.Translation - (i < 2 ? feet : default);
                    if (before is not null)
                    {
                        for (int i = 0; i < 2; i++) if (Vector3.Distance(at[i], before[i]) / Second is float fast && fast > fastest) (fastest, fastestAt) = (fast, when);
                        // The last step may end while they begin to bend.
                        if (lifts && when is > .1f and < .9f or > 10.1f and < 10.86f) for (int i = 2; i < 4; i++) if (Vector3.Distance(at[i], before[i]) is float slid && slid > slides) (slides, slidesAt) = (slid, when);
                    }
                    before = at;
                }
                says.WriteLine($"{table.BodyOf(who),-12} jumps {jump * 1000:0} mm (at {jumpAt:0.00}), tilts {tilt * 57.3f:0.0} degrees, left hand off by {left * 1000:0} mm (at {leftAt:0.00}), {body * 100:0} cm before the hips (at {bodyAt:0.0}), hips down to {hips * 100:0} cm, feet slide {slides * 1000:0.0} mm in a step (at {slidesAt:0.00}), hands {fastest:0.0} m/s (at {fastestAt:0.00}), {hauls.Stage}");
                failed |= jump > .03f || tilt > .05f || left > .065f || body < .1f || slides > .004f || fastest > 3.2f || changes != 2 || hauls.Stage != Hauls.Nothing;
            }
            Assert.False(failed, "A crate jumps, tilts or leaves a hand.");
        });
    }
}
