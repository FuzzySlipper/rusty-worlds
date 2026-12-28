using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using Xunit;

namespace Crossroads.Tests.Bodily;

/// <summary>People with a real body, over the real Engine and with the files that are shipped.</summary>
public sealed class BodiesTests
{
    [Fact]
    public void EveryBodyPlaysEveryMoveFromTheOneFile()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            Assert.Equal(["man", "woman"], bodies.Names.Order());
            double now = 0;
            foreach (Move move in Enum.GetValues<Move>())
                for (int step = 0; step < 30; step++, now += 1 / 60d)
                {
                    ulong id = 0;
                    foreach (string body in bodies.Names) bodies.Show(id++, body, move, new Vector3(id, 0, move == Move.Walk ? step / 45f : 0), 0, now);
                    world.Publish();
                }
        });
    }

    [Fact]
    public void ShowingThemMakesNoGarbage()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            long before = 0;
            for (int step = 0; step < 60; step++)
            {
                if (step == 30) before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 12; i++) bodies.Show((ulong)i, i % 2 == 0 ? "man" : "woman", Move.Stand, new(i, 0, step / 45f), 0, step / 60d);
                world.Publish();
            }
            Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        });
    }

    [Fact]
    public void WhoeverIsNoLongerShownIsLetGoAndMayComeAgain()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            for (int step = 0; step < 9; step++)
            {
                if (step % 3 != 1) bodies.Show(1, "man", Move.Stand, default, 0, step);
                else world.Draw(1, new Box(default, Vector3.One, new(1, 1, 1, 1)), 0);
                world.Publish();
            }
        });
    }
}
