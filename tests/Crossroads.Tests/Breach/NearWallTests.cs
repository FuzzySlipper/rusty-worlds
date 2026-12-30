using System.Numerics;
using Crossroads.Breach;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Lasting;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Breach;

/// <summary>The wall as the Engine has it near the player, against what the road is told of it far away.</summary>
public sealed class NearWallTests
{
    private static readonly BodySize Person = new(.3f, 1.75f), Cart = new(BreachMap.CartSize.X / 2, BreachMap.CartSize.Y);
    private static readonly Vector3 There = BreachMap.PlayerStart, Away = new(0, 0, 400);

    /// <summary>However much is left of a part, whoever the answer lets through fits through the real hole, and nobody else does.</summary>
    [Theory]
    [InlineData(BreachMap.Stretch)]
    [InlineData(BreachMap.Inner)]
    [InlineData(BreachMap.Door)]
    public void The_real_hole_lets_through_who_got_through_from_afar(string name)
    {
        using Yard yard = new();
        yard.Wall.Step(near: true);
        SitePart part = yard.Game.Part(name);
        foreach (Left left in name == BreachMap.Door ? (Left[])[Left.Whole, Left.Gone, Left.Whole] : [Left.Whole, Left.Damaged, Left.Through, Left.Gone, Left.Through, Left.Whole])
        {
            yard.Game.Sites.Set(part, left, BreachGame.Begins);
            yard.Wall.Step(near: true);
            Assert.Equal((left, yard.Game.Is(part, BreachMap.Person)), (left, yard.GoesThrough(part, Person)));
            if (name != BreachMap.Door) Assert.Equal((left, yard.Game.Is(part, BreachMap.Wagon)), (left, yard.GoesThrough(part, Cart)));
        }
    }

    /// <summary>The player stands by. The wagon that rolls through the gap touches no cube of the wall on its way, and neither does the messenger.</summary>
    [Fact]
    public void Nobody_brushes_the_wall_on_the_way_through()
    {
        using Yard yard = new();
        int looked = 0;
        for (double at = 0; at < 120; at += .1)
        {
            yard.Step(.1, There);
            foreach (Journey one in yard.Game.Journeys.All)
            {
                // After a gate that was passed in the middle of a step the body is a step behind.
                Assert.True(!one.InPlay || Math.Abs(one.Body - one.At(yard.Game.Clock.Now)) < .2, $"{one.Name} at {at:0.0} is at {one.Body}, not {one.At(yard.Game.Clock.Now)}");
                Assert.True(yard.Fits(Person, one.SpotAt(one.At(yard.Game.Clock.Now)).Feet), $"{one.Name} at {at:0.0}");
                if (one.Name != BreachGame.Cart) continue;
                Assert.True(yard.Fits(Cart, one.SpotAt(Math.Max(0, one.At(yard.Game.Clock.Now) - BreachMap.Trace)).Feet), $"the cart at {at:0.0}");
                looked++;
            }
        }
        Assert.True(looked > 500);
        Assert.Equal((2, 14), (yard.Game.Stock.Through, yard.Game.Stock.Grain));
    }

    /// <summary>
    /// The wall is asked for, and hit before it is there. What comes then has the hole. The same goes the other way round, for a wall that was mended meanwhile, and for one
    /// that was asked for, left, and asked for again.
    /// </summary>
    [Fact]
    public void What_comes_late_never_puts_the_old_wall_back()
    {
        using Yard yard = new(loads: 20);
        SitePart part = yard.Game.Part(BreachMap.Stretch);
        for (int i = 0; i < 10; i++) yard.Wall.Step(near: true);
        yard.Game.Sites.Set(part, Left.Gone, BreachGame.Begins);
        for (int i = 0; i < 10; i++) yard.Wall.Step(near: true);
        Assert.False(yard.Wall.IsHere);
        yard.Wall.Step(near: true);
        Assert.True(yard.Wall.IsHere);
        Assert.True(yard.GoesThrough(part, Cart));

        yard.Wall.Step(near: false);
        Assert.False(yard.Wall.IsHere);
        for (int i = 0; i < 10; i++) yard.Wall.Step(near: true);
        yard.Game.Sites.Set(part, Left.Through, BreachGame.Begins);
        yard.Wall.Step(near: false);
        for (int i = 0; i < 10; i++) yard.Wall.Step(near: true);
        yard.Game.Sites.Set(part, Left.Whole, BreachGame.Begins);
        for (int i = 0; i < 11; i++) yard.Wall.Step(near: true);
        Assert.True(yard.Wall.IsHere);
        Assert.Equal((false, false), (yard.GoesThrough(part, Person), yard.GoesThrough(part, Cart)));
    }

    /// <summary>The player comes while both shots are in the air one after the other, and the ground needs two seconds. All goes on at its own moments, and the wagon is found where it would be.</summary>
    [Fact]
    public void Coming_while_the_wall_loads_changes_nothing()
    {
        using Yard yard = new(loads: 20);
        for (double at = 0; at < 200; at += .1) yard.Step(.1, at is > 45 and < 60 or > 85.5 ? There : Away);
        Assert.Equal([BreachGame.Begins + 46, BreachGame.Begins + 86], yard.Game.Happenings.Last.Where(one => one.What == BreachGame.Goes).Select(one => one.At));
        Assert.Equal((2, 14), (yard.Game.Stock.Through, yard.Game.Stock.Grain));
        Assert.True(yard.GoesThrough(yard.Game.Part(BreachMap.Stretch), Cart));
    }

    /// <summary>The road, the wall in cubes and a floor, step by step.</summary>
    private sealed class Yard : IDisposable
    {
        private readonly EngineTestHost host = EngineTestHost.Create(new());
        private readonly SpatialSession session;
        private readonly WalkGround ground;

        internal Yard(int loads = 0)
        {
            session = host.Engine.Spatial.CreateSession(new SpatialSessionConfig(BreachMap.Cube, 16, VoxelSurfaceMode.GreedyCubes));
            Game = new BreachGame();
            Wall = new NearWall(Game, loads, (edits, _) => host.Engine.Voxel.ApplyEdits(new(session, edits)));
            Game.WallIsThere = () => Wall.IsHere;
            ground = new WalkGround(new RustyWorlds.Between.Barriers(host.Engine.Spatial, session));
        }

        internal BreachGame Game { get; }
        internal NearWall Wall { get; }

        internal void Step(double seconds, Vector3 feet)
        {
            Game.Step(seconds, feet);
            Wall.Step(Vector3.Distance(feet, default) < BreachGame.Near);
        }

        internal bool Fits(BodySize body, Vector3 feet) => ground.Fits(body, feet + Vector3.UnitY * .02f);

        /// <summary>Whether a body can be anywhere on a straight way through the middle of the hole.</summary>
        internal bool GoesThrough(SitePart part, BodySize body)
        {
            for (float z = 1.2f; z >= -1.2f; z -= .1f)
                if (!Fits(body, BreachMap.HoleOf(part.Name) + new Vector3(0, 0, z))) return false;
            return true;
        }

        public void Dispose()
        {
            session.Dispose();
            host.Dispose();
        }
    }
}
