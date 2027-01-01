using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Saving;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Handling;

public sealed class MechanismsTests
{
    private static readonly Solid[] Wall =
    [
        new(new(-20, 0, -.2f), new(-.7f, 3, .2f)),
        new(new(.7f, 0, -.2f), new(20, 3, .2f)),
    ];

    private static readonly Door PassageWay = new(Key: 7001, Min: new(-.7f, 0, -.1f), Max: new(.7f, 2.5f, .1f), Shut: true);
    private static readonly Verb Pull = new("pull", "Pulls a lever."), Push = new("push", "Pushes a secret slab.");

    [Fact]
    public void Lever_opens_moving_wall_and_publishes_blocked_way_to_navigation_and_barriers() => Bed.Run(Wall, bed =>
    {
        ClosedWays ways = new();
        ShutDoors shutDoors = new(ways);
        Barriers barriers = new(bed.Engine.Spatial, bed.Session, shutDoors);
        WalkGrid grid = bed.Grid(1, new(-6, -2, -6), new(6, 4, 6), .25, shutDoors);

        Mechanisms mechanisms = new(ways);
        mechanisms.AddTrigger(new MechanismTriggerSpec("wall-lever", TriggerMode.Toggle));
        mechanisms.AddTarget(new MechanismTargetSpec("stone-wall", TargetKind.MovingWall, TravelSeconds: 1.0f, PassableAt: 0.5f) { Way = PassageWay });
        mechanisms.Link("wall-lever", "stone-wall");

        // Initially shut -> blocks barriers and nav path.
        grid.Update();
        Assert.True(mechanisms.IsTargetBlocking("stone-wall"));
        Assert.True(barriers.Stops(Reaching.Body, new(0, 1.2f, 2), new(0, 1.2f, -2)));
        Assert.Equal(NavigationPathOutcome.NoPath,
            bed.Engine.Spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(bed.Session, new(0, 0, 3), new(0, 0, -3), .05f, 8192, 1)).Outcome);

        // Pull lever -> at 0.25s still blocking, at 0.6s passable!
        Assert.True(mechanisms.Activate("wall-lever").Changed);
        mechanisms.Step(0.25f);
        grid.Update();
        Assert.True(mechanisms.IsTargetBlocking("stone-wall"));
        Assert.True(barriers.Stops(Reaching.Body, new(0, 1.2f, 2), new(0, 1.2f, -2)));

        mechanisms.Step(0.35f);
        grid.Update();
        Assert.False(mechanisms.IsTargetBlocking("stone-wall"));
        Assert.False(barriers.Stops(Reaching.Body, new(0, 1.2f, 2), new(0, 1.2f, -2)));
        Assert.Equal(NavigationPathOutcome.Reached,
            bed.Engine.Spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(bed.Session, new(0, 0, 3), new(0, 0, -3), .05f, 8192, 1)).Outcome);

