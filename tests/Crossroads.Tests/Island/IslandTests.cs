using System.Numerics;
using Crossroads.Island;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Words;
using Rusty.Engine.Testing;
using RustyWorlds.Land;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Island;

/// <summary>The island is the land its number makes, and one can go all over it on foot.</summary>
public sealed class IslandTests
{
    private const float Step = 1f / 60;

    [Fact]
    public void A_number_is_always_the_same_island_and_another_number_another_one()
    {
        // Made anew here, both of them, since other tests share theirs.
        (MadeIsland first, MadeIsland again) = (MadeIsland.Make(1), MadeIsland.Make(1));
        (IslandLand one, IslandLand same, IslandLand other) = (first.Land, again.Land, KeptIslands.Land(2));
        Assert.Equal((one.Start, one.StartYaw), (same.Start, same.StartYaw));
        Assert.Equal(one.Places.Coast, same.Places.Coast);
        Assert.Equal(one.Places.Rivers, same.Places.Rivers);
        Assert.Equal(one.Places.Lakes, same.Places.Lakes);
        Assert.Equal(Heights(one), Heights(same));
        Assert.True(first.Coast.Bed.Span.SequenceEqual(again.Coast.Bed.Span) && first.Coast.Share.Span.SequenceEqual(again.Coast.Share.Span), "The sea is another one.");
        Assert.True(first.Rivers.AsSpan().SequenceEqual(again.Rivers), "The picture of its rivers is another one.");
        Assert.NotEqual(Heights(one), Heights(other));
        Assert.NotEqual(one.Start, other.Start);

        static double[] Heights(IslandLand land) => [.. Around(new(0, 0), 3000, 97).SelectMany(at => land.Stands(at.X, at.Y) is var (height, level) ? new[] { height, level } : [])];
    }

    /// <summary>All that is added to the package's land is small bumps, and in a river's bed and by the sea there are none. Out in the sea it is deeper.</summary>
    [Fact]
    public void The_ground_and_the_water_are_the_packages()
    {
        IslandLand land = KeptIslands.Land(3);
        LandMap map = land.Map;
        foreach (Vector2 at in Around(new(0, 0), 3900, 61))
        {
            // Where a village or a road was levelled, the ground is meant to be another.
            if (land.At(at.X, at.Y) is { PlaceShare: > 0 } or { RoadShare: > 0 }) continue;
            Ground made = map.At(at.X, at.Y);
            double added = land.Height(at.X, at.Y) - made.Elevation;
            if (made.Elevation < IslandLand.Sea - 1 && !made.InLake) Assert.InRange(added, -IslandLand.SeaDepth, 0);
            else Assert.InRange(Math.Abs(added), 0, 1.6 * made.Uneven + 1e-9);
        }
        foreach (RiverPoint point in map.Rivers.Reaches.SelectMany(reach => reach))
        {
            // Where it ends its bed falls away into the lake or the sea.
            if (map.At(point.X, point.Z) is { InLake: true } || point.Surface < IslandLand.Sea + .5) continue;
            Assert.Equal(map.At(point.X, point.Z).Elevation, land.Height(point.X, point.Z), 6);
            // There is water in every river, and one can wade through it.
            Assert.InRange(land.Depth(point.X, point.Z), .1, IslandLand.Wades);
        }
        LandGrid grid = land.Grid;
        foreach (Lake lake in map.Lakes)
        {
            int middle = lake.Nodes.MinBy(node => map.At(grid.X(node), grid.Z(node)).Elevation);
            Assert.True(land.Depth(grid.X(middle), grid.Z(middle)) > IslandLand.Wades, $"The lake about {grid.X(middle)}, {grid.Z(middle)} is too shallow to swim in.");
            foreach (int node in lake.Nodes)
            {
                // Right at the shore a bump may stand out of the water, or a hollow be wet.
                (double x, double z) = (grid.X(node), grid.Z(node));
                Ground made = map.At(x, z);
                if (Math.Abs(made.LakeSurface - made.Elevation) > 1.6 * made.Uneven) Assert.Equal(made.InLake, land.Depth(x, z) > 0);
            }
        }
        for (int node = 0; node < grid.Count; node++)
            if (map.At(grid.X(node), grid.Z(node)).Elevation < IslandLand.Sea) Assert.True(land.Depth(grid.X(node), grid.Z(node)) > 0);
        Vector3[] shores = [.. land.Places.Coast, .. land.Places.Lakes, .. land.Places.Rivers];
        Assert.All(shores, spot => Assert.True(land.Depth(spot.X, spot.Z) < 0, $"{spot} is under water."));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(17)]
    public void One_begins_on_a_dry_and_level_spot_and_can_walk_to_a_river_a_lake_and_the_coast(int seed)
    {
        IslandLand land = KeptIslands.Land((ulong)seed);
        using EngineTestHost host = EngineTestHost.Create();
        IslandRoutes routes = host.Call(engine => new IslandRoutes(engine, land));
        Vector2 start = new(land.Start.X, land.Start.Z);
        Assert.True(land.Depth(start.X, start.Y) < -5);
        Assert.All(Around(start, 3, 1), at => Assert.InRange(Math.Abs(land.Height(at.X, at.Y) - land.Start.Y), 0, .8));
        foreach (Vector3[] spots in new[] { land.Places.Rivers, land.Places.Lakes, land.Places.Coast })
        {
            Vector3 spot = Assert.NotNull(IslandPlaces.Nearest(spots, land.Start));
            Vector2[] way = Assert.IsType<Vector2[]>(host.Call(_ => routes.Find(start, new(spot.X, spot.Z))));
            for (int leg = 0; leg + 1 < way.Length; leg++)
                for (float along = 0; along < 1; along += .05f)
                {
                    Vector2 at = Vector2.Lerp(way[leg], way[leg + 1], along);
                    Assert.True(land.Depth(at.X, at.Y) < IslandLand.Wades, $"The way to {spot} leads into deep water at {at}.");
                }
        }
        host.Call(_ => routes.Dispose());
    }

