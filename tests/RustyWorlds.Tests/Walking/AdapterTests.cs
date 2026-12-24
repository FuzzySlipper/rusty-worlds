using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// The kinds of actor the planned games walk, each kept its own way and none changed to suit Worlds: a few lines turn
/// each into a walker and take its step back. Every one goes through the same doorway, waiting while its door is shut.
/// </summary>
public sealed class AdapterTests
{
    private const float Seconds = 1f / 30;
    private static readonly Vector3 Start = new(0, 0, 5), Goal = new(0, 0, -5);
    private static readonly Solid[] Wall = [new(new(-20, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(20, 3, .2f))];

    private static TestDoors OneDoor() => new(new Door(7, new(-.7f, 0, -.05f), new(.7f, 2.5f, .05f), Shut: true));

    /// <summary>An actor kept as a pose in the session's own coordinates, with a signed durable id, put where it steps.</summary>
    private sealed class PosedActor
    {
        internal long DurableId { get; init; }
        internal (float X, float Y, float Z) Position { get; private set; }
        internal float HeadingYawRadians { get; private set; }
        internal bool IsDefeated { get; set; }
        internal float AuthoredRadius { get; init; }
        internal void ApplyPose((float, float, float) position, float yaw) => (Position, HeadingYawRadians) = (position, yaw);
    }

    private static Walker WalkerOf(PosedActor actor) => new(checked((ulong)actor.DurableId),
        new(actor.Position.X, actor.Position.Y, actor.Position.Z), actor.HeadingYawRadians, new(actor.AuthoredRadius, 1.8f), actor.IsDefeated);

    private static void Take(PosedActor actor, in WalkStep step) => actor.ApplyPose((step.Feet.X, step.Feet.Y, step.Feet.Z), step.Yaw);

    [Fact]
    public void An_actor_kept_as_a_pose_is_put_where_it_steps() => Bed.Run(Wall, bed =>
    {
        TestDoors doors = OneDoor();
        ShutDoors shut = new(doors);
        WalkGrid grid = bed.Grid(1, new(-8, -2, -8), new(8, 4, 8), .5, shut);
        PosedActor[] actors = [new() { DurableId = 98387746906487, AuthoredRadius = .4f }, new() { DurableId = 42, AuthoredRadius = .3f }];
        actors[0].ApplyPose((Start.X, Start.Y, Start.Z), 0);
        actors[1].ApplyPose((Start.X + 1, Start.Y, Start.Z), 0);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { KeepApart = new BodiesApart(new Crowd<PosedActor>(actors, WalkerOf), new()) });
        ulong step = 0;
        void Walk(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                step++;
                grid.Update();
                foreach (PosedActor actor in actors) Take(actor, ways.Step(WalkerOf(actor), new WalkRequest(Goal, 3 * Seconds, Seconds, [1], 8192, step)));
            }
        }
        Walk(150);
        Assert.All(actors, actor => Assert.InRange(actor.Position.Z, 0, 2));
        doors.Set(7, shut: false);
        actors[1].IsDefeated = true;
        Walk(150);
        Assert.True(Figures.Planar(WalkerOf(actors[0]).Feet - Goal) < .6f, $"It stopped at {actors[0].Position}.");
        Assert.InRange(actors[1].Position.Z, 0, 2);
    });

    /// <summary>
    /// A creature kept in the world's coordinates as a place on the ground and a height, pushed as a body that collides,
    /// which keeps to a whole route. The session's frame moves under it.
    /// </summary>
    private sealed class PushedCreature(int id, Vector2 position, float feet)
    {
        internal int Id { get; } = id;
        internal Vector2 Position { get; set; } = position;
        internal float? Feet { get; set; } = feet;
        internal float Yaw { get; set; }
        internal WalkRoute? Route { get; set; }
        internal Figure Body { get; } = new((ulong)id, default, Bed.Person);
    }

    /// <summary>Where the session's origin lies in the world.</summary>
    private sealed class Frame
    {
        internal Vector3 Origin { get; set; } = new(5000, 40, -3000);
        internal Vector3 ToLocal(Vector3 world) => world - Origin;
        internal Vector3 ToWorld(Vector3 local) => local + Origin;
    }

    private static Walker WalkerOf(PushedCreature creature, Frame frame) =>
        new((ulong)creature.Id, frame.ToLocal(new(creature.Position.X, creature.Feet ?? 0, creature.Position.Y)), creature.Yaw, Bed.Person);

    private static void Push(Bed bed, PushedCreature creature, Frame frame, in WalkStep step)
    {
        creature.Body.Feet = WalkerOf(creature, frame).Feet;
        creature.Body.Push(bed, step, Seconds);
        Vector3 world = frame.ToWorld(creature.Body.Feet);
        (creature.Position, creature.Feet, creature.Yaw) = (new(world.X, world.Z), world.Y, creature.Body.Yaw);
    }

    [Fact]
    public void A_creature_kept_in_world_coordinates_is_pushed_along_a_whole_route_while_the_origin_moves() => Bed.Run(Wall, bed =>
    {
        TestDoors doors = OneDoor();
        ShutDoors shut = new(doors);
        WalkGrid grid = bed.Grid(9001, new(-8, -2, -8), new(8, 4, 8), .5, shut);
        Frame frame = new();
        Vector3 start = frame.ToWorld(Start), goal = frame.ToWorld(Goal);
        PushedCreature creature = new(7, new(start.X, start.Z), start.Y) { Route = new(grid, drift: 1.5f) };
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, shut)), new WalkRules { Backoff = new(8, 256) });
        ulong step = 0;
        void Walk(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                grid.Update();
                Push(bed, creature, frame, ways.Step(WalkerOf(creature, frame),
                    new WalkRequest(frame.ToLocal(goal), Bed.Speed * Seconds, Seconds, [9001], 4096, ++step) { NoRoute = NoRoute.Wait, Route = creature.Route }));
            }
        }
        Walk(60);
        Assert.InRange(creature.Position.Y - start.Z, -.1f, .1f);
        doors.Set(7, shut: false);
        Walk(20);
        Assert.True(creature.Position.Y < start.Z - 1, "It should set off as soon as the door opens, not when it would next have asked.");

        // The origin moves 16 m: the ground is laid again where it now lies, and every place kept goes with it.
        Vector3 by = new(16, 0, 0);
        frame.Origin -= by;
        bed.Shift(by, creature.Body);
        doors.Move(by);
        grid.Invalidate();
        Assert.False(creature.Route!.Planned);
        grid.Derive(new Vector3(-8, -2, -8) + by, new Vector3(8, 4, 8) + by);
        creature.Route.MoveOrigin(by);
        ways.ForgetPlaces();
        Walk(130);
        Assert.True(Vector2.Distance(creature.Position, new(goal.X, goal.Z)) < .6f, $"It stopped at {creature.Position} on its way to {goal}.");
        Assert.InRange(creature.Feet!.Value - start.Y, -.05f, .05f);
    });

    /// <summary>A townsperson kept in the world's coordinates, who turns and eases into their stride as their own game has it.</summary>
    private sealed class Townsperson(ulong id, Vector3 worldPos)
    {
        internal ulong PersonId { get; } = id;
        internal Vector3 WorldPos { get; set; } = worldPos;
        internal float YawRadians { get; set; }
        internal float Stride { get; set; }
        internal WalkRoute? Route { get; set; }
        internal bool Anchored { get; set; }
    }

    private static Walker WalkerOf(Townsperson person, Frame frame) => new(person.PersonId, frame.ToLocal(person.WorldPos), person.YawRadians, new(.3f, 1.7f));

    /// <summary>A town's own way of keeping its people apart: a gentle murmur aside, never a wait.</summary>
    private sealed class Murmur(IReadOnlyList<Walker> crowd) : IKeepApart
    {
        private const float Radius = .9f;

        internal int Asked { get; private set; }

        public ApartStep Step(in Walker walker, in WalkWay way, WalkGround ground)
        {
            Asked++;
            Vector3 aside = Vector3.Zero;
            for (int i = 0; i < crowd.Count; i++)
            {
                Vector3 off = (walker.Feet - crowd[i].Feet) with { Y = 0 };
                if (crowd[i].Id != walker.Id && off.Length() is > .001f and < Radius) aside += Vector3.Normalize(off) * ((Radius - off.Length()) / Radius) * .7f * way.Seconds;
            }
            Vector3 to = way.Waypoint + aside;
            return new(ground.Admits(way.Grid, to) ? to : way.Waypoint, Facing.Yaw(way.Waypoint - way.Floor, walker.Yaw), Held: false);
        }

        public void Forget(ulong walker) { }
    }

    [Fact]
    public void A_townsperson_keeps_to_a_whole_route_with_the_towns_own_pace_turning_and_manners() => Bed.Run(Wall, bed =>
    {
        TestDoors doors = OneDoor();
        doors.Set(7, shut: false);
        WalkGrid grid = bed.Grid(2, new(-8, -2, -8), new(8, 4, 8), .5, new ShutDoors(doors));
        Frame frame = new();
        Townsperson[] people = [new(11, frame.ToWorld(Start)), new(12, frame.ToWorld(Goal + new Vector3(.3f, 0, 0)))];
        Vector3[] goals = [people[1].WorldPos, people[0].WorldPos];
        Murmur murmur = new(new Crowd<Townsperson>(people, person => WalkerOf(person, frame)));
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { KeepApart = murmur });
        for (ulong step = 1; step <= 600 && !people.All(person => person.Anchored); step++)
        {
            grid.Update();
            for (int i = 0; i < people.Length; i++)
            {
                Townsperson person = people[i];
                if (person.Anchored) continue;
                person.Route ??= new(grid, drift: .1f);
                // Someone facing away hardly moves until they have turned, and eases up to their pace.
                float stride = person.Stride * 1.4f * Seconds;
                WalkStep next = ways.Step(WalkerOf(person, frame), new WalkRequest(frame.ToLocal(goals[i]), MathF.Max(stride, .001f), Seconds, [2], 8192, step) { Route = person.Route });
                Assert.True(next.Joined);
                float turn = MathF.IEEERemainder(next.Yaw - person.YawRadians, MathF.Tau);
                person.YawRadians += Math.Clamp(turn, -4 * Seconds, 4 * Seconds);
                person.Stride = MathF.Abs(turn) > 1 ? 0 : MathF.Min(1, person.Stride + 2 * Seconds);
                person.WorldPos = frame.ToWorld(next.Feet);
                person.Anchored = Figures.Planar(person.WorldPos - goals[i]) <= .35f;
            }
        }
        Assert.All(people, person => Assert.True(person.Anchored, $"Person {person.PersonId} stopped at {frame.ToLocal(person.WorldPos)}."));
        Assert.True(murmur.Asked > 100);
    });

    /// <summary>A game's own actors read as walkers, as they stand when asked, without a copy kept of any.</summary>
    private sealed class Crowd<T>(IReadOnlyList<T> actors, Func<T, Walker> walker) : IReadOnlyList<Walker>
    {
        public Walker this[int index] => walker(actors[index]);
        public int Count => actors.Count;
        public IEnumerator<Walker> GetEnumerator() => actors.Select(walker).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