        // Pull lever back -> closes wall and blocks navigation again.
        Assert.True(mechanisms.Activate("wall-lever").Changed);
        mechanisms.Step(1.0f);
        grid.Update();
        Assert.True(mechanisms.IsTargetBlocking("stone-wall"));
        Assert.Equal(NavigationPathOutcome.NoPath,
            bed.Engine.Spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(bed.Session, new(0, 0, 3), new(0, 0, -3), .05f, 8192, 1)).Outcome);
    });

    [Fact]
    public void Supports_latch_timed_reset_and_multi_trigger_All_and_Pulse_logic()
    {
        Mechanisms mechanisms = new();
        mechanisms.AddTrigger(new MechanismTriggerSpec("latch-a", TriggerMode.Latch));
        mechanisms.AddTrigger(new MechanismTriggerSpec("timed-b", TriggerMode.TimedReset, ResetAfter: 3.0f));
        mechanisms.AddTarget(new MechanismTargetSpec("vault-gate", TargetKind.Gate, LinkLogic.All));
        mechanisms.Link("latch-a", "vault-gate");
        mechanisms.Link("timed-b", "vault-gate");

        // Activating latch-a alone does not open an All gate.
        Assert.True(mechanisms.Activate("latch-a").Changed);
        Assert.False(mechanisms.IsTargetOpen("vault-gate"));
        Assert.Equal(MechanismStop.AlreadyLatched, mechanisms.Activate("latch-a").Stop);

        // Activating timed-b opens the gate for 3 seconds.
        Assert.True(mechanisms.Activate("timed-b").Changed);
        Assert.True(mechanisms.IsTargetOpen("vault-gate"));
        mechanisms.Step(2.0f);
        Assert.True(mechanisms.IsTargetOpen("vault-gate"));
        Assert.InRange(mechanisms.TriggerRemaining("timed-b"), 0.99f, 1.01f);

        // Retrigger refreshes timer by default.
        Assert.True(mechanisms.Activate("timed-b").Changed);
        Assert.InRange(mechanisms.TriggerRemaining("timed-b"), 2.99f, 3.01f);

        // Let timer expire -> gate closes automatically.
        mechanisms.Step(3.1f);
        Assert.False(mechanisms.IsTriggerOn("timed-b"));
        Assert.False(mechanisms.IsTargetOpen("vault-gate"));

        // Pulse logic toggles target on each accepted activation, including two rapid presses of the same timed button,
        // while automatic timer expiry stays silent.
        mechanisms.AddTrigger(new MechanismTriggerSpec("button-1", TriggerMode.TimedReset, ResetAfter: 1.0f));
        mechanisms.AddTrigger(new MechanismTriggerSpec("button-2", TriggerMode.TimedReset, ResetAfter: 1.0f));
        mechanisms.AddTarget(new MechanismTargetSpec("portcullis", TargetKind.Gate, LinkLogic.ToggleOnPulse));
        mechanisms.Link("button-1", "portcullis");
        mechanisms.Link("button-2", "portcullis");

        Assert.True(mechanisms.Activate("button-1").Changed);
        Assert.True(mechanisms.IsTargetOpen("portcullis"));
        mechanisms.Step(0.3f);
        // Second rapid press of the same timed button refreshes timer AND toggles ToggleOnPulse target shut!
        Assert.True(mechanisms.Activate("button-1").Changed);
        Assert.False(mechanisms.IsTargetOpen("portcullis"));
        Assert.InRange(mechanisms.TriggerRemaining("button-1"), 0.99f, 1.01f);
        // Automatic expiry stays silent (does not toggle back open).
        mechanisms.Step(1.5f);
        Assert.False(mechanisms.IsTriggerOn("button-1"));
        Assert.False(mechanisms.IsTargetOpen("portcullis"));

        mechanisms.Activate("button-2");
        Assert.True(mechanisms.IsTargetOpen("portcullis"));
        mechanisms.Step(1.5f);
        Assert.True(mechanisms.IsTargetOpen("portcullis")); // Stays open after pulse button resets!
        mechanisms.Activate("button-2");
        Assert.False(mechanisms.IsTargetOpen("portcullis"));
    }

    [Fact]
    public void Secret_catch_and_hidden_door_never_leak_before_discovery_and_work_through_Uses() => Bed.Run(Wall, bed =>
    {
        ClosedWays ways = new();
        Barriers barriers = new(bed.Engine.Spatial, bed.Session, new ShutDoors(ways));
        Cottage game = new(barriers, ways);
        game.Walk(game.Player, new Vector3(0, 0, 1));

        Mechanisms mechanisms = new(ways);
        mechanisms.AddTrigger(new MechanismTriggerSpec("secret-catch", TriggerMode.Toggle, Hidden: true));
        mechanisms.AddTarget(new MechanismTargetSpec("hidden-door", TargetKind.HiddenDoor, Hidden: true, DirectUse: true, RevealWhenOpened: false) { Way = PassageWay });
        mechanisms.Link("secret-catch", "hidden-door");

        Shape catchShape = new(new Extent(new(-0.15f, 0.8f, -0.15f), new(0.15f, 1.2f, 0.15f)));
        Shape doorShape = new(new Extent(new(-0.7f, 0f, -0.15f), new(0.7f, 2.5f, 0.15f)));
        Assert.True(game.Things.Add("secret-catch", Cottage.Spot(new Vector3(-0.6f, 0, 0.35f), 0f), catchShape,
            actor => actor.Give(new MechanismTriggerPart(mechanisms, "secret-catch", new Use(Pull, "Pull hidden catch")))));
        Assert.True(game.Things.Add("hidden-door", Cottage.Spot(Vector3.Zero, 0f), doorShape,
            actor => actor.Give(new MechanismTargetPart(mechanisms, "hidden-door", new Use(Push, "Push hidden door"), new Use(Push, "Close hidden door")))));

        // Before discovery: hidden trigger & hidden door expose zero visibility, zero uses, zero facts, and return NotFound!
        Assert.False(mechanisms.IsVisible("secret-catch"));
        Assert.False(mechanisms.IsVisible("hidden-door"));
        Assert.Equal(MechanismStop.NotFound, mechanisms.Activate("secret-catch").Stop);
        Assert.Equal(MechanismStop.NotFound, mechanisms.OperateTarget("hidden-door").Stop);

        List<Fact> facts = [];
        game.Things.Describe("secret-catch", facts);
        game.Things.Describe("hidden-door", facts);
        Assert.Empty(facts);
        Assert.NotNull(game.Uses.WouldRefuse(game.Player, "secret-catch", "pull"));
        Assert.NotNull(game.Uses.WouldRefuse(game.Player, "hidden-door", "push"));

        // Discover the hidden door -> now usable directly through Uses and unblocks barriers!
        Assert.True(mechanisms.Discover("hidden-door"));
        Assert.False(mechanisms.Discover("hidden-door")); // Idempotent
        Assert.True(mechanisms.IsVisible("hidden-door"));
        Assert.False(mechanisms.IsVisible("secret-catch")); // Catch is still secret!

        Assert.Null(game.Uses.WouldRefuse(game.Player, "hidden-door", "push"));
        Assert.Null(game.Uses.Begin(game.Player, "hidden-door", "push"));
        Assert.False(mechanisms.IsTargetBlocking("hidden-door"));
        Assert.False(barriers.Stops(Reaching.Body, new(0, 1.2f, 2), new(0, 1.2f, -2)));

        // Discover the secret catch -> now offers use and shows state.
        Assert.True(mechanisms.Discover("secret-catch"));
        facts.Clear();
        game.Things.Describe("secret-catch", facts);
        Assert.Single(facts);
        Assert.Null(game.Uses.WouldRefuse(game.Player, "secret-catch", "pull"));
    });

    [Fact]
    public void Save_and_restore_preserves_states_timers_discovery_and_blocked_ways()
    {
        ClosedWays ways1 = new();
        Mechanisms first = new(ways1);
        first.AddTrigger(new MechanismTriggerSpec("catch", TriggerMode.TimedReset, ResetAfter: 5f, Hidden: true));
        first.AddTarget(new MechanismTargetSpec("wall", TargetKind.MovingWall, TravelSeconds: 2f, Hidden: true, PassableAt: 0.5f) { Way = PassageWay });
        first.Link("catch", "wall");

        first.Discover("catch");
        first.Activate("catch");
        first.Step(1.2f); // progress = 0.6 (passable!), remaining = 3.8s

        MechanismsState saved = StateSnapshot.RoundTrip(first.Read(), SavedJson.Default.MechanismsState);

        ClosedWays ways2 = new();
        Mechanisms restored = new(ways2);
        restored.AddTrigger(new MechanismTriggerSpec("catch", TriggerMode.TimedReset, ResetAfter: 5f, Hidden: true));
        restored.AddTarget(new MechanismTargetSpec("wall", TargetKind.MovingWall, TravelSeconds: 2f, Hidden: true, PassableAt: 0.5f) { Way = PassageWay });
        restored.Link("catch", "wall");
        restored.Restore(saved);

        Assert.True(restored.IsVisible("catch"));
        Assert.True(restored.IsVisible("wall"));
        Assert.True(restored.IsTriggerOn("catch"));
        Assert.InRange(restored.TriggerRemaining("catch"), 3.79f, 3.81f);
        Assert.InRange(restored.TargetProgress("wall"), 0.59f, 0.61f);
        Assert.False(restored.IsTargetBlocking("wall"));
        Assert.False(Assert.Single(ways2.All).Shut);

        // Step(4.0f) sub-steps to expiry at 3.8s (wall finishes opening to 1.0) and then closes for only 0.2s -> 0.9 (still passable!).
        restored.Step(4.0f);
        Assert.False(restored.IsTriggerOn("catch"));
        Assert.InRange(restored.TargetProgress("wall"), 0.89f, 0.91f);
        Assert.False(restored.IsTargetBlocking("wall"));
        Assert.False(Assert.Single(ways2.All).Shut);

        // Stepping another 1.0s brings progress to 0.4 (< PassableAt 0.5) -> closes and republishes Shut = true to ClosedWays!
        restored.Step(1.0f);
        Assert.InRange(restored.TargetProgress("wall"), 0.39f, 0.41f);
        Assert.True(restored.IsTargetBlocking("wall"));
        Assert.True(Assert.Single(ways2.All).Shut);
    }

    [Fact]
    public void Stepping_mechanisms_allocates_nothing()
    {
        ClosedWays ways = new();
        Mechanisms mechanisms = new(ways);
        mechanisms.AddTrigger(new MechanismTriggerSpec("timer", TriggerMode.TimedReset, ResetAfter: 100f));
        mechanisms.AddTarget(new MechanismTargetSpec("wall", TargetKind.MovingWall, TravelSeconds: 50f) { Way = PassageWay });
        mechanisms.Link("timer", "wall");
        mechanisms.Activate("timer");
        mechanisms.Step(0.016f);

        Memory.None(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) mechanisms.Step(0.016f);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    }
}