    /// <summary>Where the ground was loaded there is a floor under every point, at the borders of its pieces too, and it lies where the land says.</summary>
    [Fact]
    public void The_ground_one_stands_on_is_the_land_and_has_no_hole() => Loaded.Play("island", stage =>
    {
        IslandLand land = Assert.IsType<IslandLand>(((IslandScene)stage.Scene).Land);
        Vector3 start = stage.Player.Feet;
        for (int z = -45; z <= 45; z += 3)
            for (int x = -45; x <= 45; x += 3) Assert.Equal(land.Height((int)start.X + x, (int)start.Z + z), Floor((int)start.X + x, (int)start.Z + z), .01);
        // The solid ground comes in pieces 32 m square.
        for (float along = -45; along <= 45; along += .37f)
            for (int seam = -1; seam <= 1; seam++)
                foreach (float beside in (float[])[-.003f, 0, .003f])
                {
                    (float seamX, float seamZ) = (MathF.Round(start.X / 32) * 32 + seam * 32 + beside, MathF.Round(start.Z / 32) * 32 + seam * 32 + beside);
                    Assert.InRange(Math.Abs(land.Height(seamX, start.Z + along) - Floor(seamX, start.Z + along)), 0, .15);
                    Assert.InRange(Math.Abs(land.Height(start.X + along, seamZ) - Floor(start.X + along, seamZ)), 0, .15);
                }

        double Floor(float x, float z) => stage.Scene.Ground.FloorUnder(new(x, (float)land.Height(x, z), z), 2, 2) ?? throw new InvalidOperationException($"There is a hole at {x}, {z}.");
    });

    /// <summary>
    /// Some hundred metres to the lake, into it until they swim, out again, and on to the river and the coast, with a jump at each. They
    /// never fall through the ground, and neither does the dog, which stays beside them and out of deep water.
    /// </summary>
    [Fact]
    public void One_walks_wades_and_swims_and_the_dog_comes_along()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        IslandLand land = scene.Land!;
        (int swam, float deepest, double highest) = (0, 0, 0);
        stage.Play.Waits = true;

