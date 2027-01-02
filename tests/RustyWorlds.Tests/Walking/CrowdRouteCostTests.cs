using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// A big crowd after one target beside a wall or a shut door asks about as many routes of the Engine as in the open
/// (#12491), and still comes, takes turns and strikes when the door opens.
/// </summary>
public sealed class CrowdRouteCostTests(ITestOutputHelper output)
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds, Reach = 1.5f, TargetRadius = .25f;
    private const float DoorHalfWidth = .7f;
    private static readonly BodySize Body = Bed.Person;

    private static readonly Solid[] WallWithDoorway =
    [
        new(new(-17, 0, -.2f), new(-DoorHalfWidth, 3, .2f)),
        new(new(DoorHalfWidth, 0, -.2f), new(17, 3, .2f)),
    ];

    [Fact]
    public void A_crowd_of_100_at_a_wall_or_shut_door_asks_about_as_many_routes_as_in_the_open()
    {
        (double Routes, double Rays, int Strikes) open = Measure("open", walls: [], door: false, target: new(0, 0, -4), startZ: 5);
        (double Routes, double Rays, int Strikes) wall = Measure("wall", walls: WallWithDoorway, door: false, target: new(5, 0, .6f), startZ: 4);
        (double Routes, double Rays, int Strikes) shutDoor = Measure("shut door", walls: WallWithDoorway, door: true, target: new(0, 0, .36f), startZ: 4);

        output.WriteLine($"open:      {open.Routes:0.00} routes/walker/step, {open.Rays:0.00} rays/walker/step, {open.Strikes} strikes");
        output.WriteLine($"wall:      {wall.Routes:0.00} routes/walker/step, {wall.Rays:0.00} rays/walker/step, {wall.Strikes} strikes");
        output.WriteLine($"shut door: {shutDoor.Routes:0.00} routes/walker/step, {shutDoor.Rays:0.00} rays/walker/step, {shutDoor.Strikes} strikes");

        Assert.True(open.Strikes > 0 && wall.Strikes > 0 && shutDoor.Strikes > 0, "Attackers must still strike.");
        // At a wall or shut door, route asks per walker per step stay close to the open case (previously 43-82 vs ~4-6).
        Assert.True(wall.Routes <= open.Routes * 2.2 + 1.0 && wall.Routes < 10.0, $"At a wall 100 attackers asked {wall.Routes:0.00} routes/walker/step vs {open.Routes:0.00} in the open.");
        Assert.True(shutDoor.Routes <= open.Routes * 2.2 + 1.0 && shutDoor.Routes < 10.0, $"At a shut door 100 attackers asked {shutDoor.Routes:0.00} routes/walker/step vs {open.Routes:0.00} in the open.");
    }

    [Fact]
    public void Attackers_waiting_beside_a_shut_door_come_through_take_turns_and_strike_when_it_opens() => Bed.Run(WallWithDoorway, bed =>
    {
        TestDoors doors = new(new Door(9, new(-DoorHalfWidth, 0, -.05f), new(DoorHalfWidth, 2.5f, .05f), Shut: true));
        ShutDoors shut = new(doors);
        WalkGrid grid = bed.Grid(1, new(-17, -2, -17), new(17, 4, 17), .5, shut);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, shut));
        Figures crowd = new([.. Enumerable.Range(0, 16).Select(i => new Figure(100 + (ulong)i, new(-2f + i % 4 * 1.2f, 0, 2.5f + i / 4 * 1.2f), Body))]);
        ulong[] grids = [1];
        Wayfinder ways = new(ground, new WalkRules { KeepApart = new BodiesApart(crowd, new()), Backoff = new(8, 256) });
        MeleeCircle circle = new(new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f),
            (target, place, radius) => ways.Reaches(target.Feet, place, new(radius, Body.Height), grids));
        Pursuit pursuit = new(ways, circle);
        PursuitMemory[] memories = new PursuitMemory[crowd.Count];
        Vector3 target = new(0, 0, -4f);

        int struckClosed = 0;
        for (ulong step = 1; step <= 180; step++)
        {
            grid.Update();
            for (int i = 0; i < crowd.Count; i++)
            {
                Figure figure = crowd.All[i];
                bool clear = !ground.Barriers.Stops(Reaching.Look, figure.Feet + Vector3.UnitY * .9f, target + Vector3.UnitY * .9f);
                PursuitStep next = pursuit.Step(figure.Walker, ref memories[i],
                    new Quarry(1, target, TargetRadius, Noticed: true, clear, Figures.Planar(figure.Feet - target)),
                    new PursuitOrder(PursuitMove.Chase, Reach) { TakesTurn = true }, new Gait(Stride, Seconds, grids, 8192, step));
                if (next.StrikeDue) struckClosed++;
                figure.Place(next.Walk);
            }
        }
        Assert.Equal(0, struckClosed);
        Assert.All(crowd.All, figure => Assert.True(figure.Feet.Z > 0f, $"{figure.Id} crossed the shut door to {figure.Feet}."));

        doors.Set(9, shut: false);
        HashSet<ulong> strikers = [];
        int mostHolders = 0;
        for (ulong step = 181; step <= 960; step++)
        {
            grid.Update();
            for (int i = 0; i < crowd.Count; i++)
            {
                Figure figure = crowd.All[i];
                bool clear = !ground.Barriers.Stops(Reaching.Look, figure.Feet + Vector3.UnitY * .9f, target + Vector3.UnitY * .9f);
                PursuitStep next = pursuit.Step(figure.Walker, ref memories[i],
                    new Quarry(1, target, TargetRadius, Noticed: true, clear, Figures.Planar(figure.Feet - target)),
                    new PursuitOrder(PursuitMove.Chase, Reach) { TakesTurn = true }, new Gait(Stride, Seconds, grids, 8192, step));
                if (next.StrikeDue) strikers.Add(figure.Id);
                figure.Place(next.Walk);
            }
            mostHolders = Math.Max(mostHolders, circle.HoldersOf(1).Count);
        }
        Assert.True(strikers.Count >= 4, $"Only {strikers.Count} attackers struck after the door opened; holders [{string.Join(",", circle.HoldersOf(1))}], positions: {crowd.Where()}");
        Assert.InRange(mostHolders, 1, 4);
    });

    private static (double Routes, double Rays, int Strikes) Measure(string name, Solid[] walls, bool door, Vector3 target, float startZ)
    {
        const int Count = 100, Steps = 300;
        (double Routes, double Rays, int Strikes) measured = default;
        Bed.Run(walls, bed =>
        {
            ShutDoors? shut = door ? new ShutDoors(new TestDoors(new Door(9, new(-DoorHalfWidth, 0, -.05f), new(DoorHalfWidth, 2.5f, .05f), Shut: true))) : null;
            bed.Grid(1, new(-17, -2, -17), new(17, 4, 17), .5, shut is null ? [] : [shut]);

            Asked asked = Asked.Of(bed.Engine.Spatial);
            Figures crowd = new([.. Enumerable.Range(0, Count).Select(i => new Figure(100 + (ulong)i, new(-4.5f + i % 10, 0, startZ + i / 10), Body))]);
            WalkGround ground = new(new Barriers(asked.Service, bed.Session, shut));
            ulong[] grids = [1];
            Wayfinder ways = new(ground, new WalkRules { KeepApart = new BodiesApart(crowd, new()), Backoff = new(8, 256) });
            MeleeCircle circle = new(new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f),
                (t, place, radius) => ways.Reaches(t.Feet, place, new(radius, Body.Height), grids));
            Pursuit pursuit = new(ways, circle);
            PursuitMemory[] memories = new PursuitMemory[Count];
            int totalRoutes = 0, totalRays = 0, totalStrikes = 0;

            for (int s = 0; s < Steps; s++)
            {
                asked.Clear();
                ulong step = (ulong)(s + 1);
                for (int i = 0; i < Count; i++)
                {
                    Figure figure = crowd.All[i];
                    bool clear = !ground.Barriers.Stops(Reaching.Look, figure.Feet + Vector3.UnitY * .9f, target + Vector3.UnitY * .9f);
                    PursuitStep next = pursuit.Step(figure.Walker, ref memories[i],
                        new Quarry(1, target, TargetRadius, Noticed: true, clear, Figures.Planar(figure.Feet - target)),
                        new PursuitOrder(PursuitMove.Chase, Reach) { TakesTurn = true }, new Gait(Stride, Seconds, grids, 8192, step));
                    if (next.StrikeDue) totalStrikes++;
                    figure.Place(next.Walk);
                }
                totalRoutes += asked.Steps.Count;
                totalRays += asked.Rays.Count;
            }
            measured = (totalRoutes / (double)(Steps * Count), totalRays / (double)(Steps * Count), totalStrikes);
        });
        return measured;
    }
}
