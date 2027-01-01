using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Footwork;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Footwork;

public sealed class FootstepsTests
{
    private const float Dt = 1f / 60f;
    private static readonly SurfaceTag Stone = new("stone", Loudness: 1.0f, CarriesScale: 1.0f);
    private static readonly SurfaceTag Gravel = new("gravel", Loudness: 1.3f, CarriesScale: 1.4f);
    private static readonly SurfaceTag Snow = new("snow", Loudness: 0.6f, CarriesScale: 0.6f);
    private static readonly SurfaceTag Water = new("water", Loudness: 1.1f, CarriesScale: 1.1f);

    private static readonly Stride RunStride = Stride.Usual with { Far = 2.2f, Seconds = 0.72f };

    [Fact]
    public void Detects_alternating_Steps_footfalls_and_scales_gait_encumbrance_and_surface()
    {
        List<Footfall> walkEvents = SimulateWalk(speed: 1.3f, new FootstepPosture(), (_, _) => Stone);
        List<Footfall> crouchEvents = SimulateWalk(speed: 1.0f, new FootstepPosture { Crouched = true }, (_, _) => Stone);
        List<Footfall> runEvents = SimulateWalk(speed: 3.2f, new FootstepPosture(), (_, _) => Stone);
        List<Footfall> heavyGravel = SimulateWalk(speed: 1.3f, new FootstepPosture { Encumbrance = 1.0f }, (_, _) => Gravel);
        List<Footfall> snowEvents = SimulateWalk(speed: 1.3f, new FootstepPosture(), (_, _) => Snow);

        Assert.True(walkEvents.Count >= 4, $"Expected at least 4 walk steps, got {walkEvents.Count}");
        Assert.Contains(walkEvents, e => e.Side == FootstepSide.Left);
        Assert.Contains(walkEvents, e => e.Side == FootstepSide.Right);
        Assert.All(walkEvents, e =>
        {
            Assert.Equal(FootstepKind.Step, e.Kind);
            Assert.Equal(FootstepGait.Walk, e.Gait);
            Assert.Equal("stone", e.Surface.Name);
        });
        Assert.True(walkEvents[^1].Cadence > 0.5f);

        Assert.NotEmpty(crouchEvents);
        Assert.All(crouchEvents, e => Assert.Equal(FootstepGait.Crouch, e.Gait));
        Assert.True(crouchEvents[^1].Loudness < walkEvents[^1].Loudness);
        Assert.True(crouchEvents[^1].Carries < walkEvents[^1].Carries);

        Assert.NotEmpty(runEvents);
        Assert.Contains(runEvents, e => e.Gait == FootstepGait.Run);
        Assert.True(runEvents[^1].Loudness > walkEvents[^1].Loudness);
        Assert.True(runEvents[^1].Carries > walkEvents[^1].Carries);
        Assert.True(runEvents[^1].Cadence > walkEvents[^1].Cadence);

        Assert.NotEmpty(heavyGravel);
        Assert.True(heavyGravel[^1].Loudness > walkEvents[^1].Loudness);
        Assert.True(heavyGravel[^1].Carries > walkEvents[^1].Carries);

        Assert.NotEmpty(snowEvents);
        Assert.True(snowEvents[^1].Loudness < walkEvents[^1].Loudness);
        Assert.True(snowEvents[^1].Carries < walkEvents[^1].Carries);
    }

