using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Words;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Land;

namespace Crossroads.Tests.Island;

/// <summary>The sea about the island is the Engine's, and every other water stays with the ground. Where the two meet there is no edge.</summary>
public sealed class IslandSeaTests
{
    private const float Step = 1f / 60;

    /// <summary>On the third island the most low ground lies behind a beach where the sea doesn't get to it.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Every_water_is_drawn_by_the_sea_or_with_the_ground_and_they_meet_at_one_height(int seed)
    {
        (IslandLand land, IslandCoast coast, _, _) = KeptIslands.Made((ulong)seed);
        float radius = (float)land.Grid.Radius;
        Assert.Equal(1, coast.ShareAt(radius, radius));
        // Waves run up every beach but beside a river's mouth and about a lagoon that the sea doesn't get to.
        int still = land.Places.Coast.Count(beach => coast.ShareAt(beach.X, beach.Z) < 1 && land.Map.Rivers.Nearest(beach.X, beach.Z) is null);
        Assert.InRange(still, 0, land.Places.Coast.Length / 50);
        foreach (Lake lake in land.Map.Lakes)
            foreach (int node in lake.Nodes) Assert.Equal(0, coast.ShareAt(land.Grid.X(node), land.Grid.Z(node)));

        int mouths = 0;
        foreach (RiverPoint[] reach in land.Map.Rivers.Reaches)
        {
            Assert.Equal(0, coast.ShareAt(reach[0].X, reach[0].Z));
            bool met = false;
            for (int k = 1; k < reach.Length; k++)
                for (double t = 0; t < 1; t += .1)
                {
                    (double x, double z) = (reach[k - 1].X + (reach[k].X - reach[k - 1].X) * t, reach[k - 1].Z + (reach[k].Z - reach[k - 1].Z) * t);
                    if (coast.ShareAt(x, z) is not (> .1f and < .9f)) continue;
                    met = true;
                    // Between these two shares something is seen of both.
                    Assert.InRange(land.Level(x, z), IslandLand.Sea, IslandLand.Sea + .15);
                }
            if (met) mouths++;
        }
        Assert.True(mouths > 2, $"Only {mouths} rivers come to the sea.");

        // Water that doesn't stand at the sea's height is none of the sea's.
        for (float z = -radius; z < radius; z += 23)
            for (float x = -radius; x < radius; x += 23)
                if (land.Stands(x, z) is var (height, level) && level > height && level > IslandLand.Sea + .15) Assert.InRange(coast.ShareAt(x, z), 0, .1f);
    }

    /// <summary>The player can have the sea lie still, on a weak graphics card for one. It is drawn with the ground then, as the lakes are, and they can take that back.</summary>
    /// <summary>
    /// The ground's own water is clear and has no foam. Where it lies in place of the sea, one sees a patch like sand from the air. And a
    /// bank that the sea takes for dry land lies across the mouth like a bar.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void At_a_rivers_mouth_the_sea_comes_up_to_the_rivers_bed(int seed)
    {
        const int About = 50;
        (IslandLand land, IslandCoast coast, _, _) = KeptIslands.Made((ulong)seed);
        int mouths = 0;
        foreach (RiverPoint[] reach in land.Map.Rivers.Reaches)
        {
            if (Array.FindIndex(reach, point => land.WithoutRivers(point.X, point.Z) < IslandLand.Sea) is not (>= 0 and int first)) continue;
            (double x, double z, int notTheSeas, bool comes) = (reach[first].X, reach[first].Z, 0, false);
            for (int j = -About; j <= About; j++)
                for (int i = -About; i <= About; i++)
                {
                    if (land.WithoutRivers(x + i, z + j) >= IslandLand.Sea) continue;
                    float share = coast.ShareAt(x + i, z + j);
                    comes |= share == 1;
                    if (share < .5f) notTheSeas++;
                }
            // Some end in a lagoon that the sea doesn't get to.
            if (!comes) continue;
            mouths++;
            // The bed is six metres wide and the grid's places are eight apart.
            Assert.True(notTheSeas < 100, $"At {x:F0}, {z:F0} the sea lacks {notTheSeas} square metres.");
            (int column, int row) = (Place(x), Place(z));
            for (int j = row - 3; j <= row + 3; j++)
                for (int i = column - 3; i <= column + 3; i++)
                    if (land.WithoutRivers(i * IslandCoast.Spacing - land.Grid.Radius, j * IslandCoast.Spacing - land.Grid.Radius) < IslandLand.Sea)
                        Assert.True(coast.Bed.Span[j * coast.Side + i] < 0, $"A bar lies across the mouth at {x:F0}, {z:F0}.");
        }
        Assert.True(mouths > 2, $"Only {mouths} rivers come to the sea.");

        int Place(double at) => (int)Math.Round((at + land.Grid.Radius) / IslandCoast.Spacing);
    }

