using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Holding;
using RustyWorlds.Roads;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Handling;

/// <summary>
/// Real-Engine tests for <see cref="Carrying"/>, <see cref="Carryable"/> and <see cref="CarryActions"/>:
/// lifting, carrying through narrow doorways, blocked hands, stacking &amp; support removal, full landings, throwing at walls
/// and shut doors, actor impact through <see cref="Harm"/> (including protected actors), two independent hands, saves across
/// all phases, unloaded ground, place transfer, origin rebase, <see cref="Journeys.LiesAcross"/>, <see cref="Blasts"/> fuse
/// composition, non-box carryable subjects, and zero-allocation steady-state stepping.
/// </summary>
public sealed class CarryingTests
{
    private const float Dt = 1f / 60f;
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private sealed class TestCarryRules : ICarryRules
    {
        internal Dictionary<string, CarrySpec> Specs { get; } = new(StringComparer.Ordinal);
        internal float MaxLiftMass { get; set; } = 30f;
        internal Func<ActorId, string, CarryAction, string?>? ActPolicy { get; set; }
        internal Func<ActorId, Hands, bool>? HandsPolicy { get; set; }
        internal Func<CarryImpact, Blow?>? BlowPolicy { get; set; }
        internal Action<CarryImpact>? ImpactHook { get; set; }
        internal List<CarryImpact> Impacts { get; } = [];
        internal List<(ActorId Carrier, string Id, CarryLostReason Reason)> Lost { get; } = [];
        internal List<(string Id, CarryPhase From, CarryPhase To)> Transitions { get; } = [];
        internal List<(ActorId Carrier, string Id, Spot From, Spot Now)> CarriedMoves { get; } = [];

        public CarrySpec SpecOf(string id) =>
            Specs.TryGetValue(id, out CarrySpec s) ? s : new CarrySpec(new Vector3(0.22f, 0.22f, 0.22f), 5f, Hands.Both);

        public string? WhyCannotLift(ActorId carrier, string id, in CarrySpec spec) =>
            spec.Mass > MaxLiftMass ? "It is too heavy to lift." : null;

        public string? WhyCannotAct(ActorId carrier, string id, CarryAction action) =>
            ActPolicy?.Invoke(carrier, id, action);

        public bool HandsAvailable(ActorId carrier, Hands hands) =>
            HandsPolicy?.Invoke(carrier, hands) ?? true;

        public Blow? BlowOf(in CarryImpact impact) => BlowPolicy?.Invoke(impact);

        public void OnImpact(in CarryImpact impact)
        {
            Impacts.Add(impact);
            ImpactHook?.Invoke(impact);
        }

        public void OnCarried(ActorId carrier, string id, in Spot liftedFrom, in Spot now) =>
            CarriedMoves.Add((carrier, id, liftedFrom, now));

        public void OnLostCarry(ActorId carrier, string id, CarryLostReason reason, string? message) =>
            Lost.Add((carrier, id, reason));

        public void OnStateChanged(string id, CarryPhase from, CarryPhase to, in CarryPose pose) =>
            Transitions.Add((id, from, to));
    }

    private sealed class RoomPlaces : IRosterRules
    {
        internal Dictionary<string, Ground> Grounds { get; } = new(StringComparer.Ordinal);
        internal Dictionary<string, Vector3> Offsets { get; } = new(StringComparer.Ordinal);

        public Ground GroundAt(in Spot spot) => Grounds.GetValueOrDefault(spot.Place, Ground.Ready);
        public Vector3 SceneOffset(string place) => Offsets.GetValueOrDefault(place, Vector3.Zero);
        public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
        public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    }

    private static CarryHand Hand(ActorId who, Vector3 feet, Vector3 forward, bool alive = true, bool interrupted = false)
    {
        Vector3 dir = Vector3.Normalize(forward);
        return new CarryHand(who, feet + Vector3.UnitY * 1.55f, dir, feet, Facing.Yaw(dir), alive, interrupted);
    }

    private static void StepMany(Carrying carrying, in CarryHand hand, int count, ulong collisionVersion = 0)
    {
        for (int i = 0; i < count; i++) carrying.Step(Dt, hand, collisionVersion);
    }