    [Fact]
    public void Supports_swimming_climbing_landing_hooks_and_suppresses_teleports()
    {
        Steps steps = new(Stride.Usual, new StepsTuning(), RunStride);
        steps.Appear(Vector3.Zero, 0f);
        Footsteps footsteps = new((_, kind) => kind == FootstepKind.Swim ? Water : Stone);
        footsteps.Reset(steps);

        Footfall[] buffer = new Footfall[4];

        // Swimming cadence emits alternating Swim events.
        int swimCount = 0;
        for (int i = 0; i < 120; i++)
        {
            steps.Step(new Vector3(0, 0, -1.5f * (i + 1) * Dt), 0f, Dt);
            int n = footsteps.Update(steps, Dt, new FootstepPosture { Swimming = true, MoveSpeed = 1.5f }, buffer);
            for (int j = 0; j < n; j++)
            {
                Assert.Equal(FootstepKind.Swim, buffer[j].Kind);
                Assert.Equal(FootstepGait.Swim, buffer[j].Gait);
                Assert.Equal("water", buffer[j].Surface.Name);
                swimCount++;
            }
        }
        Assert.InRange(swimCount, 1, 4);

        // Climbing cadence emits Climb events.
        int climbCount = 0;
        for (int i = 0; i < 120; i++)
        {
            int n = footsteps.Update(steps, Dt, new FootstepPosture { Climbing = true, MoveSpeed = 1.2f }, buffer);
            for (int j = 0; j < n; j++)
            {
                Assert.Equal(FootstepKind.Climb, buffer[j].Kind);
                Assert.Equal(FootstepGait.Climb, buffer[j].Gait);
                climbCount++;
            }
        }
        Assert.InRange(climbCount, 1, 4);

        // Landing scales with impact speed and crouch.
        Footfall lightLand = footsteps.Land(new Vector3(0, 0, -5), impactSpeed: 2f, new FootstepPosture { Crouched = true });
        Footfall heavyLand = footsteps.Land(new Vector3(0, 0, -5), impactSpeed: 8f, new FootstepPosture { Encumbrance = 1f });
        Assert.Equal(FootstepKind.Land, lightLand.Kind);
        Assert.Equal(FootstepSide.Both, lightLand.Side);
        Assert.True(heavyLand.Loudness > lightLand.Loudness);
        Assert.True(heavyLand.Carries > lightLand.Carries);

        // Teleporting does not emit phantom footfalls.
        steps.Appear(new Vector3(50, 0, 50), 0f);
        int onTeleport = footsteps.Update(steps, Dt, new FootstepPosture(), buffer);
        Assert.Equal(0, onTeleport);
    }

    [Fact]
    public void Routes_footstep_sound_through_Barriers_and_Noticing_with_occlusion() => Bed.Run(
        [new Solid(new(-20, 0, -.2f), new(-.7f, 3, .2f)), new Solid(new(.7f, 0, -.2f), new(20, 3, .2f))],
        bed =>
        {
            ClosedWays ways = new();
            Mechanisms gateMech = new(ways);
            gateMech.AddTarget(new MechanismTargetSpec("sound-door", TargetKind.Gate) { Way = new Door(Key: 8001, Min: new(-.7f, 0, -.1f), Max: new(.7f, 2.5f, .1f), Shut: true) });
            Barriers barriers = new(bed.Engine.Spatial, bed.Session, new ShutDoors(ways));

            Footfall loudRun = new(FootstepKind.Step, FootstepSide.Left, FootstepGait.Run, new Vector3(0, 0, 2f), Stone, 1f, 18f, 2.8f);
            Footfall quietCrouch = new(FootstepKind.Step, FootstepSide.Left, FootstepGait.Crouch, new Vector3(0, 0, 2f), Snow, 0.2f, 3f, 1.2f);
            Vector3 listener = new(0, 1.6f, -3f);

            // Through shut door -> deadened compared to open door, and quiet crouch cannot reach at 5m.
            float throughShut = Footsteps.HeardAt(barriers, loudRun, listener);
            Assert.Equal(0f, Footsteps.HeardAt(barriers, quietCrouch, listener));

            gateMech.SetTargetOpen("sound-door", open: true, immediate: true);
            float throughOpen = Footsteps.HeardAt(barriers, loudRun, listener);
            Assert.True(throughOpen > throughShut, $"Expected open ({throughOpen}) > shut ({throughShut})");

            // Batch propagation fills multiple listeners cleanly.
            Span<Vector3> listeners = [listener, new Vector3(0, 1.6f, -30f)];
            Span<float> heard = stackalloc float[2];
            Footsteps.Propagate(barriers, loudRun, listeners, heard);
            Assert.Equal(throughOpen, heard[0], 4);
            Assert.Equal(0f, heard[1]);

            // Emit into Noticing: guard hears loud footsteps, ignores quiet out-of-range ones.
            Knowledge knowledge = new(new PlainKnowing());
            StubNoticingRules rules = new(listener);
            RustyWorlds.Noticing.Noticing noticing = new(rules, barriers, knowledge);
            Account quietAccount = new("runner", "footsteps");
            Account loudAccount = new("runner", "running footsteps");

            Footsteps.Emit(noticing, "runner", quietCrouch, 10.0, quietAccount);
            Assert.Empty(noticing.Changes);

            Footsteps.Emit(noticing, "runner", loudRun, 11.0, loudAccount);
            Assert.NotEmpty(noticing.Changes);
            Assert.Equal("guard", noticing.Changes[0].Watcher);
            Assert.Equal("runner", noticing.Changes[0].Of);
        });