        Jump();
        Go("lake");
        Jump();
        Assert.InRange(Off(scene.Dog!.Feet), 0, 4);
        Hold("forward", 9);
        Assert.True(swam > 60, "They never swam.");
        // Their head stays above the water.
        Assert.InRange(deepest, 1.2f, new PlayerTuning().EyeHeight);
        Assert.True(Off(scene.Dog.Feet) > 8, "The dog swam too.");
        Hold("back", 14);
        Assert.False(stage.Player.Swims);
        Go("river");
        Assert.InRange(Off(scene.Dog.Feet), 0, 4);
        Hold("forward", 1);
        Assert.InRange(land.Depth(stage.Player.Feet.X, stage.Player.Feet.Z), .1, IslandLand.Wades);
        Jump();
        Go("coast");
        Jump();
        Assert.Equal("on the beach", land.Country(stage.Player.Feet.X, stage.Player.Feet.Z));
        host.Call(_ => stage.Dispose());

        void Go(string where)
        {
            host.Call(_ => Assert.Null(stage.Ask(new("go", where))));
            Live();
            Assert.Equal((where, GoingState.There), (where, ((ITypedGame)stage).Going!.State));
        }

        void Hold(string way, double seconds)
        {
            host.Call(_ => Assert.Null(stage.Ask(new("hold", way, seconds))));
            Live();
        }

        void Jump()
        {
            highest = 0;
            host.Call(_ => Assert.Null(stage.Ask(new("jump"))));
            Live();
            Assert.InRange(highest, .5, 2);
            Assert.True(stage.Player.Grounded);
        }