    [Fact]
    public void Lift_carry_through_narrow_doorway_put_down_on_support_remove_support_and_throw_at_wall()
    {
        // Wall at Z = -3 with a 1.1 m narrow doorway (X in [-0.55, 0.55]), plus far wall at Z = -8.
        Solid[] walls =
        [
            new(new(-8, 0, -3.2f), new(-0.55f, 3, -2.8f)),
            new(new(0.55f, 0, -3.2f), new(8, 3, -2.8f)),
            new(new(-8, 0, -8.3f), new(8, 3, -8.0f)),
        ];

        Bed.Run(walls, bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            rules.Specs["crate-1"] = new CarrySpec(new(0.25f, 0.25f, 0.25f), 8f, Hands.Both, HoldDistance: 1.15f);
            rules.Specs["crate-2"] = new CarrySpec(new(0.22f, 0.22f, 0.22f), 5f, Hands.Both, HoldDistance: 1.15f);
            rules.Specs["heavy"] = new CarrySpec(new(0.32f, 0.32f, 0.32f), 60f, Hands.Both);

            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);
            carrying.Track("crate-1", new Spot("hall", new(0, 0, -0.8f)));
            carrying.Track("crate-2", new Spot("hall", new(0, 0.50f, -0.8f)));
            carrying.Track("heavy", new Spot("hall", new(1.2f, 0, -0.8f)));

            CarryHand start = Hand(player, new(0, 0, 0.5f), -Vector3.UnitZ);
            StepMany(carrying, start, 5);

            // Heavy box is refused by game rule.
            CarryResult heavyAttempt = carrying.Lift("heavy", Hand(player, new(1.2f, 0, 0.5f), -Vector3.UnitZ));
            Assert.False(heavyAttempt.Succeeded);
            Assert.Equal("It is too heavy to lift.", heavyAttempt.WhyNot);

            // Lift upper crate from the stack.
            Assert.True(carrying.Lift("crate-2", start).Succeeded);
            Assert.Equal(Hands.Both, carrying.OccupiedHands(player));
            Assert.True(carrying.TryGetPose("crate-2", out CarryPose lifted));
            Assert.Equal(CarryPhase.Held, lifted.Phase);

            // Walk forward through the narrow doorway (Z: 0.5 -> -4.5) and turn.
            for (int step = 0; step < 90; step++)
            {
                float z = float.Lerp(0.5f, -4.5f, (step + 1) / 90f);
                carrying.Step(Dt, Hand(player, new(0, 0, z), -Vector3.UnitZ));
            }
            Assert.Equal("crate-2", carrying.CarriedBy(player));
            Assert.True(carrying.TryGetPose("crate-2", out CarryPose beyondDoor));
            Assert.True(beyondDoor.Centre.Z < -4.0f, $"Crate did not pass doorway: {beyondDoor.Centre}");

            // Turn back toward crate-1, walk back through doorway and set crate-2 back down ON TOP of crate-1.
            for (int step = 0; step < 90; step++)
            {
                float z = float.Lerp(-4.5f, 0.5f, (step + 1) / 90f);
                carrying.Step(Dt, Hand(player, new(0, 0, z), Vector3.UnitZ));
            }
            CarryHand atStack = Hand(player, new(0, 0, 0.5f), Vector3.Normalize(new Vector3(0, 0.50f, -0.8f) - new Vector3(0, 1.55f, 0.5f)));
            StepMany(carrying, atStack, 15);
            CarryResult placed = carrying.PutDown(atStack);
            Assert.True(placed.Succeeded, placed.WhyNot);
            Assert.Equal(Hands.None, carrying.OccupiedHands(player));
            StepMany(carrying, atStack, 60);

            Assert.True(carrying.TryGetPose("crate-2", out CarryPose onStack));
            Assert.Equal(CarryPhase.Settled, onStack.Phase);
            Assert.Equal("crate-1", onStack.SupportId);
            Assert.InRange(onStack.Foot.Y, 0.45f, 0.56f);

            // Remove support (lift crate-1 out from under crate-2): crate-2 falls onto the floor and settles cleanly.
            CarryHand aimLower = Hand(player, new(0, 0, 0.5f), Vector3.Normalize(new Vector3(0, 0.25f, -0.8f) - new Vector3(0, 1.55f, 0.5f)));
            Assert.True(carrying.Lift("crate-1", aimLower).Succeeded);
            // Step away with crate-1 so crate-2 drops clear to floor.
            for (int step = 0; step < 40; step++)
                carrying.Step(Dt, Hand(player, new(2.5f, 0, 0.5f), Vector3.UnitX));
            StepMany(carrying, Hand(player, new(2.5f, 0, 0.5f), Vector3.UnitX), 90);

            Assert.True(carrying.TryGetPose("crate-2", out CarryPose dropped));
            Assert.Equal(CarryPhase.Settled, dropped.Phase);
            Assert.InRange(dropped.Foot.Y, -0.05f, 0.06f);

            // Put crate-1 down, lift crate-2 again, walk back through the doorway, and throw it at the far wall (Z = -8).
            Assert.True(carrying.PutDown(Hand(player, new(2.5f, 0, 0.5f), Vector3.Normalize(new(1, -0.7f, 0)))).Succeeded);
            CarryHand relift = Hand(player, new(dropped.Centre.X, 0, dropped.Centre.Z + 1.1f), -Vector3.UnitZ);
            StepMany(carrying, relift, 5);
            Assert.True(carrying.Lift("crate-2", relift).Succeeded);
            for (int step = 0; step < 90; step++)
            {
                float x = float.Lerp(dropped.Centre.X, 0f, MathF.Min(1f, (step + 1) / 25f));
                float z = float.Lerp(dropped.Centre.Z + 1.1f, -5.0f, (step + 1) / 90f);
                carrying.Step(Dt, Hand(player, new(x, 0, z), -Vector3.UnitZ));
            }
            CarryHand atFarWall = Hand(player, new(0, 0, -5.0f), -Vector3.UnitZ);
            StepMany(carrying, atFarWall, 15);

            int impactsBeforeThrow = rules.Impacts.Count;
            Assert.True(carrying.Throw(atFarWall).Succeeded);
            // One release only: second release/throw refuses.
            Assert.False(carrying.Release(atFarWall).Succeeded);
            Assert.False(carrying.Throw(atFarWall).Succeeded);

            StepMany(carrying, atFarWall, 180);
            Assert.True(carrying.TryGetPose("crate-2", out CarryPose landed));
            Assert.Equal(CarryPhase.Settled, landed.Phase);
            Assert.True(landed.Centre.Z > -8.0f, $"Thrown crate tunneled through wall: {landed.Centre}");
            Assert.InRange(landed.Foot.Y, -0.05f, 0.08f);
            Assert.True(rules.Impacts.Count > impactsBeforeThrow, "Expected wall impact to be reported.");
            // No duplicated impact on further settled steps.
            int impactsAfterSettle = rules.Impacts.Count;
            StepMany(carrying, atFarWall, 60);
            Assert.Equal(impactsAfterSettle, rules.Impacts.Count);
        });
    }

    [Fact]
    public void Blocked_hand_cannot_lift_through_wall_or_shut_door_and_thrown_crate_stops_at_shut_door()
    {
        Solid[] walls = [new(new(-5, 0, -2.1f), new(5, 3, -1.9f))];
        Bed.Run(walls, bed =>
        {
            RoomPlaces places = new();
            SimpleDoors ways = new();
            ShutDoors shutDoors = new(ways);
            Barriers barriers = new(bed.Engine.Spatial, bed.Session, shutDoors);
            TestCarryRules rules = new();
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);

            // Crate behind solid wall at Z = -2.6, player at Z = -1.1.
            carrying.Track("behind-wall", new Spot("hall", new(0, 0, -2.6f)));
            CarryResult wallRefusal = carrying.Lift("behind-wall", Hand(player, new(0, 0, -1.1f), -Vector3.UnitZ));
            Assert.False(wallRefusal.Succeeded);
            Assert.Contains("between", wallRefusal.WhyNot!, StringComparison.OrdinalIgnoreCase);

            // Shut door at Z = 2.0 (in open space on player's side of wall).
            ways.Add(new Door(9001, new(-1f, 0f, 1.93f), new(1f, 2f, 2.07f), Shut: true));
            carrying.Track("behind-door", new Spot("hall", new(0, 0, 2.7f)));
            CarryResult doorRefusal = carrying.Lift("behind-door", Hand(player, new(0, 0, 1.1f), Vector3.UnitZ));
            Assert.False(doorRefusal.Succeeded);
            Assert.Contains("between", doorRefusal.WhyNot!, StringComparison.OrdinalIgnoreCase);

            // Throw another crate directly at the shut door from Z = 0.0 toward +Z.
            carrying.Track("thrown", new Spot("hall", new(0, 0, 0.9f)));
            CarryHand thrower = Hand(player, new(0, 0, -0.2f), Vector3.UnitZ);
            StepMany(carrying, thrower, 4);
            Assert.True(carrying.Lift("thrown", thrower).Succeeded);
            StepMany(carrying, thrower, 15);
            Assert.True(carrying.Throw(thrower).Succeeded);
            StepMany(carrying, thrower, 120);

            Assert.True(carrying.TryGetPose("thrown", out CarryPose stopped));
            Assert.True(stopped.Centre.Z < 2.0f, $"Crate tunneled through shut door: {stopped.Centre}");
            Assert.NotEmpty(rules.Impacts);
        });
    }

    [Fact]
    public void Full_landing_refuses_put_down_recoverably_and_interrupted_carrier_or_lost_reach_releases_once()
    {
        // Tight stall (0.70 m wide, running from Z = -1.2 to Z = 1.6) narrower than the 0.84 m crate so no placement fits.
        Solid[] walls =
        [
            new(new(-3, 0, -1.2f), new(3, 3, -0.8f)),
            new(new(-1.2f, 0, -1.2f), new(-0.35f, 3, 1.6f)),
            new(new(0.35f, 0, -1.2f), new(1.2f, 3, 1.6f)),
            new(new(-1.2f, 0.95f, -1.2f), new(1.2f, 1.4f, 0.35f)),
        ];
        Bed.Run(walls, bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            rules.Specs["big"] = new CarrySpec(new(0.42f, 0.42f, 0.42f), 6f, Hands.Both, HoldDistance: 1.0f);
            rules.Specs["blocker"] = new CarrySpec(new(0.30f, 0.30f, 0.30f), 6f, Hands.Both);
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);

            carrying.Track("big", new Spot("hall", new(0, 0, 2.4f)));
            carrying.Track("blocker", new Spot("hall", new(0, 0, -0.35f)));
            CarryHand atBig = Hand(player, new(0, 0, 3.6f), -Vector3.UnitZ);
            StepMany(carrying, atBig, 5);
            Assert.True(carrying.Lift("big", atBig).Succeeded);

            // Stand inside the tight stall aiming into it where side walls + ceiling + blocker leave no room.
            CarryHand crammed = Hand(player, new(0, 0, 0.7f), Vector3.Normalize(new(0, -0.55f, -1)));
            CarryResult full = carrying.PutDown(crammed);
            Assert.False(full.Succeeded);
            Assert.Equal("big", carrying.CarriedBy(player)); // Still held and recoverable!

            // Interrupted carrier (knocked down / hit) drops it cleanly once.
            carrying.Step(Dt, Hand(player, new(0, 0, 2.7f), -Vector3.UnitZ, alive: true, interrupted: true));
            Assert.Null(carrying.CarriedBy(player));
            Assert.Equal(Hands.None, carrying.OccupiedHands(player));
            Assert.Single(rules.Lost);
            Assert.Equal(CarryLostReason.Interrupted, rules.Lost[0].Reason);

            // Further interrupted steps never double-release.
            carrying.Step(Dt, Hand(player, new(0, 0, 2.7f), -Vector3.UnitZ, alive: false, interrupted: true));
            Assert.Single(rules.Lost);
        });
    }

    [Fact]
    public void Two_independent_hands_and_HeldHands_composition()
    {
        Bed.Run([], bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            rules.Specs["jar-a"] = new CarrySpec(new(0.12f, 0.15f, 0.12f), 1.5f, Hands.Right);
            rules.Specs["jar-b"] = new CarrySpec(new(0.12f, 0.15f, 0.12f), 1.5f, Hands.Left);
            rules.Specs["jar-either"] = new CarrySpec(new(0.12f, 0.15f, 0.12f), 1.5f, Hands.None);
            rules.Specs["barrel"] = new CarrySpec(new(0.28f, 0.35f, 0.28f), 12f, Hands.Both);

            // Compose with HeldHands: right hand holds a pistol while left hand is free.
            HeldHands heldHands = new(item => item is null ? HeldItemSpec.Empty : new HeldItemSpec { Occupies = Hands.Right });
            heldHands.Equip(Hands.Right, "pistol");
            rules.HandsPolicy = (_, needed) =>
            {
                if ((needed & Hands.Right) != 0 && heldHands.ShownOf(Hands.Right) is not null) return false;
                if ((needed & Hands.Left) != 0 && heldHands.ShownOf(Hands.Left) is not null) return false;
                return true;
            };

            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);
            carrying.Track("jar-a", new Spot("hall", new(0, 0, -1f)));
            carrying.Track("jar-b", new Spot("hall", new(0.5f, 0, -1f)));
            carrying.Track("jar-either", new Spot("hall", new(0.25f, 0, -1f)));
            carrying.Track("barrel", new Spot("hall", new(-0.6f, 0, -1f)));

            CarryHand hand = Hand(player, new(0, 0, 0.2f), -Vector3.UnitZ);
            StepMany(carrying, hand, 4);

            // Right hand holds pistol -> either-hand jar (TakesHands = Hands.None) falls back to the free left hand!
            Assert.True(carrying.Lift("jar-either", hand).Succeeded);
            Assert.Equal(Hands.Left, carrying.OccupiedHands(player));
            Assert.Equal("pistol", heldHands.ShownOf(Hands.Right));
            Assert.True(carrying.Release(hand, "jar-either").Succeeded);

            // Right hand holds pistol -> cannot lift right-hand jar or two-handed barrel, CAN lift left-hand jar!
            Assert.False(carrying.Lift("jar-a", hand).Succeeded);
            Assert.False(carrying.Lift("barrel", hand).Succeeded);
            Assert.True(carrying.Lift("jar-b", hand).Succeeded);
            Assert.Equal(Hands.Left, carrying.OccupiedHands(player));

            // Stow pistol -> right hand becomes free and can carry jar-a independently while left still holds jar-b!
            heldHands.Equip(Hands.Right, null);
            Assert.True(carrying.Lift("jar-a", hand).Succeeded);
            Assert.Equal(Hands.Both, carrying.OccupiedHands(player));

            // Release both -> barrel now lifts cleanly and occupies both hands.
            Assert.True(carrying.Release(hand, "jar-a").Succeeded);
            Assert.True(carrying.Release(hand, "jar-b").Succeeded);
            Assert.Equal(Hands.None, carrying.OccupiedHands(player));
            Assert.True(carrying.Lift("barrel", hand).Succeeded);
            Assert.Equal(Hands.Both, carrying.OccupiedHands(player));
        });
    }

    [Fact]
    public void Save_and_restore_across_held_airborne_and_settled_preserves_state_without_duplicate_impact()
    {
        Solid[] walls = [new(new(-6, 0, -5.2f), new(6, 3, -5.0f))];
        Bed.Run(walls, bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            ActorId player = new(1);

            string heldJson, airborneJson, settledJson;
            int impactsBeforeSave;

            using (Carrying first = new(bed.Engine.Dynamics, barriers, places, rules))
            {
                first.Track("box", new Spot("hall", new(0, 0, -1.0f)));
                CarryHand hand = Hand(player, new(0, 0, 0.2f), -Vector3.UnitZ);
                StepMany(first, hand, 4);

                // Save while HELD.
                Assert.True(first.Lift("box", hand).Succeeded);
                StepMany(first, hand, 12);
                heldJson = JsonSerializer.Serialize(first.Read(), Json);

                // Throw and save while AIRBORNE (mid-flight before hitting wall at Z = -5).
                Assert.True(first.Throw(hand).Succeeded);
                StepMany(first, hand, 5);
                Assert.True(first.TryGetPose("box", out CarryPose midFlight));
                Assert.Equal(CarryPhase.Airborne, midFlight.Phase);
                airborneJson = JsonSerializer.Serialize(first.Read(), Json);

                // Let it hit the wall and settle, then save while SETTLED.
                StepMany(first, hand, 180);
                Assert.True(first.TryGetPose("box", out CarryPose rested));
                Assert.Equal(CarryPhase.Settled, rested.Phase);
                impactsBeforeSave = rules.Impacts.Count;
                Assert.True(impactsBeforeSave >= 1);
                settledJson = JsonSerializer.Serialize(first.Read(), Json);
            }

            // 1. Restore HELD save.
            TestCarryRules rHeld = new();
            using (Carrying restoredHeld = new(bed.Engine.Dynamics, barriers, places, rHeld))
            {
                restoredHeld.Restore(JsonSerializer.Deserialize<CarryState>(heldJson, Json)!);
                Assert.Equal("box", restoredHeld.CarriedBy(player));
                Assert.Equal(Hands.Both, restoredHeld.OccupiedHands(player));
                Assert.True(restoredHeld.TryGetPose("box", out CarryPose p));
                Assert.Equal(CarryPhase.Held, p.Phase);
                Assert.NotNull(p.LiftedFrom);
            }

            // 2. Restore AIRBORNE save: completes flight, hits wall once, settles cleanly.
            TestCarryRules rAir = new();
            using (Carrying restoredAir = new(bed.Engine.Dynamics, barriers, places, rAir))
            {
                restoredAir.Restore(JsonSerializer.Deserialize<CarryState>(airborneJson, Json)!);
                Assert.True(restoredAir.TryGetPose("box", out CarryPose p));
                Assert.Equal(CarryPhase.Airborne, p.Phase);
                Assert.True(p.LinearVelocity.Z < -1f);
                StepMany(restoredAir, Hand(player, new(0, 0, 0.2f), -Vector3.UnitZ), 180);
                Assert.True(restoredAir.TryGetPose("box", out CarryPose after));
                Assert.Equal(CarryPhase.Settled, after.Phase);
                Assert.NotEmpty(rAir.Impacts);
            }

            // 3. Restore SETTLED save: stays settled with ZERO duplicated impacts.
            TestCarryRules rSettled = new();
            using (Carrying restoredSettled = new(bed.Engine.Dynamics, barriers, places, rSettled))
            {
                restoredSettled.Restore(JsonSerializer.Deserialize<CarryState>(settledJson, Json)!);
                StepMany(restoredSettled, Hand(player, new(0, 0, 0.2f), -Vector3.UnitZ), 60);
                Assert.True(restoredSettled.TryGetPose("box", out CarryPose p));
                Assert.Equal(CarryPhase.Settled, p.Phase);
                Assert.Empty(rSettled.Impacts);
            }
        });
    }

    [Fact]
    public void Unloaded_floor_is_not_open_air_and_returning_restores_contents_owner_and_followed_history()
    {
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            Cottage game = new(barriers: barriers, owners: new FixedOwnerRules());
            TestCarryRules rules = new();
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, game.Village, rules, things: game.Things, roster: game.Village.Roster);

            // Add an owned crate with a followed ring inside.
            Assert.True(game.Things.Add("crate", new Spot(Hamlet.Gate, new(0, 0, -1.2f)), new Shape(new Extent(new(-0.22f, 0, -0.22f), new(0.22f, 0.44f, 0.22f))), thing =>
            {
                thing.Give(new Loose())
                    .Give(new Carryable(carrying, who => Hand(who, game.Village.Roster.StandingOf(who).Feet, -Vector3.UnitZ)))
                    .Give(game.Larder.Chest((Larder.Ring, 1)))
                    .Give(new Belongs(game.Ownership!, Owner.Of("merchant")));
            }));

            // Open once so the ring is materialized inside the crate, then follow it in Histories.
            Assert.Null(game.Uses.Begin(game.Player, "crate", "search"));
            Assert.True(game.Contents.TryGet("crate", out HoldsThings? crateHolds));
            Lot ringLot = Assert.Single(crateHolds.Lots);
            Assert.True(game.Contents.Follow("the heirloom ring", ringLot, new Cause("packed")));
            Assert.Equal(Owner.Of("merchant"), game.Ownership!.Of("crate"));

            CarryHand playerHand = Hand(game.Player, new(0, 0, 0), -Vector3.UnitZ);
            StepMany(carrying, playerHand, 10);

            // Unload the place while the crate is settled AND remove the floor collision under it: unloaded floor must NOT drop the crate!
            game.Village.Grounds[Hamlet.Gate] = Ground.Elsewhere;
            game.Things.LeaveAll(Hamlet.Gate);
            bed.Lay(new Solid(new(500, -1, 500), new(502, 0, 502))); // No floor under the crate while unloaded.
            StepMany(carrying, playerHand, 120);

            Assert.True(carrying.TryGetPose("crate", out CarryPose whileUnloaded));
            Assert.Equal(CarryPhase.Settled, whileUnloaded.Phase);
            Assert.False(whileUnloaded.Simulated);
            Assert.InRange(whileUnloaded.Foot.Y, -0.05f, 0.05f);

            // Return after unloading: floor and place come back, crate keeps exact contents, owner and followed history!
            bed.Lay(new Solid(new(-20, -1, -20), new(20, 0, 20)));
            game.Village.Grounds.Clear();
            Assert.True(game.Things.Add("crate", new Spot(Hamlet.Gate, new(0, 0, -1.2f)), new Shape(new Extent(new(-0.22f, 0, -0.22f), new(0.22f, 0.44f, 0.22f))), thing =>
            {
                thing.Give(new Loose())
                    .Give(new Carryable(carrying, who => Hand(who, game.Village.Roster.StandingOf(who).Feet, -Vector3.UnitZ)))
                    .Give(new HoldsThings(game.Contents) { Look = new(new("search", "Look inside"), "Look inside") })
                    .Give(new Belongs(game.Ownership!, Owner.Of("merchant")));
            }));
            StepMany(carrying, playerHand, 30);

            Assert.True(carrying.TryGetPose("crate", out CarryPose returned));
            Assert.Equal(CarryPhase.Settled, returned.Phase);
            Assert.InRange(returned.Foot.Y, -0.05f, 0.05f);
            Assert.Equal(Owner.Of("merchant"), game.Ownership.Of("crate"));
            Assert.True(game.Contents.TryGet("crate", out HoldsThings? restoredHolds));
            Assert.Single(restoredHolds.Lots);

            // Carry the crate across to a second place (Hamlet.Mill) and verify Histories knows its new place!
            Assert.True(carrying.Lift("crate", playerHand).Succeeded);
            StepMany(carrying, playerHand, 10);
            Assert.Equal(1, carrying.CarryAcross(game.Player, new Spot(Hamlet.Mill, new(5, 0, 0)), new(5, 1.55f, 0), -Vector3.UnitZ));
            game.Things.LeaveAll(Hamlet.Gate); // Leaving old place must not drop the held crate!
            Assert.True(game.Things.TryGet("crate", out Usable _));
            Assert.Equal(Hamlet.Mill, game.Things.WhereIs("crate")!.Value.Place);
            History ringHistory = Assert.Single(game.Larder.Histories.All);
            Assert.Equal("the heirloom ring", ringHistory.Name);
            Assert.Equal(Hamlet.Mill, game.Contents.WhereIs(ringHistory.Last.In!.Value)!.Value.Place);
        });
    }

    [Fact]
    public void Origin_rebase_keeps_held_airborne_and_settled_boxes_without_drift()
    {
        Bed.Run([], bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);

            carrying.Track("settled", new Spot("hall", new(2, 0, -2)));
            carrying.Track("held", new Spot("hall", new(0, 0, -1)));
            carrying.Track("flying", new Spot("hall", new(-1, 0, -1)));

            CarryHand hand = Hand(player, new(0, 0, 0.2f), -Vector3.UnitZ);
            StepMany(carrying, hand, 4);
            Assert.True(carrying.Lift("flying", hand).Succeeded);
            Assert.True(carrying.Throw(hand).Succeeded);
            StepMany(carrying, hand, 3);
            Assert.True(carrying.Lift("held", hand).Succeeded);
            StepMany(carrying, hand, 6);

            Assert.True(carrying.TryGetPose("settled", out CarryPose settledBefore));
            Assert.True(carrying.TryGetPose("flying", out CarryPose flyingBefore));

            // Rebase Engine Spatial origin by (10, 0, 0) -> localDelta = (-10, 0, 0).
            WorldOriginReadout now = bed.Engine.WorldOrigin.Read(new WorldOriginReadRequest(bed.Session));
            using WorldOriginPrepared prep = bed.Engine.WorldOrigin.Prepare(new WorldOriginPrepareRequest(bed.Session, now.CellX + 10, now.CellY, now.CellZ, default));
            WorldOriginCommitReceipt receipt = bed.Engine.WorldOrigin.Commit(new WorldOriginCommitRequest(prep));
            places.Offsets["hall"] = receipt.LocalDelta;
            carrying.RebaseOrigin(receipt);

            Assert.True(carrying.TryGetPose("settled", out CarryPose settledAfter));
            Assert.Equal(settledBefore.Spot.Feet.X, settledAfter.Spot.Feet.X, 0.05f);
            Assert.Equal(settledBefore.Centre.X + receipt.LocalDelta.X, settledAfter.Centre.X, 0.05f);

            CarryHand rebasedHand = Hand(player, new Vector3(0, 0, 0.2f) + receipt.LocalDelta, -Vector3.UnitZ);
            StepMany(carrying, rebasedHand, 10);
            Assert.Equal("held", carrying.CarriedBy(player));
            Assert.True(carrying.TryGetPose("flying", out CarryPose flyingAfter));
            Assert.True(flyingAfter.Centre.X < flyingBefore.Centre.X - 5f);
        });
    }

    [Fact]
    public void Thrown_crate_hitting_actor_goes_through_Harm_and_keeps_protected_actor_alive()
    {
        Bed.Run([], bed =>
        {
            Hamlet hamlet = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new()
            {
                BlowPolicy = impact => new Blow(impact.Mass * impact.ImpactSpeed * 2.0, "thrown crate", impact.ThrownBy),
            };
            rules.Specs["crate"] = new CarrySpec(new(0.24f, 0.24f, 0.24f), 10f, Hands.Both);

            ActorId thrower = hamlet.Roster.Make(ActorOrigin.Made("guard", seed: 1), new Spot(Hamlet.Gate, new(0, 0, 2)));
            ActorId protectedVillager = hamlet.Roster.Make(ActorOrigin.Made("guard", seed: 2), new Spot(Hamlet.Gate, new(0, 0, -1.2f)));
            ActorId unprotectedBandit = hamlet.Roster.Make(ActorOrigin.Made("guard", seed: 3), new Spot(Hamlet.Gate, new(3, 0, -1.2f)));
            hamlet.Safe = who => who == protectedVillager;
            hamlet.Roster.Step(0);

            using Carrying carrying = new(bed.Engine.Dynamics, barriers, hamlet, rules, roster: hamlet.Roster, harm: hamlet.Harm);
            carrying.Track("crate", new Spot(Hamlet.Gate, new(0, 0, 1.0f)));

            // Throw at protected villager: blow is fatal in amount, but Harm keeps protected villager Down (never Dead) and attributes thrower!
            CarryHand hand = Hand(thrower, new(0, 0, 2.0f), Vector3.Normalize(new(0, -0.15f, -1)));
            StepMany(carrying, hand, 4);
            Assert.True(carrying.Lift("crate", hand).Succeeded);
            StepMany(carrying, hand, 10);
            Assert.True(carrying.Throw(hand).Succeeded);
            StepMany(carrying, hand, 60);

            CarryImpact hitProtected = Assert.Single(rules.Impacts, i => i.HitActor == protectedVillager);
            Assert.Equal(thrower, hitProtected.ThrownBy);
            Assert.Equal(10f, hitProtected.Mass);
            Assert.True(hitProtected.ImpactSpeed > 1.5f);
            Assert.Equal(Fate.Down, hamlet.Ledger.FateOf(protectedVillager));
            Assert.Contains(hamlet.Told, t => t == $"{protectedVillager} Down by {thrower}: thrown crate");

            // Same throw at unprotected bandit kills through Harm with thrower attributed.
            carrying.Track("crate-2", new Spot(Hamlet.Gate, new(3, 0, 1.0f)));
            CarryHand hand2 = Hand(thrower, new(3, 0, 2.0f), Vector3.Normalize(new(0, -0.15f, -1)));
            StepMany(carrying, hand2, 4);
            Assert.True(carrying.Lift("crate-2", hand2).Succeeded);
            StepMany(carrying, hand2, 10);
            Assert.True(carrying.Throw(hand2).Succeeded);
            StepMany(carrying, hand2, 60);

            Assert.Equal(Fate.Dead, hamlet.Ledger.FateOf(unprotectedBandit));
            Assert.Contains(hamlet.Told, t => t == $"{unprotectedBandit} Dead by {thrower}: thrown crate");
        });
    }

    [Fact]
    public void Picking_up_is_not_taking_and_OnCarried_tracks_moving_aside_vs_carrying_off()
    {
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            Cottage game = new(barriers: barriers, owners: new FixedOwnerRules());
            TestCarryRules rules = new();
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, game.Village, rules, things: game.Things);

            Assert.True(game.Things.Add("shop-crate", new Spot(Hamlet.Gate, new(0, 0, -1.0f)), new Shape(new Extent(new(-0.22f, 0, -0.22f), new(0.22f, 0.44f, 0.22f))), thing =>
            {
                thing.Give(new Loose())
                    .Give(new Carryable(carrying, who => Hand(who, game.Village.Roster.StandingOf(who).Feet, -Vector3.UnitZ)))
                    .Give(new Belongs(game.Ownership!, Owner.Of("shop")));
            }));

            // Lifting an owned crate to move it aside is NOT minded when the game's May rule only forbids taking.
            Assert.True(game.Things.TryGet("shop-crate", out Usable crateUsable));
            List<Use> offered = [];
            game.Uses.Of(game.Player, crateUsable, offered);
            Use liftUse = Assert.Single(offered);
            Assert.Equal("lift", liftUse.Verb.Name);
            Assert.False(liftUse.Minded);

            // Lift and walk 5 m away: OnCarried reports liftedFrom and live spot so the game can judge "carried off".
            Assert.Null(game.Uses.Begin(game.Player, "shop-crate", "lift"));
            Assert.Equal("shop-crate", carrying.CarriedBy(game.Player));
            for (int i = 0; i < 40; i++)
                carrying.Step(Dt, Hand(game.Player, new(0, 0, i * 0.15f), -Vector3.UnitZ));

            Assert.NotEmpty(rules.CarriedMoves);
            var last = rules.CarriedMoves[^1];
            Assert.Equal(game.Player, last.Carrier);
            Assert.True(Vector3.Distance(last.From.Feet, last.Now.Feet) > 3f);
        });
    }

    [Fact]
    public void Composes_with_Journeys_LiesAcross_Blasts_fuse_and_downed_person_carry()
    {
        Bed.Run([], bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            rules.Specs["road-box"] = new CarrySpec(new(0.3f, 0.3f, 0.3f), 8f, Hands.Both);
            rules.Specs["powder-keg"] = new CarrySpec(new(0.22f, 0.28f, 0.22f), 6f, Hands.Both);
            rules.Specs["wounded-soldier"] = new CarrySpec(new(0.35f, 0.25f, 0.75f), 22f, Hands.Both, KeepUpright: true);
            // Disallow throwing a wounded person while allowing lift, put-down and release.
            rules.ActPolicy = (_, id, act) => id == "wounded-soldier" && act == CarryAction.Throw ? "You can't throw someone." : null;

            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);

            // 1. Box placed across a road stops a Journey via Journeys.LiesAcross.
            Hamlet hamlet = new() { Near = _ => false };
            ActorId driver = hamlet.Roster.Make(ActorOrigin.Made("guard", seed: 1), new Spot(Hamlet.Gate, new(0, 0, 0)));
            Road road = new("lane", Hamlet.Gate, [new(0, 0, 0), new(20, 0, 0)]);
            Journeys journeys = new(hamlet.Ledger, hamlet.Roster, new SimpleJourneyRules());
            hamlet.Directs = (who, moment) => journeys.Where(who, moment);
            Journey wagon = journeys.SetOut("wagon-1", road, speed: 2, driver);
            carrying.Track("road-box", new Spot(Hamlet.Gate, new(10, 0, 2)));
            CarryHand atBox = Hand(player, new(10, 0, 3), -Vector3.UnitZ);
            StepMany(carrying, atBox, 4);
            Assert.True(carrying.Lift("road-box", atBox).Succeeded);
            CarryHand atRoad = Hand(player, new(10, 0, 1.1f), Vector3.Normalize(new(0, -0.75f, -1)));
            StepMany(carrying, atRoad, 15);
            Assert.True(carrying.PutDown(atRoad).Succeeded);
            StepMany(carrying, atRoad, 40);
            Assert.True(carrying.TryGetPose("road-box", out CarryPose boxOnRoad));
            journeys.LiesAcross(wagon, "a crate", boxOnRoad.Centre.X);
            hamlet.Roster.Step(20);
            journeys.SettleAt(20);
            Assert.True(wagon.At(20) <= boxOnRoad.Centre.X + 0.01);

            // 2. Armed fuse in Blasts stays running while the keg is carried and thrown, detonating once.
            Strikes strikes = new(hamlet.Ledger, hamlet.Roster, hamlet.Harm, barriers, new SilentStrikeRules());
            int detonations = 0;
            Blasts blasts = new(strikes, new CountingBlastRules(() => detonations++));
            Charge kegCharge = new(new Attack("keg", Reach: 4f, WindUp: 0, Recovery: 0)) { Fuse = 0.4f };
            carrying.Track("powder-keg", new Spot(Hamlet.Gate, new(0, 0, -1f)));
            CarryHand kegHand = Hand(player, new(0, 0, 0.2f), -Vector3.UnitZ);
            StepMany(carrying, kegHand, 4);
            Assert.True(carrying.Lift("powder-keg", kegHand).Succeeded);
            Assert.True(blasts.Lights(new Lit(kegCharge, Hamlet.Gate, new(0, 0.5f, -1f), player) { Fuse = 0.4f }));
            StepMany(carrying, kegHand, 10);
            strikes.Step(10 * Dt);
            Assert.Equal(0, detonations);
            Assert.True(carrying.Throw(kegHand).Succeeded);
            for (int i = 0; i < 30; i++)
            {
                carrying.Step(Dt, kegHand);
                strikes.Step(Dt);
            }
            Assert.Equal(1, detonations);

            // 3. Downed person can be carried and set down without throwing.
            carrying.Track("wounded-soldier", new Spot("lane", new(-4, 0, 0)));
            CarryHand medic = Hand(player, new(-4, 0, 1.1f), -Vector3.UnitZ);
            StepMany(carrying, medic, 4);
            Assert.True(carrying.Lift("wounded-soldier", medic).Succeeded);
            Assert.Equal(Hands.Both, carrying.OccupiedHands(player));
            Assert.False(carrying.Throw(medic).Succeeded);
            Assert.True(carrying.PutDown(Hand(player, new(-4, 0, 1.1f), Vector3.Normalize(new(0, -0.7f, -1)))).Succeeded);
        });
    }

    [Fact]
    public void Removing_thrown_object_in_OnImpact_keeps_surviving_objects_and_actor_hits_valid()
    {
        Solid[] walls = [new(new(-6, 0, -4.2f), new(6, 3, -4.0f))];
        Bed.Run(walls, bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            Cottage game = new(barriers: barriers, owners: new FixedOwnerRules());
            TestCarryRules rules = new();
            rules.Specs["fragile"] = new CarrySpec(new(0.20f, 0.20f, 0.20f), 4f, Hands.Both);
            rules.Specs["survivor"] = new CarrySpec(new(0.22f, 0.22f, 0.22f), 5f, Hands.Both);
            rules.Specs["fragile-actor"] = new CarrySpec(new(0.20f, 0.20f, 0.20f), 5f, Hands.Both);

            using Carrying carrying = new(bed.Engine.Dynamics, barriers, game.Village, rules, things: game.Things, roster: game.Village.Roster, harm: game.Village.Harm);

            // 1. Two nearby carryables: fragile hits wall and OnImpact removes it via Things.Remove while survivor keeps stepping.
            Assert.True(game.Things.Add("fragile", new Spot(Hamlet.Gate, new(0, 0, -1.0f)), new Shape(new Extent(new(-0.20f, 0, -0.20f), new(0.20f, 0.40f, 0.20f))),
                t => t.Give(new Loose()).Give(new Carryable(carrying, who => Hand(who, new(0, 0, 0.2f), -Vector3.UnitZ)))));
            Assert.True(game.Things.Add("survivor", new Spot(Hamlet.Gate, new(1.2f, 0, -1.0f)), new Shape(new Extent(new(-0.22f, 0, -0.22f), new(0.22f, 0.44f, 0.22f))),
                t => t.Give(new Loose()).Give(new Carryable(carrying, who => Hand(who, new(0, 0, 0.2f), -Vector3.UnitZ)))));

            rules.ImpactHook = impact =>
            {
                if (impact.Id == "fragile") game.Things.Remove("fragile");
                if (impact.Id == "fragile-actor" && impact.HitActor is not null) carrying.Remove("fragile-actor");
            };

            CarryHand hand = Hand(game.Player, new(0, 0, 0.2f), -Vector3.UnitZ);
            StepMany(carrying, hand, 4);
            Assert.True(carrying.TryGetPose("survivor", out CarryPose survivorBefore));
            Assert.True(carrying.Lift("fragile", hand).Succeeded);
            StepMany(carrying, hand, 12);
            Assert.True(carrying.Throw(hand).Succeeded);
            StepMany(carrying, hand, 90);

            Assert.False(carrying.Contains("fragile"));
            Assert.True(carrying.TryGetPose("survivor", out CarryPose survivorAfter));
            Assert.Equal(CarryPhase.Settled, survivorAfter.Phase);
            Assert.Equal(survivorBefore.Spot.Feet.X, survivorAfter.Spot.Feet.X, 0.05f);
            Assert.Equal(survivorBefore.Spot.Feet.Z, survivorAfter.Spot.Feet.Z, 0.05f);

            // 2. Removing a thrown object inside OnImpact when hitting an actor must not touch a disposed body.
            ActorId target = game.Village.Roster.Make(ActorOrigin.Made("keeper", seed: 77), new Spot(Hamlet.Gate, new(3f, 0, -1.5f)));
            game.Village.Roster.Step(0);
            carrying.Track("fragile-actor", new Spot(Hamlet.Gate, new(3f, 0, 0.6f)));
            CarryHand thrower = Hand(game.Player, new(3f, 0, 1.8f), Vector3.Normalize(new(0, -0.1f, -1)));
            StepMany(carrying, thrower, 4);
            Assert.True(carrying.Lift("fragile-actor", thrower).Succeeded);
            StepMany(carrying, thrower, 10);
            Assert.True(carrying.Throw(thrower).Succeeded);
            StepMany(carrying, thrower, 60);

            Assert.False(carrying.Contains("fragile-actor"));
            Assert.Contains(rules.Impacts, i => i.Id == "fragile-actor" && i.HitActor == target);
        });
    }

    [Fact]
    public void Shutting_door_between_carrier_and_held_object_releases_on_objects_side_without_teleporting()
    {
        // Wall at Z = 2.0 with a 1.2 m open doorway (X in [-0.6, 0.6]) that shuts while the crate is held through it.
        Solid[] walls =
        [
            new(new(-6, 0, 1.9f), new(-0.6f, 3, 2.1f)),
            new(new(0.6f, 0, 1.9f), new(6, 3, 2.1f)),
        ];
        Bed.Run(walls, bed =>
        {
            RoomPlaces places = new();
            SimpleDoors ways = new();
            ShutDoors shutDoors = new(ways);
            Barriers barriers = new(bed.Engine.Spatial, bed.Session, shutDoors);
            TestCarryRules rules = new();
            rules.Specs["crate"] = new CarrySpec(new(0.22f, 0.22f, 0.22f), 5f, Hands.Both, HoldDistance: 1.4f);
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);

            carrying.Track("crate", new Spot("hall", new(0, 0, 2.6f)));
            CarryHand acrossDoorway = Hand(player, new(0, 0, 1.2f), Vector3.UnitZ);
            StepMany(carrying, acrossDoorway, 4);
            Assert.True(carrying.Lift("crate", acrossDoorway).Succeeded);
            StepMany(carrying, acrossDoorway, 25);

            Assert.True(carrying.TryGetPose("crate", out CarryPose heldBeyondDoor));
            Assert.True(heldBeyondDoor.Centre.Z > 2.25f, $"Expected crate held past open doorway: {heldBeyondDoor.Centre}");

            // Shut the door at Z = 2.0 between carrier (Z = 1.2) and crate (Z > 2.25).
            ways.Add(new Door(9002, new(-0.65f, 0f, 1.93f), new(0.65f, 2.4f, 2.07f), Shut: true));
            StepMany(carrying, acrossDoorway, 30);

            Assert.Null(carrying.CarriedBy(player));
            Assert.Single(rules.Lost);
            Assert.Equal(CarryLostReason.Blocked, rules.Lost[0].Reason);
            Assert.True(carrying.TryGetPose("crate", out CarryPose released));
            Assert.True(released.Centre.Z > 2.07f, $"Crate teleported through shut door to carrier side: {released.Centre}");
        });
    }

    [Fact]
    public void Dropped_loose_carryable_from_Things_Put_falls_and_settles_while_resting_save_stays_asleep()
    {
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            Cottage game = new(barriers: barriers, owners: new FixedOwnerRules());
            TestCarryRules rules = new();
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, game.Village, rules, things: game.Things);
            game.Made = (_, thing) =>
            {
                thing.Give(new Loose()).Give(new Carryable(carrying, who => Hand(who, new(0, 0, 2), -Vector3.UnitZ)));
                return new Shape(new Extent(new(-0.22f, 0, -0.22f), new(0.22f, 0.44f, 0.22f)));
            };

            string droppedId = game.Things.Put("crate", new Spot(Hamlet.Gate, new(0, 1.6f, -1.0f)));
            Assert.True(carrying.TryGetPose(droppedId, out CarryPose initial));
            Assert.Equal(CarryPhase.Settling, initial.Phase);

            CarryHand watcher = Hand(game.Player, new(0, 0, 2f), -Vector3.UnitZ);
            StepMany(carrying, watcher, 150);

            Assert.True(carrying.TryGetPose(droppedId, out CarryPose landed));
            Assert.Equal(CarryPhase.Settled, landed.Phase);
            Assert.InRange(landed.Foot.Y, -0.05f, 0.06f);
            Assert.InRange(game.Things.WhereIs(droppedId)!.Value.Feet.Y, -0.05f, 0.06f);

            // Save resting Things state and reload into a fresh Things + Carrying: resting save stays asleep!
            ThingsState savedThings = game.Things.Read();
            Cottage reloaded = new(barriers: barriers, owners: new FixedOwnerRules());
            using Carrying reloadedCarrying = new(bed.Engine.Dynamics, barriers, reloaded.Village, new TestCarryRules(), things: reloaded.Things);
            reloaded.Made = (_, thing) =>
            {
                thing.Give(new Loose()).Give(new Carryable(reloadedCarrying, who => Hand(who, new(0, 0, 2), -Vector3.UnitZ)));
                return new Shape(new Extent(new(-0.22f, 0, -0.22f), new(0.22f, 0.44f, 0.22f)));
            };
            reloaded.Things.Restore(savedThings);
            reloaded.Things.Step(Dt);
            Assert.True(reloadedCarrying.TryGetPose(droppedId, out CarryPose restored));
            Assert.Equal(CarryPhase.Settled, restored.Phase);
            Assert.True(restored.Sleeping);
        });
    }

    [Fact]
    public void Save_and_restore_during_impact_cooldown_preserves_target_and_matches_uninterrupted_impacts()
    {
        Bed.Run([], bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            CarryTuning bounceTuning = new()
            {
                MinImpactImpulse = 2f,
                MinImpactSpeed = 0.8f,
                ImpactCooldownSeconds = 1.2f,
                Restitution = 0.72f,
            };
            CarrySpec bouncy = new(new(0.20f, 0.20f, 0.20f), 5f, Hands.Both, Restitution: 0.72f);
            ActorId player = new(1);
            CarryHand watcher = Hand(player, new(0, 0, 3), -Vector3.UnitZ);

            // 1. Uninterrupted run: drop a bouncy crate from Y = 1.2 m so it bounces and hits the floor again within the 1.2 s cooldown.
            TestCarryRules uninterruptedRules = new();
            uninterruptedRules.Specs["ball"] = bouncy;
            int firstHitStep = -1;
            using (Carrying uninterrupted = new(bed.Engine.Dynamics, barriers, places, uninterruptedRules, bounceTuning))
            {
                uninterrupted.Track("ball", new Spot("hall", new(0, 1.2f, -1f)), settled: false);
                for (int s = 0; s < 150; s++)
                {
                    uninterrupted.Step(Dt, watcher);
                    if (firstHitStep < 0 && uninterruptedRules.Impacts.Count > 0) firstHitStep = s;
                }
            }
            Assert.True(firstHitStep >= 0, "Expected first floor bounce impact.");
            int expectedCount = uninterruptedRules.Impacts.Count;

            // 2. Interrupted run: save immediately after first floor impact, restore into fresh Carrying, and finish the remaining steps.
            TestCarryRules preSaveRules = new();
            preSaveRules.Specs["ball"] = bouncy;
            string savedJson;
            using (Carrying firstHalf = new(bed.Engine.Dynamics, barriers, places, preSaveRules, bounceTuning))
            {
                firstHalf.Track("ball", new Spot("hall", new(0, 1.2f, -1f)), settled: false);
                for (int s = 0; s <= firstHitStep; s++) firstHalf.Step(Dt, watcher);
                Assert.Single(preSaveRules.Impacts);
                CarryState snapshot = firstHalf.Read();
                Assert.Equal("env", Assert.Single(snapshot.Objects).LastImpactTarget);
                savedJson = JsonSerializer.Serialize(snapshot, Json);
            }

            TestCarryRules postRestoreRules = new();
            postRestoreRules.Specs["ball"] = bouncy;
            using (Carrying secondHalf = new(bed.Engine.Dynamics, barriers, places, postRestoreRules, bounceTuning))
            {
                secondHalf.Restore(JsonSerializer.Deserialize<CarryState>(savedJson, Json)!);
                for (int s = firstHitStep + 1; s < 150; s++) secondHalf.Step(Dt, watcher);
            }
            Assert.Equal(expectedCount, preSaveRules.Impacts.Count + postRestoreRules.Impacts.Count);

            // 3. Also verify object-to-object impact target identity survives body handle recreation across Restore.
            TestCarryRules objRulesA = new();
            objRulesA.Specs["mover"] = bouncy;
            objRulesA.Specs["bumper"] = new CarrySpec(new(0.25f, 0.25f, 0.25f), 25f, Hands.Both, Restitution: 0.72f);
            string objJson;
            int hitStepObj = -1;
            using (Carrying cA = new(bed.Engine.Dynamics, barriers, places, objRulesA, bounceTuning))
            {
                cA.Track("bumper", new Spot("hall", new(0, 0, -1f)));
                cA.Track("mover", new Spot("hall", new(0, 1.6f, -1f)), settled: false);
                for (int s = 0; s < 60 && hitStepObj < 0; s++)
                {
                    cA.Step(Dt, watcher);
                    if (objRulesA.Impacts.Any(i => i.Id == "mover" && i.OtherId == "bumper")) hitStepObj = s;
                }
                Assert.True(hitStepObj >= 0, "Expected mover to hit bumper.");
                CarryState snap = cA.Read();
                CarriedObjectState moverState = snap.Objects.Single(o => o.Id == "mover");
                Assert.Equal("obj:bumper", moverState.LastImpactTarget);
                objJson = JsonSerializer.Serialize(snap, Json);
            }

            TestCarryRules objRulesB = new();
            objRulesB.Specs["mover"] = bouncy;
            objRulesB.Specs["bumper"] = new CarrySpec(new(0.25f, 0.25f, 0.25f), 25f, Hands.Both, Restitution: 0.72f);
            using (Carrying cB = new(bed.Engine.Dynamics, barriers, places, objRulesB, bounceTuning))
            {
                cB.Restore(JsonSerializer.Deserialize<CarryState>(objJson, Json)!);
                for (int s = 0; s < 40; s++) cB.Step(Dt, watcher);
                Assert.DoesNotContain(objRulesB.Impacts, i => i.Id == "mover" && i.OtherId == "bumper");
            }
        });
    }

    [Fact]
    public void Settled_loose_objects_allocate_zero_bytes_per_step()
    {
        Bed.Run([], bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);

            for (int i = 0; i < 50; i++)
                carrying.Track($"crate-{i}", new Spot("hall", new((i % 10) * 1.2f - 5f, 0, -(i / 10) * 1.2f - 1f)));

            CarryHand hand = Hand(player, new(0, 0, 3), -Vector3.UnitZ);
            StepMany(carrying, hand, 10);

            long least = long.MaxValue;
            for (int trial = 0; trial < 5; trial++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int s = 0; s < 100; s++) carrying.Step(Dt, hand);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.Equal(0, least);
        });
    }

    [Fact]
    public void Lifting_upper_crate_keeps_lower_crate_settled_for_ten_seconds_and_fall_reports_once()
    {
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            rules.Specs["lower"] = new CarrySpec(new Vector3(0.25f, 0.25f, 0.25f), 8f, Hands.Both, HoldDistance: 1.25f);
            rules.Specs["upper"] = new CarrySpec(new Vector3(0.22f, 0.22f, 0.22f), 6f, Hands.Both, HoldDistance: 1.20f);
            RoomPlaces places = new();
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);

            carrying.Track("lower", new Spot("room", new(0f, 0f, -1.2f)));
            carrying.Track("upper", new Spot("room", new(0f, 0.50f, -1.2f)));
            Assert.True(carrying.TryGetPose("lower", out CarryPose lowerStart));

            // Stand in front of the stack looking slightly down at the upper crate, lift it, and hold still for 10 seconds.
            Vector3 eye = new(0f, 1.65f, 0.1f);
            Vector3 forward = Vector3.Normalize(new Vector3(0f, 0.72f, -1.2f) - eye);
            CarryHand hand = new(new ActorId(1), eye, forward, new(0f, 0f, 0.1f), 0f, Alive: true);
            Assert.True(carrying.Lift("upper", hand).Succeeded);

            for (int i = 0; i < 600; i++) carrying.Step(Dt, hand);

            Assert.Empty(rules.Impacts);
            Assert.True(carrying.TryGetPose("lower", out CarryPose lowerAfter));
            Assert.True(carrying.TryGetPose("upper", out CarryPose upperAfter));
            Assert.True(lowerAfter.Phase == CarryPhase.Settled,
                $"lower={lowerAfter.Phase} pos={lowerAfter.Centre} vel={lowerAfter.LinearVelocity}; upper={upperAfter.Phase} pos={upperAfter.Centre} vel={upperAfter.LinearVelocity}");
            Assert.True(Vector3.Distance(lowerStart.Centre, lowerAfter.Centre) < 0.02f,
                $"Lower crate moved while upper crate was lifted: {lowerStart.Centre} -> {lowerAfter.Centre}");

            // Walk smoothly clear and release from chest height: exactly ONE landing impact for the fall.
            CarryHand clearHand = hand;
            for (int i = 0; i < 45; i++)
            {
                float x = float.Lerp(0f, 2.5f, (i + 1) / 45f);
                clearHand = new CarryHand(new ActorId(1), new(x, 1.65f, 0.1f), -Vector3.UnitZ, new(x, 0f, 0.1f), 0f, Alive: true);
                carrying.Step(Dt, clearHand);
            }
            Assert.True(carrying.Release(clearHand).Succeeded);
            for (int i = 0; i < 240; i++) carrying.Step(Dt, clearHand);

            CarryImpact land = Assert.Single(rules.Impacts);
            Assert.Equal("upper", land.Id);
            Assert.True(land.Environment);
            Assert.True(carrying.TryGetPose("upper", out CarryPose upperSettled));
            Assert.Equal(CarryPhase.Settled, upperSettled.Phase);
        });
    }

    [Fact]
    public void One_throw_into_a_wall_and_another_crate_reports_exactly_one_player_attributed_impact()
    {
        Solid[] walls = [new(new(-4f, 0f, -2.5f), new(4f, 3f, -2.1f))];
        Bed.Run(walls, bed =>
        {
            RoomPlaces places = new();
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            TestCarryRules rules = new();
            CarrySpec crate = new(new(0.22f, 0.22f, 0.22f), 6f, Hands.Both, HoldDistance: 1.2f);
            rules.Specs["thrown"] = crate;
            rules.Specs["neighbor"] = crate;
            rules.Specs["third"] = crate;
            using Carrying carrying = new(bed.Engine.Dynamics, barriers, places, rules);
            ActorId player = new(1);

            // 1. Throw into wall right behind a neighbor crate (bounces off wall into floor and knocks neighbor + third).
            carrying.Track("neighbor", new Spot("hall", new(0f, 0f, -1.65f)));
            carrying.Track("third", new Spot("hall", new(0.50f, 0f, -1.65f)));
            carrying.Track("thrown", new Spot("hall", new(0f, 0.44f, -1.65f)));
            CarryHand hand = Hand(player, new(0f, 0f, 0.2f), -Vector3.UnitZ);
            StepMany(carrying, hand, 10);
            Assert.True(carrying.Lift("thrown", hand).Succeeded);
            StepMany(carrying, hand, 30);

            // Aim downward-forward toward wall + neighbor so thrown hits wall/neighbor and ricochets across floor.
            CarryHand throwAtWall = Hand(player, new(0f, 0f, 0.2f), Vector3.Normalize(new(0f, -0.15f, -1f)));
            Assert.True(carrying.Throw(throwAtWall).Succeeded);
            StepMany(carrying, throwAtWall, 240);

            CarryImpact only = Assert.Single(rules.Impacts);
            Assert.Equal("thrown", only.Id);
            Assert.Equal(player, only.ThrownBy);

            // 2. Throw directly at the wall with open floor bounce (wall -> floor): still exactly one impact!
            rules.Impacts.Clear();
            CarryHand clear = Hand(player, new(-2.2f, 0f, -0.5f), -Vector3.UnitZ);
            carrying.Track("wall-crate", new Spot("hall", new(-2.2f, 0f, -1.6f)));
            StepMany(carrying, clear, 10);
            Assert.True(carrying.Lift("wall-crate", clear).Succeeded);
            StepMany(carrying, clear, 20);
            Assert.True(carrying.Throw(clear).Succeeded);
            StepMany(carrying, clear, 240);

            CarryImpact wallOnly = Assert.Single(rules.Impacts);
            Assert.Equal("wall-crate", wallOnly.Id);
            Assert.Equal(player, wallOnly.ThrownBy);
        });
    }

    private sealed class FixedOwnerRules : IOwnerRules
    {
        public Owner Around(string thing, in Spot began) => Owner.Nobody;
        public Leave May(in Asking asking, Verb verb, in Owner owner) => verb.Name == "take" ? Leave.No : Leave.Free;
        public bool IsOf(ActorId who, string group) => false;
        public Owner? After(in Owner gone) => null;
        public string Says(in Owner owner) => owner.Group is string g ? $"the {g}'s" : "somebody's";
    }

    private sealed class SimpleDoors : IDoors
    {
        private readonly List<Door> all = [];
        public ulong Revision { get; private set; } = 1;
        public IReadOnlyList<Door> All => all;
        public void Add(Door door) { all.Add(door); Revision++; }
    }

    private sealed class SimpleJourneyRules : IJourneyRules
    {
        public bool MayPass(Journey journey, Gate gate, double moment) => true;
        public Rolled Roll(Journey journey, double from, double to) => new(null, to);
        public bool StaysInTheWay(Journey journey, string what) => true;
        public Takeover? TakesOver(Journey journey, double moment) => null;
        public void Arrived(Journey journey, double moment) { }
        public void Ended(Journey journey, in Spot stands, double moment) { }
    }

    private sealed class SilentStrikeRules : IStrikeRules
    {
        public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal) { refusal = null; return null; }
        public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why) { why = null; return null; }
        public bool Spares(ActorId who, ActorId met) => false;
    }

    private sealed class CountingBlastRules(Action onBoom) : IBlastRules
    {
        public Blow? BlowOf(in Burst blast, ActorId whom, float share, out string? why) { why = null; return null; }
        public void WentOff(in Burst blast, ReadOnlySpan<BurstMet> met) => onBoom();
    }
}
