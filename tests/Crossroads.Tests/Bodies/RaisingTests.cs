using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Settling;
using RustyWorlds.Walking;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Bodily;

/// <summary>How somebody is pulled up from the ground by another, over the real Engine and with the files that are shipped.</summary>
public sealed class RaisingTests(ITestOutputHelper says)
{
    private const float Second = 1 / 60f;
    private static readonly string[] names = ["pelvis", "head", "ball_l", "ball_r", "foot_l", "foot_r", "calf_l", "calf_r", "neck_01", "lowerarm_l", "lowerarm_r", "hand_l", "hand_r"];

    [Fact]
    public void TheirHandsMeetAndNobodyJumpsWhoeverTheTwoAre()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            string[] people = [.. table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First())];
            int[][] joints = [.. people.Select(who =>
            {
                using ContentReference file = engine.Content.OpenReference(new(table.Bodies[table.BodyOf(who)!].Model));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                return names.Select(name => (int)AnimationJoints.IndexOf(all, name)).ToArray();
            })];
            bool failed = false;
            for (int pair = 0; pair < people.Length * 2; pair++)
            {
                // The one who lies there has the feet to -Z, and the other stands there.
                (int a, int b) = (pair % people.Length, (pair * 3 + 1) % people.Length);
                (ulong rises, ulong pulls) = ((ulong)pair * 2 + 1, (ulong)pair * 2 + 2);
                Vector3 feet = default;
                (Vector3 stands, float turned) = Raising.Pulls(feet, 0);
                float heads = 9;
                (float apart, float when, float most, string at, float lowest, string low, float slides) = (0, 0, 0, "", 9, "", 0);
                Vector3[]? before = null;
                for (int step = 0; step < 60 * 8; step++)
                {
                    float now = step * Second, since = now - 1;
                    Settled lies = default;
                    lies.Put(since < 0 ? Settles.In : Settles.GetsOut, MathF.Max(0, since) / Raising.Up);
                    if (since < Raising.Up) bodies.Show(rises, people[a], new Bedded(feet, 0, lies) { IsGround = true }, feet, now);
                    else bodies.Show(rises, people[a], Move.Stand, feet, 0, now, null, 0);
                    bool helps = since is >= 0 and < Raising.Over;
                    bodies.Show(pulls, people[b], helps ? Move.PullsUp : Move.Stand, stands, turned, now, null, 0, helps ? since / Raising.Over : null);
                    if (helps && since < Raising.Up) bodies.Clasp(pulls, rises, since);
                    world.Publish();
                    Vector3[] all = [.. Of(rises, joints[a]), .. Of(pulls, joints[b])];
                    heads = MathF.Min(heads, Vector3.Distance(all[1], all[names.Length + 1]));
                    if (since is > Raising.Meet and < Raising.LetGo && Vector3.Distance(all[names.Length - 1], all[^1]) is var far && far > apart) (apart, when) = (far, since);
                    for (int i = 0; i < all.Length; i++)
                    {
                        string which = $"{(i < names.Length ? "" : "the other's ")}{names[i % names.Length]} at {since:0.00}";
                        if (all[i].Y < lowest) (lowest, low) = (all[i].Y, which);
                        if (before is null) continue;
                        if (Vector3.Distance(all[i], before[i]) is var leaps && leaps > most) (most, at) = (leaps, which);
                        // Both feet of the one who pulls, and those of the other once they are under them.
                        if (names[i % names.Length].StartsWith("ball") && (i >= names.Length || since > 1.4f)) slides = MathF.Max(slides, Vector3.Distance(all[i] with { Y = 0 }, before[i] with { Y = 0 }));
                    }
                    before = all;
                }
                says.WriteLine($"cost {people[b],-8} pulls {people[a],-8}: wrists {apart * 100:0.0} cm apart at {when:0.00}, heads {heads * 100:0} cm apart, jumps {most * 1000:0} mm ({at}), lowest {lowest * 100:0.0} cm ({low}), feet slide {slides * 1000:0.0} mm");
                failed |= heads < .3f || apart > .21f || most > .07f || lowest < -.035f || slides > .012f;
            }
            Assert.False(failed, "Their hands don't meet, or somebody jumps.");

            Vector3[] Of(ulong id, int[] which)
            {
                ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(id)!, bodies.PlaceOf(id), true)).Span;
                Vector3[] at = new Vector3[which.Length];
                for (int i = 0; i < at.Length; i++) at[i] = pose[which[i]].World.Translation;
                return at;
            }
        });
    }
}
