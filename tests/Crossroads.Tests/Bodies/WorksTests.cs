using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Motion;
using RustyWorlds.Presentation;
using RustyWorlds.Settling;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Bodily;

/// <summary>What people at work have in their hands touches what they work on and goes through nothing, over the real Engine and with the files that are shipped.</summary>
public sealed class WorksTests(ITestOutputHelper says)
{
    private const float Second = 1 / 60f;

    /// <summary>A box as it stands in the world.</summary>
    private readonly record struct Piece(Vector3 At, Quaternion Turned, Vector3 Size)
    {
        /// <summary>Points all over it, the corners among them.</summary>
        internal IEnumerable<Vector3> Points()
        {
            for (int i = 0; i <= 8; i++)
                foreach (float y in (float[])[-.5f, .5f])
                    foreach (float z in (float[])[-.5f, .5f]) yield return At + Vector3.Transform(new Vector3(i / 8f - .5f, y, z) * Size, Turned);
        }
    }

    [Fact]
    public void TheSmithsHammerMeetsTheIronAndNothingElse()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            Station anvil = Station.Of("anvil")!;
            bool failed = false;
            // As the smithy has it: he looks to -Z, and its middle is 80 cm ahead of him.
            (Vector3 least, Vector3 most) = (new(-.2f, 0, -1.05f), new(.2f, .8f, -.55f));
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(who)!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                (int right, int left, int head) = ((int)AnimationJoints.IndexOf(all, "hand_r"), (int)AnimationJoints.IndexOf(all, "hand_l"), (int)AnimationJoints.IndexOf(all, "head"));
                MotionBankHandFrame rightHand = bodies.HandFrameOf(who, true), leftHand = bodies.HandFrameOf(who, false);
                AtWork works = default;
                works.Put(true);
                Vector3[]? before = null;
                (float misses, float inside, float skull, float fastest, int blows) = (0, 0, 9, 0, 0);
                float skullAt = 0, insideAt = 0, fastestAt = 0, was = 0, missed = 0, falls = 0, high = 0, hits = 99;
                string what = "";
                for (int step = 0; step < 60 * 24; step++)
                {
                    works.Step(anvil.Work, true, true, step is > 60 * 14 and < 60 * 18, 7, Second);
                    (Move Does, float Into)? shows = anvil.Shows(works);
                    bodies.SeenFrom = default;
                    bodies.Show(1, who, shows?.Does ?? Move.Idle, default, 0, step * (double)Second, toGo: 0, into: shows?.Into);
                    bodies.Works(100, 1, anvil, works, default, 0);
                    world.Publish();
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).Span;
                    Piece[] hammer = Held(anvil.Tools[0].Parts, rightHand, pose[right].World), tongs = Held(anvil.Tools[1].Parts, leftHand, pose[left].World);
                    if (step < 30) continue;
                    bool hammers = shows is { Does: Move.Hammers };
                    // The lower end of the hammer's head, and the top of the iron. It hits between two pictures, so the nearer one counts, and the last blow before a rest has no second.
                    float low = hammer[1].Points().Min(point => point.Y), top = tongs[2].Points().Max(point => point.Y);
                    float miss = MathF.Max(MathF.Abs(low - top), ((hammer[1].At - tongs[2].At) with { Y = 0 }).Length() - .05f);
                    if (hammers && was > .9f && works.Into < .1f)
                    {
                        blows++;
                        misses = MathF.Max(misses, MathF.Min(miss, missed));
                        hits = MathF.Min(hits, falls);
                    }
                    (was, missed, falls, high) = (hammers ? works.Into : 0, miss, (high - low) / Second, low);
                    foreach ((string name, Piece piece) in hammer.Select(one => ("hammer", one)).Concat(tongs.Select(one => ("tongs", one))))
                        foreach (Vector3 point in piece.Points())
                        {
                            Vector3 deep = Vector3.Min(point - least, most - point);
                            float far = MathF.Min(deep.X, MathF.Min(deep.Y, deep.Z));
                            if (far > inside) (inside, insideAt, what) = (far, step * Second, name);
                        }
                    // The middle of a skull is some ten centimetres over its joint.
                    Vector3 brain = pose[head].World.Translation + Vector3.Transform(new Vector3(0, .1f, .02f), pose[head].World.Rotation);
                    float near = hammer.SelectMany(one => one.Points()).Min(point => Vector3.Distance(point, brain));
                    if (near < skull) (skull, skullAt) = (near, works.Into);
                    Vector3[] now = [pose[right].World.Translation, pose[left].World.Translation];
                    if (before is not null)
                        for (int i = 0; i < 2; i++)
                            if (Vector3.Distance(now[i], before[i]) / Second is float fast && fast > fastest) (fastest, fastestAt) = (fast, step * Second);
                    before = now;
                }
                says.WriteLine($"{table.BodyOf(who),-12} {blows} blows at {hits:0.0} m/s, misses by {misses * 1000:0} mm, {inside * 1000:0} mm inside the anvil ({what} at {insideAt:0.0} s), {skull * 100:0} cm from the middle of the head (at {skullAt:0.00}), hands at most {fastest:0.0} m/s (at {fastestAt:0.0} s)");
                failed |= blows < 5 || misses > .01f || inside > .003f || skull < .16f || fastest > 3 || hits < 2;
            }
            Assert.False(failed, "A smith misses his iron, or has his tools where something else is.");
        });
    }

    // As the houses have it: the edge is half a metre ahead of the spot, and they go closer.
    private const float Edge = .5f - Station.Closest;

    [Theory]
    [InlineData("counter", 1f)]
    [InlineData("counter 1", 1.1f)]
    public void WhoeverStandsBehindACounterWipesItAndPutsThingsBackWhereTheyLie(string place, float high)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            Station counter = Station.Of(place)!;
            Tool cloth = counter.Tools[0], jug = counter.Tools[1];
            bool failed = false;
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(who)!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                (int right, int left) = ((int)AnimationJoints.IndexOf(all, "hand_r"), (int)AnimationJoints.IndexOf(all, "hand_l"));
                MotionBankHandFrame rightHand = bodies.HandFrameOf(who, true), leftHand = bodies.HandFrameOf(who, false);
                AtWork works = default;
                works.Put(true);
                Vector3[]? before = null;
                Dictionary<Tool, bool> had = [];
                (float inside, float insideAt, string what, float off, float jumps, float fastest, float fastestAt, int taken) = (0, 0, "", 0, 0, 0, 0, 0);
                for (int step = 0; step < 60 * 60; step++)
                {
                    works.Step(counter.Work, true, true, step is > 60 * 14 and < 60 * 18 or > 60 * 33 and < 60 * 36, 7, Second);
                    (Move Does, float Into)? shows = counter.Shows(works);
                    bodies.SeenFrom = default;
                    bodies.Show(1, who, shows?.Does ?? Move.Idle, default, 0, step * (double)Second, toGo: 0, into: shows?.Into);
                    bodies.Works(100, 1, counter, works, default, 0);
                    world.Publish();
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).Span;
                    if (step < 30) continue;
                    Vector3[] now = [pose[right].World.Translation, pose[left].World.Translation];
                    Deep("right hand", now[0]);
                    Deep("left hand", now[1]);
                    foreach (Tool tool in counter.Tools)
                    {
                        Piece[] held = Held(tool.Parts, tool.Right ? rightHand : leftHand, pose[tool.Right ? right : left].World);
                        bool has = bodies.Has(1, counter, tool);
                        if (has)
                        {
                            foreach (Vector3 point in held.SelectMany(one => one.Points())) Deep(tool == cloth ? "cloth" : "jug", point);
                            if (tool == cloth) off = MathF.Max(off, held[0].Points().Max(point => MathF.Abs(point.Y - high)));
                        }
                        if (had.TryGetValue(tool, out bool did) && did != has)
                        {
                            taken++;
                            jumps = MathF.Max(jumps, Vector3.Distance(held[0].At, Bodies.Lies(tool, tool.Parts[0], default, 0).Centre));
                        }
                        had[tool] = has;
                    }
                    if (before is not null)
                        for (int i = 0; i < 2; i++)
                            if (Vector3.Distance(now[i], before[i]) / Second is float fast && fast > fastest) (fastest, fastestAt) = (fast, step * Second);
                    before = now;

                    void Deep(string name, Vector3 point)
                    {
                        float far = MathF.Min(high - point.Y, -point.Z - Edge);
                        if (far > inside) (inside, insideAt, what) = (far, step * Second, name);
                    }
                }
                says.WriteLine($"{table.BodyOf(who),-12} {taken} times taken or put down, a jump of {jumps * 1000:0} mm, the cloth {off * 1000:0} mm off, {inside * 1000:0} mm inside the counter ({what} at {insideAt:0.0} s), hands at most {fastest:0.0} m/s (at {fastestAt:0.0} s)");
                failed |= taken < 8 || jumps > .01f || off > .022f || inside > .008f || fastest > 2;
            }
            foreach (Tool tool in (Tool[])[cloth, jug])
            {
                Piece[] lies = [.. tool.Parts.Select(part => Bodies.Lies(tool, part, default, 0) is var (at, turned) ? new Piece(at, turned, part.Size) : default)];
                float low = lies.SelectMany(one => one.Points()).Min(point => point.Y) - high, near = lies.SelectMany(one => one.Points()).Min(point => -point.Z) - Edge;
                says.WriteLine($"{(tool == cloth ? "cloth" : "jug")} lies {low * 1000:0} mm over the counter and {near * 1000:0} mm from its edge");
                failed |= MathF.Abs(low) > .004f || near < 0;
            }
            Assert.False(failed, "Something at the counter goes through it, over it, or from one place to another at once.");
        });
    }

    [Theory]
    [InlineData("wood 1", 6)]
    [InlineData("wood 2", 12)]
    public void AxeAndSawStayInBothTheirHandsAndInTheWood(string place, int least)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            Station station = Station.Of(place)!;
            Tool tool = station.Tools[0];
            bool chops = place == "wood 1", failed = false;
            // What stands there: the dynamic log on its chopping block, or the log on the trestle with the saw's cut in it.
            Box[] stands = [.. station.StandsAt(default, 0)];
            Span<(Box Box, Quaternion Turn)> chopLog = stackalloc (Box, Quaternion)[2];
            Station.WriteChopLog(default, 0, 0f, chopLog);
            Box wood = chops ? chopLog[0].Box : stands[2];
            float top = chops ? wood.Centre.Y + wood.Size.Y / 2 : stands[0].Centre.Y + stands[0].Size.Y / 2;
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(who)!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                (int right, int left, int head) = ((int)AnimationJoints.IndexOf(all, "hand_r"), (int)AnimationJoints.IndexOf(all, "hand_l"), (int)AnimationJoints.IndexOf(all, "head"));
                MotionBankHandFrame rightHand = bodies.HandFrameOf(who, true), leftHand = bodies.HandFrameOf(who, false);
                AtWork works = default;
                works.Put(true);
                (float off, float offAt, float skull, float skullAt, float fastest, float fastestAt, float hits, float misses, int times) = (0, 0, 9, 0, 0, 0, 99, 0, 0);
                (float was, float high, float speed, float aside, float asideAt, float deepest, float highest) = (0, 0, 0, 0, 0, 9, -9);
                Vector3[]? before = null;
                for (int step = 0; step < 60 * 30; step++)
                {
                    works.Step(station.Work, true, true, step is > 60 * 14 and < 60 * 18, 7, Second);
                    (Move Does, float Into)? shows = station.Shows(works);
                    bodies.SeenFrom = default;
                    bodies.Show(1, who, shows?.Does ?? Move.Idle, station.Feet(works, default, 0), 0, step * (double)Second, toGo: 0, into: shows?.Into);
                    bodies.Works(100, 1, station, works, default, 0);
                    world.Publish();
                    if (step < 30) continue;
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).Span;
                    Piece[] held = Held(tool.Parts, rightHand, pose[right].World);
                    (Vector3 at, Vector3 along) = Fist.Held(leftHand, pose[left].World.Translation, pose[left].World.Rotation);
                    bool does = shows is { } now && now.Does == (chops ? Move.Chops : Move.Saws);
                    float into = shows?.Into ?? 0;
                    if (chops)
                    {
                        // How far the middle of the left fist is from the middle of the handle.
                        Vector3 way = Vector3.Transform(Vector3.UnitX, held[0].Turned), to = at - held[0].At;
                        float far = (to - way * Vector3.Dot(to, way)).Length() + MathF.Max(0, MathF.Abs(Vector3.Dot(to, way)) - held[0].Size.X / 2);
                        if (far > off) (off, offAt) = (far, into);
                        Vector3 edge = held[2].Points().MinBy(point => point.Y);
                        if (does && was > .9f && into < .1f)
                        {
                            times++;
                            hits = MathF.Min(hits, speed);
                            misses = MathF.Max(misses, MathF.Max(MathF.Abs(edge.Y - top + .03f), ((held[2].At - wood.Centre) with { Y = 0 }).Length()));
                        }
                        (speed, high) = ((high - edge.Y) / Second, edge.Y);
                    }
                    else
                    {
                        if (does && was > .9f && into < .1f) times++;
                        // The blade is in the cut. Its teeth slope, so they are deeper on the far side of the log, and none of them leaves the wood.
                        foreach (Vector3 point in Enumerable.Range(0, 60).Select(i => held[1].At + Vector3.Transform(new Vector3(-.5f, i / 59f - .5f, 0) * held[1].Size, held[1].Turned)).Where(point => MathF.Abs(point.Z - wood.Centre.Z) < wood.Size.Z / 2))
                        {
                            if (MathF.Abs(point.X - wood.Centre.X) is float side && side > aside) (aside, asideAt) = (side, does ? into : -step * Second);
                            (deepest, highest) = (MathF.Min(deepest, point.Y - top), MathF.Max(highest, point.Y - top));
                        }
                        if (MathF.Abs(at.Y - top - .03f) is float far && far > off) (off, offAt) = (far, does ? into : -step * Second);
                    }
                    was = does ? into : 0;
                    Vector3 brain = pose[head].World.Translation + Vector3.Transform(new Vector3(0, .1f, .02f), pose[head].World.Rotation);
                    if (held.SelectMany(one => one.Points()).Min(point => Vector3.Distance(point, brain)) is float near && near < skull) (skull, skullAt) = (near, does ? into : -step * Second);
                    Vector3[] hands = [pose[right].World.Translation, pose[left].World.Translation];
                    if (before is not null)
                        for (int i = 0; i < 2; i++)
                            if (Vector3.Distance(hands[i], before[i]) / Second is float fast && fast > fastest) (fastest, fastestAt) = (fast, into);
                    before = hands;
                }
                says.WriteLine(chops
                    ? $"{table.BodyOf(who),-12} {times} blows, the edge at {hits:0.0} m/s, misses by {misses * 1000:0} mm, left hand {off * 1000:0} mm off the handle (at {offAt:0.00}), {skull * 100:0} cm from the middle of the head (at {skullAt:0.00}), hands at most {fastest:0.0} m/s (at {fastestAt:0.00})"
                    : $"{table.BodyOf(who),-12} {times} strokes, {aside * 1000:0} mm beside the cut (at {asideAt:0.00}), {-highest * 1000:0} to {-deepest * 1000:0} mm deep, left hand {off * 1000:0} mm off the wood (at {offAt:0.00}), {skull * 100:0} cm from the middle of the head, hands at most {fastest:0.0} m/s (at {fastestAt:0.00})");
                // The hand is that far off only for a tenth of a second, while the tallest of them straighten up from their work.
                failed |= times < least || off > (chops ? .04f : .055f) || skull < .16f || fastest > (chops ? 7 : 2) || (chops ? misses > .03f || hits < 3 : aside > .012f || deepest < -.085f || highest > 0);
            }
            Assert.False(failed, "An axe or a saw leaves a hand or the wood, or comes too near to a head.");
        });
    }

    /// <summary>Whoever saws stops and turns to somebody, a little or right round, and back again. The blade is in its cut all the time, in their hand or without it.</summary>
    [Fact]
    public void TheSawStaysInItsCutHoweverFarOneTurnsToWhoeverSpeaks()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            Station station = Station.Of("wood 2")!;
            Tool saw = station.Tools[0];
            Box[] stands = [.. station.StandsAt(default, 0)];
            (Box cut, float top) = (stands[2], stands[0].Centre.Y + stands[0].Size.Y / 2);
            bool failed = false;
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(who)!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                int right = (int)AnimationJoints.IndexOf(engine.Animation.ReadJoints(mesh).ToArray(), "hand_r");
                MotionBankHandFrame rightHand = bodies.HandFrameOf(who, true);
                foreach (float turns in (float[])[.2f, -.2f, .34f, -.34f, .5f, 1.6f, -1.6f, 3])
                {
                    AtWork works = default;
                    works.Put(true);
                    (float yaw, float aside, float asideAt, float highest, float jumps, float fastest, int changes, int inWood) = (0, 0, 0, -9, 0, 0, 0, 0);
                    bool had = true;
                    Vector3? before = null, hand = null;
                    for (int step = 0; step < 60 * 14; step++)
                    {
                        // They turn as fast as in a town, and saw on once they stand as before.
                        bool speaks = step is > 60 * 3 and < 60 * 8;
                        works.Step(station.Work, true, MathF.Abs(yaw) < .05f, speaks || MathF.Abs(yaw) > .05f, 7, Second);
                        if (speaks && works.Pauses) yaw += Math.Clamp(turns - yaw, -9 * Second, 9 * Second);
                        else if (!speaks) yaw -= Math.Clamp(yaw, -1.8f * Second, 1.8f * Second);
                        (Move Does, float Into)? shows = station.Shows(works);
                        bodies.SeenFrom = default;
                        bodies.Show(1, who, shows?.Does ?? Move.Listen, station.Feet(works, default, 0), yaw, step * (double)Second, toGo: 0, into: shows?.Into);
                        bodies.Works(100, 1, station, works, default, 0);
                        world.Publish();
                        if (step < 30) continue;
                        Transform wrist = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).Span[right].World;
                        bool has = bodies.Has(1, station, saw);
                        (Vector3 middle, Quaternion turned) = Bodies.Lies(saw, saw.Parts[1], station.Feet(works, default, 0), 0);
                        if (has)
                        {
                            Piece held = Held(saw.Parts, rightHand, wrist)[1];
                            (middle, turned) = (held.At, held.Turned);
                        }
                        for (int i = 0; i < 60; i++)
                        {
                            Vector3 point = middle + Vector3.Transform(new Vector3(-.5f, i / 59f - .5f, 0) * saw.Parts[1].Size, turned);
                            if (MathF.Abs(point.Z - cut.Centre.Z) > cut.Size.Z / 2) continue;
                            inWood++;
                            if (MathF.Abs(point.X - cut.Centre.X) is float side && side > aside) (aside, asideAt) = (side, step * Second);
                            highest = MathF.Max(highest, point.Y - top);
                        }
                        if (before is Vector3 last && has != had) (jumps, changes) = (MathF.Max(jumps, Vector3.Distance(last, middle)), changes + 1);
                        if (hand is Vector3 was) fastest = MathF.Max(fastest, Vector3.Distance(was, wrist.Translation) / Second);
                        (before, had, hand) = (middle, has, wrist.Translation);
                    }
                    says.WriteLine($"{table.BodyOf(who),-12} turns {turns:0.00}: {aside * 1000:0} mm beside the cut (at {asideAt:0.00} s), teeth at least {-highest * 1000:0} mm deep, changes hands {changes} times and jumps {jumps * 1000:0} mm, hand at most {fastest:0.0} m/s");
                    // As fast as they turn, a stretched arm gets to more than 5 m/s by itself.
                    failed |= aside > .012f || highest > 0 || inWood == 0 || changes != (MathF.Abs(turns) > .35f ? 2 : 0) || jumps > .02f || fastest > 7;
                }
            }
            Assert.False(failed, "The saw leaves its cut or jumps.");
        });
    }

    [Theory]
    [InlineData("anvil")]
    [InlineData("counter")]
    [InlineData("wood 1")]
    [InlineData("wood 2")]
    public void ToolsAreTakenUpWhereTheyLieAndPutBackThere(string place)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            Station station = Station.Of(place)!;
            float worst = 0;
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(who)!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                (int right, int left) = ((int)AnimationJoints.IndexOf(all, "hand_r"), (int)AnimationJoints.IndexOf(all, "hand_l"));
                MotionBankHandFrame rightHand = bodies.HandFrameOf(who, true), leftHand = bodies.HandFrameOf(who, false);
                AtWork works = default;
                int changes = 0;
                Vector3[]? before = null;
                float jumps = 0, fastest = 0, at = 0;
                bool[] had = new bool[station.Tools.Length];
                for (int step = 0; step < 60 * 14; step++)
                {
                    works.Step(station.Work, step is > 60 and < 60 * 11, true, false, 7, Second);
                    (Move Does, float Into)? shows = station.Shows(works);
                    bodies.SeenFrom = default;
                    // They stand where they work from the beginning here. What is looked at is their hands.
                    bodies.Show(1, who, shows?.Does ?? Move.Idle, default, 0, step * (double)Second, toGo: 0, into: shows?.Into);
                    if (works.IsAt) bodies.Works(100, 1, station, works, default, 0);
                    world.Publish();
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).Span;
                    for (int i = 0; i < station.Tools.Length; i++)
                    {
                        Tool tool = station.Tools[i];
                        bool has = works.IsAt && bodies.Has(1, station, tool);
                        if (has != had[i])
                        {
                            changes++;
                            foreach ((Piece held, Box part) in Held(tool.Parts, tool.Right ? rightHand : leftHand, pose[tool.Right ? right : left].World).Zip(tool.Parts)) jumps = MathF.Max(jumps, Vector3.Distance(held.At, Bodies.Lies(tool, part, default, 0).Centre));
                        }
                        had[i] = has;
                    }
                    Vector3[] now = [pose[right].World.Translation, pose[left].World.Translation];
                    if (step > 30 && before is not null)
                        for (int i = 0; i < 2; i++)
                            if (Vector3.Distance(now[i], before[i]) / Second is float fast && fast > fastest) (fastest, at) = (fast, step * Second);
                    before = now;
                }
                says.WriteLine($"{place} {table.BodyOf(who),-12} {changes} times taken or put down, a jump of {jumps * 1000:0} mm, hands at most {fastest:0.0} m/s (at {at:0.0} s)");
                Assert.True(changes >= 2 * station.Tools.Length && !had.Contains(true));
                worst = MathF.Max(worst, MathF.Max(jumps / .015f, fastest / 3));
            }
            Assert.True(worst <= 1, "Something jumps into a hand or out of it, or a hand is too quick.");
        });
    }

    [Theory]
    [InlineData("anvil")]
    [InlineData("counter")]
    [InlineData("counter 1")]
    [InlineData("beside the door")]
    [InlineData("wood 1")]
    [InlineData("wood 2")]
    [InlineData("beans -20")]
    public void FeetStayWhereTheyAreAtWork(string place)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            Station station = Station.Of(place)!;
            float worst = 0;
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                using ContentReference file = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf(who)!)));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                int[] feet = [.. ((string[])["foot_l", "foot_r", "ball_l", "ball_r"]).Select(name => (int)AnimationJoints.IndexOf(all, name))];
                AtWork works = default;
                works.Put(true);
                Vector3[] stood = new Vector3[feet.Length];
                (float slides, float lifts, float at) = (0, 0, 0);
                HashSet<Move> seen = [];
                // Long enough for everything that is done there, with somebody who speaks to them in between.
                for (int step = 0; step < 60 * 40; step++)
                {
                    works.Step(station.Work, true, true, step is > 60 * 14 and < 60 * 18, 7, Second);
                    (Move Does, float Into)? shows = station.Shows(works);
                    seen.Add(shows?.Does ?? Move.Idle);
                    bodies.SeenFrom = default;
                    bodies.Show(1, who, shows?.Does ?? Move.Idle, station.Feet(works, default, 0), 0, step * (double)Second, toGo: 0, into: shows?.Into);
                    bodies.Works(100, 1, station, works, default, 0);
                    world.Publish();
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).Span;
                    for (int i = 0; i < feet.Length; i++)
                    {
                        Vector3 now = pose[feet[i]].World.Translation;
                        if (step == 30) stood[i] = now;
                        if (step <= 30) continue;
                        Vector3 off = now - stood[i];
                        if ((off with { Y = 0 }).Length() > slides) (slides, at) = ((off with { Y = 0 }).Length(), step * Second);
                        lifts = MathF.Max(lifts, MathF.Abs(off.Y));
                    }
                }
                says.WriteLine($"{place} {table.BodyOf(who),-12} feet slide {slides * 1000:0.0} mm (at {at:0.0} s) and go up or down {lifts * 1000:0.0} mm");
                Assert.True(station.Work.Does.Pieces.All(piece => seen.Contains((Move)piece.Does)), "Not everything that is done there was seen.");
                worst = MathF.Max(worst, MathF.Max(slides, lifts));
            }
            Assert.InRange(worst, 0, .006f);
        });
    }

    [Fact]
    public void NobodyStopsWhereTheMarksOfTheMotionHaveThemGoOn()
    {
        MoveTable table = MoveTable.Read();
        Station anvil = Station.Of("anvil")!;
        // The hammer lies on the iron at the beginning and the end of a blow, and there one may stop.
        Assert.True(Can(anvil, .03f) && Can(anvil, .97f) && !Can(anvil, .5f));
        // What is shipped says something about this motion, and it is read from bank.runtime.json.
        Assert.All(table.Bank.Frames.Values, frame => Assert.NotNull(frame.Clips["Village-Hammer"].Stops));
        // A motion whose marks have the end of the blow gone through takes that from the place, also where only one frame's has them so.
        Func<Move, Part[]?> firstFrame = move => table.Bank.Frames.Values.First().TryGetClip(table[move].Clip, out MotionBankClip? meta) ? meta.Stops : null;
        Func<Move, Part[]?> changed = Marked(new InterruptWindow(.9f, 1.2f, InterruptWindow.Finishes));
        Station other = anvil.Within([firstFrame, changed]);
        Assert.True(Can(other, .03f) && !Can(other, .97f));
        // The blow is played at another pace than the motion has: it is highest at .62 of the motion and at .73 of their time at it.
        Station early = (anvil with { Work = new(new(new RustyWorlds.Settling.Piece((int)Move.Hammers, 1.2f))) }).Within([Marked(new InterruptWindow(0, .62f * 1.2f, InterruptWindow.Finishes))]);
        Assert.True(!Can(early, .7f) && Can(early, .75f));
        // Also on the way down. What is forbidden from a moment of the motion on, is so from when that moment is shown.
        Crossroads.Bodily.Task blow = anvil.Tasks.Single(task => task.Does == Move.Hammers);
        foreach (float from in (float[])[.1f, .3f, .5f, .7f, .8f, .95f, .99f])
        {
            Station stops = (anvil with { Work = new(new(new RustyWorlds.Settling.Piece((int)Move.Hammers, 1.2f))) }).Within([Marked(new InterruptWindow(from * 1.2f, 1.2f, InterruptWindow.Finishes))]);
            Assert.All(Enumerable.Range(0, 1001).Select(i => i / 1000f).Where(into => MathF.Abs(blow.Along(into) - from) > .001f), into => Assert.Equal(blow.Along(into) < from, Can(stops, into)));
        }
        Assert.False(Can(anvil.Within([Marked(new InterruptWindow(1.14f, 1.2f, InterruptWindow.Finishes))]), .97f));
        // Marks that say nothing leave a place as it is.
        Assert.Equal(anvil.Work.Does.Pieces[0].Stops, anvil.Within([Marked()]).Work.Does.Pieces[0].Stops);

        static Func<Move, Part[]?> Marked(params InterruptWindow[] windows) =>
            move => move == Move.Hammers && windows.Length > 0 ? InterruptWindow.StopsOf(windows, 1.2f) : null;
        static bool Can(Station station, float into) => station.Work.Does.Pieces[0].Stops!.Any(part => into >= part.From && into <= part.To);
    }

    [Fact]
    public void WorkingMakesNoGarbage()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            Station[] stations = [Station.Of("anvil")!, Station.Of("counter")!, Station.Of("counter 1")!, Station.Of("beside the door")!, Station.Of("wood 1")!, Station.Of("wood 2")!];
            AtWork[] works = new AtWork[stations.Length];
            int step = 0;
            // They come, work, are spoken to, go on and leave, and all of that again.
            Memory.None(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int end = step + 60 * 16; step < end; step++)
                    for (int i = 0; i < stations.Length; i++)
                    {
                        int into = step % (60 * 16);
                        works[i].Step(stations[i].Work, into is > 60 and < 60 * 13, true, into is > 60 * 8 and < 60 * 10, (ulong)i, Second);
                        (Move Does, float Into)? shows = stations[i].Shows(works[i]);
                        Vector3 at = new(i * 3, 0, 0);
                        bodies.Show((ulong)i, i % 2 == 0 ? "Finn" : "Cora", shows?.Does ?? Move.Idle, stations[i].Feet(works[i], at, 0), 0, step * (double)Second, toGo: 0, into: shows?.Into);
                        if (works[i].IsAt) bodies.Works(100 + (ulong)i * 2 * Station.Most, (ulong)i, stations[i], works[i], at, 0);
                        else bodies.Lies(1000 + (ulong)i * Station.Most, stations[i], at, 0);
                        if (i == stations.Length - 1) world.Publish();
                    }
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });
        });
    }

    [Fact]
    public void IronCoolsSmoothlyAndLogSplitsUnderAxe()
    {
        // Iron cools monotonically from bright glowing orange (1.0) down to non-shining dark iron (0.0) in 16 cached steps.
        Color hot = Station.IronColor(1f), warm = Station.IronColor(.5f), cold = Station.IronColor(0f);
        Assert.True(Station.IronShines(1f));
        Assert.True(Station.IronShines(.5f));
        Assert.False(Station.IronShines(0f));
        Assert.True(hot.R > warm.R && warm.R > cold.R, $"Expected red channel to cool monotonically: hot={hot}, warm={warm}, cold={cold}");

        // Chopping log is 1 whole box before impact and splits into 2 outward-separated tilted halves on strike.
        Span<(Box Box, Quaternion Turn)> whole = stackalloc (Box, Quaternion)[2];
        Assert.Equal(1, Station.WriteChopLog(default, 0, 0f, whole));
        Span<(Box Box, Quaternion Turn)> split = stackalloc (Box, Quaternion)[2];
        Assert.Equal(2, Station.WriteChopLog(default, 0, 1f, split));
        Assert.True(split[0].Box.Centre.X < whole[0].Box.Centre.X - .10f);
        Assert.True(split[1].Box.Centre.X > whole[0].Box.Centre.X + .10f);
        Assert.NotEqual(split[0].Turn, split[1].Turn);
    }

    private static Piece[] Held(Box[] tool, MotionBankHandFrame handFrame, Transform hand) => [.. tool.Select(part =>
    {
        (Vector3 at, Quaternion turned) = Fist.Holds(handFrame, part.Centre);
        return new Piece(hand.Translation + Vector3.Transform(at, hand.Rotation), hand.Rotation * turned, part.Size);
    })];
}