        void Live()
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
                        Check();
                    }
                    return true;
                });
            }
        }

        void Check()
        {
            Vector3 feet = stage.Player.Feet, paws = scene.Dog!.Feet;
            double ground = land.Height(feet.X, feet.Z);
            // A river's bank is a step of 25 cm, and the solid ground is a slope there, 1 m long.
            Assert.True(feet.Y > ground - .3, $"They fell through the ground at {feet}: it lies at {ground}.");
            highest = Math.Max(highest, feet.Y - ground);
            if (stage.Player.Swims)
            {
                swam++;
                deepest = MathF.Max(deepest, (float)land.Level(feet.X, feet.Z) - feet.Y);
            }
            // The solid ground is drawn between points 1 m apart, and what lies between two of them it leaves out.
            Assert.Equal(paws.Y, scene.Ground.FloorUnder(paws, 1, 1) ?? float.NaN, .01f);
            Assert.InRange(Math.Abs(paws.Y - land.Height(paws.X, paws.Z)), 0, .4);
            Assert.True(land.Depth(paws.X, paws.Z) < IslandLand.Wades + .2, $"The dog is in deep water at {paws}.");
        }

        float Off(Vector3 at) => Vector2.Distance(new(at.X, at.Z), new(stage.Player.Feet.X, stage.Player.Feet.Z));
    }

    /// <summary>On this island water too deep to wade lies before the nearest river, 540 m off, and the way round to it is much longer.</summary>
    [Fact]
    public void They_walk_all_the_way_round_deep_water_to_the_far_shore()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        stage.Play.Waits = true;
        host.Call(_ => Assert.Null(stage.Ask(new("island", Much: 20))));
        Loaded.Wait(host, () => stage);
        IslandScene scene = (IslandScene)stage.Scene;
        IslandLand land = scene.Land!;
        Assert.Equal(20ul, land.Seed);
        Vector3 begun = stage.Player.Feet, river = Assert.NotNull(IslandPlaces.Nearest(land.Places.Rivers, begun));
        Assert.Contains(Enumerable.Range(0, 100), n => Deep(Vector3.Lerp(begun, river, n / 100f)));
        host.Call(_ => Assert.Null(stage.Ask(new("go", "river"))));
        Going going = ((ITypedGame)stage).Going!;
        for (int seconds = 0; going.UnderWay; seconds++)
        {
            Assert.True(seconds < 900, "They never get there.");
            Loaded.Wait(host, () => stage);
            host.Call(_ =>
            {
                for (int n = 0; n < 60 && stage.Step(Step); n++) Assert.False(Deep(stage.Player.Feet), $"They are out of their depth at {stage.Player.Feet}.");
            });
        }
        Assert.Equal(GoingState.There, going.State);
        Assert.InRange(Vector2.Distance(new(stage.Player.Feet.X, stage.Player.Feet.Z), new(river.X, river.Z)), 0, .5f);
        Assert.InRange(going.Walked, 800, 1100);
        host.Call(_ => stage.Dispose());

        bool Deep(Vector3 at) => land.Depth(at.X, at.Z) > IslandLand.Wades;
    }

    /// <summary>They walk about by the stick, and what was the nearest shore when they set out is far behind them.</summary>
    [Fact]
    public void Wherever_they_walk_the_nearest_water_is_what_they_are_told_of_and_go_to()
    {
        using Game game = new();
        game.Do("start island");
        game.Do("island 8");
        Stage stage = game.Stage;
        IslandPlaces places = ((IslandScene)stage.Scene).Land!.Places;
        HashSet<Vector3> coasts = [];
        foreach (string way in (string[])["forward", "left", "back", "right"])
        {
            game.Do($"hold {way} 25");
            Now now = game.Do("look").Now!;
            foreach ((string name, Vector3[] spots) in ((string, Vector3[])[])[("river", places.Rivers), ("lake", places.Lakes), ("coast", places.Coast)])
            {
                Vector3 nearest = Assert.NotNull(IslandPlaces.Nearest(spots, stage.Player.Feet));
                // It is told how far off the spot's edge is, half a metre before its middle.
                Assert.Equal(Math.Max(0, Off(nearest) - .5), now.Sees.Concat(now.Knows).Single(one => one.Name == name).At.Far, .06);
                if (name == "coast") coasts.Add(nearest);
            }
        }
        Assert.True(coasts.Count > 1, "They never walked far enough for another shore to be the nearest.");
        Vector3 shore;
        Answer went;
        do
        {
            shore = IslandPlaces.Nearest(places.Coast, stage.Player.Feet)!.Value;
            went = game.Do("go coast");
        }
        while (went.Came?.Contains("You are still") == true);
        Assert.EndsWith("You are at coast.", went.Came);
        // It is the one that was the nearest when they last set out.
        Assert.InRange(Off(shore), 0, .5);

        double Off(Vector3 at) => Vector2.Distance(new(at.X, at.Z), new(stage.Player.Feet.X, stage.Player.Feet.Z));
    }

    [Fact]
    public void Another_number_takes_them_to_another_island()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        IslandScene scene = (IslandScene)stage.Scene;
        Vector3 first = stage.Player.Feet;
        Assert.NotNull(host.Call(_ => stage.Ask(new("island", Much: 2.5))));
        Assert.Null(host.Call(_ => stage.Ask(new("island", Much: 12))));
        Assert.Equal((true, "The world is held by the ground that is loading."), (scene.Loads, stage.TimeInWords));
        Loaded.Wait(host, () => stage);
        IslandLand land = scene.Land!;
        Assert.Equal((12ul, land.Start.X, land.Start.Z), (land.Seed, stage.Player.Feet.X, stage.Player.Feet.Z));
        Assert.NotEqual(first, stage.Player.Feet);
        // Without a number it is the next one, and they stand on its ground.
        host.Call(_ => stage.Ask(new("island")));
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            for (int i = 0; i < 60; i++) stage.Step(Step);
            Assert.Equal(13ul, scene.Seed);
            Assert.True(stage.Player.Grounded);
            Assert.Equal(scene.Land!.Start.Y, stage.Player.Feet.Y, .1f);
            stage.Dispose();
        });
    }

    private static IEnumerable<Vector2> Around(Vector2 middle, float reach, float apart)
    {
        for (float z = -reach; z <= reach; z += apart)
            for (float x = -reach; x <= reach; x += apart) yield return middle + new Vector2(x, z);
    }
}