    [Fact]
    public void Hot_path_footfall_detection_and_hearing_propagation_allocate_nothing() => Bed.Run([], bed =>
    {
        Barriers barriers = new(bed.Engine.Spatial, bed.Session);
        Steps steps = new(Stride.Usual, new StepsTuning(), RunStride);
        steps.Appear(Vector3.Zero, 0f);
        Footsteps footsteps = new(static (_, _) => Stone);
        footsteps.Reset(steps);

        Footfall[] buffer = new Footfall[4];
        Vector3[] listeners = [new Vector3(2f, 1.6f, -2f), new Vector3(-3f, 1.6f, -4f)];
        float[] heard = new float[2];
        FootstepPosture posture = new() { Encumbrance = 0.25f };

        // Warm up JIT + Steps internal state.
        float z = 0f;
        for (int i = 0; i < 60; i++)
        {
            z -= 1.4f * Dt;
            steps.Step(new Vector3(0, 0, z), 0f, Dt);
            int n = footsteps.Update(steps, Dt, posture, buffer);
            for (int j = 0; j < n; j++) Footsteps.Propagate(barriers, buffer[j], listeners, heard);
        }

        Memory.None(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 240; i++)
            {
                z -= 1.4f * Dt;
                steps.Step(new Vector3(0, 0, z), 0f, Dt);
                int n = footsteps.Update(steps, Dt, posture, buffer);
                for (int j = 0; j < n; j++) Footsteps.Propagate(barriers, buffer[j], listeners, heard);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    });

    private static List<Footfall> SimulateWalk(float speed, FootstepPosture posture, Func<Vector3, FootstepKind, SurfaceTag> surface)
    {
        Steps steps = new(Stride.Usual, new StepsTuning(), RunStride);
        steps.Appear(Vector3.Zero, 0f);
        Footsteps footsteps = new(surface);
        footsteps.Reset(steps);

        List<Footfall> events = [];
        Footfall[] buffer = new Footfall[4];
        for (int i = 1; i <= 240; i++)
        {
            steps.Step(new Vector3(0, 0, -speed * i * Dt), 0f, Dt);
            int n = footsteps.Update(steps, Dt, posture, buffer);
            for (int j = 0; j < n; j++) events.Add(buffer[j]);
        }
        return events;
    }

    private sealed class PlainKnowing : IKnowingRules
    {
        public double Lasts(string holder, Learned learned) => 3600;
        public float Weighs(string holder, Learned learned) => 1f;
        public string Name(string id) => id;
        public string Time(double at) => $"{at:0}s";
        public string Say(Account account) => account.What;
    }

    private sealed class StubNoticingRules(Vector3 guardEyes) : INoticingRules
    {
        public void Watchers(List<Watcher> watchers) => watchers.Add(new Watcher("guard", new Gaze(guardEyes, Vector3.UnitZ)));
        public void Subjects(List<Subject> subjects) { }
        public bool Minds(in Watcher watcher, in Subject subject) => true;
        public Account Knows(in Watcher watcher, in Subject subject, double at) => new(subject.Thing.Id, "spotted");
        public Spot? SpotOf(in Thing thing) => null;
    }
}