    [Fact]
    public void Without_waves_the_sea_is_drawn_with_the_ground()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        IslandGround ground = ((IslandScene)stage.Scene).Drawn!;
        // Nothing of it is drawn before somebody looks.
        Assert.Equal(0u, ground.Drawn.ResidentTiles);
        host.Call(_ => stage.Scene.Publish());
        uint inland = Drawn(waves: true);
        // Most of what one sees of the ground lies under the sea.
        Assert.InRange(inland, 1u, Drawn(waves: false) / 3);
        Assert.Equal(inland, Drawn(waves: true));
        host.Call(_ => stage.Dispose());

        uint Drawn(bool waves)
        {
            host.Call(engine => engine.PlayerOptions.Change(new(IslandSea.Waves.Name, waves ? "on" : "off")));
            for (int i = 0; ; i++)
            {
                (bool all, uint tiles) = host.Call(_ =>
                {
                    stage.Meanwhile();
                    Assert.Equal(waves, ground.Sea is not null);
                    return (ground.IsDrawn, ground.Drawn.WaterTiles);
                });
                if (all) return tiles;
                Assert.True(i < 20_000, "It is never drawn.");
                Thread.Sleep(1);
            }
        }
    }

    /// <summary>
    /// Who swims in the sea goes up and down with it, but it takes nobody off their feet who can stand. The world still waits for them once
    /// they rest, however the waves move them. Without waves the sea lies as still as a lake.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whoever_swims_in_the_sea_goes_with_its_waves(bool waves)
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        if (!waves) host.Call(engine => engine.PlayerOptions.Change(new(IslandSea.Waves.Name, "off")));
        IslandScene scene = (IslandScene)stage.Scene;
        IslandLand land = scene.Land!;
        stage.Play.Waits = true;
        // Some way out from the nearest beach, over water that is deeper than they are tall.
        Vector3 beach = IslandPlaces.Nearest(land.Places.Coast, land.Start)!.Value;
        Vector3 away = Enumerable.Range(0, 64).Select(k => new Vector3(MathF.Sin(k * MathF.Tau / 64), 0, -MathF.Cos(k * MathF.Tau / 64))).MinBy(way => land.Height(beach.X + 160 * way.X, beach.Z + 160 * way.Z));
        host.Call(_ => stage.Player.Place(beach, MathF.Atan2(away.X, -away.Z) * 180 / MathF.PI));
        for (bool loads = true; loads;)
        {
            host.Call(_ => stage.Play.LetPass(Step));
            host.Call(_ => stage.Step(Step));
            Loaded.Wait(host, () => stage);
            loads = scene.Loads;
        }
        (float lowest, float highest, int wades, int swims) = (float.MaxValue, float.MinValue, 0, 0);
        for (int i = 0; i < 2; i++)
        {
            host.Call(_ => Assert.Null(stage.Ask(new("hold", "forward", 25))));
            Live(Look);
        }
        Assert.True(wades > 60 && swims > 600, $"They waded for {wades} steps and swam for {swims}.");
        // Once they rest the world waits, though the sea is not at rest.
        Assert.True(stage.Player.Swims);
        Assert.False(stage.Play.Goes, stage.TimeInWords);
        (lowest, highest) = (float.MaxValue, float.MinValue);
        host.Call(_ => Assert.Null(stage.Ask(new("wait", Much: 20))));
        Live(() => (lowest, highest) = (MathF.Min(lowest, stage.Player.Feet.Y), MathF.Max(highest, stage.Player.Feet.Y)));
        Assert.InRange(highest - lowest, waves ? .25f : 0, waves ? 3 : .02f);
        host.Call(_ => stage.Dispose());

        void Look()
        {
            Vector3 feet = stage.Player.Feet;
            double deep = land.Depth(feet.X, feet.Z);
            if (stage.Player.Swims) swims++;
            else if (deep > .1) wades++;
            // Whether they swim is decided by the water as it lies still.
            if (deep < IslandLand.Wades - .1) Assert.False(stage.Player.Swims, $"A wave took them off their feet at {feet}, {deep:F2} m deep.");
        }

        void Live(Action look)
        {
            bool goes = true;
            for (int i = 0; goes; i++)
            {
                Loaded.Wait(host, () => stage);
                Assert.True(i < 2000, "It never ends.");
                goes = host.Call(_ =>
                {
                    for (int n = 0; n < 30; n++)
                    {
                        if (!stage.Step(Step)) return scene.Loads;
                        look();
                    }
                    return true;
                });
            }
        }
    }

    /// <summary>The waves come from the island's number and the time that was played, so a game that is played again goes the same way.</summary>
    [Fact]
    public void The_same_lines_lead_to_the_same_place_in_the_waves()
    {
        string[] lines = ["start island", "go coast", "hold forward 30", "wait 5"];
        using Game one = new(), other = new();
        foreach (string line in lines)
        {
            one.Do(line);
            other.Do(line);
        }
        Assert.Equal(one.Everything(), other.Everything());
    }
}
