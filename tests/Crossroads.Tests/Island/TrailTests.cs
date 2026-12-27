using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Testing;
using RustyWorlds.Land;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Island;

/// <summary>The trail of an island: level ground on a slope, with a bridge over a river that flows on under it, and a shelter on a level site.</summary>
public sealed class TrailTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void The_trail_is_level_ground_and_the_river_flows_on_under_its_bridge(int seed)
    {
        (IslandLand land, IslandLand wild) = (KeptIslands.Land((ulong)seed), KeptIslands.Land((ulong)seed, trail: false));
        IslandTrail trail = Assert.IsType<IslandTrail>(land.Trail);
        Assert.Null(wild.Trail);
        LevelRoad road = trail.Road;
        RoadCrossing over = Assert.Single(road.Crossings);
        Assert.InRange(road.Steepest, 0, .12 + 1e-9);
        Assert.InRange(Math.Max(road.MostCut, road.MostFilled), .2, 2.5);
        double moved = 0;
        for (int i = 1; i < road.Line.Count; i++)
        {
            (RoadPoint from, RoadPoint to) = (road.Line[i - 1], road.Line[i]);
            double length = to.Along - from.Along, asideX = -(to.Z - from.Z) / length, asideZ = (to.X - from.X) / length;
            (double x, double z, double height) = ((from.X + to.X) / 2, (from.Z + to.Z) / 2, (from.Height + to.Height) / 2);
            if (to.Along > over.From.Along && from.Along < over.To.Along)
            {
                // The bed is as nature made it, and so is the water in it.
                (double bed, double level) = land.Stands(x, z);
                if (!land.Map.At(x, z).InRiver) continue;
                Assert.Equal(wild.Stands(x, z), (bed, level));
                Assert.InRange(land.Walks(x, z).Height - level, .5, 3);
                continue;
            }
            // From side to side it lies as high as in the middle, though the land beside it does not.
            foreach (double off in (double[])[-1.2, 0, 1.2]) Assert.Equal(height, land.Height(x + asideX * off, z + asideZ * off), .12);
            moved = Math.Max(moved, Math.Abs(height - wild.Height(x, z)));
            Assert.True(land.Depth(x, z) < 0);
            Assert.Equal(0, land.Plants.Grass(x, z).Close);
        }
        Assert.True(moved > .2, "The land was as level before.");
        Assert.Contains(Enumerable.Range(1, 9), n => land.Map.At(over.From.X + (over.To.X - over.From.X) * n / 10, over.From.Z + (over.To.Z - over.From.Z) * n / 10).InRiver);
        // The whole site is as high as it says, and nothing grows on it.
        for (double z = -11.5; z <= 11.5; z++)
            for (double x = -11.5; x <= 11.5; x++)
                if (x * x + z * z < 11.5 * 11.5) Assert.Equal(trail.Shelter.Height, land.Height(trail.Shelter.X + x, trail.Shelter.Z + z));
        Assert.DoesNotContain(land.Plants.In(trail.Shelter.X - 12, trail.Shelter.Z - 12, 24), plant => trail.Shelter.Outside(plant.Foot.X, plant.Foot.Z) < 0);
        // Away from it no land has changed.
        LandGrid grid = land.Grid;
        for (int node = 0; node < grid.Count; node += 11)
            if (land.At(grid.X(node), grid.Z(node)) is { RoadShare: 0, PlaceShare: 0 } spot) Assert.Equal(wild.Height(grid.X(node), grid.Z(node)), spot.Height);
    }

    /// <summary>The ground is drawn and solid in cells of a metre. Each is two triangles, and whichever way it is split, none of it comes up through the planks. And one can step onto them.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void No_ground_comes_up_through_the_bridge(int seed)
    {
        IslandLand land = KeptIslands.Land((ulong)seed);
        RoadCrossing over = land.Trail!.Road.Crossings[0];
        double length = over.To.Along - over.From.Along, alongX = (over.To.X - over.From.X) / length, alongZ = (over.To.Z - over.From.Z) / length;
        for (double along = -1; along <= length + 1; along += .1)
            for (double off = -1.5; off <= 1.501; off += .1)
            {
                (double x, double z) = (over.From.X + along * alongX - off * alongZ, over.From.Z + along * alongZ + off * alongX);
                if (land.Trail.Deck(x, z) is double deck) Assert.InRange(Drawn(x, z), double.NegativeInfinity, deck - .005);
            }
        foreach (double end in (double[])[-.4, length + .4])
        {
            (double x, double z) = (over.From.X + end * alongX, over.From.Z + end * alongZ);
            Assert.Null(land.Trail.Deck(x, z));
            Assert.InRange(land.Trail.Deck(over.From.X, over.From.Z)!.Value - land.Height(x, z), -.1, .2);
        }

        double Drawn(double x, double z)
        {
            (double west, double north) = (Math.Floor(x), Math.Floor(z));
            (double u, double v) = (x - west, z - north);
            (double nw, double ne, double sw, double se) = (land.Height(west, north), land.Height(west + 1, north), land.Height(west, north + 1), land.Height(west + 1, north + 1));
            double one = u + v <= 1 ? nw + (ne - nw) * u + (sw - nw) * v : se + (sw - se) * (1 - u) + (ne - se) * (1 - v);
            double other = u >= v ? nw + (ne - nw) * u + (se - ne) * v : nw + (sw - nw) * v + (se - sw) * u;
            return Math.Max(one, other);
        }
    }

    /// <summary>What is drawn, what is solid and what walkers go by is one ground. It is asked for by tiles of two sizes and by single points.</summary>
    [Fact]
    public void They_walk_along_it_over_the_bridge_to_the_shelter_and_the_dog_comes_along()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        IslandLand land = scene.Land!;
        IslandTrail trail = land.Trail!;
        stage.Play.Waits = true;
        host.Call(_ => Assert.Null(stage.Ask(new("go", "shelter"))));
        (int onTheBridge, int dogOnTheBridge, int onTheTrail, int steps, bool goes) = (0, 0, 0, 0, true);
        for (int i = 0; goes; i++)
        {
            Assert.True(i < 1000, "They never get there.");
            Loaded.Wait(host, () => stage);
            goes = host.Call(_ =>
            {
                for (int n = 0; n < 30; n++)
                {
                    if (!stage.Step(1f / 60)) return scene.Loads;
                    Vector3 feet = stage.Player.Feet, paws = scene.Dog!.Feet;
                    steps++;
                    if (land.At(feet.X, feet.Z).RoadShare >= 1 || land.At(feet.X, feet.Z).PlaceShare >= 1) onTheTrail++;
                    if (trail.Deck(feet.X, feet.Z) is double deck)
                    {
                        onTheBridge++;
                        Assert.InRange(feet.Y - deck, -.3, .3);
                    }
                    if (trail.Deck(paws.X, paws.Z) is double under && paws.Y > under - .3) dogOnTheBridge++;
                    Assert.False(land.Level(feet.X, feet.Z) > feet.Y, $"They wade at {feet}.");
                }
                return true;
            });
        }
        Assert.Equal(GoingState.There, ((ITypedGame)stage).Going!.State);
        Assert.True(onTheBridge > 60 && onTheTrail > steps * .9, $"Of {steps} steps they were {onTheTrail} on the trail and {onTheBridge} on the bridge.");
        Assert.True(dogOnTheBridge > 60, "The dog didn't use the bridge.");
        Assert.InRange(Vector3.Distance(stage.Player.Feet, scene.Dog!.Feet), 0, 5);
        host.Call(_ =>
        {
            for (int z = -14; z <= 14; z++)
                for (int x = -14; x <= 14; x++)
                {
                    (int atX, int atZ) = ((int)trail.Shelter.X + x, (int)trail.Shelter.Z + z + 8);
                    Assert.Equal(land.Height(atX, atZ), scene.Ground.FloorUnder(new(atX, (float)land.Height(atX, atZ), atZ), .1f, 2) ?? double.NaN, .01);
                }
            stage.Dispose();
        });
    }

    [Fact]
    public void The_menu_takes_the_trail_away_and_brings_it_back_and_they_stay_where_they_are()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        IslandTrail trail = scene.Land!.Trail!;
        RoadCrossing over = trail.Road.Crossings[0];
        Vector3 bridge = new((float)(over.From.X + over.To.X) / 2, (float)over.From.Height, (float)(over.From.Z + over.To.Z) / 2);
        host.Call(_ => scene.Brings(bridge, 1));
        Loaded.Wait(host, () => stage);
        Assert.Equal(trail.Deck(bridge.X, bridge.Z)!.Value, stage.Player.Feet.Y, .05);
        Assert.Equal(("on a bridge", true), Seen());

        Switch(false);
        Assert.Null(scene.Land!.Trail);
        // They stand in the river now, where the bridge was over it.
        Assert.Equal((bridge.X, bridge.Z), (stage.Player.Feet.X, stage.Player.Feet.Z));
        Assert.Equal(scene.Land.Height(bridge.X, bridge.Z), stage.Player.Feet.Y, .3);
        Assert.Equal(("in a river", false), Seen());

        Switch(true);
        Assert.Equal(trail.Deck(bridge.X, bridge.Z)!.Value, stage.Player.Feet.Y, .05);
        Assert.Equal(("on a bridge", true), Seen());
        host.Call(_ => stage.Dispose());

        void Switch(bool there)
        {
            Assert.True(host.Call(_ => scene.HaveTrail(there)));
            // While it is made there is nothing to switch.
            Assert.False(host.Call(_ => scene.HaveTrail(!there)));
            Loaded.Wait(host, () => stage);
        }

        (string Country, bool Shelter) Seen()
        {
            List<Fact> here = [];
            List<Thing> things = [];
            scene.Here(here);
            scene.About(things);
            return ((string)here.Single(fact => fact.Name == "country").Value!, things.Any(thing => thing.Id == "shelter"));
        }
    }
}
